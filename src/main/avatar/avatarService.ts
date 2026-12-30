import { diagnostic } from "../diagnostics/logger";
import { validateCharacterPackage } from "./validateCharacterPackage";
import type { RuntimeCharacterPackage } from "../../shared/characterPackages";
import { AvatarHandoff, sameBinding, type Selection } from "./avatarHandoff";
import { PlayerRequests } from "./playerRequests";
import { PlayerConnection } from "./playerConnection";
import type { AvatarPresentation, AvatarWindowReport, DesktopMoveInput, DesktopRect } from "../../shared/avatarDesktop";
import { randomUUID } from "node:crypto";
import { isDeepStrictEqual } from "node:util";
import { existsSync } from "node:fs";
import { mkdtemp, writeFile, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import { toSpeechServiceError, type SpeechServiceResult, type SpeechService } from "../speech/ttsService";
import { AvatarDialogueSpeech } from "./avatarDialogueSpeech";
import { join } from "node:path";
import type { ToolSet, UIMessageChunk } from "ai";
import { createAvatarTools } from "./avatarTools";
import type { AvatarPerformanceState } from "../../shared/avatarPerformance";
import { AvatarDialogueRelay } from "./avatarDialogueRelay";
import {
  type AvatarReply,
  type AvatarBinding,
  type AvatarCapabilities,
  type AvatarDanceState,
  type AvatarStatus,
} from "../../shared/avatar";

type DancePlayback = { manual: boolean; actionId: string; action: string; toolCallId: string; state: AvatarDanceState | null };
const danceTerminal = (state: AvatarDanceState["state"]) => ["completed", "cancelled", "failed"].includes(state);

export class AvatarService {
  private liveBinding: AvatarBinding | null = null;
  private beforeLive: AvatarBinding | null = null;
  private beforeLiveVoice = false;
  private restoringLive = false;
  get liveActive() { return this.liveBinding !== null; }
  get livePlaybackBusy() { return this.activeRuns.size > 0 || this.playingRunId !== null || [...this.dialogueRuns.values()].some(run => !run.isIdle) || [...this.dances.values()].some(dance => !dance.state || !danceTerminal(dance.state.state)); }
  async acquireLive(binding: AvatarBinding) {
    if (this.liveBinding) throw new Error("已有直播正在占用角色。");
    this.beforeLive = this.state.phase === "ready" ? this.state.binding : null;
    this.beforeLiveVoice = this.voiceDesired;
    this.liveBinding = binding; this.voiceDesired = false; this.changed();
    await this.start(binding, false);
    this.voiceDesired = false; this.voicePhase = "idle"; this.changed();
  }
  async resetLivePresentation() { if (this.liveBinding && this.state.phase === "ready") await this.changeBinding(this.liveBinding, undefined, true); }
  async releaseLive(restore: boolean, available: (binding: AvatarBinding) => boolean = () => true) {
    if (!this.liveBinding) return;
    try { if (this.state.phase === "ready") await this.desktopCommand("live-stop", ""); } catch { /* Restore the desktop after an output failure. */ }
    const previous = this.beforeLive; this.beforeLive = null; this.liveBinding = null;
    if (this.state.phase === "error") {
      // Ending a failed livestream may release the old binding, never restart it.
      this.state = { ...this.state, binding: previous && available(previous) ? previous : null };
      return;
    }
    if (restore && this.state.phase === "ready" && previous && available(previous)) { this.voiceDesired = this.beforeLiveVoice;
      this.restoringLive = true;
      try { await this.start(previous, this.beforeLiveVoice); }
      finally { this.restoringLive = false; } }
    else this.stop();
    this.changed();
  }
  private diagnosticSource = { source: "unity" as const, processInstanceId: randomUUID() };
  private packageResolver?: (characterId: string) => RuntimeCharacterPackage;
  private activePackage: RuntimeCharacterPackage | undefined;
  private retainPackage: ((id: string) => () => void) | undefined;
  private packageWrite: {
    characterId: string;
    previous: RuntimeCharacterPackage;
    candidate: RuntimeCharacterPackage;
    beforeCommit: (id: string) => void;
    done: Promise<void>;
  } | undefined;

  configurePackages(resolve: (characterId: string) => RuntimeCharacterPackage, retain?: (id: string) => () => void): void {
    this.packageResolver = resolve;
    this.retainPackage = retain;
  }

  beginPackageChange(characterId: string, previous: RuntimeCharacterPackage, candidate: RuntimeCharacterPackage,
    beforeCommit: (id: string) => void) {
    if (this.packageWrite) throw new Error("正在保存人物资源，请稍后重试。");
    let finish!: () => void;
    const done = new Promise<void>(resolve => { finish = resolve; });
    this.packageWrite = { characterId, previous, candidate, beforeCommit, done };
    this.changed();
    return () => {
      this.packageWrite = undefined;
      finish();
      this.changed();
    };
  }
  async validatePackage(pack: RuntimeCharacterPackage, signal: AbortSignal, convertedVrmPath?: string, onConverted?: () => void): Promise<void> {
    // Baking and cancellation belong to an import worker, keeping the current
    // avatar's animation and speech independent of preparation.
    await validateCharacterPackage(this.executable, pack, signal, convertedVrmPath, onConverted);
  }
  async switchPackage(characterId: string, pack: RuntimeCharacterPackage): Promise<void> {
    if (this.liveBinding?.characterId === characterId) throw new Error("请先停止直播再切换角色包。");
    if (this.starting) await this.starting;
    if (this.handoff.running) await this.handoff.running;
    if (this.switching) await this.switching;
    if (this.state.binding?.characterId !== characterId || this.state.phase !== "ready") return;
    await this.changeBinding(this.state.binding, pack);
  }
  activeActionsFor(characterId: string) {
    return this.state.phase === "ready" && this.state.binding?.characterId === characterId
      ? this.activePackage : undefined;
  }

  updateAction(
    characterId: string, previous: RuntimeCharacterPackage, candidate: RuntimeCharacterPackage, actionId: string,
  ): Promise<void> {
    const action = candidate.actions.find(item => item.id === actionId);
    const enabled = !!action && candidate.grants.actions.includes(action.key);
    const shared = !action || !previous.actions.some(a => a.id === actionId);
    return this.updateSelection(characterId, previous, candidate, "update-action",
      { actionId, enabled, shared, ...(shared && enabled && { action }) });
  }

  updateOptions(characterId: string, previous: RuntimeCharacterPackage, candidate: RuntimeCharacterPackage) {
    return this.updateSelection(characterId, previous, candidate, "update-options", { options: candidate.options });
  }

  private async updateSelection(
    characterId: string, previous: RuntimeCharacterPackage, candidate: RuntimeCharacterPackage,
    operation: "update-action" | "update-options", change: object,
  ) {
    if (this.liveBinding?.characterId === characterId) throw new Error("请先停止直播再调整角色设置。");
    if (this.starting) await this.starting;
    if (this.handoff.running) await this.handoff.running;
    if (this.switching) await this.switching;
    if (this.state.binding?.characterId !== characterId || this.state.phase !== "ready") return;
    if (isDeepStrictEqual(this.activePackage, candidate)) return;
    if (!isDeepStrictEqual(this.activePackage, previous) || previous.id !== candidate.id || previous.model !== candidate.model)
      throw new Error("当前形象已变化，请刷新后重试。");
    const socket = this.socket;
    const epoch = this.bindingEpoch;
    this.packageWrite?.beforeCommit(randomUUID());
    const update = this.request(operation, JSON.stringify({ packageId: candidate.id, ...change }),
      new AbortController().signal).then(() => {
      if (this.socket !== socket || this.bindingEpoch !== epoch) throw new Error("角色连接已切换。");
      this.activePackage = candidate;
      this.changed();
      return this.status;
    });
    this.switching = update;
    try { await update; }
    finally { if (this.switching === update) this.switching = undefined; }
  }
  async reloadPackage(): Promise<void> {
    const binding = this.state.binding;
    if (binding && this.packageResolver) await this.switchPackage(binding.characterId, this.packageResolver(binding.characterId));
  }
  onOpenChat: (() => void) | undefined;
  onSpeechError: ((message: string) => void) | undefined;
  onWindowState: ((state: AvatarWindowReport) => void) | undefined;
  onDesktopChanged: (() => void) | undefined;
  presentation: AvatarPresentation | null = null;
  // Unity keeps retiring shared clips in its loaded catalog until their last sample.
  // Public menus and tools use only the committed grants.
  private actionInUse(id: string) {
    return this.capabilities?.actions.some(a => a.id === id) ||
      [...this.dances.values()].some(d => d.actionId === id && (!d.state || !danceTerminal(d.state.state)));
  }

  private readonly releaseCallbacks = new Map<string, () => void>();
  afterActionRelease(id: string, cleanup: () => void) {
    if (this.actionInUse(id)) this.releaseCallbacks.set(id, cleanup);
    else cleanup();
  }
  private collectReleasedActions() {
    for (const [id, cleanup] of this.releaseCallbacks) {
      if (this.actionInUse(id)) continue;
      this.releaseCallbacks.delete(id);
      cleanup();
    }
  }

  get desktopCapabilities() {
    const pack = this.activePackage;
    if (!this.capabilities || !pack) return this.capabilities ?? null;
    const write = this.packageWrite?.characterId === this.state.binding?.characterId ? this.packageWrite : undefined;
    const revisions = write ? [pack, write.previous, write.candidate] : [pack];
    const allowed = new Set(pack.grants.actions);
    const declared = new Set(pack.expressions.map(expression => expression.key));
    return {
      ...this.capabilities,
      actions: this.capabilities.actions.filter(action => {
        const key = action.key;
        return key && allowed.has(key) && revisions.every(revision =>
          revision.grants.actions.includes(key) && revision.actions.some(item => item.key === key && item.id === action.id)
          && !revision.programActionIds?.includes(action.id));
      }),
      expressions: this.capabilities.expressions.filter(key => key === "neutral" || declared.has(key)),
      ...(this.capabilities.expressionOptions && {
        expressionOptions: this.capabilities.expressionOptions.filter(expression => declared.has(expression.key)),
      }),
    };
  }
  get inputLevel() { return this.voiceLevel; }
  setVoiceDesired(enabled: boolean): void {
    this.voiceDesired = enabled; this.voicePhase = enabled ? "preparing" : "idle";
    this.voiceError = null; this.changed();
  }
  videoSettings?: import("../../shared/avatarVideo").AvatarVideo;

  desktopCommand(operation: string, value: string): Promise<string> {
    if (operation === "desktop-affect" && this.activePackage && !this.desktopCapabilities?.expressions.includes(value))
      return Promise.reject(new Error("该表情不可用。"));
    if (operation === "desktop-action" && value !== "none" && this.activePackage && !this.desktopCapabilities?.actions.some(a => a.id === value))
      return Promise.reject(new Error("该动作未启用或不可用。"));
    const dance = operation === "desktop-action" ? this.capabilities?.actions.find(action => action.id === value && action.kind === "performance") : undefined;
    return this.request(operation, value, new AbortController().signal, "", dance ? { actionId: dance.id, action: dance.label } : undefined);
  }
  sendWindowLayout(value: unknown): void {
    if (this.liveActive) return;
    this.socket?.send({ type: "window-layout", value: JSON.stringify(value) });
  }
  sendLiveDanmaku(value: string): boolean {
    const socket = this.socket;
    if (!this.liveActive || this.state.phase !== "ready" || !socket?.writable || socket.writableNeedDrain) return false;
    socket.send({ operation: "live-danmaku", value });
    return true;
  }
  sendWindowInputZones(rects: DesktopRect[]): void {
    this.socket?.send({ type: "window-input-zones", value: JSON.stringify({ rects }) });
  }
  sendMoveInput(input: DesktopMoveInput): void {
    if (this.liveActive) return;
    this.socket?.send({ type: "window-move-input", value: JSON.stringify(input) });
  }
  failDesktop(message: string): void { this.fail(message); }
  private speechService?: SpeechService;
  private dialogueRuns = new Map<string, AvatarDialogueSpeech>();
  private mutedRuns = new Set<string>();
  private playingRunId: string | null = null;
  private playbackState: AvatarStatus["playback"];
  private voiceDesired = false;
  private voicePhase: NonNullable<AvatarStatus["voice"]>["phase"] = "idle";
  private voiceError: string | null = null;
  private voiceLevel = 0;
  private speechDirectory = tmpdir();
  configureSpeech(service: SpeechService, directory = tmpdir()) { this.speechService = service; this.speechDirectory = directory; }
  private connection: PlayerConnection | undefined;
  private get socket() { return this.connection?.connected ? this.connection : undefined; }
  private capabilities: AvatarCapabilities | undefined;
  private readonly pending = new PlayerRequests();
  private readonly handoff = new AvatarHandoff(this.pending, () => this.changed());
  private instanceId: string | undefined;
  private failedBinding: AvatarBinding | undefined;
  private activeRuns = new Set<string>();
  private bindingEpoch = 0;
  private switching: Promise<AvatarStatus> | undefined;
  private releaseBarrier: Promise<unknown> = Promise.resolve();
  // A null value reserves ownership until Unity reports its actual state.
  private performances = new Map<string, AvatarPerformanceState | null>();
  private dances = new Map<string, DancePlayback>();
  private latestDanceId: string | undefined;
  private starting: Promise<AvatarStatus> | undefined;
  private rejectStartup: ((error: Error) => void) | undefined;
  private listeners = new Set<(status: AvatarStatus) => void>();
  subscribe(listener: (status: AvatarStatus) => void): () => void {
    this.listeners.add(listener);
    return () => { this.listeners.delete(listener); };
  }
  private changed(): void {
    const status = this.status;
    for (const listener of this.listeners) listener(status);
    this.onDesktopChanged?.();
  }
  private currentState: AvatarStatus = {
    phase: "stopped",
    binding: null,
    error: null,
  };

  private get state(): AvatarStatus { return this.currentState; }
  private set state(value: AvatarStatus) { this.currentState = value; this.changed(); }

  constructor(
    private readonly executable: string,
    private readonly logsDirectory: string,
    private readonly microphoneOnStartup: () => boolean = () => false,
  ) {}
  get status(): AvatarStatus {
    return { ...this.state, live: this.liveActive,
      ...(this.handoff.target && { pendingBinding: this.handoff.target }),
      ...(this.failedBinding && { failedBinding: this.failedBinding }),
      performances: [...this.performances.values()].flatMap(state => state ? [state] : []), busy: this.activeRuns.size > 0 || this.pending.busy,
      ...(this.latestDance ? { dance: this.latestDance } : {}),
      voice: { desired: this.voiceDesired, phase: this.voicePhase, error: this.voiceError }, playback: this.playbackState };
  }
  get canPlayManualSpeech(): boolean {
    return this.activeRuns.size === 0 && ![...this.dances.values()].some(dance => !dance.state || !danceTerminal(dance.state.state));
  }
  private get latestDance(): AvatarDanceState | null {
    const active = [...this.dances.values()].find(dance => dance.state && !danceTerminal(dance.state.state));
    return active?.state ?? (this.latestDanceId ? this.dances.get(this.latestDanceId)?.state ?? null : null);
  }
  getDanceFeedback(binding: AvatarBinding, epoch = this.bindingEpoch): AvatarDanceState | null {
    return epoch === this.bindingEpoch && this.matches(binding) && this.latestDance ? { ...this.latestDance } : null;
  }
  private updateDance(id: string, state: AvatarDanceState["state"], error?: string): void {
    const dance = this.dances.get(id);
    if (!dance || (dance.state && danceTerminal(dance.state.state))) return;
    const order = ["accepted", "preparing", "started"];
    if (dance.state && !danceTerminal(state) && order.indexOf(state) < order.indexOf(dance.state.state)) return;
    dance.state = { performanceId: id, toolCallId: dance.toolCallId, actionId: dance.actionId, action: dance.action, state,
      ...(error ? { error: error.slice(0, 4000) } : {}) };
    this.latestDanceId = id;
    this.changed();
  }

  setVoiceState(binding: AvatarBinding, phase: NonNullable<AvatarStatus["voice"]>["phase"], error: string | null, level?: number): void {
    if (!this.matches(binding) || this.state.phase !== "ready" || this.handoff.target || this.failedBinding) return;
    const changed = phase !== this.voicePhase || error !== this.voiceError || (phase === "error" && this.voiceDesired);
    if (phase === "error") this.voiceDesired = false;
    this.voicePhase = phase;
    this.voiceError = error;
    if (level !== undefined) { this.voiceLevel = level; this.onDesktopChanged?.(); }
    if (changed) this.changed();
  }

  controlPlayback(binding: AvatarBinding, action: "pause" | "resume" | "interrupt"): void {
    if (!this.matches(binding) || this.state.phase !== "ready" || (action !== "resume" && (this.handoff.target || this.failedBinding))) return;
    const runId = this.playingRunId;
    if (action === "interrupt") {
      for (const [id, run] of this.dialogueRuns) {
        this.mutedRuns.add(id);
        run.silence();
        this.socket?.send({ operation: "voice-interrupt", value: id });
      }
    } else if (runId) {
      this.socket?.send({ operation: action === "pause" ? "voice-pause" : "voice-resume", value: runId });
    }
  }

  showUserSubtitle(binding: AvatarBinding, text: string): void {
    const socket = this.socket;
    const subtitle = text.trim();
    if (!socket || socket.destroyed || this.state.phase !== "ready" || this.handoff.target || this.failedBinding || !this.matches(binding)
      || !subtitle || subtitle.length > 20_000) return;
    // User captions are immediate display events, not actions in the playback queue.
    socket.send({ type: "user-subtitle", text: subtitle });
  }

  clearError(): void { this.state = { ...this.state, error: null }; }

  async start(binding: AvatarBinding, restoreVoice?: boolean): Promise<AvatarStatus> {
    if (this.liveBinding && (binding.threadId !== this.liveBinding.threadId || binding.characterId !== this.liveBinding.characterId)) throw new Error("直播正在占用角色，请先停止直播。");
    if (this.packageWrite) {
      const connection = this.connection;
      const epoch = this.bindingEpoch;
      await this.packageWrite.done;
      if (this.connection !== connection || (!connection && this.bindingEpoch !== epoch)) throw new Error("角色连接已改变。");
      return this.start(binding, restoreVoice);
    }
    if (this.starting || this.switching) {
      const connection = this.connection;
      await (this.switching ?? this.starting)!;
      if (this.connection !== connection) throw new Error("角色连接已改变。");
      return this.start(binding, restoreVoice);
    }
    if (this.socket && (this.state.phase === "ready" || this.handoff.running)) {
      if (!this.handoff.running && this.matches(binding) && !this.liveActive && !this.restoringLive &&
          isDeepStrictEqual(this.activePackage, this.packageResolver?.(binding.characterId))) {
        if (this.failedBinding) {
          this.failedBinding = undefined;
          this.clearError();
        }
        return this.status;
      }
      return this.changeBinding(binding, undefined, this.liveActive || this.restoringLive);
    }
    const startupPackage = this.packageResolver?.(binding.characterId);
    this.stop();
    if (!existsSync(this.executable)) {
      this.state = { phase: "error", binding, error: "未找到 Unity Runtime，请先构建 Windows Player。" };
      throw new Error(this.state.error!);
    }
    const enableMicrophone = !this.liveActive && (restoreVoice ?? this.microphoneOnStartup());
    this.state = { phase: "starting", binding, error: null };
    this.starting = new Promise<AvatarStatus>((resolve, reject) => {
      const timer = setTimeout(
        () => this.fail("Unity 启动或模型加载超时。"),
        60_000,
      );
      const finish = () => {
        clearTimeout(timer);
        this.rejectStartup = undefined;
        resolve(this.status);
      };
      this.rejectStartup = (error) => {
        clearTimeout(timer);
        reject(error);
      };
      const connection = new PlayerConnection({
        executable: this.executable, directory: this.logsDirectory, pack: startupPackage, video: this.videoSettings,
        receive: reply => {
          if (this.connection !== connection) return;
          try { this.receive(reply, startupPackage, enableMicrophone, finish); }
          finally { this.changed(); }
        },
        failure: message => { if (this.connection === connection) this.fail(message); },
      });
      this.connection = connection;
      this.diagnosticSource = connection.source;
      connection.start();
    });
    const startup = this.starting;
    try {
      return await startup;
    } finally {
      if (this.starting === startup) this.starting = undefined;
    }
  }

  private receive(reply: AvatarReply, startupPackage: RuntimeCharacterPackage | undefined,
    enableMicrophone: boolean, finish: () => void): void {
    if (reply.type === "diagnostic") {
      diagnostic("error", "unity.engine-error", { count: reply.dropped }, { name: reply.error.name, stack: `Error\n${reply.error.frames.join("\n")}` }, { ...this.diagnosticSource, sourceSequence: reply.sequence, timestamp: reply.timestamp });
    } else if (reply.type === "presentation") {
      this.presentation = reply;
    } else if (reply.type === "window-state") {
      this.onWindowState?.(reply);
    } else if (reply.type === "startup-error") {
      this.fail(reply.error);
      return;
    } else if (reply.type === "selection") {
      this.pending.finish(reply.id, undefined, reply);
    } else if (reply.type === "ready") {
      if (this.state.phase === "starting") this.instanceId = reply.instanceId;
      if (reply.instanceId !== this.instanceId) return;
      this.capabilities = reply.capabilities;
      this.collectReleasedActions();
      if (this.state.phase === "starting") {
        this.activePackage = startupPackage;
        this.voiceDesired = enableMicrophone;
        this.voicePhase = enableMicrophone ? "preparing" : "idle";
        this.state = { ...this.state, phase: "ready", error: null };
        if (this.socket) {
          this.socket.epoch = this.bindingEpoch;
          this.socket.send({ type: "binding", epoch: this.bindingEpoch });
        }
        finish();
      }
    } else if (reply.type === "performance") {
      if (!this.performances.has(reply.performance.performanceId)) return;
      this.performances.set(reply.performance.performanceId, reply.performance);
      diagnostic(reply.performance.state === "failed" ? "error" : "info", `performance.${reply.performance.state}`, { performanceId: reply.performance.performanceId, toolCallId: reply.performance.toolCallId, bindingEpoch: this.bindingEpoch }, undefined, this.diagnosticSource);
      if (reply.performance.state === "failed") this.state = { ...this.state, error: reply.performance.error || "角色表演失败。" };
    } else if (reply.type === "dance") {
      diagnostic(reply.status === "failed" ? "error" : "info", `dance.${reply.status}`, { performanceId: reply.id, bindingEpoch: this.bindingEpoch }, undefined, this.diagnosticSource);
      const dance = this.dances.get(reply.id);
      if (dance?.actionId === reply.actionId) this.updateDance(reply.id, reply.status, reply.status === "failed" ? reply.error || "舞蹈播放失败。" : undefined);
      this.collectReleasedActions();
    } else if (reply.type === "playback") {
      if (!this.activeRuns.has(reply.runId) || this.state.phase !== "ready") return;
      diagnostic("info", `playback.${reply.state}`, { runId: reply.runId }, undefined, this.diagnosticSource);
      this.playingRunId = reply.active ? reply.runId : this.playingRunId === reply.runId ? null : this.playingRunId;
      this.playbackState = { runId: reply.runId, state: reply.state };
      this.changed();
    } else if (reply.type === "dialogue-completed") {
      this.dialogueRuns.get(reply.runId)?.completed(reply.dialogueId);
    } else if (reply.type === "dialogue-delivery") {
      this.dialogueRuns.get(reply.runId)?.admit(reply.dialogueId, reply.delivery);
    } else if (reply.type === "speech") {
      if (!this.pending.speech(reply) && reply.runId && this.activeRuns.has(reply.runId) && reply.status === "failed")
        this.onSpeechError?.(reply.error || "桌宠语音播放失败。");
    } else if (reply.type === "result") {
      if (this.pending.finish(reply.id, reply.ok ? undefined : new Error(reply.error || "角色执行失败。")) && !reply.ok)
        this.performances.delete(reply.id);
    }
  }

  private changeBinding(binding: AvatarBinding, pack?: RuntimeCharacterPackage, reset = false) {
    this.failedBinding = undefined;
    return this.handoff.choose(binding, async choice => {
      const socket = this.socket;
      if (!socket || this.state.phase !== "ready") throw new Error("角色连接已改变。");
      try {
        const target = pack ?? this.packageResolver?.(binding.characterId);
        const replace = target && (pack || this.state.binding?.characterId !== binding.characterId ||
          !isDeepStrictEqual(target, this.activePackage));
        if (!replace && !reset && this.matches(binding)) {
          this.clearError();
          return;
        }
        const release = replace && target ? this.retainPackage?.(target.id) : undefined;
        try { await this.rebind(choice, replace ? target : undefined, reset); }
        finally { release?.(); }
      } catch (error) {
        if (this.socket === socket && !choice.controller.signal.aborted) {
          if (!pack) this.failedBinding = binding;
          this.state = { phase: "ready", binding: this.state.binding,
            error: error instanceof Error ? error.message : "角色切换失败。" };
        }
        throw error;
      }
    }, () => this.status);
  }

  private async rebind(choice: Selection, pack: RuntimeCharacterPackage | undefined, reset: boolean) {
    const socket = this.socket!;
    const epoch = this.bindingEpoch + 1;
    const candidate = pack ? await this.handoff.prepare(socket, choice, pack) : undefined;
    if (choice.controller.signal.aborted || this.socket !== socket) {
      this.handoff.cancel(socket, choice);
      throw new Error("桌宠切换已取消。");
    }
    if (pack && this.packageWrite?.candidate === pack) {
      try { this.packageWrite.beforeCommit(choice.id); }
      catch (error) { this.handoff.cancel(socket, choice); throw error; }
    }
    choice.committing = true;
    this.state = { ...this.state, phase: "switching", error: null };
    const confirmation = candidate
      ? this.handoff.commit(socket, choice, candidate, epoch, message => { if (this.socket === socket) this.fail(message); })
      : this.request(reset ? "session-reset" : "bind-thread", String(epoch), choice.controller.signal).then(() => undefined);
    this.releaseBarrier = confirmation.catch(() => {});
    const actual = await confirmation.catch(error => {
      if (candidate) this.handoff.cancel(socket, choice);
      throw error;
    });
    if (this.socket !== socket) throw new Error("角色连接已改变。");
    socket.epoch = this.bindingEpoch = epoch;
    this.releaseConversation(!!actual || reset);
    if (actual) {
      this.instanceId = actual.instanceId;
      this.capabilities = actual.capabilities;
      this.activePackage = pack;
      this.collectReleasedActions();
    }
    this.state = { phase: "ready", binding: choice.binding, error: null };
  }

  private releaseConversation(replaceInstance: boolean) {
    this.pending.release(new Error("桌宠已切换会话。"), replaceInstance ? "instance" : "chat");
    for (const run of this.dialogueRuns.values()) {
      run.cancel();
      void run.dispose().catch(() => {});
    }
    this.dialogueRuns.clear();
    this.activeRuns.clear();
    this.performances.clear();
    for (const [id, dance] of this.dances) {
      if (replaceInstance || !dance.manual) this.dances.delete(id);
    }
    if (this.latestDanceId && !this.dances.has(this.latestDanceId)) this.latestDanceId = undefined;
    this.mutedRuns.clear();
    this.playingRunId = null;
    this.playbackState = undefined;
    this.voiceError = null;
    this.voiceLevel = 0;
    this.voicePhase = this.voiceDesired ? "preparing" : "idle";
  }

  stop(error = new Error("桌宠控制已停止。")): AvatarStatus {
    this.teardown(error);
    this.state = { phase: "stopped", binding: null, error: null };
    return this.status;
  }

  private teardown(error: Error) {
    this.bindingEpoch++;
    this.handoff.stop();
    this.instanceId = undefined;
    this.failedBinding = undefined;
    this.activePackage = undefined;
    this.presentation = null;
    this.starting = undefined;
    this.switching = undefined;
    this.activeRuns.clear();
    const speechRuns = [...this.dialogueRuns.values()];
    for (const run of speechRuns) run.cancel();
    this.dialogueRuns.clear();
    this.mutedRuns.clear();
    this.playingRunId = null;
    this.playbackState = undefined;
    this.voiceDesired = false;
    this.voicePhase = "idle";
    this.voiceError = null;
    this.voiceLevel = 0;
    this.rejectStartup?.(error);
    this.rejectStartup = undefined;
    this.pending.release(error, "connection");
    this.performances.clear();
    this.dances.clear(); this.latestDanceId = undefined;
    this.connection?.close();
    this.connection = undefined;
    for (const run of speechRuns) void run.dispose().catch(() => {});
    this.capabilities = undefined;
    this.collectReleasedActions();
  }

  private fail(message: string): void {
    const binding = this.state.binding;
    for (const [id, dance] of this.dances) if (!dance.state || !danceTerminal(dance.state.state)) this.updateDance(id, "failed", message);
    const dance = this.latestDance;
    this.teardown(new Error(message));
    if (dance) {
      this.dances.set(dance.performanceId, { manual: false, actionId: dance.actionId, action: dance.action, toolCallId: dance.toolCallId, state: dance });
      this.latestDanceId = dance.performanceId;
    }
    this.state = { phase: "error", binding, error: message };
  }

  private matches(binding: AvatarBinding): boolean {
    return sameBinding(this.state.binding, binding);
  }

  captureBinding(binding: AvatarBinding): number | null {
    return this.matches(binding) && this.state.phase === "ready" ? this.bindingEpoch : null;
  }

  createTools(binding: AvatarBinding, signal: AbortSignal, epoch = this.bindingEpoch, runId?: string): ToolSet {
    if (this.presentation?.sceneType === "world" || this.packageWrite?.characterId === binding.characterId) return {};
    const capabilities = this.capabilities;
    const socket = this.socket;
    if (
      epoch !== this.bindingEpoch ||
      !capabilities ||
      !socket ||
      !this.matches(binding) ||
      this.state.phase !== "ready"
    )
      return {};
    const current = () => {
      if (this.presentation?.sceneType === "world")
        throw new Error("世界仅支持手动控制，请切换到舞台后再安排角色动作。");
      if (this.socket !== socket || epoch !== this.bindingEpoch || !this.matches(binding) || this.state.phase !== "ready" ||
        !this.activePackage || !this.capabilities || (this.capabilities !== capabilities &&
          (!isDeepStrictEqual(this.capabilities.expressionOptions ?? [], capabilities.expressionOptions ?? []) ||
           !isDeepStrictEqual(this.capabilities.expressions, capabilities.expressions))))
        throw new Error("角色连接已改变。");
    };
    const grants = this.activePackage?.grants;
    if (!grants) return {};
    const permitted = this.desktopCapabilities?.actions ?? [];
    // A tool may outlive a single-action update. Recheck only the selected actions.
    const requireEnabled = (ids: (string | null)[]) => {
      if (!this.packageWrite && this.capabilities === capabilities && this.activePackage?.grants === grants) return;
      const available = this.desktopCapabilities?.actions ?? [];
      for (const id of ids) {
        if (!id) continue;
        const oldKey = permitted.find(a => a.id === id)?.key;
        if (!oldKey || !available.some(a => a.id === id && a.key === oldKey))
          throw new Error("该动作未启用或不可用。");
      }
    };
    return createAvatarTools({
      capabilities, permitted, signal, current, requireEnabled,
      options: this.desktopCapabilities?.expressionOptions?.filter(item => grants.expressions.includes(item.key)) ?? [],
      ownsDance: id => this.dances.has(id) && !this.dances.get(id)?.manual,
      ownsPerformance: id => this.performances.has(id),
      request: (operation, value, abort, toolCallId, dance) => this.request(operation, value, abort, toolCallId, dance, runId),
    });
  }

  relay(
    binding: AvatarBinding,
    stream: ReadableStream<UIMessageChunk>,
    signal: AbortSignal,
    epoch = this.bindingEpoch,
    runId = randomUUID(),
  ): ReadableStream<UIMessageChunk> {
    const socket = this.socket;
    if (!socket || epoch !== this.bindingEpoch || !this.matches(binding) || this.state.phase !== "ready")
      return stream;
    const current = () => this.socket === socket && epoch === this.bindingEpoch && this.state.phase === "ready";
    const reader = stream.getReader();
    this.activeRuns.add(runId);
    socket.send({ type: "run-start", runId });
    this.state = { ...this.state, error: null };
    const speech = this.speechService
      ? new AvatarDialogueSpeech(runId, binding.characterId, this.speechService, message => {
        if (current()) socket.send(message);
      }, this.speechDirectory, (error, incidentId) => {
        if (current() && this.activeRuns.has(runId))
          this.onSpeechError?.(`桌宠语音合成失败：${toSpeechServiceError(error).message}${incidentId ? `（故障编号：${incidentId}）` : ""}`);
      }) : undefined;
    if (speech) this.dialogueRuns.set(runId, speech);
    const relay = new AvatarDialogueRelay((dialogueId, text) => {
      if (current()) socket.send({ type: "dialogue-text", runId, dialogueId, text });
    });
    let released = false;
    let cancellation: Promise<unknown> | undefined;
    const abort = () => {
      if (cancellation) return;
      speech?.cancel();
      cancellation = current()
        ? this.request("run-cancel", runId, new AbortController().signal).catch(() => {})
        : Promise.resolve();
    };
    const release = () => {
      if (released) return;
      released = true;
      this.activeRuns.delete(runId);
      this.changed();
      this.dialogueRuns.delete(runId);
      this.mutedRuns.delete(runId);
      void Promise.all([cancellation, this.releaseBarrier]).then(() => speech?.dispose()).catch(() => {});
      signal.removeEventListener("abort", abort);
    };
    signal.addEventListener("abort", abort, { once: true });
    if (signal.aborted) abort();
    return new ReadableStream<UIMessageChunk>({
      pull: async (controller) => {
        try {
          const chunk = await reader.read();
          if (chunk.done) {
            relay.finish();
            if (current()) speech?.seal();
            // Unity owns playback; acknowledgement only releases borrowed audio files.
            // A completed generation's signal must not cancel its ongoing playback.
            signal.removeEventListener("abort", abort);
            if (current())
              void this.request("drain", runId, new AbortController().signal)
                .catch(() => { if (current()) this.state = { ...this.state, error: "桌宠播放未正常完成。" }; }).finally(release);
            else release();
            reader.releaseLock();
            controller.close();
            return;
          }
          const event = current() && !cancellation && relay.project(chunk.value);
          if (event) {
            await new Promise<void>((resolve) => {
              socket.send({ type: "event", runId, speechEnabled: !!speech && !this.mutedRuns.has(runId), event },
                (error) => {
                  if (error && current())
                    this.fail("Unity 事件转发失败。");
                  resolve();
                },
              );
            });
          }
          if (event) relay.after(chunk.value);
          if (current() && !cancellation && !this.mutedRuns.has(runId)) speech?.observe(chunk.value);
          controller.enqueue(chunk.value);
        } catch (error) {
          abort();
          release();
          reader.releaseLock();
          controller.error(error);
        }
      },
      cancel: async (reason) => {
        abort();
        release();
        await reader.cancel(reason);
      },
    });
  }

  async playSpeech(
    binding: AvatarBinding,
    audio: SpeechServiceResult,
    signal: AbortSignal,
    onStarted: () => void,
    epoch = this.bindingEpoch,
  ): Promise<boolean> {
    signal.throwIfAborted();
    if (!this.canPlayManualSpeech) throw new Error("角色表演期间不能手动朗读。");
    const socket = this.socket;
    if (!socket || epoch !== this.bindingEpoch || !this.matches(binding) || this.state.phase !== "ready") return false;
    if (!["wav", "mp3", "ogg"].includes(audio.format)) throw new Error("Unity 不支持该语音格式。");
    const directory = await mkdtemp(join(this.speechDirectory, "katarune-speech-"));
    const id = randomUUID();
    try {
      const path = join(directory, `speech.${audio.format}`);
      await writeFile(path, audio.audio, { signal });
      signal.throwIfAborted();
      if (this.socket !== socket || epoch !== this.bindingEpoch || !this.matches(binding) || this.state.phase !== "ready") throw new Error("角色连接已改变。");
      if (!this.canPlayManualSpeech) throw new Error("角色表演期间不能手动朗读。");
      await new Promise<void>((resolve, reject) => {
        const abort = () => {
          // Keep the request until Unity acknowledges cancellation, so the file stays valid during decode.
          if (this.socket === socket) socket.send({
            id: randomUUID(), operation: "speech-stop", value: id,
          });
        };
        const timer = setTimeout(() => this.fail("语音播放超时。"), 600_000);
        this.pending.set(id, {
          owner: "manual", resolve: () => resolve(),
          reject,
          started: onStarted,
          cleanup: () => { clearTimeout(timer); signal.removeEventListener("abort", abort); },
        });
        this.changed();
        signal.addEventListener("abort", abort, { once: true });
        socket.send({ id, operation: "speech", value: path, text: audio.spokenText ?? "",
          segments: audio.segments ?? [], profilePath: audio.profilePath ?? "" });
        if (signal.aborted) abort();
      });
      signal.throwIfAborted();
      return true;
    } finally {
      await rm(directory, { recursive: true, force: true, maxRetries: 5, retryDelay: 100 });
    }
  }

  private request(
    operation: string,
    value: string,
    signal: AbortSignal,
    toolCallId = "",
    danceAction?: { actionId: string; action: string },
    runId?: string,
  ): Promise<string> {
    signal.throwIfAborted();
    const socket = this.socket;
    if (!socket || (this.state.phase !== "ready" && !((operation === "session-reset" || operation === "bind-thread") && this.state.phase === "switching")))
      return Promise.reject(new Error("Unity 尚未连接。"));
    const id = randomUUID();
    diagnostic(operation === "dance" || operation === "performance" ? "info" : "debug", `unity.${operation}.requested`, { operationId: id, ...(runId ? { runId } : {}), ...(toolCallId ? { toolCallId } : {}), performanceId: id, bindingEpoch: this.bindingEpoch });
    if (danceAction) {
      if (this.dances.size >= 8) {
        const retired = [...this.dances].find(([, dance]) => dance.state && danceTerminal(dance.state.state))?.[0];
        if (!retired) return Promise.reject(new Error("舞蹈请求过多，请等待当前播放结束。"));
        this.dances.delete(retired);
      }
      this.dances.set(id, { ...danceAction, manual: operation === "desktop-action", toolCallId: toolCallId || id, state: null });
    }
    return new Promise<string>((resolve, reject) => {
      const abort = () => {
        if (!this.pending.finish(id, signal.reason ?? new Error("角色请求已取消。"))) return;
        if (operation === "performance") this.performances.delete(id);
        this.changed();
      };
      const binding = operation === "session-reset" || operation === "bind-thread";
      const timer = setTimeout(() => {
        this.fail(binding ? "桌宠会话切换超时。" : "角色执行超时。");
      }, binding || operation === "update-options" ? 5_000 : operation === "update-action" || operation === "dance" ? 120_000 : 600_000);
      const cleanup = () => {
        clearTimeout(timer);
        signal.removeEventListener("abort", abort);
      };
      if (operation === "performance") {
        if (this.performances.size >= 64) {
          const released = [...this.performances].find(([, state]) => state && ["completed", "cancelled", "failed"].includes(state.state))?.[0];
          if (!released) { cleanup(); reject(new Error("角色表演队列已满。")); return; }
          this.performances.delete(released);
        }
        this.performances.set(id, null);
      }
      this.pending.set(id, {
        owner: toolCallId || operation === "drain" || operation === "run-cancel" ? "chat" : operation.startsWith("desktop-") ? "manual" : "control",
        resolve: () => { if (danceAction) this.updateDance(id, "accepted"); resolve(id); },
        reject: error => { if (danceAction) this.updateDance(id, "failed", error.message); reject(error); }, cleanup });
      this.changed();
      signal.addEventListener("abort", abort, { once: true });
      socket.send({ id, operation, value, toolCallId, runId, epoch: this.bindingEpoch });
    });
  }
}

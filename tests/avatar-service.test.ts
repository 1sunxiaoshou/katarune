import { asSchema, ToolLoopAgent, type UIMessageChunk } from "ai";
import { MockLanguageModelV4 } from "ai/test";
import { EventEmitter, once } from "node:events";
import { connect, type Socket } from "node:net";
import { existsSync, readFileSync } from "node:fs";
import { afterEach, describe, expect, it, vi } from "vitest";
import { desktopCommandSchema } from "../src/shared/avatarDesktop";
import { applyCharacterChange } from "../src/main/characters/applyCharacterChange";
import type { DatabaseRuntime } from "../src/main/database/database";
import { AvatarService } from "../src/main/avatar/avatarService";
import { SpeechServiceError } from "../src/main/speech/ttsService";
import { AVATAR_PROTOCOL, avatarReplySchema, type AvatarCapabilities } from "../src/shared/avatar";
import { avatarStepSchema } from "../src/shared/avatarPerformance";
import { z } from "zod";

const fixture = vi.hoisted(() => ({
  pipe: "", connectionId: "",
  child: undefined as
    (EventEmitter & { kill: ReturnType<typeof vi.fn> }) | undefined,
}));
vi.mock("node:child_process", () => ({
  spawn: vi.fn((_exe, _args, options) => {
    fixture.pipe = options.env.KATARUNE_AVATAR_PIPE;
    fixture.connectionId = options.env.KATARUNE_AVATAR_CONNECTION;
    fixture.child = Object.assign(new EventEmitter(), { kill: vi.fn() });
    return fixture.child;
  }),
}));
const initialInstance = "00000000-0000-4000-8000-000000000003";
const binding = {
  characterId: "00000000-0000-4000-8000-000000000001",
  threadId: "00000000-0000-4000-8000-000000000002",
};
const instances: AvatarService[] = [];
const sockets: Socket[] = [];
afterEach(() => {
  instances.splice(0).forEach((service) => service.stop());
  sockets.splice(0).forEach((socket) => socket.destroy());
});

async function confirmSwitch(socket: Socket, requests: { id: string; operation: string; value: string; selectionId?: string }[], capabilities: AvatarCapabilities, start = 0) {
  const response = { type: "selection", capabilities, instanceId: crypto.randomUUID() };
  await vi.waitFor(() => expect(requests.slice(start).some(r => r.operation === "prepare-package")).toBe(true));
  const prepare = requests.slice(start).find(r => r.operation === "prepare-package")!;
  const pack = JSON.parse(prepare.value);
  const selection = { ...response, packageId: pack.id, version: pack.version, selectionId: prepare.selectionId };
  socket.write(JSON.stringify({ ...selection, id: prepare.id, state: "prepared" }) + "\n");
  await vi.waitFor(() => expect(requests.slice(start).some(r => r.operation === "commit-package")).toBe(true));
  const commit = requests.slice(start).find(r => r.operation === "commit-package")!;
  expect(commit.selectionId).toBe(prepare.selectionId);
  socket.write(JSON.stringify({ ...selection, id: commit.id, state: "committed" }) + "\n");
}

it.each(["stale", "incompatible", "missing"])("refuses %s Player identity before exposing any capabilities", async mode => {
  fixture.pipe = "";
  const service = new AvatarService(process.execPath, ".test-dist/avatar-service");
  instances.push(service);
  const rejected = expect(service.start(binding)).rejects.toThrow("协议");
  await vi.waitFor(() => expect(fixture.pipe).not.toBe(""));
  const socket = connect("\\\\.\\pipe\\" + fixture.pipe);
  sockets.push(socket);
  await once(socket, "connect");
  socket.write(JSON.stringify(mode === "missing"
    ? { type: "ready", instanceId: initialInstance, capabilities: { actions: [], expressions: [] } }
    : { type: "hello", protocol: mode === "incompatible" ? AVATAR_PROTOCOL + 1 : AVATAR_PROTOCOL,
      connectionId: mode === "stale" ? crypto.randomUUID() : fixture.connectionId }) + "\n");
  await rejected;
  expect(service.status.phase).toBe("error");
  expect(fixture.child?.kill).toHaveBeenCalledOnce();
});

it("does not relaunch a crashed live Player when the media session releases it", async () => {
  const { service, requests, socket } = await launch();
  const child = fixture.child!;
  const start = service.acquireLive({ ...binding, threadId: "live" });
  await vi.waitFor(() => expect(requests[0]?.operation).toBe("session-reset"));
  socket.write(JSON.stringify({ type: "result", ok: true, id: requests[0]!.id }) + "\n");
  await start;
  child.emit("exit", 1);
  await service.releaseLive(true);
  expect(fixture.child).toBe(child);
  expect(service.status).toMatchObject({ phase: "error", binding, live: false });
});

it("keeps the visible binding during preparation, drops the superseded candidate and preserves A on failure", async () => {
  const { service, requests, socket } = await launch();
  const b = { characterId: crypto.randomUUID(), threadId: "b" };
  const c = { characterId: crypto.randomUUID(), threadId: "c" };
  const epoch = service.captureBinding(binding);
  const second = service.start(b);
  const duplicate = service.start(b);
  await vi.waitFor(() => expect(requests).toHaveLength(1));
  const prepare = requests[0]!;
  expect(prepare.operation).toBe("prepare-package");
  expect(service.status).toMatchObject({ phase: "ready", binding, busy: false, pendingBinding: b });
  expect(service.captureBinding(binding)).toBe(epoch);
  expect(service.captureBinding(b)).toBeNull();
  const third = service.start(c);
  const rejected = expect(third).rejects.toThrow("missing rig");
  await vi.waitFor(() => expect(requests.map(r => r.operation)).toEqual(["prepare-package", "cancel-prepare", "prepare-package"]));
  expect(requests[1]!.selectionId).toBe(prepare.selectionId);
  socket.write(JSON.stringify({ type: "selection", state: "prepared", id: prepare.id, selectionId: prepare.selectionId,
    packageId: "fixture", version: "1.0.0", instanceId: crypto.randomUUID(), capabilities: { actions: [], expressions: [] } }) + "\n");
  socket.write(JSON.stringify({ type: "result", id: requests[2]!.id, ok: false, error: "missing rig" }) + "\n");
  await Promise.all([second, duplicate, rejected]);
  expect(service.captureBinding(binding)).toBe(epoch);
  expect(service.status).toMatchObject({ phase: "ready", binding, failedBinding: c });
  expect(service.desktopCapabilities?.actions[0]?.key).toBe("wave");
  expect(requests.some(r => r.operation === "commit-package")).toBe(false);
  await service.start(binding);
  expect(service.status.failedBinding).toBeUndefined();
});

it.each(["lost", "incomplete", "different"])("reconciles the %s commit reply against the actual Player instance", async mode => {
  const { service, requests, socket } = await launch();
  const target = { characterId: crypto.randomUUID(), threadId: "selected" };
  const change = service.start(target);
  const checked = mode === "different" ? expect(change).rejects.toThrow("实例") : change;
  await vi.waitFor(() => expect(requests[0]?.operation).toBe("prepare-package"));
  const prepare = requests[0]!;
  const response = {
    type: "selection", instanceId: crypto.randomUUID(), selectionId: prepare.selectionId, packageId: "fixture",
    version: "1.0.0", capabilities: { actions: [], expressions: ["neutral"] },
  };
  vi.useFakeTimers({ toFake: ["setTimeout", "clearTimeout"] });
  try {
    socket.write(JSON.stringify({ ...response, id: prepare.id, state: "prepared" }) + "\n");
    await vi.waitFor(() => expect(requests[1]?.operation).toBe("commit-package"));
    if (mode === "incomplete")
      socket.write(JSON.stringify({ type: "result", id: requests[1]!.id, ok: true }) + "\n");
    else await vi.advanceTimersByTimeAsync(5001);
    await vi.waitFor(() => expect(requests[2]?.operation).toBe("query-selection"));
    expect(requests[2]?.selectionId).toBe(prepare.selectionId);
    expect(service.captureBinding(target)).toBeNull();
    socket.write(JSON.stringify({ ...response, id: requests[1]!.id, state: "committed" }) + "\n");
    socket.write(JSON.stringify({ ...response, id: requests[2]!.id, state: "committed",
      instanceId: mode === "different" ? crypto.randomUUID() : response.instanceId }) + "\n");
    await checked;
    if (mode === "different") {
      expect(service.status.phase).toBe("error");
      expect(fixture.child?.kill).toHaveBeenCalledOnce();
    } else {
      expect(service.status).toMatchObject({ phase: "ready", binding: target });
      expect(service["instanceId"]).toBe(response.instanceId);
      expect(requests.filter(r => r.operation === "commit-package")).toHaveLength(1);
    }
  } finally { vi.useRealTimers(); }
});

it.each(["stage", "persist"])("keeps the persisted avatar after a failed %s transaction", async failure => {
  const { service, socket, requests } = await launch();
  const previous = service.activeActionsFor(binding.characterId)!;
  const candidate = { ...previous, version: "2.0.0", model: "new.vrm" };
  const stageAvatarChange = vi.fn(() => { if (failure === "stage") throw new Error("stage"); });
  const discardAvatarChange = vi.fn();
  const save = vi.fn(() => { throw new Error("persist"); });
  const change = applyCharacterChange({ stageAvatarChange, discardAvatarChange } as unknown as DatabaseRuntime,
    service, binding.characterId, previous, candidate, save);
  const rejected = expect(change).rejects.toThrow(failure);
  const capabilities = { actions: [], expressions: ["neutral"] };
  if (failure === "stage") {
    await vi.waitFor(() => expect(requests[0]?.operation).toBe("prepare-package"));
    const first = requests[0]!;
    socket.write(JSON.stringify({ id: first.id, type: "selection", state: "prepared", selectionId: first.selectionId,
      instanceId: crypto.randomUUID(), packageId: candidate.id, version: candidate.version, capabilities }) + "\n");
    await vi.waitFor(() => expect(requests[1]?.operation).toBe("cancel-prepare"));
    expect(save).not.toHaveBeenCalled();
    expect(discardAvatarChange).not.toHaveBeenCalled();
  } else {
    await confirmSwitch(socket, requests, capabilities);
    await vi.waitFor(() => expect(requests.filter(r => r.operation === "prepare-package")).toHaveLength(2));
    const restoreIndex = requests.findIndex((r, index) => index > 0 && r.operation === "prepare-package");
    expect(JSON.parse(requests[restoreIndex]!.value).version).toBe(previous.version);
    await confirmSwitch(socket, requests, capabilities, restoreIndex);
  }
  await rejected;
  expect(stageAvatarChange).toHaveBeenCalledOnce();
  expect(service.activeActionsFor(binding.characterId)).toEqual(previous);
  expect(service.status.phase).toBe("ready");
  if (failure === "persist") expect(discardAvatarChange).toHaveBeenCalledWith(requests[0]!.selectionId);
});

it("retains a manually started dance across a thread change and ignores repeated results", async () => {
  const { service, socket, requests } = await launch({ actions: [{ id: "dance", label: "舞蹈", key: "dance", kind: "performance" }], expressions: [] });
  const play = service.desktopCommand("desktop-action", "dance");
  await vi.waitFor(() => expect(requests).toHaveLength(1));
  const id = requests[0]!.id;
  const ack = JSON.stringify({ type: "result", id, ok: true }) + "\n";
  socket.write(ack + ack + JSON.stringify({ type: "dance", id, actionId: "dance", status: "started" }) + "\n");
  await play;
  const next = { ...binding, threadId: "second" };
  const change = service.start(next);
  await vi.waitFor(() => expect(requests[1]?.operation).toBe("bind-thread"));
  socket.write(JSON.stringify({ type: "result", id: requests[1]!.id, ok: true }) + "\n");
  await change;
  expect(service.getDanceFeedback(next)).toMatchObject({ state: "started", performanceId: id });
  expect(requests).toHaveLength(2);
});

it("owns the avatar during a livestream and restores the prior conversation and voice preference", async () => {
  const { service, socket, requests } = await launch();
  service.setVoiceDesired(true);
  const acknowledge = async (operation: string, after: number) => {
    await vi.waitFor(() => expect(requests.slice(after).some(request => request.operation === operation)).toBe(true));
    const request = requests.slice(after).find(request => request.operation === operation)!;
    socket.write(JSON.stringify({ type: "result", id: request.id, ok: true }) + "\n");
  };
  const liveBinding = { ...binding, threadId: "live-thread" };
  const starting = service.acquireLive(liveBinding); await acknowledge("session-reset", 0); await starting;
  expect(service.status.live).toBe(true); expect(service.status.voice?.desired).toBe(false);
  expect(service.captureBinding(binding)).toBeNull(); expect(service.captureBinding(liveBinding)).not.toBeNull();
  await expect(service.start(binding)).rejects.toThrow("直播");
  await expect(service.switchPackage(binding.characterId, { descriptorVersion: 1, id: "builtin:default", version: "1.0.0", model: "model.vrm", idle: { variations: [] }, actions: [], bindings: [], expressions: [], grants: { actions: [], expressions: [] } })).rejects.toThrow("直播");
  const count = requests.length, stopping = service.releaseLive(true);
  await acknowledge("live-stop", count); await acknowledge("session-reset", count); await stopping;
  expect(service.status.live).toBe(false); expect(service.status.binding).toEqual(binding); expect(service.status.voice?.desired).toBe(true);
});

async function launch(capabilities: AvatarCapabilities = {
  actions: [{ id: "wave", key: "wave", label: "挥手", durationSeconds: 2.4 }],
  expressions: ["neutral", "happy"],
}, microphoneOnStartup?: () => boolean, whitelist?: { actions: string[]; expressions: string[] }, programActionIds?: string[]) {
  const { actions, expressions } = capabilities;
  const expressionOptions = capabilities.expressionOptions ?? expressions.filter(key => key !== "neutral")
    .map(key => ({ key, name: key, description: key }));
  capabilities = { ...capabilities, expressionOptions };
  const grants = whitelist ?? {
    actions: actions.flatMap(a => a.key ? [a.key] : []),
    expressions: expressionOptions.map(e => e.key),
  };
  fixture.pipe = "";
  const service = new AvatarService(
    process.execPath,
    ".test-dist/avatar-service",
    microphoneOnStartup,
  );
  instances.push(service);
  service.configurePackages(() => ({
    descriptorVersion: 1, id: "fixture", version: "1.0.0", model: "model.vrm",
    idle: { variations: [] }, actions: actions.flatMap(action => action.key ? [{
      id: action.id, key: action.key, name: action.label, description: "", playback: { kind: "oneShot" as const, motion: "gesture.vrma" },
    }] : []), bindings: [], grants, ...(programActionIds && { programActionIds }),
    expressions: expressionOptions.map(e => ({ ...e, source: e.key })),
  }));
  const startup = service.start(binding);
  await vi.waitFor(() => expect(fixture.pipe).not.toBe(""));
  const socket = connect(`\\\\.\\pipe\\${fixture.pipe}`);
  sockets.push(socket);
  await once(socket, "connect");
  socket.write(JSON.stringify({ type: "hello", protocol: AVATAR_PROTOCOL, connectionId: fixture.connectionId }) + "\n");
  socket.setEncoding("utf8");
  const requests: {
    id: string;
    operation: string;
    selectionId?: string;
    value: string;
    type?: string;
    event?: UIMessageChunk;
    toolCallId?: string;
    runId?: string;
    dialogueId?: string;
  }[] = [];
  let buffer = "";
  socket.on("data", (chunk) => {
    buffer += chunk;
    let end: number;
    while ((end = buffer.indexOf("\n")) >= 0) {
      const request = JSON.parse(buffer.slice(0, end));
      if (request.type !== "binding") requests.push(request);
      buffer = buffer.slice(end + 1);
    }
  });
  socket.write(
    JSON.stringify({
      type: "ready", instanceId: initialInstance,
      capabilities,
    }) + "\n",
  );
  await startup;
  const tools = service.createTools(binding, new AbortController().signal);
  const callCounts = new Map<string, number>();
  const invoke = async (name: string, input: unknown) => {
    const target = tools[name]!;
    const parsed = await asSchema(target.inputSchema).validate!(input);
    if (!parsed.success) throw parsed.error;
    const count = (callCounts.get(name) ?? 0) + 1;
    callCounts.set(name, count);
    return target.execute!(parsed.value, {
        toolCallId: count === 1 ? name : `${name}-${count}`,
        messages: [],
        context: undefined,
      });
  };
  return { service, socket, requests, tools, invoke };
}

describe("Unity local control bridge", () => {
  it("keeps world controls manual even when tools were created on stage", async () => {
    const { service, socket, invoke, requests } = await launch();
    async function present(sceneType: "stage" | "world") {
      socket.write(JSON.stringify({
        type: "presentation", sceneType, backgroundId: "apricot-room", modelName: "", modelPath: "",
        loading: false, affect: "neutral", action: "", gaze: "none", outline: false, error: "",
        referenceWidth: 1, referenceHeight: 1,
      }) + "\n");
      await vi.waitFor(() => expect(service.presentation?.sceneType).toBe(sceneType));
    }
    await present("world");
    expect(service.createTools(binding, new AbortController().signal)).toEqual({});
    await expect(invoke("avatar_perform", { steps: [{ at: "start", action: "action:wave" }] })).rejects.toThrow("手动控制");
    expect(requests.some(request => request.operation === "performance")).toBe(false);
    await present("stage");
    expect(service.createTools(binding, new AbortController().signal).avatar_perform).toBeDefined();
  });

  it("exposes only granted actions, performances and named expressions, including at execution", async () => {
    const { tools, invoke, socket, requests, service } = await launch({
      actions: [
        { id: "1", key: "wave", label: "招手" },
        { id: "2", key: "stop-left", label: "内部收步" },
        { id: "3", key: "song", label: "歌曲", kind: "performance" },
        { id: "4", key: "secret", label: "隐藏演出", kind: "performance" },
      ],
      expressions: ["neutral", "shy", "secret-face"],
      expressionOptions: [
        { key: "shy", name: "害羞", description: "受到表扬" },
        { key: "secret-face", name: "隐藏表情", description: "私有" },
      ],
    }, undefined, { actions: ["wave", "song"], expressions: ["shy"] }, ["2"]);
    expect(service.desktopCapabilities?.actions.map(action => action.id)).toEqual(["1", "3"]);
    await expect(service.desktopCommand("desktop-action", "2")).rejects.toThrow("未启用");
    await expect(service.desktopCommand("desktop-action", "4")).rejects.toThrow("未启用");
    expect(requests).toHaveLength(0);
    expect(service.desktopCapabilities?.expressions).toContain("secret-face");
    expect(tools.avatar_perform!.description).toContain("受到表扬");
    expect(tools.avatar_play!.description).toContain("歌曲");
    for (const tool of [tools.avatar_perform!, tools.avatar_play!]) {
      expect(JSON.stringify([tool.description, await asSchema(tool.inputSchema).jsonSchema]))
        .not.toMatch(/secret|stop-left|内部收步|私有|隐藏/);
    }
    const context = { toolCallId: "unchecked", messages: [], context: undefined };
    for (const step of [{ action: "action:stop-left" }, { expression: "secret-face" }, { expression: "happy" }])
      await expect(tools.avatar_perform!.execute!({ steps: [{ at: "start", ...step }] }, context)).rejects.toThrow();
    await expect(tools.avatar_play!.execute!({ action: "action:secret" }, context)).rejects.toThrow();
    const run = invoke("avatar_perform", { steps: [{ at: "start", action: "action:wave", expression: "shy" }] });
    await vi.waitFor(() => expect(requests).toHaveLength(1));
    expect(JSON.parse(requests[0]!.value).steps[0]).toMatchObject({ action: "1", expression: "shy" });
    socket.write(JSON.stringify({ type: "result", id: requests[0]!.id, ok: true }) + "\n");
    await expect(run).resolves.toMatchObject({ status: "accepted" });
    socket.write(JSON.stringify({ type: "ready", instanceId: initialInstance, capabilities: {
      actions: [], expressions: ["neutral"], expressionOptions: [],
    } }) + "\n");
    await vi.waitFor(() => expect(service.createTools(binding, new AbortController().signal)).toEqual({}));
    await expect(invoke("avatar_perform", { steps: [{ at: "start", expression: "shy" }] })).rejects.toThrow("连接已改变");
    expect(requests).toHaveLength(1);
  });

  it("validates independent dance messages and distinguishes their real terminal states", () => {
    const event = { type: "dance", id: "00000000-0000-4000-8000-000000000055", actionId: "dance-one", status: "completed" };
    expect(avatarReplySchema.safeParse(event).success).toBe(true);
    for (const invalid of [{ ...event, status: "paused" }, { ...event, id: "not-a-uuid" }, { ...event, actionId: "" }, { ...event, status: 1 }])
      expect(avatarReplySchema.safeParse(invalid).success).toBe(false);
  });
  it("separates dance acceptance from real startup and completion", async () => {
    const { service, socket, requests, tools, invoke } = await launch({ actions: [
      { id: "dance-one", key: "dance-one", label: "月光舞", kind: "performance", durationSeconds: 45 },
      { id: "wave", key: "wave", label: "挥手", kind: "oneShot" },
    ], expressions: ["neutral"] });
    expect(tools.avatar_play?.description).toContain("月光舞");
    expect(tools.avatar_perform?.description).not.toContain("月光舞");
    await expect(invoke("avatar_perform", { steps: [{ at: "start", action: "action:dance-one" }] })).rejects.toThrow();
    const started = vi.fn();
    const run = invoke("avatar_play", { action: "action:dance-one" }).then(result => { started(); return result; });
    await vi.waitFor(() => expect(requests).toHaveLength(1));
    expect(requests[0]).toMatchObject({ operation: "dance", value: "dance-one", toolCallId: "avatar_play" });
    expect(started).not.toHaveBeenCalled();
    expect(service.status.dance).toBeUndefined();
    const id = requests[0]!.id;
    socket.write(JSON.stringify({ type: "result", id, ok: true }) + "\n");
    await expect(run).resolves.toEqual({ status: "accepted", performanceId: id, action: "月光舞" });
    expect(service.getDanceFeedback(binding)).toMatchObject({ state: "accepted", action: "月光舞", actionId: "dance-one" });
    socket.write(JSON.stringify({ type: "dance", id, actionId: "dance-one", status: "preparing" }) + "\n");
    await vi.waitFor(() => expect(service.status.dance?.state).toBe("preparing"));
    socket.write(JSON.stringify({ type: "dance", id, actionId: "dance-one", status: "started" }) + "\n");
    await vi.waitFor(() => expect(service.status.dance?.state).toBe("started"));
    const abort = new AbortController();
    const reader = service.relay(binding, new ReadableStream<UIMessageChunk>({ start(controller) {
      controller.enqueue({ type: "start", messageId: "dance-chat" }); controller.close();
    } }), abort.signal).getReader();
    while (!(await reader.read()).done) { /* finish an unrelated chat generation */ }
    abort.abort();
    await vi.waitFor(() => expect(requests.some(request => request.operation === "drain")).toBe(true));
    expect(service.status.dance?.state).toBe("started");
    expect(requests.filter(request => request.operation === "dance")).toHaveLength(1);
    const drain = requests.find(request => request.operation === "drain")!;
    socket.write(JSON.stringify({ type: "result", id: drain.id, ok: true }) + "\n");
    socket.write(JSON.stringify({ type: "dance", id, actionId: "dance-one", status: "completed" }) + "\n");
    await vi.waitFor(() => expect(service.status.dance?.state).toBe("completed"));
    expect(service.getDanceFeedback({ ...binding, threadId: "other" })).toBeNull();
    await expect(invoke("avatar_control", { performanceId: id, command: "finish" })).rejects.toThrow("不支持 finish");
  });
  it("preserves an immediate dance terminal event that arrives before the startup response", async () => {
    const { service, socket, requests, invoke } = await launch({ actions: [{ id: "dance-one", key: "one", label: "短舞", kind: "performance" }], expressions: [] });
    const run = invoke("avatar_play", { action: "action:one" });
    await vi.waitFor(() => expect(requests).toHaveLength(1));
    const id = requests[0]!.id;
    socket.write(JSON.stringify({ type: "dance", id, actionId: "dance-one", status: "completed" }) + "\n");
    socket.write(JSON.stringify({ type: "result", id, ok: true }) + "\n");
    await expect(run).resolves.toMatchObject({ status: "accepted", action: "短舞" });
    expect(service.status.dance?.state).toBe("completed");
  });
  it("keeps a dispatched dance independent of chat abortion, but rejects an already-aborted call", async () => {
    const { service, socket, requests } = await launch({ actions: [{ id: "dance-one", key: "one", label: "短舞", kind: "performance" }], expressions: [] });
    const cancelled = new AbortController(); cancelled.abort(new Error("聊天已取消。"));
    const executeCancelled = service.createTools(binding, cancelled.signal).avatar_play!.execute!;
    await expect(executeCancelled({ action: "action:one" }, { toolCallId: "cancelled-dance", messages: [], context: undefined })).rejects.toThrow("聊天已取消");
    expect(requests).toHaveLength(0);
    const controller = new AbortController();
    const execute = service.createTools(binding, controller.signal).avatar_play!.execute!;
    const run = execute({ action: "action:one" }, { toolCallId: "independent-dance", messages: [], context: undefined });
    await vi.waitFor(() => expect(requests).toHaveLength(1));
    const id = requests[0]!.id;
    controller.abort(new Error("聊天已取消。"));
    expect(service.status.dance).toBeUndefined();
    socket.write(JSON.stringify({ type: "result", id, ok: true }) + "\n");
    await expect(run).resolves.toMatchObject({ status: "accepted", action: "短舞" });
    expect(service.getDanceFeedback(binding)).toMatchObject({ state: "accepted", performanceId: id });
    socket.write(JSON.stringify({ type: "dance", id, actionId: "dance-one", status: "completed" }) + "\n");
    await vi.waitFor(() => expect(service.getDanceFeedback(binding)?.state).toBe("completed"));
    expect(requests).toHaveLength(1);
  });
  it("reports a refused dance and a later playback failure without inventing completion", async () => {
    const { service, socket, requests, invoke } = await launch({ actions: [{ id: "dance-one", key: "one", label: "测试舞蹈", kind: "performance" }], expressions: [] });
    const refused = invoke("avatar_play", { action: "action:one" });
    const rejection = expect(refused).rejects.toThrow("伴奏读取失败");
    await vi.waitFor(() => expect(requests).toHaveLength(1));
    socket.write(JSON.stringify({ type: "result", id: requests[0]!.id, ok: false, error: "伴奏读取失败" }) + "\n");
    await rejection;
    expect(service.getDanceFeedback(binding)).toMatchObject({ state: "failed", error: "伴奏读取失败" });
    const run = invoke("avatar_play", { action: "action:one" });
    await vi.waitFor(() => expect(requests).toHaveLength(2));
    const id = requests[1]!.id;
    socket.write(JSON.stringify({ type: "result", id, ok: true }) + "\n");
    await run;
    socket.write(JSON.stringify({ type: "dance", id, actionId: "unrelated", status: "completed" }) + "\n");
    await new Promise(resolve => setTimeout(resolve, 20));
    expect(service.status.dance?.state).toBe("accepted");
    socket.write(JSON.stringify({ type: "dance", id, actionId: "dance-one", status: "failed", error: "动作播放失败" }) + "\n");
    await vi.waitFor(() => expect(service.getDanceFeedback(binding)).toMatchObject({ state: "failed", error: "动作播放失败" }));
  });
  it("turns an interrupted dance into failure and prevents old session events from leaking", async () => {
    const { service, socket, requests, invoke } = await launch({ actions: [{ id: "dance-one", key: "one", label: "测试舞蹈", kind: "performance" }], expressions: [] });
    const run = invoke("avatar_play", { action: "action:one" });
    await vi.waitFor(() => expect(requests).toHaveLength(1));
    const id = requests[0]!.id;
    socket.write(JSON.stringify({ type: "result", id, ok: true }) + "\n");
    await run;
    const next = { ...binding, threadId: "next-thread" };
    const switched = service.start(next);
    await vi.waitFor(() => expect(requests.some(request => request.operation === "bind-thread")).toBe(true));
    const reset = requests.find(request => request.operation === "bind-thread")!;
    socket.write(JSON.stringify({ type: "result", id: reset.id, ok: true }) + "\n");
    await switched;
    socket.write(JSON.stringify({ type: "dance", id, actionId: "dance-one", status: "completed" }) + "\n");
    await new Promise(resolve => setTimeout(resolve, 20));
    expect(service.getDanceFeedback(next)).toBeNull();
    const tools = service.createTools(next, new AbortController().signal);
    const execute = tools.avatar_play!.execute!;
    const again = execute({ action: "action:one" }, { toolCallId: "next-dance", messages: [], context: undefined });
    await vi.waitFor(() => expect(requests.filter(request => request.operation === "dance")).toHaveLength(2));
    const last = requests.filter(request => request.operation === "dance").at(-1)!;
    socket.write(JSON.stringify({ type: "result", id: last.id, ok: true }) + "\n");
    await again;
    const listener = vi.fn(); service.subscribe(listener);
    socket.end();
    await vi.waitFor(() => expect(service.status.phase).toBe("error"));
    expect(service.getDanceFeedback(next)).toMatchObject({ state: "failed", error: "Unity 已断开。" });
    expect(listener).toHaveBeenCalledWith(expect.objectContaining({ dance: expect.objectContaining({ state: "failed" }) }));
  });
  it("lets the native Agent correct an action name misused as an expression without executing the invalid performance", async () => {
    const { tools, requests, socket } = await launch({
      actions: [
        { id: "system.confused", label: "疑惑", key: "confused", semantic: "confused", kind: "loop" },
        { id: "shake-head-02", label: "摇头 2", key: "ShakeHead02", kind: "oneShot", layer: "head" },
      ], expressions: ["neutral", "happy", "relaxed", "sad", "angry", "surprised"],
    });
    let step = 0;
    const model = new MockLanguageModelV4({ doStream: async () => ({ stream: new ReadableStream({ start(controller) {
      step += 1;
      if (step <= 2) controller.enqueue({ type: "tool-call", toolCallId: `performance-${step}`, toolName: "avatar_perform", input: JSON.stringify({ steps: [
        { at: "start", action: "action:confused", expression: step === 1 ? "confused" : "neutral" },
        { at: "sentence", sentence: 2, action: "action:ShakeHead02", expression: "neutral" },
      ] }) });
      else {
        controller.enqueue({ type: "text-start", id: "reply" });
        controller.enqueue({ type: "text-delta", id: "reply", delta: "测试完成" });
        controller.enqueue({ type: "text-end", id: "reply" });
      }
      controller.enqueue({ type: "finish", finishReason: { unified: step <= 2 ? "tool-calls" : "stop", raw: undefined },
        usage: { inputTokens: { total: 1, noCache: 1, cacheRead: undefined, cacheWrite: undefined }, outputTokens: { total: 1, text: 1, reasoning: undefined } } });
      controller.close();
    } }) }) });
    const result = await new ToolLoopAgent({ model, tools }).stream({ prompt: "验证动作与表情的独立校验及错误恢复。" });
    const text = result.text;
    await vi.waitFor(() => expect(requests).toHaveLength(1));
    const command = requests[0]!;
    expect(command.toolCallId).toBe("performance-2");
    expect(JSON.parse(command.value).steps).toEqual([
      { at: "start", action: "system.confused", expression: "neutral" },
      { at: "sentence", sentence: 2, action: "shake-head-02", expression: "neutral" },
    ]);
    expect(JSON.stringify(model.doStreamCalls[1]?.prompt)).toContain("Invalid option");
    socket.write(JSON.stringify({ type: "result", id: command.id, ok: true }) + "\n");
    await expect(text).resolves.toBe("测试完成");
    expect(model.doStreamCalls).toHaveLength(3);
    expect(requests).toHaveLength(1);
  });
  it("exposes expression selection without model-authored node identifiers or weights", () => {
    const schema = z.toJSONSchema(avatarStepSchema);
    expect(schema).toHaveProperty("properties.expression");
    expect(schema).not.toHaveProperty("properties.id");
    expect(schema).not.toHaveProperty("properties.intensity");
  });
  it("starts with JsonUtility empty optional identifiers and routes the correct semantic or custom action", async () => {
    const customId = "22222222-2222-4222-8222-222222222222";
    const { service, invoke, socket, requests } = await launch({
      actions: [
        { id: "system.nod", label: "点头", kind: "oneShot", layer: "head", key: "nod", semantic: "nod" },
        { id: customId, label: "点头 2", kind: "oneShot", layer: "head", key: "Nod02", semantic: "" },
      ], expressions: ["neutral"],
    });
    expect(service.status.phase).toBe("ready");
    expect(service.desktopCapabilities?.actions.map(a => [a.key, a.semantic])).toEqual([["nod", "nod"], ["Nod02", null]]);
    for (const [selector, id] of [["action:nod", "system.nod"], ["action:Nod02", customId]]) {
      const action = invoke("avatar_perform", { steps: [{ at: "start", action: selector }] });
      await vi.waitFor(() => expect(requests.some(r => r.operation === "performance" && JSON.parse(r.value).steps[0].action === id)).toBe(true));
      const request = requests.find(r => r.operation === "performance" && JSON.parse(r.value).steps[0].action === id)!;
      socket.write(JSON.stringify({ type: "result", id: request.id, ok: true, error: "" }) + "\n");
      await action;
      socket.write(JSON.stringify({ type: "performance", performance: { performanceId: request.id, toolCallId: "avatar_perform", state: "failed", error: selector + " unavailable", cues: [] } }) + "\n");
      await vi.waitFor(() => expect(service.status.error).toBe(selector + " unavailable"));
      expect(service.status.phase).toBe("ready");
    }
  });
  it("still rejects malformed required identifiers and non-string optional identifiers", () => {
    const action = { id: "system.nod", label: "点头", kind: "oneShot", layer: "head", key: "nod", semantic: "nod" };
    for (const invalid of [{ id: "" }, { label: "" }, { key: 123 }, { semantic: "x".repeat(257) }, { layer: "unknown" }])
      expect(avatarReplySchema.safeParse({ type: "ready", instanceId: initialInstance, capabilities: { actions: [{ ...action, ...invalid }], expressions: [] } }).success).toBe(false);
  });
  it("cancels import preparation in a worker while the active Player stays ready", async () => {
    const { service, requests } = await launch();
    const active = fixture.child!;
    const controller = new AbortController();
    const preparing = service.validatePackage({ descriptorVersion: 1, id: "import", version: "1.0.0", model: "candidate.vrm", idle: { variations: [] }, actions: [], bindings: [], expressions: [], grants: { actions: [], expressions: [] } }, controller.signal);
    const rejected = expect(preparing).rejects.toThrow("cancelled import");
    await vi.waitFor(() => expect(fixture.child).not.toBe(active));
    const worker = fixture.child!;
    controller.abort(new Error("cancelled import"));
    expect(worker.kill).toHaveBeenCalledOnce();
    expect(active.kill).not.toHaveBeenCalled();
    worker.emit("exit", 1);
    await rejected;
    expect(service.status.phase).toBe("ready");
    expect(requests.some(r => r.operation === "validate-package")).toBe(false);
    expect(service.createTools(binding, new AbortController().signal).avatar_perform!.description).toContain("wave");
  });
  it("replaces the action catalog on package switch and rejects tools captured from the old package", async () => {
    const { service, socket, requests, invoke } = await launch();
    const pack = { descriptorVersion: 1 as const, id: "11111111-1111-4111-8111-111111111111", version: "1.0.0", model: "candidate.vrm", idle: { variations: [] }, actions: [{ id: "22222222-2222-4222-8222-222222222222", key: "greet", name: "招手", description: "", playback: { kind: "oneShot" as const, motion: "greet.vrma" } }], bindings: [], expressions: [], grants: { actions: ["greet"], expressions: [] } };
    const switching = service.switchPackage(binding.characterId, pack);
    await confirmSwitch(socket, requests, { actions: [{ id: "22222222-2222-4222-8222-222222222222", key: "greet", label: "招手", description: "问候与告别", durationSeconds: 2 }], expressions: ["neutral"] });
    await switching;
    await expect(invoke("avatar_perform", { steps: [{ at: "start", action: "action:wave" }] })).rejects.toThrow("连接已改变");
    const tools = service.createTools(binding, new AbortController().signal);
    expect(tools.avatar_perform!.description).toContain("问候与告别");
    expect(tools.avatar_perform!.description).not.toContain("wave");
  });
  it("changes only the active package options and keeps the same socket and catalog", async () => {
    const { service, socket, requests } = await launch({ actions: [], expressions: [] });
    const previous = service.activeActionsFor(binding.characterId)!;
    const candidate = { ...previous, options: [{ key: "form", value: "light" }] };
    const epoch = service.captureBinding(binding);
    const updating = service.updateOptions(binding.characterId, previous, candidate);
    await vi.waitFor(() => expect(requests).toHaveLength(1));
    expect(requests[0]!.operation).toBe("update-options");
    expect(JSON.parse(requests[0]!.value)).toEqual({ packageId: previous.id, options: candidate.options });
    socket.write(JSON.stringify({ type: "result", id: requests[0]!.id, ok: true }) + "\n");
    await updating;
    expect(service.captureBinding(binding)).toEqual(epoch);
    expect(service.activeActionsFor(binding.characterId)).toEqual(candidate);
    service.configurePackages(() => candidate);
    await service.start(binding);
    expect(requests).toHaveLength(1);
  });

  it("updates the active partner's grants without resetting the session or reloading the model", async () => {
    const { service, socket, requests } = await launch({ actions: [], expressions: [] });
    const base: import("../src/shared/characterPackages").RuntimeCharacterPackage = {
      descriptorVersion: 1, id: "fixture", version: "1.0.0", model: "model.vrm",
      idle: { variations: [] }, actions: [], bindings: [], expressions: [], grants: { actions: [], expressions: [] },
    };
    const id = "22222222-2222-4222-8222-222222222222";
    const key = "shared-" + id;
    const action = { id, key, name: "挥手", description: "", playback: { kind: "oneShot" as const, motion: "wave.vrma" } };
    const candidate = { ...base, actions: [action], grants: { actions: [key], expressions: [] } };
    const update = service.updateAction(binding.characterId, base, candidate, id);
    await vi.waitFor(() => expect(requests).toHaveLength(1));
    expect(requests[0]!.operation).toBe("update-action");
    expect(JSON.parse(requests[0]!.value)).toEqual({ packageId: base.id, actionId: id, enabled: true, shared: true, action });
    socket.write(JSON.stringify({ type: "ready", instanceId: initialInstance, capabilities: {
      actions: [{ id, key, label: action.name }], expressions: [],
    } }) + "\n");
    socket.write(JSON.stringify({ type: "result", id: requests[0]!.id, ok: true }) + "\n");
    await update;
    expect(service.createTools(binding, new AbortController().signal).avatar_perform?.description).toContain(key);
    service.configurePackages(() => candidate);
    await service.start(binding);
    expect(requests).toHaveLength(1);
  });

  it("revokes only the removed action and retains its files until the Player releases it", async () => {
    const id = "22222222-2222-4222-8222-222222222222";
    const key = "shared-" + id;
    const wave = { id: "1", key: "wave", label: "Wave" };
    const { service, socket, requests, invoke } = await launch({
      actions: [wave, { id, key, label: "Clap" }], expressions: [],
    }, undefined, { actions: ["wave", key], expressions: [] });
    const previous = service.activeActionsFor(binding.characterId)!;
    const candidate = { ...previous, grants: { actions: ["wave"], expressions: [] } };
    const update = service.updateAction(binding.characterId, previous, candidate, id);
    await vi.waitFor(() => expect(requests).toHaveLength(1));
    socket.write(JSON.stringify({ type: "result", id: requests[0]!.id, ok: true }) + "\n");
    await update;
    const cleanup = vi.fn();
    service.afterActionRelease(id, cleanup);
    expect(cleanup).not.toHaveBeenCalled();
    await expect(invoke("avatar_perform", { steps: [{ at: "start", action: "action:" + key }] })).rejects.toThrow("未启用");
    await expect(service.desktopCommand("desktop-action", id)).rejects.toThrow("未启用");
    socket.write(JSON.stringify({ type: "ready", instanceId: initialInstance, capabilities: { actions: [wave], expressions: [] } }) + "\n");
    await vi.waitFor(() => expect(cleanup).toHaveBeenCalledTimes(1));
    const other = invoke("avatar_perform", { steps: [{ at: "start", action: "action:wave" }] });
    await vi.waitFor(() => expect(requests).toHaveLength(2));
    socket.write(JSON.stringify({ type: "result", id: requests[1]!.id, ok: true }) + "\n");
    await expect(other).resolves.toMatchObject({ status: "accepted" });
  });

  it("refreshes shared action and dance grants for another partner on the same package", async () => {
    const { service, socket, requests, invoke, tools } = await launch({
      actions: [{ id: "wave", key: "shared-wave", label: "挥手" },
        { id: "dance", key: "shared-dance", label: "舞蹈", kind: "performance" }],
      expressions: [],
    });
    expect(tools.avatar_play?.description).toContain("shared-dance");
    expect(tools.avatar_perform?.description).toContain("shared-wave");
    service.configurePackages(() => ({
      descriptorVersion: 1, id: "fixture", version: "1.0.0", model: "model.vrm",
      idle: { variations: [] }, actions: [], bindings: [], expressions: [],
      grants: { actions: [], expressions: [] },
    }));
    const other = { ...binding, characterId: "33333333-3333-4333-8333-333333333333" };
    const switching = service.start(other);
    await confirmSwitch(socket, requests, { actions: [], expressions: [] });
    await switching;
    expect(service.createTools(other, new AbortController().signal)).toEqual({});
    await expect(invoke("avatar_perform", { steps: [{ at: "start", action: "action:shared-wave" }] })).rejects.toThrow("连接已改变");
    await expect(invoke("avatar_play", { action: "action:shared-dance" })).rejects.toThrow("连接已改变");
  });

  it("intersects Player reports with the active package even when the Player overreports grants", async () => {
    const { service, socket, requests } = await launch();
    const switching = service.switchPackage(binding.characterId, {
      descriptorVersion: 1, id: "restricted", version: "1.0.0", model: "restricted.vrm",
      idle: { variations: [] }, actions: [], bindings: [],
      expressions: [], grants: { actions: [], expressions: [] },
    });
    await confirmSwitch(socket, requests, {
      actions: [{ id: "one", key: "wave", label: "挥手" }],
      expressions: ["neutral", "shy"],
      expressionOptions: [{ key: "shy", name: "害羞", description: "害羞" }],
    });
    await switching;
    expect(service.createTools(binding, new AbortController().signal)).toEqual({});
    expect(service.desktopCapabilities?.actions).toHaveLength(0);
  });
  it("keeps the Player and old catalog ready when a package candidate fails", async () => {
    const { service, socket, requests } = await launch();
    const switching = service.switchPackage(binding.characterId, { descriptorVersion: 1, id: "11111111-1111-4111-8111-111111111111", version: "1.0.0", model: "bad.vrm", idle: { variations: [] }, actions: [], bindings: [], expressions: [], grants: { actions: [], expressions: [] } });
    const rejected = expect(switching).rejects.toThrow("broken candidate");
    await vi.waitFor(() => expect(requests.some(r => r.operation === "prepare-package")).toBe(true));
    socket.write(JSON.stringify({ type: "result", id: requests.find(r => r.operation === "prepare-package")!.id, ok: false, error: "broken candidate" }) + "\n");
    await rejected; expect(service.status.phase).toBe("ready"); expect(fixture.child!.kill).not.toHaveBeenCalled();
    expect(service.createTools(binding, new AbortController().signal).avatar_perform!.description).toContain("wave");
  });
  it("reports model startup failures immediately and releases the Player", async () => {
    fixture.pipe = "";
    const service = new AvatarService(process.execPath, ".test-dist/avatar-service");
    instances.push(service);
    const startup = service.start(binding);
    const rejected = expect(startup).rejects.toThrow("当前仅支持 VRM 1.0");
    await vi.waitFor(() => expect(fixture.pipe).not.toBe(""));
    const socket = connect(`\\\\.\\pipe\\${fixture.pipe}`);
    sockets.push(socket);
    await once(socket, "connect");
  socket.write(JSON.stringify({ type: "hello", protocol: AVATAR_PROTOCOL, connectionId: fixture.connectionId }) + "\n");
    socket.write(JSON.stringify({ type: "startup-error", error: "当前仅支持 VRM 1.0" }) + "\n");
    await rejected;
    expect(service.status).toMatchObject({ phase: "error", error: "当前仅支持 VRM 1.0" });
    expect(fixture.child!.kill).toHaveBeenCalledOnce();
  });

  it("keeps slow synthesis alive after chat closes and accepts the next turn before playback completes", async () => {
    const { service, socket, requests } = await launch();
    let resume!: () => void;
    const gate = new Promise<void>(resolve => { resume = resolve; });
    const generate = vi.fn(async () => {
      await gate;
      return { audio: new Uint8Array([1, 2, 3]), format: "wav", mediaType: "audio/wav" as const,
        cacheHit: false, spokenText: "你好。" };
    });
    service.configureSpeech({ generate });
    const sendTurn = async () => {
      const stream = new ReadableStream<UIMessageChunk>({ start(controller) {
        controller.enqueue({ type: "text-start", id: "text" });
        controller.enqueue({ type: "text-delta", id: "text", delta: "你好。" });
        controller.enqueue({ type: "text-end", id: "text" });
        controller.close();
      } });
      const reader = service.relay(binding, stream, new AbortController().signal).getReader();
      while (!(await reader.read()).done) { /* consume native chat stream */ }
    };
    await sendTurn();
    await sendTurn();
    await vi.waitFor(() => expect(requests.filter(request => request.event?.type === "text-start")).toHaveLength(2));
    expect(generate).not.toHaveBeenCalled();
    for (const request of requests.filter(request => request.event?.type === "text-start"))
      socket.write(JSON.stringify({ type: "dialogue-delivery", runId: request.runId, dialogueId: "text", delivery: "spoken" }) + "\n");
    await vi.waitFor(() => expect(generate).toHaveBeenCalledTimes(2));
    expect(requests.some(request => request.type === "dialogue-audio")).toBe(false);
    resume();
    await vi.waitFor(() => expect(requests.filter(request => request.type === "dialogue-audio")).toHaveLength(2));
    const runIds = [...new Set(requests.filter(request => request.type === "event").map(request => request.runId))];
    const audio = runIds.map(runId => requests.find(request => request.type === "dialogue-audio" && request.runId === runId)!);
    const drains = requests.filter(request => request.operation === "drain");
    expect(drains).toHaveLength(2);
    expect(audio[0]!.runId).not.toBe(audio[1]!.runId);
    for (const request of audio) expect(existsSync(request.value)).toBe(true);
    socket.write(JSON.stringify({ type: "result", id: drains[0]!.id, ok: true }) + "\n");
    await vi.waitFor(() => expect(existsSync(audio[0]!.value)).toBe(false));
    expect(existsSync(audio[1]!.value)).toBe(true);
    socket.write(JSON.stringify({ type: "result", id: drains[1]!.id, ok: true }) + "\n");
    await vi.waitFor(() => expect(existsSync(audio[1]!.value)).toBe(false));
  });

  it.each([false, true])("always enables desktop dialogue speech without a browser preference (failure=%s)", async (failed) => {
    const { service, socket, requests } = await launch();
    service.setVoiceDesired(true);
    const generate = vi.fn(async () => ({ audio: new Uint8Array([1, 2, 3]), format: "wav" as const,
      mediaType: "audio/wav" as const, cacheHit: false, spokenText: "你好。" }));
    if (failed) generate.mockRejectedValueOnce(new SpeechServiceError("not-configured", "请设置默认音色。"));
    const onSpeechError = vi.fn();
    service.onSpeechError = onSpeechError;
    service.configureSpeech({ generate });
    const chunks: UIMessageChunk[] = [
      { type: "text-start", id: "dialogue" },
      { type: "text-delta", id: "dialogue", delta: "你好。" },
      { type: "text-end", id: "dialogue" },
    ];
    const relay = () => service.relay(binding, new ReadableStream<UIMessageChunk>({ start(controller) {
      chunks.forEach(chunk => controller.enqueue(chunk));
      controller.close();
    } }), new AbortController().signal).getReader();
    const reader = relay();
    for (const chunk of chunks) expect((await reader.read()).value).toEqual(chunk);
    await vi.waitFor(() => expect(requests.some(request => request.event?.type === "text-start")).toBe(true));
    expect(generate).not.toHaveBeenCalled();
    socket.write(JSON.stringify({ type: "dialogue-delivery", runId: requests[0]!.runId, dialogueId: "dialogue", delivery: "spoken" }) + "\n");
    await vi.waitFor(() => expect(requests).toContainEqual(expect.objectContaining({
      type: "dialogue-audio", dialogueId: "dialogue", failed, text: "你好。",
    })));
    expect(generate).toHaveBeenCalledExactlyOnceWith(binding.characterId, "你好。", expect.any(AbortSignal), true, expect.any(Function));
    if (failed) expect(onSpeechError).toHaveBeenCalledExactlyOnceWith("桌宠语音合成失败：请设置默认音色。");
    else expect(onSpeechError).not.toHaveBeenCalled();
    expect(requests.filter(request => request.type === "event")).toEqual(
      chunks.map(event => expect.objectContaining({ event, speechEnabled: true })),
    );
    expect((await reader.read()).done).toBe(true);
    await vi.waitFor(() => expect(requests.some(request => request.operation === "drain")).toBe(true));
    const drain = requests.find(request => request.operation === "drain")!;
    socket.write(JSON.stringify({ type: "result", id: drain.id, ok: true }) + "\n");
    await vi.waitFor(() => expect(service.status).toMatchObject({ phase: "ready", error: null, busy: false, voice: { desired: true, error: null } }));
    if (failed) {
      const next = relay();
      while (!(await next.read()).done) { /* consume the next reply */ }
      await vi.waitFor(() => expect(requests.filter(request => request.type === "run-start")).toHaveLength(2));
      const runId = requests.filter(request => request.type === "run-start")[1]!.runId;
      socket.write(JSON.stringify({ type: "dialogue-delivery", runId, dialogueId: "dialogue", delivery: "spoken" }) + "\n");
      await vi.waitFor(() => expect(requests).toContainEqual(expect.objectContaining({
        type: "dialogue-audio", runId, dialogueId: "dialogue", failed: false,
      })));
      expect(generate).toHaveBeenCalledTimes(2);
      expect(onSpeechError).toHaveBeenCalledTimes(1);
      expect(service.status.error).toBeNull();
    }
  });

  it("does not synthesize dialogue for a different conversation", async () => {
    const { service, requests } = await launch();
    const generate = vi.fn();
    service.configureSpeech({ generate });
    const input = new ReadableStream<UIMessageChunk>({ start(controller) { controller.close(); } });
    expect(service.relay({ ...binding, threadId: "other" }, input, new AbortController().signal)).toBe(input);
    expect(generate).not.toHaveBeenCalled();
    expect(requests).toHaveLength(0);
  });

  it.each([true, false])("keeps chat-only text intact without creating TTS or audio, admission before text-end=%s", async (early) => {
    const { service, socket, requests } = await launch();
    const generate = vi.fn(); service.configureSpeech({ generate });
    let input!: ReadableStreamDefaultController<UIMessageChunk>;
    const reader = service.relay(binding, new ReadableStream<UIMessageChunk>({ start(controller) { input = controller; } }), new AbortController().signal).getReader();
    input.enqueue({ type: "text-start", id: "quiet" });
    expect((await reader.read()).value).toEqual({ type: "text-start", id: "quiet" });
    await vi.waitFor(() => expect(requests.some(request => request.event?.type === "text-start")).toBe(true));
    const runId = requests[0]!.runId;
    const admit = () => socket.write(JSON.stringify({ type: "dialogue-delivery", runId, dialogueId: "quiet", delivery: "chat-only" }) + "\n");
    if (early) admit();
    const chunks: UIMessageChunk[] = [{ type: "text-delta", id: "quiet", delta: "这段回复仍在聊天中。" }, { type: "text-end", id: "quiet" }];
    for (const chunk of chunks) { input.enqueue(chunk); expect((await reader.read()).value).toEqual(chunk); }
    if (!early) admit();
    // A duplicate/late permission must not promote already suppressed text.
    socket.write(JSON.stringify({ type: "dialogue-delivery", runId, dialogueId: "quiet", delivery: "spoken" }) + "\n");
    input.close(); await reader.read();
    await vi.waitFor(() => expect(requests.some(request => request.operation === "drain")).toBe(true));
    const drain = requests.find(request => request.operation === "drain")!;
    socket.write(JSON.stringify({ type: "result", id: drain.id, ok: true }) + "\n");
    await vi.waitFor(() => expect(service.status.busy).toBe(false));
    expect(generate).not.toHaveBeenCalled();
    expect(requests.some(request => request.type === "dialogue-audio")).toBe(false);
  });

  it("deduplicates a dance call, rejects mismatched duplicates and lets dance-only characters stop it", async () => {
    const { service, socket, requests, tools } = await launch({ actions: [
      { id: "dance-one", key: "one", label: "舞蹈", kind: "performance" },
      { id: "dance-two", key: "two", label: "另一支舞", kind: "performance" },
    ], expressions: [] });
    const context = { toolCallId: "same-call", messages: [], context: undefined };
    const first = tools.avatar_play!.execute!({ action: "action:one" }, context);
    const duplicate = tools.avatar_play!.execute!({ action: "action:one" }, context);
    await vi.waitFor(() => expect(requests).toHaveLength(1));
    const id = requests[0]!.id;
    socket.write(JSON.stringify({ type: "result", id, ok: true }) + "\n");
    expect(await first).toEqual(await duplicate);
    await expect(tools.avatar_play!.execute!({ action: "action:two" }, context)).rejects.toThrow("参数不一致");
    expect(requests).toHaveLength(1);
    expect(service.canPlayManualSpeech).toBe(false);
    const stop = tools.avatar_control!.execute!({ performanceId: id, command: "cancel" }, { ...context, toolCallId: "stop-call" });
    await vi.waitFor(() => expect(requests).toHaveLength(2));
    expect(requests[1]).toMatchObject({ operation: "dance-cancel", value: id });
    socket.write(JSON.stringify({ type: "dance", id, actionId: "dance-one", status: "cancelled" }) + "\n");
    socket.write(JSON.stringify({ type: "result", id: requests[1]!.id, ok: true }) + "\n");
    await stop;
    expect(service.canPlayManualSpeech).toBe(true);
    socket.write(JSON.stringify({ type: "dance", id, actionId: "dance-one", status: "started" }) + "\n");
    await vi.waitFor(() => expect(service.status.dance?.state).toBe("cancelled"));
    await expect(tools.avatar_control!.execute!({ performanceId: "00000000-0000-4000-8000-000000000099", command: "cancel" }, context)).rejects.toThrow("不属于");
  });

  it("plays trusted audio, forwards start, and removes its temporary file after completion", async () => {
    const { service, socket, requests } = await launch();
    const started = vi.fn();
    const playback = service.playSpeech(binding, {
      audio: new Uint8Array([1, 2, 3]), format: "wav", mediaType: "audio/wav", cacheHit: true,
    }, new AbortController().signal, started);
    await vi.waitFor(() => expect(requests).toHaveLength(1));
    const request = requests[0]!;
    expect(request.operation).toBe("speech");
    expect([...readFileSync(request.value)]).toEqual([1, 2, 3]);
    socket.write(JSON.stringify({ type: "speech", id: request.id, status: "started", error: null }) + "\n");
    await vi.waitFor(() => expect(started).toHaveBeenCalledOnce());
    socket.write(JSON.stringify({ type: "speech", id: request.id, status: "completed", error: null }) + "\n");
    await expect(playback).resolves.toBe(true);
    expect(existsSync(request.value)).toBe(false);
  });

  it("cancels only the matching speech without stopping the avatar", async () => {
    const { service, socket, requests } = await launch();
    const controller = new AbortController();
    const playback = service.playSpeech(binding, {
      audio: new Uint8Array([1]), format: "wav", mediaType: "audio/wav", cacheHit: false,
    }, controller.signal, () => {});
    const rejected = expect(playback).rejects.toThrow();
    await vi.waitFor(() => expect(requests).toHaveLength(1));
    controller.abort();
    await vi.waitFor(() => expect(requests).toHaveLength(2));
    expect(requests[1]!.operation).toBe("speech-stop");
    expect(requests[1]!.value).toBe(requests[0]!.id);
    socket.write(JSON.stringify({ type: "speech", id: requests[0]!.id, status: "cancelled" }) + "\n");
    await rejected;
    expect(service.status.phase).toBe("ready");
    expect(existsSync(requests[0]!.value)).toBe(false);
  });


  it("closes chat before Unity finishes playback and detaches the generation signal", async () => {
    const { service, socket, requests } = await launch();
    expect(
      service.createTools(binding, new AbortController().signal),
    ).not.toHaveProperty("speak");
    const chunks: UIMessageChunk[] = [
      { type: "start", messageId: "message" },
      { type: "start-step" },
      { type: "reasoning-start", id: "reason" },
      { type: "reasoning-delta", id: "reason", delta: "private reasoning" },
      { type: "reasoning-end", id: "reason" },
      { type: "text-start", id: "text" },
      { type: "text-delta", id: "text", delta: "你好🌸" },
      { type: "text-end", id: "text" },
      {
        type: "tool-input-available",
        toolCallId: "action",
        toolName: "avatar_perform",
        input: { steps: [{ at: "start", action: "action:wave" }] },
      },
      {
        type: "tool-output-available",
        toolCallId: "action",
        output: { completed: true },
      },
      { type: "finish-step" },
      { type: "finish", finishReason: "stop" },
    ];
    let source!: ReadableStreamDefaultController<UIMessageChunk>;
    const input = new ReadableStream<UIMessageChunk>({
      start(controller) {
        source = controller;
      },
    });
    const lifetime = new AbortController();
    const reader = service.relay(binding, input, lifetime.signal).getReader();
    for (const chunk of chunks) {
      source.enqueue(chunk);
      expect((await reader.read()).value).toEqual(chunk);
    }
    const sent = [chunks[5], chunks[6], chunks[7],
      { type: "tool-input-available", toolCallId: "action", toolName: "avatar_perform" },
      { type: "finish-step" }, { type: "finish" }];
    await vi.waitFor(() => expect(requests.filter(r => r.type === "event").map(r => r.event)).toEqual(sent));
    expect(JSON.stringify(requests)).not.toContain("private reasoning");
    // Observing the tool request must never execute the action twice.
    expect(requests.every((r) => r.type === "run-start" || r.type === "event" || r.type === "dialogue-text")).toBe(true);
    expect(service.status.busy).toBe(true);
    source.close();
    let closed = false;
    const done = reader.read().then((result) => {
      closed = result.done;
    });
    await vi.waitFor(() => expect(requests.at(-1)?.operation).toBe("drain"));
    await done;
    expect(closed).toBe(true);
    lifetime.abort();
    await new Promise(resolve => setImmediate(resolve));
    expect(requests.some(request => request.operation === "run-cancel")).toBe(false);
    socket.write(
      JSON.stringify({ type: "result", id: requests.at(-1)!.id, ok: true }) +
        "\n",
    );
    expect(service.status.phase).toBe("ready");
  });

  it("keeps chat output available after Unity disconnects", async () => {
    const { service, socket } = await launch();
    let source!: ReadableStreamDefaultController<UIMessageChunk>;
    const input = new ReadableStream<UIMessageChunk>({
      start(controller) {
        source = controller;
      },
    });
    const reader = service
      .relay(binding, input, new AbortController().signal)
      .getReader();
    socket.end();
    await vi.waitFor(() => expect(service.status.phase).toBe("error"));
    source.enqueue({ type: "text-delta", id: "text", delta: "继续回复" });
    source.close();
    expect((await reader.read()).value).toEqual({
      type: "text-delta",
      id: "text",
      delta: "继续回复",
    });
    expect((await reader.read()).done).toBe(true);
  });

  it("accepts one correlated performance and publishes actual failure separately", async () => {
    const { service, socket, requests, invoke, tools } = await launch();
    expect(service.createTools({ ...binding, threadId: "other" }, new AbortController().signal)).toEqual({});
    expect(Object.keys(tools)).toEqual(["avatar_perform", "avatar_control"]);
    const result = invoke("avatar_perform", { steps: [
      // An obsolete weight in a model's existing context cannot weaken the expression.
      { at: "start", action: "action:wave", expression: "happy", intensity: .5, sentence: null },
      { at: "after_action", action: null, expression: "neutral", intensity: null, sentence: null },
    ] });
    await vi.waitFor(() => expect(requests).toHaveLength(1));
    const id = requests[0]!.id;
    expect(requests[0]).toMatchObject({ operation: "performance", toolCallId: "avatar_perform" });
    expect(JSON.parse(requests[0]!.value).steps).toEqual([
      { at: "start", action: "wave", expression: "happy" },
      { at: "after_action", action: null, expression: "neutral" },
    ]);
    socket.write(JSON.stringify({ type: "result", id, ok: true }) + "\n");
    await expect(result).resolves.toEqual({ status: "accepted", performanceId: id,
      steps: [{ action: "挥手", expression: "happy" }, { action: undefined, expression: "neutral" }] });
    socket.write(JSON.stringify({ type: "performance", performance: { performanceId: id, toolCallId: "avatar_perform", state: "failed", error: "播放失败", cues: [] } }) + "\n");
    await vi.waitFor(() => expect(service.status.performances?.[0]?.state).toBe("failed"));
    expect(service.status.error).toBe("播放失败");
    expect(service.status.phase).toBe("ready");
    const control = invoke("avatar_control", { performanceId: id, command: "cancel" });
    await vi.waitFor(() => expect(requests).toHaveLength(2));
    expect(requests[1]).toMatchObject({ operation: "performance-cancel", value: id });
    socket.write(JSON.stringify({ type: "result", id: requests[1]!.id, ok: true }) + "\n");
    await control;
    await expect(invoke("avatar_control", { performanceId: "99999999-9999-4999-8999-999999999999", command: "cancel" })).rejects.toThrow("不属于");
  });

  it("rejects invalid dependency graphs and unavailable capabilities before transport", async () => {
    const { invoke, requests } = await launch({ actions: [{ id: "think", key: "think", label: "思考", kind: "loop" }], expressions: ["happy"] });
    const invalid = [
      { steps: [{ at: "start" }] },
      { steps: [{ at: "after_action", action: "action:think" }] },
      { steps: [{ at: "sentence", expression: "happy" }] },
      { steps: [{ at: "start", expression: "happy", sentence: 2 }] },
      { steps: [{ at: "start", expression: "sad" }] },
      { steps: [{ at: "start", action: "missing" }] },
      { steps: [{ at: "start", action: "action:think" }, { at: "after_action", expression: "happy" }] },
    ];
    for (const input of invalid) await expect(invoke("avatar_perform", input)).rejects.toThrow();
    expect(requests).toHaveLength(0);
  });

  it("rejects a refused performance without returning an accepted handle", async () => {
    const { socket, requests, invoke } = await launch();
    const result = invoke("avatar_perform", { steps: [{ at: "start", action: "action:wave" }] });
    const failed = expect(result).rejects.toThrow("队列已满");
    await vi.waitFor(() => expect(requests).toHaveLength(1));
    socket.write(JSON.stringify({ type: "result", id: requests[0]!.id, ok: false, error: "队列已满" }) + "\n");
    await failed;
    await expect(invoke("avatar_control", { performanceId: requests[0]!.id, command: "finish" })).rejects.toThrow("不属于");
  });

  it("rejects pending work on disconnect and can stop during startup", async () => {
    const { service, socket, invoke } = await launch();
    const failed = expect(
      invoke("avatar_perform", { steps: [{ at: "start", expression: "happy" }] }),
    ).rejects.toThrow("Unity 已断开");
    socket.end();
    await failed;
    expect(service.status.phase).toBe("error");
    const starting = service.start(binding);
    const stopped = expect(starting).rejects.toThrow("桌宠控制已停止");
    service.stop();
    await stopped;
    expect(service.status.phase).toBe("stopped");
  });
});


it("notifies playback failures for Unity-owned dialogue without marking the avatar as failed", async () => {
  const { service, socket, requests } = await launch();
  service.setVoiceDesired(true);
  const input = new ReadableStream<UIMessageChunk>({ start(controller) {
    controller.enqueue({ type: "start", messageId: "message" }); controller.close();
  } });
  const reader = service.relay(binding, input, new AbortController().signal).getReader();
  while (!(await reader.read()).done) { /* consume chat */ }
  await vi.waitFor(() => expect(requests.some(r => r.type === "run-start")).toBe(true));
  const runId = requests.find(r => r.type === "run-start")!.runId;
  const onSpeechError = vi.fn();
  service.onSpeechError = onSpeechError;
  socket.write(JSON.stringify({ type: "speech", runId, id: "00000000-0000-4000-8000-000000000099", status: "failed", error: "播放设备失败" }) + "\n");
  await vi.waitFor(() => expect(onSpeechError).toHaveBeenCalledExactlyOnceWith("播放设备失败"));
  expect(service.status).toMatchObject({ phase: "ready", error: null, voice: { desired: true, error: null } });
});


it("shows bound user subtitles immediately without occupying the playback queue", async () => {
  const { service, requests } = await launch();
  service.showUserSubtitle({ ...binding, threadId: "other" }, "不能串会话");
  service.showUserSubtitle(binding, "   ");
  service.showUserSubtitle(binding, "  你好，桌宠。  ");
  await vi.waitFor(() => expect(requests).toHaveLength(1));
  expect(requests[0]).toEqual({ epoch: service.captureBinding(binding), type: "user-subtitle", text: "你好，桌宠。" });
  expect(service.status.busy).toBe(false);
});

it("keeps the microphone choice on the active connection and reports actual playback state", async () => {
  const { service, socket, requests } = await launch();
  expect(service.status.voice).toEqual({ desired: false, phase: "idle", error: null });
  service.setVoiceDesired(true);
  await vi.waitFor(() => expect(service.status.voice?.desired).toBe(true));
  const input = new ReadableStream<UIMessageChunk>({ start(controller) {
    controller.enqueue({ type: "start", messageId: "message" }); controller.close();
  } });
  const reader = service.relay(binding, input, new AbortController().signal).getReader();
  while (!(await reader.read()).done) { /* consume chat */ }
  await vi.waitFor(() => expect(requests.some(r => r.type === "run-start")).toBe(true));
  const runId = requests.find(r => r.type === "run-start")!.runId;
  socket.write(JSON.stringify({ type: "playback", runId, active: true, state: "playing" }) + "\n");
  await vi.waitFor(() => expect(service.status.playback?.state).toBe("playing"));
  service.controlPlayback(binding, "pause");
  await vi.waitFor(() => expect(requests).toContainEqual({ epoch: service.captureBinding(binding), operation: "voice-pause", value: runId }));
  socket.write(JSON.stringify({ type: "playback", runId, active: true, state: "paused" }) + "\n");
  await vi.waitFor(() => expect(service.status.playback?.state).toBe("paused"));
  service.controlPlayback(binding, "resume");
  await vi.waitFor(() => expect(requests).toContainEqual({ epoch: service.captureBinding(binding), operation: "voice-resume", value: runId }));
});

it("prepares the microphone at startup when the saved preference is enabled", async () => {
  const { service } = await launch(undefined, () => true);
  expect(service.status.voice).toEqual({ desired: true, phase: "preparing", error: null });
});

it("validates capsule move-input commands and forwards window-move-input payloads", async () => {
  const { service, requests } = await launch();
  const parsed = desktopCommandSchema.parse({
    operation: "move-input",
    moveInput: { x: -1, z: 1, sprint: true, walkHeld: false, walkToggleSeq: 2, jumpSeq: 1 },
  });
  expect(() =>
    desktopCommandSchema.parse({
      operation: "move-input",
      moveInput: { x: 2, z: 0, sprint: false, walkHeld: false, walkToggleSeq: 0, jumpSeq: 0 },
    }),
  ).toThrow();
  expect(() =>
    desktopCommandSchema.parse({
      operation: "move-input",
      moveInput: { x: 0, z: 0, sprint: false, walkHeld: false, walkToggleSeq: -1, jumpSeq: 0 },
    }),
  ).toThrow();
  service.sendMoveInput(parsed.moveInput!);
  await vi.waitFor(() => expect(requests).toHaveLength(1));
  expect(requests[0]).toEqual({
    epoch: service.captureBinding(binding), type: "window-move-input",
    value: JSON.stringify(parsed.moveInput),
  });
});

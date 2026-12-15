import {
  useEffect,
  useLayoutEffect,
  useRef,
  useState,
  type ReactNode,
} from "react";
import { createRoot } from "react-dom/client";
import { AVATAR_CAMERA_OPTIONS } from "../../../shared/avatarCamera";
import { AVATAR_BACKGROUND_OPTIONS } from "../../../shared/avatarBackground";
import { initializeRendererDiagnostics } from "../diagnostics";
import {
  ArrowLeft,
  ChevronsLeft,
  ChevronsRight,
  Keyboard,
  LoaderCircle,
  MessageCircle,
  Mic,
  MicOff,
  MoreHorizontal,
  Move,
  RotateCcw,
  Send,
  X,
} from "lucide-react";
import type {
  AvatarDesktopApi,
  DesktopCommand,
  DesktopMoveInput,
  DesktopSnapshot,
} from "../../../shared/avatarDesktop";
import { Button } from "@/components/ui/button";
import { Tabs, TabsIndicator, TabsList, TabsTrigger } from "@/components/ui/tabs";
import {
  ModelSelectorContent,
  ModelSelectorGroup,
  ModelSelectorItem,
  ModelSelectorList,
  ModelSelectorRoot,
  ModelSelectorTrigger,
} from "@/components/model-selector";
import { initializeDevicePreferences } from "../settings/devicePreferences";
import "@fontsource-variable/noto-sans-sc";
import "../styles.css";
import "./style.css";
import { ActionMenu } from "./ActionMenu";
declare global {
  interface Window {
    avatarDesktop: AvatarDesktopApi;
  }
}
const surface = new URLSearchParams(location.search).get("surface");
const command = (operation: DesktopCommand["operation"], value?: string) => {
  void window.avatarDesktop.command({ operation, value });
};
function Icon({
  label,
  children,
  onClick,
  active,
  disabled = false,
}: {
  label: string;
  children: ReactNode;
  onClick: (event: React.MouseEvent<HTMLButtonElement>) => void;
  active?: boolean;
  disabled?: boolean;
}) {
  return (
    <Button
      variant={active ? "default" : "ghost"}
      size="icon"
      aria-label={label}
      aria-pressed={active}
      disabled={disabled}
      onClick={onClick}
    >
      {children}
    </Button>
  );
}
function Choice({
  label,
  value,
  options,
  onChange,
  active,
}: {
  label: string;
  value: string;
  options: { id: string; name: string }[];
  onChange: (value: string) => void;
  active: boolean;
}) {
  const [open, setOpen] = useState(false);
  useLayoutEffect(() => {
    if (!active) setOpen(false);
  }, [active]);
  return (
    <ModelSelectorRoot
      models={options}
      value={value}
      onValueChange={onChange}
      open={active && open}
      onOpenChange={(next) => setOpen(active && next)}
    >
      <ModelSelectorTrigger
        className="desktop-choice-trigger"
        aria-label={label}
      />
      {active && (
        <ModelSelectorContent
          align="end"
          searchable={false}
          className="desktop-choice-content"
        >
          <ModelSelectorList>
            <ModelSelectorGroup>
              {options.map((model) => (
                <ModelSelectorItem key={model.id} model={model} />
              ))}
            </ModelSelectorGroup>
          </ModelSelectorList>
        </ModelSelectorContent>
      )}
    </ModelSelectorRoot>
  );
}
function CapsuleComposer({ open, sessionId }: { open: boolean; sessionId: string | null }) {
  const [text, setText] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const input = useRef<HTMLInputElement>(null);
  const pending = useRef(false);
  useEffect(() => {
    if (open) input.current?.focus();
  }, [open]);
  const submit = async () => {
    if (pending.current || !sessionId || !text.trim()) return;
    pending.current = true;
    setSubmitting(true);
    setError(null);
    try {
      const result = await window.avatarDesktop.submitText({ sessionId, text });
      if (result.error) setError(result.error);
      else setText("");
    } catch {
      setError("暂时无法发送，请稍后重试。");
    } finally {
      pending.current = false;
      setSubmitting(false);
      input.current?.focus();
    }
  };
  return (
    <div className="capsule-composer" inert={!open}>
      <div className="capsule-input-field">
        <input ref={input} aria-label="桌宠消息" placeholder={sessionId ? "想说些什么…" : "正在连接…"}
          value={text} maxLength={20_000} readOnly={submitting} aria-invalid={!!error}
          aria-describedby={error ? "capsule-input-error" : undefined}
          onChange={event => { setText(event.target.value); setError(null); }}
          onKeyDown={event => {
            if (event.key === "Enter" && !event.nativeEvent.isComposing && event.keyCode !== 229) {
              event.preventDefault();
              void submit();
            }
          }} />
        {error && <span id="capsule-input-error" className="capsule-input-error" role="alert">{error}</span>}
      </div>
      <Icon label="发送消息" disabled={!sessionId || !text.trim() || submitting} onClick={() => void submit()}>
        {submitting ? <LoaderCircle className="animate-spin" /> : <Send />}
      </Icon>
    </div>
  );
}
function Desktop() {
  const [state, setState] = useState<DesktopSnapshot>();
  const capsuleRef = useRef<HTMLDivElement>(null);
  const panelRef = useRef<HTMLElement>(null);
  useEffect(() => {
    const exit = (event: KeyboardEvent) => {
      if (event.key !== "Escape" || event.isComposing) return;
      if (state?.inputOpen) {
        event.preventDefault();
        command("input", "close");
        return;
      }
      if (state?.panelPhase && state.panelPhase !== "closed") {
        event.preventDefault();
        command("close-panel");
        return;
      }
      if (state?.adjusting) {
        event.preventDefault();
        command("adjust");
        return;
      }
      if (state?.mode === "immersive") {
        event.preventDefault();
        command("mode", "desktop");
      }
    };
    window.addEventListener("keydown", exit, true);
    return () => window.removeEventListener("keydown", exit, true);
  }, [state?.mode, state?.inputOpen, state?.panelPhase, state?.adjusting]);
  useEffect(() => {
    if (
      surface !== "capsule" ||
      state?.mode !== "immersive" ||
      !state.adjusting ||
      state.inputOpen
    )
      return;
    const keys = new Set([
      "KeyW",
      "KeyA",
      "KeyS",
      "KeyD",
      "ArrowUp",
      "ArrowDown",
      "ArrowLeft",
      "ArrowRight",
      "ShiftLeft",
      "ShiftRight",
      "ControlLeft",
      "ControlRight",
      "Space",
    ]);
    const pressed = new Set<string>();
    let walkToggleSeq = 0;
    let jumpSeq = 0;
    let ctrlDownAt = 0;
    let lastPayload = "";
    const send = () => {
      const x =
        (pressed.has("KeyD") || pressed.has("ArrowRight") ? 1 : 0) -
        (pressed.has("KeyA") || pressed.has("ArrowLeft") ? 1 : 0);
      const z =
        (pressed.has("KeyW") || pressed.has("ArrowUp") ? 1 : 0) -
        (pressed.has("KeyS") || pressed.has("ArrowDown") ? 1 : 0);
      const moveInput: DesktopMoveInput = {
        x,
        z,
        sprint: pressed.has("ShiftLeft") || pressed.has("ShiftRight"),
        walkHeld: pressed.has("ControlLeft") || pressed.has("ControlRight"),
        walkToggleSeq,
        jumpSeq,
      };
      const serialized = JSON.stringify(moveInput);
      if (serialized === lastPayload) return;
      lastPayload = serialized;
      void window.avatarDesktop.command({ operation: "move-input", moveInput });
    };
    const isTextTarget = (target: EventTarget | null) =>
      target instanceof HTMLElement &&
      (target.tagName === "INPUT" ||
        target.tagName === "TEXTAREA" ||
        target.isContentEditable);
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.isComposing || isTextTarget(event.target) || !keys.has(event.code))
        return;
      event.preventDefault();
      if (event.repeat) return;
      const hadCtrl = pressed.has("ControlLeft") || pressed.has("ControlRight");
      pressed.add(event.code);
      if (
        !hadCtrl &&
        (event.code === "ControlLeft" || event.code === "ControlRight")
      ) {
        ctrlDownAt = performance.now();
      }
      if (event.code === "Space") jumpSeq = (jumpSeq + 1) % 1_000_000;
      send();
    };
    const onKeyUp = (event: KeyboardEvent) => {
      if (!keys.has(event.code) || !pressed.has(event.code)) return;
      event.preventDefault();
      pressed.delete(event.code);
      if (
        (event.code === "ControlLeft" || event.code === "ControlRight") &&
        !pressed.has("ControlLeft") &&
        !pressed.has("ControlRight") &&
        performance.now() - ctrlDownAt < 250
      ) {
        walkToggleSeq = (walkToggleSeq + 1) % 1_000_000;
      }
      send();
    };
    const releaseAll = () => {
      if (!pressed.size) return;
      pressed.clear();
      send();
    };
    window.addEventListener("keydown", onKeyDown, true);
    window.addEventListener("keyup", onKeyUp, true);
    window.addEventListener("blur", releaseAll);
    return () => {
      window.removeEventListener("keydown", onKeyDown, true);
      window.removeEventListener("keyup", onKeyUp, true);
      window.removeEventListener("blur", releaseAll);
      releaseAll();
    };
  }, [state?.mode, state?.adjusting, state?.inputOpen]);
  useEffect(() => {
    let receivedUpdate = false;
    const off = window.avatarDesktop.subscribe((snapshot) => {
      receivedUpdate = true;
      setState(snapshot);
    });
    void window.avatarDesktop.getState().then((snapshot) => {
      if (!receivedUpdate) setState(snapshot);
    });
    return () => {
      off();
    };
  }, []);
  useLayoutEffect(() => {
    if (surface !== "panel" || state?.panelPhase !== "preparing") return;
    // The DOM is committed here. Hidden native windows may not receive paint
    // frames; the CSS entry keyframes supply the transparent first frame.
    void window.avatarDesktop.command({
      operation: "panel-ready",
      value: String(state.panelRevision),
    });
  }, [state?.panelPhase, state?.panelRevision]);
  useLayoutEffect(() => {
    if (panelRef.current) panelRef.current.scrollTop = 0;
  }, [state?.panel, state?.panelRevision]);
  useEffect(() => {
    const element = capsuleRef.current;
    if (!element) return;
    const reportSize = () => {
      void window.avatarDesktop.command({
        operation: "capsule-size",
        width: Math.max(
          100,
          Math.min(520, element.getBoundingClientRect().width),
        ),
      });
    };
    const observer = new ResizeObserver(reportSize);
    observer.observe(element);
    // CSS dimensions stay constant when crossing monitors, so ResizeObserver
    // alone cannot refresh the physical window region after a DPI change.
    let resolution: MediaQueryList;
    const watchResolution = () => {
      resolution?.removeEventListener("change", watchResolution);
      resolution = matchMedia(`(resolution: ${devicePixelRatio}dppx)`);
      resolution.addEventListener("change", watchResolution);
      reportSize();
    };
    watchResolution();
    return () => {
      observer.disconnect();
      resolution.removeEventListener("change", watchResolution);
    };
  }, [!!state]);
  if (!state) return null;
  const p = state.presentation,
    ready = state.status.phase === "ready",
    error =
      state.error ||
      state.status.error ||
      state.status.voice?.error ||
      p?.error;
  if (surface === "capsule")
    return (
      <div
        ref={capsuleRef}
        className={`capsule ${state.compact ? "compact" : ""} ${state.inputOpen ? "input-open" : ""}`}
        data-input-anchor={state.inputAnchorRight ? "right" : "left"}
      >
        <Icon
          label={state.inputOpen ? "关闭输入" : state.compact ? "展开" : "收起"}
          onClick={() => state.inputOpen ? command("input", "close") : command("compact")}
        >
          {state.inputOpen ? <X /> : state.compact ? <ChevronsRight /> : <ChevronsLeft />}
        </Icon>
        <span className="capsule-extra" inert={state.compact || state.inputOpen}>
          <Icon label="文本输入" onClick={() => command("input")}>
            <MessageCircle />
          </Icon>
        </span>
        <CapsuleComposer key={state.textSessionId} open={state.inputOpen} sessionId={state.textSessionId} />
        <Icon
          label={state.status.voice?.desired ? "关闭麦克风" : "开启麦克风"}
          disabled={!ready}
          active={!!state.status.voice?.desired}
          onClick={() => command("voice")}
        >
          <span
            className={`voice ${error ? "error" : ""}`}
            style={
              {
                "--level": Math.max(0.12, state.voiceLevel),
              } as React.CSSProperties
            }
          >
            {["preparing", "transcribing", "waiting"].includes(
              state.status.voice?.phase ?? "",
            ) ? (
              <LoaderCircle className="animate-spin" />
            ) : state.status.voice?.desired ? (
              <Mic />
            ) : (
              <MicOff />
            )}
            {state.status.voice?.phase === "recording" && (
              <span className="voice-wave" />
            )}
          </span>
        </Icon>
        <span className="capsule-extra capsule-actions" inert={state.compact || state.inputOpen}>
          {state.status.phase === "error" ? (
            <Icon
              label={`重试：${error ?? "连接失败"}`}
              onClick={() => command("retry")}
            >
              <RotateCcw className="text-destructive" />
            </Icon>
          ) : (
            <Icon
              label={
                ready
                  ? state.mode === "immersive"
                    ? state.adjusting
                      ? "退出角色控制"
                      : "控制角色"
                    : state.adjusting
                      ? "退出位置调整"
                      : "调整位置"
                  : "正在连接"
              }
              disabled={!ready}
              active={state.adjusting}
              onClick={(event) => {
                event.currentTarget.blur();
                command("adjust");
              }}
            >
              {ready ? <Move /> : <LoaderCircle className="animate-spin" />}
            </Icon>
          )}
          <Icon label="更多" onClick={() => command("panel")}>
            <MoreHorizontal />
          </Icon>
        </span>
      </div>
    );
  const affects: Record<string, string> = {
    neutral: "默认",
    happy: "开心",
    angry: "生气",
    sad: "难过",
    relaxed: "放松",
    surprised: "惊讶",
  };
  return (
    <main
      ref={panelRef}
      className="desktop-panel"
      data-phase={state.panelPhase}
      inert={state.panelPhase !== "open"}
    >
      <header>
        {state.panel === "more" && (
          <Icon
            label="重载模型"
            disabled={!ready || !!p?.loading}
            onClick={() => command("reload-model")}
          >
            {p?.loading ? (
              <LoaderCircle className="animate-spin" />
            ) : (
              <RotateCcw />
            )}
          </Icon>
        )}
        <span className="spacer" />
        <Icon label="打开聊天" onClick={() => command("chat")}>
          <MessageCircle />
        </Icon>
        <Icon
          label={state.panel === "more" ? "操作说明" : "返回"}
          onClick={() => command("panel", state.panel === "more" ? "help" : "more")}
        >
          {state.panel === "more" ? <Keyboard /> : <ArrowLeft />}
        </Icon>
        <Icon label="关闭面板" onClick={() => command("close-panel")}>
          <X />
        </Icon>
      </header>
      {error && (
        <p className="desktop-error" role="alert">
          {error}
        </p>
      )}
      {state.panel === "more" ? (
        <>
          <div className="control-row">
            <span>显示模式</span>
            <Tabs className="desktop-segmented" value={state.mode}
              onValueChange={(value) => command("mode", String(value))}>
              <TabsList className="desktop-tabs-list" aria-label="显示模式">
                <TabsIndicator className="desktop-tabs-indicator" />
                <TabsTrigger value="desktop" disabled={!ready}>桌宠</TabsTrigger>
                <TabsTrigger value="immersive" disabled={!ready}>沉浸</TabsTrigger>
              </TabsList>
            </Tabs>
          </div>
          {state.mode === "immersive" && <>
            <div className="control-row">
              <span>视角</span>
              <Choice label="视角" active={state.panelPhase === "open"}
                value={state.cameraView}
                options={AVATAR_CAMERA_OPTIONS.map(option => ({ id: option.value, name: option.label }))}
                onChange={(value) => command("camera-view", value)} />
            </div>
            <div className="control-row">
              <span>背景</span>
              <Choice label="背景" active={state.panelPhase === "open"}
                value={p?.backgroundId ?? state.backgroundId}
                options={AVATAR_BACKGROUND_OPTIONS.map(option => ({ id: option.value, name: option.label }))}
                onChange={(value) => command("background", value)} />
            </div>
          </>}
          <Tabs
            className="expressions"
            value={p?.affect ?? null}
            onValueChange={(value) => {
              if (typeof value === "string") command("affect", value);
            }}
          >
            <TabsList aria-label="表情">
              <TabsIndicator className="desktop-expression-indicator" />
              {(state.capabilities?.expressions ?? []).map((affect) => (
                <TabsTrigger key={affect} value={affect}>
                  <span
                    className={`expression-icon expression-icon-${Object.hasOwn(affects, affect) ? affect : "neutral"}`}
                    aria-hidden="true"
                  />
                  <span className="truncate">{state.capabilities?.expressionOptions?.find(item => item.key === affect)?.name ??
                    (Object.hasOwn(affects, affect) ? affects[affect] : affect)}</span>
                </TabsTrigger>
              ))}
            </TabsList>
          </Tabs>
          <div className="control-row">
            <span>动作</span>
            <ActionMenu
              active={state.panelPhase === "open"}
              value={p?.action || "none"}
              playingIds={p?.playingActions}
              actions={state.capabilities?.actions ?? []}
              onChange={(v) => command("action", v)}
              onStop={(v) => command("action-stop", v)}
            />
          </div>
          <div className="control-row">
            <span>视线追踪</span>
            <Tabs
              className="desktop-segmented"
              value={p?.gaze ?? "none"}
              onValueChange={(v) => command("gaze", v)}
            >
              <TabsList className="desktop-tabs-list" aria-label="视线追踪">
                <TabsIndicator className="desktop-tabs-indicator" />
                <TabsTrigger value="none">无</TabsTrigger>
                <TabsTrigger value="mouse">鼠标</TabsTrigger>
                <TabsTrigger value="camera">镜头</TabsTrigger>
              </TabsList>
            </Tabs>
          </div>
          <div className="control-row">
            <span>描边</span>
            <Tabs
              className="desktop-segmented"
              value={p?.outline ? "soft" : "original"}
              onValueChange={(value) =>
                command("outline", String(value === "soft"))
              }
            >
              <TabsList className="desktop-tabs-list" aria-label="描边">
                <TabsIndicator className="desktop-tabs-indicator" />
                <TabsTrigger value="original">默认</TabsTrigger>
                <TabsTrigger value="soft">柔和</TabsTrigger>
              </TabsList>
            </Tabs>
          </div>
          {state.displays.length > 1 && (
            <div className="control-row">
              <span>角色屏幕</span>
              <Choice
                label="角色屏幕"
                active={state.panelPhase === "open"}
                value={state.selectedDisplay}
                options={state.displays}
                onChange={(v) => command("display", v)}
              />
            </div>
          )}
          <div className="control-row">
            <span>布局</span>
            <Button
              className="desktop-reset-button"
              variant="outline"
              aria-label="重置布局"
              onClick={() => command("reset-layout")}
            >
              <RotateCcw />
              重置
            </Button>
          </div>
        </>
      ) : (
        <div className="shortcuts">
          {((state.mode === "immersive"
            ? [
                ["显示／隐藏控制器", "F1"],
                ["退出控制／沉浸模式", "Esc"],
                ["移动角色", "W A S D"],
                ["突进／持续冲刺", "点按／按住 Shift"],
                ["慢走", "Ctrl"],
                ["跳跃", "Space"],
                ...(["apricot-room", "movement-range"].includes(p?.backgroundId ?? state.backgroundId)
                  ? [["开关自主漫步", "G"], ["前往画面中心地面", "鼠标右键"]]
                  : []),
                ["转动视角", "移动鼠标"],
                ["缩放视角", <span className="mouse-icon mouse-scroll" aria-hidden="true" />, "鼠标滚轮"],
              ]
            : [
                ["显示／隐藏控制器", "F1"],
                ["关闭面板／退出调整", "Esc"],
                ["退出沉浸模式", "Esc"],
                ["旋转角色", <><span className="mouse-icon mouse-left-click" aria-hidden="true" /><Move /></>, "鼠标左键拖动"],
                ["移动角色", <><span className="mouse-icon mouse-middle-click" aria-hidden="true" /><Move /></>, "鼠标中键拖动"],
                ["缩放角色", <span className="mouse-icon mouse-scroll" aria-hidden="true" />, "鼠标滚轮"],
                ["移动控制器", <><span className="mouse-icon mouse-left-click" aria-hidden="true" /><Move /></>, "鼠标左键拖动"],
              ]) as [string, ReactNode, string?][]).map(([label, key, keyLabel]) => (
            <div key={label}>
              <span>{label}</span>
              <kbd aria-label={keyLabel}>{key}</kbd>
            </div>
          ))}
        </div>
      )}
    </main>
  );
}
initializeDevicePreferences();
window.addEventListener("storage", () => initializeDevicePreferences());
document.documentElement.dataset.surface = surface ?? "panel";
createRoot(document.getElementById("root")!, initializeRendererDiagnostics(window.avatarDesktop)).render(<Desktop />);

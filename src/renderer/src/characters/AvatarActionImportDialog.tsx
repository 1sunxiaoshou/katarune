import { useState, type FormEvent } from "react";
import { FileUpIcon, XIcon } from "lucide-react";
import {
  Dialog,
  DialogContent,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { OptionSelect } from "@/components/ui/option-select";
import { Switch } from "@/components/ui/switch";
import { Tabs, TabsIndicator, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { Textarea } from "@/components/ui/textarea";
import { ipcErrorMessage } from "@/lib/ipcErrorMessage";
import type {
  ActionImportFileKind,
  AvatarAction,
  ImportSingleActionRequest,
  PickActionImportFileResult,
} from "../../../shared/characterAssets";

type ImportActionKind = "oneShot" | "loop" | "performance";
type ActionLayer = "body" | "upperBody" | "head";

interface PickedFileRef {
  readonly token: string;
  readonly fileName: string;
}

interface AvatarActionImportDialogProps {
  readonly characterId: string;
  readonly defaultKind?: ImportActionKind;
  readonly onPickFile: (kind: ActionImportFileKind) => Promise<PickActionImportFileResult>;
  readonly onSubmit: (request: ImportSingleActionRequest) => Promise<AvatarAction>;
  readonly onClose: () => void;
}

const LAYER_OPTIONS: readonly { readonly value: ActionLayer; readonly label: string }[] = [
  { value: "body", label: "全身" },
  { value: "upperBody", label: "上半身" },
  { value: "head", label: "头部（叠加）" },
];

export function AvatarActionImportDialog({
  characterId,
  defaultKind = "oneShot",
  onPickFile,
  onSubmit,
  onClose,
}: AvatarActionImportDialogProps): React.JSX.Element {
  const [kind, setKind] = useState<ImportActionKind>(defaultKind);
  const [layer, setLayer] = useState<ActionLayer>("body");
  const [name, setName] = useState("");
  const [description, setDescription] = useState("");
  const [blendSeconds, setBlendSeconds] = useState("0.2");
  const [mountToCharacter, setMountToCharacter] = useState(true);

  const [motionFile, setMotionFile] = useState<PickedFileRef | null>(null);
  const [enterFile, setEnterFile] = useState<PickedFileRef | null>(null);
  const [exitFile, setExitFile] = useState<PickedFileRef | null>(null);
  const [audioFile, setAudioFile] = useState<PickedFileRef | null>(null);
  const [subtitlesFile, setSubtitlesFile] = useState<PickedFileRef | null>(null);
  const [cameraFile, setCameraFile] = useState<PickedFileRef | null>(null);

  const [pickingSlot, setPickingSlot] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const busy = submitting || pickingSlot !== null;

  const pickForSlot = async (
    slot: string,
    fileKind: ActionImportFileKind,
    onPicked: (picked: PickedFileRef) => void,
  ): Promise<void> => {
    if (busy) return;
    setPickingSlot(slot);
    setError(null);
    try {
      const result = await onPickFile(fileKind);
      if (result.canceled || !result.token || !result.fileName) return;
      onPicked({ token: result.token, fileName: result.fileName });
    } catch (pickError) {
      setError(ipcErrorMessage(pickError, "选择文件失败，请重试。"));
    } finally {
      setPickingSlot(null);
    }
  };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>): Promise<void> => {
    event.preventDefault();
    if (busy) return;
    const trimmedName = name.trim();
    const trimmedDescription = description.trim();
    const parsedBlend = Number(blendSeconds);
    if (!motionFile) {
      setError("请选择主动作文件（.vrma 或 .bundle）。");
      return;
    }
    if (!trimmedName) {
      setError("动作名称不能为空。");
      return;
    }
    if (!trimmedDescription) {
      setError("动作描述不能为空。");
      return;
    }
    if (!Number.isFinite(parsedBlend) || parsedBlend < 0 || parsedBlend > 2) {
      setError("混合时长必须在 0 到 2 秒之间。");
      return;
    }
    setSubmitting(true);
    setError(null);
    try {
      await onSubmit({
        requestId: crypto.randomUUID(),
        characterId,
        mountToCharacter,
        name: trimmedName,
        description: trimmedDescription,
        kind,
        ...(kind !== "performance" ? { layer } : {}),
        blendSeconds: parsedBlend,
        motionToken: motionFile.token,
        ...(kind === "loop" && enterFile ? { enterToken: enterFile.token } : {}),
        ...(kind === "loop" && exitFile ? { exitToken: exitFile.token } : {}),
        ...(kind === "performance" && audioFile ? { audioToken: audioFile.token } : {}),
        ...(kind === "performance" && subtitlesFile ? { subtitlesToken: subtitlesFile.token } : {}),
        ...(kind === "performance" && cameraFile ? { cameraToken: cameraFile.token } : {}),
      });
      onClose();
    } catch (submitError) {
      setError(ipcErrorMessage(submitError, "导入动作失败，请重试。"));
    } finally {
      setSubmitting(false);
    }
  };

  const renderFilePickerRow = (options: {
    id: string;
    label: string;
    required?: boolean;
    slot: string;
    fileKind: ActionImportFileKind;
    file: PickedFileRef | null;
    placeholder: string;
    testId: string;
    onSelect: (picked: PickedFileRef) => void;
    onClear?: () => void;
  }) => (
    <div className="character-import-file-row">
      <div className="character-import-file-copy">
        <Label htmlFor={options.id}>
          {options.label}
          {options.required ? " *" : ""}
        </Label>
        <span className="truncate text-xs text-muted-foreground">
          {options.file ? options.file.fileName : options.placeholder}
        </span>
      </div>
      <div className="flex items-center gap-1">
        <Button
          id={options.id}
          type="button"
          variant="outline"
          size="sm"
          disabled={busy}
          data-testid={options.testId}
          onClick={() => void pickForSlot(options.slot, options.fileKind, options.onSelect)}
        >
          <FileUpIcon aria-hidden="true" />
          {options.file ? "更换" : "选择"}
        </Button>
        {options.file && options.onClear ? (
          <Button
            type="button"
            variant="ghost"
            size="icon"
            className="size-8"
            aria-label={`清除${options.label}`}
            disabled={busy}
            onClick={options.onClear}
          >
            <XIcon className="size-3.5" aria-hidden="true" />
          </Button>
        ) : null}
      </div>
    </div>
  );

  return (
    <Dialog
      open
      onOpenChange={(open) => {
        if (!open && !submitting) onClose();
      }}
    >
      <DialogContent
        className="sm:max-w-lg"
        showCloseButton={!submitting}
        data-testid="avatar-action-import-dialog"
      >
        <DialogHeader>
          <DialogTitle>添加动作 / 舞蹈</DialogTitle>
        </DialogHeader>
        <form className="grid gap-4" onSubmit={(event) => void handleSubmit(event)}>
          <div className="grid gap-1.5">
            <Label>动作类型</Label>
            <Tabs
              className="gap-0"
              value={kind}
              onValueChange={(value) => {
                if (value === "oneShot" || value === "loop" || value === "performance") {
                  setKind(value);
                }
              }}
            >
              <TabsList
                aria-label="新动作类型"
                className="relative isolate grid h-8! w-full grid-cols-3 rounded-full bg-primary px-2 py-0.5 text-xs text-primary-foreground dark:bg-muted dark:text-muted-foreground"
              >
                <TabsIndicator className="model-category-indicator" />
                {[
                  ["oneShot", "单次"],
                  ["loop", "循环"],
                  ["performance", "演出 / 舞蹈"],
                ].map(([value, label]) => (
                  <TabsTrigger
                    key={value}
                    value={value}
                    disabled={busy}
                    data-testid={`avatar-action-import-kind-${value}`}
                    className="z-[1] w-full! min-w-0 justify-center! rounded-none px-1.5 text-[10px]! text-primary-foreground/70 hover:text-primary-foreground data-active:bg-transparent! data-active:text-foreground data-active:shadow-none! data-active:hover:text-foreground dark:text-muted-foreground dark:hover:text-foreground dark:data-active:border-transparent! dark:data-active:bg-transparent! dark:data-active:text-background dark:data-active:hover:text-background"
                  >
                    {label}
                  </TabsTrigger>
                ))}
              </TabsList>
            </Tabs>
          </div>

          <div className="grid gap-2 rounded-xl border bg-muted/25 p-3">
            {renderFilePickerRow({
              id: "avatar-action-import-motion",
              label: "主动作文件",
              required: true,
              slot: "motion",
              fileKind: "motion",
              file: motionFile,
              placeholder: "支持 .vrma 或 Unity .bundle",
              testId: "avatar-action-import-pick-motion",
              onSelect: (picked) => {
                setMotionFile(picked);
                if (!name.trim()) {
                  setName(picked.fileName.replace(/\.[^.]+$/, ""));
                }
              },
            })}

            {kind === "loop" ? (
              <>
                {renderFilePickerRow({
                  id: "avatar-action-import-enter",
                  label: "进入段（可选）",
                  slot: "enter",
                  fileKind: "motion",
                  file: enterFile,
                  placeholder: "支持 .vrma 或 .bundle",
                  testId: "avatar-action-import-pick-enter",
                  onSelect: setEnterFile,
                  onClear: () => setEnterFile(null),
                })}
                {renderFilePickerRow({
                  id: "avatar-action-import-exit",
                  label: "退出段（可选）",
                  slot: "exit",
                  fileKind: "motion",
                  file: exitFile,
                  placeholder: "支持 .vrma 或 .bundle",
                  testId: "avatar-action-import-pick-exit",
                  onSelect: setExitFile,
                  onClear: () => setExitFile(null),
                })}
              </>
            ) : null}

            {kind === "performance" ? (
              <>
                {renderFilePickerRow({
                  id: "avatar-action-import-audio",
                  label: "配乐（可选）",
                  slot: "audio",
                  fileKind: "audio",
                  file: audioFile,
                  placeholder: "支持 .mp3 / .wav / .ogg / .flac / .m4a",
                  testId: "avatar-action-import-pick-audio",
                  onSelect: setAudioFile,
                  onClear: () => setAudioFile(null),
                })}
                {renderFilePickerRow({
                  id: "avatar-action-import-subtitles",
                  label: "歌词字幕（可选）",
                  slot: "subtitles",
                  fileKind: "subtitles",
                  file: subtitlesFile,
                  placeholder: "支持 UTF-8 .srt 字幕文件",
                  testId: "avatar-action-import-pick-subtitles",
                  onSelect: setSubtitlesFile,
                  onClear: () => setSubtitlesFile(null),
                })}
                {renderFilePickerRow({
                  id: "avatar-action-import-camera",
                  label: "镜头轨道（可选）",
                  slot: "camera",
                  fileKind: "camera",
                  file: cameraFile,
                  placeholder: "支持自包含 glTF 2.0 .glb",
                  testId: "avatar-action-import-pick-camera",
                  onSelect: setCameraFile,
                  onClear: () => setCameraFile(null),
                })}
              </>
            ) : null}
          </div>

          <div className="grid gap-1.5">
            <Label htmlFor="avatar-action-import-name">名称 *</Label>
            <Input
              id="avatar-action-import-name"
              data-testid="avatar-action-import-name"
              maxLength={80}
              disabled={busy}
              placeholder="例如：开心跳跃"
              value={name}
              onChange={(event) => setName(event.target.value)}
            />
          </div>

          <div className="grid gap-1.5">
            <Label htmlFor="avatar-action-import-description">
              动作描述（供 AI 判断使用时机） *
            </Label>
            <Textarea
              id="avatar-action-import-description"
              data-testid="avatar-action-import-description"
              maxLength={1000}
              rows={3}
              disabled={busy}
              placeholder="描述动作效果和适合触发的对话语境…"
              value={description}
              onChange={(event) => setDescription(event.target.value)}
            />
          </div>

          <div className="grid grid-cols-2 gap-3">
            {kind !== "performance" ? (
              <div className="grid gap-1.5">
                <Label htmlFor="avatar-action-import-layer">作用部位</Label>
                <OptionSelect<ActionLayer>
                  id="avatar-action-import-layer"
                  label="作用部位"
                  value={layer}
                  options={LAYER_OPTIONS}
                  disabled={busy}
                  onValueChange={(next) => setLayer(next)}
                />
              </div>
            ) : null}
            <div className="grid gap-1.5">
              <Label htmlFor="avatar-action-import-blend">混合时长（秒）</Label>
              <Input
                id="avatar-action-import-blend"
                type="number"
                min={0}
                max={2}
                step={0.05}
                disabled={busy}
                value={blendSeconds}
                onChange={(event) => setBlendSeconds(event.target.value)}
              />
            </div>
          </div>

          <label className="flex cursor-pointer items-center justify-between gap-3 rounded-lg border px-3 py-2 text-sm">
            <span>导入并校验通过后挂载到当前角色</span>
            <Switch
              checked={mountToCharacter}
              disabled={busy}
              onCheckedChange={setMountToCharacter}
            />
          </label>

          {error !== null ? (
            <p className="text-xs text-destructive" role="alert">
              {error}
            </p>
          ) : null}

          <DialogFooter>
            <Button type="button" variant="ghost" disabled={busy} onClick={onClose}>
              取消
            </Button>
            <Button
              type="submit"
              disabled={busy}
              data-testid="avatar-action-import-submit"
            >
              {submitting ? "校验并导入中…" : "校验并导入"}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

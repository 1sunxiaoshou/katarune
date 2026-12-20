import { useState, type FormEvent } from "react";
import { FileUpIcon, PackagePlusIcon, XIcon } from "lucide-react";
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
import { Tabs } from "@/components/ui/tabs";
import { Textarea } from "@/components/ui/textarea";
import { SettingsSegmentedTabsList } from "@/settings/SettingsSegmentedTabsList";
import { ipcErrorMessage } from "@/lib/ipcErrorMessage";
import type {
  ActionImportFileKind,
  AvatarAction,
  ImportActionPackRequest,
  ImportSingleActionRequest,
  PickActionImportFileResult,
} from "../../../shared/characterAssets";

type ImportTab = "oneShot" | "loop" | "performance" | "pack";
type ActionLayer = "body" | "upperBody" | "head";

interface PickedFileRef {
  readonly token: string;
  readonly fileName: string;
}

interface AvatarActionImportDialogProps {
  readonly characterId: string;
  readonly defaultTab?: ImportTab;
  readonly onPickFile: (kind: ActionImportFileKind) => Promise<PickActionImportFileResult>;
  readonly onSubmitSingle: (request: ImportSingleActionRequest) => Promise<AvatarAction>;
  readonly onSubmitPack: (request: ImportActionPackRequest) => Promise<AvatarAction[]>;
  readonly onClose: () => void;
}

const TAB_OPTIONS = [
  { value: "oneShot", label: "单次" },
  { value: "loop", label: "循环" },
  { value: "performance", label: "演出" },
  { value: "pack", label: "动作包" },
] as const;

const LAYER_OPTIONS: readonly { readonly value: ActionLayer; readonly label: string }[] = [
  { value: "body", label: "全身" },
  { value: "upperBody", label: "上半身" },
  { value: "head", label: "头部（叠加）" },
];

export function AvatarActionImportDialog({
  characterId,
  defaultTab = "oneShot",
  onPickFile,
  onSubmitSingle,
  onSubmitPack,
  onClose,
}: AvatarActionImportDialogProps): React.JSX.Element {
  const [tab, setTab] = useState<ImportTab>(defaultTab);
  const [layer, setLayer] = useState<ActionLayer>("body");
  const [name, setName] = useState("");
  const [description, setDescription] = useState("");
  const [blendSeconds, setBlendSeconds] = useState("0.2");

  const [packFile, setPackFile] = useState<PickedFileRef | null>(null);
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
    if (tab === "pack") {
      if (!packFile) {
        setError("请选择动作包文件（.zip）。");
        return;
      }
      setSubmitting(true);
      setError(null);
      try {
        await onSubmitPack({
          requestId: crypto.randomUUID(),
          packToken: packFile.token,
        });
        onClose();
      } catch (submitError) {
        setError(ipcErrorMessage(submitError, "导入动作包失败，请检查文件格式。"));
      } finally {
        setSubmitting(false);
      }
      return;
    }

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
      await onSubmitSingle({
        requestId: crypto.randomUUID(),
        characterId,
        name: trimmedName,
        description: trimmedDescription,
        kind: tab,
        ...(tab !== "performance" ? { layer } : {}),
        blendSeconds: parsedBlend,
        motionToken: motionFile.token,
        ...(tab === "loop" && enterFile ? { enterToken: enterFile.token } : {}),
        ...(tab === "loop" && exitFile ? { exitToken: exitFile.token } : {}),
        ...(tab === "performance" && audioFile ? { audioToken: audioFile.token } : {}),
        ...(tab === "performance" && subtitlesFile ? { subtitlesToken: subtitlesFile.token } : {}),
        ...(tab === "performance" && cameraFile ? { cameraToken: cameraFile.token } : {}),
      });
      onClose();
    } catch (submitError) {
      setError(ipcErrorMessage(submitError, "导入动作失败，请检查文件格式。"));
    } finally {
      setSubmitting(false);
    }
  };

  const renderFileRow = (options: {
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
    <div className="flex items-center justify-between gap-2.5">
      <div className="grid min-w-0 gap-0.5">
        <Label htmlFor={options.id} className="text-xs">
          {options.label}
          {options.required ? " *" : ""}
        </Label>
        <span className="truncate text-xs text-muted-foreground" title={options.file?.fileName ?? options.placeholder}>
          {options.file ? options.file.fileName : options.placeholder}
        </span>
      </div>
      <div className="flex shrink-0 items-center gap-1">
        <Button
          id={options.id}
          type="button"
          variant="outline"
          size="sm"
          className="h-7 px-2.5 text-xs"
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
            className="size-7"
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
        className="sm:max-w-[460px]"
        showCloseButton={!submitting}
        data-testid="avatar-action-import-dialog"
      >
        <DialogHeader>
          <DialogTitle>导入动作</DialogTitle>
        </DialogHeader>
        <form className="grid gap-3.5" onSubmit={(event) => void handleSubmit(event)}>
          <Tabs
            className="gap-0"
            value={tab}
            onValueChange={(value) => {
              if (!busy && (value === "oneShot" || value === "loop" || value === "performance" || value === "pack")) {
                setTab(value);
                setError(null);
              }
            }}
          >
            <SettingsSegmentedTabsList
              aria-label="导入类型"
              className="w-full grid-cols-4"
              options={TAB_OPTIONS}
            />
          </Tabs>

          <div className="h-[390px] overflow-y-auto pr-1">
            {tab === "pack" ? (
              <div className="flex h-full flex-col items-center justify-center gap-3 rounded-xl border bg-muted/20 px-6 text-center">
                <span className="grid size-10 place-items-center rounded-full bg-muted text-muted-foreground" aria-hidden="true">
                  <PackagePlusIcon className="size-5" />
                </span>
                <div className="grid gap-1">
                  <p className="text-sm font-medium text-foreground">
                    {packFile ? packFile.fileName : "选择动作包文件"}
                  </p>
                  <p className="max-w-72 text-xs leading-relaxed text-muted-foreground">
                    支持包含 manifest.json 的 .zip 动作包，将批量加入共享动作库。
                  </p>
                </div>
                <div className="mt-1 flex items-center gap-1.5">
                  <Button
                    id="avatar-action-import-pack"
                    type="button"
                    variant="outline"
                    size="sm"
                    disabled={busy}
                    data-testid="avatar-action-import-pick-pack"
                    onClick={() => void pickForSlot("pack", "pack", setPackFile)}
                  >
                    <FileUpIcon aria-hidden="true" />
                    {packFile ? "更换文件" : "选择 .zip 文件"}
                  </Button>
                  {packFile ? (
                    <Button
                      type="button"
                      variant="ghost"
                      size="icon"
                      className="size-8"
                      aria-label="清除动作包文件"
                      disabled={busy}
                      onClick={() => setPackFile(null)}
                    >
                      <XIcon className="size-3.5" aria-hidden="true" />
                    </Button>
                  ) : null}
                </div>
              </div>
            ) : (
              <div className="grid gap-3">
                <div className="rounded-xl border bg-muted/20 px-3 py-2.5">
                  {renderFileRow({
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
                </div>

                <div className="grid gap-1.5">
                  <Label htmlFor="avatar-action-import-name" className="text-xs">名称 *</Label>
                  <Input
                    id="avatar-action-import-name"
                    data-testid="avatar-action-import-name"
                    className="h-8 text-sm"
                    maxLength={80}
                    disabled={busy}
                    placeholder="例如：开心跳跃"
                    value={name}
                    onChange={(event) => setName(event.target.value)}
                  />
                </div>

                <div className="grid gap-1.5">
                  <Label htmlFor="avatar-action-import-description" className="text-xs">
                    描述（供 AI 判断使用时机） *
                  </Label>
                  <Textarea
                    id="avatar-action-import-description"
                    data-testid="avatar-action-import-description"
                    className="min-h-14 resize-none text-sm"
                    maxLength={1000}
                    rows={2}
                    disabled={busy}
                    placeholder="描述动作效果与适合的对话语境…"
                    value={description}
                    onChange={(event) => setDescription(event.target.value)}
                  />
                </div>

                <div className="grid grid-cols-2 gap-3">
                  <div className="grid gap-1.5">
                    <Label htmlFor="avatar-action-import-layer" className="text-xs">作用部位</Label>
                    <OptionSelect<ActionLayer>
                      id="avatar-action-import-layer"
                      label="作用部位"
                      value={tab === "performance" ? "body" : layer}
                      options={LAYER_OPTIONS}
                      disabled={busy || tab === "performance"}
                      onValueChange={(next) => setLayer(next)}
                    />
                  </div>
                  <div className="grid gap-1.5">
                    <Label htmlFor="avatar-action-import-blend" className="text-xs">混合时长（秒）</Label>
                    <Input
                      id="avatar-action-import-blend"
                      className="h-8 text-sm"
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

                {tab === "loop" && (
                  <div className="grid gap-2 rounded-xl border bg-muted/20 px-3 py-2.5">
                    {renderFileRow({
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
                    {renderFileRow({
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
                  </div>
                )}

                {tab === "performance" && (
                  <div className="grid gap-2 rounded-xl border bg-muted/20 px-3 py-2.5">
                    {renderFileRow({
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
                    {renderFileRow({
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
                    {renderFileRow({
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
                  </div>
                )}
              </div>
            )}
          </div>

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
              {submitting ? "导入中…" : "导入"}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

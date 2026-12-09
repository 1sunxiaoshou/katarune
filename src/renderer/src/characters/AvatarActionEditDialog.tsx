import { useState, type FormEvent } from "react";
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
import { Textarea } from "@/components/ui/textarea";
import type {
  AvatarAction,
  UpdateAvatarActionRequest,
} from "../../../shared/characterAssets";

interface AvatarActionEditDialogProps {
  readonly action: AvatarAction;
  readonly onSave: (request: UpdateAvatarActionRequest) => Promise<AvatarAction>;
  readonly onClose: () => void;
}

export function AvatarActionEditDialog({
  action,
  onSave,
  onClose,
}: AvatarActionEditDialogProps): React.JSX.Element {
  const [name, setName] = useState(action.name);
  const [description, setDescription] = useState(action.description);
  const [blendSeconds, setBlendSeconds] = useState(
    String(action.playback.blendSeconds ?? 0.2),
  );
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async (event: FormEvent<HTMLFormElement>): Promise<void> => {
    event.preventDefault();
    if (saving) return;
    const trimmedName = name.trim();
    const trimmedDescription = description.trim();
    const parsedBlend = Number(blendSeconds);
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
    setSaving(true);
    setError(null);
    try {
      await onSave({
        id: action.id,
        name: trimmedName,
        description: trimmedDescription,
        blendSeconds: parsedBlend,
      });
      onClose();
    } catch (saveError) {
      setError(saveError instanceof Error ? saveError.message : "保存失败，请重试。");
    } finally {
      setSaving(false);
    }
  };

  return (
    <Dialog
      open
      onOpenChange={(open) => {
        if (!open && !saving) onClose();
      }}
    >
      <DialogContent
        className="sm:max-w-md"
        showCloseButton={!saving}
        data-testid="avatar-action-edit-dialog"
      >
        <DialogHeader>
          <DialogTitle>编辑动作</DialogTitle>
        </DialogHeader>
        <form className="grid gap-4" onSubmit={(event) => void handleSubmit(event)}>
          {action.referenceCount > 1 ? (
            <p className="rounded-lg bg-muted/60 px-3 py-2 text-xs text-muted-foreground">
              当前正被 {action.referenceCount} 个角色使用，修改名称与描述将全局同步。
            </p>
          ) : null}

          <div className="grid gap-1.5">
            <Label htmlFor="avatar-action-name">名称</Label>
            <Input
              id="avatar-action-name"
              data-testid="avatar-action-edit-name"
              maxLength={80}
              disabled={saving}
              value={name}
              onChange={(event) => setName(event.target.value)}
            />
          </div>

          <div className="grid gap-1.5">
            <Label htmlFor="avatar-action-description">动作描述（供 AI 识别时机）</Label>
            <Textarea
              id="avatar-action-description"
              data-testid="avatar-action-edit-description"
              maxLength={1000}
              rows={4}
              disabled={saving}
              placeholder="描述动作表现和适用对话时机…"
              value={description}
              onChange={(event) => setDescription(event.target.value)}
            />
          </div>

          <div className="grid gap-1.5">
            <Label htmlFor="avatar-action-blend">混合时长（秒）</Label>
            <Input
              id="avatar-action-blend"
              data-testid="avatar-action-edit-blend"
              type="number"
              min={0}
              max={2}
              step={0.05}
              disabled={saving}
              value={blendSeconds}
              onChange={(event) => setBlendSeconds(event.target.value)}
            />
          </div>

          <p className="text-xs text-muted-foreground">
            标识：{action.key} · 来源：{action.sourceLabel ?? (action.builtin ? "内置" : "导入")} · 引用角色：{action.referenceCount}
          </p>

          {error !== null ? (
            <p className="text-xs text-destructive" role="alert">
              {error}
            </p>
          ) : null}

          <DialogFooter>
            <Button
              type="button"
              variant="ghost"
              disabled={saving}
              onClick={onClose}
            >
              取消
            </Button>
            <Button
              type="submit"
              disabled={saving}
              data-testid="avatar-action-edit-save"
            >
              {saving ? "保存中…" : "保存"}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

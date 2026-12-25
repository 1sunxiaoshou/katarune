import { useState } from "react";
import { ConfirmDialog } from "@/components/confirm-dialog";
import { EyeIcon, ImagePlusIcon, PlusIcon, RotateCcwIcon, Trash2Icon } from "lucide-react";
import { ImagePreviewDialogContent } from "@/components/image-preview-dialog";
import { TooltipIconButton } from "@/components/tooltip-icon-button";
import { Tooltip, TooltipContent, TooltipTrigger } from "@/components/ui/tooltip";
import { Button } from "@/components/ui/button";
import { Dialog, DialogTrigger } from "@/components/ui/dialog";
import { assetUrl, type Character } from "../../../shared/ipc";
import type { CharacterPackage } from "../../../shared/characterPackages";

interface CharacterAppearancePanelProps {
  readonly character: Character;
  readonly packages: readonly CharacterPackage[];
  readonly busy: boolean;
  readonly onReplacePortrait: () => void;
  readonly onClearPortrait: () => void;
  readonly onReplaceThumbnail: () => void;
  readonly onClearThumbnail: () => void;
  readonly onBindPackage: (id: string) => void;
  readonly onInstallPackage: () => void;
  readonly onRemovePackage: (id: string) => Promise<void>;
}

export function CharacterAppearancePanel({
  character,
  packages,
  busy,
  onReplacePortrait,
  onClearPortrait,
  onReplaceThumbnail,
  onClearThumbnail,
  onBindPackage,
  onInstallPackage,
  onRemovePackage,
}: CharacterAppearancePanelProps): React.JSX.Element {
  const [removing, setRemoving] = useState<CharacterPackage | null>(null);
  const portraitAssetId = character.packagePortraitAssetId ?? null;
  const thumbnailAssetId = character.packageThumbnailAssetId ?? portraitAssetId;
  const hasCustomPortrait = character.customPortraitAssetId != null;
  const hasCustomThumbnail = character.customThumbnailAssetId != null;

  return (
    <div className="character-appearance-panel">
      <section className="character-image-slot" aria-label="立绘">
        <div className="character-image-slot-copy">
          <h3 className="character-asset-heading">立绘</h3>
        </div>
        <div className="character-image-slot-actions">
          <CharacterImagePreviewButton assetId={portraitAssetId} label="立绘" />
          <Button
            type="button"
            variant="ghost"
            size="sm"
            aria-label="更换立绘"
            disabled={busy}
            data-testid="character-portrait-replace"
            onClick={onReplacePortrait}
          >
            <ImagePlusIcon aria-hidden="true" />
            更换
          </Button>
          {hasCustomPortrait ? (
            <TooltipIconButton
              type="button"
              className="size-7"
              disabled={busy}
              aria-label="重置立绘"
              tooltip="恢复默认立绘"
              data-testid="character-portrait-clear"
              onClick={onClearPortrait}
            >
              <RotateCcwIcon aria-hidden="true" />
            </TooltipIconButton>
          ) : null}
        </div>
      </section>

      <section className="character-image-slot" aria-label="头像">
        <div className="character-image-slot-copy">
          <h3 className="character-asset-heading">头像</h3>
        </div>
        <div className="character-image-slot-actions">
          <CharacterImagePreviewButton assetId={thumbnailAssetId} label="头像" />
          <Button
            type="button"
            variant="ghost"
            size="sm"
            aria-label="更换头像"
            disabled={busy}
            data-testid="character-thumbnail-replace"
            onClick={onReplaceThumbnail}
          >
            <ImagePlusIcon aria-hidden="true" />
            更换
          </Button>
          {hasCustomThumbnail ? (
            <TooltipIconButton
              type="button"
              className="size-7"
              disabled={busy}
              aria-label="重置头像"
              tooltip="恢复默认头像"
              data-testid="character-thumbnail-clear"
              onClick={onClearThumbnail}
            >
              <RotateCcwIcon aria-hidden="true" />
            </TooltipIconButton>
          ) : null}
        </div>
      </section>

      <section className="character-asset-section character-asset-section-grow" aria-label="人物包">
        <div className="character-asset-heading-row">
          <h3 className="character-asset-heading">人物包</h3>
          <TooltipIconButton
            type="button"
            aria-label="安装人物包"
            tooltip="安装人物包"
            variant="default"
            size="icon-sm"
            className="size-7 border-0"
            disabled={busy}
            data-testid="body-package-install"
            onClick={onInstallPackage}
          >
            <PlusIcon aria-hidden="true" />
          </TooltipIconButton>
        </div>
        <p className="px-0.5 text-xs text-muted-foreground">
          切换模型和整套动作，保留人格、声音与记忆。
        </p>
        <div className="character-asset-list" role="group" aria-label="已安装的人物包">
          {packages.map((pack) => {
            const selected = pack.id === character.packageId;
            const previewId = pack.thumbnailAssetId ?? pack.portraitAssetId;
            const deleteDisabled = busy || selected || pack.builtin || pack.referenceCount > 0;
            const deleteTitle = pack.builtin
              ? "内置人物包不可卸载"
              : pack.referenceCount > 0
                ? `正被 ${pack.referenceCount} 个角色使用，切换后可卸载`
                : "卸载人物包";
            const { name, version, author, body } = pack.manifest;
            return (
              <div
                key={pack.id}
                className="character-asset-row"
                data-selected={selected}
                data-testid={`body-package-item-${pack.id}`}
              >
                <button
                  type="button"
                  aria-pressed={selected}
                  disabled={busy}
                  className="character-asset-row-main"
                  onClick={() => { if (!selected) onBindPackage(pack.id); }}
                >
                  <span className="character-model-thumb">
                    {previewId ? (
                      <img alt="" src={assetUrl(previewId)} />
                    ) : (
                      <span aria-hidden="true">✦</span>
                    )}
                  </span>
                  <span className="character-asset-row-copy">
                    <span className="character-asset-row-title">
                      <strong>{name}</strong>
                      {selected ? (
                        <span className="character-asset-badge" data-tone="active">
                          当前
                        </span>
                      ) : null}
                      {pack.builtin ? (
                        <span className="character-asset-badge">内置</span>
                      ) : null}
                    </span>
                    <small>
                      v{version} · {pack.actions.length} 个动作
                      {body?.walk || body?.gaits?.length ? " · 可行走" : ""}
                      {body?.grounding ? " · 足部贴地" : ""}
                      {author ? ` · ${author}` : ""}
                    </small>
                  </span>
                </button>
                <Tooltip>
                  <TooltipTrigger render={<span className="inline-flex shrink-0" />}>
                    <button
                      type="button"
                      className="character-asset-row-action character-asset-row-delete disabled:pointer-events-none"
                      aria-label={`卸载人物包 ${name}`}
                      disabled={deleteDisabled}
                      data-testid={`body-package-remove-${pack.id}`}
                      onClick={() => setRemoving(pack)}
                    >
                      <Trash2Icon aria-hidden="true" />
                    </button>
                  </TooltipTrigger>
                  <TooltipContent>{deleteTitle}</TooltipContent>
                </Tooltip>
              </div>
            );
          })}
        </div>
      </section>
      <ConfirmDialog
        open={removing !== null}
        title={`卸载「${removing?.manifest.name ?? ""}」？`}
        description="将移除本地安装的人物包。原始安装文件与伙伴记忆不会被删除。"
        confirmLabel="卸载"
        onOpenChange={(open) => { if (!open) setRemoving(null); }}
        onConfirm={async () => { if (removing) await onRemovePackage(removing.id); }}
      />
    </div>
  );
}

function CharacterImagePreviewButton({
  assetId,
  label,
}: {
  readonly assetId: string | null;
  readonly label: string;
}): React.JSX.Element {
  const title = `查看${label}`;
  return (
    <Dialog>
      <DialogTrigger
        render={<TooltipIconButton type="button" tooltip={title} className="size-7" />}
        disabled={assetId === null}
        aria-label={title}
      >
        <EyeIcon aria-hidden="true" />
      </DialogTrigger>
      {assetId !== null && <ImagePreviewDialogContent src={assetUrl(assetId)} title={title} />}
    </Dialog>
  );
}

import { useState } from "react";
import { ConfirmDialog } from "@/components/confirm-dialog";
import { EyeIcon, ImagePlusIcon, PlusIcon, RotateCcwIcon, Trash2Icon } from "lucide-react";
import { ImagePreviewDialogContent } from "@/components/image-preview-dialog";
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
  readonly onBindPackage: (id: string | null) => void;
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
  const legacy = character.usesPackage === false;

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
            <Button
              type="button"
              variant="ghost"
              size="sm"
              disabled={busy}
              aria-label="重置立绘"
              title="恢复默认立绘"
              data-testid="character-portrait-clear"
              onClick={onClearPortrait}
            >
              <RotateCcwIcon aria-hidden="true" />
            </Button>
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
            <Button
              type="button"
              variant="ghost"
              size="sm"
              disabled={busy}
              aria-label="重置头像"
              title="恢复默认头像"
              data-testid="character-thumbnail-clear"
              onClick={onClearThumbnail}
            >
              <RotateCcwIcon aria-hidden="true" />
            </Button>
          ) : null}
        </div>
      </section>

      <section className="character-asset-section character-asset-section-grow" aria-label="人物包">
        <div className="character-asset-heading-row">
          <div className="flex items-center gap-2">
            <h3 className="character-asset-heading">人物包</h3>
            <span className="character-asset-count">{packages.length}</span>
          </div>
          <Button
            type="button"
            variant="outline"
            size="sm"
            className="h-7 px-2.5 text-xs"
            disabled={busy}
            data-testid="body-package-install"
            onClick={onInstallPackage}
          >
            <PlusIcon aria-hidden="true" />
            安装人物包
          </Button>
        </div>
        <p className="px-0.5 text-xs text-muted-foreground">
          切换模型和整套动作，保留人格、声音与记忆。
        </p>
        <div className="character-asset-list" role="group" aria-label="已安装的人物包">
          {(legacy || character.previousPackageId) && (
            <div className="character-asset-row" data-selected={legacy}>
              <button
                type="button"
                aria-pressed={legacy}
                disabled={busy}
                className="character-asset-row-main"
                data-testid="body-package-original"
                onClick={() => { if (!legacy) onBindPackage(null); }}
              >
                <span className="character-model-thumb"><RotateCcwIcon aria-hidden="true" /></span>
                <span className="character-asset-row-copy">
                  <span className="character-asset-row-title">
                    <strong>原有自定义组合</strong>
                    {legacy && <span className="character-asset-badge" data-tone="active">当前</span>}
                  </span>
                  <small>{legacy ? "切换人物包后仍可选回" : "恢复此角色原有的模型与动作"}</small>
                </span>
              </button>
            </div>
          )}
          {packages.map((pack) => {
            const selected = !legacy && pack.id === character.packageId;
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
                <button
                  type="button"
                  className="character-asset-row-action character-asset-row-delete"
                  aria-label={`卸载人物包 ${name}`}
                  title={deleteTitle}
                  disabled={deleteDisabled}
                  data-testid={`body-package-remove-${pack.id}`}
                  onClick={() => setRemoving(pack)}
                >
                  <Trash2Icon aria-hidden="true" />
                </button>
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
        render={<Button type="button" variant="ghost" size="icon-sm" />}
        disabled={assetId === null}
        aria-label={title}
        title={title}
      >
        <EyeIcon aria-hidden="true" />
      </DialogTrigger>
      {assetId !== null && <ImagePreviewDialogContent src={assetUrl(assetId)} title={title} />}
    </Dialog>
  );
}

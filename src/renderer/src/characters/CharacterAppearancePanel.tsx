import { EyeIcon, ImagePlusIcon, PlusIcon, RotateCcwIcon, Trash2Icon } from "lucide-react";
import { ImagePreviewDialogContent } from "@/components/image-preview-dialog";
import { Button } from "@/components/ui/button";
import { Dialog, DialogTrigger } from "@/components/ui/dialog";
import { assetUrl, type Character } from "../../../shared/ipc";
import type {
  AvatarModel,
  CharacterAssetState,
} from "../../../shared/characterAssets";

interface CharacterAppearancePanelProps {
  readonly character: Character;
  readonly assetState: CharacterAssetState | null;
  readonly models: readonly AvatarModel[];
  readonly busy: boolean;
  readonly onReplacePortrait: () => void;
  readonly onClearPortrait: () => void;
  readonly onReplaceThumbnail: () => void;
  readonly onClearThumbnail: () => void;
  readonly onSelectModel: (modelId: string) => void;
  readonly onImportModel: () => void;
  readonly onDeleteModel: (modelId: string) => void;
}

export function CharacterAppearancePanel({
  character,
  assetState,
  models,
  busy,
  onReplacePortrait,
  onClearPortrait,
  onReplaceThumbnail,
  onClearThumbnail,
  onSelectModel,
  onImportModel,
  onDeleteModel,
}: CharacterAppearancePanelProps): React.JSX.Element {
  const activeModelId =
    assetState?.modelId ?? character.modelId ?? "builtin:default";
  const portraitAssetId = character.packagePortraitAssetId ?? null;
  const thumbnailAssetId = character.packageThumbnailAssetId ?? portraitAssetId;
  const hasCustomPortrait =
    (assetState?.customPortraitAssetId ?? character.customPortraitAssetId ?? null) !==
    null;
  const hasCustomThumbnail =
    (assetState?.customThumbnailAssetId ?? character.customThumbnailAssetId ?? null) !==
    null;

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

      <section className="character-asset-section character-asset-section-grow" aria-label="3D 模型">
        <div className="character-asset-heading-row">
          <div className="flex items-center gap-2">
            <h3 className="character-asset-heading">3D 模型</h3>
            <span className="character-asset-count">{models.length}</span>
          </div>
          <Button
            type="button"
            variant="outline"
            size="sm"
            className="h-7 px-2.5 text-xs"
            disabled={busy}
            data-testid="avatar-model-import"
            onClick={onImportModel}
          >
            <PlusIcon aria-hidden="true" />
            导入 .vrm
          </Button>
        </div>
        <div className="character-asset-list" role="listbox" aria-label="可用模型列表">
          {models.map((model) => {
            const selected = model.id === activeModelId;
            const previewId = model.thumbnailAssetId ?? model.portraitAssetId;
            const deleteDisabled =
              busy || model.builtin || model.referenceCount > 0;
            const deleteTitle = model.builtin
              ? "内置模型不可删除"
              : model.referenceCount > 0
                ? `正被 ${model.referenceCount} 个角色使用，请先更换模型`
                : "删除此模型";

            return (
              <div
                key={model.id}
                className="character-asset-row"
                data-selected={selected}
                data-testid={`avatar-model-item-${model.id}`}
              >
                <button
                  type="button"
                  role="option"
                  aria-selected={selected}
                  disabled={busy}
                  className="character-asset-row-main"
                  onClick={() => {
                    if (!selected) onSelectModel(model.id);
                  }}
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
                      <strong>{model.name}</strong>
                      {selected ? (
                        <span className="character-asset-badge" data-tone="active">
                          当前
                        </span>
                      ) : null}
                      {model.builtin ? (
                        <span className="character-asset-badge">内置</span>
                      ) : null}
                    </span>
                    <small>
                      v{model.version}
                      {model.author ? ` · ${model.author}` : ""}
                    </small>
                  </span>
                </button>
                <button
                  type="button"
                  className="character-asset-row-action character-asset-row-delete"
                  aria-label={`删除模型 ${model.name}`}
                  title={deleteTitle}
                  disabled={deleteDisabled}
                  data-testid={`avatar-model-delete-${model.id}`}
                  onClick={() => onDeleteModel(model.id)}
                >
                  <Trash2Icon aria-hidden="true" />
                </button>
              </div>
            );
          })}
        </div>
      </section>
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

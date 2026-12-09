import { useMemo, useState } from "react";
import {
  CheckIcon,
  PackagePlusIcon,
  PencilIcon,
  PlusIcon,
  SearchIcon,
  Trash2Icon,
} from "lucide-react";
import { Button } from "@/components/ui/button";
import { OptionSelect } from "@/components/ui/option-select";
import { Tabs, TabsIndicator, TabsList, TabsTrigger } from "@/components/ui/tabs";
import type {
  ActionImportFileKind,
  AvatarAction,
  CharacterActionRole,
  CharacterAssetState,
  ImportSingleActionRequest,
  PickActionImportFileResult,
  UpdateAvatarActionRequest,
} from "../../../shared/characterAssets";
import { AvatarActionEditDialog } from "./AvatarActionEditDialog";
import { AvatarActionImportDialog } from "./AvatarActionImportDialog";

type ActionFilterKind = "oneShot" | "loop" | "performance" | "idle";

const NO_IDLE_BASE = "__none__";

interface CharacterActionsPanelProps {
  readonly characterId: string;
  readonly actions: readonly AvatarAction[];
  readonly assetState: CharacterAssetState | null;
  readonly busy: boolean;
  readonly onToggleMount: (
    actionId: string,
    mounted: boolean,
    role?: CharacterActionRole,
  ) => void;
  readonly onSetIdleBase: (actionId: string | null) => void;
  readonly onUpdateAction: (
    request: UpdateAvatarActionRequest,
  ) => Promise<AvatarAction>;
  readonly onDeleteAction: (actionId: string) => void;
  readonly onPickActionFile: (
    kind: ActionImportFileKind,
  ) => Promise<PickActionImportFileResult>;
  readonly onImportSingleAction: (
    request: ImportSingleActionRequest,
  ) => Promise<AvatarAction>;
  readonly onImportActionPack: () => void;
}

function isEligibleIdleBase(action: AvatarAction): boolean {
  const { playback } = action;
  return (
    playback.kind === "loop" &&
    (playback.layer ?? "body") === "body" &&
    (playback.blending ?? "override") === "override" &&
    !playback.enter &&
    !playback.exit
  );
}

function isEligibleIdleVariation(action: AvatarAction): boolean {
  const { playback } = action;
  return (
    playback.kind === "oneShot" &&
    (playback.layer ?? "body") === "body" &&
    (playback.blending ?? "override") === "override"
  );
}

function layerBadge(action: AvatarAction): string | null {
  if (action.playback.layer === "upperBody") return "上半身";
  if (action.playback.layer === "head") return "头部";
  return null;
}

export function CharacterActionsPanel({
  characterId,
  actions,
  assetState,
  busy,
  onToggleMount,
  onSetIdleBase,
  onUpdateAction,
  onDeleteAction,
  onPickActionFile,
  onImportSingleAction,
  onImportActionPack,
}: CharacterActionsPanelProps): React.JSX.Element {
  const [filter, setFilter] = useState<ActionFilterKind>("oneShot");
  const [searchQuery, setSearchQuery] = useState("");
  const [mountedOnly, setMountedOnly] = useState(false);
  const [editingAction, setEditingAction] = useState<AvatarAction | null>(null);
  const [importDialogOpen, setImportDialogOpen] = useState(false);

  const mountedActiveIds = useMemo(
    () =>
      new Set(
        (assetState?.mounts ?? [])
          .filter((mount) => mount.role === "active")
          .map((mount) => mount.actionId),
      ),
    [assetState],
  );
  const mountedIdleVariationIds = useMemo(
    () =>
      new Set(
        (assetState?.mounts ?? [])
          .filter((mount) => mount.role === "idleVariation")
          .map((mount) => mount.actionId),
      ),
    [assetState],
  );
  const idleBaseActionId = assetState?.idleBaseActionId ?? null;

  const counts = useMemo(() => {
    let oneShot = 0;
    let loop = 0;
    let performance = 0;
    for (const action of actions) {
      if (!mountedActiveIds.has(action.id)) continue;
      if (action.playback.kind === "oneShot") oneShot++;
      else if (action.playback.kind === "loop") loop++;
      else performance++;
    }
    const idle = (idleBaseActionId ? 1 : 0) + mountedIdleVariationIds.size;
    return { oneShot, loop, performance, idle };
  }, [actions, idleBaseActionId, mountedActiveIds, mountedIdleVariationIds]);

  const filterOptions: readonly {
    readonly id: ActionFilterKind;
    readonly label: string;
    readonly count: number;
  }[] = [
    { id: "oneShot", label: "单次", count: counts.oneShot },
    { id: "loop", label: "循环", count: counts.loop },
    { id: "performance", label: "演出", count: counts.performance },
    { id: "idle", label: "待机", count: counts.idle },
  ];

  const normalizedQuery = searchQuery.trim().toLowerCase();
  const visibleStandardActions = useMemo(() => {
    if (filter === "idle") return [];
    return actions.filter((action) => {
      if (action.playback.kind !== filter) return false;
      if (mountedOnly && !mountedActiveIds.has(action.id)) return false;
      if (normalizedQuery) {
        const match =
          action.name.toLowerCase().includes(normalizedQuery) ||
          action.description.toLowerCase().includes(normalizedQuery) ||
          action.key.toLowerCase().includes(normalizedQuery);
        if (!match) return false;
      }
      return true;
    });
  }, [actions, filter, mountedActiveIds, mountedOnly, normalizedQuery]);

  const idleBaseOptions = useMemo(() => {
    const eligible = actions
      .filter(isEligibleIdleBase)
      .map((action) => ({ value: action.id, label: action.name }));
    return [
      { value: NO_IDLE_BASE, label: "系统默认站姿（兜底）" },
      ...eligible,
    ];
  }, [actions]);

  const idleVariationCandidates = useMemo(
    () => actions.filter(isEligibleIdleVariation),
    [actions],
  );

  const renderActionControls = (action: AvatarAction) => {
    const deleteDisabled = busy || action.builtin || action.referenceCount > 0;
    const deleteTitle = action.builtin
      ? "内置动作不可删除"
      : action.referenceCount > 0
        ? `正被 ${action.referenceCount} 个角色挂载，请先取消挂载`
        : "删除此动作";

    return (
      <div className="character-asset-row-controls">
        <button
          type="button"
          className="character-asset-row-action"
          aria-label={`编辑动作 ${action.name}`}
          title="编辑名称与描述"
          disabled={busy}
          data-testid={`avatar-action-edit-${action.id}`}
          onClick={() => setEditingAction(action)}
        >
          <PencilIcon aria-hidden="true" />
        </button>
        <button
          type="button"
          className="character-asset-row-action character-asset-row-delete"
          aria-label={`删除动作 ${action.name}`}
          title={deleteTitle}
          disabled={deleteDisabled}
          data-testid={`avatar-action-delete-${action.id}`}
          onClick={() => onDeleteAction(action.id)}
        >
          <Trash2Icon aria-hidden="true" />
        </button>
      </div>
    );
  };

  return (
    <div className="character-actions-panel">
      <Tabs
        className="gap-0"
        value={filter}
        onValueChange={(value) => {
          if (
            value === "oneShot" ||
            value === "loop" ||
            value === "performance" ||
            value === "idle"
          ) {
            setFilter(value);
          }
        }}
      >
        <TabsList
          aria-label="动作分类"
          className="relative isolate grid h-8! w-full shrink-0 grid-cols-4 rounded-full bg-primary px-2 py-0.5 text-xs text-primary-foreground dark:bg-muted dark:text-muted-foreground"
        >
          <TabsIndicator className="model-category-indicator" />
          {filterOptions.map((option) => (
            <TabsTrigger
              key={option.id}
              value={option.id}
              data-testid={`character-actions-filter-${option.id}`}
              className="z-[1] w-full! min-w-0 justify-center! gap-1 rounded-none px-1.5 text-[10px]! text-primary-foreground/70 hover:text-primary-foreground data-active:bg-transparent! data-active:text-foreground data-active:shadow-none! data-active:hover:text-foreground dark:text-muted-foreground dark:hover:text-foreground dark:data-active:border-transparent! dark:data-active:bg-transparent! dark:data-active:text-background dark:data-active:hover:text-background"
            >
              <span>{option.label}</span>
              <span className="tabular-nums opacity-75">{option.count}</span>
            </TabsTrigger>
          ))}
        </TabsList>
      </Tabs>

      <div className="character-actions-import-bar">
        <Button
          type="button"
          variant="outline"
          size="sm"
          className="h-7 flex-1 text-xs"
          disabled={busy}
          data-testid="avatar-action-import-single"
          onClick={() => setImportDialogOpen(true)}
        >
          <PlusIcon aria-hidden="true" />
          添加动作
        </Button>
        <Button
          type="button"
          variant="outline"
          size="sm"
          className="h-7 flex-1 text-xs"
          disabled={busy}
          data-testid="avatar-action-import-pack"
          onClick={onImportActionPack}
        >
          <PackagePlusIcon aria-hidden="true" />
          导入动作包
        </Button>
      </div>

      {filter !== "idle" ? (
        <>
          <div className="character-actions-subbar">
            <label className="character-actions-search-wrap">
              <SearchIcon aria-hidden="true" />
              <input
                type="search"
                value={searchQuery}
                placeholder="搜索动作…"
                aria-label="搜索动作"
                data-testid="character-actions-search"
                onChange={(event) => setSearchQuery(event.target.value)}
              />
            </label>
            <button
              type="button"
              aria-pressed={mountedOnly}
              data-active={mountedOnly}
              data-testid="character-actions-mounted-only"
              className="character-actions-mounted-toggle"
              onClick={() => setMountedOnly((current) => !current)}
            >
              仅已挂载
            </button>
          </div>

          <div className="character-asset-list" role="list" aria-label="动作列表">
            {visibleStandardActions.length === 0 ? (
              <p className="character-asset-empty" role="status">
                {mountedOnly ? "暂无已挂载动作" : "没有匹配的动作"}
              </p>
            ) : (
              visibleStandardActions.map((action) => {
                const isMounted = mountedActiveIds.has(action.id);
                const isIdle =
                  idleBaseActionId === action.id ||
                  mountedIdleVariationIds.has(action.id);
                const layer = layerBadge(action);

                return (
                  <div
                    key={action.id}
                    role="listitem"
                    className="character-asset-row"
                    data-mounted={isMounted}
                    data-testid={`avatar-action-item-${action.id}`}
                  >
                    <button
                      type="button"
                      role="checkbox"
                      aria-checked={isMounted}
                      aria-label={`${isMounted ? "取消挂载" : "挂载"} ${action.name}`}
                      disabled={busy}
                      data-checked={isMounted}
                      data-testid={`avatar-action-toggle-${action.id}`}
                      className="character-asset-checkbox"
                      onClick={() =>
                        onToggleMount(action.id, !isMounted, "active")
                      }
                    >
                      {isMounted ? <CheckIcon aria-hidden="true" /> : null}
                    </button>
                    <div className="character-asset-row-copy">
                      <span className="character-asset-row-title">
                        <strong>{action.name}</strong>
                        {layer ? (
                          <span className="character-asset-badge">{layer}</span>
                        ) : null}
                        {action.builtin ? (
                          <span className="character-asset-badge">内置</span>
                        ) : null}
                        {action.playback.kind === "loop" &&
                        (action.playback.enter || action.playback.exit) ? (
                          <span className="character-asset-badge">含进退</span>
                        ) : null}
                        {action.playback.kind === "performance" &&
                        action.playback.audio ? (
                          <span className="character-asset-badge">配乐</span>
                        ) : null}
                        {action.playback.kind === "performance" &&
                        action.playback.subtitles ? (
                          <span className="character-asset-badge">歌词</span>
                        ) : null}
                        {action.playback.kind === "performance" &&
                        action.playback.camera ? (
                          <span className="character-asset-badge">镜头</span>
                        ) : null}
                        {isIdle ? (
                          <span className="character-asset-badge" data-tone="active">
                            待机中
                          </span>
                        ) : null}
                      </span>
                      <p className="character-asset-description" title={action.description}>
                        {action.description}
                      </p>
                    </div>
                    {renderActionControls(action)}
                  </div>
                );
              })
            )}
          </div>
        </>
      ) : (
        <div className="character-idle-panel">
          <div className="character-idle-base-field">
            <label htmlFor="character-idle-base">待机动作</label>
            <OptionSelect
              id="character-idle-base"
              label="待机动作"
              value={idleBaseActionId ?? NO_IDLE_BASE}
              options={idleBaseOptions}
              disabled={busy}
              triggerClassName="character-pill-trigger"
              onValueChange={(next) =>
                onSetIdleBase(next === NO_IDLE_BASE ? null : next)
              }
            />
          </div>

          <div className="character-asset-section character-asset-section-grow">
            <div className="character-asset-heading-row">
              <h3 className="character-asset-heading">闲置动作</h3>
              <span className="character-asset-count">
                {mountedIdleVariationIds.size}
              </span>
            </div>
            <div className="character-asset-list" role="list" aria-label="闲置动作列表">
              {idleVariationCandidates.length === 0 ? (
                <p className="character-asset-empty" role="status">
                  暂无可用的全身单次动作
                </p>
              ) : (
                idleVariationCandidates.map((action) => {
                  const isVariation = mountedIdleVariationIds.has(action.id);
                  const isActive = mountedActiveIds.has(action.id);

                  return (
                    <div
                      key={action.id}
                      role="listitem"
                      className="character-asset-row"
                      data-mounted={isVariation}
                      data-testid={`avatar-action-item-${action.id}`}
                    >
                      <button
                        type="button"
                        role="checkbox"
                        aria-checked={isVariation}
                        aria-label={`${isVariation ? "取消" : "设为"}闲置动作 ${action.name}`}
                        disabled={busy}
                        data-checked={isVariation}
                        data-testid={`avatar-action-toggle-${action.id}`}
                        className="character-asset-checkbox"
                        onClick={() =>
                          onToggleMount(
                            action.id,
                            !isVariation,
                            "idleVariation",
                          )
                        }
                      >
                        {isVariation ? <CheckIcon aria-hidden="true" /> : null}
                      </button>
                      <div className="character-asset-row-copy">
                        <span className="character-asset-row-title">
                          <strong>{action.name}</strong>
                          {action.builtin ? (
                            <span className="character-asset-badge">内置</span>
                          ) : null}
                          {isActive ? (
                            <span className="character-asset-badge" data-tone="active">
                              已用于对话
                            </span>
                          ) : null}
                        </span>
                        <p className="character-asset-description" title={action.description}>
                          {action.description}
                        </p>
                      </div>
                      {renderActionControls(action)}
                    </div>
                  );
                })
              )}
            </div>
          </div>
        </div>
      )}

      {editingAction !== null ? (
        <AvatarActionEditDialog
          key={editingAction.id}
          action={editingAction}
          onSave={onUpdateAction}
          onClose={() => setEditingAction(null)}
        />
      ) : null}

      {importDialogOpen ? (
        <AvatarActionImportDialog
          characterId={characterId}
          defaultKind={
            filter === "loop" || filter === "performance" ? filter : "oneShot"
          }
          onPickFile={onPickActionFile}
          onSubmit={onImportSingleAction}
          onClose={() => setImportDialogOpen(false)}
        />
      ) : null}
    </div>
  );
}

import { useEffect, useState } from "react";
import { PlusIcon, SearchIcon, Trash2Icon } from "lucide-react";
import { ConfirmDialog } from "@/components/confirm-dialog";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Switch } from "@/components/ui/switch";
import { Tabs } from "@/components/ui/tabs";
import { SettingsSegmentedTabsList } from "@/settings/SettingsSegmentedTabsList";
import { ipcErrorMessage } from "@/lib/ipcErrorMessage";
import type { CharacterPackage } from "../../../shared/characterPackages";
import type { ActionLibrary } from "../../../shared/characterAssets";
import { AvatarActionImportDialog } from "./AvatarActionImportDialog";

type ActionSource = "shared" | "builtin";
type ActionKindFilter = "all" | "oneShot" | "loop" | "performance";
type SharedAction = ActionLibrary[number];

const KIND_LABELS = { oneShot: "单次", loop: "循环", performance: "演出" } as const;
const SOURCE_OPTIONS = [
  { value: "shared", label: "共享动作库" },
  { value: "builtin", label: "人物自带" },
] as const;
const FILTER_OPTIONS = [
  { value: "all", label: "全部" },
  { value: "oneShot", label: "单次" },
  { value: "loop", label: "循环" },
  { value: "performance", label: "演出" },
] as const;

export function CharacterActionsPanel({ characterId, pack }: {
  characterId: string;
  pack: CharacterPackage | undefined;
}) {
  if (!pack) {
    return (
      <div className="character-appearance-panel">
        <div className="character-asset-empty">
          <strong>尚未绑定人物包</strong>
          <p>请先在「形象」中为角色选择人物包，即可管理它的动作。</p>
        </div>
      </div>
    );
  }
  return <ActionLibraryView characterId={characterId} pack={pack} />;
}

function ActionLibraryView({ characterId, pack }: { characterId: string; pack: CharacterPackage }) {
  const [library, setLibrary] = useState<ActionLibrary>([]);
  const [source, setSource] = useState<ActionSource>("shared");
  const [filter, setFilter] = useState<ActionKindFilter>("all");
  const [search, setSearch] = useState("");
  const [onlyEnabled, setOnlyEnabled] = useState(false);
  const [busy, setBusy] = useState(true);
  const [importing, setImporting] = useState(false);
  const [removing, setRemoving] = useState<SharedAction | null>(null);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const api = window.katarune;
  const packageId = pack.id;
  const scope = { characterId, packageId };
  const shared = source === "shared";

  const { idle, body } = pack.manifest;
  const baseRoles = new Map<string, string>();
  if (idle?.base) baseRoles.set(idle.base, "待机");
  for (const key of idle?.variations ?? []) baseRoles.set(key, "待机变化");
  if (body?.walk) baseRoles.set(body.walk.action, "行走");
  for (const gait of body?.gaits ?? []) baseRoles.set(gait.action, "步态");

  useEffect(() => {
    let current = true;
    void api.listAvatarActions({ characterId, packageId })
      .then((items) => { if (current) setLibrary(items); })
      .catch((cause) => { if (current) setError(ipcErrorMessage(cause, "无法加载动作库。")); })
      .finally(() => { if (current) setBusy(false); });
    return () => { current = false; };
  }, [api, characterId, packageId]);

  async function run(operation: () => Promise<void>) {
    if (busy) return;
    setBusy(true);
    setNotice("");
    setError("");
    try { await operation(); }
    catch (cause) { setError(ipcErrorMessage(cause, "动作操作失败。")); }
    finally { setBusy(false); }
  }

  const refresh = async () => setLibrary(await api.listAvatarActions(scope));
  const onImported = async (count: number) => {
    await refresh();
    setSource("shared");
    setFilter("all");
    setSearch("");
    setOnlyEnabled(false);
    setNotice(`已导入 ${count} 项，可在列表中开启。`);
  };

  const builtinActions = [...pack.actions].sort(
    (a, b) => Number(baseRoles.has(b.key)) - Number(baseRoles.has(a.key)),
  );
  const items: (SharedAction | CharacterPackage["actions"][number])[] = shared ? library : builtinActions;
  const query = search.trim().toLowerCase();
  const visible = items.filter((item) =>
    (filter === "all" || item.playback.kind === filter) &&
    (!shared || !onlyEnabled || ("enabled" in item && item.enabled)) &&
    (!query || [item.name, item.description, item.key].some((text) => text?.toLowerCase().includes(query))),
  );

  return (
    <div className="character-appearance-panel min-h-72! gap-3!">
      <div className="flex items-center gap-2">
        <Tabs
          className="flex-1 gap-0"
          value={source}
          onValueChange={(value) => {
            if (value === "shared" || value === "builtin") {
              setSource(value);
              setFilter("all");
              setSearch("");
              setNotice("");
            }
          }}
        >
          <SettingsSegmentedTabsList
            aria-label="动作来源"
            className="w-full grid-cols-2"
            options={SOURCE_OPTIONS}
          />
        </Tabs>
        <Button
          type="button"
          variant="outline"
          size="sm"
          className="h-8 shrink-0 px-2.5 text-xs"
          data-testid="import-avatar-action"
          disabled={busy}
          onClick={() => setImporting(true)}
        >
          <PlusIcon aria-hidden="true" />
          导入动作
        </Button>
      </div>

      <div className="flex items-center gap-2">
        <div className="relative flex-1">
          <SearchIcon className="pointer-events-none absolute top-1/2 left-3 size-3.5 -translate-y-1/2 text-muted-foreground" />
          <Input
            type="search"
            aria-label="搜索动作"
            placeholder="搜索动作…"
            className="h-8 rounded-full pl-9 text-xs"
            value={search}
            onChange={(event) => setSearch(event.target.value)}
          />
        </div>
        {shared && (
          <label className="flex shrink-0 cursor-pointer items-center gap-1.5 text-xs text-muted-foreground select-none">
            <Switch
              size="sm"
              checked={onlyEnabled}
              aria-label="仅已启用"
              onCheckedChange={setOnlyEnabled}
            />
            仅已启用
          </label>
        )}
      </div>

      <Tabs
        className="gap-0"
        value={filter}
        onValueChange={(value) => {
          if (value === "all" || value === "oneShot" || value === "loop" || value === "performance") {
            setFilter(value);
          }
        }}
      >
        <SettingsSegmentedTabsList
          aria-label="动作分类"
          className="w-full grid-cols-4"
          options={FILTER_OPTIONS}
        />
      </Tabs>

      {shared && <p className="px-0.5 text-xs text-muted-foreground">启用后，你和当前角色都可以使用。更换形象会保留选择。</p>}
      {error && <p className="px-0.5 text-xs text-destructive" role="alert">{error}</p>}
      {(busy || notice) && (
        <p className="px-0.5 text-xs text-muted-foreground" role="status">
          {busy ? "正在处理…" : notice}
        </p>
      )}

      <div className="character-asset-list" role="list" aria-label={shared ? "共享动作库" : "人物自带"}>
        {!busy && visible.length === 0 && (
          <div className="character-asset-empty">
            {shared && library.length === 0 ? (
              <>
                <strong>暂无共享动作</strong>
                <p>点击右上角「导入动作」添加单个动作或动作包。</p>
              </>
            ) : !shared && builtinActions.length === 0 ? (
              <>
                <strong>暂无自带动作</strong>
                <p>可在「共享动作库」中为角色开启共享动作。</p>
              </>
            ) : shared && onlyEnabled && !query && filter === "all" ? (
              <>
                <strong>暂无已开启的动作</strong>
                <p>关闭「仅已启用」以浏览全部动作。</p>
              </>
            ) : (
              <>
                <strong>没有匹配的动作</strong>
                <p>试试更换关键词或切换分类。</p>
              </>
            )}
          </div>
        )}

        {visible.map((item) => {
          const entry = "enabled" in item ? item : null;
          const roleBadge = !entry ? baseRoles.get(item.key) : undefined;
          const usage = entry?.usedBy.join("、") || "原有组合";
          const description = entry && !entry.available
            ? "文件缺失，请重新导入"
            : item.description || "暂无描述";
          return (
            <div className="character-asset-row" role="listitem" key={item.id}>
              <div className="character-asset-row-copy" title={item.description || item.name}>
                <div className="character-asset-row-title">
                  <strong>{item.name}</strong>
                  <span className="character-asset-badge">
                    {roleBadge ?? KIND_LABELS[item.playback.kind]}
                  </span>
                </div>
                <small className={entry && !entry.available ? "text-destructive!" : undefined}>
                  {description}
                </small>
              </div>
              {entry && (
                <>
                  <Switch
                    size="sm"
                    checked={entry.enabled}
                    disabled={busy || (!entry.available && !entry.enabled)}
                    aria-label={"启用 " + item.name}
                    onCheckedChange={(enabled) => void run(async () => {
                      await api.toggleAvatarAction({ ...scope, actionId: entry.id, enabled });
                      await refresh();
                    })}
                  />
                  <button
                    type="button"
                    className="character-asset-row-action character-asset-row-delete"
                    disabled={busy || entry.referenceCount > 0}
                    aria-label={"删除 " + item.name}
                    title={entry.referenceCount ? `正被「${usage}」使用，停用后可删除` : "从动作库删除"}
                    onClick={() => setRemoving(entry)}
                  >
                    <Trash2Icon aria-hidden="true" />
                  </button>
                </>
              )}
            </div>
          );
        })}
      </div>

      {importing && (
        <AvatarActionImportDialog
          characterId={characterId}
          onPickFile={(kind) => api.pickActionImportFile(kind)}
          onSubmitSingle={async (request) => {
            const action = await api.importSingleAvatarAction(request);
            await onImported(1);
            return action;
          }}
          onSubmitPack={async (request) => {
            const actions = await api.importAvatarActionPack(request);
            if (actions.length) await onImported(actions.length);
            return actions;
          }}
          onClose={() => setImporting(false)}
        />
      )}

      <ConfirmDialog
        open={removing !== null}
        title={`从动作库删除「${removing?.name ?? ""}」？`}
        description="删除后所有伙伴都将无法再从库中选择它。已安装的人物包和原始文件会保留。"
        confirmLabel="删除"
        onOpenChange={(open) => { if (!open) setRemoving(null); }}
        onConfirm={async () => {
          if (!removing) return;
          await api.deleteAvatarAction(removing.id);
          await refresh();
        }}
      />
    </div>
  );
}

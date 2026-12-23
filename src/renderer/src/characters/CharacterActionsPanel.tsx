import { memo, useCallback, useLayoutEffect, useMemo, useRef, useState } from "react";
import { PlusIcon, SearchIcon, Trash2Icon } from "lucide-react";
import { ConfirmDialog } from "@/components/confirm-dialog";
import { TooltipIconButton } from "@/components/tooltip-icon-button";
import { Tooltip, TooltipContent, TooltipTrigger } from "@/components/ui/tooltip";
import { Input } from "@/components/ui/input";
import { Switch } from "@/components/ui/switch";
import { Tabs } from "@/components/ui/tabs";
import { SettingsSegmentedTabsList } from "@/settings/SettingsSegmentedTabsList";
import { ipcErrorMessage } from "@/lib/ipcErrorMessage";
import type { CharacterPackage } from "../../../shared/characterPackages";
import type { ActionLibrary, ActionScope, AvatarAction } from "../../../shared/characterAssets";
import { AvatarActionImportDialog } from "./AvatarActionImportDialog";

type Entry = ActionLibrary[number];
type ActionSource = Entry["source"];
type ActionKindFilter = "all" | Entry["kind"];

const SOURCE_OPTIONS = [
  { value: "body", label: "内置" },
  { value: "package", label: "专属" },
  { value: "shared", label: "共享" },
] as const;
const FILTER_OPTIONS = [
  { value: "all", label: "全部" },
  { value: "oneShot", label: "单次" },
  { value: "loop", label: "循环" },
  { value: "performance", label: "舞蹈" },
] as const;

export function CharacterActionsPanel({ characterId, pack }: {
  characterId: string;
  pack: CharacterPackage | undefined;
}) {
  if (!pack) {
    return (
      <div className="character-appearance-panel">
        <div className="character-asset-empty">
          <strong>未找到当前人物包</strong>
          <p>请在「形象」中选择已安装的人物包。</p>
        </div>
      </div>
    );
  }
  return <ActionLibraryView characterId={characterId} packageId={pack.id} />;
}

type Row = Entry & { pending?: boolean; error?: string };
type Removal = Pick<Entry, "id" | "name">;

// Keep the character scope out of row props. IPC returns new objects even when
// every displayed field is identical, so memo compares the individual fields.
const ActionRow = memo(function ActionRow({
  id, name, description, available, enabled, source, pending, error, onRemove, onToggle,
}: Omit<Entry, "key" | "kind"> & {
  pending: boolean;
  error: string;
  onRemove: (item: Removal) => void;
  onToggle: (id: string, enabled: boolean) => void;
}) {
  return (
    <div className="character-asset-row group" role="listitem" aria-busy={pending}>
      <div className="character-asset-row-copy">
        <div className="character-asset-row-title">
          <strong>{name}</strong>
        </div>
        <small className={available ? undefined : "text-destructive!"}>
          {available ? description || "暂无描述" : "动作文件缺失"}
        </small>
        {error && <small role="alert" className="text-destructive!">{error}</small>}
      </div>
      {source === "shared" && (
        <Tooltip>
          <TooltipTrigger
            render={<button type="button" disabled={pending} />}
            className="character-asset-row-action character-asset-row-delete opacity-0 group-hover:opacity-100 focus-visible:opacity-100"
            aria-label={"删除 " + name}
            onClick={() => onRemove({ id, name })}
          >
            <Trash2Icon aria-hidden="true" />
          </TooltipTrigger>
          <TooltipContent>从共享库删除</TooltipContent>
        </Tooltip>
      )}
      <Switch size="sm" checked={enabled} disabled={pending || (!available && !enabled)}
        aria-label={"启用 " + name} onCheckedChange={next => onToggle(id, next)} />
    </div>
  );
});

function ActionLibraryView({ characterId, packageId }: ActionScope) {
  const scope = useMemo(() => ({ characterId, packageId }), [characterId, packageId]);
  const [library, setLibrary] = useState<Row[]>([]);
  const [loaded, setLoaded] = useState<ActionScope | null>(null);
  const ready = useRef<ActionScope | null>(null);
  const writes = useRef(new Map<Promise<unknown>, string | null>());
  const list = useRef<HTMLDivElement>(null);
  const scrollTop = useRef(0);
  const [source, setSource] = useState<ActionSource>("body");
  const [filter, setFilter] = useState<ActionKindFilter>("all");
  const [search, setSearch] = useState("");
  const [onlyEnabled, setOnlyEnabled] = useState(false);
  const initialLoad = loaded === null;
  const loading = loaded !== scope;
  const [importing, setImporting] = useState(false);
  const [removing, setRemoving] = useState<Removal | null>(null);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const api = window.katarune;
  const shared = source === "shared";
  const label = SOURCE_OPTIONS.find(option => option.value === source)!.label;

  // A returning character must see their last write even after A → B → A.
  // Switches can follow the same character across packages. Shared imports
  // and removals affect every character.
  const track = useCallback(async <T,>(operation: Promise<T>, owner: string | null) => {
    writes.current.set(operation, owner);
    try { return await operation; }
    finally { writes.current.delete(operation); }
  }, []);

  useLayoutEffect(() => {
    let current = true;
    setRemoving(null);
    setImporting(false);
    setNotice("");
    setError("");
    async function load() {
      const pending = [...writes.current].filter(([, owner]) => owner === null || owner === scope.characterId);
      if (pending.length) await Promise.allSettled(pending.map(([request]) => request));
      if (!current) return;
      try {
        const rows = await api.listAvatarActions(scope);
        if (current) setLibrary(rows);
      } catch (cause) {
        if (!current) return;
        setLibrary([]);
        setError(ipcErrorMessage(cause, "无法加载动作库。"));
      } finally {
        if (current) setLoaded(scope);
      }
    }
    void load();
    return () => { current = false; };
  }, [api, scope]);

  useLayoutEffect(() => {
    if (loaded !== scope) return;
    ready.current = scope;
    if (list.current) list.current.scrollTop = scrollTop.current;
    return () => { ready.current = null; };
  }, [loaded, scope]);

  const toggle = useCallback(async (id: string, enabled: boolean) => {
    const owner = ready.current;
    if (!owner) return;
    function patch(change: Partial<Pick<Row, "enabled" | "pending" | "error">>) {
      if (ready.current !== owner) return;
      setLibrary(rows => rows.map(row => row.id === id ? { ...row, ...change } : row));
    }
    patch({ pending: true, error: "" });
    try {
      await track(api.toggleAvatarAction({ ...owner, actionId: id, enabled }), owner.characterId);
      patch({ enabled, pending: false });
    } catch (cause) {
      patch({ error: ipcErrorMessage(cause, "动作操作失败。"), pending: false });
    }
  }, [api, track]);

  function onImported(actions: AvatarAction[]) {
    if (ready.current !== scope) return;
    setLibrary(rows => {
      const merged = new Map(rows.map(row => [row.id, row]));
      for (const a of actions) merged.set(a.id, {
        source: "shared", id: a.id, key: a.key, name: a.name, description: a.description,
        kind: a.playback.kind, enabled: merged.get(a.id)?.enabled ?? false, available: true,
      });
      return [...merged.values()];
    });
    setSource("shared");
    setFilter("all");
    setSearch("");
    setOnlyEnabled(false);
    setNotice(`已导入 ${actions.length} 项。`);
  }

  const items = library.filter(item => item.source === source);
  const query = search.trim().toLowerCase();
  const visible = items.filter((item) =>
    (filter === "all" || item.kind === filter) &&
    (!shared || !onlyEnabled || item.enabled) &&
    (!query || [item.name, item.description, item.key].some((text) => text?.toLowerCase().includes(query))),
  );

  return (
    <div className="character-appearance-panel min-h-72! gap-3!">
      <div className="flex items-center gap-2">
        <Tabs
          className="flex-1 gap-0"
          value={source}
          onValueChange={(value) => {
            if (value === "shared" || value === "body" || value === "package") {
              setSource(value);
              setFilter("all");
              setSearch("");
              setNotice("");
            }
          }}
        >
          <SettingsSegmentedTabsList
            aria-label="动作来源"
            className="w-full grid-cols-3"
            options={SOURCE_OPTIONS}
          />
        </Tabs>
        <TooltipIconButton
          type="button"
          aria-label="导入动作"
          tooltip="导入动作"
          variant="default"
          size="icon-sm"
          className="size-7 border-0"
          data-testid="import-avatar-action"
          disabled={initialLoad}
          onClick={() => setImporting(true)}
        >
          <PlusIcon aria-hidden="true" />
        </TooltipIconButton>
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

      {error && <p className="px-0.5 text-xs text-destructive" role="alert">{error}</p>}
      {(initialLoad || notice) && (
        <p className="px-0.5 text-xs text-muted-foreground" role="status">
          {initialLoad ? "正在处理…" : notice}
        </p>
      )}

      <div
        ref={list}
        className="character-asset-list [overflow-anchor:none]"
        role="list"
        aria-label={label + "动作"}
        aria-busy={loading}
        inert={loading}
        onScroll={({ currentTarget }) => {
          if (currentTarget.scrollHeight > currentTarget.clientHeight) scrollTop.current = currentTarget.scrollTop;
        }}
      >
        {!initialLoad && !error && visible.length === 0 && (
          <div className="character-asset-empty">
            <strong>{items.length ? "没有匹配的动作" : `暂无${label}动作`}</strong>
            {shared && !items.length && <p>点击右上角加号导入动作或动作包。</p>}
          </div>
        )}
        {visible.map(item => (
          <ActionRow
            key={item.id}
            id={item.id}
            name={item.name}
            description={item.description}
            source={item.source}
            available={item.available}
            enabled={item.enabled}
            pending={item.pending ?? false}
            error={item.error ?? ""}
            onRemove={setRemoving}
            onToggle={toggle}
          />
        ))}
      </div>

      {importing && !loading && (
        <AvatarActionImportDialog
          characterId={characterId}
          onPickFile={(kind) => api.pickActionImportFile(kind)}
          onSubmitSingle={async (request) => {
            const action = await track(api.importSingleAvatarAction(request), null);
            onImported([action]);
            return action;
          }}
          onSubmitPack={async (request) => {
            const actions = await track(api.importAvatarActionPack(request), null);
            if (actions.length) onImported(actions);
            return actions;
          }}
          onClose={() => { if (ready.current === scope) setImporting(false); }}
        />
      )}

      <ConfirmDialog
        open={removing !== null && !loading}
        title={`从动作库删除「${removing?.name ?? ""}」？`}
        description="将从所有角色中移除该动作。正在播放的动作会自然结束，原始文件会保留。"
        confirmLabel="删除"
        onOpenChange={(open) => { if (!open && ready.current === scope) setRemoving(null); }}
        onConfirm={async () => {
          if (!removing || ready.current !== scope) return;
          await track(api.deleteAvatarAction(removing.id), null);
          if (ready.current !== scope) return;
          setLibrary(rows => rows.filter(row => row.id !== removing.id));
        }}
      />
    </div>
  );
}

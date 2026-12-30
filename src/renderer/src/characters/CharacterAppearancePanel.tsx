import { useEffect, useLayoutEffect, useRef, useState } from "react";
import { Tabs as TabsPrimitive } from "@base-ui/react/tabs";
import { Trash2Icon } from "lucide-react";
import {
  AppContextMenu,
  AppContextMenuItem,
} from "@/components/app-context-menu";
import { ConfirmDialog } from "@/components/confirm-dialog";
import { Label } from "@/components/ui/label";
import { OptionSelect } from "@/components/ui/option-select";
import { Switch } from "@/components/ui/switch";
import { TabsIndicator } from "@/components/ui/tabs";
import { ipcErrorMessage } from "@/lib/ipcErrorMessage";
import {
  prefersReducedMotion,
  resetSmoothScroll,
  useScrollFade,
} from "@/lib/smoothScroll";
import { notify } from "../notifications";
import { CharacterImage } from "./CharacterImage";
import type {
  CharacterPackage,
  SelectedPackageOptions,
} from "../../../shared/characterPackages";

interface CharacterAppearancePanelProps {
  readonly characterId: string;
  readonly selectedPackageId: string;
  readonly packages: readonly CharacterPackage[];
  readonly busy: boolean;
  readonly onBindPackage: (id: string) => void;
  readonly onRemovePackage: (id: string) => Promise<void>;
}

export function CharacterAppearancePanel({
  characterId,
  selectedPackageId,
  packages,
  busy,
  onBindPackage,
  onRemovePackage,
}: CharacterAppearancePanelProps): React.JSX.Element {
  const [removing, setRemoving] = useState<CharacterPackage | null>(null);
  const [loadedOptions, setLoadedOptions] = useState<{
    readonly scopeKey: string;
    readonly items: SelectedPackageOptions;
  } | null>(null);
  const [pendingOptionKeys, setPendingOptionKeys] = useState<ReadonlySet<string>>(new Set());
  const pendingWritesRef = useRef(new Map<Promise<unknown>, string>());
  const listRef = useRef<HTMLDivElement>(null);
  const selectedItem = useRef<HTMLButtonElement>(null);
  const hasPositionedRef = useRef(false);
  const scrollFade = useScrollFade(listRef, "y");

  const selectedPack = packages.find((pack) => pack.id === selectedPackageId);
  const optionDefinitions = selectedPack?.manifest.options;
  const hasOptionDefs = (optionDefinitions?.length ?? 0) > 0;
  const scopeKey = `${characterId}:${selectedPackageId}`;
  const activeScopeRef = useRef(scopeKey);
  activeScopeRef.current = scopeKey;

  useEffect(() => {
    setPendingOptionKeys(new Set());
    if (!hasOptionDefs) {
      setLoadedOptions(null);
      return;
    }
    let active = true;
    const load = async (): Promise<void> => {
      const pending = [...pendingWritesRef.current]
        .filter(([, owner]) => owner === scopeKey)
        .map(([request]) => request);
      if (pending.length > 0) await Promise.allSettled(pending);
      if (!active) return;
      try {
        const items = await window.katarune.getCharacterPackageOptions({
          characterId,
          packageId: selectedPackageId,
        });
        if (active) setLoadedOptions({ scopeKey, items });
      } catch {
        if (active) setLoadedOptions({ scopeKey, items: [] });
      }
    };
    void load();
    return () => {
      active = false;
    };
  }, [characterId, hasOptionDefs, optionDefinitions, scopeKey, selectedPackageId]);

  const options = hasOptionDefs && loadedOptions?.scopeKey === scopeKey
    ? loadedOptions.items
    : [];

  const updateOption = async (key: string, value: boolean | string): Promise<void> => {
    if (busy || pendingOptionKeys.has(key)) return;
    const requestScope = scopeKey;
    const previous = options.find((item) => item.key === key)?.value;
    if (previous === undefined || previous === value) return;

    setPendingOptionKeys((current) => new Set(current).add(key));
    setLoadedOptions((current) => {
      if (!current || current.scopeKey !== requestScope) return current;
      return {
        scopeKey: requestScope,
        items: current.items.map((item) => {
          if (item.key !== key) return item;
          return item.type === "boolean"
            ? { ...item, value: Boolean(value) }
            : { ...item, value: String(value) };
        }),
      };
    });

    const request = window.katarune.setCharacterPackageOption({
      characterId,
      packageId: selectedPackageId,
      key,
      value,
    });
    pendingWritesRef.current.set(request, requestScope);
    try {
      await request;
    } catch (error) {
      if (activeScopeRef.current === requestScope) {
        setLoadedOptions((current) => {
          if (!current || current.scopeKey !== requestScope) return current;
          return {
            scopeKey: requestScope,
            items: current.items.map((item) => {
              if (item.key !== key) return item;
              return item.type === "boolean"
                ? { ...item, value: Boolean(previous) }
                : { ...item, value: String(previous) };
            }),
          };
        });
      }
      notify({
        channel: "toast",
        level: "error",
        message: ipcErrorMessage(error, "更新形象选项失败，请重试。"),
        dedupeKey: `package-option:${characterId}:${key}`,
      });
    } finally {
      pendingWritesRef.current.delete(request);
      if (activeScopeRef.current === requestScope) {
        setPendingOptionKeys((current) => {
          const next = new Set(current);
          next.delete(key);
          return next;
        });
      }
    }
  };

  useLayoutEffect(() => {
    const item = selectedItem.current;
    const list = listRef.current;
    if (!item || !list || list.clientHeight === 0) return;
    resetSmoothScroll(list);
    const behavior: ScrollBehavior =
      hasPositionedRef.current && !prefersReducedMotion() ? "smooth" : "instant";
    item.scrollIntoView({ block: "nearest", behavior });
    hasPositionedRef.current = true;
  }, [selectedPackageId]);

  return (
    <TabsPrimitive.Root
      className="character-appearance-panel character-package-panel"
      orientation="vertical"
      value={selectedPackageId}
      onValueChange={(next) => {
        if (typeof next === "string" && next !== selectedPackageId) {
          onBindPackage(next);
        }
      }}
    >
      {options.length > 0 ? (
        <div
          className="character-package-options"
          data-count={options.length === 1 ? "single" : "multi"}
          aria-label="形象选项"
          data-testid="body-package-options"
        >
          {options.map((option) => {
            const optionId = `character-package-option-${option.key}`;
            const disabled = busy || pendingOptionKeys.has(option.key);
            return (
              <div
                key={option.key}
                className="character-package-option"
                data-testid={`body-package-option-${option.key}`}
              >
                <Label className="character-package-option-label" htmlFor={optionId}>
                  {option.name}
                </Label>
                {option.type === "boolean" ? (
                  <Switch
                    id={optionId}
                    size="sm"
                    checked={option.value}
                    disabled={disabled}
                    aria-label={option.name}
                    data-testid={`body-package-option-control-${option.key}`}
                    onCheckedChange={(checked) => { void updateOption(option.key, checked); }}
                  />
                ) : (
                  <OptionSelect
                    id={optionId}
                    label={option.name}
                    value={option.value}
                    disabled={disabled}
                    triggerClassName="character-package-option-select"
                    options={option.choices.map((choice) => ({
                      value: choice.value,
                      label: choice.name,
                    }))}
                    onValueChange={(next) => { void updateOption(option.key, next); }}
                  />
                )}
              </div>
            );
          })}
        </div>
      ) : null}
      <TabsPrimitive.List
        ref={listRef}
        className="character-package-list scrollbar-hidden scroll-fade-y"
        data-scroll-fade={scrollFade}
        aria-label="已安装的人物包"
      >
        <TabsIndicator className="character-package-indicator" />
        {packages.map((pack) => {
          const selected = pack.id === selectedPackageId;
          const { name } = pack.manifest;
          const inUse = pack.referenceCount > 0 || selected;
          const removeDisabled = busy || pack.builtin || inUse;
          const removeLabel = pack.builtin
            ? "不可删除"
            : inUse
              ? "使用中"
              : "删除";
          const removeTitle = pack.builtin
            ? "内置形象不可删除"
            : inUse
              ? "正在使用，切换后可删除"
              : undefined;
          return (
            <AppContextMenu
              key={pack.id}
              popupTestId={`body-package-menu-${pack.id}`}
              triggerClassName="character-package-item"
              trigger={
                <TabsPrimitive.Tab
                  ref={selected ? selectedItem : null}
                  value={pack.id}
                  className="character-package-choice"
                  disabled={busy}
                  data-testid={`body-package-item-${pack.id}`}
                >
                  <span className="character-package-name" title={name}>{name}</span>
                  <CharacterImage className="character-package-portrait" assetId={pack.thumbnailAssetId} />
                </TabsPrimitive.Tab>
              }
            >
              <AppContextMenuItem
                disabled={removeDisabled}
                title={removeTitle}
                data-testid={`body-package-remove-${pack.id}`}
                onClick={() => setRemoving(pack)}
              >
                <Trash2Icon aria-hidden="true" />
                {removeLabel}
              </AppContextMenuItem>
            </AppContextMenu>
          );
        })}
      </TabsPrimitive.List>
      <ConfirmDialog
        open={removing !== null}
        title={`卸载「${removing?.manifest.name ?? ""}」？`}
        description="将移除本地安装的人物包。原始安装文件与伙伴记忆不会被删除。"
        confirmLabel="卸载"
        onOpenChange={(open) => { if (!open) setRemoving(null); }}
        onConfirm={async () => { if (removing) await onRemovePackage(removing.id); }}
      />
    </TabsPrimitive.Root>
  );
}

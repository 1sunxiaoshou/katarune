import {
  CropIcon,
  DownloadIcon,
  PlusIcon,
  Trash2Icon,
  UploadIcon,
} from "lucide-react";
import {
  useCallback,
  useEffect,
  useRef,
  useState,
  type PointerEvent as ReactPointerEvent,
} from "react";

import {
  AppContextMenu,
  AppContextMenuItem,
  AppContextMenuSeparator,
} from "@/components/app-context-menu";
import { TooltipIconButton } from "@/components/tooltip-icon-button";
import {
  Tooltip,
  TooltipContent,
  TooltipProvider,
  TooltipTrigger,
} from "@/components/ui/tooltip";
import { assetUrl, type Character } from "../../../shared/ipc";

const DRAG_THRESHOLD_PX = 6;

interface CharacterListProps {
  readonly characters: readonly Character[];
  readonly creating: boolean;
  readonly importing: boolean;
  readonly exporting: boolean;
  readonly isDeleteDisabled: (character: Character) => boolean;
  readonly onCreate: () => void;
  readonly onImport: () => void;
  readonly onExport: (character: Character) => void;
  readonly onDeleteRequest: (character: Character) => void;
  readonly onOpenAppearance: (character: Character) => Promise<void>;
  readonly selectedId: string;
  readonly scrollToId: string | null;
  readonly onSelect: (id: string) => void;
}

interface CharacterDockAvatarProps {
  readonly character: Character;
  readonly selected: boolean;
  readonly onClick: () => void;
}

function CharacterDockAvatar({
  character,
  selected,
  onClick,
}: CharacterDockAvatarProps): React.JSX.Element {
  const [portraitFailed, setPortraitFailed] = useState(false);

  useEffect(() => {
    setPortraitFailed(false);
  }, [character.packageThumbnailAssetId, character.packagePortraitAssetId]);

  const portrait =
    portraitFailed
      ? null
      : character.packageThumbnailAssetId || character.packagePortraitAssetId
        ? assetUrl(
            character.packageThumbnailAssetId ??
              character.packagePortraitAssetId!,
          )
        : null;

  return (
    <Tooltip>
      <TooltipTrigger
        render={
          <button
            aria-label={character.name}
            aria-pressed={selected}
            className="character-dock-avatar"
            data-has-portrait={portrait !== null}
            data-selected={selected}
            data-testid="character-list-item"
            type="button"
            onClick={onClick}
          />
        }
      >
        <span className="character-list-portrait character-dock-portrait">
          {portrait !== null ? (
            <img
              alt=""
              draggable={false}
              src={portrait}
              onError={() => setPortraitFailed(true)}
            />
          ) : null}
        </span>
        <span className="sr-only">{character.name}</span>
      </TooltipTrigger>
      <TooltipContent side="top" sideOffset={10}>
        {character.name}
      </TooltipContent>
    </Tooltip>
  );
}

function prefersReducedMotion(): boolean {
  if (typeof window === "undefined") return true;
  return (
    document.documentElement.hasAttribute("data-reduce-motion") ||
    window.matchMedia("(prefers-reduced-motion: reduce)").matches
  );
}

export function CharacterList({
  characters,
  creating,
  importing,
  exporting,
  isDeleteDisabled,
  onCreate,
  onImport,
  onExport,
  onDeleteRequest,
  onOpenAppearance,
  selectedId,
  scrollToId,
  onSelect,
}: CharacterListProps): React.JSX.Element {
  const viewportRef = useRef<HTMLDivElement>(null);
  const trackRef = useRef<HTMLDivElement>(null);
  const [overflow, setOverflow] = useState<"left" | "right" | "both" | "none">("none");
  const dragStateRef = useRef<{
    pointerId: number;
    startX: number;
    startScrollLeft: number;
    moved: boolean;
  } | null>(null);
  const suppressClickRef = useRef(false);
  const hasPositionedRef = useRef(false);

  const selectedCharacter = characters.find((character) => character.id === selectedId);
  const deleteDisabled =
    selectedCharacter === undefined || isDeleteDisabled(selectedCharacter);

  const centerSlot = useCallback((characterId: string, behavior: ScrollBehavior): void => {
    const viewport = viewportRef.current;
    const track = trackRef.current;
    if (!viewport || !track) return;
    const slot = Array.from(track.children).find(
      (element): element is HTMLElement =>
        element instanceof HTMLElement &&
        element.getAttribute("data-character-id") === characterId,
    );
    if (!slot) return;

    const maxScrollLeft = Math.max(0, viewport.scrollWidth - viewport.clientWidth);
    if (maxScrollLeft <= 0) return;

    const viewportRect = viewport.getBoundingClientRect();
    const slotRect = slot.getBoundingClientRect();
    const slotCenter =
      viewport.scrollLeft + (slotRect.left - viewportRect.left) + slotRect.width / 2;
    const target = Math.max(
      0,
      Math.min(maxScrollLeft, slotCenter - viewport.clientWidth / 2),
    );
    if (Math.abs(target - viewport.scrollLeft) > 0.5) {
      viewport.scrollTo({
        left: target,
        behavior: prefersReducedMotion() ? "instant" : behavior,
      });
    }
  }, []);

  useEffect(() => {
    const viewport = viewportRef.current;
    const track = trackRef.current;
    if (!viewport || !track) return;

    const updateOverflow = (): void => {
      const left = viewport.scrollLeft > 1;
      const right = viewport.scrollWidth - viewport.clientWidth - viewport.scrollLeft > 1;
      setOverflow(left ? (right ? "both" : "left") : (right ? "right" : "none"));
    };

    const handleWheel = (event: WheelEvent): void => {
      if (event.ctrlKey || Math.abs(event.deltaX) >= Math.abs(event.deltaY)) return;
      const step = event.deltaMode === WheelEvent.DOM_DELTA_LINE ? 16
        : event.deltaMode === WheelEvent.DOM_DELTA_PAGE ? viewport.clientWidth : 1;
      const before = viewport.scrollLeft;
      viewport.scrollLeft += event.deltaY * step;
      if (viewport.scrollLeft !== before) event.preventDefault();
    };

    const observer = new ResizeObserver(updateOverflow);
    observer.observe(viewport);
    observer.observe(track);
    viewport.addEventListener("scroll", updateOverflow, { passive: true });
    viewport.addEventListener("wheel", handleWheel, { passive: false });
    updateOverflow();
    return () => {
      observer.disconnect();
      viewport.removeEventListener("scroll", updateOverflow);
      viewport.removeEventListener("wheel", handleWheel);
    };
  }, []);

  useEffect(() => {
    const targetId = scrollToId ?? selectedId;
    const behavior: ScrollBehavior = hasPositionedRef.current ? "smooth" : "instant";
    centerSlot(targetId, behavior);
    hasPositionedRef.current = true;
  }, [centerSlot, characters.length, scrollToId, selectedId]);

  const handlePointerDown = (
    event: ReactPointerEvent<HTMLDivElement>,
  ): void => {
    if (event.pointerType !== "mouse" || event.button !== 0) return;
    const viewport = viewportRef.current;
    if (!viewport || viewport.scrollWidth <= viewport.clientWidth) return;
    dragStateRef.current = {
      pointerId: event.pointerId,
      startX: event.clientX,
      startScrollLeft: viewport.scrollLeft,
      moved: false,
    };
    suppressClickRef.current = false;
  };

  const handlePointerMove = (
    event: ReactPointerEvent<HTMLDivElement>,
  ): void => {
    const drag = dragStateRef.current;
    const viewport = viewportRef.current;
    if (!drag || !viewport || drag.pointerId !== event.pointerId) return;
    const deltaX = event.clientX - drag.startX;
    if (!drag.moved && Math.abs(deltaX) >= DRAG_THRESHOLD_PX) {
      drag.moved = true;
      suppressClickRef.current = true;
      viewport.setPointerCapture(event.pointerId);
    }
    if (drag.moved) {
      viewport.scrollLeft = drag.startScrollLeft - deltaX;
    }
  };

  const finishDrag = (event: ReactPointerEvent<HTMLDivElement>): void => {
    const drag = dragStateRef.current;
    const viewport = viewportRef.current;
    if (!drag || drag.pointerId !== event.pointerId) return;
    dragStateRef.current = null;
    if (viewport && viewport.hasPointerCapture(event.pointerId)) {
      viewport.releasePointerCapture(event.pointerId);
    }
    if (drag.moved) {
      window.setTimeout(() => {
        suppressClickRef.current = false;
      }, 0);
    }
  };

  return (
    <TooltipProvider delay={120}>
      <aside className="character-dock" aria-label="角色列表">
        <div className="character-dock-inner">
          <div
            ref={viewportRef}
            className="character-dock-viewport"
            data-testid="character-list"
            onPointerCancel={finishDrag}
            onPointerDown={handlePointerDown}
            data-overflow={overflow}
            onPointerLeave={(event) => {
              if (!dragStateRef.current?.moved) finishDrag(event);
            }}
            onLostPointerCapture={finishDrag}
            onPointerMove={handlePointerMove}
            onPointerUp={finishDrag}
            onKeyDown={(event) => {
              if (event.key !== "ArrowLeft" && event.key !== "ArrowRight") return;
              const slot = (event.target as HTMLElement).closest("[data-character-id]");
              const next = event.key === "ArrowLeft" ? slot?.previousElementSibling : slot?.nextElementSibling;
              const id = next?.getAttribute("data-character-id");
              if (!id) return;
              event.preventDefault();
              next?.querySelector("button")?.focus({ preventScroll: true });
              onSelect(id);
            }}
          >
            <div ref={trackRef} className="character-dock-track">
              {characters.map((character) => (
                <div
                  className="character-dock-slot"
                  data-character-id={character.id}
                  key={character.id}
                >
                  <AppContextMenu
                    popupTestId="character-context-menu"
                    triggerClassName="character-dock-menu-trigger"
                    trigger={
                      <CharacterDockAvatar
                        character={character}
                        selected={character.id === selectedId}
                        onClick={() => {
                          if (suppressClickRef.current) return;
                          if (character.id !== selectedId) {
                            onSelect(character.id);
                          } else {
                            centerSlot(character.id, "smooth");
                          }
                        }}
                      />
                    }
                  >
                    <AppContextMenuItem
                      data-testid="character-context-portrait"
                      onClick={() => void onOpenAppearance(character)}
                    >
                      <CropIcon aria-hidden="true" />
                      编辑形象
                    </AppContextMenuItem>
                    <AppContextMenuItem
                      data-testid="character-context-export"
                      disabled={exporting}
                      onClick={() => onExport(character)}
                    >
                      <UploadIcon aria-hidden="true" />
                      导出角色
                    </AppContextMenuItem>
                    <AppContextMenuSeparator />
                    <AppContextMenuItem
                      danger
                      data-testid="character-context-delete"
                      disabled={isDeleteDisabled(character)}
                      title={
                        isDeleteDisabled(character)
                          ? "至少需要保留一个角色"
                          : undefined
                      }
                      onClick={() => onDeleteRequest(character)}
                    >
                      <Trash2Icon aria-hidden="true" />
                      {isDeleteDisabled(character)
                        ? "至少保留一个角色"
                        : "删除角色"}
                    </AppContextMenuItem>
                  </AppContextMenu>
                </div>
              ))}
            </div>
          </div>

          <div className="character-dock-actions">
            <TooltipIconButton
              aria-label="新增角色"
              className="character-dock-action"
              data-testid="character-create"
              disabled={creating}
              side="top"
              tooltip="新增角色"
              onClick={onCreate}
            >
              <PlusIcon aria-hidden="true" strokeWidth={2.4} />
            </TooltipIconButton>
            <span className="character-dock-actions-divider" aria-hidden="true" />
            <TooltipIconButton
              aria-label="从人物包创建角色"
              className="character-dock-action"
              data-testid="character-import"
              disabled={importing}
              side="top"
              tooltip="从人物包创建角色"
              onClick={onImport}
            >
              <DownloadIcon aria-hidden="true" strokeWidth={2.2} />
            </TooltipIconButton>
            <span className="character-dock-actions-divider" aria-hidden="true" />
            <TooltipIconButton
              aria-label="导出角色"
              className="character-dock-action"
              data-testid="character-export"
              disabled={exporting || !selectedCharacter}
              side="top"
              tooltip="导出角色"
              onClick={() => {
                if (selectedCharacter) onExport(selectedCharacter);
              }}
            >
              <UploadIcon aria-hidden="true" strokeWidth={2.2} />
            </TooltipIconButton>
            <span className="character-dock-actions-divider" aria-hidden="true" />
            <TooltipIconButton
              aria-label={deleteDisabled ? "至少保留一个角色" : "删除角色"}
              className="character-dock-action character-dock-action-delete"
              data-testid="character-delete"
              disabled={deleteDisabled}
              side="top"
              tooltip={deleteDisabled ? "至少保留一个角色" : "删除角色"}
              onClick={() => {
                if (selectedCharacter) onDeleteRequest(selectedCharacter);
              }}
            >
              <Trash2Icon aria-hidden="true" strokeWidth={2.3} />
            </TooltipIconButton>
          </div>
        </div>
      </aside>
    </TooltipProvider>
  );
}

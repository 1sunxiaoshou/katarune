import {
  DownloadIcon,
  PlusIcon,
  Trash2Icon,
  UploadIcon,
} from "lucide-react";
import {
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
} from "react";
import useEmblaCarousel from "embla-carousel-react";
import { WheelGesturesPlugin } from "embla-carousel-wheel-gestures";

import { TooltipIconButton } from "@/components/tooltip-icon-button";
import {
  Tooltip,
  TooltipContent,
  TooltipProvider,
  TooltipTrigger,
} from "@/components/ui/tooltip";
import { prefersReducedMotion, type ScrollFade } from "@/lib/smoothScroll";
import type { Character } from "../../../shared/ipc";
import { CharacterImage } from "./CharacterImage";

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
  return (
    <Tooltip>
      <TooltipTrigger
        render={
          <button
            aria-label={character.name}
            aria-pressed={selected}
            className="character-dock-avatar"
            data-selected={selected}
            data-testid="character-list-item"
            type="button"
            onClick={onClick}
          />
        }
      >
        <span className="character-list-portrait character-dock-portrait">
          <CharacterImage assetId={character.packageThumbnailAssetId} />
        </span>
        <span className="sr-only">{character.name}</span>
      </TooltipTrigger>
      <TooltipContent side="top" sideOffset={10}>
        {character.name}
      </TooltipContent>
    </Tooltip>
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
  selectedId,
  scrollToId,
  onSelect,
}: CharacterListProps): React.JSX.Element {
  const plugins = useMemo(() => [WheelGesturesPlugin({ forceWheelAxis: "y" })], []);
  const [emblaRef, emblaApi] = useEmblaCarousel(
    {
      axis: "x",
      align: "center",
      containScroll: "trimSnaps",
      dragFree: false,
      dragThreshold: 6,
      skipSnaps: true,
      duration: 22,
    },
    plugins,
  );
  const [scrollFade, setScrollFade] = useState<ScrollFade>("none");
  const hasPositionedRef = useRef(false);

  const selectedCharacter = characters.find((character) => character.id === selectedId);
  const deleteDisabled =
    selectedCharacter === undefined || isDeleteDisabled(selectedCharacter);

  const centerSlot = useCallback(
    (characterId: string, jump: boolean): void => {
      if (!emblaApi) return;
      const index = characters.findIndex((character) => character.id === characterId);
      if (index < 0) return;
      emblaApi.scrollTo(index, jump || prefersReducedMotion());
    },
    [characters, emblaApi],
  );

  useEffect(() => {
    if (!emblaApi) return;
    const updateFade = (): void => {
      if (emblaApi.scrollSnapList().length <= 1) {
        setScrollFade("none");
        return;
      }
      const progress = emblaApi.scrollProgress();
      const start = progress > 0.005;
      const end = progress < 0.995;
      setScrollFade(start ? (end ? "both" : "start") : (end ? "end" : "none"));
    };
    updateFade();
    emblaApi.on("scroll", updateFade);
    emblaApi.on("reInit", updateFade);
    emblaApi.on("select", updateFade);
    return () => {
      emblaApi.off("scroll", updateFade);
      emblaApi.off("reInit", updateFade);
      emblaApi.off("select", updateFade);
    };
  }, [emblaApi]);

  useEffect(() => {
    if (!emblaApi) return;
    const targetId = scrollToId ?? selectedId;
    centerSlot(targetId, !hasPositionedRef.current);
    hasPositionedRef.current = true;
  }, [centerSlot, characters.length, emblaApi, scrollToId, selectedId]);

  return (
    <TooltipProvider delay={120}>
      <aside className="character-dock" aria-label="角色列表">
        <div className="character-dock-inner">
          <div
            ref={emblaRef}
            className="character-dock-viewport scroll-fade-x"
            data-lenis-prevent
            data-scroll-fade={scrollFade}
            data-testid="character-list"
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
            <div className="character-dock-track">
              {characters.map((character) => (
                <div
                  className="character-dock-slot"
                  data-character-id={character.id}
                  key={character.id}
                >
                  <CharacterDockAvatar
                    character={character}
                    selected={character.id === selectedId}
                    onClick={() => {
                      if (character.id !== selectedId) {
                        onSelect(character.id);
                      } else {
                        centerSlot(character.id, false);
                      }
                    }}
                  />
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
              aria-label="导入角色"
              className="character-dock-action"
              data-testid="character-import"
              disabled={importing}
              side="top"
              tooltip="导入角色"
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

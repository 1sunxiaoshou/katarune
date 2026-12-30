import { forwardRef, type ButtonHTMLAttributes } from "react";
import { cn } from "@/lib/utils";
import type { Character } from "../../../shared/ipc";
import { CharacterImage } from "./CharacterImage";
import { getCharacterNameReading } from "./characterName";

interface CharacterCardProps
  extends Omit<ButtonHTMLAttributes<HTMLButtonElement>, "onSelect"> {
  readonly character: Character;
  readonly selected: boolean;
  readonly onSelect?: () => void;
  readonly testId?: string;
}

export const CharacterCard = forwardRef<HTMLButtonElement, CharacterCardProps>(
  function CharacterCard(
    {
      character,
      className,
      selected,
      onSelect,
      testId = "character-list-item",
      ...buttonProps
    },
    ref,
  ): React.JSX.Element {
    const reading = getCharacterNameReading(character.name);
    return (
      <button
        {...buttonProps}
        ref={ref}
        className={cn("character-list-item", className)}
        data-selected={selected}
        data-testid={testId}
        type="button"
        onClick={onSelect}
      >
        <span className="character-list-portrait">
          <CharacterImage assetId={character.packageThumbnailAssetId} />
        </span>
        <span className="character-list-copy">
          <strong>{character.name}</strong>
          <em
            data-reading-kind={reading.kind}
            data-testid="character-list-reading"
            lang={reading.kind === "pinyin" ? "zh-Latn-pinyin" : "en"}
          >
            {reading.text}
          </em>
        </span>
        <span className="character-list-spark" aria-hidden="true">✦</span>
      </button>
    );
  },
);

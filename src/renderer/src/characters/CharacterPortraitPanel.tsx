import { useState } from "react";
import { assetUrl, type Character } from "../../../shared/ipc";

interface CharacterPortraitPanelProps {
  readonly character: Character;
}

export function CharacterPortraitPanel({
  character,
}: CharacterPortraitPanelProps): React.JSX.Element {
  const [flip, setFlip] = useState(() => ({
    characterId: character.id,
    visibleAssetId: null as string | null,
    outgoingAssetId: null as string | null,
  }));

  if (flip.characterId !== character.id) {
    setFlip({
      characterId: character.id,
      visibleAssetId: null,
      outgoingAssetId: flip.visibleAssetId ?? flip.outgoingAssetId,
    });
  }

  return (
    <section className="character-art-panel" aria-label="角色立绘">
      <PortraitFlip
        key={character.id}
        character={character}
        outgoingAssetId={flip.outgoingAssetId}
        onFlipEnd={() =>
          setFlip((current) => ({ ...current, outgoingAssetId: null }))
        }
        onPortraitReady={(assetId) =>
          setFlip((current) => ({ ...current, visibleAssetId: assetId }))
        }
      />
    </section>
  );
}

interface PortraitFlipProps {
  readonly character: Character;
  readonly outgoingAssetId: string | null;
  readonly onFlipEnd: () => void;
  readonly onPortraitReady: (assetId: string | null) => void;
}

function PortraitFlip({
  character,
  outgoingAssetId,
  onFlipEnd,
  onPortraitReady,
}: PortraitFlipProps): React.JSX.Element {
  const assetId = character.packagePortraitAssetId ?? null;
  const [result, setResult] = useState<{ assetId: string; loaded: boolean } | null>(null);
  const ready = assetId === null || result?.assetId === assetId;

  return (
    <div className="character-art" data-ready={ready}>
      {outgoingAssetId !== null && (
        <img
          alt=""
          aria-hidden="true"
          className="character-art-outgoing"
          src={assetUrl(outgoingAssetId)}
          onAnimationEnd={onFlipEnd}
        />
      )}
      {assetId !== null && !(ready && result?.loaded === false) && (
        <img
          key={assetId}
          alt={`${character.name}的立绘`}
          className="character-art-incoming"
          src={assetUrl(assetId)}
          onLoad={() => {
            setResult({ assetId, loaded: true });
            onPortraitReady(assetId);
          }}
          onError={() => {
            setResult({ assetId, loaded: false });
            onPortraitReady(null);
          }}
        />
      )}
    </div>
  );
}

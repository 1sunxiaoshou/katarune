import { useState } from "react";
import type { Character } from "../../../shared/ipc";
import { CharacterImage } from "./CharacterImage";

export function CharacterPortraitPanel({
  character,
}: { readonly character: Character }): React.JSX.Element {
  const assetId = character.packagePortraitAssetId ?? null;
  // null represents the placeholder. undefined means nothing has loaded yet.
  const [visible, setVisible] = useState<string | null>();
  const [outgoing, setOutgoing] = useState<string | null>();
  const ready = visible === assetId;
  const previous = ready ? outgoing : visible;

  return (
    <section className="character-art-panel" aria-label="角色立绘">
      <div className="character-art" data-ready={ready}>
        {previous !== undefined && (
          <CharacterImage
            aria-hidden="true"
            className="character-art-outgoing"
            variant="portrait"
            assetId={previous}
            onAnimationEnd={() => setOutgoing(undefined)}
          />
        )}
        <CharacterImage
          key={assetId}
          alt={`${character.name}的立绘`}
          className="character-art-incoming"
          variant="portrait"
          assetId={assetId}
          onLoad={() => {
            setOutgoing(visible);
            setVisible(assetId);
          }}
        />
      </div>
    </section>
  );
}

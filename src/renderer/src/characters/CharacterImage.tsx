import type { ComponentPropsWithoutRef } from "react";
import { assetUrl } from "../../../shared/assets";
import portrait from "./placeholder/portrait.png";
import thumbnail from "./placeholder/thumbnail.png";

type CharacterImageProps = Omit<ComponentPropsWithoutRef<"img">, "src" | "onError"> & {
  readonly assetId: string | null | undefined;
  readonly variant?: "portrait" | "thumbnail";
};

export function CharacterImage({
  assetId,
  variant = "thumbnail",
  alt = "",
  ...props
}: CharacterImageProps): React.JSX.Element {
  const fallback = variant === "portrait" ? portrait : thumbnail;
  return (
    <img
      {...props}
      alt={alt}
      draggable={false}
      src={assetId ? assetUrl(assetId) : fallback}
      onError={({ currentTarget }) => {
        if (currentTarget.getAttribute("src") !== fallback) currentTarget.src = fallback;
      }}
    />
  );
}

import * as z from "zod/mini";
import catalog from "../../unity/KataruneAvatar/Assets/Katarune/Resources/Backgrounds/BackgroundCatalog.json";

export const avatarBackgroundSchema = z.enum(catalog.entries.map(entry => entry.key));
export type AvatarBackground = z.infer<typeof avatarBackgroundSchema>;
export const DEFAULT_AVATAR_BACKGROUND = "film";
export const AVATAR_BACKGROUND_OPTIONS = catalog.entries.map(entry => ({
  value: entry.key,
  label: entry.displayName,
}));

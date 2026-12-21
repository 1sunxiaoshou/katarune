import * as z from "zod/mini";
import catalog from "../../unity/KataruneAvatar/Assets/Katarune/Resources/Backgrounds/BackgroundCatalog.json";

export const avatarBackgroundSchema = z.enum(catalog.entries.map(entry => entry.key));
export const avatarSceneTypeSchema = z.enum(["stage", "world"]);
export type AvatarSceneType = z.infer<typeof avatarSceneTypeSchema>;
const sceneNames: Record<AvatarSceneType, string> = { stage: "舞台", world: "世界" };
export type AvatarBackground = z.infer<typeof avatarBackgroundSchema>;
export const DEFAULT_AVATAR_BACKGROUND = "film";
export const AVATAR_BACKGROUND_OPTIONS = catalog.entries.map(entry => ({
  value: entry.key,
  label: `${sceneNames[avatarSceneTypeSchema.parse(entry.sceneType)]} · ${entry.displayName}`,
}));

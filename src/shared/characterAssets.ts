import { z } from "zod";
import { actionKeySchema, actionPlaybackSchema, type PackageProgress } from "./characterPackages";
import type {
  Character,
  ExportCharacterResult,
  ImportCharacterResult,
  ReplaceCharacterImageResult,
} from "./characters";

export const DEFAULT_MODEL_ID = "builtin:default";

export const avatarModelIdSchema = z.union([
  z.literal(DEFAULT_MODEL_ID),
  z.uuid(),
]);

export const characterActionRoleSchema = z.enum(["active", "idleVariation"]);
export type CharacterActionRole = z.infer<typeof characterActionRoleSchema>;

const trimmedText = (max: number, multiline = false) =>
  z
    .string()
    .transform((value) => value.trim())
    .refine(
      (value) =>
        value.length > 0 &&
        [...value].length <= max &&
        !(
          multiline
            ? /[\u0000-\u0008\u000b\u000c\u000e-\u001f\u007f]/
            : /[\u0000-\u001f\u007f]/
        ).test(value),
      "文本为空、过长或包含控制字符。",
    );

export const avatarModelSchema = z.strictObject({
  id: avatarModelIdSchema,
  builtin: z.boolean(),
  name: z.string(),
  version: z.string(),
  author: z.string().nullable(),
  license: z.string().nullable(),
  portraitAssetId: z.uuid().nullable(),
  thumbnailAssetId: z.uuid().nullable(),
  referenceCount: z.number().int().nonnegative(),
});
export type AvatarModel = z.infer<typeof avatarModelSchema>;
export const avatarModelListSchema = z.array(avatarModelSchema);

export const avatarActionSchema = z.strictObject({
  id: z.uuid(),
  builtin: z.boolean(),
  key: actionKeySchema,
  name: z.string(),
  description: z.string(),
  playback: actionPlaybackSchema,
  sourceLabel: z.string().nullable(),
  referenceCount: z.number().int().nonnegative(),
});
export type AvatarAction = z.infer<typeof avatarActionSchema>;
export const avatarActionListSchema = z.array(avatarActionSchema);

export const characterActionMountSchema = z.strictObject({
  actionId: z.uuid(),
  role: characterActionRoleSchema,
});
export type CharacterActionMount = z.infer<typeof characterActionMountSchema>;

export const characterAssetStateSchema = z.strictObject({
  characterId: z.uuid(),
  modelId: avatarModelIdSchema,
  customPortraitAssetId: z.uuid().nullable(),
  customThumbnailAssetId: z.uuid().nullable(),
  idleBaseActionId: z.uuid().nullable(),
  mounts: z.array(characterActionMountSchema),
});
export type CharacterAssetState = z.infer<typeof characterAssetStateSchema>;

export const updateAvatarActionRequestSchema = z
  .strictObject({
    id: z.uuid(),
    name: trimmedText(80).optional(),
    description: trimmedText(1000, true).optional(),
    blendSeconds: z.number().min(0).max(2).optional(),
  })
  .refine(
    (value) =>
      value.name !== undefined ||
      value.description !== undefined ||
      value.blendSeconds !== undefined,
    "至少需要提供一项要修改的动作属性。",
  );

export const characterAssetCharacterRequestSchema = z.strictObject({
  characterId: z.uuid(),
});

export const characterImportRequestSchema = z.strictObject({
  requestId: z.uuid(),
});

export const characterExportRequestSchema = z.strictObject({
  characterId: z.uuid(),
});

export type UpdateAvatarActionRequest = z.infer<typeof updateAvatarActionRequestSchema>;
export type CharacterAssetCharacterRequest = z.infer<typeof characterAssetCharacterRequestSchema>;
export type CharacterImportRequest = z.infer<typeof characterImportRequestSchema>;
export type CharacterExportRequest = z.infer<typeof characterExportRequestSchema>;

export const CHARACTER_ASSET_CHANNELS = {
  replacePortrait: "character-assets:replace-portrait",
  clearPortrait: "character-assets:clear-portrait",
  replaceThumbnail: "character-assets:replace-thumbnail",
  clearThumbnail: "character-assets:clear-thumbnail",
  importCharacter: "character-assets:import-character",
  cancelImport: "character-assets:cancel-import",
  exportCharacter: "character-assets:export-character",
  progress: "character-assets:progress",
} as const;

export interface CharacterAssetsApi {
  replaceCharacterPortrait(request: CharacterAssetCharacterRequest): Promise<ReplaceCharacterImageResult>;
  clearCharacterPortrait(request: CharacterAssetCharacterRequest): Promise<Character>;
  replaceCharacterThumbnail(request: CharacterAssetCharacterRequest): Promise<ReplaceCharacterImageResult>;
  clearCharacterThumbnail(request: CharacterAssetCharacterRequest): Promise<Character>;
  importCharacterFromPackage(request: CharacterImportRequest): Promise<ImportCharacterResult>;
  cancelCharacterPackageFileImport(request: CharacterImportRequest): Promise<{ success: true }>;
  exportCharacterToPackage(request: CharacterExportRequest): Promise<ExportCharacterResult>;
  onCharacterAssetProgress(listener: (progress: PackageProgress) => void): () => void;
}

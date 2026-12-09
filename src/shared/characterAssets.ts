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

export const avatarModelIdRequestSchema = z.strictObject({
  id: avatarModelIdSchema,
});

export const avatarActionIdRequestSchema = z.strictObject({
  id: z.uuid(),
});

export const setCharacterModelRequestSchema = z.strictObject({
  characterId: z.uuid(),
  modelId: avatarModelIdSchema,
});

export const setCharacterActionMountRequestSchema = z.strictObject({
  characterId: z.uuid(),
  actionId: z.uuid(),
  mounted: z.boolean(),
  role: characterActionRoleSchema.optional(),
});

export const setCharacterIdleBaseRequestSchema = z.strictObject({
  characterId: z.uuid(),
  actionId: z.uuid().nullable(),
});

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

export const actionImportFileKindSchema = z.enum(["motion", "audio", "subtitles", "camera"]);
export type ActionImportFileKind = z.infer<typeof actionImportFileKindSchema>;

export const pickActionImportFileRequestSchema = z.strictObject({
  kind: actionImportFileKindSchema,
});

export const pickActionImportFileResultSchema = z.strictObject({
  canceled: z.boolean(),
  token: z.uuid().nullable(),
  fileName: z.string().nullable(),
});

export const importModelRequestSchema = z.strictObject({
  requestId: z.uuid(),
  characterId: z.uuid(),
});

export const importAvatarModelResultSchema = z.strictObject({
  canceled: z.boolean(),
  model: avatarModelSchema.nullable(),
});

export const importActionPackRequestSchema = z.strictObject({
  requestId: z.uuid(),
  characterId: z.uuid(),
});

export const importActionPackResultSchema = z.strictObject({
  canceled: z.boolean(),
  actions: z.array(avatarActionSchema),
});

export const importSingleActionRequestSchema = z.strictObject({
  requestId: z.uuid(),
  characterId: z.uuid(),
  mountToCharacter: z.boolean().default(true),
  name: trimmedText(80),
  description: trimmedText(1000, true),
  kind: z.enum(["oneShot", "loop", "performance"]),
  layer: z.enum(["body", "upperBody", "head"]).optional(),
  blendSeconds: z.number().min(0).max(2).optional(),
  motionToken: z.uuid(),
  enterToken: z.uuid().nullable().optional(),
  exitToken: z.uuid().nullable().optional(),
  audioToken: z.uuid().nullable().optional(),
  subtitlesToken: z.uuid().nullable().optional(),
  cameraToken: z.uuid().nullable().optional(),
});

export const importSingleActionResultSchema = z.strictObject({
  action: avatarActionSchema,
});

export type AvatarModelIdRequest = z.infer<typeof avatarModelIdRequestSchema>;
export type AvatarActionIdRequest = z.infer<typeof avatarActionIdRequestSchema>;
export type SetCharacterModelRequest = z.infer<typeof setCharacterModelRequestSchema>;
export type SetCharacterActionMountRequest = z.infer<typeof setCharacterActionMountRequestSchema>;
export type SetCharacterIdleBaseRequest = z.infer<typeof setCharacterIdleBaseRequestSchema>;
export type UpdateAvatarActionRequest = z.infer<typeof updateAvatarActionRequestSchema>;
export type CharacterAssetCharacterRequest = z.infer<typeof characterAssetCharacterRequestSchema>;
export type CharacterImportRequest = z.infer<typeof characterImportRequestSchema>;
export type CharacterExportRequest = z.infer<typeof characterExportRequestSchema>;
export type PickActionImportFileRequest = z.infer<typeof pickActionImportFileRequestSchema>;
export type PickActionImportFileResult = z.infer<typeof pickActionImportFileResultSchema>;
export type ImportModelRequest = z.infer<typeof importModelRequestSchema>;
export type ImportAvatarModelResult = z.infer<typeof importAvatarModelResultSchema>;
export type ImportActionPackRequest = z.infer<typeof importActionPackRequestSchema>;
export type ImportActionPackResult = z.infer<typeof importActionPackResultSchema>;
export type ImportSingleActionRequest = z.infer<typeof importSingleActionRequestSchema>;
export type ImportSingleActionResult = z.infer<typeof importSingleActionResultSchema>;

export const CHARACTER_ASSET_CHANNELS = {
  listModels: "character-assets:list-models",
  deleteModel: "character-assets:delete-model",
  setCharacterModel: "character-assets:set-model",
  importModel: "character-assets:import-model",
  listActions: "character-assets:list-actions",
  updateAction: "character-assets:update-action",
  deleteAction: "character-assets:delete-action",
  pickActionFile: "character-assets:pick-action-file",
  importSingleAction: "character-assets:import-single-action",
  importActionPack: "character-assets:import-action-pack",
  getCharacterState: "character-assets:get-character-state",
  setCharacterActionMount: "character-assets:set-action-mount",
  setCharacterIdleBase: "character-assets:set-idle-base",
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
  listAvatarModels(): Promise<AvatarModel[]>;
  deleteAvatarModel(request: AvatarModelIdRequest): Promise<{ success: true }>;
  setCharacterModel(request: SetCharacterModelRequest): Promise<Character>;
  importAvatarModel(request: ImportModelRequest): Promise<ImportAvatarModelResult>;
  listAvatarActions(): Promise<AvatarAction[]>;
  updateAvatarAction(request: UpdateAvatarActionRequest): Promise<AvatarAction>;
  deleteAvatarAction(request: AvatarActionIdRequest): Promise<{ success: true }>;
  pickActionImportFile(request: PickActionImportFileRequest): Promise<PickActionImportFileResult>;
  importSingleAvatarAction(request: ImportSingleActionRequest): Promise<ImportSingleActionResult>;
  importAvatarActionPack(request: ImportActionPackRequest): Promise<ImportActionPackResult>;
  getCharacterAssetState(request: CharacterAssetCharacterRequest): Promise<CharacterAssetState>;
  setCharacterActionMount(request: SetCharacterActionMountRequest): Promise<CharacterAssetState>;
  setCharacterIdleBase(request: SetCharacterIdleBaseRequest): Promise<CharacterAssetState>;
  replaceCharacterPortrait(request: CharacterAssetCharacterRequest): Promise<ReplaceCharacterImageResult>;
  clearCharacterPortrait(request: CharacterAssetCharacterRequest): Promise<Character>;
  replaceCharacterThumbnail(request: CharacterAssetCharacterRequest): Promise<ReplaceCharacterImageResult>;
  clearCharacterThumbnail(request: CharacterAssetCharacterRequest): Promise<Character>;
  importCharacterFromPackage(request: CharacterImportRequest): Promise<ImportCharacterResult>;
  cancelCharacterPackageFileImport(request: CharacterImportRequest): Promise<{ success: true }>;
  exportCharacterToPackage(request: CharacterExportRequest): Promise<ExportCharacterResult>;
  onCharacterAssetProgress(listener: (progress: PackageProgress) => void): () => void;
}

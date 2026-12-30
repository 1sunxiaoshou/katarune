import * as z from "zod/mini";
import { THREAD_TITLE_MAX_EXCERPT, THREAD_TITLE_MAX_MESSAGES } from "./threadTitle";
import type { DiagnosticsApi } from "./diagnostics";
import type { Asset } from "./assets";
import {
  characterSchema,
  type Character,
  type CharacterIdRequest,
  type CharacterList,
  type CreateCharacterRequest,
  type DeleteCharacterResult,
  type UpdateCharacterRequest,
} from "./characters";
import { MODEL_TYPES } from "./models";
import type { LiveApi } from "./live";
import { agentAccessModeSchema, type AgentToolsApi } from "./agentTools";
import type { AgentToolSettingsApi } from "./agentToolSettings";
import type { McpApi } from "./mcp";
import type { AppUpdatesApi } from "./appUpdates";
import type { CharacterAssetsApi } from "./characterAssets";
import { PROVIDER_TYPES } from "./providers";
import {
  speechVoiceSchema,
  speechModelMetadataSchema,
  type SpeechModelMetadata,
} from "./speech";

export {
  characterIdRequestSchema,
  characterListSchema,
  characterSchema,
  createCharacterRequestSchema,
  deleteCharacterResultSchema,
  defaultCharacterConfigSchema,
  exportCharacterResultSchema,
  importCharacterResultSchema,
  updateCharacterRequestSchema,
} from "./characters";
export type {
  Character,
  CharacterIdRequest,
  CharacterList,
  CreateCharacterRequest,
  DeleteCharacterResult,
  DefaultCharacterConfig,
  ExportCharacterResult,
  ImportCharacterResult,
  UpdateCharacterRequest,
} from "./characters";
export {
  assetSchema,
  ASSET_KINDS,
  ASSET_STATUSES,
  assetUrl,
  CHAT_ATTACHMENT_LIMITS,
  DEFAULT_ATTACHMENT_MEDIA_TYPE,
  parseAssetUrl,
} from "./assets";
export type { Asset, AssetKind, AssetStatus } from "./assets";
export { MODEL_TYPES } from "./models";
export type { ModelType } from "./models";
export {
  PROVIDER_CREDENTIAL_REQUIREMENTS,
  PROVIDER_TYPES,
  getProviderCredentialRequirement,
  providerCredentialIsAvailable,
} from "./providers";
export type {
  CredentialMode,
  ProviderCredentialRequirement,
  ProviderType,
} from "./providers";
export {
  speechModelMetadataSchema,
  speechModelSettingsSchema,
  speechVoiceSchema,
  voiceOptionSchema,
} from "./speech";
export {
  parseSpeechModelMetadata,
  parseSpeechModelSettings,
} from "./speech";
export type {
  SpeechModelMetadata,
  SpeechModelSettings,
  VoiceOption,
} from "./speech";

export const IPC_CHANNELS = {
  getAppInfo: "app:get-info",
  setWindowTheme: "window:set-theme",
  getDatabaseStatus: "database:get-status",
  getAiRuntimeStatus: "ai:get-runtime-status",
  getAppState: "app-state:get",
  setActiveCharacter: "app-state:set-active-character",
  getAppSettings: "app-settings:get",
  updateAppSettings: "app-settings:update",
  listThreads: "threads:list",
  initializeThread: "threads:initialize",
  fetchThread: "threads:fetch",
  generateThreadTitle: "threads:generate-title",
  renameThread: "threads:rename",
  setThreadStatus: "threads:set-status",
  deleteThread: "threads:delete",
  loadThreadMessages: "thread-messages:load",
  appendThreadMessage: "thread-messages:append",
  deleteThreadMessages: "thread-messages:delete",
  startChatStream: "chat-stream:start",
  listAvailableModels: "models:list-available",
  listProviderTools: "provider-configs:list-tools",
  generateSpeech: "speech:generate",
  cancelSpeech: "speech:cancel",
  speechStarted: "speech:started",
  listProviderConfigs: "provider-configs:list",
  createProviderConfig: "provider-configs:create",
  fetchProviderConfig: "provider-configs:fetch",
  updateProviderConfig: "provider-configs:update",
  replaceProviderCredential: "provider-configs:replace-credential",
  clearProviderCredential: "provider-configs:clear-credential",
  deleteProviderConfig: "provider-configs:delete",
  listModelConfigs: "model-configs:list",
  createModelConfig: "model-configs:create",
  fetchModelConfig: "model-configs:fetch",
  updateModelConfig: "model-configs:update",
  deleteModelConfig: "model-configs:delete",
  discoverProviderModels: "model-configs:discover",
  refreshModelMetadata: "model-configs:refresh-metadata",
  testModelConnection: "model-configs:test-connection",
  listCharacters: "characters:list",
  createCharacter: "characters:create",
  deleteCharacter: "characters:delete",
  updateCharacter: "characters:update",
  pickChatAttachments: "chat-attachments:pick",
  importChatAttachment: "chat-attachments:import",
  referenceChatAttachment: "chat-attachments:reference-file",
  releaseChatAttachment: "chat-attachments:release",
} as const;

const nonEmptyStringSchema = z.string().check(z.minLength(1));
const boundedStringSchema = z.string().check(z.minLength(1), z.maxLength(200));

export const appInfoSchema = z.strictObject({
  name: nonEmptyStringSchema,
  version: nonEmptyStringSchema,
  platform: nonEmptyStringSchema,
  electronVersion: nonEmptyStringSchema,
  nodeVersion: nonEmptyStringSchema,
});

export const windowThemeSchema = z.enum(["light", "dark"]);
export type WindowTheme = z.infer<typeof windowThemeSchema>;

export const databaseStatusSchema = z.strictObject({
  ready: z.literal(true),
  journalMode: z.literal("wal"),
  threadCount: z.int().check(z.nonnegative()),
  validationThreadId: nonEmptyStringSchema,
  validationThreadRestored: z.boolean(),
});

export const aiRuntimeStatusSchema = z.strictObject({
  ready: z.literal(true),
  configuredProviderCount: z.int().check(z.nonnegative()),
  modelCallsEnabled: z.boolean(),
});

export const threadIdRequestSchema = z.strictObject({
  threadId: nonEmptyStringSchema,
  characterId: z.uuid(),
});

export const initializeThreadRequestSchema = z.extend(threadIdRequestSchema, {
  initialAccessMode: z.optional(agentAccessModeSchema),
});

export const listThreadsRequestSchema = z.strictObject({
  characterId: z.uuid(),
});

export const threadMetadataSchema = z.strictObject({
  remoteId: nonEmptyStringSchema,
  kind: z._default(z.enum(["chat", "live"]), "chat"),
  status: z.enum(["regular", "archived"]),
  title: nonEmptyStringSchema,
  lastMessageAt: z.date(),
  characterId: z.uuid(),
  accessMode: z._default(agentAccessModeSchema, "request-approval"),
});

export const threadListSchema = z.strictObject({
  threads: z.array(threadMetadataSchema),
});

export const initializeThreadResponseSchema = z.strictObject({
  remoteId: nonEmptyStringSchema,
});

export const threadTitleMessageSchema = z.strictObject({
  role: z.enum(["user", "assistant"]),
  text: z.string().check(z.minLength(1), z.maxLength(THREAD_TITLE_MAX_EXCERPT)),
});

export const generateThreadTitleRequestSchema = z.strictObject({
  threadId: nonEmptyStringSchema,
  characterId: z.uuid(),
  messages: z.array(threadTitleMessageSchema).check(z.minLength(1), z.maxLength(THREAD_TITLE_MAX_MESSAGES)),
});

export const generateThreadTitleResponseSchema = z.strictObject({
  title: boundedStringSchema,
});

export const renameThreadRequestSchema = z.strictObject({
  threadId: nonEmptyStringSchema,
  characterId: z.uuid(),
  title: nonEmptyStringSchema,
});

export const setThreadStatusRequestSchema = z.strictObject({
  threadId: nonEmptyStringSchema,
  characterId: z.uuid(),
  status: z.enum(["regular", "archived"]),
});

export const storedMessageSchema = z.strictObject({
  id: nonEmptyStringSchema,
  parent_id: z.nullable(nonEmptyStringSchema),
  format: nonEmptyStringSchema,
  content: z.record(z.string(), z.unknown()),
});

export const threadMessagesSchema = z.strictObject({
  messages: z.array(storedMessageSchema),
});

export const appendThreadMessageRequestSchema = z.strictObject({
  threadId: nonEmptyStringSchema,
  characterId: z.uuid(),
  message: storedMessageSchema,
  assetIds: z
    .array(z.uuid())
    .check(
      z.maxLength(10),
      z.refine((assetIds) => new Set(assetIds).size === assetIds.length, {
        error: "Message asset IDs must be unique.",
      }),
    ),
});

const attachmentDataSchema = z.custom<Uint8Array>(
  (value) =>
    value instanceof Uint8Array && value.byteLength <= 25 * 1024 * 1024,
  "Attachment data must be a Uint8Array no larger than 25 MiB.",
);

export const importChatAttachmentRequestSchema = z.strictObject({
  characterId: z.uuid(),
  name: z
    .string()
    .check(
      z.minLength(1),
      z.maxLength(255),
      z.regex(/^[^\\/\u0000-\u001f\u007f]+$/),
    ),
  mediaType: z.string().check(z.maxLength(255)),
  data: attachmentDataSchema,
});

export const releaseChatAttachmentRequestSchema = z.strictObject({
  assetId: z.uuid(),
});

export const pickedChatFilesSchema = z.array(z.strictObject({
  path: z.string().check(z.minLength(1), z.maxLength(4096), z.regex(/^[^\u0000]+$/)),
  name: z.string().check(z.minLength(1), z.maxLength(255)),
  size: z.number().check(z.int(), z.nonnegative()),
  type: z.string().check(z.minLength(1), z.maxLength(255)),
}));
export type PickedChatFile = Omit<z.infer<typeof pickedChatFilesSchema>[number], "path"> & {
  reference: (characterId: string) => Promise<Asset>;
};

export const referenceChatAttachmentRequestSchema = z.strictObject({
  characterId: z.uuid(),
  path: z.string().check(z.minLength(1), z.maxLength(4096), z.regex(/^[^\u0000]+$/)),
  mediaType: z.string().check(z.minLength(1), z.maxLength(255)),
});

export const deleteThreadMessagesRequestSchema = z.strictObject({
  threadId: nonEmptyStringSchema,
  characterId: z.uuid(),
  messageIds: z.array(nonEmptyStringSchema).check(z.minLength(1)),
});

const frontendToolNameSchema = z
  .string()
  .check(z.minLength(1), z.maxLength(64), z.regex(/^[A-Za-z0-9_-]+$/));

export const frontendToolSchema = z.strictObject({
  description: z.optional(z.string().check(z.maxLength(1000))),
  parameters: z.record(z.string(), z.unknown()),
});

export const frontendToolsSchema = z
  .record(frontendToolNameSchema, frontendToolSchema)
  .check(
    z.refine((tools) => Object.keys(tools).length <= 64, {
      error: "A chat request can expose at most 64 frontend tools.",
    }),
  );

export const chatStreamRequestSchema = z.strictObject({
  requestId: z.uuid(),
  threadId: nonEmptyStringSchema,
  characterId: z.uuid(),
  messages: z.array(z.unknown()).check(z.maxLength(1000)),
  frontendTools: frontendToolsSchema,
});

export const chatStreamControlFrameSchema = z.union([
  z.strictObject({ type: z.literal("pull") }),
  z.strictObject({ type: z.literal("cancel") }),
]);

export const chatStreamResponseFrameSchema = z.union([
  z.strictObject({
    type: z.literal("data"),
    data: z.instanceof(Uint8Array),
  }),
  z.strictObject({ type: z.literal("end") }),
  z.strictObject({
    type: z.literal("error"),
    message: z.string().check(z.minLength(1), z.maxLength(1000)),
  }),
]);

export const appStateSchema = z.strictObject({
  activeCharacter: characterSchema,
});

export const setActiveCharacterRequestSchema = z.strictObject({
  characterId: z.uuid(),
});

export const appSettingsSchema = z.strictObject({
  defaultLanguageModelConfigId: z.nullable(z.uuid()),
  defaultSpeechModelConfigId: z.nullable(z.uuid()),
  defaultSpeechVoice: z.nullable(speechVoiceSchema),
  defaultAsrModel: z.nullable(z.literal("sensevoice-small-int8")),
});

export const updateAppSettingsRequestSchema = z.partial(appSettingsSchema);

export const operationSuccessSchema = z.strictObject({
  success: z.literal(true),
});

export const providerTypeSchema = z.enum(PROVIDER_TYPES);

export type JsonPrimitive = string | number | boolean | null;
export type JsonValue =
  | JsonPrimitive
  | readonly JsonValue[]
  | { readonly [key: string]: JsonValue };
export type JsonObject = { readonly [key: string]: JsonValue };

const MAX_JSON_OBJECT_LENGTH = 64 * 1024;

function isJsonValue(value: unknown, seen: Set<object>): value is JsonValue {
  if (
    value === null ||
    typeof value === "string" ||
    typeof value === "boolean"
  ) {
    return true;
  }
  if (typeof value === "number") return Number.isFinite(value);
  if (typeof value !== "object") return false;
  if (seen.has(value)) return false;
  seen.add(value);
  const valid = Array.isArray(value)
    ? value.every((entry) => isJsonValue(entry, seen))
    : Object.getPrototypeOf(value) === Object.prototype &&
      Object.values(value).every((entry) => isJsonValue(entry, seen));
  seen.delete(value);
  return valid;
}

function isBoundedJsonObject(value: unknown): value is JsonObject {
  if (
    value === null ||
    typeof value !== "object" ||
    Array.isArray(value) ||
    Object.getPrototypeOf(value) !== Object.prototype ||
    !isJsonValue(value, new Set())
  ) {
    return false;
  }
  try {
    return (
      new TextEncoder().encode(JSON.stringify(value)).byteLength <=
      MAX_JSON_OBJECT_LENGTH
    );
  } catch {
    return false;
  }
}

export const boundedJsonObjectSchema = z.custom<JsonObject>(
  isBoundedJsonObject,
  "Value must be a JSON object no larger than 64 KiB.",
);
export const jsonObjectSettingsSchema = boundedJsonObjectSchema;

export const providerConfigSchema = z.strictObject({
  id: z.uuid(),
  displayName: boundedStringSchema,
  providerType: providerTypeSchema,
  baseUrl: z.nullable(z.url({ protocol: /^https?$/ })),
  credentialRef: z.nullable(boundedStringSchema),
  settings: z.nullable(jsonObjectSettingsSchema),
  enabled: z.boolean(),
  createdAt: z.date(),
  updatedAt: z.date(),
});

export const providerConfigListSchema = z.strictObject({
  providerConfigs: z.array(providerConfigSchema),
});

export const providerConfigIdRequestSchema = z.strictObject({
  id: z.uuid(),
});
export const providerToolDescriptorSchema = z.strictObject({
  id: z.string(),
  name: z.string(),
  apiPath: z.string(),
  settingKey: z.string(),
  description: z.string(),
  billing: z.string(),
  kind: z.enum(["web", "document", "transcription", "speech"]),
});
export const providerToolListSchema = z.strictObject({ tools: z.array(providerToolDescriptorSchema) });
export type ProviderToolDescriptor = Readonly<z.infer<typeof providerToolDescriptorSchema>>;

export const createProviderConfigRequestSchema = z.strictObject({
  displayName: boundedStringSchema,
  providerType: providerTypeSchema,
  baseUrl: z.nullable(z.url({ protocol: /^https?$/ })),
  settings: z.nullable(jsonObjectSettingsSchema),
  enabled: z.boolean(),
});

export const updateProviderConfigRequestSchema = z.strictObject({
  id: z.uuid(),
  displayName: boundedStringSchema,
  baseUrl: z.nullable(z.url({ protocol: /^https?$/ })),
  settings: z.nullable(jsonObjectSettingsSchema),
  enabled: z.boolean(),
});

export const replaceProviderCredentialRequestSchema = z.strictObject({
  providerConfigId: z.uuid(),
  secret: z.string().check(z.minLength(1), z.maxLength(16384)),
});

const finiteNumberSchema = z.number();

export const languageModelSettingsSchema = z.strictObject({
  maxOutputTokens: z.optional(z.int().check(z.positive())),
  temperature: z.optional(finiteNumberSchema),
  topP: z.optional(finiteNumberSchema.check(z.gte(0), z.lte(1))),
  topK: z.optional(finiteNumberSchema.check(z.nonnegative())),
  presencePenalty: z.optional(finiteNumberSchema.check(z.gte(-1), z.lte(1))),
  frequencyPenalty: z.optional(finiteNumberSchema.check(z.gte(-1), z.lte(1))),
  stopSequences: z.optional(z.array(boundedStringSchema).check(z.maxLength(16))),
  seed: z.optional(z.int()),
});

const providerModelIdSchema = z.string().check(z.minLength(1), z.maxLength(500));
export const modelTypeSchema = z.enum(MODEL_TYPES);
export const modelMetadataSchema = boundedJsonObjectSchema;

export const modelConfigSchema = z.strictObject({
    id: z.uuid(),
    providerConfigId: z.uuid(),
    modelType: modelTypeSchema,
    modelId: providerModelIdSchema,
    displayName: z.nullable(boundedStringSchema),
    metadata: z.nullable(modelMetadataSchema),
    settings: z.nullable(jsonObjectSettingsSchema),
    enabled: z.boolean(),
    createdAt: z.date(),
    updatedAt: z.date(),
  }).check(
    z.refine(
      (model) =>
        model.modelType !== "speechModel" ||
        model.metadata === null ||
        speechModelMetadataSchema.safeParse(model.metadata).success,
      {
        error: "Speech model metadata is invalid.",
      },
    ),
  );

export const modelConfigListSchema = z.strictObject({
  modelConfigs: z.array(modelConfigSchema),
});

export const discoveredModelSchema = z.strictObject({
  id: providerModelIdSchema,
  displayName: z.nullable(z.string().check(z.minLength(1), z.maxLength(500))),
  modelType: z.nullable(modelTypeSchema),
  typeSource: z.nullable(z.enum(["gateway", "litellm-snapshot", "litellm-api"])),
});

export const discoveredModelListSchema = z.strictObject({
  models: z.array(discoveredModelSchema).check(z.maxLength(5000)),
  source: z.enum(["provider", "litellm-snapshot", "litellm-api"]),
  warning: z.nullable(z.string().check(z.minLength(1), z.maxLength(1000))),
});

export const discoverProviderModelsRequestSchema = z.strictObject({
  id: z.uuid(),
  autoAdd: z.optional(z.boolean()),
});
export type DiscoverProviderModelsRequest = Readonly<z.infer<typeof discoverProviderModelsRequestSchema>>;

export const modelConfigIdRequestSchema = z.strictObject({
  id: z.uuid(),
});

export const createModelConfigRequestSchema = z.strictObject({
    providerConfigId: z.uuid(),
    modelType: z.nullable(modelTypeSchema),
    modelId: providerModelIdSchema,
    displayName: z.nullable(boundedStringSchema),
    settings: z.nullable(jsonObjectSettingsSchema),
    enabled: z.boolean(),
  });

export const updateModelConfigRequestSchema = z.strictObject({
    id: z.uuid(),
    modelType: modelTypeSchema,
    modelId: providerModelIdSchema,
    displayName: z.nullable(boundedStringSchema),
    settings: z.nullable(jsonObjectSettingsSchema),
    enabled: z.boolean(),
  });

export const modelConnectionTestResultSchema = z.strictObject({
  modelConfigId: z.uuid(),
  success: z.boolean(),
  latencyMs: z.int().check(z.nonnegative()),
  message: z.string().check(z.minLength(1), z.maxLength(1000)),
});

export const availableModelListSchema = z.strictObject({
  modelConfigIds: z.array(z.uuid()).check(z.maxLength(10_000)),
});

export const speechGenerateRequestSchema = z.strictObject({
  requestId: z.uuid(),
  characterId: z.uuid(),
  threadId: z.optional(z.string().check(z.minLength(1))),
  text: z.string().check(z.minLength(1), z.maxLength(100_000)),
});

export const speechCancelRequestSchema = z.strictObject({
  requestId: z.uuid(),
});

export const speechGenerateResponseSchema = z.union([
  z.strictObject({
    status: z.literal("played"),
    requestId: z.uuid(),
  }),
  z.strictObject({
    status: z.literal("success"),
    requestId: z.uuid(),
    audio: z.instanceof(Uint8Array),
    format: z.string().check(
      z.minLength(1),
      z.maxLength(16),
      z.regex(/^[a-z0-9][a-z0-9_-]*$/),
    ),
    mediaType: z
      .string()
      .check(
        z.minLength(7),
        z.maxLength(80),
        z.regex(/^audio\/[a-z0-9][a-z0-9.+-]*$/),
      ),
    cacheHit: z.boolean(),
  }),
  z.strictObject({
    status: z.literal("cancelled"),
    requestId: z.uuid(),
  }),
  z.strictObject({
    status: z.literal("error"),
    requestId: z.uuid(),
    code: z.enum([
      "not-configured",
      "model-unavailable",
      "provider-error",
      "invalid-audio",
    ]),
    message: z.string().check(z.minLength(1), z.maxLength(1000)),
  }),
]);

export type AppInfo = Readonly<z.infer<typeof appInfoSchema>>;
export type DatabaseStatus = Readonly<z.infer<typeof databaseStatusSchema>>;
export type AiRuntimeStatus = Readonly<z.infer<typeof aiRuntimeStatusSchema>>;
export type ThreadIdRequest = Readonly<z.infer<typeof threadIdRequestSchema>>;
export type InitializeThreadRequest = Readonly<z.infer<typeof initializeThreadRequestSchema>>;
export type ListThreadsRequest = Readonly<z.infer<typeof listThreadsRequestSchema>>;
export type ThreadMetadata = Readonly<z.infer<typeof threadMetadataSchema>>;
export type ThreadList = Readonly<z.infer<typeof threadListSchema>>;
export type InitializeThreadResponse = Readonly<z.infer<typeof initializeThreadResponseSchema>>;
export type ThreadTitleMessage = Readonly<z.infer<typeof threadTitleMessageSchema>>;
export type GenerateThreadTitleRequest = Readonly<
  z.infer<typeof generateThreadTitleRequestSchema>
>;
export type GenerateThreadTitleResponse = Readonly<
  z.infer<typeof generateThreadTitleResponseSchema>
>;
export type RenameThreadRequest = Readonly<z.infer<typeof renameThreadRequestSchema>>;
export type SetThreadStatusRequest = Readonly<z.infer<typeof setThreadStatusRequestSchema>>;
export type StoredMessage = Readonly<z.infer<typeof storedMessageSchema>>;
export type ThreadMessages = Readonly<z.infer<typeof threadMessagesSchema>>;
export type AppendThreadMessageRequest = Readonly<z.infer<typeof appendThreadMessageRequestSchema>>;
export type ImportChatAttachmentRequest = Readonly<
  z.infer<typeof importChatAttachmentRequestSchema>
>;
export type ReleaseChatAttachmentRequest = Readonly<
  z.infer<typeof releaseChatAttachmentRequestSchema>
>;
export type DeleteThreadMessagesRequest = Readonly<z.infer<typeof deleteThreadMessagesRequestSchema>>;
export type FrontendTool = Readonly<z.infer<typeof frontendToolSchema>>;
export type FrontendTools = Readonly<z.infer<typeof frontendToolsSchema>>;
export type ChatStreamRequest = Readonly<z.infer<typeof chatStreamRequestSchema>>;
export type ChatStreamControlFrame = Readonly<z.infer<typeof chatStreamControlFrameSchema>>;
export type ChatStreamResponseFrame = Readonly<z.infer<typeof chatStreamResponseFrameSchema>>;
export type ChatStreamFrameListener = (frame: ChatStreamResponseFrame) => void;
export type AppState = Readonly<z.infer<typeof appStateSchema>>;
export type SetActiveCharacterRequest = Readonly<
  z.infer<typeof setActiveCharacterRequestSchema>
>;
export type AppSettings = Readonly<z.infer<typeof appSettingsSchema>>;
export type UpdateAppSettingsRequest = Readonly<
  z.infer<typeof updateAppSettingsRequestSchema>
>;
export type OperationSuccess = Readonly<z.infer<typeof operationSuccessSchema>>;
export type ProviderSettings = Readonly<JsonObject>;
export type ProviderConfig = Readonly<z.infer<typeof providerConfigSchema>>;
export type ProviderConfigList = Readonly<z.infer<typeof providerConfigListSchema>>;
export type ProviderConfigIdRequest = Readonly<z.infer<typeof providerConfigIdRequestSchema>>;
export type CreateProviderConfigRequest = Readonly<z.infer<typeof createProviderConfigRequestSchema>>;
export type UpdateProviderConfigRequest = Readonly<z.infer<typeof updateProviderConfigRequestSchema>>;
export type ReplaceProviderCredentialRequest = Readonly<
  z.infer<typeof replaceProviderCredentialRequestSchema>
>;
export type LanguageModelSettings = Readonly<
  z.infer<typeof languageModelSettingsSchema>
>;
export type ModelSettings = Readonly<JsonObject>;
export type ModelMetadata = Readonly<JsonObject | SpeechModelMetadata>;
export type ModelConfig = Readonly<z.infer<typeof modelConfigSchema>>;
export type ModelConfigList = Readonly<z.infer<typeof modelConfigListSchema>>;
export type DiscoveredModel = Readonly<z.infer<typeof discoveredModelSchema>>;
export type DiscoveredModelList = Readonly<z.infer<typeof discoveredModelListSchema>>;
export type ModelConfigIdRequest = Readonly<z.infer<typeof modelConfigIdRequestSchema>>;
export type CreateModelConfigRequest = Readonly<z.infer<typeof createModelConfigRequestSchema>>;
export type UpdateModelConfigRequest = Readonly<z.infer<typeof updateModelConfigRequestSchema>>;
export type ModelConnectionTestResult = Readonly<z.infer<typeof modelConnectionTestResultSchema>>;
export type AvailableModelList = Readonly<
  z.infer<typeof availableModelListSchema>
>;
export type SpeechGenerateRequest = Readonly<z.infer<typeof speechGenerateRequestSchema>>;
export type SpeechCancelRequest = Readonly<z.infer<typeof speechCancelRequestSchema>>;
export type SpeechGenerateResponse = Readonly<z.infer<typeof speechGenerateResponseSchema>>;

export interface KataruneApi extends DiagnosticsApi, LiveApi, AgentToolsApi, AgentToolSettingsApi, McpApi, AppUpdatesApi, CharacterAssetsApi {
  listMemory(request: import("./memory").ListMemoryRequest): Promise<import("./memory").MemoryList>;
  readMemory(request: { characterId: string; id: string }): Promise<import("./memory").MemoryEntry>;
  saveMemory(request: import("./memory").MemorySaveInput & { characterId: string }): Promise<import("./memory").MemoryWriteResult>;
  forgetMemory(request: { characterId: string; id: string; revision: number }): Promise<import("./memory").MemoryWriteResult>;
  getMemoryDiaryState(request: { id: string }): Promise<import("./memory").MemoryDiaryState>;
  onMemoryChanged(listener: (characterId: string) => void): () => void;
  retryMemoryDiaries(request: { id: string }): Promise<import("./memory").MemoryDiaryState>;
  setMemoryDiaryEnabled(request: { characterId: string; enabled: boolean }): Promise<import("./memory").MemoryDiaryState>;
  listCharacterPackages(): Promise<import("./characterPackages").CharacterPackage[]>;
  fetchCharacterPackage(request: { id: string }): Promise<import("./characterPackages").CharacterPackage>;
  importCharacterPackage(request: { requestId: string }): Promise<{ canceled: boolean; package: import("./characterPackages").CharacterPackage | null }>;
  cancelCharacterPackageImport(request: { requestId: string }): Promise<OperationSuccess>;
  deleteCharacterPackage(request: { id: string }): Promise<OperationSuccess>;
  bindCharacterPackage(request: import("./characterPackages").PackageBindRequest): Promise<Character>;
  getCharacterPackageOptions(request: import("./characterPackages").PackageBindRequest): Promise<import("./characterPackages").SelectedPackageOptions>;
  setCharacterPackageOption(request: import("./characterPackages").SetPackageOptionRequest): Promise<{ success: true }>;
  onCharacterPackageProgress(listener: (progress: import("./characterPackages").PackageProgress) => void): () => void;
  onOpenCharacterPackages(listener: (characterId: string | null) => void): () => void;
  prepareRealtimeAsr(request: import('./asr').RealtimeAsrRequest): Promise<import('./asr').AsrResult>;
  pushAsrFrame(request: import('./asr').AsrRequest): Promise<import('./asr').AsrResult>;
  resetRealtimeAsr(request: { requestId: string }): Promise<import('./asr').AsrResult>;
  onAsrTranscribing(listener: (requestId: string) => void): () => void;
  onAvatarStatus(listener: (status: import('./avatar').AvatarStatus) => void): () => void;
  onAvatarSpeechError(listener: (message: string) => void): () => void;
  onAvatarTextInput(listener: (request: import('./avatar').AvatarTextInput) => string | null): () => void;
  prepareAsr(request: { requestId: string }): Promise<import('./asr').AsrResult>;
  transcribeAsr(request: import('./asr').AsrRequest): Promise<import('./asr').AsrResult>;
  cancelAsr(request: { requestId: string }): void;
  startAvatar(request: import("./avatar").AvatarBinding): Promise<import("./avatar").AvatarStatus>;
  stopAvatar(): Promise<import("./avatar").AvatarStatus>;
  getAvatarVideo(): Promise<import("./avatarVideo").AvatarVideo>;
  setAvatarVideo(value: import("./avatarVideo").AvatarVideo): Promise<import("./avatarVideo").AvatarVideo>;
  getAvatarStatus(): Promise<import("./avatar").AvatarStatus>;
  setAvatarVoiceState(request: import("./avatar").AvatarVoiceStateRequest): Promise<void>;
  controlAvatarPlayback(request: import("./avatar").AvatarPlaybackControlRequest): Promise<void>;
  showAvatarUserSubtitle(request: import("./avatar").AvatarUserSubtitleRequest): Promise<void>;
  onSpeechStarted(callback: (request: SpeechCancelRequest) => void): () => void;
  getAppInfo(): Promise<AppInfo>;
  setWindowTheme(theme: WindowTheme): Promise<void>;
  getDatabaseStatus(): Promise<DatabaseStatus>;
  getAiRuntimeStatus(): Promise<AiRuntimeStatus>;
  getAppState(): Promise<AppState>;
  setActiveCharacter(request: SetActiveCharacterRequest): Promise<AppState>;
  getAppSettings(): Promise<AppSettings>;
  updateAppSettings(request: UpdateAppSettingsRequest): Promise<AppSettings>;
  listThreads(request: ListThreadsRequest): Promise<ThreadList>;
  initializeThread(request: InitializeThreadRequest): Promise<InitializeThreadResponse>;
  fetchThread(request: ThreadIdRequest): Promise<ThreadMetadata>;
  generateThreadTitle(
    request: GenerateThreadTitleRequest,
  ): Promise<GenerateThreadTitleResponse>;
  renameThread(request: RenameThreadRequest): Promise<OperationSuccess>;
  setThreadStatus(request: SetThreadStatusRequest): Promise<OperationSuccess>;
  deleteThread(request: ThreadIdRequest): Promise<OperationSuccess>;
  loadThreadMessages(request: ThreadIdRequest): Promise<ThreadMessages>;
  appendThreadMessage(request: AppendThreadMessageRequest): Promise<OperationSuccess>;
  importChatAttachment(request: ImportChatAttachmentRequest): Promise<Asset>;
  pickChatAttachments(): Promise<PickedChatFile[]>;
  importLocalChatAttachment(characterId: string, file: File): Promise<Asset>;
  releaseChatAttachment(request: ReleaseChatAttachmentRequest): Promise<OperationSuccess>;
  deleteThreadMessages(request: DeleteThreadMessagesRequest): Promise<OperationSuccess>;
  startChatStream(request: ChatStreamRequest, listener: ChatStreamFrameListener): void;
  pullChatStream(requestId: string): void;
  cancelChatStream(requestId: string): void;
  listAvailableModels(): Promise<AvailableModelList>;
  listProviderTools(request: ProviderConfigIdRequest): Promise<z.infer<typeof providerToolListSchema>>;
  generateSpeech(request: SpeechGenerateRequest): Promise<SpeechGenerateResponse>;
  cancelSpeech(request: SpeechCancelRequest): void;
  listProviderConfigs(): Promise<ProviderConfigList>;
  createProviderConfig(request: CreateProviderConfigRequest): Promise<ProviderConfig>;
  fetchProviderConfig(request: ProviderConfigIdRequest): Promise<ProviderConfig>;
  updateProviderConfig(request: UpdateProviderConfigRequest): Promise<ProviderConfig>;
  replaceProviderCredential(request: ReplaceProviderCredentialRequest): Promise<ProviderConfig>;
  clearProviderCredential(request: ProviderConfigIdRequest): Promise<ProviderConfig>;
  deleteProviderConfig(request: ProviderConfigIdRequest): Promise<OperationSuccess>;
  listModelConfigs(): Promise<ModelConfigList>;
  createModelConfig(request: CreateModelConfigRequest): Promise<ModelConfig>;
  fetchModelConfig(request: ModelConfigIdRequest): Promise<ModelConfig>;
  updateModelConfig(request: UpdateModelConfigRequest): Promise<ModelConfig>;
  deleteModelConfig(request: ModelConfigIdRequest): Promise<OperationSuccess>;
  discoverProviderModels(request: DiscoverProviderModelsRequest): Promise<DiscoveredModelList>;
  refreshModelMetadata(request: ModelConfigIdRequest): Promise<ModelConfig>;
  testModelConnection(request: ModelConfigIdRequest): Promise<ModelConnectionTestResult>;
  listCharacters(): Promise<CharacterList>;
  createCharacter(request: CreateCharacterRequest): Promise<Character>;
  deleteCharacter(request: CharacterIdRequest): Promise<DeleteCharacterResult>;
  updateCharacter(request: UpdateCharacterRequest): Promise<Character>;
}

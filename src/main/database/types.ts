import type { BetterSQLite3Database } from "drizzle-orm/better-sqlite3";
import type { AgentAccessMode } from "../../shared/agentTools";
import type { AgentToolOverrides, SetAgentToolEnabled } from "../../shared/agentToolSettings";
import type {
  AppendThreadMessageRequest,
  AppSettings,
  AppState,
  Asset,
  AssetKind,
  Character,
  CharacterList,
  CreateCharacterRequest,
  CreateModelConfigRequest,
  CreateProviderConfigRequest,
  DatabaseStatus,
  DeleteCharacterResult,
  InitializeThreadResponse,
  JsonObject,
  ModelConfig,
  ModelConfigList,
  ModelMetadata,
  ModelType,
  ProviderConfig,
  ProviderConfigList,
  ProviderType,
  ThreadList,
  ThreadMessages,
  ThreadMetadata,
  UpdateCharacterRequest,
  UpdateAppSettingsRequest,
  UpdateModelConfigRequest,
  UpdateProviderConfigRequest,
} from "../../shared/ipc";

export type KataruneDatabase = BetterSQLite3Database;

export interface DatabaseConfigValidator {
  validateProviderSettings(
    providerType: ProviderType,
    settings: JsonObject | null,
  ): void;
  validateModelSettings(
    providerType: ProviderType,
    modelType: ModelType,
    settings: JsonObject | null,
  ): void;
  validateModelMetadata(
    providerType: ProviderType,
    modelType: ModelType,
    metadata: ModelMetadata | null,
  ): void;
}

export interface DatabaseRuntime extends ReturnType<typeof import("./mcpRepository").createMcpRepository>, ReturnType<typeof import("./characterPackageRepository").createCharacterPackageRepository>, ReturnType<typeof import("./characterAssetRepository").createCharacterAssetRepository>, ReturnType<typeof import("./memoryRepository").createMemoryRepository>, ReturnType<typeof import("./liveRepository").createLiveRepository>, ReturnType<typeof import("./agentToolRepository").createAgentToolRepository> {
  getStatus(): DatabaseStatus;
  getAppState(): AppState;
  setActiveCharacter(characterId: string): AppState;
  getAppSettings(): AppSettings;
  updateAppSettings(request: UpdateAppSettingsRequest): AppSettings;
  getAgentToolOverrides(): AgentToolOverrides;
  setAgentToolEnabled(request: SetAgentToolEnabled): void;
  listThreads(characterId: string): ThreadList;
  initializeThread(
    threadId: string,
    characterId: string,
    kind?: "chat" | "live",
    initialAccessMode?: AgentAccessMode,
  ): InitializeThreadResponse;
  assertAvatarBinding(threadId: string, characterId: string): void;
  fetchThread(threadId: string, characterId: string): ThreadMetadata;
  renameThread(threadId: string, characterId: string, title: string): void;
  setThreadStatus(
    threadId: string,
    characterId: string,
    status: "regular" | "archived",
  ): void;
  deleteThread(threadId: string, characterId: string): readonly string[];
  loadThreadMessages(
    threadId: string,
    characterId: string,
    recentLimit?: number,
  ): ThreadMessages;
  // Main-only option: initialize the thread atomically with its first message.
  appendThreadMessage(request: AppendThreadMessageRequest, initializeKind?: "chat" | "live"): void;
  deleteThreadMessages(
    threadId: string,
    characterId: string,
    messageIds: readonly string[],
  ): readonly string[];
  fetchThreadChatAttachment(
    threadId: string,
    characterId: string,
    assetId: string,
  ): Asset;
  listProviderConfigs(): ProviderConfigList;
  createProviderConfig(
    request: CreateProviderConfigRequest,
  ): ProviderConfig;
  fetchProviderConfig(id: string): ProviderConfig;
  updateProviderConfig(
    request: UpdateProviderConfigRequest,
  ): ProviderConfig;
  setProviderCredentialReference(
    id: string,
    credentialRef: string | null,
  ): ProviderConfig;
  deleteProviderConfig(id: string): void;
  listModelConfigs(): ModelConfigList;
  createModelConfig(request: PersistModelConfigRequest): ModelConfig;
  fetchModelConfig(id: string): ModelConfig;
  updateModelConfig(request: PersistModelConfigUpdate): ModelConfig;
  deleteModelConfig(id: string): void;
  listCharacters(): CharacterList;
  createCharacter(
    request: CreateCharacterRequest,
    portraitAsset?: ReadyAssetRegistration,
    packageId?: string,
  ): Character;
  deleteCharacter(id: string): DeleteCharacterResult;
  fetchCharacter(id: string): Character;
  updateCharacter(request: UpdateCharacterRequest): Character;
  fetchAsset(id: string): Asset;
  fetchAssetSourcePath(id: string): string | null;
  listAssets(): readonly Asset[];
  markAssetReady(id: string, metadata: AssetMetadata): Asset;
  registerReadyAsset(asset: ReadyAssetRegistration): Asset;
  deleteUnreferencedChatAttachment(id: string): boolean;
  listUnreferencedChatAttachmentIds(): readonly string[];
  close(): void;
}

export type PersistModelConfigRequest = Omit<
  CreateModelConfigRequest,
  "modelType"
> & {
  readonly modelType: ModelType;
  readonly metadata: ModelMetadata | null;
};

export type PersistModelConfigUpdate = UpdateModelConfigRequest & {
  readonly metadata: ModelMetadata | null;
};

export interface AssetMetadata {
  readonly mimeType: string;
  readonly byteSize: number;
  readonly sha256: string;
  readonly originalName: string;
}

export interface ReadyAssetRegistration extends AssetMetadata {
  readonly sourcePath?: string;
  readonly id: string;
  readonly storageKey: string;
  readonly kind: AssetKind;
}

export type AppStateRepository = Pick<
  DatabaseRuntime,
  "getAppState" | "setActiveCharacter"
>;
export type AppSettingsRepository = Pick<
  DatabaseRuntime,
  "getAppSettings" | "updateAppSettings" | "getAgentToolOverrides" | "setAgentToolEnabled"
>;
export type ThreadRepository = Pick<
  DatabaseRuntime,
  | "listThreads"
  | "initializeThread"
  | "assertAvatarBinding"
  | "fetchThread"
  | "renameThread"
  | "setThreadStatus"
  | "deleteThread"
  | "loadThreadMessages"
  | "appendThreadMessage"
  | "deleteThreadMessages"
  | "fetchThreadChatAttachment"
>;
export type ProviderRepository = Pick<
  DatabaseRuntime,
  | "listProviderConfigs"
  | "createProviderConfig"
  | "fetchProviderConfig"
  | "updateProviderConfig"
  | "setProviderCredentialReference"
  | "deleteProviderConfig"
>;
export type ModelRepository = Pick<
  DatabaseRuntime,
  | "listModelConfigs"
  | "createModelConfig"
  | "fetchModelConfig"
  | "updateModelConfig"
  | "deleteModelConfig"
>;
export type CharacterRepository = Pick<
  DatabaseRuntime,
  | "listCharacters"
  | "createCharacter"
  | "deleteCharacter"
  | "fetchCharacter"
  | "updateCharacter"
>;
export type AssetRepository = Pick<
  DatabaseRuntime,
  | "fetchAsset"
  | "fetchAssetSourcePath"
  | "listAssets"
  | "markAssetReady"
  | "registerReadyAsset"
  | "deleteUnreferencedChatAttachment"
  | "listUnreferencedChatAttachmentIds"
>;

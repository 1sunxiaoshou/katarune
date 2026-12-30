import { sql } from "drizzle-orm";
import {
  check,
  index,
  integer,
  primaryKey,
  real,
  sqliteTable,
  text,
  uniqueIndex,
} from "drizzle-orm/sqlite-core";
import type { ModelMetadata, ModelSettings } from "../../shared/ipc";
import { MODEL_TYPES } from "../../shared/models";
import { PROVIDER_TYPES } from "../../shared/providers";
import { ASSET_KINDS } from "../../shared/assets";
import type { DiaryFailureCode } from "../../shared/memory";
import type { AgentAccessMode, DirectoryAccess } from "../../shared/agentTools";
import type { AgentToolOverrides } from "../../shared/agentToolSettings";
import type { McpServerConfig } from "../../shared/mcp";

export const mcpServers = sqliteTable("mcp_servers", {
  id: text("id").primaryKey(),
  name: text("name").notNull(),
  enabled: integer("enabled", { mode: "boolean" }).notNull(),
  transport: text("transport", { mode: "json" }).$type<McpServerConfig["transport"]>().notNull(),
  credentialRef: text("credential_ref"),
});

export const assets = sqliteTable(
  "assets",
  {
    id: text("id").primaryKey(),
    kind: text("kind", { enum: ASSET_KINDS }).notNull(),
    storageKey: text("storage_key").notNull(),
    sourcePath: text("source_path"),
    status: text("status", { enum: ["ready", "missing"] }).notNull(),
    mimeType: text("mime_type"),
    byteSize: integer("byte_size"),
    sha256: text("sha256"),
    originalName: text("original_name"),
    createdAt: integer("created_at", { mode: "timestamp_ms" }).notNull(),
    updatedAt: integer("updated_at", { mode: "timestamp_ms" }).notNull(),
  },
  (table) => [
    uniqueIndex("assets_storage_key_unique").on(table.storageKey),
    check("assets_status_check", sql`${table.status} in ('ready', 'missing')`),
    check(
      "assets_kind_check",
      sql`${table.kind} in ('character_portrait', 'character_vrm', 'character_prefab', 'character_animation', 'character_audio', 'character_subtitle', 'character_camera', 'chat_attachment')`,
    ),
    check(
      "assets_ready_metadata_check",
      sql`(${table.status} = 'ready' and ${table.mimeType} is not null and ${table.byteSize} is not null and ${table.sha256} is not null and ${table.originalName} is not null) or (${table.status} = 'missing' and ${table.mimeType} is null and ${table.byteSize} is null and ${table.sha256} is null and ${table.originalName} is null)`,
    ),
  ],
);

export const providerConfigs = sqliteTable("provider_configs", {
  id: text("id").primaryKey(),
  displayName: text("display_name").notNull(),
  providerType: text("provider_type", { enum: PROVIDER_TYPES }).notNull(),
  baseUrl: text("base_url"),
  credentialRef: text("credential_ref"),
  settings: text("settings", { mode: "json" }).$type<Record<string, unknown> | null>(),
  enabled: integer("enabled", { mode: "boolean" }).notNull(),
  createdAt: integer("created_at", { mode: "timestamp_ms" }).notNull(),
  updatedAt: integer("updated_at", { mode: "timestamp_ms" }).notNull(),
});

export const modelConfigs = sqliteTable(
  "model_configs",
  {
    id: text("id").primaryKey(),
    providerConfigId: text("provider_config_id")
      .notNull()
      .references(() => providerConfigs.id, { onDelete: "cascade" }),
    modelType: text("model_type", { enum: MODEL_TYPES })
      .notNull()
      .default("languageModel"),
    modelId: text("model_id").notNull(),
    displayName: text("display_name"),
    metadata: text("metadata", { mode: "json" }).$type<ModelMetadata | null>(),
    settings: text("settings", { mode: "json" }).$type<ModelSettings | null>(),
    enabled: integer("enabled", { mode: "boolean" }).notNull(),
    createdAt: integer("created_at", { mode: "timestamp_ms" }).notNull(),
    updatedAt: integer("updated_at", { mode: "timestamp_ms" }).notNull(),
  },
  (table) => [
    uniqueIndex("model_configs_provider_model_unique").on(
      table.providerConfigId,
      table.modelId,
    ),
  ],
);

export const appSettings = sqliteTable(
  "app_settings",
  {
    id: integer("id").primaryKey(),
    defaultLanguageModelConfigId: text("default_language_model_config_id")
      .references(() => modelConfigs.id, { onDelete: "set null" }),
    defaultSpeechModelConfigId: text("default_speech_model_config_id")
      .references(() => modelConfigs.id, { onDelete: "set null" }),
    defaultAsrModel: text("default_asr_model").default("sensevoice-small-int8"),
    defaultSpeechVoice: text("default_speech_voice"),
    agentToolOverrides: text("agent_tool_overrides", { mode: "json" }).$type<AgentToolOverrides>(),
    updatedAt: integer("updated_at", { mode: "timestamp_ms" }).notNull(),
  },
  (table) => [check("app_settings_singleton_check", sql`${table.id} = 1`)],
);

export const characterPackages = sqliteTable("character_packages", {
  id: text("id").primaryKey(),
  manifest: text("manifest", { mode: "json" }).$type<import("../../shared/characterPackages").CharacterPackageManifest>().notNull(),
  builtin: integer("builtin", { mode: "boolean" }).notNull().default(false),
  sourceHash: text("source_hash"),
  portraitAssetId: text("portrait_asset_id").references(() => assets.id, { onDelete: "restrict" }),
  thumbnailAssetId: text("thumbnail_asset_id").references(() => assets.id, { onDelete: "restrict" }),
}, table => [uniqueIndex("character_packages_source_hash_unique").on(table.sourceHash)]);

export const packageResources = sqliteTable("character_package_resources", {
  packageId: text("package_id").notNull().references(() => characterPackages.id, { onDelete: "cascade" }),
  path: text("path").notNull(),
  assetId: text("asset_id").notNull().references(() => assets.id, { onDelete: "restrict" }),
}, table => [primaryKey({ columns: [table.packageId, table.path] })]);

export const packageActions = sqliteTable("character_package_actions", {
  id: text("id").primaryKey(),
  packageId: text("package_id").notNull().references(() => characterPackages.id, { onDelete: "cascade" }),
  name: text("name").notNull(), description: text("description").notNull(), file: text("file").notNull(),
  key: text("key"),
  playback: text("playback", { mode: "json" }).$type<import("../../shared/characterPackages").ActionPlayback>(),
});

export const avatarModels = sqliteTable(
  "avatar_models",
  {
    id: text("id").primaryKey(),
    builtin: integer("builtin", { mode: "boolean" }).notNull().default(false),
    name: text("name").notNull(),
    version: text("version").notNull(),
    author: text("author"),
    license: text("license"),
    modelAssetId: text("model_asset_id").references(() => assets.id, { onDelete: "restrict" }),
    builtinPath: text("builtin_path"),
    portraitAssetId: text("portrait_asset_id").references(() => assets.id, { onDelete: "restrict" }),
    thumbnailAssetId: text("thumbnail_asset_id").references(() => assets.id, { onDelete: "restrict" }),
    sourceHash: text("source_hash"),
    createdAt: integer("created_at", { mode: "timestamp_ms" }).notNull(),
    updatedAt: integer("updated_at", { mode: "timestamp_ms" }).notNull(),
  },
  (table) => [
    check(
      "avatar_models_source_check",
      sql`(${table.builtin} = 1 and ${table.modelAssetId} is null) or (${table.builtin} = 0 and ${table.modelAssetId} is not null and ${table.builtinPath} is null)`,
    ),
  ],
);

export const avatarActions = sqliteTable(
  "avatar_actions",
  {
    id: text("id").primaryKey(),
    key: text("key").notNull(),
    name: text("name").notNull(),
    description: text("description").notNull(),
    playback: text("playback", { mode: "json" }).$type<import("../../shared/characterPackages").ActionPlayback>().notNull(),
    sourceLabel: text("source_label"),
    createdAt: integer("created_at", { mode: "timestamp_ms" }).notNull(),
    updatedAt: integer("updated_at", { mode: "timestamp_ms" }).notNull(),
  },
);

export const avatarActionResources = sqliteTable(
  "avatar_action_resources",
  {
    actionId: text("action_id").notNull().references(() => avatarActions.id, { onDelete: "cascade" }),
    path: text("path").notNull(),
    assetId: text("asset_id").notNull().references(() => assets.id, { onDelete: "restrict" }),
  },
  (table) => [
    primaryKey({ columns: [table.actionId, table.path] }),
    index("avatar_action_resources_asset_id_idx").on(table.assetId),
  ],
);

// Recovery always uses characters.packageId and the committed action tables.
// A prepared revision is never read as the active binding on restart.
export const pendingAvatarChanges = sqliteTable("pending_avatar_changes", {
  id: text("id").primaryKey(),
  characterId: text("character_id").notNull().unique().references(() => characters.id, { onDelete: "cascade" }),
  packageId: text("package_id").notNull().references(() => characterPackages.id, { onDelete: "restrict" }),
  version: text("version").notNull(),
  actionId: text("action_id"),
});

export const characters = sqliteTable(
  "characters",
  {
    id: text("id").primaryKey(),
    name: text("name").notNull(),
    packageId: text("package_id").notNull().default("builtin:default").references(() => characterPackages.id, { onDelete: "restrict" }),
    customPortraitAssetId: text("custom_portrait_asset_id").references(() => assets.id, { onDelete: "restrict" }),
    customThumbnailAssetId: text("custom_thumbnail_asset_id").references(() => assets.id, { onDelete: "restrict" }),
    portraitAssetId: text("portrait_asset_id").references(() => assets.id, {
      onDelete: "restrict",
    }),
    portraitFocusX: real("portrait_focus_x").notNull().default(0.5),
    portraitFocusY: real("portrait_focus_y").notNull().default(0),
    portraitZoom: real("portrait_zoom").notNull().default(1),
    modelConfigId: text("model_config_id"),
    speechModelConfigId: text("speech_model_config_id"),
    speechVoice: text("speech_voice"),
    useDefaultSpeechModel: integer("use_default_speech_model", { mode: "boolean" }).notNull().default(false),
    useDefaultSpeechVoice: integer("use_default_speech_voice", { mode: "boolean" }).notNull().default(false),
    systemPrompt: text("system_prompt").notNull().default(""),
    createdAt: integer("created_at", { mode: "timestamp_ms" }).notNull(),
    updatedAt: integer("updated_at", { mode: "timestamp_ms" }).notNull(),
  },
  (table) => [
    index("characters_created_at_idx").on(table.createdAt),
    check(
      "characters_portrait_focus_x_check",
      sql`${table.portraitFocusX} >= 0 and ${table.portraitFocusX} <= 1`,
    ),
    check(
      "characters_portrait_focus_y_check",
      sql`${table.portraitFocusY} >= 0 and ${table.portraitFocusY} <= 1`,
    ),
    check(
      "characters_portrait_zoom_check",
      sql`${table.portraitZoom} >= 1 and ${table.portraitZoom} <= 3`,
    ),
  ],
);

export const disabledBodyActions = sqliteTable("character_disabled_body_actions", {
  characterId: text("character_id").notNull().references(() => characters.id, { onDelete: "cascade" }),
  bodyType: text("body_type").notNull(),
  actionId: text("action_id").notNull(),
}, table => [primaryKey({ columns: [table.characterId, table.bodyType, table.actionId] })]);

export const characterPackageOptions = sqliteTable("character_package_options", {
  characterId: text("character_id").notNull().references(() => characters.id, { onDelete: "cascade" }),
  packageId: text("package_id").notNull().references(() => characterPackages.id, { onDelete: "cascade" }),
  key: text("key").notNull(),
  value: text("value", { mode: "json" }).$type<boolean | string>().notNull(),
}, table => [primaryKey({ columns: [table.characterId, table.packageId, table.key] }),
  index("character_package_options_package_idx").on(table.packageId)]);

export const disabledPackageActions = sqliteTable("character_disabled_package_actions", {
  characterId: text("character_id").notNull().references(() => characters.id, { onDelete: "cascade" }),
  packageId: text("package_id").notNull().references(() => characterPackages.id, { onDelete: "cascade" }),
  actionKey: text("action_key").notNull(),
}, table => [primaryKey({ columns: [table.characterId, table.packageId, table.actionKey] }), index("disabled_package_actions_package_idx").on(table.packageId)]);

export const sharedActions = sqliteTable("character_shared_actions", {
  characterId: text("character_id").notNull().references(() => characters.id, { onDelete: "cascade" }),
  actionId: text("action_id").notNull().references(() => avatarActions.id, { onDelete: "cascade" }),
}, table => [
  primaryKey({ columns: [table.characterId, table.actionId] }),
  index("shared_actions_action_idx").on(table.actionId),
]);

export const liveSettings = sqliteTable("live_settings", {
  id: integer("id").primaryKey(),
  config: text("config", { mode: "json" }).$type<import("../../shared/live").LiveSettings>().notNull(),
  credentialRef: text("credential_ref"),
  webCredentialRef: text("web_credential_ref"),
  douyinCredentialRef: text("douyin_credential_ref"),
});

export const threadToolAccess = sqliteTable("thread_tool_access", {
  threadId: text("thread_id").primaryKey().references(() => threads.id, { onDelete: "cascade" }),
  mode: text("mode").$type<AgentAccessMode>().notNull().default("request-approval"),
}, table => [check("thread_tool_access_mode_check", sql`${table.mode} in ('request-approval', 'full-access')`)]);

export const threadDirectoryGrants = sqliteTable("thread_directory_grants", {
  id: text("id").primaryKey(),
  threadId: text("thread_id").notNull().references(() => threads.id, { onDelete: "cascade" }),
  path: text("path").notNull(),
  access: text("access").$type<DirectoryAccess>().notNull(),
}, table => [
  uniqueIndex("thread_directory_grants_path_unique").on(table.threadId, table.path),
  check("thread_directory_grants_access_check", sql`${table.access} in ('read', 'read-write')`),
]);

export const threads = sqliteTable(
  "threads",
  {
    id: text("id").primaryKey(),
    kind: text("kind", { enum: ["chat", "live"] }).notNull().default("chat"),
    characterId: text("character_id")
      .notNull()
      .references(() => characters.id, { onDelete: "restrict" }),
    title: text("title").notNull(),
    status: text("status", { enum: ["regular", "archived"] })
      .notNull()
      .default("regular"),
    lastMessageAt: integer("last_message_at", { mode: "timestamp_ms" }),
    createdAt: integer("created_at", { mode: "timestamp_ms" }).notNull(),
    updatedAt: integer("updated_at", { mode: "timestamp_ms" }).notNull(),
  },
  (table) => [
    index("threads_character_status_last_message_at_idx").on(
      table.characterId,
      table.status,
      table.lastMessageAt,
    ),
  ],
);

export const appState = sqliteTable(
  "app_state",
  {
    id: integer("id").primaryKey(),
    activeCharacterId: text("active_character_id")
      .notNull()
      .references(() => characters.id, { onDelete: "restrict" }),
    updatedAt: integer("updated_at", { mode: "timestamp_ms" }).notNull(),
  },
  (table) => [check("app_state_singleton_check", sql`${table.id} = 1`)],
);

export const messages = sqliteTable(
  "messages",
  {
    id: text("id").primaryKey(),
    threadId: text("thread_id")
      .notNull()
      .references(() => threads.id, { onDelete: "cascade" }),
    parentId: text("parent_id"),
    format: text("format").notNull(),
    content: text("content", { mode: "json" })
      .$type<Record<string, unknown>>()
      .notNull(),
    createdAt: integer("created_at", { mode: "timestamp_ms" }).notNull(),
  },
  (table) => [index("messages_thread_created_at_idx").on(table.threadId, table.createdAt)],
);

export const messageAssets = sqliteTable(
  "message_assets",
  {
    messageId: text("message_id")
      .notNull()
      .references(() => messages.id, { onDelete: "cascade" }),
    assetId: text("asset_id")
      .notNull()
      .references(() => assets.id, { onDelete: "restrict" }),
  },
  (table) => [
    primaryKey({ columns: [table.messageId, table.assetId] }),
    index("message_assets_asset_id_idx").on(table.assetId),
  ],
);

export const memoryEntries = sqliteTable("memory_entries", {
  id: text("id").primaryKey(),
  characterId: text("character_id").notNull().references(() => characters.id, { onDelete: "cascade" }),
  kind: text("kind", { enum: ["diary", "person", "event"] }).notNull(),
  title: text("title").notNull(), body: text("body").notNull(),
  day: text("day"), isUser: integer("is_user", { mode: "boolean" }).notNull().default(false),
  revision: integer("revision").notNull().default(1),
  updatedAt: integer("updated_at", { mode: "timestamp_ms" }).notNull(),
  forgottenAt: integer("forgotten_at", { mode: "timestamp_ms" }),
}, table => [
  uniqueIndex("memory_diary_day_unique").on(table.characterId, table.day),
  uniqueIndex("memory_user_profile_unique").on(table.characterId).where(sql`${table.isUser} = 1 and ${table.forgottenAt} is null`),
  index("memory_entries_character_kind_updated_idx").on(table.characterId, table.kind, table.updatedAt),
  check("memory_entry_kind_check", sql`(${table.kind} = 'diary' and ${table.day} is not null and ${table.isUser} = 0) or (${table.kind} = 'person' and ${table.day} is null) or (${table.kind} = 'event' and ${table.day} is null and ${table.isUser} = 0)`),
  check("memory_revision_positive", sql`${table.revision} > 0`),
]);

export const memoryPreferences = sqliteTable("memory_preferences", {
  characterId: text("character_id").primaryKey().references(() => characters.id, { onDelete: "cascade" }),
  diaryEnabled: integer("diary_enabled", { mode: "boolean" }).notNull().default(true),
});

export const memoryDiaryJobs = sqliteTable("memory_diary_jobs", {
  id: text("id").primaryKey(),
  characterId: text("character_id").notNull().references(() => characters.id, { onDelete: "cascade" }),
  day: text("day").notNull(), timeZone: text("time_zone").notNull(),
  status: text("status", { enum: ["pending", "running", "done", "skipped", "failed", "forgotten"] }).notNull().default("pending"),
  attempts: integer("attempts").notNull().default(0),
  failureCode: text("failure_code").$type<DiaryFailureCode>(),
  retryAt: integer("retry_at", { mode: "timestamp_ms" }).notNull(),
}, table => [uniqueIndex("memory_diary_job_day_unique").on(table.characterId, table.day)]);

export const memoryDiaryMessages = sqliteTable("memory_diary_messages", {
  jobId: text("job_id").notNull().references(() => memoryDiaryJobs.id, { onDelete: "cascade" }),
  messageId: text("message_id").notNull().references(() => messages.id, { onDelete: "cascade" }),
}, table => [primaryKey({ columns: [table.jobId, table.messageId] })]);

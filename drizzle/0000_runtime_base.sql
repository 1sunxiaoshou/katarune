CREATE TABLE `app_settings` (
	`id` integer PRIMARY KEY NOT NULL,
	`default_language_model_config_id` text,
	`default_speech_model_config_id` text,
	`default_asr_model` text DEFAULT 'sensevoice-small-int8',
	`default_speech_voice` text,
	`agent_tool_overrides` text,
	`updated_at` integer NOT NULL,
	FOREIGN KEY (`default_language_model_config_id`) REFERENCES `model_configs`(`id`) ON UPDATE no action ON DELETE set null,
	FOREIGN KEY (`default_speech_model_config_id`) REFERENCES `model_configs`(`id`) ON UPDATE no action ON DELETE set null,
	CONSTRAINT "app_settings_singleton_check" CHECK("app_settings"."id" = 1)
);
--> statement-breakpoint
CREATE TABLE `app_state` (
	`id` integer PRIMARY KEY NOT NULL,
	`active_character_id` text NOT NULL,
	`updated_at` integer NOT NULL,
	FOREIGN KEY (`active_character_id`) REFERENCES `characters`(`id`) ON UPDATE no action ON DELETE restrict,
	CONSTRAINT "app_state_singleton_check" CHECK("app_state"."id" = 1)
);
--> statement-breakpoint
CREATE TABLE `assets` (
	`id` text PRIMARY KEY NOT NULL,
	`kind` text NOT NULL,
	`storage_key` text NOT NULL,
	`source_path` text,
	`status` text NOT NULL,
	`mime_type` text,
	`byte_size` integer,
	`sha256` text,
	`original_name` text,
	`created_at` integer NOT NULL,
	`updated_at` integer NOT NULL,
	CONSTRAINT "assets_status_check" CHECK("assets"."status" in ('ready', 'missing')),
	CONSTRAINT "assets_kind_check" CHECK("assets"."kind" in ('character_portrait', 'character_vrm', 'character_prefab', 'character_animation', 'character_audio', 'character_subtitle', 'character_camera', 'chat_attachment')),
	CONSTRAINT "assets_ready_metadata_check" CHECK(("assets"."status" = 'ready' and "assets"."mime_type" is not null and "assets"."byte_size" is not null and "assets"."sha256" is not null and "assets"."original_name" is not null) or ("assets"."status" = 'missing' and "assets"."mime_type" is null and "assets"."byte_size" is null and "assets"."sha256" is null and "assets"."original_name" is null))
);
--> statement-breakpoint
CREATE UNIQUE INDEX `assets_storage_key_unique` ON `assets` (`storage_key`);--> statement-breakpoint
CREATE TABLE `avatar_action_resources` (
	`action_id` text NOT NULL,
	`path` text NOT NULL,
	`asset_id` text NOT NULL,
	PRIMARY KEY(`action_id`, `path`),
	FOREIGN KEY (`action_id`) REFERENCES `avatar_actions`(`id`) ON UPDATE no action ON DELETE cascade,
	FOREIGN KEY (`asset_id`) REFERENCES `assets`(`id`) ON UPDATE no action ON DELETE restrict
);
--> statement-breakpoint
CREATE INDEX `avatar_action_resources_asset_id_idx` ON `avatar_action_resources` (`asset_id`);--> statement-breakpoint
CREATE TABLE `avatar_actions` (
	`id` text PRIMARY KEY NOT NULL,
	`key` text NOT NULL,
	`name` text NOT NULL,
	`description` text NOT NULL,
	`playback` text NOT NULL,
	`source_label` text,
	`created_at` integer NOT NULL,
	`updated_at` integer NOT NULL
);
--> statement-breakpoint
CREATE TABLE `avatar_models` (
	`id` text PRIMARY KEY NOT NULL,
	`builtin` integer DEFAULT false NOT NULL,
	`name` text NOT NULL,
	`version` text NOT NULL,
	`author` text,
	`license` text,
	`model_asset_id` text,
	`builtin_path` text,
	`portrait_asset_id` text,
	`thumbnail_asset_id` text,
	`source_hash` text,
	`created_at` integer NOT NULL,
	`updated_at` integer NOT NULL,
	FOREIGN KEY (`model_asset_id`) REFERENCES `assets`(`id`) ON UPDATE no action ON DELETE restrict,
	FOREIGN KEY (`portrait_asset_id`) REFERENCES `assets`(`id`) ON UPDATE no action ON DELETE restrict,
	FOREIGN KEY (`thumbnail_asset_id`) REFERENCES `assets`(`id`) ON UPDATE no action ON DELETE restrict,
	CONSTRAINT "avatar_models_source_check" CHECK(("avatar_models"."builtin" = 1 and "avatar_models"."model_asset_id" is null) or ("avatar_models"."builtin" = 0 and "avatar_models"."model_asset_id" is not null and "avatar_models"."builtin_path" is null))
);
--> statement-breakpoint
CREATE TABLE `character_packages` (
	`id` text PRIMARY KEY NOT NULL,
	`manifest` text NOT NULL,
	`builtin` integer DEFAULT false NOT NULL,
	`source_hash` text,
	`portrait_asset_id` text,
	`thumbnail_asset_id` text,
	FOREIGN KEY (`portrait_asset_id`) REFERENCES `assets`(`id`) ON UPDATE no action ON DELETE restrict,
	FOREIGN KEY (`thumbnail_asset_id`) REFERENCES `assets`(`id`) ON UPDATE no action ON DELETE restrict
);
--> statement-breakpoint
CREATE UNIQUE INDEX `character_packages_source_hash_unique` ON `character_packages` (`source_hash`);--> statement-breakpoint
CREATE TABLE `characters` (
	`id` text PRIMARY KEY NOT NULL,
	`name` text NOT NULL,
	`package_id` text DEFAULT 'builtin:default' NOT NULL,
	`custom_portrait_asset_id` text,
	`custom_thumbnail_asset_id` text,
	`portrait_asset_id` text,
	`portrait_focus_x` real DEFAULT 0.5 NOT NULL,
	`portrait_focus_y` real DEFAULT 0 NOT NULL,
	`portrait_zoom` real DEFAULT 1 NOT NULL,
	`model_config_id` text,
	`speech_model_config_id` text,
	`speech_voice` text,
	`use_default_speech_model` integer DEFAULT false NOT NULL,
	`use_default_speech_voice` integer DEFAULT false NOT NULL,
	`system_prompt` text DEFAULT '' NOT NULL,
	`created_at` integer NOT NULL,
	`updated_at` integer NOT NULL,
	FOREIGN KEY (`package_id`) REFERENCES `character_packages`(`id`) ON UPDATE no action ON DELETE restrict,
	FOREIGN KEY (`custom_portrait_asset_id`) REFERENCES `assets`(`id`) ON UPDATE no action ON DELETE restrict,
	FOREIGN KEY (`custom_thumbnail_asset_id`) REFERENCES `assets`(`id`) ON UPDATE no action ON DELETE restrict,
	FOREIGN KEY (`portrait_asset_id`) REFERENCES `assets`(`id`) ON UPDATE no action ON DELETE restrict,
	CONSTRAINT "characters_portrait_focus_x_check" CHECK("characters"."portrait_focus_x" >= 0 and "characters"."portrait_focus_x" <= 1),
	CONSTRAINT "characters_portrait_focus_y_check" CHECK("characters"."portrait_focus_y" >= 0 and "characters"."portrait_focus_y" <= 1),
	CONSTRAINT "characters_portrait_zoom_check" CHECK("characters"."portrait_zoom" >= 1 and "characters"."portrait_zoom" <= 3)
);
--> statement-breakpoint
CREATE INDEX `characters_created_at_idx` ON `characters` (`created_at`);--> statement-breakpoint
CREATE TABLE `character_disabled_body_actions` (
	`character_id` text NOT NULL,
	`body_type` text NOT NULL,
	`action_id` text NOT NULL,
	PRIMARY KEY(`character_id`, `body_type`, `action_id`),
	FOREIGN KEY (`character_id`) REFERENCES `characters`(`id`) ON UPDATE no action ON DELETE cascade
);
--> statement-breakpoint
CREATE TABLE `character_disabled_package_actions` (
	`character_id` text NOT NULL,
	`package_id` text NOT NULL,
	`action_key` text NOT NULL,
	PRIMARY KEY(`character_id`, `package_id`, `action_key`),
	FOREIGN KEY (`character_id`) REFERENCES `characters`(`id`) ON UPDATE no action ON DELETE cascade,
	FOREIGN KEY (`package_id`) REFERENCES `character_packages`(`id`) ON UPDATE no action ON DELETE cascade
);
--> statement-breakpoint
CREATE INDEX `disabled_package_actions_package_idx` ON `character_disabled_package_actions` (`package_id`);--> statement-breakpoint
CREATE TABLE `live_settings` (
	`id` integer PRIMARY KEY NOT NULL,
	`config` text NOT NULL,
	`credential_ref` text,
	`web_credential_ref` text,
	`douyin_credential_ref` text
);
--> statement-breakpoint
CREATE TABLE `mcp_servers` (
	`id` text PRIMARY KEY NOT NULL,
	`name` text NOT NULL,
	`enabled` integer NOT NULL,
	`transport` text NOT NULL,
	`credential_ref` text
);
--> statement-breakpoint
CREATE TABLE `memory_diary_jobs` (
	`id` text PRIMARY KEY NOT NULL,
	`character_id` text NOT NULL,
	`day` text NOT NULL,
	`time_zone` text NOT NULL,
	`status` text DEFAULT 'pending' NOT NULL,
	`attempts` integer DEFAULT 0 NOT NULL,
	`failure_code` text,
	`retry_at` integer NOT NULL,
	FOREIGN KEY (`character_id`) REFERENCES `characters`(`id`) ON UPDATE no action ON DELETE cascade
);
--> statement-breakpoint
CREATE UNIQUE INDEX `memory_diary_job_day_unique` ON `memory_diary_jobs` (`character_id`,`day`);--> statement-breakpoint
CREATE TABLE `memory_diary_messages` (
	`job_id` text NOT NULL,
	`message_id` text NOT NULL,
	PRIMARY KEY(`job_id`, `message_id`),
	FOREIGN KEY (`job_id`) REFERENCES `memory_diary_jobs`(`id`) ON UPDATE no action ON DELETE cascade,
	FOREIGN KEY (`message_id`) REFERENCES `messages`(`id`) ON UPDATE no action ON DELETE cascade
);
--> statement-breakpoint
CREATE TABLE `memory_entries` (
	`id` text PRIMARY KEY NOT NULL,
	`character_id` text NOT NULL,
	`kind` text NOT NULL,
	`title` text NOT NULL,
	`body` text NOT NULL,
	`day` text,
	`is_user` integer DEFAULT false NOT NULL,
	`revision` integer DEFAULT 1 NOT NULL,
	`updated_at` integer NOT NULL,
	`forgotten_at` integer,
	FOREIGN KEY (`character_id`) REFERENCES `characters`(`id`) ON UPDATE no action ON DELETE cascade,
	CONSTRAINT "memory_entry_kind_check" CHECK(("memory_entries"."kind" = 'diary' and "memory_entries"."day" is not null and "memory_entries"."is_user" = 0) or ("memory_entries"."kind" = 'person' and "memory_entries"."day" is null) or ("memory_entries"."kind" = 'event' and "memory_entries"."day" is null and "memory_entries"."is_user" = 0)),
	CONSTRAINT "memory_revision_positive" CHECK("memory_entries"."revision" > 0)
);
--> statement-breakpoint
CREATE UNIQUE INDEX `memory_diary_day_unique` ON `memory_entries` (`character_id`,`day`);--> statement-breakpoint
CREATE UNIQUE INDEX `memory_user_profile_unique` ON `memory_entries` (`character_id`) WHERE "memory_entries"."is_user" = 1 and "memory_entries"."forgotten_at" is null;--> statement-breakpoint
CREATE INDEX `memory_entries_character_kind_updated_idx` ON `memory_entries` (`character_id`,`kind`,`updated_at`);--> statement-breakpoint
CREATE TABLE `memory_preferences` (
	`character_id` text PRIMARY KEY NOT NULL,
	`diary_enabled` integer DEFAULT true NOT NULL,
	FOREIGN KEY (`character_id`) REFERENCES `characters`(`id`) ON UPDATE no action ON DELETE cascade
);
--> statement-breakpoint
CREATE TABLE `message_assets` (
	`message_id` text NOT NULL,
	`asset_id` text NOT NULL,
	PRIMARY KEY(`message_id`, `asset_id`),
	FOREIGN KEY (`message_id`) REFERENCES `messages`(`id`) ON UPDATE no action ON DELETE cascade,
	FOREIGN KEY (`asset_id`) REFERENCES `assets`(`id`) ON UPDATE no action ON DELETE restrict
);
--> statement-breakpoint
CREATE INDEX `message_assets_asset_id_idx` ON `message_assets` (`asset_id`);--> statement-breakpoint
CREATE TABLE `messages` (
	`id` text PRIMARY KEY NOT NULL,
	`thread_id` text NOT NULL,
	`parent_id` text,
	`format` text NOT NULL,
	`content` text NOT NULL,
	`created_at` integer NOT NULL,
	FOREIGN KEY (`thread_id`) REFERENCES `threads`(`id`) ON UPDATE no action ON DELETE cascade
);
--> statement-breakpoint
CREATE INDEX `messages_thread_created_at_idx` ON `messages` (`thread_id`,`created_at`);--> statement-breakpoint
CREATE TABLE `model_configs` (
	`id` text PRIMARY KEY NOT NULL,
	`provider_config_id` text NOT NULL,
	`model_type` text DEFAULT 'languageModel' NOT NULL,
	`model_id` text NOT NULL,
	`display_name` text,
	`metadata` text,
	`settings` text,
	`enabled` integer NOT NULL,
	`created_at` integer NOT NULL,
	`updated_at` integer NOT NULL,
	FOREIGN KEY (`provider_config_id`) REFERENCES `provider_configs`(`id`) ON UPDATE no action ON DELETE cascade
);
--> statement-breakpoint
CREATE UNIQUE INDEX `model_configs_provider_model_unique` ON `model_configs` (`provider_config_id`,`model_id`);--> statement-breakpoint
CREATE TABLE `character_package_actions` (
	`id` text PRIMARY KEY NOT NULL,
	`package_id` text NOT NULL,
	`name` text NOT NULL,
	`description` text NOT NULL,
	`file` text NOT NULL,
	`key` text,
	`playback` text,
	FOREIGN KEY (`package_id`) REFERENCES `character_packages`(`id`) ON UPDATE no action ON DELETE cascade
);
--> statement-breakpoint
CREATE TABLE `character_package_resources` (
	`package_id` text NOT NULL,
	`path` text NOT NULL,
	`asset_id` text NOT NULL,
	PRIMARY KEY(`package_id`, `path`),
	FOREIGN KEY (`package_id`) REFERENCES `character_packages`(`id`) ON UPDATE no action ON DELETE cascade,
	FOREIGN KEY (`asset_id`) REFERENCES `assets`(`id`) ON UPDATE no action ON DELETE restrict
);
--> statement-breakpoint
CREATE TABLE `pending_avatar_changes` (
	`id` text PRIMARY KEY NOT NULL,
	`character_id` text NOT NULL,
	`package_id` text NOT NULL,
	`version` text NOT NULL,
	`action_id` text,
	FOREIGN KEY (`character_id`) REFERENCES `characters`(`id`) ON UPDATE no action ON DELETE cascade,
	FOREIGN KEY (`package_id`) REFERENCES `character_packages`(`id`) ON UPDATE no action ON DELETE restrict
);
--> statement-breakpoint
CREATE UNIQUE INDEX `pending_avatar_changes_character_id_unique` ON `pending_avatar_changes` (`character_id`);--> statement-breakpoint
CREATE TABLE `provider_configs` (
	`id` text PRIMARY KEY NOT NULL,
	`display_name` text NOT NULL,
	`provider_type` text NOT NULL,
	`base_url` text,
	`credential_ref` text,
	`settings` text,
	`enabled` integer NOT NULL,
	`created_at` integer NOT NULL,
	`updated_at` integer NOT NULL
);
--> statement-breakpoint
CREATE TABLE `character_shared_actions` (
	`character_id` text NOT NULL,
	`action_id` text NOT NULL,
	PRIMARY KEY(`character_id`, `action_id`),
	FOREIGN KEY (`character_id`) REFERENCES `characters`(`id`) ON UPDATE no action ON DELETE cascade,
	FOREIGN KEY (`action_id`) REFERENCES `avatar_actions`(`id`) ON UPDATE no action ON DELETE cascade
);
--> statement-breakpoint
CREATE INDEX `shared_actions_action_idx` ON `character_shared_actions` (`action_id`);--> statement-breakpoint
CREATE TABLE `thread_directory_grants` (
	`id` text PRIMARY KEY NOT NULL,
	`thread_id` text NOT NULL,
	`path` text NOT NULL,
	`access` text NOT NULL,
	FOREIGN KEY (`thread_id`) REFERENCES `threads`(`id`) ON UPDATE no action ON DELETE cascade,
	CONSTRAINT "thread_directory_grants_access_check" CHECK("thread_directory_grants"."access" in ('read', 'read-write'))
);
--> statement-breakpoint
CREATE UNIQUE INDEX `thread_directory_grants_path_unique` ON `thread_directory_grants` (`thread_id`,`path`);--> statement-breakpoint
CREATE TABLE `thread_tool_access` (
	`thread_id` text PRIMARY KEY NOT NULL,
	`mode` text DEFAULT 'request-approval' NOT NULL,
	FOREIGN KEY (`thread_id`) REFERENCES `threads`(`id`) ON UPDATE no action ON DELETE cascade,
	CONSTRAINT "thread_tool_access_mode_check" CHECK("thread_tool_access"."mode" in ('request-approval', 'full-access'))
);
--> statement-breakpoint
CREATE TABLE `threads` (
	`id` text PRIMARY KEY NOT NULL,
	`kind` text DEFAULT 'chat' NOT NULL,
	`character_id` text NOT NULL,
	`title` text NOT NULL,
	`status` text DEFAULT 'regular' NOT NULL,
	`last_message_at` integer,
	`created_at` integer NOT NULL,
	`updated_at` integer NOT NULL,
	FOREIGN KEY (`character_id`) REFERENCES `characters`(`id`) ON UPDATE no action ON DELETE restrict
);
--> statement-breakpoint
CREATE INDEX `threads_character_status_last_message_at_idx` ON `threads` (`character_id`,`status`,`last_message_at`);
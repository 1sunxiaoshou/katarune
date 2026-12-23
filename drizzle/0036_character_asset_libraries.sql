CREATE TABLE `__new_assets` (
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
	CONSTRAINT "assets_status_check" CHECK("__new_assets"."status" in ('ready', 'missing')),
	CONSTRAINT "assets_kind_check" CHECK("__new_assets"."kind" in ('character_portrait', 'character_vrm', 'character_prefab', 'character_animation', 'character_audio', 'character_subtitle', 'character_camera', 'chat_attachment')),
	CONSTRAINT "assets_ready_metadata_check" CHECK(("__new_assets"."status" = 'ready' and "__new_assets"."mime_type" is not null and "__new_assets"."byte_size" is not null and "__new_assets"."sha256" is not null and "__new_assets"."original_name" is not null) or ("__new_assets"."status" = 'missing' and "__new_assets"."mime_type" is null and "__new_assets"."byte_size" is null and "__new_assets"."sha256" is null and "__new_assets"."original_name" is null))
);
--> statement-breakpoint
INSERT INTO `__new_assets`("id", "kind", "storage_key", "source_path", "status", "mime_type", "byte_size", "sha256", "original_name", "created_at", "updated_at") SELECT "id", "kind", "storage_key", "source_path", "status", "mime_type", "byte_size", "sha256", "original_name", "created_at", "updated_at" FROM `assets`;
--> statement-breakpoint
DROP TABLE `assets`;
--> statement-breakpoint
ALTER TABLE `__new_assets` RENAME TO `assets`;
--> statement-breakpoint
CREATE UNIQUE INDEX `assets_storage_key_unique` ON `assets` (`storage_key`);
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
	CONSTRAINT "avatar_models_source_check" CHECK((`builtin` = 1 and `model_asset_id` is null) or (`builtin` = 0 and `model_asset_id` is not null and `builtin_path` is null))
);
--> statement-breakpoint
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
CREATE TABLE `avatar_action_resources` (
	`action_id` text NOT NULL,
	`path` text NOT NULL,
	`asset_id` text NOT NULL,
	PRIMARY KEY(`action_id`, `path`),
	FOREIGN KEY (`action_id`) REFERENCES `avatar_actions`(`id`) ON UPDATE no action ON DELETE cascade,
	FOREIGN KEY (`asset_id`) REFERENCES `assets`(`id`) ON UPDATE no action ON DELETE restrict
);
--> statement-breakpoint
CREATE INDEX `avatar_action_resources_asset_id_idx` ON `avatar_action_resources` (`asset_id`);
--> statement-breakpoint
CREATE TABLE `character_shared_actions` (
  `character_id` text NOT NULL REFERENCES `characters`(`id`) ON DELETE CASCADE,
  `action_id` text NOT NULL REFERENCES `avatar_actions`(`id`) ON DELETE CASCADE,
  PRIMARY KEY (`character_id`, `action_id`)
);
--> statement-breakpoint
CREATE INDEX `shared_actions_action_idx` ON `character_shared_actions` (`action_id`);
--> statement-breakpoint
ALTER TABLE `characters` ADD `custom_portrait_asset_id` text REFERENCES `assets`(`id`) ON DELETE restrict;
--> statement-breakpoint
ALTER TABLE `characters` ADD `custom_thumbnail_asset_id` text REFERENCES `assets`(`id`) ON DELETE restrict;
--> statement-breakpoint
CREATE TABLE character_disabled_body_actions (
  character_id text NOT NULL REFERENCES characters(id) ON DELETE CASCADE,
  body_type text NOT NULL, action_id text NOT NULL,
  PRIMARY KEY (character_id, body_type, action_id)
);
--> statement-breakpoint
CREATE TABLE character_disabled_package_actions (
  character_id text NOT NULL REFERENCES characters(id) ON DELETE CASCADE,
  package_id text NOT NULL REFERENCES character_packages(id) ON DELETE CASCADE, action_key text NOT NULL,
  PRIMARY KEY (character_id, package_id, action_key)
);
--> statement-breakpoint
CREATE INDEX disabled_package_actions_package_idx ON character_disabled_package_actions(package_id);

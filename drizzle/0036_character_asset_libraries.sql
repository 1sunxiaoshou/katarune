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
	`builtin` integer DEFAULT false NOT NULL,
	`key` text NOT NULL,
	`name` text NOT NULL,
	`description` text NOT NULL,
	`playback` text NOT NULL,
	`source_label` text,
	`default_role` text,
	`created_at` integer NOT NULL,
	`updated_at` integer NOT NULL,
	CONSTRAINT "avatar_actions_default_role_check" CHECK(`default_role` is null or `default_role` in ('active', 'idleBase', 'idleVariation'))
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
CREATE INDEX `avatar_action_resources_asset_id_idx` ON `avatar_action_resources` (`asset_id`);--> statement-breakpoint
CREATE TABLE `character_actions` (
	`character_id` text NOT NULL,
	`action_id` text NOT NULL,
	`role` text DEFAULT 'active' NOT NULL,
	PRIMARY KEY(`character_id`, `action_id`),
	FOREIGN KEY (`character_id`) REFERENCES `characters`(`id`) ON UPDATE no action ON DELETE cascade,
	FOREIGN KEY (`action_id`) REFERENCES `avatar_actions`(`id`) ON UPDATE no action ON DELETE restrict,
	CONSTRAINT "character_actions_role_check" CHECK(`role` in ('active', 'idleVariation'))
);
--> statement-breakpoint
CREATE INDEX `character_actions_action_id_idx` ON `character_actions` (`action_id`);--> statement-breakpoint
INSERT INTO `avatar_models` (`id`, `builtin`, `name`, `version`, `created_at`, `updated_at`) VALUES ('builtin:default', 1, '', '0.0.0', 0, 0);
--> statement-breakpoint
ALTER TABLE `characters` ADD `model_id` text DEFAULT 'builtin:default' NOT NULL REFERENCES `avatar_models`(`id`) ON DELETE restrict;--> statement-breakpoint
ALTER TABLE `characters` ADD `custom_portrait_asset_id` text REFERENCES `assets`(`id`) ON DELETE restrict;--> statement-breakpoint
ALTER TABLE `characters` ADD `custom_thumbnail_asset_id` text REFERENCES `assets`(`id`) ON DELETE restrict;--> statement-breakpoint
ALTER TABLE `characters` ADD `idle_base_action_id` text REFERENCES `avatar_actions`(`id`) ON DELETE set null;--> statement-breakpoint
ALTER TABLE `characters` ADD `actions_initialized` integer DEFAULT false NOT NULL;

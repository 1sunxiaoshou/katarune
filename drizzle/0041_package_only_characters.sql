-- Keep the active package, custom images, shared action selections and source assets.
DROP TABLE `character_actions`;
--> statement-breakpoint
ALTER TABLE `characters` DROP COLUMN `previous_package_id`;
--> statement-breakpoint
ALTER TABLE `characters` DROP COLUMN `uses_package`;
--> statement-breakpoint
ALTER TABLE `characters` DROP COLUMN `idle_base_action_id`;
--> statement-breakpoint
ALTER TABLE `characters` DROP COLUMN `actions_initialized`;
--> statement-breakpoint
ALTER TABLE `characters` DROP COLUMN `model_id`;

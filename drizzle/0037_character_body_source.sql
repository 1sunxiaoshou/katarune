ALTER TABLE `characters` ADD `uses_package` integer DEFAULT false NOT NULL CHECK (`uses_package` IN (0, 1));
--> statement-breakpoint
ALTER TABLE `characters` ADD `previous_package_id` text REFERENCES `character_packages`(`id`) ON DELETE RESTRICT;

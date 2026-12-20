CREATE TABLE IF NOT EXISTS `character_package_shared_actions` (
  `character_id` text NOT NULL REFERENCES `characters`(`id`) ON DELETE CASCADE,
  `package_id` text NOT NULL REFERENCES `character_packages`(`id`) ON DELETE CASCADE,
  `action_id` text NOT NULL REFERENCES `avatar_actions`(`id`) ON DELETE RESTRICT,
  PRIMARY KEY (`character_id`, `package_id`, `action_id`)
);
--> statement-breakpoint
CREATE INDEX IF NOT EXISTS `shared_actions_action_idx` ON `character_package_shared_actions` (`action_id`);

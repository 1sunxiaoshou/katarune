CREATE TABLE `character_shared_actions` (
  `character_id` text NOT NULL REFERENCES `characters`(`id`) ON DELETE CASCADE,
  `action_id` text NOT NULL REFERENCES `avatar_actions`(`id`) ON DELETE RESTRICT,
  PRIMARY KEY (`character_id`, `action_id`)
);
--> statement-breakpoint
INSERT INTO `character_shared_actions` (`character_id`, `action_id`)
SELECT DISTINCT `character_id`, `action_id` FROM `character_package_shared_actions`;
--> statement-breakpoint
DROP TABLE `character_package_shared_actions`;
--> statement-breakpoint
CREATE INDEX `shared_actions_action_idx` ON `character_shared_actions` (`action_id`);

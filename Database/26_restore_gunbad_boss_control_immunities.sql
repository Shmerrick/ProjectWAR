USE war_world;
SET @ddl = IF(EXISTS (SELECT 1 FROM information_schema.COLUMNS
    WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='pquest_spawns' AND COLUMN_NAME='CrowdControlImmunityMask'),
    'SELECT 1', 'ALTER TABLE pquest_spawns ADD COLUMN CrowdControlImmunityMask TINYINT UNSIGNED NOT NULL DEFAULT 0');
PREPARE stmt FROM @ddl;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

-- Mythic 1.3.0, Gunbad Public Quest Adjustments (docs/patch-notes/1.3.0.md).
-- GameData.CrowdControlTypes: snare 1, root 2, silence 8, knockdown/stun 16.
UPDATE pquest_spawns SET CrowdControlImmunityMask=27 WHERE ZoneId=60 AND Type=1
AND (Objective,Entry) IN ((2285,36612),(2290,36615),(2297,36549),(2300,38234),(2311,38623),(2309,37964));

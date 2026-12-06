USE war_world;
-- INSTANCE_GUNBAD_PART1: career line 15 at 659; the two awarded Lesser bags
-- at 31202 and 65364 carry the same cash later offered at 306736 and 322168.
SET @ddl = IF(EXISTS (SELECT 1 FROM information_schema.COLUMNS
    WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='pquest_loot' AND COLUMN_NAME='BagMoney'),
    'SELECT 1', 'ALTER TABLE pquest_loot ADD COLUMN BagMoney SMALLINT UNSIGNED NOT NULL DEFAULT 0');
PREPARE stmt FROM @ddl;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

UPDATE pquest_loot
SET BagMoney = CASE PQEntry WHEN 512 THEN 3125 WHEN 514 THEN 3250 END
WHERE (PQEntry, ItemID) IN ((512,653486), (514,653414))
  AND PQTier=0 AND Chapter=0 AND PQType=1 AND Bag=2 AND Career=16384;

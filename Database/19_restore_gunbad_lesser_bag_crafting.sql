USE war_world;
-- INSTANCE_GUNBAD_PART1.txt.gz, F_MYSTERY_BAG frames 306736 and 322168.
-- Slot 0x44 is Squig Crazy's Lesser Loot Bag; slot 0x46 is Squig Nursery's.
SET @ddl = IF(EXISTS (SELECT 1 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE()
    AND TABLE_NAME='pquest_info' AND COLUMN_NAME='LesserBagCraftingProfile'), 'SELECT 1',
    'ALTER TABLE pquest_info ADD COLUMN LesserBagCraftingProfile TINYINT UNSIGNED NOT NULL DEFAULT 0');
PREPARE stmt FROM @ddl;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;
SET @ddl = IF(EXISTS (SELECT 1 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE()
    AND TABLE_NAME='pquest_loot_crafting' AND COLUMN_NAME='ChoiceIndex'), 'SELECT 1',
    'ALTER TABLE pquest_loot_crafting ADD COLUMN ChoiceIndex TINYINT UNSIGNED NOT NULL DEFAULT 0');
PREPARE stmt FROM @ddl;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;
START TRANSACTION;
INSERT INTO item_infos
    (Entry, Name, Description, Type, ModelId, Rarity, MinRank, ObjectLevel, Stats, SellPrice, MaxStack, Crafts, Unk27, Salvageable, TokUnlock2, IsSiege, Source)
SELECT 908895,'Alabaster Figurine','This figurine has much untapped power.',34,4109,3,21,20,
    '1:0;3:0;4:0;5:0;6:0;7:0;8:0;9:0;',325,20,'5:6;8:19;',
    '0 1 0 0 3 2 2 8 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0',1,0,0,0
WHERE NOT EXISTS (SELECT 1 FROM item_infos WHERE Entry=908895);
INSERT INTO mythic_src_item_infos
    (Entry, Name, Description, Type, ModelId, Rarity, MinRank, ObjectLevel, Stats, SellPrice, MaxStack, Crafts, Unk27, Salvageable, TokUnlock2, IsSiege, Source)
SELECT 908895,'Alabaster Figurine','This figurine has much untapped power.',34,4109,3,21,20,
    '1:0;3:0;4:0;5:0;6:0;7:0;8:0;9:0;',325,20,'5:6;8:19;',
    '0 1 0 0 3 2 2 8 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0',1,0,0,0
WHERE NOT EXISTS (SELECT 1 FROM mythic_src_item_infos WHERE Entry=908895);
-- Profile 5 is a local identifier persisted on newly awarded bags.
INSERT INTO pquest_loot_crafting (PQCraftingBag_ID,ItemID,Count,ChoiceIndex)
VALUES (5,184982,1,1),(5,84903,1,2),(5,908895,1,3),(5,908903,1,4)
ON DUPLICATE KEY UPDATE Count=1,ChoiceIndex=VALUES(ChoiceIndex);
UPDATE pquest_info SET LesserBagCraftingProfile=5 WHERE ZoneId=60 AND Entry IN (512,514);
COMMIT;

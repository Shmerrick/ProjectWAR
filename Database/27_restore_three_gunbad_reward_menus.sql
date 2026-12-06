USE war_world;
-- The same item and tier can be awarded by different quests with distinct cash and crafting choices.
SET @ddl = IF((SELECT GROUP_CONCAT(COLUMN_NAME ORDER BY SEQ_IN_INDEX) FROM information_schema.STATISTICS
    WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='pquest_loot' AND INDEX_NAME='PRIMARY')='ItemID,PQTier',
    'ALTER TABLE pquest_loot DROP PRIMARY KEY, ADD PRIMARY KEY (ItemID,PQTier,PQEntry)', 'SELECT 1');
PREPARE stmt FROM @ddl;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;
SET @ddl = IF(EXISTS (SELECT 1 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE()
    AND TABLE_NAME='pquest_loot' AND COLUMN_NAME='AdditionalItemID'), 'SELECT 1',
    'ALTER TABLE pquest_loot ADD COLUMN AdditionalItemID INT UNSIGNED NOT NULL DEFAULT 0');
PREPARE stmt FROM @ddl;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;
SET @ddl = IF(EXISTS (SELECT 1 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE()
    AND TABLE_NAME='pquest_loot' AND COLUMN_NAME='CraftingProfile'), 'SELECT 1',
    'ALTER TABLE pquest_loot ADD COLUMN CraftingProfile TINYINT UNSIGNED NOT NULL DEFAULT 0');
PREPARE stmt FROM @ddl;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

START TRANSACTION;
-- sniff_h22m41: Balsam Figurine is the fifth choice in menus 34982 and 35039.
INSERT INTO item_infos
    (Entry,Name,Description,Type,ModelId,Rarity,MinRank,ObjectLevel,Stats,SellPrice,MaxStack,Crafts,Unk27,Salvageable,TokUnlock2,IsSiege,Source)
SELECT 908887,'Balsam Figurine','This figurine has much untapped power.',34,4110,3,21,21,
    '76:0;77:0;78:0;89:0;80:0;81:0;82:0;94:0;',341,20,'5:6;8:19;',
    '0 1 0 0 3 2 2 8 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0',1,0,0,0
WHERE NOT EXISTS (SELECT 1 FROM item_infos WHERE Entry=908887);
INSERT INTO mythic_src_item_infos
    (Entry,Name,Description,Type,ModelId,Rarity,MinRank,ObjectLevel,Stats,SellPrice,MaxStack,Crafts,Unk27,Salvageable,TokUnlock2,IsSiege,Source)
SELECT Entry,Name,Description,Type,ModelId,Rarity,MinRank,ObjectLevel,Stats,SellPrice,MaxStack,Crafts,Unk27,Salvageable,TokUnlock2,IsSiege,Source
FROM item_infos WHERE Entry=908887 AND NOT EXISTS (SELECT 1 FROM mythic_src_item_infos WHERE Entry=908887);
INSERT INTO pquest_loot_crafting (PQCraftingBag_ID,ItemID,Count,ChoiceIndex)
VALUES (6,184982,1,1),(6,84903,1,2),(6,908895,1,3),(6,908903,1,4),(6,908887,1,5)
ON DUPLICATE KEY UPDATE Count=VALUES(Count),ChoiceIndex=VALUES(ChoiceIndex);
-- sniff_h22m41: Shadowweb receipt 26710, slot 0x42, menu 35039; Redeye Nightmare
-- receipt 34801, slot 0x44, menu 34982. sniff_h17m28: Kizzig receipt 86946, slot 0x33, menu 86958.
INSERT INTO pquest_loot (ItemID,PQTier,PQEntry,PQType,Chapter,Bag,Career,BagMoney,CraftingProfile,AdditionalItemID)
VALUES (653466,0,511,1,0,3,4194304,3500,6,654454),
       (436094,0,181,1,0,5,4194304,3625,6,0),
       (436094,0,507,1,0,5,4194304,2875,5,0)
ON DUPLICATE KEY UPDATE BagMoney=VALUES(BagMoney),CraftingProfile=VALUES(CraftingProfile),AdditionalItemID=VALUES(AdditionalItemID);
COMMIT;

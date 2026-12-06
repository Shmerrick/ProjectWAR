USE war_world;
SET @add_heading = IF(EXISTS (SELECT 1 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE()
    AND TABLE_NAME='pquest_info' AND COLUMN_NAME='GoldChestWorldO'), 'SELECT 1',
    'ALTER TABLE pquest_info ADD COLUMN GoldChestWorldO SMALLINT UNSIGNED NOT NULL DEFAULT 0');
PREPARE stmt FROM @add_heading;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;
SET @add_reset = IF(EXISTS (SELECT 1 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE()
    AND TABLE_NAME='pquest_info' AND COLUMN_NAME='CompletionResetSeconds'), 'SELECT 1',
    'ALTER TABLE pquest_info ADD COLUMN CompletionResetSeconds SMALLINT UNSIGNED NOT NULL DEFAULT 0');
PREPARE stmt FROM @add_reset;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;
START TRANSACTION;
-- Each F_CREATE_STATIC (display 1658, Chest) was followed by F_OBJECTIVE_INFO
-- completion for the indicated PQ. Coordinates include the zone's atlas shift.
-- INSTANCE_GUNBAD_PART1: 29900, 64514, 135322, 149408, 167267, 204801, 219863, 254844.
-- bastion_stairs: 4392, 9069, 15500, 25949, 31749, 46264, 55841, 59703, 71245.
UPDATE pquest_info p JOIN (
    SELECT 60 zone,512 quest,861751 x,852609 y,25842 z,882 heading
    UNION ALL SELECT 60,514,862539,863427,26957,3576
    UNION ALL SELECT 60,508,841501,853681,25916,2382
    UNION ALL SELECT 60,507,839088,858256,25846,1534
    UNION ALL SELECT 60,515,842704,860689,25614,3057
    UNION ALL SELECT 60,510,851333,867031,23932,3219
    UNION ALL SELECT 60,511,851438,869570,18625,2901
    UNION ALL SELECT 60,181,853494,856168,20242,2728
    UNION ALL SELECT 160,538,1001975,996683,7362,1840
    UNION ALL SELECT 160,539,998340,995639,6407,3305
    UNION ALL SELECT 160,329,991801,994905,6927,3305
    UNION ALL SELECT 160,534,1042635,996015,13669,3305
    UNION ALL SELECT 160,535,1035740,998154,14306,3282
    UNION ALL SELECT 160,333,1026736,996023,13992,1326
    UNION ALL SELECT 160,536,1013510,1022448,7832,2001
    UNION ALL SELECT 160,537,1012318,1019642,11864,1499
    UNION ALL SELECT 160,334,1014450,1013971,17869,1326
) captured ON p.ZoneId=captured.zone AND p.Entry=captured.quest
SET p.GoldChestWorldX=captured.x,p.GoldChestWorldY=captured.y,p.GoldChestWorldZ=captured.z,p.GoldChestWorldO=captured.heading,
    p.CompletionResetSeconds=IF(p.Entry IN (333,334),120,180);

-- Redeye Nightmare is a normal Gunbad public quest. INSTANCE_GUNBAD_PART1
-- 220711 and 245478 give 50 undead, then 720 seconds for Arathremia.
-- Deathshadow Nightmare death 230697 credits the same row at 230703.
UPDATE pquest_objectives SET StageId=1,ClientObjectiveId=870,Count=50,Time=0,NoStageTimer=1,
    Objective='Deathshadow Destroyed',ObjectId5='15626',Description='Reduce the Mourkain numbers!'
WHERE Entry=181 AND Guid=781;
UPDATE pquest_objectives SET StageId=2,ClientObjectiveId=871,Time=720,NoStageTimer=0,
    Description='Arathremia, the first and favored victim of Solithex returns to serenade more souls for his army.'
WHERE Entry=181 AND Guid=782;
-- Arathremia entering the encounter at frame 245477 (zone 60, client atlas 1,9).
UPDATE pquest_spawns SET WorldX=853233,WorldY=856008,WorldZ=20260,WorldO=3470,Level=30
WHERE ZoneId=60 AND Objective=782 AND Entry=41620;
COMMIT;

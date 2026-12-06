-- Official INSTANCE_GUNBAD_PART1: F_OBJECTIVE_INFO frames 7470/16448, 31747/37593,
-- 117644/131942, 136114/144096, 152460/163027/164915 and 186992/200312.
USE war_world;
SET @add_index = IF(EXISTS (SELECT 1 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE()
    AND TABLE_NAME='pquest_objectives' AND COLUMN_NAME='TrackerIndex'), 'SELECT 1',
    'ALTER TABLE pquest_objectives ADD COLUMN TrackerIndex TINYINT UNSIGNED NOT NULL DEFAULT 0');
PREPARE stmt FROM @add_index;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;
START TRANSACTION;
UPDATE pquest_objectives SET
    StageId=CASE StageName WHEN 'Stage I' THEN 1 WHEN 'Stage II' THEN 2 WHEN 'Stage III' THEN 3 END,
    Time=IF(StageName='Stage I',0,600), NoStageTimer=IF(StageName='Stage I',1,0),
    ClientObjectiveId=CASE Entry
        WHEN 507 THEN IF(StageName='Stage I',4319,4321)
        WHEN 508 THEN IF(StageName='Stage I',4323,4325)
        WHEN 510 THEN IF(StageName='Stage I',4327,4329)
        WHEN 512 THEN IF(StageName='Stage I',4335,4337)
        WHEN 513 THEN IF(StageName='Stage I',4339,4341)
        WHEN 515 THEN CASE StageName WHEN 'Stage I' THEN 4347 WHEN 'Stage II' THEN 4349 ELSE 4354 END END,
    TrackerIndex=CASE Guid WHEN 2283 THEN 1 WHEN 2286 THEN 1 WHEN 2287 THEN 2 WHEN 2288 THEN 3
        WHEN 2298 THEN 1 WHEN 2305 THEN 1 ELSE 0 END
WHERE Entry IN (507,508,510,512,513,515) AND Type<>0 AND StageName IN ('Stage I','Stage II','Stage III');
UPDATE pquest_objectives SET Objective=CASE Guid
    WHEN 2283 THEN 'Kill Redeye Snotlings' WHEN 2284 THEN 'Kill Redeye Villagers'
    WHEN 2286 THEN 'Kill Blightbreath War Trolls' WHEN 2287 THEN 'Kill Dreadmane Howlas'
    WHEN 2288 THEN 'Kill Redeye Wranglas' WHEN 2289 THEN 'Kill Stonemaw War Trolls'
    WHEN 2291 THEN 'Redeye Stompin'' Giants' WHEN 2296 THEN 'Squigs'
    WHEN 2298 THEN 'Oozespawn Nurglings' WHEN 2299 THEN 'Oozespawn Plaguebearers'
    WHEN 2305 THEN 'Redeye Mixas' WHEN 2306 THEN 'Deathshadow Undead' END
WHERE Entry IN (507,508,510,512,513,515) AND Guid IN (2283,2284,2286,2287,2288,2289,2291,2296,2298,2299,2305,2306);
-- Haruspex 154223, Arbalest 154727, Warrior 155083 and Bone Giant 158288/158434.
-- Each death is followed seven frames later by F_OBJECTIVE_UPDATE index zero.
UPDATE pquest_objectives SET ObjectId2='36600',ObjectId3='36605',ObjectId4='36617'
WHERE Entry=515 AND Guid=2306 AND ObjectId='36596';
-- The two credited giants were created in frames 147605 and 137623.
INSERT INTO pquest_spawns (pquest_spawns_ID,Entry,ZoneId,WorldX,WorldY,WorldZ,WorldO,Objective,Type,Level)
SELECT 'gunbad-mixas-147605',36617,60,844025,860426,25654,1129,2306,1,24 WHERE NOT EXISTS
    (SELECT 1 FROM pquest_spawns WHERE pquest_spawns_ID='gunbad-mixas-147605');
INSERT INTO pquest_spawns (pquest_spawns_ID,Entry,ZoneId,WorldX,WorldY,WorldZ,WorldO,Objective,Type,Level)
SELECT 'gunbad-mixas-137623',36617,60,843086,861538,25552,1136,2306,1,24 WHERE NOT EXISTS
    (SELECT 1 FROM pquest_spawns WHERE pquest_spawns_ID='gunbad-mixas-137623');
-- Tracker descriptions from frames 152460, 163027 and 164915.
UPDATE pquest_objectives SET Description=CASE StageName
    WHEN 'Stage I' THEN 'A massive cauldron bubbles and boils as the Night Goblins conduct unknown experiments. Powerful beings are resurrected by the mysterious arts and amass in force. Kill the undead and stop the Mixas!'
    WHEN 'Stage II' THEN 'Shaman Verboom has arrived to restore the stability of the unstable concoction brewing within the cauldron. He must be stopped in order to prevent the Night Goblins from awakening more of the Undead.'
    WHEN 'Stage III' THEN 'The mysterious brew spilled over and seeped into the ground. An uncontrollable, ancient spirit has arisen from the depths of Mount Gunbad. It emanates incredible power as its consciousness returns. It must be destroyed!' END
WHERE Entry=515 AND Type<>0 AND StageName IN ('Stage I','Stage II','Stage III');
-- F_CREATE_MONSTER frames 163026 and 164914. Zone 60 client atlas shift (1,9).
UPDATE pquest_spawns SET WorldX=845742,WorldY=862938,WorldZ=26364,WorldO=1479,Level=24
WHERE Objective=2307 AND Entry=37966 AND ZoneId=60;
UPDATE pquest_spawns SET WorldX=843439,WorldY=861146,WorldZ=25706,WorldO=1319,Level=25
WHERE Objective=2309 AND Entry=37964 AND ZoneId=60;
COMMIT;

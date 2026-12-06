-- bastion_stairs.txt.gz, F_OBJECTIVE_INFO 9456,10462,11480,11848,12292,15052.
-- F_CREATE_MONSTER frame numbers are retained in the spawn keys below.
USE war_world;
START TRANSACTION;

UPDATE pquest_objectives SET StageTitle='Stage I', StageId=1, Objective='Bloodherd Beastmen',
    ObjectId2='2000673', ClientObjectiveId=1727, NoStageTimer=1
WHERE Entry=329 AND Guid=2280;
INSERT INTO pquest_objectives (Entry,StageName,StageTitle,StageId,Type,Objective,Count,Description,ObjectId,Time,NoStageTimer,NoRespawn)
SELECT 329,'Stage I','Stage I',1,12,'Complete Arena Challenges',3,Description,'501',0,1,0
FROM pquest_objectives WHERE Entry=329 AND Guid=2280
AND NOT EXISTS (SELECT 1 FROM pquest_objectives WHERE Entry=329 AND Objective='Complete Arena Challenges');
UPDATE pquest_objectives SET StageId=2,Objective='Ragekeepers Slain',Time=900,ClientObjectiveId=1729 WHERE Entry=329 AND Guid=2281;
UPDATE pquest_objectives SET StageId=3,Time=600,ClientObjectiveId=1731 WHERE Entry=329 AND Guid=2282;

UPDATE pquest_objectives SET Entry=501,StageId=1,Objective='Bloodgor Champions',Count=10,
    NoStageTimer=1,NoRespawn=1,ClientObjectiveId=3161 WHERE Guid=1518 AND Entry IN (329,501);
UPDATE pquest_objectives SET Entry=501,StageId=2,Objective='Khornegor Champions',ObjectId2='47389',
    NoStageTimer=1,NoRespawn=1,ClientObjectiveId=3163 WHERE Guid=1520 AND Entry IN (329,501);
UPDATE pquest_objectives SET Entry=501,StageId=3,NoStageTimer=1,NoRespawn=1,
    ClientObjectiveId=3165 WHERE Guid=1521 AND Entry IN (329,501);

-- The legacy extra targets were not additional objectives in the two retail clears.
UPDATE pquest_objectives SET Type=0 WHERE Entry=329 AND Guid IN (100042,100043);
UPDATE pquest_objectives SET Description=RTRIM(Description)
WHERE Entry IN (329,501) AND Type<>0;
UPDATE pquest_spawns SET Type=0 WHERE ZoneId=160 AND Objective IN (1518,1520,1521)
    AND Type=1 AND pquest_spawns_ID NOT LIKE 'retail-501-%';

INSERT INTO pquest_spawns (pquest_spawns_ID,Entry,ZoneId,WorldX,WorldY,WorldZ,WorldO,Objective,Type,Level)
VALUES
('retail-501-10432',2000682,160,992208,993060,6926,654,1518,1,34),
('retail-501-10435',2000682,160,992745,995344,6926,1242,1518,1,34),
('retail-501-10438',2000682,160,991369,992931,6926,466,1518,1,34),
('retail-501-10441',2000682,160,990278,993808,6926,205,1518,1,34),
('retail-501-10444',2000682,160,990542,995505,6978,1786,1518,1,34),
('retail-501-10447',2000682,160,992379,995517,6926,1315,1518,1,34),
('retail-501-10450',2000682,160,990662,993531,6926,379,1518,1,34),
('retail-501-10453',2000682,160,991369,995740,6926,1544,1518,1,34),
('retail-501-10456',2000682,160,992611,993479,6926,793,1518,1,34),
('retail-501-10459',2000682,160,991004,993241,6926,434,1518,1,34),
('retail-501-11463',2000683,160,990407,995774,7174,2548,1520,1,34),
('retail-501-11466',2000683,160,990250,995712,7200,2548,1520,1,34),
('retail-501-11469',2000683,160,990354,995814,7200,2548,1520,1,34),
('retail-501-11472',2000683,160,990294,995662,7174,2548,1520,1,34),
('retail-501-11477',47389,160,990384,995686,7142,2571,1520,1,34),
('retail-501-11846',2000684,160,990520,992908,7000,3561,1521,1,34)
ON DUPLICATE KEY UPDATE pquest_spawns_ID=VALUES(pquest_spawns_ID);
COMMIT;

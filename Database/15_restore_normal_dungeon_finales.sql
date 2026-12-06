-- INSTANCE_GUNBAD_PART1.txt.gz: 36077,38968,53171,54269,54335-54336,
-- 59671-59673,64502-64520. Zone 60 uses client atlas (1,9).
USE war_world;
START TRANSACTION;
UPDATE gameobject_protos SET IsAttackable=1 WHERE Entry=100515 AND DisplayID=166;
UPDATE pquest_objectives SET Count=15,ClientObjectiveId=4343,StageId=1 WHERE Entry=514 AND Guid=2301;
UPDATE pquest_objectives SET Count=30,StageId=1 WHERE Entry=514 AND Guid=2302;
UPDATE pquest_objectives SET StageId=2,Time=1200,ClientObjectiveId=4345 WHERE Entry=514 AND Guid=2303;
UPDATE pquest_objectives SET Type=0,StageName='Inactive effigy trigger' WHERE Entry=514 AND Guid=2304;
UPDATE pquest_objectives SET StageName='Stage III',StageId=3,Time=600,ClientObjectiveId=4358
WHERE Entry=514 AND Guid=2311;
UPDATE pquest_spawns SET WorldX=862681, WorldY=863468, WorldZ=26956, WorldO=1740, Level=27
WHERE ZoneId=60 AND Objective=2311 AND Entry=38623;
-- The effigy is visible before Stage I and after completion. It is scenery.
INSERT INTO gameobject_spawns (Entry,ZoneId,WorldX,WorldY,WorldZ,WorldO,DisplayID,Unks,Unk3,AllowVfxUpdate)
SELECT 100516,60,862681,863468,26957,1752,148,'7680 0 17160 32 6 20063',100,0
WHERE NOT EXISTS (SELECT 1 FROM gameobject_spawns WHERE ZoneId=60 AND Entry=100516
AND WorldX=862681 AND WorldY=863468);

-- Shadowweb: frame 201097 names ten Blackfang Widows. Ten widow deaths
-- credit objective 4331; 216496 announces the two bosses for 600 seconds.
UPDATE pquest_objectives SET Objective='Blackfang Widows',Count=10,ObjectId2=NULL,ObjectId3=NULL,
    ClientObjectiveId=4331 WHERE Entry=511 AND Guid=2293 AND ObjectId='15099';
UPDATE pquest_objectives SET Time=600,ClientObjectiveId=4333 WHERE Entry=511 AND Guid IN (2294,2295);

-- Remaining opening kill totals from INSTANCE_GUNBAD_PART1 frames 7470
-- (Squig Crazy), 31747 (Taint), 117644 (Wrangla), 136114 (Kizzig), 152460 (Mixas).
UPDATE pquest_objectives SET Count=CASE Guid
    WHEN 2296 THEN 18 WHEN 2299 THEN 6 WHEN 2298 THEN 24
    WHEN 2289 THEN 8 WHEN 2286 THEN 8 WHEN 2287 THEN 8 WHEN 2288 THEN 3
    WHEN 2284 THEN 20 WHEN 2283 THEN 10 WHEN 2306 THEN 23 WHEN 2305 THEN 3 END
WHERE (Entry=512 AND Guid=2296) OR (Entry=513 AND Guid IN (2299,2298))
    OR (Entry=508 AND Guid IN (2289,2286,2287,2288))
    OR (Entry=507 AND Guid IN (2284,2283)) OR (Entry=515 AND Guid IN (2306,2305));

-- BASTION STAIR - RIGHT WING DOR LVL 40 RR 100 PQ PATH OF FURY:
-- 24660 completes IV, 24710/24712 spawn the pair, 24713 announces VI,
-- 25882 completes the quest. Zone 160 uses client atlas (1,25).
UPDATE pquest_objectives SET Type=0 WHERE Entry=333 AND Guid IN (1548,1549);
UPDATE pquest_spawns SET Objective=1550,WorldX=1026950,WorldY=998217,WorldZ=13992,WorldO=2048,Level=35
WHERE ZoneId=160 AND Objective IN (1548,1550) AND Entry=49164;
UPDATE pquest_spawns SET Objective=1551,WorldX=1027112,WorldY=998263,WorldZ=13992,WorldO=2048,Level=35
WHERE ZoneId=160 AND Objective IN (1549,1551) AND Entry=8530;
UPDATE pquest_objectives SET Time=600,ClientObjectiveId=1743 WHERE Entry=333 AND Guid IN (1550,1551);
UPDATE pquest_objectives SET Objective='Juggernaut of Khorne' WHERE Entry=333 AND Guid=1551;
-- Explicit stage groups prevent mixed GUID ranges from reordering this encounter.
UPDATE pquest_objectives SET StageId=CASE StageName WHEN 'Stage I' THEN 1 WHEN 'Stage II' THEN 2
    WHEN 'Stage III' THEN 3 WHEN 'Stage IV' THEN 4 WHEN 'Stage VI' THEN 6 END
WHERE Entry=333 AND Type<>0 AND StageName IN ('Stage I','Stage II','Stage III','Stage IV','Stage VI');
COMMIT;

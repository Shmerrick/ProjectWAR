USE war_world;
START TRANSACTION;

-- Skull Lord Var'Ithrok (Boss), zone initialization frame 117, atlas shift (1,1).
-- Five Doomgor and three Champion OIDs at 490/492/494/611/613 and 1019/1021/1023.
-- Position 494 is a moving Doomgor's first observed location, not a patrol route.
UPDATE instance_creature_spawns s
JOIN zone_infos z ON z.ZoneId=s.ZoneID
JOIN (
    SELECT '1660001' AS id, 2000695 AS proto, 29765 AS pinX, 29917 AS pinY
    UNION ALL SELECT '1660002',2000695,29397,29919
    UNION ALL SELECT '1660003',2000695,29598,28513
    UNION ALL SELECT '1660004',2000695,33294,28349
    UNION ALL SELECT '1660005',2000695,32210,28346
    UNION ALL SELECT '1660006',2000696,32025,21511
    UNION ALL SELECT '1660007',2000696,33563,21485
    UNION ALL SELECT '1660008',2000696,32770,21489
) capture ON capture.id=s.instance_spawns_ID AND capture.proto=s.Entry
SET s.WorldX=(z.OffX << 12) + capture.pinX, s.WorldY=(z.OffY << 12) + capture.pinY
WHERE s.ZoneID=166 AND (s.WorldX <> (z.OffX << 12) + capture.pinX
    OR s.WorldY <> (z.OffY << 12) + capture.pinY);

-- This ordinary spawn duplicates the instance-owned Doomgor from frame 490.
UPDATE creature_spawns SET Enabled=0
WHERE Guid=1081730 AND Entry=2000695 AND ZoneId=166 AND WorldX=37957 AND WorldY=38109 AND Enabled=1;
COMMIT;

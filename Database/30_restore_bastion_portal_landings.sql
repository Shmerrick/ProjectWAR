USE war_world;

-- Exit 168030760 and existing jump 3439368447 share the captured Chaos Wastes
-- landing. Entry identifies a portal. Keep the coordinate lookup index nonunique.
SET @ddl = IF(EXISTS (SELECT 1 FROM information_schema.statistics
    WHERE table_schema=DATABASE() AND table_name='zone_jumps' AND index_name='idx_name' AND non_unique=0),
    'ALTER TABLE zone_jumps DROP INDEX idx_name, ADD INDEX idx_name (WorldX,WorldY,ZoneId)', 'SELECT 1');
PREPARE stmt FROM @ddl;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

-- bastion_stairs.txt.gz S_PLAYER_INITTED frames 16866, 18276, 47377,
-- 49052, 71533, 72934, 73825 and 77046. Pins exclude the client atlas shifts.
-- BASTION STAIR - LEFT WING DOK LVL 40 RR 100 ZONE AT ENTRANCE AND PQ RISE
-- OF CARNAGE: frame 1197 enters the Stair; 358 returns to Chaos Wastes.
UPDATE zone_jumps j
JOIN zone_infos z ON j.ZoneID=z.ZoneId
JOIN (
    SELECT 167782184 AS id, 163 AS zone, 15933 AS pinX, 5469 AS pinY, 8886 AS pinZ, 2048 AS heading
    UNION ALL SELECT 170923752, 160, 15958, 6211, 8347, 0
    UNION ALL SELECT 167782248, 164, 37765, 15995, 14618, 4073
    UNION ALL SELECT 171972648, 160, 37774, 15539, 14598, 2002
    UNION ALL SELECT 167782376, 165, 29330, 19934, 9205, 2048
    UNION ALL SELECT 173020904, 160, 30194, 31116, 17849, 2059
    UNION ALL SELECT 167772268, 166, 29159, 31395, 19246, 2104
    UNION ALL SELECT 174063726, 160, 32785, 48376, 5858, 0
    UNION ALL SELECT 108003624, 160, 32751, 50978, 4984, 2048
    UNION ALL SELECT 168030760, 103, 64070, 63724, 16240, 773
) capture ON j.Entry=capture.id AND j.ZoneID=capture.zone
SET j.WorldX=(z.OffX << 12) + capture.pinX, j.WorldY=(z.OffY << 12) + capture.pinY,
    j.WorldZ=capture.pinZ, j.WorldO=capture.heading;

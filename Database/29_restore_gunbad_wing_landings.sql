USE war_world;

-- Local pins obtained by subtracting the S_PLAYER_INITTED atlas shifts.
-- INSTANCE_GUNBAD_PART1 arrivals 65880, 71467, 168313, 278931 and 286846.
-- sniff_h22m41 corroborates the three entries and Barracks return at 61500,
-- 8931, 35595 and 39127. Its zone 65 returns are 92071 and 93818.
UPDATE zone_jumps j
JOIN zone_infos z ON j.ZoneID=z.ZoneId
JOIN (
    SELECT 62915688 AS id, 63 AS zone, 43952 AS pinX, 45440 AS pinY, 26978 AS pinZ, 3709 AS heading
    UNION ALL SELECT 66061544, 60, 43613, 44858, 26958, 1786
    UNION ALL SELECT 62915752, 64, 26367, 43574, 26377, 3561
    UNION ALL SELECT 62915816, 66, 29979, 39755, 19170, 1695
    UNION ALL SELECT 69207272, 60, 30550, 40849, 19466, 3572
    UNION ALL SELECT 68158760, 60, 32849, 36203, 20365, 63
) capture ON j.Entry=capture.id AND j.ZoneID=capture.zone
SET j.WorldX=(z.OffX << 12) + capture.pinX, j.WorldY=(z.OffY << 12) + capture.pinY,
    j.WorldZ=capture.pinZ, j.WorldO=capture.heading;

USE war_world;

-- bastion_stairs.txt.gz F_CREATE_MONSTER: 17215, 47873, 71889, 74956.
-- Atlas shifts are from S_PLAYER_INITTED 16866, 47377, 71533 and 73825.
UPDATE instance_boss_spawns s
JOIN zone_infos z ON z.ZoneId=s.ZoneID
JOIN (
    SELECT 45084 AS proto, 163 AS zone, 15944 AS pinX, 1900 AS pinY, 9008 AS pinZ, 4073 AS heading
    UNION ALL SELECT 48112, 164, 37726, 19248, 14378, 2059
    UNION ALL SELECT 2000751, 165, 29317, 17688, 9438, 4084
    UNION ALL SELECT 64106, 166, 32856, 18278, 22008, 0
) capture ON s.Entry=capture.proto AND s.ZoneID=capture.zone AND s.InstanceID=capture.zone
SET s.WorldX=(z.OffX << 12) + capture.pinX, s.WorldY=(z.OffY << 12) + capture.pinY,
    s.WorldZ=capture.pinZ, s.WorldO=capture.heading;

-- The Slaurith boss recording, frame 641, independently matches bastion_stairs
-- frame 47873. The similarly named rank-40 actors at 1543/1888 use model 999.
UPDATE creature_protos SET MinScale=85, MaxScale=85 WHERE Entry=48112 AND Model1=1255;

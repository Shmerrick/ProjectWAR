USE war_world;
START TRANSACTION;

-- Named Thar'Ignan (Boss) recording: zone initialization 2443, create frames 2828-2851.
-- The 24 archived rows match the packets by OID, atlas X/Y, Z and heading.
-- Use the existing live prototype 45088 (model 1100, scale 50, level 33).
-- Keep the nine existing instance row IDs. The old link to boss 1 has no target
-- in instance_boss_spawns; Thar'lgnan is boss 160, and no recording links a
-- particular Bloodsnout to his lockout or identifies a shared spawn group.
UPDATE instance_creature_spawns s
JOIN creature_spawns_unresolved a ON s.Instance_spawns_ID=CAST(1630000+(a.Guid-1081553) AS BINARY)
JOIN zone_infos z ON z.ZoneId=a.ZoneId
SET s.WorldX=(z.OffX << 12)+a.WorldX-8192, s.WorldY=(z.OffY << 12)+a.WorldY-139264,
    s.WorldZ=a.WorldZ, s.WorldO=a.WorldO, s.ConnectedbossId=0, s.SpawnGroupID=NULL
WHERE a.Guid BETWEEN 1081553 AND 1081561 AND a.Entry=2000689 AND a.ZoneId=163
  AND s.ZoneID=163 AND s.Entry=45088
  AND (NOT (s.WorldX <=> (z.OffX << 12)+a.WorldX-8192)
       OR NOT (s.WorldY <=> (z.OffY << 12)+a.WorldY-139264)
       OR NOT (s.WorldZ <=> a.WorldZ) OR NOT (s.WorldO <=> a.WorldO)
       OR NOT (s.ConnectedbossId <=> 0) OR s.SpawnGroupID IS NOT NULL);

INSERT INTO instance_creature_spawns
    (Instance_spawns_ID, Entry, Realm, Level, Ward, Emote, ZoneID, ConnectedbossId, SpawnGroupID, WorldX, WorldY, WorldZ, WorldO)
SELECT CAST(1630000+(a.Guid-1081553) AS CHAR),45088,0,a.Level,0,a.Emote,163,0,NULL,
    (z.OffX << 12)+a.WorldX-8192,(z.OffY << 12)+a.WorldY-139264,a.WorldZ,a.WorldO
FROM creature_spawns_unresolved a JOIN zone_infos z ON z.ZoneId=a.ZoneId
WHERE a.Guid BETWEEN 1081553 AND 1081576 AND a.Entry=2000689 AND a.ZoneId=163
  AND NOT EXISTS (SELECT 1 FROM instance_creature_spawns s
                  WHERE s.Instance_spawns_ID=CAST(1630000+(a.Guid-1081553) AS BINARY));
COMMIT;

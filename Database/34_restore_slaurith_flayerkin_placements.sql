USE war_world;
START TRANSACTION;

-- Lord Slaurith (Boss): initialization 169 gives atlas shifts (1,17).
-- The existing rows contain the raw coordinates of creates 548-561 and 563-566.
UPDATE instance_creature_spawns s JOIN zone_infos z ON z.ZoneId=s.ZoneID
SET s.WorldX=(z.OffX << 12) + (s.WorldX - 8192),
    s.WorldY=(z.OffY << 12) + (s.WorldY - 139264)
WHERE s.ZoneID=164 AND s.Entry=2000697 AND s.instance_spawns_ID BETWEEN '1640001' AND '1640018'
  AND s.WorldX BETWEEN 44807 AND 47114 AND s.WorldY BETWEEN 156543 AND 158027;

-- Frame 562: separate object 0x2EB6, model 1108, scale 62, level 34.
INSERT INTO instance_creature_spawns
    (instance_spawns_ID, Entry, Realm, Level, Ward, Emote, ZoneID, ConnectedbossId, SpawnGroupID, WorldX, WorldY, WorldZ, WorldO)
SELECT '1640019',2000697,0,34,0,0,164,0,NULL,(z.OffX << 12)+37497,(z.OffY << 12)+18813,14402,2070
FROM zone_infos z WHERE z.ZoneId=164 AND NOT EXISTS
    (SELECT 1 FROM instance_creature_spawns WHERE instance_spawns_ID='1640019');
COMMIT;

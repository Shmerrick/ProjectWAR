USE war_world;

-- sniff_h22m41: F_ZONEJUMP 94848, F_SWITCH_REGION 94856, S_PLAYER_INITTED 94923.
-- Frames 91334 and 93351 give the same pins using a different client atlas slot.
UPDATE zone_jumps j
JOIN zone_infos z ON z.ZoneId=j.ZoneID
SET j.WorldX=(z.OffX << 12) + 0xA012 - 8192,
    j.WorldY=(z.OffY << 12) + 0x9ECE - 8192,
    j.WorldZ=0x4EC5, j.WorldO=0x07F4
WHERE j.Entry=62915880 AND j.ZoneID=65 AND j.Type=6;

USE war_world;

-- Named Lord Slaurith recording, F_CREATE_STATIC 1542, 1887 and 2194.
-- Byte 43 (0x2e) is the Pascal string length for the 46 bytes that follow.
UPDATE gameobject_protos
SET Name = 'Combat and Career USE: Ground Target invisible'
WHERE Entry = 23 AND DisplayID = 863
  AND BINARY Name = '.Combat and Career USE: Ground Target invisible';

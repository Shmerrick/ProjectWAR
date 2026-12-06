USE war_world;
-- INSTANCE_GUNBAD_PART1: F_CHARACTER_INFO 659 (type 3, career 0x0f).
-- Squig Crazy slot 0x44: award 31202, menu 306736, Excavator's Skinflayer.
-- Squig Nursery slot 0x46: award 65364, menu 322168, Excavator's Carcass-Guard.
-- Only the observed career is established. Zero chapter and tier with a named
-- quest restrict the row to that quest. ItemID and PQTier form the primary key.
INSERT INTO pquest_loot (ItemID, PQTier, Chapter, PQEntry, PQType, Bag, Career)
VALUES (653486, 0, 0, 512, 1, 2, 16384),
       (653414, 0, 0, 514, 1, 2, 16384)
ON DUPLICATE KEY UPDATE
    Chapter=VALUES(Chapter), PQEntry=VALUES(PQEntry), PQType=VALUES(PQType),
    Bag=VALUES(Bag), Career=VALUES(Career);

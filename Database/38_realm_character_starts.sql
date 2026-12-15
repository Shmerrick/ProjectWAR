USE war_world;

-- Mythic Game Update 1.3.2, New User Journey / Starting Area Relocation
-- (docs/patch-notes/1.3.2.md): all Order careers begin in Nordland and
-- all Destruction careers in Norsca. Use the existing Empire and Chaos
-- creation templates for the exact position, facing and initial bind.
UPDATE characterinfo AS career
JOIN characterinfo AS origin
  ON origin.Realm = career.Realm
 AND ((origin.Realm = 1 AND origin.CareerLine = 9 AND origin.ZoneId = 106)
   OR (origin.Realm = 2 AND origin.CareerLine = 13 AND origin.ZoneId = 100))
SET career.Region = origin.Region,
    career.ZoneId = origin.ZoneId,
    career.WorldX = origin.WorldX,
    career.WorldY = origin.WorldY,
    career.WorldZ = origin.WorldZ,
    career.WorldO = origin.WorldO,
    career.RallyPt = origin.RallyPt
WHERE career.CareerLine BETWEEN 1 AND 24
  AND career.CareerLine <> origin.CareerLine;

USE war_world;
START TRANSACTION;
-- INSTANCE_GUNBAD_PART1: 164910/164911 create the fires, 167262/167263 extinguish them.
-- sniff_h22m41: 7370/7371 and 8356/8357 independently record both placements and deaths.
-- Only the server needs a prototype key. The client receives display 1611 and the captured name.
INSERT INTO gameobject_protos (Name, DisplayID, IsAttackable, UnksString)
SELECT 'Brazier Fire',1611,0,'0' WHERE NOT EXISTS
    (SELECT 1 FROM gameobject_protos WHERE Name='Brazier Fire' AND DisplayID=1611);

-- Zone 60 atlas shift (1,9). The final two unknown words vary between recordings;
-- use the PART1 values with the rest of that packet's fields.
INSERT INTO pquest_spawns
    (pquest_spawns_ID,Entry,ZoneId,WorldX,WorldY,WorldZ,WorldO,Objective,Type,Unks,Unk3)
SELECT fires.id,proto.Entry,60,fires.x,fires.y,fires.z,fires.heading,2309,2,fires.unks,100
FROM (SELECT 'gunbad-mixas-brazier-1' id,843109 x,861687 y,26080 z,1410 heading,'7680 0 18163 0 30476 50139' unks
      UNION ALL SELECT 'gunbad-mixas-brazier-2',843686,860278,26171,1137,'7680 0 18163 256 30476 50139') fires
JOIN gameobject_protos proto ON proto.Name='Brazier Fire' AND proto.DisplayID=1611
WHERE NOT EXISTS (SELECT 1 FROM pquest_spawns s WHERE s.pquest_spawns_ID=fires.id);
COMMIT;

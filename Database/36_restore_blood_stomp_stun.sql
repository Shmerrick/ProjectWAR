USE war_world;
START TRANSACTION;

-- abilityexport.bin @1501992: component 5134 uses effect 3236 slot 1.
-- abilitycomponentexport.bin @2107386: crowd control for 4000 ms.
-- effectvfx.csv identifies slot 1 as Blood Stomp - Stunned.
-- Map to the server's existing stun handler on the recipient of InvokeBuff.
UPDATE buff_infos SET Duration=4 WHERE Entry=5092;
UPDATE mythic_src_buff_infos SET Duration=4 WHERE Entry=5092;

INSERT INTO buff_commands
    (Entry,Name,CommandID,CommandSequence,CommandName,PrimaryValue,SecondaryValue,InvokeOn,Target,BuffLine)
VALUES (5092,'Blood Stomp',0,0,'ApplyCC',16,1,5,'Host',1)
ON DUPLICATE KEY UPDATE CommandName=VALUES(CommandName), PrimaryValue=VALUES(PrimaryValue),
    SecondaryValue=VALUES(SecondaryValue), InvokeOn=VALUES(InvokeOn), Target=VALUES(Target), BuffLine=VALUES(BuffLine);
INSERT INTO mythic_src_buff_commands
    (Entry,Name,CommandID,CommandSequence,CommandName,PrimaryValue,SecondaryValue,InvokeOn,Target,BuffLine)
VALUES (5092,'Blood Stomp',0,0,'ApplyCC',16,1,5,'Host',1)
ON DUPLICATE KEY UPDATE CommandName=VALUES(CommandName), PrimaryValue=VALUES(PrimaryValue),
    SecondaryValue=VALUES(SecondaryValue), InvokeOn=VALUES(InvokeOn), Target=VALUES(Target), BuffLine=VALUES(BuffLine);
COMMIT;

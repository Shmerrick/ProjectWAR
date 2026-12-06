USE war_world;
-- sniff_h22m41.txt.gz: 76883 shows the untimed ten-widow opener. Frame
-- 24428 lists Velkyrrix first and Blaz second with a 600-second timer.
-- Their death credits are tracker rows 0 and 1 at 26373 and 26633.
UPDATE pquest_objectives
SET StageId=IF(Guid=2293,1,2), TrackerIndex=IF(Guid=2295,1,0),
    NoStageTimer=IF(Guid=2293,1,0), Description=RTRIM(Description),
    Objective=IF(Guid=2295,'Blaz da Tamin'' Masta',Objective)
WHERE Entry=511 AND Guid IN (2293,2294,2295);

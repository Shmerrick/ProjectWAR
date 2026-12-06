USE war_world;
-- A transition message belongs to the first tracker row of the incoming stage.
SET @ddl = IF(EXISTS (SELECT 1 FROM information_schema.COLUMNS
    WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='pquest_objectives' AND COLUMN_NAME='AdvanceMessage'),
    'SELECT 1', 'ALTER TABLE pquest_objectives ADD COLUMN AdvanceMessage VARCHAR(255) NOT NULL DEFAULT ''''');
PREPARE stmt FROM @ddl;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

-- INSTANCE_GUNBAD_PART1.txt.gz F_LOCALIZED_STRING 163023 (Verboom) and 164909 (Herald).
UPDATE pquest_objectives SET AdvanceMessage=CASE Guid
    WHEN 2307 THEN 'Shaman Verboom emerges from the Alchemy Lab to restore the balance of the unstable concoction brewing within the cauldron.'
    WHEN 2309 THEN 'The walls of the cavern shake as an ancient entity is awakened by the mysterious magics unleashed from the cauldron.'
END WHERE Entry=515 AND TrackerIndex=0 AND (Guid,StageId) IN ((2307,2),(2309,3));

USE war_world;
SET @ddl = IF(EXISTS (SELECT 1 FROM information_schema.COLUMNS
    WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='pquest_objectives' AND COLUMN_NAME='CompletionMessage'),
    'SELECT 1', 'ALTER TABLE pquest_objectives ADD COLUMN CompletionMessage VARCHAR(255) NOT NULL DEFAULT ''''');
PREPARE stmt FROM @ddl;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

-- INSTANCE_GUNBAD_PART1 frame 164492 and sniff_h22m41 frame 7234 carry identical text.
UPDATE pquest_objectives
SET CompletionMessage='As the Shaman Verboom falls to the ground lifeless, the mysterious brew boils over and large amounts of it seep into the ground.'
WHERE Guid=2307 AND Entry=515 AND StageId=2 AND ObjectId='37966';

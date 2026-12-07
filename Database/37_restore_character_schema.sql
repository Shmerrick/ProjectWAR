USE war_characters;

-- Match the configured Release schema and Common/Database/Character mappings.
-- CharacterHandlers sets FirstConnect explicitly on creation. Keep existing flags.
SET @ddl = IF(EXISTS (SELECT 1 FROM information_schema.COLUMNS
    WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='characters' AND COLUMN_NAME='FirstConnect'),
    'DO 0','ALTER TABLE characters ADD COLUMN FirstConnect TINYINT UNSIGNED NOT NULL');
PREPARE stmt FROM @ddl;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

CREATE TABLE IF NOT EXISTS bot_gear_overrides (
    CharacterId INT UNSIGNED NOT NULL,
    SlotId SMALLINT UNSIGNED NOT NULL,
    ItemEntry INT UNSIGNED NOT NULL,
    PRIMARY KEY (CharacterId,SlotId)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS bot_template_profiles (
    CharacterId INT UNSIGNED NOT NULL,
    VariantIndex TINYINT UNSIGNED NOT NULL,
    PRIMARY KEY (CharacterId)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS characters_action_counters (
    CharacterId INT UNSIGNED NOT NULL,
    AcId SMALLINT UNSIGNED NOT NULL,
    Count INT UNSIGNED DEFAULT NULL,
    PRIMARY KEY (CharacterId,AcId)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS characters_tome_tactics (
    CharacterId INT UNSIGNED NOT NULL,
    TacticEntry SMALLINT UNSIGNED NOT NULL,
    PRIMARY KEY (CharacterId,TacticEntry)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

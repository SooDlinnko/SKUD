DROP PROCEDURE IF EXISTS migrate_event_details;
DELIMITER //
CREATE PROCEDURE migrate_event_details()
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = DATABASE() AND table_name = 'access_marks' AND column_name = 'source_code'
    ) THEN
        ALTER TABLE access_marks
            ADD source_code VARCHAR(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin NOT NULL DEFAULT '',
            ADD point_code VARCHAR(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin NULL,
            ADD direction ENUM('in', 'out', 'unknown') NOT NULL DEFAULT 'unknown',
            ADD event_type ENUM('passage', 'denied', 'access_granted', 'other', 'unknown') NOT NULL DEFAULT 'unknown',
            DROP PRIMARY KEY,
            ADD PRIMARY KEY (source_code, event_id);
    END IF;
END//
DELIMITER ;
CALL migrate_event_details();
DROP PROCEDURE migrate_event_details;

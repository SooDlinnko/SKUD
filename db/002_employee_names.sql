DROP PROCEDURE IF EXISTS migrate_employee_names;
DELIMITER //
CREATE PROCEDURE migrate_employee_names()
BEGIN
    IF EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = DATABASE() AND table_name = 'access_marks' AND column_name = 'full_name'
    ) THEN
        IF EXISTS (
            SELECT 1
            FROM access_marks
            WHERE NOT REGEXP_LIKE(TRIM(full_name), '^[^[:space:]]+ [^[:space:]]+( [^[:space:]]+)?$')
        ) OR EXISTS (
            SELECT employee_id FROM access_marks GROUP BY employee_id
            HAVING COUNT(DISTINCT BINARY TRIM(full_name)) > 1
        ) OR EXISTS (
            SELECT id FROM employees e
            WHERE NOT EXISTS (SELECT 1 FROM access_marks m WHERE m.employee_id = e.id)
        ) THEN
            SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Resolve ambiguous or missing legacy employee names before migration.';
        END IF;

        IF NOT EXISTS (
            SELECT 1 FROM information_schema.columns
            WHERE table_schema = DATABASE() AND table_name = 'employees' AND column_name = 'last_name'
        ) THEN
            ALTER TABLE employees
                ADD last_name VARCHAR(255) CHARACTER SET utf8mb4 NULL,
                ADD first_name VARCHAR(255) CHARACTER SET utf8mb4 NULL,
                ADD patronymic VARCHAR(255) CHARACTER SET utf8mb4 NULL;
        END IF;

        UPDATE employees e
        JOIN (
            SELECT employee_id, MIN(TRIM(full_name)) AS name FROM access_marks GROUP BY employee_id
        ) legacy ON legacy.employee_id = e.id
        SET e.last_name = SUBSTRING_INDEX(legacy.name, ' ', 1),
            e.first_name = SUBSTRING_INDEX(SUBSTRING_INDEX(legacy.name, ' ', 2), ' ', -1),
            e.patronymic = CASE WHEN LENGTH(legacy.name) - LENGTH(REPLACE(legacy.name, ' ', '')) = 2
                THEN SUBSTRING_INDEX(legacy.name, ' ', -1) ELSE NULL END;

        ALTER TABLE employees
            MODIFY last_name VARCHAR(255) CHARACTER SET utf8mb4 NOT NULL,
            MODIFY first_name VARCHAR(255) CHARACTER SET utf8mb4 NOT NULL;
        ALTER TABLE access_marks DROP COLUMN full_name;
    END IF;
END//
DELIMITER ;
CALL migrate_employee_names();
DROP PROCEDURE migrate_employee_names;

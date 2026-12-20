CREATE TABLE IF NOT EXISTS employees (
    id BIGINT PRIMARY KEY
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS access_marks (
    event_id BIGINT PRIMARY KEY,
    employee_id BIGINT NOT NULL,
    full_name VARCHAR(255) NOT NULL,
    occurred_utc DATETIME NOT NULL,
    FOREIGN KEY (employee_id) REFERENCES employees(id),
    INDEX ix_access_marks_time (occurred_utc)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

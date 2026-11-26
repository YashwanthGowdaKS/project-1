CREATE DATABASE time_management_db;
USE time_management_db;
SELECT * FROM users;
CREATE TABLE Users (
	user_id int auto_increment PRIMARY KEY,
    full_name varchar(100) NOT NULL,
    email VARCHAR(100) unique NOT NULL,
    password_hash VARCHAR(255) NOT NULL,
    role ENUM('Admin', 'Employee') default 'Employee'
    );
INSERT INTO users (full_name, email, password_hash)
VALUES('John doe', 'john@example.com', 'john@123');
INSERT INTO users (full_name, email, password_hash)
VALUES('Rahul', 'rashul@example.com', 'rahul@123');
INSERT INTO Users (full_name, email, password_hash, role)
VALUES
('Arun Kumar', 'arun@example.com', 'arun@123', 'Employee'),
('Priya Sharma', 'priya@example.com', 'priya@123', 'Employee'),
('Kiran Raj', 'kiran@example.com', 'kiran@123', 'Employee'),
('venu', 'venu@example.com', 'venu@123', 'Employee');



SELECT * FROM Users;

CREATE TABLE Tasks(
	task_id INT auto_increment PRIMARY KEY,
    task_name VARCHAR(150) NOT NULL,
    status enum('Completed', 'In Progress', 'Pending')
    );
    
    

INSERT INTO Tasks(task_name, status)
VALUES ('Web development', 'In Progress'), ('API developent', 'Completed'), ('Database Management', 'Completed'),
('Testing', 'Pending');


SELECT * FROM users;

CREATE TABLE Time_logs(
	log_id INT AUTO_INCREMENT PRIMARY KEY,
    user_id INT NOT NULL,
    task_id INT NOT NULL,
    log_date DATE NOT NULL,
    hours_worked DECIMAL(5,2) NOT NULL,
    notes VARCHAR(255), foreign key (user_id) references users(user_id), 
    foreign key (task_id) REFERENCES Tasks(task_id)
);
SELECT * FROM Users;
 USE time_management_db;
 USE time_management_db;

ALTER TABLE Users
MODIFY COLUMN role
ENUM('Admin', 'Manager1', 'Manager2', 'Employee')
DEFAULT 'Employee';

ALTER TABLE Users
ADD COLUMN department_id INT NULL,
ADD COLUMN manager_id INT NULL,
ADD COLUMN is_active BOOLEAN DEFAULT TRUE,
ADD COLUMN created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP;

ALTER TABLE Users
ADD CONSTRAINT fk_user_department
FOREIGN KEY (department_id)
REFERENCES Departments(department_id);

USE time_management_db;

CREATE TABLE Departments (
    department_id INT AUTO_INCREMENT PRIMARY KEY,
    department_name VARCHAR(100) NOT NULL UNIQUE,
    description VARCHAR(255),
    is_active BOOLEAN DEFAULT TRUE
) ENGINE=InnoDB;

INSERT INTO Departments (department_name, description)
VALUES
('IT', 'Information Technology'),
('HR', 'Human Resources'),
('Finance', 'Finance Department'),
('Development', 'Software Development'),
('Testing', 'Software Testing');

ALTER TABLE Users
ADD CONSTRAINT fk_user_department
FOREIGN KEY (department_id)
REFERENCES Departments(department_id);

ALTER TABLE Users
ADD CONSTRAINT fk_user_manager
FOREIGN KEY (manager_id)
REFERENCES Users(user_id);

ALTER TABLE Time_logs
ADD COLUMN status ENUM('Pending', 'Approved', 'Rejected')
DEFAULT 'Pending',
ADD COLUMN approved_by INT NULL,
ADD COLUMN approved_at DATETIME NULL;

ALTER TABLE Time_logs
ADD CONSTRAINT fk_timelog_approver
FOREIGN KEY (approved_by)
REFERENCES Users(user_id);

CREATE TABLE Task_Assignments (
    assignment_id INT AUTO_INCREMENT PRIMARY KEY,
    user_id INT NOT NULL,
    task_id INT NOT NULL,
    assigned_date DATE NOT NULL,
    due_date DATE NULL,

    FOREIGN KEY (user_id) REFERENCES Users(user_id),
    FOREIGN KEY (task_id) REFERENCES Tasks(task_id),

    UNIQUE (user_id, task_id)
);

CREATE TABLE Attendance (
    attendance_id INT AUTO_INCREMENT PRIMARY KEY,
    user_id INT NOT NULL,
    attendance_date DATE NOT NULL,
    check_in TIME,
    check_out TIME,
    status ENUM('Present', 'Absent', 'Half Day')
    DEFAULT 'Present',

    FOREIGN KEY (user_id) REFERENCES Users(user_id),
    UNIQUE (user_id, attendance_date)
);
CREATE TABLE Notifications (
    notification_id INT AUTO_INCREMENT PRIMARY KEY,
    user_id INT NOT NULL,
    message VARCHAR(255) NOT NULL,
    notification_type VARCHAR(50),
    is_read BOOLEAN DEFAULT FALSE,
    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,

    FOREIGN KEY (user_id) REFERENCES Users(user_id)
);

USE time_management_db;


SELECT
    tl.log_id,
    u.full_name,
    u.email,
    tl.log_date,
    t.task_name,
    tl.hours_worked,
    tl.status
FROM time_logs AS tl
INNER JOIN users AS u
    ON tl.user_id = u.user_id
INNER JOIN tasks AS t
    ON tl.task_id = t.task_id;
SELECT user, authentication_string

USE time_management_db;

DELIMITER $$

CREATE TRIGGER limit_manager_employees
BEFORE UPDATE ON Users
FOR EACH ROW
BEGIN
    DECLARE employee_count INT DEFAULT 0;

    IF NEW.role = 'Employee'
       AND NEW.manager_id IS NOT NULL
       AND (
           OLD.manager_id IS NULL
           OR OLD.manager_id <> NEW.manager_id
       )
    THEN

        SELECT COUNT(*)
        INTO employee_count
        FROM Users
        WHERE manager_id = NEW.manager_id
          AND role = 'Employee';

        IF employee_count >= 5 THEN
            SIGNAL SQLSTATE '45000'
            SET MESSAGE_TEXT =
            'A manager cannot have more than 5 employees';
        END IF;

    END IF;
END$$

DELIMITER ;

SELECT
    user_id,
    full_name,
    email,
    role
FROM Users
WHERE role IN ('Manager1', 'Manager2');


USE time_management_db;
SELECT * FROM Users;
INSERT INTO Users
    (full_name, email, password_hash, role, is_active)
VALUES
    ('Manager 1', 'manager1@example.com', 'Manager1@123', 'Manager1', TRUE),
    ('Manager 2', 'manager2@example.com', 'Manager2@123', 'Manager2', TRUE);
USE time_management_db;

-- Manager 1: first three employees
UPDATE Users
SET manager_id = (
    SELECT user_id
    FROM (
        SELECT user_id
        FROM Users
        WHERE email = 'manager1@example.com'
          AND role = 'Manager1'
    ) AS m1
)
WHERE user_id IN (1, 2, 3)
  AND role = 'Employee';

-- Manager 2: last three employees
UPDATE Users
SET manager_id = (
    SELECT user_id
    FROM (
        SELECT user_id
        FROM Users
        WHERE email = 'manager2@example.com'
          AND role = 'Manager2'
    ) AS m2
)
WHERE user_id IN (4, 5, 6)
  AND role = 'Employee';
  SELECT
    e.user_id,
    e.full_name AS employee_name,
    e.email,
    m.full_name AS manager_name,
    m.role AS manager_role
FROM Users e
INNER JOIN Users m
    ON e.manager_id = m.user_id
WHERE e.role = 'Employee'
ORDER BY m.user_id, e.user_id;

--Admin acoount
INSERT INTO Users
    (full_name, email, password_hash, role, is_active)
VALUES
    ('System Admin', 'admin@example.com', 'Admin@123', 'Admin', TRUE);
    
--- admin accesing all employee as well as all managers account
SELECT user_id, full_name, email, role, manager_id
FROM Users
ORDER BY user_id;

-- this shows who is assigned to which manager
USE time_management_db;

SELECT
    e.user_id,
    e.full_name AS employee_name,
    e.email,
    e.role,
    e.manager_id,
    m.full_name AS manager_name
FROM Users e
LEFT JOIN Users m
    ON e.manager_id = m.user_id
WHERE e.role = 'Employee'
ORDER BY e.manager_id, e.user_id;

SELECT user_id, full_name, email, role
FROM Users
WHERE role IN ('Manager1', 'Manager2');

USE time_management_db;

UPDATE Users SET department_id = 1 WHERE user_id = 1;
UPDATE Users SET department_id = 2 WHERE user_id = 2;
UPDATE Users SET department_id = 3 WHERE user_id = 3;
UPDATE Users SET department_id = 4 WHERE user_id = 4;
UPDATE Users SET department_id = 5 WHERE user_id = 5;
SELECT
    user_id,
    full_name,
    role,
    manager_id,
    is_active
FROM users
WHERE role = 'Employee';



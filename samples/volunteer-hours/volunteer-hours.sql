CREATE TABLE programs (
  program_id INT AUTO_INCREMENT PRIMARY KEY,
  program_name VARCHAR(120) NOT NULL,
  site VARCHAR(120) NOT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE volunteers (
  volunteer_id INT AUTO_INCREMENT PRIMARY KEY,
  full_name VARCHAR(120) NOT NULL,
  login_username VARCHAR(120) NULL,
  phone VARCHAR(40) NULL,
  weekly_hour_limit DECIMAL(5,1) NOT NULL DEFAULT 20,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE hour_logs (
  hour_log_id INT AUTO_INCREMENT PRIMARY KEY,
  volunteer_id INT NOT NULL,
  program_id INT NOT NULL,
  work_date DATE NOT NULL,
  hours DECIMAL(4,1) NOT NULL,
  activity VARCHAR(200) NOT NULL,
  log_status VARCHAR(20) NOT NULL DEFAULT 'Submitted',
  coordinator_note VARCHAR(300) NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (volunteer_id) REFERENCES volunteers(volunteer_id),
  FOREIGN KEY (program_id) REFERENCES programs(program_id)
);
CREATE TABLE audit_logs (
  audit_log_id INT AUTO_INCREMENT PRIMARY KEY,
  actor_type VARCHAR(20),
  actor_ref VARCHAR(100),
  action_code VARCHAR(80) NOT NULL,
  entity_type VARCHAR(60),
  entity_ref VARCHAR(60),
  details TEXT,
  correlation_ref VARCHAR(80),
  ip_address VARCHAR(60),
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
INSERT INTO programs (program_name, site, createdBy, modifiedBy) VALUES ('Food bank','Main St warehouse','admin','admin'),('After-school tutoring','Library annex','admin','admin'),('Seniors phone buddies','Remote','admin','admin');
INSERT INTO volunteers (full_name, login_username, phone, weekly_hour_limit, createdBy, modifiedBy) VALUES
 ('Jordan Blake','jordan.vol','506-555-0170',12,'admin','admin'),('Priya Nair','priya.vol','506-555-0171',20,'admin','admin'),('Tom Arsenault',NULL,'506-555-0172',20,'admin','admin');
INSERT INTO hour_logs (volunteer_id, program_id, work_date, hours, activity, log_status, createdBy, modifiedBy) VALUES
 (1,1,'2026-11-24',3,'Sorted donations','Approved','admin','admin'),
 (1,2,'2026-11-26',3,'Math tutoring, grade 7','Approved','admin','admin'),
 (2,3,'2026-11-25',2,'Weekly calls with 4 seniors','Submitted','admin','admin'),
 (2,1,'2026-11-27',5,'Holiday hamper packing','Submitted','admin','admin'),
 (3,1,'2026-11-20',6,'Truck unloading','Approved','admin','admin');

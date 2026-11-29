CREATE TABLE teams (
  team_id INT AUTO_INCREMENT PRIMARY KEY,
  team_name VARCHAR(80) NOT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE staff (
  staff_id INT AUTO_INCREMENT PRIMARY KEY,
  full_name VARCHAR(120) NOT NULL,
  login_username VARCHAR(120) NOT NULL,
  team_id INT NOT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (team_id) REFERENCES teams(team_id)
);
CREATE TABLE equipment (
  equipment_id INT AUTO_INCREMENT PRIMARY KEY,
  asset_tag VARCHAR(30) NOT NULL,
  equipment_name VARCHAR(120) NOT NULL,
  category VARCHAR(40) NOT NULL,
  serial_number VARCHAR(80) NULL,
  equipment_status VARCHAR(30) NOT NULL DEFAULT 'Available',
  notes TEXT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE loans (
  loan_id INT AUTO_INCREMENT PRIMARY KEY,
  loan_number VARCHAR(30) NULL,
  equipment_id INT NOT NULL,
  staff_id INT NOT NULL,
  needed_from DATE NOT NULL,
  due_back DATE NOT NULL,
  purpose VARCHAR(200) NULL,
  loan_status VARCHAR(30) NOT NULL DEFAULT 'Requested',
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (equipment_id) REFERENCES equipment(equipment_id),
  FOREIGN KEY (staff_id) REFERENCES staff(staff_id)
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
INSERT INTO teams (team_name, createdBy, modifiedBy) VALUES ('Engineering','admin','admin'),('Design','admin','admin'),('Sales','admin','admin');
INSERT INTO staff (full_name, login_username, team_id, createdBy, modifiedBy) VALUES
 ('Sam Patel','sam.dev',1,'admin','admin'),('Nora Kim','nora.design',2,'admin','admin'),('Leo Martin','leo.sales',3,'admin','admin'),('Ivy Brooks','ivy.it',1,'admin','admin');
INSERT INTO equipment (asset_tag, equipment_name, category, serial_number, equipment_status, createdBy, modifiedBy) VALUES
 ('LT-1042','MacBook Pro 16" M4','Laptop','C02XK1','Checked out','admin','admin'),
 ('LT-1043','MacBook Pro 14" M4','Laptop','C02XK2','Available','admin','admin'),
 ('LT-0871','ThinkPad X1 Carbon (2021)','Laptop','PF2Z9A','In repair','admin','admin'),
 ('MN-0310','Dell 27" 4K monitor','Monitor','CN0V3','Available','admin','admin'),
 ('CM-0122','Sony ZV-E10 camera kit','Camera','SN88812','Checked out','admin','admin'),
 ('PR-0045','Epson projector','Projector','X4RT55','Available','admin','admin'),
 ('VR-0007','Meta Quest 3','VR headset','2G0YC','Available','admin','admin');
INSERT INTO loans (loan_number, equipment_id, staff_id, needed_from, due_back, purpose, loan_status, createdBy, modifiedBy) VALUES
 ('LOAN-00001',1,1,'2026-11-02','2026-12-18','Spare build machine','Checked out','admin','admin'),
 ('LOAN-00002',5,2,'2026-11-20','2026-12-04','Product shoot','Checked out','admin','admin'),
 ('LOAN-00003',6,3,'2026-11-10','2026-11-12','Client workshop','Returned','admin','admin');

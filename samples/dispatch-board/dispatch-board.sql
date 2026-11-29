CREATE TABLE technicians (
  technician_id INT AUTO_INCREMENT PRIMARY KEY,
  full_name VARCHAR(120) NOT NULL,
  login_username VARCHAR(120) NOT NULL,
  skill VARCHAR(40) NOT NULL,
  phone VARCHAR(40) NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE customers (
  customer_id INT AUTO_INCREMENT PRIMARY KEY,
  customer_name VARCHAR(120) NOT NULL,
  address VARCHAR(200) NOT NULL,
  phone VARCHAR(40) NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE jobs (
  job_id INT AUTO_INCREMENT PRIMARY KEY,
  job_number VARCHAR(30) NULL,
  customer_id INT NOT NULL,
  title VARCHAR(160) NOT NULL,
  job_type VARCHAR(40) NOT NULL,
  priority VARCHAR(20) NOT NULL DEFAULT 'Normal',
  time_window VARCHAR(40) NOT NULL,
  technician_id INT NULL,
  job_status VARCHAR(30) NOT NULL DEFAULT 'Unassigned',
  notes TEXT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (customer_id) REFERENCES customers(customer_id),
  FOREIGN KEY (technician_id) REFERENCES technicians(technician_id)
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
INSERT INTO technicians (full_name, login_username, skill, phone, createdBy, modifiedBy) VALUES
 ('Maya Lopez','maya.tech','HVAC','506-555-0141','admin','admin'),('Omar Haddad','omar.tech','Plumbing','506-555-0142','admin','admin'),('Jen Park','jen.tech','Electrical','506-555-0143','admin','admin');
INSERT INTO customers (customer_name, address, phone, createdBy, modifiedBy) VALUES
 ('Riverside Clinic','12 Main St','506-555-0101','admin','admin'),('Harbour Coffee','88 Water St','506-555-0102','admin','admin'),('Elm Street Condos','240 Elm St','506-555-0103','admin','admin'),
 ('Sunrise Daycare','5 Birch Ave','506-555-0104','admin','admin'),('Northgate Bakery','71 King St','506-555-0105','admin','admin'),('Pine Ridge School','300 Ridge Rd','506-555-0106','admin','admin');
INSERT INTO jobs (job_number, customer_id, title, job_type, priority, time_window, technician_id, job_status, createdBy, modifiedBy) VALUES
 ('JOB-0001',1,'Rooftop unit not cooling','HVAC','Urgent','9:00 to 11:00',NULL,'Unassigned','admin','admin'),
 ('JOB-0002',2,'Leak under espresso bar','Plumbing','Urgent','10:00 to 12:00',NULL,'Unassigned','admin','admin'),
 ('JOB-0003',3,'Hallway lights flickering','Electrical','Normal','13:00 to 15:00',NULL,'Unassigned','admin','admin'),
 ('JOB-0004',4,'Annual furnace service','HVAC','Normal','8:00 to 10:00',1,'On site','admin','admin'),
 ('JOB-0005',5,'Oven circuit tripping','Electrical','Urgent','8:30 to 10:30',3,'En route','admin','admin'),
 ('JOB-0006',6,'Replace washroom valves','Plumbing','Low','14:00 to 17:00',2,'Assigned','admin','admin');

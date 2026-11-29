CREATE TABLE customers (
  customer_id INT AUTO_INCREMENT PRIMARY KEY,
  full_name VARCHAR(120) NOT NULL,
  phone VARCHAR(40) NOT NULL,
  email VARCHAR(160) NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE vehicles (
  vehicle_id INT AUTO_INCREMENT PRIMARY KEY,
  customer_id INT NOT NULL,
  vehicle_name VARCHAR(120) NOT NULL,
  plate VARCHAR(20) NOT NULL,
  vin VARCHAR(30) NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (customer_id) REFERENCES customers(customer_id)
);
CREATE TABLE inspections (
  inspection_id INT AUTO_INCREMENT PRIMARY KEY,
  inspection_number VARCHAR(30) NULL,
  vehicle_id INT NOT NULL,
  technician VARCHAR(80) NOT NULL,
  mileage INT NOT NULL,
  inspection_status VARCHAR(30) NOT NULL DEFAULT 'In progress',
  estimate_total DECIMAL(10,2) NULL,
  customer_decision VARCHAR(40) NOT NULL DEFAULT 'Waiting',
  customer_note VARCHAR(400) NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (vehicle_id) REFERENCES vehicles(vehicle_id)
);
CREATE TABLE inspection_items (
  inspection_item_id INT AUTO_INCREMENT PRIMARY KEY,
  inspection_id INT NOT NULL,
  area VARCHAR(40) NOT NULL,
  item_condition VARCHAR(30) NOT NULL,
  finding VARCHAR(300) NOT NULL,
  estimate DECIMAL(10,2) NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (inspection_id) REFERENCES inspections(inspection_id)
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
INSERT INTO customers (full_name, phone, email, createdBy, modifiedBy) VALUES ('Chris Doucet','506-555-0188','chris@example.com','admin','admin'),('Anna Volkova','506-555-0190','anna@example.com','admin','admin');
INSERT INTO vehicles (customer_id, vehicle_name, plate, vin, createdBy, modifiedBy) VALUES (1,'2019 Honda Civic','HKD 472','2HGFC2F59KH5','admin','admin'),(2,'2016 Ford F-150','JPL 905','1FTEW1EG6GF','admin','admin');
INSERT INTO inspections (inspection_number, vehicle_id, technician, mileage, inspection_status, estimate_total, customer_decision, createdBy, modifiedBy) VALUES
 ('INSP-00011',2,'Ray Thibodeau',142300,'Sent to customer',290,'Approved all','admin','admin'),
 ('INSP-00012',1,'Ray Thibodeau',88450,'Ready for review',1240,'Waiting','admin','admin');
INSERT INTO inspection_items (inspection_id, area, item_condition, finding, estimate, createdBy, modifiedBy) VALUES
 (2,'Brakes','Urgent','Front pads at 2 mm, rotors scored','420','admin','admin'),
 (2,'Tires','Needs attention','Rear tires at 3/32", uneven wear','680','admin','admin'),
 (2,'Fluids','Needs attention','Coolant low and discoloured','140','admin','admin'),
 (2,'Battery','Good','Tested 620 CCA, healthy',NULL,'admin','admin'),
 (2,'Lights','Good','All working',NULL,'admin','admin'),
 (1,'Brakes','Needs attention','Rear brake fluid flush due','290','admin','admin');

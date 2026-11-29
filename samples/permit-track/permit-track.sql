CREATE TABLE applicants (
  applicant_id INT AUTO_INCREMENT PRIMARY KEY,
  full_name VARCHAR(120) NOT NULL,
  email VARCHAR(160) NOT NULL,
  phone VARCHAR(40) NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE permits (
  permit_id INT AUTO_INCREMENT PRIMARY KEY,
  permit_number VARCHAR(30) NULL,
  applicant_id INT NOT NULL,
  site_address VARCHAR(200) NOT NULL,
  permit_type VARCHAR(40) NOT NULL,
  work_description VARCHAR(400) NOT NULL,
  valuation DECIMAL(12,2) NOT NULL,
  permit_status VARCHAR(30) NOT NULL DEFAULT 'Submitted',
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (applicant_id) REFERENCES applicants(applicant_id)
);
CREATE TABLE inspections (
  inspection_id INT AUTO_INCREMENT PRIMARY KEY,
  permit_id INT NOT NULL,
  inspection_type VARCHAR(30) NOT NULL,
  inspector VARCHAR(120) NOT NULL,
  inspected_on DATE NOT NULL,
  result VARCHAR(20) NOT NULL,
  notes VARCHAR(400) NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (permit_id) REFERENCES permits(permit_id)
);
CREATE TABLE permit_status_history (
  permit_status_history_id INT AUTO_INCREMENT PRIMARY KEY,
  permit_id INT NOT NULL,
  from_status VARCHAR(30) NULL,
  to_status VARCHAR(30) NOT NULL,
  changed_by VARCHAR(120) NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (permit_id) REFERENCES permits(permit_id)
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
INSERT INTO applicants (full_name, email, phone, createdBy, modifiedBy) VALUES ('Marc Thériault','marc@example.com','506-555-0150','admin','admin'),('Julie Arsenault','julie@example.com','506-555-0151','admin','admin');
INSERT INTO permits (permit_number, applicant_id, site_address, permit_type, work_description, valuation, permit_status, createdBy, modifiedBy) VALUES
 ('PRM-2026-00041',1,'14 Cedar Lane','Addition','Two-storey rear addition, 420 sq ft',185000,'Approved','admin','admin'),
 ('PRM-2026-00042',2,'302 Water St','Renovation','Kitchen remodel with new electrical',42000,'Under review','admin','admin');
INSERT INTO inspections (permit_id, inspection_type, inspector, inspected_on, result, createdBy, modifiedBy) VALUES (1,'Framing','Dana Cole','2026-11-18','Passed','admin','admin'),(1,'Electrical','Dana Cole','2026-11-24','Passed','admin','admin');

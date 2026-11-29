CREATE TABLE branches (
  branch_id INT AUTO_INCREMENT PRIMARY KEY,
  branch_name VARCHAR(120) NOT NULL,
  city VARCHAR(80) NOT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE underwriters (
  underwriter_id INT AUTO_INCREMENT PRIMARY KEY,
  full_name VARCHAR(120) NOT NULL,
  login_username VARCHAR(120) NOT NULL,
  approval_limit DECIMAL(12,2) NOT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE applicants (
  applicant_id INT AUTO_INCREMENT PRIMARY KEY,
  full_name VARCHAR(120) NOT NULL,
  business_name VARCHAR(160) NULL,
  email VARCHAR(160) NOT NULL,
  credit_score INT NOT NULL,
  annual_income DECIMAL(12,2) NOT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE loan_applications (
  loan_application_id INT AUTO_INCREMENT PRIMARY KEY,
  application_number VARCHAR(40) NULL,
  applicant_id INT NOT NULL,
  branch_id INT NOT NULL,
  loan_product VARCHAR(60) NOT NULL,
  amount DECIMAL(12,2) NOT NULL,
  term_months INT NOT NULL,
  debt_to_income DECIMAL(5,2) NOT NULL,
  application_status VARCHAR(30) NOT NULL DEFAULT 'Draft',
  decision_notes TEXT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (applicant_id) REFERENCES applicants(applicant_id),
  FOREIGN KEY (branch_id) REFERENCES branches(branch_id)
);
CREATE TABLE application_status_history (
  application_status_history_id INT AUTO_INCREMENT PRIMARY KEY,
  loan_application_id INT NOT NULL,
  from_status VARCHAR(30) NULL,
  to_status VARCHAR(30) NOT NULL,
  changed_by VARCHAR(120) NULL,
  changed_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (loan_application_id) REFERENCES loan_applications(loan_application_id)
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
INSERT INTO branches (branch_name, city, createdBy, modifiedBy) VALUES ('Downtown', 'Moncton', 'admin', 'admin'), ('Harbourside', 'Halifax', 'admin', 'admin');
INSERT INTO underwriters (full_name, login_username, approval_limit, createdBy, modifiedBy) VALUES ('Priya Shah', 'priya.uw', 50000, 'admin', 'admin'), ('Marc Leblanc', 'marc.uw', 150000, 'admin', 'admin');
INSERT INTO applicants (full_name, business_name, email, credit_score, annual_income, createdBy, modifiedBy) VALUES
 ('Aisha Rahman', 'Northshore Bakery', 'aisha@example.com', 742, 98000, 'admin', 'admin'),
 ('Tom Gallant', 'Gallant Marine Repair', 'tom@example.com', 688, 156000, 'admin', 'admin'),
 ('Lucie Arsenault', NULL, 'lucie@example.com', 801, 84000, 'admin', 'admin'),
 ('Ben Okafor', 'Okafor Logistics', 'ben@example.com', 715, 240000, 'admin', 'admin'),
 ('Grace Chen', 'Chen Dental', 'grace@example.com', 765, 310000, 'admin', 'admin');
INSERT INTO loan_applications (application_number, applicant_id, branch_id, loan_product, amount, term_months, debt_to_income, application_status, createdBy, modifiedBy) VALUES
 ('LN-2026-00001', 1, 1, 'Equipment loan', 38000, 48, 28.5, 'Submitted', 'admin', 'admin'),
 ('LN-2026-00002', 2, 2, 'Business line of credit', 120000, 36, 34.0, 'Submitted', 'admin', 'admin'),
 ('LN-2026-00003', 3, 1, 'Personal loan', 15000, 24, 22.0, 'Approved', 'admin', 'admin'),
 ('LN-2026-00004', 4, 2, 'Commercial vehicle', 92000, 60, 31.0, 'Draft', 'admin', 'admin'),
 ('LN-2026-00005', 5, 1, 'Equipment loan', 210000, 84, 26.0, 'Escalated', 'admin', 'admin');

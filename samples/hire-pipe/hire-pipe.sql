CREATE TABLE job_openings (
  job_opening_id INT AUTO_INCREMENT PRIMARY KEY,
  title VARCHAR(160) NOT NULL,
  team VARCHAR(80) NOT NULL,
  location VARCHAR(120) NOT NULL,
  employment_type VARCHAR(40) NOT NULL,
  salary_range VARCHAR(80) NULL,
  description TEXT NOT NULL,
  opening_status VARCHAR(20) NOT NULL DEFAULT 'Open',
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE applications (
  application_id INT AUTO_INCREMENT PRIMARY KEY,
  job_opening_id INT NOT NULL,
  full_name VARCHAR(120) NOT NULL,
  email VARCHAR(160) NOT NULL,
  linkedin_url VARCHAR(300) NULL,
  referred_by VARCHAR(120) NULL,
  why_this_role TEXT NULL,
  stage VARCHAR(30) NOT NULL DEFAULT 'Applied',
  rating INT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (job_opening_id) REFERENCES job_openings(job_opening_id)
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
INSERT INTO job_openings (title, team, location, employment_type, salary_range, description, createdBy, modifiedBy) VALUES
 ('Senior Data Analyst','Analytics','Moncton, NB (hybrid)','Full-time','$85,000 to $100,000','Own our product analytics: build dashboards, run experiments with the product team, and turn messy data into clear decisions. SQL and Python required; dbt a plus.','admin','admin'),
 ('UX Researcher','Design','Remote (Canada)','Contract','$70 to $85 an hour','Plan and run interviews and usability tests, synthesize findings and share them with the product team.','admin','admin'),
 ('Customer Success Lead','Customer','Halifax, NS','Full-time','$75,000 to $90,000','Lead onboarding for our largest customers and grow a team of three.','admin','admin');
INSERT INTO applications (job_opening_id, full_name, email, referred_by, stage, rating, createdBy, modifiedBy) VALUES
 (1,'Daniel Okoro','daniel@example.com','Mia Chen','Interview',4,'admin','admin'),
 (1,'Sofia Marin','sofia@example.com',NULL,'Screen',3,'admin','admin'),
 (2,'Hana Ito','hana@example.com',NULL,'Applied',NULL,'admin','admin'),
 (3,'Luc Cormier','luc@example.com','Paul Roy','Offer',5,'admin','admin'),
 (1,'Grace Lee','grace@example.com',NULL,'Rejected',2,'admin','admin');

CREATE TABLE clients (
  client_id INT AUTO_INCREMENT PRIMARY KEY,
  client_name VARCHAR(120) NOT NULL,
  industry VARCHAR(60) NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE client_contacts (
  client_contact_id INT AUTO_INCREMENT PRIMARY KEY,
  client_id INT NOT NULL,
  full_name VARCHAR(120) NOT NULL,
  email VARCHAR(160) NOT NULL,
  login_username VARCHAR(120) NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (client_id) REFERENCES clients(client_id)
);
CREATE TABLE projects (
  project_id INT AUTO_INCREMENT PRIMARY KEY,
  client_id INT NOT NULL,
  project_name VARCHAR(160) NOT NULL,
  health VARCHAR(20) NOT NULL DEFAULT 'On track',
  due_date DATE NULL,
  budget DECIMAL(12,2) NULL,
  internal_notes TEXT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (client_id) REFERENCES clients(client_id)
);
CREATE TABLE status_updates (
  status_update_id INT AUTO_INCREMENT PRIMARY KEY,
  project_id INT NOT NULL,
  week_of DATE NOT NULL,
  health VARCHAR(20) NOT NULL,
  summary TEXT NOT NULL,
  next_steps TEXT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (project_id) REFERENCES projects(project_id)
);
CREATE TABLE deliverables (
  deliverable_id INT AUTO_INCREMENT PRIMARY KEY,
  project_id INT NOT NULL,
  title VARCHAR(160) NOT NULL,
  link_url VARCHAR(300) NULL,
  approval_status VARCHAR(30) NOT NULL DEFAULT 'In review',
  client_feedback TEXT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (project_id) REFERENCES projects(project_id)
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
INSERT INTO clients (client_name, industry, createdBy, modifiedBy) VALUES ('Harbour Coffee Co.','Food and drink','admin','admin'),('Maple Dental Group','Healthcare','admin','admin');
INSERT INTO client_contacts (client_id, full_name, email, login_username, createdBy, modifiedBy) VALUES (1,'Emma Roy','emma@harbourcoffee.example','emma.harbour','admin','admin'),(2,'Dr. Raj Mehta','raj@mapledental.example','raj.maple','admin','admin');
INSERT INTO projects (client_id, project_name, health, due_date, budget, internal_notes, createdBy, modifiedBy) VALUES
 (1,'Website redesign','On track','2026-12-19',24000,'Margin is thin: watch revision rounds.','admin','admin'),
 (1,'Holiday campaign','At risk','2026-12-05',9500,'Photographer may slip a week.','admin','admin'),
 (2,'Patient booking app','On track','2027-02-27',61000,'Upsell: reminders module.','admin','admin');
INSERT INTO status_updates (project_id, week_of, health, summary, next_steps, createdBy, modifiedBy) VALUES
 (1,'2026-11-23','On track','Homepage and menu pages designed; CMS set up.','Client review of homepage design.','admin','admin'),
 (2,'2026-11-23','At risk','Photo shoot moved to Dec 1 because of weather.','Approve the revised shoot list.','admin','admin'),
 (3,'2026-11-23','On track','Booking flow prototype tested with 5 patients.','Start the reminders spec.','admin','admin');
INSERT INTO deliverables (project_id, title, link_url, approval_status, createdBy, modifiedBy) VALUES
 (1,'Homepage design v2','https://example.com/harbour/homepage-v2','In review','admin','admin'),
 (2,'Revised shoot list','https://example.com/harbour/shoot-list','In review','admin','admin'),
 (3,'Booking flow prototype','https://example.com/maple/prototype','Approved','admin','admin');

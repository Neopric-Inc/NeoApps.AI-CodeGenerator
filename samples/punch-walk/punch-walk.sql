CREATE TABLE projects (
  project_id INT AUTO_INCREMENT PRIMARY KEY,
  project_name VARCHAR(120) NOT NULL,
  address VARCHAR(200) NULL,
  handover_date DATE NULL,
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE trades (
  trade_id INT AUTO_INCREMENT PRIMARY KEY,
  trade_name VARCHAR(60) NOT NULL,
  company VARCHAR(120) NOT NULL,
  login_username VARCHAR(120) NULL,
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE site_visits (
  site_visit_id INT AUTO_INCREMENT PRIMARY KEY,
  project_id INT NOT NULL,
  visit_date DATE NOT NULL,
  level_name VARCHAR(40) NOT NULL DEFAULT 'Level 2',
  summary VARCHAR(500) NULL,
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (project_id) REFERENCES projects(project_id)
);
CREATE TABLE punch_items (
  punch_item_id INT AUTO_INCREMENT PRIMARY KEY,
  site_visit_id INT NOT NULL,
  trade_id INT NOT NULL,
  title VARCHAR(160) NOT NULL,
  room VARCHAR(60) NOT NULL,
  priority VARCHAR(10) NOT NULL DEFAULT 'Normal',
  item_status VARCHAR(20) NOT NULL DEFAULT 'Open',
  plan_x DECIMAL(5,2) NOT NULL DEFAULT 50,
  plan_y DECIMAL(5,2) NOT NULL DEFAULT 50,
  due_date DATE NULL,
  fix_note VARCHAR(300) NULL,
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (site_visit_id) REFERENCES site_visits(site_visit_id),
  FOREIGN KEY (trade_id) REFERENCES trades(trade_id)
);
INSERT INTO projects (project_name, address, handover_date, createdBy, modifiedBy) VALUES
 ('Riverside Dental Fit-out','120 Main St, Moncton','2026-12-18','a','a');
INSERT INTO trades (trade_name, company, login_username, createdBy, modifiedBy) VALUES
 ('Drywall','Maritime Interiors','dana.drywall','a','a'),('Electrical','Brightline Electric','eli.electric','a','a'),
 ('Painting','Coastal Finishes',NULL,'a','a'),('Plumbing','Tidewater Plumbing',NULL,'a','a');
INSERT INTO site_visits (project_id, visit_date, level_name, summary, createdBy, modifiedBy) VALUES
 (1,'2026-11-27','Level 2','Pre-handover walk with owner rep.','a','a');
INSERT INTO punch_items (site_visit_id, trade_id, title, room, priority, item_status, plan_x, plan_y, due_date, createdBy, modifiedBy) VALUES
 (1,1,'Patch screw pops beside door','Operatory 1',  'Normal','Open',   16,30,'2026-12-04','a','a'),
 (1,2,'Cover plate missing on outlet','Operatory 2', 'High',  'Open',   38,28,'2026-12-02','a','a'),
 (1,3,'Touch up scuffs on corridor wall','Corridor',  'Low',   'Open',   55,55,'2026-12-09','a','a'),
 (1,4,'Sink drain slow','Sterilization',              'High',  'Fixed',  74,25,'2026-12-02','a','a'),
 (1,1,'Corner bead dented','Reception',               'Normal','Verified',82,76,'2026-12-04','a','a'),
 (1,2,'Pot light flickers','Waiting room',            'Normal','Open',   58,80,'2026-12-04','a','a'),
 (1,3,'Paint missed above cabinet','Staff room',      'Low',   'Fixed',  20,78,'2026-12-09','a','a');

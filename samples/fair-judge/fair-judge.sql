CREATE TABLE projects (
  project_id INT AUTO_INCREMENT PRIMARY KEY,
  project_code VARCHAR(10) NOT NULL,
  title VARCHAR(160) NOT NULL,
  students VARCHAR(200) NOT NULL,
  grade_level VARCHAR(20) NOT NULL,
  category VARCHAR(40) NOT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE judges (
  judge_id INT AUTO_INCREMENT PRIMARY KEY,
  full_name VARCHAR(120) NOT NULL,
  login_username VARCHAR(120) NOT NULL,
  expertise VARCHAR(80) NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE judge_assignments (
  judge_assignment_id INT AUTO_INCREMENT PRIMARY KEY,
  judge_id INT NOT NULL,
  project_id INT NOT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (judge_id) REFERENCES judges(judge_id),
  FOREIGN KEY (project_id) REFERENCES projects(project_id)
);
CREATE TABLE scores (
  score_id INT AUTO_INCREMENT PRIMARY KEY,
  project_id INT NOT NULL,
  judge_id INT NOT NULL,
  creativity INT NOT NULL,
  scientific_method INT NOT NULL,
  presentation INT NOT NULL,
  comments VARCHAR(400) NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (project_id) REFERENCES projects(project_id),
  FOREIGN KEY (judge_id) REFERENCES judges(judge_id)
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
INSERT INTO projects (project_code, title, students, grade_level, category, createdBy, modifiedBy) VALUES
 ('P-01','Which bridge design holds the most?','Ava and Liam','Grade 7','Engineering','admin','admin'),
 ('P-02','Do plants grow faster with music?','Noah','Grade 6','Biology','admin','admin'),
 ('P-03','Cleaning lake water with charcoal','Zara and Eli','Grade 8','Environment','admin','admin'),
 ('P-04','The best paper airplane wing','Mason','Grade 6','Physics','admin','admin'),
 ('P-05','Solar oven from a pizza box','Chloe and Ben','Grade 7','Energy','admin','admin'),
 ('P-06','How salty water freezes','Isla','Grade 6','Chemistry','admin','admin'),
 ('P-07','Training a robot to sort recycling','Omar and Lea','Grade 8','Computing','admin','admin'),
 ('P-08','Does colour change taste?','Ruby','Grade 7','Biology','admin','admin');
INSERT INTO judges (full_name, login_username, expertise, createdBy, modifiedBy) VALUES ('Dr. Maria Santos','maria.judge','Engineering','admin','admin'),('Ken Wu','ken.judge','Biology','admin','admin'),('Sara Leblanc','sara.judge','Chemistry','admin','admin');
INSERT INTO judge_assignments (judge_id, project_id, createdBy, modifiedBy) VALUES (1,3,'admin','admin'),(1,5,'admin','admin'),(1,7,'admin','admin'),(2,1,'admin','admin'),(2,2,'admin','admin'),(2,5,'admin','admin'),(2,8,'admin','admin'),(3,4,'admin','admin'),(3,6,'admin','admin'),(3,7,'admin','admin'),(3,1,'admin','admin');
INSERT INTO scores (project_id, judge_id, creativity, scientific_method, presentation, createdBy, modifiedBy) VALUES
 (1,2,8,9,8,'admin','admin'),(1,3,9,8,9,'admin','admin'),(2,2,7,6,8,'admin','admin'),(4,3,8,7,7,'admin','admin'),(5,2,8,8,7,'admin','admin'),
 (6,3,7,8,6,'admin','admin'),(7,3,9,9,8,'admin','admin'),(7,1,9,8,9,'admin','admin'),(8,2,6,6,7,'admin','admin');

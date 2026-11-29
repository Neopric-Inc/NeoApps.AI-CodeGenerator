-- RoboOps: a robot fleet on a live 3D floor plan, field incidents, model releases and deployments.
CREATE TABLE zones (
  zone_id INT AUTO_INCREMENT PRIMARY KEY,
  zone_name VARCHAR(80) NOT NULL,
  zone_kind VARCHAR(30) NOT NULL,
  plan_x DECIMAL(6,1) NOT NULL DEFAULT 0,
  plan_z DECIMAL(6,1) NOT NULL DEFAULT 0,
  plan_w DECIMAL(6,1) NOT NULL DEFAULT 10,
  plan_d DECIMAL(6,1) NOT NULL DEFAULT 10,
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);

CREATE TABLE model_versions (
  model_version_id INT AUTO_INCREMENT PRIMARY KEY,
  model_name VARCHAR(80) NOT NULL,
  version_label VARCHAR(20) NOT NULL,
  task VARCHAR(30) NOT NULL,
  release_status VARCHAR(20) NOT NULL DEFAULT 'Draft',
  pass_rate DECIMAL(5,2),
  scenarios_run INT,
  notes TEXT,
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);

CREATE TABLE robots (
  robot_id INT AUTO_INCREMENT PRIMARY KEY,
  robot_code VARCHAR(20) NOT NULL,
  robot_type VARCHAR(30) NOT NULL,
  zone_id INT NOT NULL,
  robot_status VARCHAR(20) NOT NULL DEFAULT 'Running',
  battery_pct INT NOT NULL DEFAULT 80,
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (zone_id) REFERENCES zones(zone_id)
);

CREATE TABLE test_runs (
  test_run_id INT AUTO_INCREMENT PRIMARY KEY,
  model_version_id INT NOT NULL,
  suite VARCHAR(40) NOT NULL,
  scenarios INT NOT NULL,
  passed INT NOT NULL,
  result_status VARCHAR(20) NOT NULL,
  run_date DATE,
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (model_version_id) REFERENCES model_versions(model_version_id)
);

CREATE TABLE incidents (
  incident_id INT AUTO_INCREMENT PRIMARY KEY,
  incident_number VARCHAR(30),
  robot_id INT NOT NULL,
  model_version_id INT,
  title VARCHAR(150) NOT NULL,
  severity VARCHAR(20) NOT NULL,
  incident_status VARCHAR(20) NOT NULL DEFAULT 'Open',
  details TEXT,
  root_cause TEXT,
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (robot_id) REFERENCES robots(robot_id),
  FOREIGN KEY (model_version_id) REFERENCES model_versions(model_version_id)
);

CREATE TABLE deployments (
  deployment_id INT AUTO_INCREMENT PRIMARY KEY,
  robot_id INT NOT NULL,
  model_version_id INT NOT NULL,
  deployed_on DATE,
  deployment_status VARCHAR(20) NOT NULL DEFAULT 'Active',
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (robot_id) REFERENCES robots(robot_id),
  FOREIGN KEY (model_version_id) REFERENCES model_versions(model_version_id)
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
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);

INSERT INTO zones (zone_id, zone_name, zone_kind, plan_x, plan_z, plan_w, plan_d, createdBy, modifiedBy) VALUES
(1, 'Warehouse aisles', 'Warehouse', 0, 0, 26, 16, 'sample', 'sample'),
(2, 'Assembly cell', 'Assembly', 30, 0, 14, 10, 'sample', 'sample'),
(3, 'Charging bay', 'Charging', 30, 13, 14, 6, 'sample', 'sample'),
(4, 'Test track', 'Test track', 0, 20, 44, 9, 'sample', 'sample');

INSERT INTO model_versions (model_version_id, model_name, version_label, task, release_status, pass_rate, scenarios_run, notes, createdBy, modifiedBy) VALUES
(1, 'Navigation', 'v2.3', 'Navigation', 'Approved', 97.40, 1200, 'Current fleet navigation stack.', 'sample', 'sample'),
(2, 'Navigation', 'v2.4', 'Navigation', 'Candidate', 91.50, 1200, 'Faster turns in narrow aisles. Regression on pallet-edge scenarios pending.', 'sample', 'sample'),
(3, 'Pallet perception', 'v1.8', 'Perception', 'Approved', 98.10, 800, 'Detects pallet edges and wrapped loads.', 'sample', 'sample'),
(4, 'Grasp planner', 'v0.9', 'Grasping', 'Draft', NULL, NULL, 'New suction-cup grasp model for the assembly arms.', 'sample', 'sample');

INSERT INTO robots (robot_id, robot_code, robot_type, zone_id, robot_status, battery_pct, createdBy, modifiedBy) VALUES
(1, 'AMR-01', 'AMR', 1, 'Running', 82, 'sample', 'sample'),
(2, 'AMR-02', 'AMR', 1, 'Running', 64, 'sample', 'sample'),
(3, 'AMR-03', 'AMR', 1, 'Running', 91, 'sample', 'sample'),
(4, 'FLT-04', 'Autonomous forklift', 1, 'Running', 73, 'sample', 'sample'),
(5, 'AMR-05', 'AMR', 4, 'Running', 58, 'sample', 'sample'),
(6, 'AMR-06', 'AMR', 3, 'Charging', 23, 'sample', 'sample'),
(7, 'FLT-07', 'Autonomous forklift', 3, 'Charging', 41, 'sample', 'sample'),
(8, 'ARM-08', 'Robot arm', 2, 'Running', 100, 'sample', 'sample'),
(9, 'ARM-09', 'Robot arm', 2, 'Idle', 100, 'sample', 'sample'),
(10, 'AMR-10', 'AMR', 4, 'Running', 77, 'sample', 'sample');

INSERT INTO test_runs (model_version_id, suite, scenarios, passed, result_status, run_date, createdBy, modifiedBy) VALUES
(1, 'Simulation regression', 1200, 1169, 'Passed', '2026-11-10', 'sample', 'sample'),
(1, 'Field trial', 40, 40, 'Passed', '2026-11-14', 'sample', 'sample'),
(2, 'Simulation regression', 1200, 1098, 'Failed', '2026-11-26', 'sample', 'sample'),
(3, 'Hardware-in-the-loop', 800, 785, 'Passed', '2026-11-08', 'sample', 'sample');

INSERT INTO deployments (robot_id, model_version_id, deployed_on, deployment_status, createdBy, modifiedBy) VALUES
(1, 1, '2026-11-15', 'Active', 'sample', 'sample'), (2, 1, '2026-11-15', 'Active', 'sample', 'sample'), (3, 1, '2026-11-15', 'Active', 'sample', 'sample'),
(4, 1, '2026-11-15', 'Active', 'sample', 'sample'), (5, 1, '2026-11-15', 'Active', 'sample', 'sample'), (6, 1, '2026-11-15', 'Active', 'sample', 'sample'),
(7, 1, '2026-11-15', 'Active', 'sample', 'sample'), (10, 1, '2026-11-15', 'Active', 'sample', 'sample'), (4, 3, '2026-11-09', 'Active', 'sample', 'sample'), (7, 3, '2026-11-09', 'Active', 'sample', 'sample');

INSERT INTO incidents (robot_id, model_version_id, title, severity, incident_status, details, createdBy, modifiedBy) VALUES
(9, NULL, 'Gripper vacuum low', 'Fault', 'Investigating', 'Suction drops below threshold on cycle start.', 'sample', 'sample'),
(5, 1, 'Slowed near the test track gate', 'Observation', 'Open', 'Robot slows to 0.3 m/s near the gate sensor.', 'sample', 'sample');

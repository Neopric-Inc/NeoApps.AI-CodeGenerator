CREATE TABLE tenants (
  tenant_id INT AUTO_INCREMENT PRIMARY KEY,
  company_name VARCHAR(120) NOT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE subscriptions (
  subscription_id INT AUTO_INCREMENT PRIMARY KEY,
  tenant_id INT NOT NULL,
  plan_name VARCHAR(40) NOT NULL,
  contact_limit INT NOT NULL,
  subscription_status VARCHAR(20) NOT NULL DEFAULT 'active',
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (tenant_id) REFERENCES tenants(tenant_id)
);
CREATE TABLE accounts (
  account_id INT AUTO_INCREMENT PRIMARY KEY,
  tenant_id INT NOT NULL,
  account_name VARCHAR(120) NOT NULL,
  industry VARCHAR(60) NULL,
  city VARCHAR(80) NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (tenant_id) REFERENCES tenants(tenant_id)
);
CREATE TABLE contacts (
  contact_id INT AUTO_INCREMENT PRIMARY KEY,
  tenant_id INT NOT NULL,
  account_id INT NOT NULL,
  full_name VARCHAR(120) NOT NULL,
  email VARCHAR(160) NOT NULL,
  job_title VARCHAR(80) NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (tenant_id) REFERENCES tenants(tenant_id),
  FOREIGN KEY (account_id) REFERENCES accounts(account_id)
);
CREATE TABLE deals (
  deal_id INT AUTO_INCREMENT PRIMARY KEY,
  tenant_id INT NOT NULL,
  account_id INT NOT NULL,
  deal_name VARCHAR(160) NOT NULL,
  amount DECIMAL(12,2) NOT NULL,
  deal_stage VARCHAR(30) NOT NULL DEFAULT 'Lead',
  close_date DATE NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (tenant_id) REFERENCES tenants(tenant_id),
  FOREIGN KEY (account_id) REFERENCES accounts(account_id)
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
INSERT INTO tenants (company_name, createdBy, modifiedBy) VALUES ('Northwind Solar','admin','admin'),('Bluepeak Fitness','admin','admin');
INSERT INTO subscriptions (tenant_id, plan_name, contact_limit, createdBy, modifiedBy) VALUES (1,'Business',500,'admin','admin'),(2,'Free',5,'admin','admin');
INSERT INTO accounts (tenant_id, account_name, industry, city, createdBy, modifiedBy) VALUES
 (1,'Maple Grove Farms','Agriculture','Fredericton','admin','admin'),(1,'Harbour Cold Storage','Logistics','Saint John','admin','admin'),(1,'St. Anne School Board','Education','Moncton','admin','admin'),
 (2,'Downtown Dental','Healthcare','Halifax','admin','admin'),(2,'CodeCraft Studio','Software','Halifax','admin','admin');
INSERT INTO contacts (tenant_id, account_id, full_name, email, job_title, createdBy, modifiedBy) VALUES
 (1,1,'Paul Gagnon','paul@maplegrove.example','Owner','admin','admin'),(1,2,'Rita Singh','rita@harbourcold.example','Facilities manager','admin','admin'),(1,3,'Joel Martin','joel@stanne.example','Director of operations','admin','admin'),
 (2,4,'Dr. Lina Haddad','lina@downtowndental.example','Owner','admin','admin'),(2,4,'Mark Ellis','mark@downtowndental.example','Office manager','admin','admin'),(2,5,'Tess Moreau','tess@codecraft.example','People lead','admin','admin'),(2,5,'Victor Chen','victor@codecraft.example','CEO','admin','admin'),(2,5,'Amy Park','amy@codecraft.example','Office coordinator','admin','admin');
INSERT INTO deals (tenant_id, account_id, deal_name, amount, deal_stage, close_date, createdBy, modifiedBy) VALUES
 (1,1,'Barn roof solar array, 48 kW',96000,'Proposal','2026-12-20','admin','admin'),(1,2,'Cold storage rooftop, 120 kW',214000,'Negotiation','2027-01-15','admin','admin'),(1,3,'Three school rooftops',380000,'Qualified','2027-03-01','admin','admin'),
 (2,4,'Staff wellness memberships (12)',7200,'Proposal','2026-12-10','admin','admin'),(2,5,'Corporate yoga, weekly',5400,'Won','2026-11-15','admin','admin');

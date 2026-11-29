CREATE TABLE rooms (
  room_id INT AUTO_INCREMENT PRIMARY KEY,
  room_name VARCHAR(80) NOT NULL,
  budget DECIMAL(10,2) NOT NULL,
  room_status VARCHAR(20) NOT NULL DEFAULT 'Planning',
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE contractors (
  contractor_id INT AUTO_INCREMENT PRIMARY KEY,
  contractor_name VARCHAR(120) NOT NULL,
  trade VARCHAR(40) NOT NULL,
  phone VARCHAR(40) NULL,
  rating INT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE expenses (
  expense_id INT AUTO_INCREMENT PRIMARY KEY,
  room_id INT NOT NULL,
  contractor_id INT NULL,
  description VARCHAR(200) NOT NULL,
  amount DECIMAL(10,2) NOT NULL,
  expense_date DATE NOT NULL,
  expense_status VARCHAR(20) NOT NULL DEFAULT 'Paid',
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (room_id) REFERENCES rooms(room_id),
  FOREIGN KEY (contractor_id) REFERENCES contractors(contractor_id)
);
INSERT INTO rooms (room_name, budget, room_status, createdBy, modifiedBy) VALUES ('Kitchen',18000,'In progress','admin','admin'),('Main bathroom',9500,'In progress','admin','admin'),('Basement',12000,'Planning','admin','admin'),('Deck',6000,'Done','admin','admin');
INSERT INTO contractors (contractor_name, trade, phone, rating, createdBy, modifiedBy) VALUES ('Leger Cabinets','Carpentry','506-555-0120',5,'admin','admin'),('Bright Spark Electric','Electrical','506-555-0121',4,'admin','admin'),('Tidewater Plumbing','Plumbing','506-555-0122',4,'admin','admin'),('Stone & Co.','Countertops','506-555-0123',5,'admin','admin');
INSERT INTO expenses (room_id, contractor_id, description, amount, expense_date, expense_status, createdBy, modifiedBy) VALUES
 (1,1,'Custom cabinets (deposit)',7400,'2026-10-12','Paid','admin','admin'),(1,2,'Under-cabinet lighting',1350,'2026-11-03','Paid','admin','admin'),(1,NULL,'Fridge and range',4200,'2026-11-15','Paid','admin','admin'),
 (2,3,'Shower valve and fixtures',2100,'2026-11-08','Paid','admin','admin'),(2,NULL,'Tile, 140 sq ft',1650,'2026-11-10','Paid','admin','admin'),
 (4,NULL,'Composite boards',3900,'2026-08-20','Paid','admin','admin'),(4,NULL,'Railings',1700,'2026-08-28','Paid','admin','admin'),(3,2,'Panel upgrade quote',2800,'2027-01-10','Planned','admin','admin');

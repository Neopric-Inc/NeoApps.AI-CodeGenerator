CREATE TABLE clinics (
  clinic_id INT AUTO_INCREMENT PRIMARY KEY,
  clinic_name VARCHAR(120) NOT NULL,
  city VARCHAR(80) NOT NULL,
  phone VARCHAR(40) NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE rooms (
  room_id INT AUTO_INCREMENT PRIMARY KEY,
  clinic_id INT NOT NULL,
  room_name VARCHAR(60) NOT NULL,
  room_type VARCHAR(40) NOT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (clinic_id) REFERENCES clinics(clinic_id)
);
CREATE TABLE staff (
  staff_id INT AUTO_INCREMENT PRIMARY KEY,
  full_name VARCHAR(120) NOT NULL,
  staff_role VARCHAR(40) NOT NULL,
  clinic_id INT NOT NULL,
  email VARCHAR(160) NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (clinic_id) REFERENCES clinics(clinic_id)
);
CREATE TABLE shifts (
  shift_id INT AUTO_INCREMENT PRIMARY KEY,
  staff_id INT NOT NULL,
  shift_date DATE NOT NULL,
  starts_at VARCHAR(5) NOT NULL,
  ends_at VARCHAR(5) NOT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (staff_id) REFERENCES staff(staff_id)
);
CREATE TABLE patients (
  patient_id INT AUTO_INCREMENT PRIMARY KEY,
  full_name VARCHAR(120) NOT NULL,
  date_of_birth DATE NOT NULL,
  phone VARCHAR(40) NULL,
  email VARCHAR(160) NULL,
  primary_clinic_id INT NOT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (primary_clinic_id) REFERENCES clinics(clinic_id)
);
CREATE TABLE appointments (
  appointment_id INT AUTO_INCREMENT PRIMARY KEY,
  patient_id INT NOT NULL,
  staff_id INT NOT NULL,
  room_id INT NULL,
  starts_on DATETIME NOT NULL,
  reason VARCHAR(200) NOT NULL,
  appointment_status VARCHAR(20) NOT NULL DEFAULT 'Booked',
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (patient_id) REFERENCES patients(patient_id),
  FOREIGN KEY (staff_id) REFERENCES staff(staff_id),
  FOREIGN KEY (room_id) REFERENCES rooms(room_id)
);
CREATE TABLE visits (
  visit_id INT AUTO_INCREMENT PRIMARY KEY,
  appointment_id INT NOT NULL,
  notes TEXT NULL,
  diagnosis VARCHAR(200) NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (appointment_id) REFERENCES appointments(appointment_id)
);
CREATE TABLE prescriptions (
  prescription_id INT AUTO_INCREMENT PRIMARY KEY,
  visit_id INT NOT NULL,
  medication VARCHAR(120) NOT NULL,
  dosage VARCHAR(80) NOT NULL,
  refills INT NOT NULL DEFAULT 0,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (visit_id) REFERENCES visits(visit_id)
);
CREATE TABLE lab_results (
  lab_result_id INT AUTO_INCREMENT PRIMARY KEY,
  patient_id INT NOT NULL,
  test_name VARCHAR(120) NOT NULL,
  result_value VARCHAR(80) NOT NULL,
  flag VARCHAR(20) NOT NULL DEFAULT 'Normal',
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (patient_id) REFERENCES patients(patient_id)
);
CREATE TABLE invoices (
  invoice_id INT AUTO_INCREMENT PRIMARY KEY,
  patient_id INT NOT NULL,
  amount DECIMAL(10,2) NOT NULL,
  invoice_status VARCHAR(20) NOT NULL DEFAULT 'Open',
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (patient_id) REFERENCES patients(patient_id)
);
CREATE TABLE payments (
  payment_id INT AUTO_INCREMENT PRIMARY KEY,
  invoice_id INT NOT NULL,
  amount DECIMAL(10,2) NOT NULL,
  paid_on DATE NOT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (invoice_id) REFERENCES invoices(invoice_id)
);
CREATE TABLE insurance_claims (
  insurance_claim_id INT AUTO_INCREMENT PRIMARY KEY,
  invoice_id INT NOT NULL,
  insurer VARCHAR(120) NOT NULL,
  claim_status VARCHAR(20) NOT NULL DEFAULT 'Submitted',
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (invoice_id) REFERENCES invoices(invoice_id)
);
CREATE TABLE supplies (
  supply_id INT AUTO_INCREMENT PRIMARY KEY,
  supply_name VARCHAR(120) NOT NULL,
  on_hand INT NOT NULL,
  reorder_level INT NOT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE purchase_orders (
  purchase_order_id INT AUTO_INCREMENT PRIMARY KEY,
  supply_id INT NOT NULL,
  quantity INT NOT NULL,
  po_status VARCHAR(20) NOT NULL DEFAULT 'Draft',
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (supply_id) REFERENCES supplies(supply_id)
);
CREATE TABLE incidents (
  incident_id INT AUTO_INCREMENT PRIMARY KEY,
  clinic_id INT NOT NULL,
  summary VARCHAR(200) NOT NULL,
  severity VARCHAR(20) NOT NULL,
  createdBy VARCHAR(255) NOT NULL, modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (clinic_id) REFERENCES clinics(clinic_id)
);
INSERT INTO clinics (clinic_name, city, phone, createdBy, modifiedBy) VALUES ('Harbor Health Downtown','Moncton','506-555-0100','a','a'),('Harbor Health Riverview','Riverview','506-555-0101','a','a'),('Harbor Health Dieppe','Dieppe','506-555-0102','a','a');
INSERT INTO rooms (clinic_id, room_name, room_type, createdBy, modifiedBy) VALUES (1,'Exam 1','Exam','a','a'),(1,'Exam 2','Exam','a','a'),(2,'Procedure A','Procedure','a','a');
INSERT INTO staff (full_name, staff_role, clinic_id, email, createdBy, modifiedBy) VALUES ('Dr. Amira Haddad','Physician',1,'amira@harbor.example','a','a'),('Dr. Luc Cormier','Physician',2,'luc@harbor.example','a','a'),('Jenna Price','Nurse',1,'jenna@harbor.example','a','a'),('Omar Siddiqui','Front desk',3,'omar@harbor.example','a','a');
INSERT INTO shifts (staff_id, shift_date, starts_at, ends_at, createdBy, modifiedBy) VALUES (1,'2026-12-01','08:00','16:00','a','a'),(3,'2026-12-01','07:00','15:00','a','a');
INSERT INTO patients (full_name, date_of_birth, phone, email, primary_clinic_id, createdBy, modifiedBy) VALUES ('Maria Gonzalez','1984-03-12','506-555-0120','maria@example.com',1,'a','a'),('Kevin Leblanc','1971-07-30','506-555-0121',NULL,2,'a','a'),('Aisha Bello','1999-11-02','506-555-0122','aisha@example.com',1,'a','a'),('Thomas Nguyen','1962-01-19','506-555-0123',NULL,3,'a','a');
INSERT INTO appointments (patient_id, staff_id, room_id, starts_on, reason, appointment_status, createdBy, modifiedBy) VALUES (1,1,1,'2026-12-01 09:00:00','Annual physical','Booked','a','a'),(2,2,3,'2026-12-01 10:30:00','Knee pain follow-up','Checked in','a','a'),(3,1,2,'2026-12-01 13:00:00','Flu symptoms','Booked','a','a'),(4,2,NULL,'2026-12-02 09:15:00','Blood pressure review','Booked','a','a');
INSERT INTO visits (appointment_id, notes, diagnosis, createdBy, modifiedBy) VALUES (2,'Swelling reduced; continue physio.','Patellar tendinitis','a','a');
INSERT INTO prescriptions (visit_id, medication, dosage, refills, createdBy, modifiedBy) VALUES (1,'Naproxen','250 mg twice daily',1,'a','a');
INSERT INTO lab_results (patient_id, test_name, result_value, flag, createdBy, modifiedBy) VALUES (1,'HbA1c','5.4%','Normal','a','a'),(4,'LDL cholesterol','4.6 mmol/L','High','a','a');
INSERT INTO invoices (patient_id, amount, invoice_status, createdBy, modifiedBy) VALUES (1,180,'Paid','a','a'),(2,95,'Open','a','a'),(4,240,'Overdue','a','a');
INSERT INTO payments (invoice_id, amount, paid_on, createdBy, modifiedBy) VALUES (1,180,'2026-11-20','a','a');
INSERT INTO insurance_claims (invoice_id, insurer, claim_status, createdBy, modifiedBy) VALUES (2,'Blue Cross Atlantic','Submitted','a','a');
INSERT INTO supplies (supply_name, on_hand, reorder_level, createdBy, modifiedBy) VALUES ('Nitrile gloves (box)',42,30,'a','a'),('Flu vaccine dose',12,20,'a','a'),('Gauze pads',300,100,'a','a');
INSERT INTO purchase_orders (supply_id, quantity, po_status, createdBy, modifiedBy) VALUES (2,100,'Ordered','a','a');
INSERT INTO incidents (clinic_id, summary, severity, createdBy, modifiedBy) VALUES (1,'Fridge temperature above range overnight','Medium','a','a');

-- Voice intake: patients talk with an AI interviewer before their visit; the answers become an intake record staff review.
-- The 40-question interview itself lives in the app (Admin > Interviews; import questionnaire.json), not in this schema.
CREATE TABLE clinics (
  clinic_id INT AUTO_INCREMENT PRIMARY KEY,
  name VARCHAR(150) NOT NULL,
  phone VARCHAR(40),
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);

CREATE TABLE appointments (
  appointment_id INT AUTO_INCREMENT PRIMARY KEY,
  clinic_id INT NOT NULL,
  patient_name VARCHAR(150) NOT NULL,
  phone VARCHAR(40),
  starts_at DATETIME NOT NULL,
  status VARCHAR(20) NOT NULL DEFAULT 'Booked',
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (clinic_id) REFERENCES clinics(clinic_id)
);

CREATE TABLE patient_intakes (
  patient_intake_id INT AUTO_INCREMENT PRIMARY KEY,
  clinic_id INT NULL,
  appointment_id INT NULL,
  full_name VARCHAR(150) NOT NULL,
  date_of_birth DATE,
  phone VARCHAR(40),
  visit_reason TEXT,
  main_symptom VARCHAR(100),
  symptom_started DATE,
  pain_level INT,
  allergies TEXT,
  medications TEXT,
  conditions TEXT,
  smoker VARCHAR(20),
  alcohol VARCHAR(30),
  pregnant VARCHAR(20),
  preferred_contact VARCHAR(20),
  status VARCHAR(20) NOT NULL DEFAULT 'New',
  staff_notes TEXT,
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (clinic_id) REFERENCES clinics(clinic_id),
  FOREIGN KEY (appointment_id) REFERENCES appointments(appointment_id)
);

INSERT INTO clinics (name, phone, createdBy, modifiedBy) VALUES ('Harbour Family Clinic', '555-0100', 'admin', 'admin');

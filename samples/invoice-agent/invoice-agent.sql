CREATE TABLE vendors (
  vendor_id INT AUTO_INCREMENT PRIMARY KEY,
  vendor_name VARCHAR(160) NOT NULL,
  tax_number VARCHAR(60) NULL,
  email VARCHAR(160) NULL,
  payment_terms VARCHAR(40) NULL,
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE inbox_documents (
  inbox_document_id INT AUTO_INCREMENT PRIMARY KEY,
  title VARCHAR(200) NOT NULL,
  received_on DATE NOT NULL,
  document_status VARCHAR(20) NOT NULL DEFAULT 'New',
  notes VARCHAR(500) NULL,
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE invoices (
  invoice_id INT AUTO_INCREMENT PRIMARY KEY,
  inbox_document_id INT NULL,
  vendor_id INT NOT NULL,
  invoice_number VARCHAR(60) NOT NULL,
  invoice_date DATE NOT NULL,
  due_date DATE NULL,
  currency VARCHAR(3) NOT NULL DEFAULT 'USD',
  subtotal DECIMAL(12,2) NOT NULL DEFAULT 0,
  tax DECIMAL(12,2) NOT NULL DEFAULT 0,
  total DECIMAL(12,2) NOT NULL,
  invoice_status VARCHAR(20) NOT NULL DEFAULT 'To review',
  extraction_notes VARCHAR(500) NULL,
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (inbox_document_id) REFERENCES inbox_documents(inbox_document_id),
  FOREIGN KEY (vendor_id) REFERENCES vendors(vendor_id)
);
CREATE TABLE invoice_lines (
  invoice_line_id INT AUTO_INCREMENT PRIMARY KEY,
  invoice_id INT NOT NULL,
  description VARCHAR(255) NOT NULL,
  quantity DECIMAL(10,2) NOT NULL DEFAULT 1,
  unit_price DECIMAL(12,2) NOT NULL,
  amount DECIMAL(12,2) NOT NULL,
  gl_account VARCHAR(40) NULL,
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (invoice_id) REFERENCES invoices(invoice_id)
);
INSERT INTO vendors (vendor_name, tax_number, email, payment_terms, createdBy, modifiedBy) VALUES
 ('Northwind Office Supply','US-84-2219031','billing@northwind.example','Net 30','a','a'),
 ('Bluefin Cloud Hosting','US-27-5510984','ar@bluefin.example','Net 15','a','a');
INSERT INTO inbox_documents (title, received_on, document_status, createdBy, modifiedBy) VALUES
 ('Northwind invoice October','2026-11-02','Processed','a','a');
INSERT INTO invoices (inbox_document_id, vendor_id, invoice_number, invoice_date, due_date, currency, subtotal, tax, total, invoice_status, createdBy, modifiedBy) VALUES
 (1,1,'NW-10482','2026-10-31','2026-11-30','USD',412.00,32.96,444.96,'Approved','a','a');
INSERT INTO invoice_lines (invoice_id, description, quantity, unit_price, amount, gl_account, createdBy, modifiedBy) VALUES
 (1,'Copy paper, 10 cases',10,28.50,285.00,'6100 Office supplies','a','a'),
 (1,'Toner cartridges',2,63.50,127.00,'6100 Office supplies','a','a');

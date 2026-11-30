CREATE TABLE dining_tables (
  dining_table_id INT AUTO_INCREMENT PRIMARY KEY,
  table_label VARCHAR(20) NOT NULL,
  seats INT NOT NULL DEFAULT 4,
  area VARCHAR(40) NOT NULL DEFAULT 'Dining room',
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE menu_categories (
  menu_category_id INT AUTO_INCREMENT PRIMARY KEY,
  category_name VARCHAR(60) NOT NULL,
  sort_order INT NOT NULL DEFAULT 0,
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1'
);
CREATE TABLE menu_items (
  menu_item_id INT AUTO_INCREMENT PRIMARY KEY,
  menu_category_id INT NOT NULL,
  item_name VARCHAR(120) NOT NULL,
  description VARCHAR(255) NULL,
  price DECIMAL(8,2) NOT NULL,
  available TINYINT(1) NOT NULL DEFAULT 1,
  station VARCHAR(20) NOT NULL DEFAULT 'Kitchen',
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (menu_category_id) REFERENCES menu_categories(menu_category_id)
);
CREATE TABLE orders (
  order_id INT AUTO_INCREMENT PRIMARY KEY,
  dining_table_id INT NOT NULL,
  guest_name VARCHAR(60) NULL,
  order_status VARCHAR(20) NOT NULL DEFAULT 'New',
  note VARCHAR(255) NULL,
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (dining_table_id) REFERENCES dining_tables(dining_table_id)
);
CREATE TABLE order_items (
  order_item_id INT AUTO_INCREMENT PRIMARY KEY,
  order_id INT NOT NULL,
  menu_item_id INT NOT NULL,
  quantity INT NOT NULL DEFAULT 1,
  note VARCHAR(120) NULL,
  createdBy VARCHAR(255) NOT NULL,
  modifiedBy VARCHAR(255) NOT NULL,
  createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  isActive TINYINT(1) NOT NULL DEFAULT '1',
  FOREIGN KEY (order_id) REFERENCES orders(order_id),
  FOREIGN KEY (menu_item_id) REFERENCES menu_items(menu_item_id)
);
INSERT INTO dining_tables (table_label, seats, area, createdBy, modifiedBy) VALUES
 ('T1',2,'Window','a','a'),('T2',4,'Window','a','a'),('T3',4,'Dining room','a','a'),('T4',6,'Dining room','a','a'),('P1',4,'Patio','a','a');
INSERT INTO menu_categories (category_name, sort_order, createdBy, modifiedBy) VALUES
 ('Starters',1,'a','a'),('Mains',2,'a','a'),('Desserts',3,'a','a'),('Drinks',4,'a','a');
INSERT INTO menu_items (menu_category_id, item_name, description, price, available, station, createdBy, modifiedBy) VALUES
 (1,'Seafood chowder','Haddock, scallops, potato, cream',12.00,1,'Kitchen','a','a'),
 (1,'Charred broccolini','Lemon, chili, toasted almonds',9.50,1,'Kitchen','a','a'),
 (1,'Fries','Hand-cut, sea salt, garlic aioli',6.00,1,'Kitchen','a','a'),
 (2,'Lobster roll','Butter-toasted bun, celery, chives',26.00,1,'Kitchen','a','a'),
 (2,'Fish and chips','Beer-battered haddock, slaw',21.00,1,'Kitchen','a','a'),
 (2,'Mushroom risotto','Arborio, parmesan, thyme',19.00,1,'Kitchen','a','a'),
 (2,'Steak frites','8 oz striploin, peppercorn sauce',32.00,0,'Kitchen','a','a'),
 (3,'Blueberry grunt','Warm berries, dumplings, cream',9.00,1,'Kitchen','a','a'),
 (4,'Local lager','Draught, 16 oz',8.00,1,'Bar','a','a'),
 (4,'Sparkling lemonade','House-made',5.00,1,'Bar','a','a');
INSERT INTO orders (dining_table_id, guest_name, order_status, createdBy, modifiedBy) VALUES
 (3,'Priya','Cooking','a','a'),(5,'Marc','New','a','a');
INSERT INTO order_items (order_id, menu_item_id, quantity, createdBy, modifiedBy) VALUES
 (1,4,2,'a','a'),(1,3,1,'a','a'),(1,9,2,'a','a'),(2,1,1,'a','a'),(2,6,1,'a','a');

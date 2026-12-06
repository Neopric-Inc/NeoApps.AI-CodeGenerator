import type { LayoutConfig } from "./layout/types";
// Shapes of the two runtime files the generator writes into public/:
//   schema.json     - tables, columns and relations read from the database (do not edit by hand)
//   ui.config.json  - optional overrides for labels, menus, list columns, widgets... (edit freely)
// Admins can also edit the UI config in the app (Customize UI); that copy is stored server-side and wins.

export interface ColumnSchema {
  name: string;
  dataType: string; // int, varchar, text, date, datetime, decimal, tinyint...
  columnType: string; // full type, e.g. tinyint(1), enum('a','b'), varchar(255)
  nullable: boolean;
  hasDefault: boolean;
  defaultValue?: string | null; // raw MySQL column default, e.g. 'pharma', 0, CURRENT_TIMESTAMP
  maxLength?: number | null;
  isPrimaryKey: boolean;
  isAutoIncrement: boolean;
  references?: { table: string; column: string } | null;
}

export interface TableSchema {
  name: string;
  primaryKey: string;
  columns: ColumnSchema[];
}

export interface AppSchema {
  app: string;
  generatedAt?: string;
  tables: TableSchema[];
}

export type Widget =
  | "text" | "textarea" | "number" | "currency" | "percent" | "date" | "datetime"
  | "checkbox" | "select" | "reference" | "email" | "url" | "color";

export interface FieldConfig {
  label?: string;
  widget?: Widget;
  options?: string[]; // for select
  /** How stored option values are shown: {"in_progress": "In progress"} (default: "in_progress" -> "In progress"). Translated like other labels. */
  optionLabels?: Record<string, string>;
  colors?: Record<string, "default" | "primary" | "secondary" | "success" | "warning" | "error" | "info">;
  hidden?: boolean; // hidden everywhere
  hideInForm?: boolean;
  readOnly?: boolean;
  required?: boolean;
  help?: string;
  placeholder?: string;
  defaultValue?: any;
  currencyCode?: string; // ISO code for currency widgets (default USD)
}

export interface TableConfig {
  label?: string;
  singular?: string;
  icon?: string;
  description?: string;
  displayField?: string;
  listColumns?: string[];
  formFields?: string[]; // order of fields in the form
  defaultSort?: string; // "column|ASC" (default: newest first)
  /** Columns offered as list filters (default: relations, options, yes/no and dates, up to 6). */
  filters?: string[];
  children?: string[]; // child tables shown on the record page
  hidden?: boolean; // hide from the menu
  fields?: Record<string, FieldConfig>;
}

export interface MenuGroup {
  group: string;
  items: string[];
}

export interface DashboardCard {
  table: string;
  label?: string;
  /** Show the sum of this column instead of a row count. */
  sum?: string;
  /** Filter by equality, inequality, or the current UTC calendar month. */
  where?: Record<string, string | number | boolean | { notEqual: string | number | boolean } | { period: "month" }>;
  format?: "currency" | "number";
  currencyCode?: string;
}

export interface PaymentsConfig {
  table: string;
  /** Column with the order total (in the currency's main unit, e.g. 12.50). */
  amount: string;
  /** Status column, and its values after payment / a full refund. */
  status: string;
  paid?: string;
  refunded?: string;
  /** Statuses an order can be paid in (default: any but paid / refunded). */
  payable?: string[];
  /** 3-letter currency code, e.g. "usd" or "cad". */
  currency?: string;
  /** Column shown on the payment page ("Order {label}") and the customer's email column (prefilled). */
  label?: string;
  email?: string;
  /** Card payment online (needs the owner's bank account connected), and/or pay at pickup. */
  online?: boolean;
  pickup?: boolean;
}

export interface UiConfig {
  appName?: string;
  tagline?: string;
  theme?: { primary?: string; secondary?: string };
  /** Frame of the signed-in app (menu position, header, footer, brand, style, mobile) and of public pages. See docs/LAYOUT.md. */
  layout?: LayoutConfig;
  /** Groups of the sidebar. Items are table names or page paths ("/progress", "/assistant", "/jobs"); pages not in a group show at the top. */
  menu?: MenuGroup[];
  /** Page paths left out of the sidebar ("/jobs"); the pages still open by link. */
  hiddenPages?: string[];
  dashboard?: { cards?: DashboardCard[]; recentTable?: string };
  /** Card payments through NeoApps (docs/PAYMENTS.md): the orders table, its total and status columns, and what customers may do. */
  payments?: PaymentsConfig;
  tables?: Record<string, TableConfig>;
  /** Lists of tables that reference this table get a picker that limits them to one of its records (kept in ?scope=ID). */
  scopePicker?: { table: string };
  /** Roles seeded when the database is created: {"Viewer": {"*": "r"}} (c/r/u/d). Read by the generator only. */
  roles?: Record<string, Record<string, string>>;
  /** AI assistant settings, read by the API (instructions, tools, workflows) and the UI. */
  ai?: Record<string, any>;
  /** Background jobs: {"menu": true} shows the Background jobs page in the menu (it always shows when AI is enabled). */
  jobs?: { menu?: boolean };
  /** Field rules enforced by the API (DataGuard) and checked in forms before saving: {"table": {"column": {"format": "email"}}}. */
  validations?: Record<string, Record<string, FieldRule>>;
  /** Numbers assigned by the API on insert: {"customer_invoices": {"column": "invoice_number", "pattern": "INV-{yyyy}-{seq:5}"}}. */
  numbering?: Record<string, { column: string; pattern?: string; reset?: string } | { column: string; pattern?: string; reset?: string }[]>;
  /** Languages: {"default": "en", "languages": ["en", "fr"], "translations": {"fr": {"Tasks": "Tâches", "In progress": "En cours"}}}.
   *  Keys are the English text the app shows (labels, options, menu groups, cards, messages); built-in screens are already translated. */
  i18n?: { default?: string; languages?: string[]; translations?: Record<string, Record<string, string | Record<string, string>>> };
}

export interface FieldRule {
  format?: "email" | "url" | "phone" | "uuid";
  pattern?: string;
  message?: string;
  min?: number;
  max?: number;
  minLength?: number;
  maxLength?: number;
  gt?: string; gte?: string; lt?: string; lte?: string; ne?: string;
  equals?: string;
  tolerance?: number;
  required?: boolean;
  requiredWhen?: Record<string, string | string[]>;
}

// Fully-resolved view of a table (schema + defaults + config) used by the pages.
export interface ResolvedField extends FieldConfig {
  name: string;
  label: string;
  /** How a stored option value is shown, in the current language (optionLabels, else "in_progress" -> "In progress"). */
  optionLabel: (value: any) => string;
  widget: Widget;
  column: ColumnSchema;
  required: boolean;
}

export interface ResolvedTable {
  name: string;
  primaryKey: string;
  label: string;
  singular: string;
  icon: string;
  description?: string;
  displayField: string;
  listColumns: string[];
  formFields: string[];
  defaultSort?: string;
  filters?: string[];
  children: string[];
  hidden: boolean;
  fields: Record<string, ResolvedField>;
  schema: TableSchema;
}

export interface Permission {
  read: boolean;
  create: boolean;
  update: boolean;
  delete: boolean;
}

export interface Me {
  user_id: number;
  username: string;
  role_id: number;
  role_name: string;
  tenant: string;
  /** data tenant (DataGuard tenancy); null = platform user */
  tenant_id?: number | null;
  is_platform?: boolean;
  tenant_assigned?: boolean;
  tenancy?: boolean;
  tenant_table?: string | null;
  /** the tenancy column (ui.config tenancy.column); the server fills it for tenant users */
  tenant_column?: string | null;
  is_admin: boolean;
  /** health data safeguards on (access log) */
  hipaa?: boolean;
  /** may read the access log (administrators and Auditors at platform level) */
  can_audit?: boolean;
  permissions: Record<string, Permission>;
  /** language the user chose (saved on the server), e.g. "fr"; null = not chosen yet */
  language?: string | null;
  /** columns the API never sends to this role (ui.config "hiddenFields") */
  hidden_fields?: Record<string, string[]>;
}

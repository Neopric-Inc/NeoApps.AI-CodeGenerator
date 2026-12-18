import type { ResolvedField } from "./types";

/** A value as people read it: options by their label, yes/no, dates without seconds, money with 2 decimals. */
export function show(field: ResolvedField | undefined, value: any, refLabel?: string): string {
  if (value === null || value === undefined || value === "") return "—";
  if (!field) return String(value);
  if (refLabel) return refLabel;
  switch (field.widget) {
    case "checkbox": return value === true || value === 1 || value === "1" ? "Yes" : "No";
    case "select": return field.optionLabel(value);
    case "date": return String(value).slice(0, 10);
    case "datetime": return String(value).replace("T", " ").slice(0, 16);
    case "currency": return Number(value).toLocaleString(undefined, { style: "currency", currency: field.currencyCode || "USD" });
    case "percent": return `${value}%`;
    default: return String(value);
  }
}

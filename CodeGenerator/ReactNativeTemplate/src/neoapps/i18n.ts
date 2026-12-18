// The phone app's words are English for now; the web kit's config.ts imports these three helpers.
const fill = (s: string, vars?: Record<string, any>) =>
  vars ? s.replace(/\{(\w+)\}/g, (m, k) => (vars[k] === undefined ? m : String(vars[k]))) : s;

export function t(text: string, vars?: Record<string, any>): string {
  if (text === undefined || text === null) return text as any;
  return fill(String(text), vars);
}

export const tx = (text: any, vars?: Record<string, any>) => (typeof text === "string" && text ? t(text, vars) : text);

export function optionText(value: string): string {
  if (!/^[a-z0-9]+(?:[_-][a-z0-9]+)*$/.test(value)) return value;
  const s = value.replace(/[_-]+/g, " ");
  return s.charAt(0).toUpperCase() + s.slice(1);
}

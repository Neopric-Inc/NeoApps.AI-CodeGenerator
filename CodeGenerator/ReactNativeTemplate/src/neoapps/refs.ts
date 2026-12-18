import { useEffect, useState } from "react";
import { listRecords } from "./api";
import type { ResolvedTable } from "./types";

const cache = new Map<string, Promise<Record<string, string>>>();

/** id -> display text for a referenced table (first 500 rows, cached for the session). */
export function refLabels(t: ResolvedTable): Promise<Record<string, string>> {
  if (!cache.has(t.name))
    cache.set(t.name, listRecords(t.name, 1, 500).then(({ records }) =>
      Object.fromEntries(records.map((r) => [String(r[t.primaryKey]), String(r[t.displayField] ?? `#${r[t.primaryKey]}`)])))
      .catch(() => ({})));
  return cache.get(t.name)!;
}

export const forgetRefs = (table?: string) => (table ? cache.delete(table) : cache.clear());

/** Labels for every reference column of `table`: {column: {id: label}}. */
export function useRefs(table: ResolvedTable, tables: Record<string, ResolvedTable>) {
  const [refs, setRefs] = useState<Record<string, Record<string, string>>>({});
  useEffect(() => {
    let alive = true;
    const cols = Object.values(table.fields).filter((f) => f.column.references && tables[f.column.references.table]);
    Promise.all(cols.map(async (f) => [f.name, await refLabels(tables[f.column.references!.table])] as const))
      .then((pairs) => { if (alive) setRefs(Object.fromEntries(pairs)); });
    return () => { alive = false; };
  }, [table, tables]);
  return refs;
}

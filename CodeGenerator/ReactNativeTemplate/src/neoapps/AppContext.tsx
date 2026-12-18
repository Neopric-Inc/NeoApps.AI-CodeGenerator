import React, { createContext, useCallback, useContext, useEffect, useMemo, useState } from "react";
import schemaJson from "../app/schema.json";
import uiJson from "../app/ui.config.json";
import { api, loadToken, signOut as apiSignOut, whenSignedOut } from "./api";
import { resolveAll, resolveMenu } from "./config";
import type { AppSchema, Permission, ResolvedTable, UiConfig } from "./types";

export interface Me { user_id: number; username: string; role_name: string; is_admin: boolean; permissions: Record<string, Permission> }

interface AppState {
  ready: boolean;
  me: Me | null;
  tables: Record<string, ResolvedTable>;
  /** Tables in menu order that this person may read. */
  menu: string[];
  appName: string;
  can: (table: string, action: keyof Permission) => boolean;
  refresh: () => Promise<void>;
  signOut: () => Promise<void>;
}

const Ctx = createContext<AppState | null>(null);
export const useApp = () => useContext(Ctx)!;

export function AppProvider({ children }: { children: React.ReactNode }) {
  const schema = schemaJson as unknown as AppSchema;
  const ui = uiJson as unknown as UiConfig;
  const tables = useMemo(() => resolveAll(schema, ui), [schema, ui]);
  const [me, setMe] = useState<Me | null>(null);
  const [ready, setReady] = useState(false);

  const refresh = useCallback(async () => {
    try {
      if (!(await loadToken())) { setMe(null); return; }
      const res = await api<any>("GET", "Access/me");
      setMe(res?.document || null);
    } catch { setMe(null); }
    finally { setReady(true); }
  }, []);

  useEffect(() => { whenSignedOut(() => setMe(null)); refresh(); }, [refresh]);

  const can = useCallback((table: string, action: keyof Permission) => {
    if (!me) return false;
    if (me.is_admin) return true;
    const p = me.permissions?.[table.toLowerCase()];
    return !!p && !!p[action];
  }, [me]);

  const menu = useMemo(() => resolveMenu(tables, ui).flatMap((g) => g.items)
    .filter((i) => !i.startsWith("/") && tables[i] && can(i, "read")), [tables, ui, can]);

  const value: AppState = {
    ready, me, tables, menu, can, refresh,
    appName: ui.appName || schema.app || "App",
    signOut: async () => { await apiSignOut(); setMe(null); },
  };
  return <Ctx.Provider value={value}>{children}</Ctx.Provider>;
}

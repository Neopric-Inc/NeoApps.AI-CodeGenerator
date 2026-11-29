import { useApp } from "../AppContext";
import { extensions } from "../customExtensions";
import { t, tx } from "../i18n";

export interface MenuPage { to: string; icon: string; label: string }

/** Pages (not tables) the menu can show for this person: custom screens, the assistant and background jobs. */
export function useMenuPages(all = false): MenuPage[] {
  const { config, me, ai } = useApp();
  const pages: MenuPage[] = [];
  for (const n of extensions.nav || []) if (all || (me && (!n.visible || n.visible(me)))) pages.push({ to: n.to, icon: n.icon, label: tx(n.label) });
  if (all || ai?.enabled) pages.push({ to: "/assistant", icon: "auto_awesome", label: ai?.assistantName || t("Assistant") });
  const jobs = ai?.enabled || config.jobs?.menu || ((config as any).jobs?.schedules?.length && me?.is_admin);
  const roleMenu = me?.role_name ? (config as any).menuByRole?.[me.role_name] as string[] | undefined : undefined;
  if (all || (jobs && !(roleMenu && !roleMenu.includes("jobs")))) pages.push({ to: "/jobs", icon: "bolt", label: t("Background jobs") });
  return pages;
}

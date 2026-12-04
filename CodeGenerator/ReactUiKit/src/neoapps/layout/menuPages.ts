import { useApp } from "../AppContext";
import { extensions } from "../customExtensions";
import { t, tx } from "../i18n";
import { useHasInterviews } from "../voice/voiceMenu";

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
  // team chat (ui.config "chat": true)
  if (all || ((config as any).chat && me && !(roleMenu && !roleMenu.includes("chat")))) pages.push({ to: "/chat", icon: "chat", label: t("Chat") });
  // voice interviews: shown when a questionnaire is published (ui.config "voice": false turns the feature off)
  const interviews = useHasInterviews(!!me && (config as any).voice !== false);
  if (all || (interviews && !(roleMenu && !roleMenu.includes("interviews")))) pages.push({ to: "/interviews", icon: "voice", label: t("Interviews") });
  return pages;
}

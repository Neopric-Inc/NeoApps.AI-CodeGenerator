import { useEffect, useState } from "react";
import { listQuestionnaires } from "./voiceApi";

// Whether anyone can take an interview here: checked once per page load (the menu shows "Interviews" only then).
let cached: Promise<boolean> | null = null;
export function useHasInterviews(enabled: boolean): boolean {
  const [has, setHas] = useState(false);
  useEffect(() => {
    if (!enabled) return;
    cached ??= listQuestionnaires().then((l) => l.some((q) => q.published)).catch(() => false);
    let live = true;
    cached.then((v) => { if (live) setHas(v); });
    return () => { live = false; };
  }, [enabled]);
  return has;
}
/** Call after publishing or unpublishing so the menu checks again. */
export const refreshInterviewsMenu = () => { cached = null; };

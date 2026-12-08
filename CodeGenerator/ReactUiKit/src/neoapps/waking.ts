// Serverless apps sleep when nobody uses them and wake on the next request (a few seconds to half a minute). While
// the server starts, its front door answers 502/503 or the connection fails; such a request never reached the app, so
// it is safe to send again, whatever its method. fetchWaking retries those and tells the screen it is "starting up".
import { useEffect, useState } from "react";

let waking = 0;
// a server that has not answered for a while may be asleep (serverless apps stop after ~5 quiet minutes)
let lastAnswer = 0;
const MAYBE_ASLEEP_MS = 4 * 60_000;
const SLOW_MS = 2000;
const listeners = new Set<(on: boolean) => void>();
const set = (delta: number) => {
  const was = waking > 0;
  waking = Math.max(0, waking + delta);
  if (was !== waking > 0) listeners.forEach((l) => l(waking > 0));
};

/** True while a request is waiting for the server to start. */
export function useWaking(): boolean {
  const [on, setOn] = useState(waking > 0);
  useEffect(() => { listeners.add(setOn); return () => { listeners.delete(setOn); }; }, []);
  return on;
}

const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms));
const notStarted = (status: number) => status === 502 || status === 503;

/** fetch() that waits (up to 2 minutes) for a sleeping server to start. Other errors and statuses pass through. */
export async function fetchWaking(input: string, init?: RequestInit): Promise<Response> {
  const deadline = Date.now() + 120_000;
  const networkDeadline = Date.now() + 30_000;
  let delay = 800;
  let counted = false;
  const note = () => { if (!counted) { counted = true; set(+1); } };
  // a sleeping server holds the first request until it has started: say so if it is slow
  const slow = Date.now() - lastAnswer > MAYBE_ASLEEP_MS ? setTimeout(note, SLOW_MS) : undefined;
  try {
    for (;;) {
      let res: Response | undefined;
      let failed: unknown;
      try { res = await fetch(input, init); } catch (e) { failed = e; }
      // 502/503: the request never reached the app, so any method may be sent again. A dropped connection may have
      // reached it: only reads are repeated then, for a shorter while. A stream body can't be sent twice.
      const read = !init?.method || init.method === "GET" || init.method === "HEAD";
      const retryable = (res ? notStarted(res.status) : read && Date.now() < networkDeadline && navigator.onLine)
        && !(init?.body instanceof ReadableStream);
      if (!retryable || Date.now() > deadline) {
        if (res) { if (!notStarted(res.status)) lastAnswer = Date.now(); return res; }
        throw failed;
      }
      note();
      await sleep(delay);
      delay = Math.min(delay * 1.5, 4000);
    }
  } finally {
    clearTimeout(slow);
    if (counted) set(-1);
  }
}

// Service worker of a generated NeoApps app (copied to public/sw.js). It makes the app installable and opens the app
// shell quickly; it never caches API calls or data, so users always see live records and permissions.
// Serverless apps sleep when unused: the page itself would wait for the server to start. So pages and config are
// fetched fresh, but when the server hasn't answered within SLOW_MS the copy from the last visit opens at once (and the
// fresh copy is saved for next time). The screen then shows "Starting up" while its data loads.
const CACHE = "neoapps-shell-v2";
const SLOW_MS = 1500;
const SHELL = ["/", "/index.html", "/manifest.json", "/icon.svg"];

self.addEventListener("install", (event) => {
  event.waitUntil(caches.open(CACHE).then((c) => c.addAll(SHELL)).then(() => self.skipWaiting()));
});

self.addEventListener("activate", (event) => {
  event.waitUntil(
    caches.keys()
      .then((keys) => Promise.all(keys.filter((k) => k !== CACHE).map((k) => caches.delete(k))))
      .then(() => self.clients.claim())
  );
});

self.addEventListener("fetch", (event) => {
  const req = event.request;
  if (req.method !== "GET") return;
  const url = new URL(req.url);
  if (url.origin !== self.location.origin || url.pathname.startsWith("/v1/api")) return; // data: network only

  // Built files have content hashes: cache first.
  if (url.pathname.startsWith("/assets/")) {
    event.respondWith(caches.match(req).then((hit) => hit || fetch(req).then((res) => {
      if (res.ok) { const copy = res.clone(); caches.open(CACHE).then((c) => c.put(req, copy)); }
      return res;
    })));
    return;
  }

  // Pages and config (schema.json, ui.config.json): fresh when the server answers quickly, else last visit's copy.
  const cached = () => caches.match(req).then((hit) => hit || (req.mode === "navigate" ? caches.match("/index.html") : undefined));
  const fresh = fetch(req).then((res) => {
    if (res.ok) { const copy = res.clone(); caches.open(CACHE).then((c) => c.put(req.mode === "navigate" ? "/index.html" : req, copy)); }
    return res;
  });
  event.waitUntil(fresh.then(() => undefined, () => undefined)); // keep the worker alive to save the fresh copy
  event.respondWith(new Promise((resolve) => {
    let done = false;
    const give = (res) => { if (!done && res) { done = true; resolve(res); } };
    const timer = setTimeout(() => cached().then(give), SLOW_MS);
    fresh.then((res) => {
      clearTimeout(timer);
      // a server error while waking (502/503): last visit's copy is better than an error page
      if (res.status >= 500) return cached().then((hit) => give(hit || res));
      give(res);
    }, () => { clearTimeout(timer); cached().then((hit) => give(hit || Response.error())); });
  }));
});

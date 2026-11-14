// Fariyad Setu service worker - the citizen app (/citizen) and the public status page (/status).
//
// What it does, and what it deliberately does not:
//   - It makes the citizen app open with no network: the pages and their scripts are kept
//     in a cache and served from it only when the network fails ("network first").
//   - It never caches /api, /hubs or /demo. A complaint typed offline is kept by the app
//     itself in IndexedDB (lib/outbox.ts) and sent when the connection returns - the
//     service worker does not replay API calls.
//   - Officer screens are passed straight through; they need the live API anyway.
//   - Step 8 adds the "push" and "notificationclick" handlers here.
//
// Network first (never cache first) also keeps `npm run dev` working: a changed file is
// always fetched fresh while the laptop is online.

const VERSION = "fs-citizen-v1";
const SHELL = ["/citizen", "/status", "/manifest.webmanifest", "/icons/icon-192.png", "/icons/icon-512.png"];

self.addEventListener("install", (event) => {
  event.waitUntil(
    caches.open(VERSION).then((cache) =>
      // One page failing to pre-cache (say the dev server is still compiling) must not
      // stop the worker installing; it will be cached the first time it is visited.
      Promise.all(SHELL.map((url) => cache.add(url).catch(() => undefined))),
    ).then(() => self.skipWaiting()),
  );
});

self.addEventListener("activate", (event) => {
  event.waitUntil(
    caches.keys()
      .then((keys) => Promise.all(keys.filter((k) => k !== VERSION).map((k) => caches.delete(k))))
      .then(() => self.clients.claim()),
  );
});

function isCitizenPage(url) {
  return url.pathname === "/citizen" || url.pathname.startsWith("/citizen/") ||
         url.pathname === "/status" || url.pathname.startsWith("/status/");
}

function isNeverCached(url) {
  return url.pathname.startsWith("/api/") || url.pathname.startsWith("/hubs/") ||
         url.pathname.startsWith("/demo/") || url.pathname.startsWith("/_next/webpack-hmr") ||
         url.pathname === "/health";
}

self.addEventListener("fetch", (event) => {
  const request = event.request;
  if (request.method !== "GET") return;

  const url = new URL(request.url);
  if (url.origin !== self.location.origin || isNeverCached(url)) return;

  const isPage = request.mode === "navigate";
  // Pages: only the citizen and status pages. Everything else a page needs (scripts, CSS,
  // icons, fonts) is cached too, so those pages can start offline.
  if (isPage && !isCitizenPage(url)) return;

  event.respondWith(
    fetch(request)
      .then((response) => {
        if (response.ok && (response.type === "basic" || response.type === "default")) {
          const copy = response.clone();
          caches.open(VERSION).then((cache) => cache.put(request, copy));
        }
        return response;
      })
      .catch(async () => {
        const cached = await caches.match(request, { ignoreSearch: isPage });
        if (cached) return cached;
        // Any citizen page offline -> the app shell, which knows how to show the outbox.
        if (isPage) {
          const shell = await caches.match(url.pathname.startsWith("/status") ? "/status" : "/citizen");
          if (shell) return shell;
        }
        return new Response("Offline", { status: 503, statusText: "Offline" });
      }),
  );
});

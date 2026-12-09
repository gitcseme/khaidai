// The Staff app's service worker, there so the app installs as a PWA on the Kitchen tablet. It caches nothing:
// the Kitchen screen must always show the live queue, and it says so loudly when it is offline.
self.addEventListener("install", () => self.skipWaiting());
self.addEventListener("activate", (event) => event.waitUntil(self.clients.claim()));
self.addEventListener("fetch", () => {
  // The network answers every request, as if there were no service worker.
});

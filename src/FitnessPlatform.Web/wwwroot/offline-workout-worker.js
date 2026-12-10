const cacheName = "reppath-offline-plan-shell-v1";
const shell = "/offline-workout.html";
const assets = [shell, "/offline-workout.js", "/offline-exercise-log.js"];

self.addEventListener("install", event => {
    event.waitUntil(caches.open(cacheName).then(cache => cache.addAll(assets)).then(() => self.skipWaiting()));
});

self.addEventListener("activate", event => {
    event.waitUntil(self.clients.claim());
});

self.addEventListener("fetch", event => {
    const url = new URL(event.request.url);
    if (url.origin !== self.location.origin || event.request.method !== "GET") return;
    if (assets.includes(url.pathname))
        event.respondWith(fetch(event.request).catch(() => caches.match(url.pathname)));
    else if (event.request.mode === "navigate" && ["/", "/workout", "/workout/plans", "/workout/history"].includes(url.pathname))
        event.respondWith(fetch(event.request).catch(() => caches.match(shell)));
});

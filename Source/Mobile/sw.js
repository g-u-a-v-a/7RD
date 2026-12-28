// Bump for every shell asset change, including HTML and icons.
const cacheName = 'sunday-shell-16';
const shell = ['/', '/app.js', '/app.css', '/star-v2-180.png', '/star-v2-192.png', '/star-v2-512.png', '/star-v2.svg', '/manifest.webmanifest'];
self.addEventListener('install', event => {
  event.waitUntil(caches.open(cacheName).then(cache => cache.addAll(shell)).then(() => self.skipWaiting()));
});
self.addEventListener('activate', event => {
  event.waitUntil((async () => {
    const old = (await caches.keys()).filter(name =>
      /^sunday-shell-[0-9]+$/.test(name) && name !== cacheName);
    await Promise.all(old.map(name => caches.delete(name)));
    await self.clients.claim();
  })());
});
self.addEventListener('fetch', event => {
  const r = event.request;
  const url = new URL(r.url);
  if (r.method !== 'GET' || url.origin !== self.location.origin ||
      url.search || r.headers.has('Authorization') || !shell.includes(url.pathname)) return;
  event.respondWith(caches.open(cacheName).then(cache =>
    cache.match(url.pathname).then(hit => hit || fetch(r))));
});

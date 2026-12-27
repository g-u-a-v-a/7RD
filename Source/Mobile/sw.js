const cacheName = 'sunday-shell-10';
const shell = ['/', '/app.js', '/app.css', '/icon-180.png', '/icon-192.png', '/icon-512.png', '/icon.svg', '/manifest.webmanifest'];
self.addEventListener('install', event => {
  event.waitUntil(caches.open(cacheName).then(cache => cache.addAll(shell)));
});
// Let existing clients finish on their original shell before retiring it.
self.addEventListener('activate', event => {
  event.waitUntil(caches.delete('sunday-shell-09'));
});
self.addEventListener('fetch', event => {
  const r = event.request;
  const url = new URL(r.url);
  if (r.method !== 'GET' || url.origin !== self.location.origin ||
      url.search || r.headers.has('Authorization') || !shell.includes(url.pathname)) return;
  event.respondWith(caches.open(cacheName).then(cache =>
    cache.match(url.pathname).then(hit => hit || fetch(r))));
});

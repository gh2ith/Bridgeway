// Only the public error screen and its assets may enter this cache.
const cacheName = 'bridgeway-offline-v1';
const assets = ['/page-assets/not-found/not-found.css', '/page-assets/not-found/recovery.js', '/assets/bridgeway-support-cap.svg'];
self.addEventListener('install', event => event.waitUntil((async () => {
  const cache = await caches.open(cacheName);
  const page = await fetch('/offline', { credentials: 'omit', cache: 'reload' });
  if (page.status !== 503 || !page.headers.get('Content-Type')?.includes('text/html')) throw new Error('Offline page unavailable');
  await cache.addAll(assets.map(path => new Request(path, { credentials: 'omit', cache: 'reload' })));
  await cache.put('/offline', page);
  await self.skipWaiting();
})()));
self.addEventListener('activate', event => event.waitUntil((async () => {
  for (const key of await caches.keys()) {
    if (key.startsWith('bridgeway-offline-') && key !== cacheName) await caches.delete(key);
  }
  await self.clients.claim();
})()));
self.addEventListener('fetch', event => {
  const request = event.request;
  const url = new URL(request.url);
  if (request.method !== 'GET' || url.origin !== self.location.origin || /^\/api(\/|$)/i.test(url.pathname)) return;
  // Razor fingerprints static assets (for example recovery.3lyyqq8jnl.js).
  const asset = url.pathname.replace(/\.[a-z0-9]{10}(?=\.(css|js|svg)$)/i, '');
  const fallback = request.mode === 'navigate' ? '/offline' : assets.find(path => path === asset);
  if (!fallback) return;
  event.respondWith(fetch(request).catch(async () => {
    const cache = await caches.open(cacheName);
    return await cache.match(fallback) || Response.error();
  }));
});

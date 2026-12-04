// Yayın sürümünün service worker'ı: uygulamanın tüm dosyalarını önbelleğe alır, internetsiz açılır.
// service-worker-assets.js derleme sırasında üretilir: her dosyanın adı ve özeti (hash) + sürüm.

self.importScripts("./service-worker-assets.js");

const cachePrefix = "kalori-defteri-";
const cacheName = `${cachePrefix}${self.assetsManifest.version}`;
const include = [/\.dll$/, /\.pdb$/, /\.wasm/, /\.html/, /\.js$/, /\.json$/, /\.css$/, /\.woff2?$/, /\.png$/, /\.svg$/, /\.ico$/, /\.blat$/, /\.dat$/, /\.webmanifest$/];
const exclude = [/^service-worker\.js$/];

// Uygulama bir alt klasörde de yayınlanabilir (GitHub Pages: /depo-adi/). Kök, bu dosyanın bulunduğu yerdir.
const base = new URL("./", self.location).href;
const assetUrls = new Set(self.assetsManifest.assets.map((a) => new URL(a.url, base).href));

self.addEventListener("install", (event) => event.waitUntil(install()));
self.addEventListener("activate", (event) => event.waitUntil(activate()));
self.addEventListener("fetch", (event) => {
  if (event.request.method !== "GET") return;
  event.respondWith(respond(event.request));
});

// Yeni sürüm kurulunca bekler; sayfadaki "Yenile" düğmesi bu mesajı yollar.
self.addEventListener("message", (event) => {
  if (event.data && event.data.type === "SKIP_WAITING") self.skipWaiting();
});

async function install() {
  const requests = self.assetsManifest.assets
    .filter((a) => include.some((p) => p.test(a.url)))
    .filter((a) => !exclude.some((p) => p.test(a.url)))
    .map((a) => new Request(new URL(a.url, base).href, { integrity: a.hash, cache: "no-cache" }));
  const cache = await caches.open(cacheName);
  await cache.addAll(requests);
}

async function activate() {
  const keys = await caches.keys();
  await Promise.all(keys.filter((k) => k.startsWith(cachePrefix) && k !== cacheName).map((k) => caches.delete(k)));
  await self.clients.claim();
}

async function respond(request) {
  const cache = await caches.open(cacheName);
  // Sayfa gezintilerinde her zaman önbellekteki index.html açılır (internet olsun olmasın).
  const isPage = request.mode === "navigate" && !assetUrls.has(request.url);
  const cached = await cache.match(isPage ? new URL("index.html", base).href : request);
  return cached || fetch(request);
}

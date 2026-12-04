// Geliştirme sırasında (dotnet run / watch) önbellek kullanılmaz; her istek ağdan gelir.
// İnternetsiz çalışan sürüm service-worker.published.js'tir ve yalnızca "dotnet publish" çıktısında yer alır.
self.addEventListener("install", () => self.skipWaiting());
self.addEventListener("activate", (event) => event.waitUntil(self.clients.claim()));
self.addEventListener("fetch", () => {});

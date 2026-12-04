// Service worker kaydı ve "Güncelleme var, yenile" bandı.
// Yeni sürüm arka planda kurulur ve bekler; kullanıcı Yenile'ye basınca devreye girer.
(function () {
  "use strict";
  if (!("serviceWorker" in navigator)) return;

  const banner = document.getElementById("update");
  const button = document.getElementById("update-reload");
  let waiting = null;
  let reloading = false;

  function show(worker) {
    waiting = worker;
    banner.hidden = false;
  }

  button.addEventListener("click", () => {
    button.disabled = true;
    if (waiting) waiting.postMessage({ type: "SKIP_WAITING" });
    else location.reload();
  });

  navigator.serviceWorker.addEventListener("controllerchange", () => {
    if (reloading) return;
    reloading = true;
    location.reload();
  });

  window.addEventListener("load", async () => {
    let reg;
    try {
      reg = await navigator.serviceWorker.register("service-worker.js", { updateViaCache: "none" });
    } catch (e) {
      console.warn("Service worker kaydedilemedi", e);
      return;
    }

    // Sayfa açıldığında zaten bekleyen bir sürüm olabilir.
    if (reg.waiting && navigator.serviceWorker.controller) show(reg.waiting);

    reg.addEventListener("updatefound", () => {
      const worker = reg.installing;
      if (!worker) return;
      worker.addEventListener("statechange", () => {
        // İlk kurulumda (controller yokken) bant gösterilmez.
        if (worker.state === "installed" && navigator.serviceWorker.controller) show(worker);
      });
    });

    // Uygulama öne geldikçe yeni sürüm var mı diye bak.
    const check = () => { if (document.visibilityState === "visible") reg.update().catch(() => {}); };
    document.addEventListener("visibilitychange", check);
    setInterval(check, 30 * 60 * 1000);
  });
})();

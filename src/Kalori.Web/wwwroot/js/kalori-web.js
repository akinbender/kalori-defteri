// Tarayıcı tarafı: IndexedDB, dosyalar, tema, yerel saat. Blazor'dan window.kalori üzerinden çağrılır.
(function () {
  "use strict";

  const DB_NAME = "kalori-defteri";
  const DB_VERSION = 2;  // 2: yiyecekler, S400, antrenman, adım
  const KEYS = { entries: "id", weights: "date", goals: "from", quick: "id", meta: "key", foods: "id", body: "id", workouts: "id", steps: "date" };

  let dbPromise = null;

  function openDb() {
    if (dbPromise) return dbPromise;
    dbPromise = new Promise((resolve, reject) => {
      const req = indexedDB.open(DB_NAME, DB_VERSION);
      req.onupgradeneeded = () => {
        const db = req.result;
        for (const [name, keyPath] of Object.entries(KEYS)) {
          if (!db.objectStoreNames.contains(name)) {
            const store = db.createObjectStore(name, { keyPath });
            if (name === "entries") store.createIndex("date", "date");
          }
        }
      };
      req.onsuccess = () => {
        const db = req.result;
        // Başka bir sekme yeni sürümü açarsa bağlantı kapanır; sonraki çağrı yeniden açar.
        db.onversionchange = () => { db.close(); dbPromise = null; };
        resolve(db);
      };
      req.onerror = () => { dbPromise = null; reject(req.error); };
      req.onblocked = () => console.warn("IndexedDB açılışı bekliyor: başka bir sekme eski sürümü kullanıyor.");
    });
    return dbPromise;
  }

  function done(tx) {
    return new Promise((resolve, reject) => {
      tx.oncomplete = () => resolve();
      tx.onabort = tx.onerror = () => reject(tx.error);
    });
  }

  function result(req) {
    return new Promise((resolve, reject) => {
      req.onsuccess = () => resolve(req.result);
      req.onerror = () => reject(req.error);
    });
  }

  async function run(store, mode, fn) {
    const db = await openDb();
    const tx = db.transaction(store, mode);
    const value = fn(tx.objectStore(store));
    await done(tx);
    return value instanceof IDBRequest ? value.result : value;
  }

  const db = {
    getAll: (store) => openDb().then((d) => result(d.transaction(store).objectStore(store).getAll())),
    put: (store, item) => run(store, "readwrite", (s) => { s.put(item); }),
    putMany: (store, items) => run(store, "readwrite", (s) => { for (const item of items) s.put(item); }),
    remove: (store, key) => run(store, "readwrite", (s) => { s.delete(key); }),
    clear: (store) => run(store, "readwrite", (s) => { s.clear(); }),
    getMeta: async (key) => {
      const d = await openDb();
      const row = await result(d.transaction("meta").objectStore("meta").get(key));
      return row ? row.value : null;
    },
    setMeta: (key, value) => run("meta", "readwrite", (s) => { s.put({ key, value }); }),
  };

  async function persist() {
    try {
      if (!navigator.storage || !navigator.storage.persist) return false;
      if (await navigator.storage.persisted()) return true;
      return await navigator.storage.persist();
    } catch {
      return false;
    }
  }

  const pad = (n) => String(n).padStart(2, "0");
  function today() {
    const d = new Date();
    return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
  }

  function onResume(ref) {
    const fire = () => { if (document.visibilityState === "visible") ref.invokeMethodAsync("Resume"); };
    document.addEventListener("visibilitychange", fire);
    window.addEventListener("focus", fire);
    // Uygulama gece yarısı açık kalırsa da gün değişsin.
    setInterval(fire, 60 * 1000);
  }

  // ---- Dosyalar ----

  function takeFile(input) {
    const file = input && input.files && input.files[0];
    if (!file) throw new Error("Dosya seçilmedi");
    input.value = ""; // aynı dosya yeniden seçilebilsin
    return file;
  }

  async function readXlsx(input) {
    const file = takeFile(input);
    const wb = XLSX.read(await file.arrayBuffer(), { type: "array" });
    const out = {};
    for (const name of wb.SheetNames) {
      const ws = wb.Sheets[name];
      if (!ws || !ws["!ref"]) { out[name] = []; continue; }
      // A1'den başlat ki satır numaraları Excel ile aynı olsun; tarihler seri numarası olarak gelir.
      const end = XLSX.utils.decode_range(ws["!ref"]).e;
      const range = XLSX.utils.encode_range({ s: { r: 0, c: 0 }, e: end });
      out[name] = XLSX.utils.sheet_to_json(ws, { header: 1, raw: true, defval: null, blankrows: true, range });
    }
    return out;
  }

  // Fotoğrafı küçült: uzun kenar en fazla 1568 px, JPEG. Telefon kamerası 12 MP; bu hem yüklemeyi
  // hem de Claude'a giden görüntü maliyetini düşürür, etiket ve ekran yazıları okunur kalır.
  async function readImage(input) {
    const file = takeFile(input);
    let source;
    try {
      source = await createImageBitmap(file, { imageOrientation: "from-image" });
    } catch {
      source = await new Promise((resolve, reject) => {
        const img = new Image();
        img.onload = () => resolve(img);
        img.onerror = reject;
        img.src = URL.createObjectURL(file);
      });
    }
    const w = source.width, h = source.height;
    const scale = Math.min(1, 1568 / Math.max(w, h));
    const canvas = document.createElement("canvas");
    canvas.width = Math.round(w * scale);
    canvas.height = Math.round(h * scale);
    canvas.getContext("2d").drawImage(source, 0, 0, canvas.width, canvas.height);
    const blob = await new Promise((resolve) => canvas.toBlob(resolve, "image/jpeg", 0.85));
    const dataUrl = await new Promise((resolve) => { const r = new FileReader(); r.onload = () => resolve(r.result); r.readAsDataURL(blob); });
    return { base64: String(dataUrl).split(",")[1], mime: "image/jpeg" };
  }

  async function readText(input) {
    return await takeFile(input).text();
  }

  // iOS'ta ana ekrandan açılan uygulamada indirme bağlantısı güvenilir değil; paylaş sayfası açılır.
  async function deliver(blob, fileName) {
    const file = new File([blob], fileName, { type: blob.type });
    const standalone = window.navigator.standalone === true;
    if (standalone && navigator.canShare && navigator.canShare({ files: [file] })) {
      try { await navigator.share({ files: [file], title: fileName }); return; }
      catch (e) { if (e && e.name === "AbortError") return; }
    }
    const url = URL.createObjectURL(blob);
    const a = document.createElement("a");
    a.href = url;
    a.download = fileName;
    document.body.appendChild(a);
    a.click();
    a.remove();
    setTimeout(() => URL.revokeObjectURL(url), 10000);
  }

  async function saveXlsx(fileName, sheetName, rows) {
    const ws = XLSX.utils.aoa_to_sheet(rows);
    ws["!cols"] = [{ wch: 11 }, { wch: 14 }, { wch: 60 }, { wch: 8 }, { wch: 8 }, { wch: 13 }, { wch: 6 }];
    const wb = XLSX.utils.book_new();
    XLSX.utils.book_append_sheet(wb, ws, sheetName);
    const data = XLSX.write(wb, { bookType: "xlsx", type: "array" });
    await deliver(new Blob([data], { type: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" }), fileName);
  }

  async function saveText(fileName, text, mime) {
    await deliver(new Blob([text], { type: mime }), fileName);
  }

  // ---- Tema ----

  const THEME_COLORS = { light: "#ffffff", dark: "#000000" };

  function setTheme(theme) {
    const root = document.documentElement;
    if (theme === "light" || theme === "dark") root.dataset.theme = theme;
    else delete root.dataset.theme;
    const dark = theme === "dark" || (theme !== "light" && matchMedia("(prefers-color-scheme: dark)").matches);
    for (const meta of document.querySelectorAll('meta[name="theme-color"]')) {
      if (theme === "system") meta.content = meta.media.includes("dark") ? THEME_COLORS.dark : THEME_COLORS.light;
      else meta.content = dark ? THEME_COLORS.dark : THEME_COLORS.light;
    }
  }

  // Kayıtlı tema Blazor açılmadan uygulansın (açılış ekranı yanlış renkte görünmesin).
  db.getMeta("theme").then((t) => { if (t) setTheme(t); }).catch(() => {});

  window.kalori = {
    db,
    persist,
    today,
    hour: () => new Date().getHours(),
    now: () => Date.now(),
    onResume,
    files: { readXlsx, readText, readImage, saveXlsx, saveText },
    setTheme,
  };
})();

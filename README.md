# Kalori defteri

Telefona kurulabilen, internetsiz çalışan, tek kullanıcılı kalori ve kilo defteri (PWA).
Blazor WebAssembly (.NET 10) ile yazıldı; çıktı statik dosyalardır. Node veya npm gerekmez.

- Veriler tarayıcının IndexedDB deposunda durur; açılışta `navigator.storage.persist()` istenir.
- Kişisel veri repoda yoktur. Kayıtlar yalnızca içe aktarmayla gelir (`kalori_takip.xlsx` ya da JSON yedeği).
- Açık ve koyu tema: varsayılan olarak telefonun ayarını izler; Ayarlar > Görünüm'den sabitlenebilir.

## Yapı

```
src/Kalori.Core     Arayüz (Razor), hesaplamalar, içe/dışa aktarma kuralları, stil (wwwroot/kalori.css)
  Logic/Calc.cs        hedef geçmişi, çubuklar (%5 aşım kırmızı, proteinde değil), 14 gün ortalaması
  Logic/XlsxImport.cs  kalori_takip.xlsx düzeni (Günlük Kayıt / Kilo Takibi / Profil)
  Services/AppState.cs uygulama durumu, geri alma, yedek
  Logic/Goals.cs       hedef formülü (Excel Profil sayfası)
  Logic/FoodMath.cs    yiyecek kütüphanesi: metni çözme, grama göre hesap
  Logic/Weekly.cs      haftalık özet
  Services/Estimator.cs  fotoğraf/metin tahmini istemcisi (/api/ üzerinden)
  Config/nutrition.json  hesaplamada kullanılacak etiket değerleri
src/Kalori.Web      Tarayıcı tarafı: IndexedDB, SheetJS, service worker, manifest, ikonlar
src/Kalori.Api      Fotoğraf servisi: Claude API anahtarını bilgisayarda tutar (/api/meal, /api/label, /api/scale)
tests/              xUnit testleri (hesaplamalar, içe aktarma, durum, formül, kütüphane)
tools/serve-phone.py  yayın çıktısını aynı Wi-Fi'deki telefona HTTPS ile sunar, /api/ isteklerini servise aktarır
tools/serve.py      yayın çıktısını HTTP ile sunar (cloudflared tüneli için)
tools/make-icons.py ikonları yeniden üretir
```

## Geliştirme

```bash
dotnet test tests/Kalori.Core.Tests
```

```bash
dotnet watch --project src/Kalori.Web
```

`dotnet watch` 0.0.0.0:5173 üzerinde dinler; aynı Wi-Fi'deki telefondan `http://<bilgisayar-ip>:5173`
ile açılır. Geliştirme modunda service worker önbellek kullanmaz (her değişiklik hemen görünür).
İnternetsiz açılmayı ve "Ana Ekrana Ekle"yi denemek için yayın çıktısını kullan:

```bash
dotnet publish src/Kalori.Web -c Release -o publish
```

```bash
python3 tools/serve.py
```

## Telefondan HTTPS ile test (cloudflared)

Service worker ve ana ekrana ekleme HTTPS ister (yalnızca `localhost` istisnadır). Geçici bir tünel:

1. cloudflared'i kur (bir kez). Ubuntu/Debian:

   ```bash
   curl -L -o cloudflared.deb https://github.com/cloudflare/cloudflared/releases/latest/download/cloudflared-linux-amd64.deb
   ```

   ```bash
   sudo dpkg -i cloudflared.deb
   ```

2. Bir terminalde yayın çıktısını sun: `python3 tools/serve.py` (port 5173).
3. İkinci terminalde tüneli aç:

   ```bash
   cloudflared tunnel --url http://localhost:5173
   ```

4. Çıktıdaki `https://<rastgele>.trycloudflare.com` adresini telefonda aç.
5. Ana ekrana ekle (aşağıya bak), bir kez internetle açıp kapat, sonra uçak modunda aç.

Tünel adresi her başlatmada değişir ve farklı adres farklı uygulama sayılır (veriler adrese bağlıdır).
Kalıcı kullanım için GitHub Pages adresini kullan.

## Kalıcı yayın: GitHub Pages

`.github/workflows/deploy.yml` main dalına her gönderimde testleri çalıştırır, yayınlar ve Pages'e koyar.
`<base href>` depo adına göre otomatik ayarlanır (`/depo-adi/`; `kullanici.github.io` deposunda `/`).

1. GitHub'da depo oluştur ve bu klasörü gönder.
2. Depo > Settings > Pages > Source: **GitHub Actions**.
3. Actions sekmesinde iş akışı bitince adres: `https://<kullanici>.github.io/<depo>/`.

Yeni sürüm yayınlandığında açık uygulamada üstte "Güncelleme var · Yenile" bandı çıkar.

## Telefona kurulum

**iPhone (Safari)**
1. Adresi Safari'de aç (başka tarayıcıda olmaz).
2. Paylaş düğmesi > **Ana Ekrana Ekle** > Ekle.
3. Ana ekrandaki "Kalori" ikonundan aç; ilk açılışta Excel dosyasını seç (Dosyalar uygulamasından).
4. iOS, ana ekrana eklenmiş uygulamanın verisini kalıcı tutar; yine de ara sıra Ayarlar > JSON yedeği indir.

**Android (Chrome)**
1. Adresi Chrome'da aç.
2. Menü (⋮) > **Uygulamayı yükle** (ya da "Ana ekrana ekle") > Yükle.
3. Uygulama çekmecesinden "Kalori"yi aç, Excel dosyasını seç.

## Veri

- **İçe aktarma (Excel):** Günlük Kayıt'ta 4. satır başlık; A sütununda tarih olan satır yeni günü başlatır,
  altındaki satırlarda B-G öğün, içerik, kcal, P, K, Y. Kilo Takibi'nde 5. satırdan A tarih, B kg.
  Profil'de A32'den itibaren tarihli hedefler. Aynı dosya ikinci kez aktarılırsa var olan kayıtlar eklenmez.
- **Dışa aktarma:** xlsx (Tarih, Öğün, İçerik, Kalori, Protein, Karbonhidrat, Yağ) ve JSON yedeği.
- `.gitignore` tüm `.xlsx` dosyalarını ve yedek JSON'larını dışarıda tutar.

## Yiyecek kütüphanesi

Ayarlar > Yiyecek kütüphanesi. Her yiyecek 100 g (ya da 100 ml) başına değerlerle bir kez kaydedilir;
"ölçek = 32 g", "adet = 50 g" gibi ölçüler eklenebilir. Kayıt eklerken "45 g yulaf, 1 ölçek protein tozu,
200 g süt" yazınca kalemler kütüphaneden grama göre hesaplanır (internetsiz). Kütüphanede olmayan kalem
"Kütüphanede yok" diye işaretlenir; "Yiyecek ekle" ile etiket fotoğrafından ya da elle eklenir.

## Vücut, hareket, haftalık özet

- **Vücut sekmesi:** Xiaomi S400 ölçümlerinin hepsi (kilo, yağ %, yağ/yağsız/kas kütlesi, iç organ yağı,
  su, protein, kemik, BMR, metabolik yaş, BMI, vücut puanı, nabız). Ekran görüntüsünden doldurulabilir.
- **Tartı günü (varsayılan cumartesi):** Aç karnına S400 ölçümü girilince hedef, Excel'deki Profil formülüyle
  yeniden hesaplanır ve o günden itibaren geçerli olur (eski günler değişmez). O gün kaçtıysa haftanın ilk aç
  ölçümü sayılır. Ayarlar > Profil'den formül girdileri, tartı günü ve otomatik güncelleme değiştirilir.
  Formül: BMR = 370 + 21,6 × yağsız kütle (yoksa Mifflin-St Jeor), bakım = BMR × aktivite,
  hedef = bakım × (1 − açık) onlara yuvarlanır, protein = kilo × 1,8, yağ = kilo × 0,85, kalan karbonhidrat.
- **Gün ekranı > Hareket:** günlük adım ve antrenmanlar (bileklik kalorisi bilgi içindir, hedefe eklenmez).
- **Geçmiş > Haftalık:** pazartesi başlayan haftalar; ortalama kalori/protein ve hedef, kilo değişimi,
  antrenman sayısı ve süresi, ortalama adım, S400 değişimi.
- Excel içe aktarma bunların hepsini de okur: S400 tablosu, Antrenman ve adım tabloları, Profil girdileri
  (tablolar satır numarasına göre değil başlıklarına göre bulunur).

## Fotoğrafla tahmin (Claude)

Üç yerde: kayıt eklerken **Fotoğraf** / **Hesapla**, yiyecek eklerken **Etiket fotoğrafından doldur**,
S400 ölçümünde **Ekran görüntüsünden doldur**. Kütüphanedeki yiyecekler kimlikleriyle döner ve değerleri
uygulama kendi kütüphanesinden grama göre hesaplar; yalnızca kütüphanede olmayan kalemler "tahmin" olur.
Hesaplanamazsa form elle doldurulur.

API anahtarı telefonda durmaz. `tools/serve-phone.py` anahtarı bulursa bilgisayarda `src/Kalori.Api`
servisini (resmi Anthropic C# SDK'sı) başlatır ve `/api/` isteklerini ona aktarır.

**Model ve maliyet.** Varsayılan model en ucuzu, `claude-haiku-5-5` (100K token altı istemlerde girdi
$0,10, çıktı $0,50 / milyon token). Fotoğraf 1568 px'e küçültüldüğü için yaklaşık 2.350 görüntü tokenı
tutar; istekle birlikte fotoğraf başına yaklaşık 0,1 cent, yani 5 dolarlık krediyle birkaç bin fotoğraf.
Daha güçlü bir model istenirse sunucuyu `KALORI_MODEL` ile başlat (Sonnet 5.5 yaklaşık 20 kat,
Opus 5.5 yaklaşık 40 kat pahalı):

```bash
KALORI_MODEL=claude-sonnet-5-5 python3 tools/serve-phone.py
```

Claude API'nin ücretsiz katmanı ve yeni hesaplara ücretsiz kredisi yok; console.anthropic.com'da en az
5 dolar kredi yüklenir. Claude Max, Ultra ya da Team aboneliği olanlar abonelikle gelen aylık API kredisini
kullanabilir. Haiku 5.5'te güvenlik sınıflandırıcısı bir isteği reddederse yedek modele yönlendirme yoktur;
o durumda "Hesaplanamadı" görünür ve değerler elle girilir.
Anahtarı bir kez proje kökündeki `.anthropic-key` dosyasına koy (repoya girmez) ya da `ANTHROPIC_API_KEY`
ortam değişkeniyle ver, sonra sunucuyu yeniden başlat:

```bash
nano .anthropic-key
```

```bash
python3 tools/serve-phone.py
```

Çıktıda "Fotoğrafla tahmin: hazır." yazmalı; uygulamada Ayarlar > Fotoğrafla tahmin "Açık" görünür.
Fotoğraf telefonda uzun kenarı 1568 px JPEG'e küçültülür. Telefon bilgisayara ulaşamazken (ev dışında)
fotoğraf düğmeleri kapalı görünür; kütüphane ve elle giriş çalışmaya devam eder.

Hesaplamada kullanılan etiket değerleri ve tartım kuralları `src/Kalori.Core/Config/nutrition.json`
dosyasındadır ve her isteğe eklenir.

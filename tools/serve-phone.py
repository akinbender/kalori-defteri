"""Uygulamayı bu bilgisayardan aynı Wi-Fi'deki telefona HTTPS ile sunar.

    dotnet publish src/Kalori.Web -c Release -o publish
    python3 tools/serve-phone.py

Telefonda https://<bilgisayar-ip>:8443 adresini aç ve ana ekrana ekle. Service worker ve
"Ana Ekrana Ekle" HTTPS ister; bu yüzden .phone-certs/ içinde yerel bir sertifika yetkilisi (CA)
tutulur. Telefon bu CA'ya bir kez güvenince (ca.crt, http://<ip>:5173/ca.crt adresinden indirilir)
sunucu sertifikası her başlangıçta güncel IP için yeniden üretilir, telefonda başka bir şey gerekmez.
Gerekenler: Python 3 ve openssl komutu.

Fotoğrafla tahmin için Claude API anahtarı ya ANTHROPIC_API_KEY ortam değişkeninde ya da proje
kökündeki .anthropic-key dosyasında durur (repoya girmez). Anahtar varsa src/Kalori.Api servisi
127.0.0.1:5180'de başlatılır ve /api/ istekleri ona aktarılır; anahtar telefona hiç gitmez.
"""
import functools
import http.server
import pathlib
import socket
import ssl
import sys
import subprocess
import json
import os
import threading
import time
import urllib.error
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parent.parent
SITE = ROOT / "publish" / "wwwroot"
CERTS = ROOT / ".phone-certs"
HTTP_PORT, HTTPS_PORT = 5173, 8443
API = "http://127.0.0.1:5180"
api_process = None

TYPES = {
    ".wasm": "application/wasm",
    ".webmanifest": "application/manifest+json",
    ".js": "text/javascript",
    ".json": "application/json",
    ".dat": "application/octet-stream",
    ".blat": "application/octet-stream",
    ".woff2": "font/woff2",
    ".svg": "image/svg+xml",
    ".crt": "application/x-x509-ca-cert",
}


def local_addresses():
    found = subprocess.run(["hostname", "-I"], capture_output=True, text=True).stdout.split()
    addresses = [a for a in found if ":" not in a and not a.startswith("172.17.")]
    if not addresses:
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as probe:
            probe.connect(("192.0.2.1", 9))  # hiçbir şey gönderilmez; yalnızca çıkış adresi seçilir
            addresses = [probe.getsockname()[0]]
    return addresses


def openssl(*args):
    subprocess.run(["openssl", *map(str, args)], check=True, capture_output=True)


def make_certificates(addresses, mdns_name):
    CERTS.mkdir(exist_ok=True)
    ca_key, ca_crt = CERTS / "ca.key", CERTS / "ca.crt"
    if not ca_crt.exists():
        openssl("req", "-x509", "-newkey", "rsa:2048", "-nodes", "-keyout", ca_key, "-out", ca_crt,
                "-days", "825", "-subj", "/CN=Kalori Local Dev CA",
                "-addext", "basicConstraints=critical,CA:TRUE",
                "-addext", "keyUsage=critical,keyCertSign,cRLSign")
        ca_key.chmod(0o600)

    # iOS: subjectAltName, serverAuth ve en fazla 825 gün ister.
    names = ",".join([f"IP:{a}" for a in addresses] + [f"DNS:{mdns_name}", "DNS:localhost"])
    ext = CERTS / "server.ext"
    ext.write_text(f"subjectAltName={names}\nextendedKeyUsage=serverAuth\n"
                   "basicConstraints=CA:FALSE\nkeyUsage=digitalSignature,keyEncipherment\n")
    openssl("req", "-newkey", "rsa:2048", "-nodes", "-keyout", CERTS / "server.key",
            "-out", CERTS / "server.csr", "-subj", f"/CN={addresses[0]}")
    openssl("x509", "-req", "-in", CERTS / "server.csr", "-CA", ca_crt, "-CAkey", ca_key,
            "-CAcreateserial", "-out", CERTS / "server.crt", "-days", "800", "-extfile", ext)
    (CERTS / "server.key").chmod(0o600)


class Server(http.server.ThreadingHTTPServer):
    """HTTPS el sıkışması başarısız olursa (telefon sertifikaya güvenmiyor) bunu yazar; yoksa sessizce kaybolur."""

    def get_request(self):
        sock, addr = self.socket.accept()
        if isinstance(sock, ssl.SSLSocket):
            try:
                sock.settimeout(10)
                sock.do_handshake()
                sock.settimeout(None)
            except (ssl.SSLError, OSError) as e:
                reason = getattr(e, "reason", None) or e.__class__.__name__
                print(f"{time.strftime('%H:%M:%S')}  {addr[0]:<15} :{self.server_address[1]}  HTTPS reddedildi ({reason}): "
                      "telefon sertifikaya güvenmiyor olabilir, /ca.crt kurulumuna bak", flush=True)
                sock.close()
                raise
        return sock, addr


class Handler(http.server.SimpleHTTPRequestHandler):
    extensions_map = {**http.server.SimpleHTTPRequestHandler.extensions_map, **TYPES}

    def translate_path(self, path):
        # Telefona yüklenecek CA sertifikası: /ca.crt (özel anahtar asla sunulmaz).
        if path.split("?")[0] == "/ca.crt":
            return str(CERTS / "ca.crt")
        return super().translate_path(path)

    def end_headers(self):
        # Bozuk isteklerde (ör. HTTP portuna HTTPS) path atanmadan hata yanıtı gönderilir.
        path = getattr(self, "path", "").split("?")[0]
        if path.endswith(("service-worker.js", "service-worker-assets.js", "/", ".html")):
            self.send_header("Cache-Control", "no-cache")
        super().end_headers()

    def log_message(self, fmt, *args):
        pass

    # Sayfa ve API isteklerini tek satırla yaz (dosya istekleri yazılmaz): telefonun ulaşıp ulaşmadığı görünür.
    def log_request(self, code="-", size="-"):
        path = getattr(self, "path", "").split("?")[0]
        if path in ("/", "/index.html", "/ca.crt", "/service-worker.js") or path.startswith("/api/"):
            port = self.server.server_address[1]
            print(f"{time.strftime('%H:%M:%S')}  {self.client_address[0]:<15} :{port}  {self.command} {path}  {code}", flush=True)

    # ---- /api/ -> Kalori.Api ----

    def do_GET(self):
        if self.path.startswith("/api/"):
            return self.forward(None)
        return super().do_GET()

    def do_POST(self):
        if not self.path.startswith("/api/"):
            return self.send_error(405)
        length = int(self.headers.get("Content-Length") or 0)
        if length > 12 * 1024 * 1024:
            return self.send_error(413)
        return self.forward(self.rfile.read(length))

    def forward(self, body):
        if api_process is None or api_process.poll() is not None:
            ready = {"ready": False, "reason": "Fotoğraf servisi kapalı (API anahtarı yok)"}
            return self.reply(200 if self.path == "/api/status" else 503, json.dumps(ready).encode())
        request = urllib.request.Request(API + self.path, data=body, method="POST" if body is not None else "GET",
                                         headers={"Content-Type": "application/json"})
        try:
            with urllib.request.urlopen(request, timeout=120) as response:
                return self.reply(response.status, response.read())
        except urllib.error.HTTPError as e:
            return self.reply(e.code, e.read())
        except (urllib.error.URLError, TimeoutError, ConnectionError):
            return self.reply(503, json.dumps({"error": "Fotoğraf servisi yanıt vermiyor"}).encode())

    def reply(self, status, payload):
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(payload)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(payload)


def api_key():
    key = os.environ.get("ANTHROPIC_API_KEY", "").strip()
    path = ROOT / ".anthropic-key"
    if not key and path.exists():
        key = path.read_text(encoding="utf-8").strip()
    return key


def start_api():
    """Anahtar varsa fotoğraf servisini (src/Kalori.Api) arka planda başlatır."""
    global api_process
    key = api_key()
    if not key:
        print("Fotoğrafla tahmin: kapalı (ANTHROPIC_API_KEY ya da .anthropic-key yok).")
        return
    env = {**os.environ, "ANTHROPIC_API_KEY": key, "ASPNETCORE_URLS": API, "DOTNET_NOLOGO": "1"}
    api_process = subprocess.Popen(
        ["dotnet", "run", "--project", str(ROOT / "src" / "Kalori.Api"), "-c", "Release", "--no-launch-profile"],
        env=env, stdout=subprocess.DEVNULL, stderr=subprocess.STDOUT)
    for _ in range(120):
        try:
            with urllib.request.urlopen(API + "/api/status", timeout=1) as r:
                if json.load(r).get("ready"):
                    print("Fotoğrafla tahmin: hazır.")
                    return
        except (urllib.error.URLError, ConnectionError, TimeoutError, ValueError):
            pass
        if api_process.poll() is not None:
            break
        time.sleep(1)
    print("Fotoğrafla tahmin: servis başlatılamadı (dotnet run src/Kalori.Api ile dene).")


def print_urls(addresses, mdns_name):
    for a in addresses:
        print(f"  Uygulama:          https://{a}:{HTTPS_PORT}")
    print(f"  (mDNS adıyla):     https://{mdns_name}:{HTTPS_PORT}")
    for a in addresses:
        print(f"  Sertifika (1 kez): http://{a}:{HTTP_PORT}/ca.crt")


def follow_network(context, addresses, mdns_name):
    """Ağ değişince (yeni IP) sunucu sertifikasını yeniden üretir; yeniden başlatmak gerekmez."""
    while True:
        time.sleep(15)
        try:
            now = local_addresses()
        except Exception:
            continue
        if now == addresses:
            continue
        addresses = now
        make_certificates(addresses, mdns_name)
        context.load_cert_chain(CERTS / "server.crt", CERTS / "server.key")
        print("\nAğ değişti, sertifika yenilendi.", flush=True)
        print_urls(addresses, mdns_name)
        sys.stdout.flush()


def main():
    if not (SITE / "index.html").exists():
        raise SystemExit("Önce yayınla: dotnet publish src/Kalori.Web -c Release -o publish")

    addresses = local_addresses()
    mdns_name = socket.gethostname().lower() + ".local"
    make_certificates(addresses, mdns_name)

    handler = functools.partial(Handler, directory=str(SITE))
    plain = Server(("0.0.0.0", HTTP_PORT), handler)
    secure = Server(("0.0.0.0", HTTPS_PORT), handler)
    context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    context.load_cert_chain(CERTS / "server.crt", CERTS / "server.key")
    # El sıkışması get_request içinde yapılır ki başarısızlık yazılabilsin.
    secure.socket = context.wrap_socket(secure.socket, server_side=True, do_handshake_on_connect=False)
    threading.Thread(target=plain.serve_forever, daemon=True).start()
    start_api()
    threading.Thread(target=follow_network, args=(context, addresses, mdns_name), daemon=True).start()

    print("Kalori defteri yayında.\n")
    print_urls(addresses, mdns_name)
    print("\nAğ değişirse sertifika kendiliğinden yenilenir. Durdurmak için Ctrl+C.", flush=True)
    try:
        secure.serve_forever()
    except KeyboardInterrupt:
        pass
    finally:
        if api_process is not None:
            api_process.terminate()


if __name__ == "__main__":
    main()

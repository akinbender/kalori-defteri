"""Yayın çıktısını (publish/wwwroot) yerel ağa sunar. Service worker ve internetsiz açılma
yalnızca yayın çıktısında vardır; telefonda bu sürümü test et.

    dotnet publish src/Kalori.Web -c Release -o publish
    python3 tools/serve.py            # http://0.0.0.0:5173
    cloudflared tunnel --url http://localhost:5173   # telefondan HTTPS ile açmak için

Yalnızca Python 3 standart kütüphanesi gerekir.
"""
import functools
import http.server
import pathlib
import socket
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
SITE = ROOT / "publish" / "wwwroot"
PORT = int(sys.argv[1]) if len(sys.argv) > 1 else 5173


class Handler(http.server.SimpleHTTPRequestHandler):
    extensions_map = {
        **http.server.SimpleHTTPRequestHandler.extensions_map,
        ".wasm": "application/wasm",
        ".webmanifest": "application/manifest+json",
        ".js": "text/javascript",
        ".mjs": "text/javascript",
        ".json": "application/json",
        ".dat": "application/octet-stream",
        ".blat": "application/octet-stream",
        ".woff2": "font/woff2",
        ".svg": "image/svg+xml",
    }

    def end_headers(self):
        # Service worker ve index.html her seferinde sorulsun; yeni sürüm hemen fark edilsin.
        path = self.path.split("?")[0]
        if path.endswith(("service-worker.js", "service-worker-assets.js", "/", ".html")):
            self.send_header("Cache-Control", "no-cache")
        super().end_headers()

    def log_message(self, fmt, *args):
        pass


def lan_address():
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as probe:
        try:
            probe.connect(("192.0.2.1", 9))  # hiçbir şey gönderilmez; yalnızca çıkış adresi seçilir
            return probe.getsockname()[0]
        except OSError:
            return "127.0.0.1"


def main():
    if not (SITE / "index.html").exists():
        sys.exit("Önce yayınla: dotnet publish src/Kalori.Web -c Release -o publish")
    handler = functools.partial(Handler, directory=str(SITE))
    server = http.server.ThreadingHTTPServer(("0.0.0.0", PORT), handler)
    print(f"Bilgisayarda: http://localhost:{PORT}")
    print(f"Aynı Wi-Fi'deki telefonda: http://{lan_address()}:{PORT}  (service worker için HTTPS gerekir)")
    print(f"HTTPS tüneli: cloudflared tunnel --url http://localhost:{PORT}")
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass


if __name__ == "__main__":
    main()

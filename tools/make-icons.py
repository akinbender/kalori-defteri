"""Uygulama ikonlarını üretir (besin etiketi motifi: kalın çizgi, "kcal", vurgu çubuğu).

    python3 tools/make-icons.py

Pillow gerekir. Çıktı: src/Kalori.Web/wwwroot/icons/
"""
import pathlib
from PIL import Image, ImageDraw, ImageFont

ROOT = pathlib.Path(__file__).resolve().parent.parent
FONT = ROOT / "src/Kalori.Core/wwwroot/fonts/archivo-latin.woff2"
OUT = ROOT / "src/Kalori.Web/wwwroot/icons"
INK, ACCENT, PAPER = (11, 11, 12), (232, 67, 46), (255, 255, 255)
S = 1024


def font(size):
    f = ImageFont.truetype(str(FONT), size)
    f.set_variation_by_axes([900, 88])  # ağırlık, genişlik
    return f


def draw_mark(scale):
    """1024'lük tuval; işaret merkezde, kenar uzunluğunun 'scale' oranında bir kutuya sığar."""
    img = Image.new("RGB", (S, S), PAPER)
    d = ImageDraw.Draw(img)
    box = S * scale
    left = (S - box) / 2
    top = (S - box) / 2

    f = font(int(box * 0.47))
    text = "kcal"
    l, t, r, b = d.textbbox((0, 0), text, font=f)
    tw, th = r - l, b - t

    bar = box * 0.105
    gap = box * 0.085
    thin = box * 0.032
    total_h = bar + gap + th + gap + thin + gap * 0.7 + bar
    y = top + (box - total_h) / 2
    width = tw

    x0 = (S - width) / 2
    d.rectangle([x0, y, x0 + width, y + bar], fill=INK)
    y += bar + gap
    d.text((x0 - l, y - t), text, font=f, fill=INK)
    y += th + gap
    d.rectangle([x0, y, x0 + width, y + thin], fill=INK)
    y += thin + gap * 0.7
    d.rectangle([x0, y, x0 + width * 0.46, y + bar], fill=ACCENT)
    return img


def save(img, name, size):
    img.resize((size, size), Image.LANCZOS).save(OUT / name, optimize=True)


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    plain = draw_mark(0.70)        # "any": hafif kenar boşluğu
    maskable = draw_mark(0.56)     # maskable: %80'lik güvenli dairenin içinde kalır
    apple = draw_mark(0.66)        # iOS köşeleri kendisi yuvarlar; saydamlık yok
    small = draw_mark(0.86)        # sekme ikonu: küçük boyutta okunabilsin

    save(plain, "icon-192.png", 192)
    save(plain, "icon-512.png", 512)
    save(maskable, "maskable-192.png", 192)
    save(maskable, "maskable-512.png", 512)
    save(apple, "apple-touch-icon.png", 180)
    save(small, "favicon-32.png", 32)

    (OUT / "icon.svg").write_text(
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32">'
        '<rect width="32" height="32" rx="7" fill="#fff"/>'
        '<rect x="5" y="6" width="22" height="4" fill="#0b0b0c"/>'
        '<rect x="5" y="13" width="22" height="2" fill="#0b0b0c"/>'
        '<rect x="5" y="18" width="22" height="1.5" fill="#0b0b0c"/>'
        '<rect x="5" y="22" width="11" height="4" fill="#e8432e"/>'
        "</svg>\n",
        encoding="utf-8",
    )
    print("İkonlar yazıldı:", OUT)


if __name__ == "__main__":
    main()

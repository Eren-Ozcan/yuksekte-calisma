# Renders the shop sign faces of the Working at Height street (user feedback 2026-12-08: the pixel-font signs looked
# uniform and broken). Real typefaces (SIL Open Font License, Tools/Fonts), varied layouts and colours.
# Run: python -I Tools/signs.py <project root>
# Output: Assets/Textures/Signs/sign_NN.png (3072 x 256, 12:1, the shape of a shop fascia) and Assets/Textures/Signs/signs.json, read by
# SiteDetails.Shopfront. Each entry: the shop word (for the interior), the file, the board colour (the sign quad sits on
# a board box of that colour, so a wider shop shows more plain board around the face) and an optional accent stripe.
import json
import os
import random
import sys

from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = sys.argv[1] if len(sys.argv) > 1 else os.getcwd()
FONTS = os.path.join(ROOT, "Tools", "Fonts")
OUT = os.path.join(ROOT, "Assets", "Textures", "Signs")
os.makedirs(OUT, exist_ok=True)

W, H = 3072, 256

BOLD = ["ArchivoBlack-Regular.ttf", "AlfaSlabOne-Regular.ttf"]
CONDENSED = ["Anton-Regular.ttf", "BebasNeue-Regular.ttf", "FrancoisOne-Regular.ttf"]
SCRIPT = ["Pacifico-Regular.ttf"]

# (word for the interior, sign title, second line or None)
SHOPS = [
    ("ECZANE", "ECZANE", None), ("ECZANE", "ŞİFA ECZANESİ", None), ("ECZANE", "ECZANE", "Hayat Eczanesi"),
    ("MARKET", "YILDIZ MARKET", None), ("MARKET", "MARKET", "Şarküteri • Kuruyemiş"), ("MARKET", "Güler Market", None),
    ("BAKKAL", "BAKKAL", None), ("BAKKAL", "Kardeşler Bakkaliyesi", None),
    ("FIRIN", "FIRIN", "Ekmek • Simit • Poğaça"), ("FIRIN", "Ekmek Fırını", None),
    ("KUAFÖR", "KUAFÖR", "Bayan • Erkek"), ("KUAFÖR", "Salon Nur", "Kuaför"),
    ("BERBER", "BERBER", None), ("BERBER", "Usta Berber", None),
    ("EMLAK", "EMLAK", "Satılık • Kiralık"), ("EMLAK", "GÜVEN EMLAK", None),
    ("BÜFE", "BÜFE", None), ("BÜFE", "Tost • Ayran", None),
    ("TERZİ", "TERZİ", "Tadilat yapılır"), ("NALBUR", "NALBUR", "Hırdavat • Boya"),
    ("KIRTASİYE", "KIRTASİYE", "Fotokopi"), ("KASAP", "KASAP", None), ("KASAP", "Öz Kasap", None),
    ("LOKANTA", "LOKANTA", "Ev Yemekleri"), ("LOKANTA", "Ev Yemekleri", None),
    ("PASTANE", "Pastane", None), ("ÇİÇEKÇİ", "Çiçekçi", None), ("OPTİK", "OPTİK", None),
    ("TELEFONCU", "TELEFON", "Aksesuar • Tamir"), ("SİGORTA", "SİGORTA", "Kasko • Trafik"),
]

# (board, ink, accent)
PALETTES = [
    ("1F4E9A", "FFFFFF", "F2C230"), ("B3261E", "FFFFFF", None), ("F2C230", "1A1A1A", "B3261E"),
    ("1E6B3A", "FFFFFF", None), ("FFFFFF", "B3261E", "B3261E"), ("FFFFFF", "1F4E9A", "1F4E9A"),
    ("1A1A1A", "E8C36A", None), ("F07F1E", "FFFFFF", None), ("6B2D7A", "FFFFFF", None),
    ("0E7C86", "FFFFFF", "FFFFFF"), ("F4F1E8", "2B2B2B", "B3261E"), ("8B1E2D", "F4E3C1", None),
]


def hexcol(h):
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


def fit_font(path, text, max_w, max_h):
    size = max_h
    while size > 10:
        font = ImageFont.truetype(path, size)
        box = font.getbbox(text)
        if box[2] - box[0] <= max_w and box[3] - box[1] <= max_h:
            return font
        size -= 4
    return ImageFont.truetype(path, 10)


def draw_centered(draw, text, font, cx, cy, fill, stroke=0, stroke_fill=None):
    box = draw.textbbox((0, 0), text, font=font, stroke_width=stroke)
    x = cx - (box[2] + box[0]) / 2
    y = cy - (box[3] + box[1]) / 2
    draw.text((x, y), text, font=font, fill=fill, stroke_width=stroke, stroke_fill=stroke_fill)


def render(index, word, title, subtitle, rng):
    board, ink, accent = PALETTES[rng.randrange(len(PALETTES))]
    if word == "ECZANE":
        board, ink, accent = rng.choice([("B3261E", "FFFFFF", None), ("FFFFFF", "B3261E", "B3261E")])
    style = rng.randrange(4)
    is_script = title != title.upper()
    if is_script:
        family = SCRIPT[0] if rng.random() < 0.6 else rng.choice(BOLD)
    else:
        family = rng.choice(CONDENSED if style % 2 == 0 else BOLD)
    font_path = os.path.join(FONTS, family)
    img = Image.new("RGB", (W, H), hexcol(board))
    draw = ImageDraw.Draw(img)
    b, k = hexcol(board), hexcol(ink)
    left = 70
    # Style 2: a square badge with the initial at the left; style 3: a double border.
    if style == 2:
        draw.rounded_rectangle((28, 28, 228, 228), radius=24, fill=k)
        initial = fit_font(os.path.join(FONTS, BOLD[0]), title[0], 150, 150)
        draw_centered(draw, title[0], initial, 128, 132, b)
        left = 260
    if style == 3:
        draw.rectangle((14, 14, W - 15, H - 15), outline=k, width=6)
        draw.rectangle((30, 30, W - 31, H - 31), outline=k, width=2)
    area_w = W - left - 70
    cx = left + area_w / 2
    if subtitle:
        main = fit_font(font_path, title, area_w, 128)
        draw_centered(draw, title, main, cx, 92, k)
        sub = fit_font(os.path.join(FONTS, "FrancoisOne-Regular.ttf"), subtitle, area_w * 0.8, 44)
        draw_centered(draw, subtitle, sub, cx, 204, k)
    else:
        main = fit_font(font_path, title, area_w, 170 if not is_script else 150)
        stroke = 4 if (style == 1 and not is_script) else 0
        draw_centered(draw, title, main, cx, H / 2 + (6 if is_script else 0), k, stroke, hexcol(accent) if accent else k)
    # Weathering: a faint vertical grime gradient and soft blur, so the face does not look like a screen.
    grime = Image.new("L", (W, H))
    gd = ImageDraw.Draw(grime)
    for y in range(H):
        gd.line((0, y, W, y), fill=int(12 * (y / H) ** 2))
    dark = Image.new("RGB", (W, H), (40, 38, 34))
    img = Image.composite(dark, img, grime).filter(ImageFilter.GaussianBlur(0.8))
    name = f"sign_{index:02d}.png"
    img.save(os.path.join(OUT, name))
    return {"word": word, "file": name, "board": board, "accent": accent or ""}


def main():
    rng = random.Random(11)
    entries = []
    index = 0
    for word, title, subtitle in SHOPS:
        entries.append(render(index, word, title, subtitle, rng))
        index += 1
    with open(os.path.join(OUT, "signs.json"), "w", encoding="utf-8") as f:
        json.dump({"signs": entries}, f, ensure_ascii=False, indent=1)
    print(f"[Signs] {len(entries)} signs -> {OUT}")


main()

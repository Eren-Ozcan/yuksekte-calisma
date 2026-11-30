# sedan_subd_sheets.py - compose the v10 review sheets from the renders written by sedan_subd.py.
# Runs with system Python + Pillow (Blender's bundled Python has no PIL):
#   python Tools/Blender/sedan_subd_sheets.py Logs/blender/v10 <refs dir> <real-car photo dir>
import os
import sys

from PIL import Image, ImageDraw, ImageFont

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join("Logs", "blender", "v10")
REFS = sys.argv[2] if len(sys.argv) > 2 else ""
PHOTOS = sys.argv[3] if len(sys.argv) > 3 else r"C:\Projects\turkey-street-references\vehicles"
R = os.path.join(OUT, "renders")


def font(size):
    for name in ("segoeuib.ttf", "arialbd.ttf", "DejaVuSans-Bold.ttf"):
        try:
            return ImageFont.truetype(name, size)
        except OSError:
            continue
    return ImageFont.load_default()


def flat(path):
    """Render (RGBA, transparent film) over a pale studio backdrop."""
    im = Image.open(path).convert("RGBA")
    w, h = im.size
    g = Image.linear_gradient("L").resize((w, h))
    bg = Image.composite(Image.new("RGBA", (w, h), (244, 244, 240, 255)),
                         Image.new("RGBA", (w, h), (214, 222, 232, 255)), g)
    bg.alpha_composite(im)
    return bg.convert("RGB")


def fit(im, w, h, fill=(30, 30, 30)):
    im = im.copy()
    im.thumbnail((w, h), Image.LANCZOS)
    c = Image.new("RGB", (w, h), fill)
    c.paste(im, ((w - im.width) // 2, (h - im.height) // 2))
    return c


def label(im, text, size=38):
    d = ImageDraw.Draw(im)
    f = font(size)
    x0, y0, x1, y1 = d.textbbox((0, 0), text, font=f)
    d.rectangle((0, 0, x1 - x0 + 28, y1 - y0 + 22), fill=(20, 20, 20))
    d.text((14, 8), text, font=f, fill=(255, 255, 255))
    return im


def review_sheet():
    tiles = [("front34", "Front 3/4"), ("rear34", "Rear 3/4"), ("side", "Side (orthographic)"),
             ("top", "Top (orthographic, nose left)"), ("front", "Front (orthographic)"),
             ("rear", "Rear (orthographic)"), ("plank", "From the plank: 11 m away, 55 deg down"),
             ("zebra_front34", "Surface check: zebra stripes")]
    w, h = 1200, 750
    head = 120
    sheet = Image.new("RGB", (2 * w, head + 4 * h), (20, 20, 20))
    d = ImageDraw.Draw(sheet)
    d.text((30, 18), "v10 sedan - high-poly body for shape review (subdivision surface)", font=font(46),
           fill=(255, 255, 255))
    d.text((30, 72), "4.50 x 1.78 x 1.48 m, wheelbase 2.70 m, 205/50 R17. Phase 1: shape only, no game mesh yet.",
           font=font(30), fill=(200, 200, 200))
    for i, (name, text) in enumerate(tiles):
        im = label(fit(flat(os.path.join(R, name + ".png")), w, h), text)
        sheet.paste(im, ((i % 2) * w, head + (i // 2) * h))
    sheet.save(os.path.join(OUT, "review_sheet.png"))


def review_vs_ref():
    rows = [
        (os.path.join(REFS, "kiri_1_front34.png"), "ref_front34", "Reference: Kiri '10 low-poly (Sketchfab)"),
        (os.path.join(REFS, "kiri_3_rear34.png"), "ref_rear34", "Reference: Kiri '10, rear"),
        (os.path.join(REFS, "kiri_4_steep.png"), "ref_steep", "Reference: Kiri '10, steep"),
        (os.path.join(REFS, "kiri_o2_side_grid.png"), "side", "Reference: Kiri '10, side"),
        (os.path.join(REFS, "kiri_o2_top_grid.png"), "top", "Reference: Kiri '10, top"),
        (os.path.join(PHOTOS, "sedan-front-3q-corolla-e210-low.jpg"), "front34", "Photo: Corolla E210 (class ref)"),
        (os.path.join(PHOTOS, "sedan-rear-3q-tipo-white.jpg"), "rear34", "Photo: Fiat Tipo/Egea sedan (class ref)"),
    ]
    w, h = 1200, 620
    head = 90
    rows = [r for r in rows if os.path.exists(r[0])]
    sheet = Image.new("RGB", (2 * w, head + len(rows) * h), (20, 20, 20))
    d = ImageDraw.Draw(sheet)
    d.text((30, 20), "Left: reference.  Right: v10 at a similar angle (references are looked at, never traced).",
           font=font(36), fill=(255, 255, 255))
    for i, (ref, ours, text) in enumerate(rows):
        a = label(fit(Image.open(ref).convert("RGB"), w, h), text, 30)
        b = label(fit(flat(os.path.join(R, ours + ".png")), w, h), "v10 (ours)", 30)
        sheet.paste(a, (0, head + i * h))
        sheet.paste(b, (w, head + i * h))
    sheet.save(os.path.join(OUT, "review_vs_ref.png"))


if __name__ == "__main__":
    review_sheet()
    if REFS:
        review_vs_ref()

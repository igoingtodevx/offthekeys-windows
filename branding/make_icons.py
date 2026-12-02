"""Offthekeys icon set: "o." — the short form of the wordmark "offthekeys.".
The ring is the "o", the dot is the full stop; in the tray the dot's colour is the state.
Run: python3 branding/make_icons.py  (writes src/Voica/Resources/*.ico/*.png and branding/out/*)"""
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
RES = ROOT / "src/Voica/Resources"
OUT = ROOT / "branding/out"
OUT.mkdir(parents=True, exist_ok=True)

BG = (22, 24, 29, 255)        # near-black
RING = (245, 246, 248, 255)   # off-white
ACCENT = (48, 183, 230, 255)  # #30b7e6, the brand blue
STATES = {
    "tray-idle": ACCENT,
    "tray-recording": (235, 64, 52, 255),
    "tray-recording-dim": (140, 38, 32, 255),
    "tray-transcribing": (245, 166, 35, 255),
}
S = 1024  # master size, downsampled for every icon size


def mark(dot, size=S, radius=0.22, bg=BG, pad=0.0):
    im = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    p = int(size * pad)
    d.rounded_rectangle([p, p, size - 1 - p, size - 1 - p], radius=int(size * radius), fill=bg)
    # ring ("o"): optical centre a little left, leaving room for the dot
    cx, cy, r, w = size * 0.42, size * 0.52, size * 0.25, size * 0.105
    d.ellipse([cx - r, cy - r, cx + r, cy + r], outline=RING, width=int(w))
    # dot ("."): on the ring's baseline
    dr = size * 0.085
    dx, dy = size * 0.775, cy + r - dr
    d.ellipse([dx - dr, dy - dr, dx + dr, dy + dr], fill=dot)
    return im


def ico(im, path, sizes):
    im.save(path, format="ICO", sizes=[(s, s) for s in sizes])


app = mark(ACCENT)
ico(app, RES / "voica.ico", [16, 24, 32, 48, 64, 128, 256])
app.resize((256, 256), Image.LANCZOS).save(RES / "voica-app.png")
for name, colour in STATES.items():
    ico(mark(colour, radius=0.24), RES / f"{name}.ico", [16, 20, 24, 32, 40, 48])

# Android adaptive icon layers (108dp canvas, 72dp safe zone) and legacy squares
fg = Image.new("RGBA", (S, S), (0, 0, 0, 0))
inner = mark(ACCENT, size=int(S * 72 / 108), bg=(0, 0, 0, 0))
fg.paste(inner, ((S - inner.width) // 2, (S - inner.height) // 2), inner)
fg.save(OUT / "android-foreground.png")
app.save(OUT / "app-1024.png")
mark(ACCENT, radius=0.5).save(OUT / "app-round-1024.png")

# contact sheet for review
sheet = Image.new("RGBA", (5 * 140 + 10, 300), (200, 200, 200, 255))
dark = Image.new("RGBA", (5 * 140 + 10, 60), (32, 32, 32, 255))
for i, im in enumerate([app] + [mark(c, radius=0.24) for c in STATES.values()]):
    big = im.resize((128, 128), Image.LANCZOS)
    sheet.paste(big, (10 + i * 140, 10), big)
    for j, s in enumerate((16, 24, 32)):
        sm = im.resize((s, s), Image.LANCZOS)
        sheet.paste(sm, (10 + i * 140 + j * 40, 160), sm)
        dark.paste(sm, (10 + i * 140 + j * 40, 10), dark.crop((0, 0, 1, 1)) if False else sm)
sheet.paste(dark, (0, 220))
sheet.save(OUT / "sheet.png")
print("ok")

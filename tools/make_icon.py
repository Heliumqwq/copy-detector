"""Generate the CopyDetector application icon (multi-size .ico + preview png)."""
from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT / "assets"
ASSETS.mkdir(parents=True, exist_ok=True)

S = 1024
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))

# Rounded-square vertical gradient background (emerald -> sky blue).
grad = Image.new("RGBA", (S, S))
gd = ImageDraw.Draw(grad)
c1 = (52, 211, 153)
c2 = (14, 165, 233)
for y in range(S):
    t = y / (S - 1)
    col = tuple(int(c1[i] + (c2[i] - c1[i]) * t) for i in range(3)) + (255,)
    gd.line([(0, y), (S, y)], fill=col)

mask = Image.new("L", (S, S), 0)
ImageDraw.Draw(mask).rounded_rectangle([36, 36, S - 36, S - 36], radius=236, fill=255)
img.paste(grad, (0, 0), mask)

# Soft top highlight for depth.
hl = Image.new("RGBA", (S, S), (0, 0, 0, 0))
ImageDraw.Draw(hl).ellipse([-260, -560, S + 260, 430], fill=(255, 255, 255, 46))
hl_alpha = Image.composite(hl.getchannel("A"), Image.new("L", (S, S), 0), mask)
hl.putalpha(hl_alpha)
img = Image.alpha_composite(img, hl)

d = ImageDraw.Draw(img, "RGBA")

# Back sheet.
d.rounded_rectangle([286, 208, 690, 692], radius=74, fill=(4, 47, 46, 58))
d.rounded_rectangle([262, 184, 662, 666], radius=74, fill=(255, 255, 255, 148))

# Front sheet.
d.rounded_rectangle([368, 312, 776, 802], radius=74, fill=(4, 47, 46, 70))
d.rounded_rectangle([338, 278, 742, 768], radius=74, fill=(255, 255, 255, 255))

# Text lines.
for i, w in enumerate([296, 244, 184]):
    y = 392 + i * 80
    d.rounded_rectangle([402, y, 402 + w, y + 36], radius=18, fill=(13, 148, 136, 105))

# Check badge.
cx, cy, r = 716, 716, 176
d.ellipse([cx - r - 8, cy - r, cx + r + 12, cy + r + 20], fill=(3, 35, 40, 85))
d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=(255, 255, 255, 255))
pts = [(cx - 84, cy + 2), (cx - 24, cy + 62), (cx + 94, cy - 64)]
d.line(pts, fill=(5, 150, 105, 255), width=54, joint="curve")
for px, py in pts:
    d.ellipse([px - 27, py - 27, px + 27, py + 27], fill=(5, 150, 105, 255))

icon512 = img.resize((512, 512), Image.LANCZOS)
icon512.save(ASSETS / "app-512.png")
icon256 = img.resize((256, 256), Image.LANCZOS)
icon256.save(ASSETS / "app-256.png")
icon256.save(
    ASSETS / "app.ico",
    format="ICO",
    sizes=[(256, 256), (128, 128), (64, 64), (48, 48), (32, 32), (24, 24), (16, 16)],
)

# Small-size preview sheet on a neutral background for quick inspection.
preview = Image.new("RGBA", (560, 300), (15, 23, 42, 255))
x = 24
for size in (128, 64, 48, 32, 24, 16):
    small = icon256.resize((size, size), Image.LANCZOS)
    preview.alpha_composite(small, (x, 40))
    x += size + 22
preview.convert("RGB").save(ASSETS / "icon-preview.png")
print("icon written to", ASSETS / "app.ico")

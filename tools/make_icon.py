"""Generate the CopyDetector application icon (flat style, multi-size .ico + preview)."""
from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT / "assets"
ASSETS.mkdir(parents=True, exist_ok=True)

S = 1024
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)

# Flat blue rounded square, no gradients or gloss.
d.rounded_rectangle([36, 36, S - 36, S - 36], radius=220, fill=(47, 107, 223, 255))

# Two stacked sheets.
d.rounded_rectangle([258, 172, 648, 636], radius=54, fill=(191, 211, 242, 255))
d.rounded_rectangle([336, 252, 724, 738], radius=54, fill=(255, 255, 255, 255))

# Text lines on the front sheet.
for i, width in enumerate([252, 204, 148]):
    y = 352 + i * 78
    d.rounded_rectangle([402, y, 402 + width, y + 34], radius=17, fill=(154, 168, 188, 255))

# Green check badge with a white gap ring.
cx, cy = 716, 712
d.ellipse([cx - 190, cy - 190, cx + 190, cy + 190], fill=(255, 255, 255, 255))
d.ellipse([cx - 158, cy - 158, cx + 158, cy + 158], fill=(22, 163, 74, 255))
pts = [(cx - 74, cy + 2), (cx - 20, cy + 56), (cx + 82, cy - 56)]
d.line(pts, fill=(255, 255, 255, 255), width=48, joint="curve")
for px, py in pts:
    d.ellipse([px - 24, py - 24, px + 24, py + 24], fill=(255, 255, 255, 255))

icon512 = img.resize((512, 512), Image.LANCZOS)
icon512.save(ASSETS / "app-512.png")
icon256 = img.resize((256, 256), Image.LANCZOS)
icon256.save(ASSETS / "app-256.png")
icon256.save(
    ASSETS / "app.ico",
    format="ICO",
    sizes=[(256, 256), (128, 128), (64, 64), (48, 48), (32, 32), (24, 24), (16, 16)],
)

# Small-size preview sheet on a neutral background.
preview = Image.new("RGBA", (560, 300), (243, 244, 246, 255))
x = 24
for size in (128, 64, 48, 32, 24, 16):
    small = icon256.resize((size, size), Image.LANCZOS)
    preview.alpha_composite(small, (x, 60))
    x += size + 22
preview.convert("RGB").save(ASSETS / "icon-preview.png")
print("icon written to", ASSETS / "app.ico")

"""Crops the author's Gemini logo into the game's logo picture (22.8).

Usage: python -I logo_crop.py <source.png> <Assets/_UI/Logo/starlit_horde_logo.png>

The picture keeps the whole glow around the art: the source's full height (the glow reaches its top and bottom
edges) and the width of the art itself (the glow ends at the ribbon tips). The faint alpha floor Gemini leaves over
the whole canvas is subtracted, so the glow fades to zero at the picture's edges instead of ending in a faint
rectangle. Prints the art box (the badge, ribbon and stars without the glow) as a normalized Unity rect, bottom-up:
copy it into LogoAsset.ART_RECT, which sizes the hub and loading-screen logos by the art, not by the glow.
"""
import sys

import numpy as np
from PIL import Image

ART_ALPHA = 128      # alpha that counts as the art itself
ART_MARGIN = 40      # source px around the art box, as in the 22.8 layout
ALPHA_FLOOR = 4      # Gemini's near-transparent canvas noise
WIDTH = 1024         # output width, the import's max size

src, dst = sys.argv[1], sys.argv[2]
im = np.array(Image.open(src).convert("RGBA")).astype(np.float32)
a = im[..., 3]
ys, xs = np.where(a >= ART_ALPHA)
art = (xs.min() - ART_MARGIN, ys.min() - ART_MARGIN, xs.max() + 1 + ART_MARGIN, ys.max() + 1 + ART_MARGIN)

x0, x1 = max(0, art[0]), min(im.shape[1], art[2])
y0, y1 = 0, im.shape[0]
c = im[y0:y1, x0:x1].copy()
c[..., 3] = np.clip((c[..., 3] - ALPHA_FLOOR) * 255.0 / (255.0 - ALPHA_FLOOR), 0, 255)
h, w = c.shape[:2]

out = Image.fromarray(np.clip(c, 0, 255).astype(np.uint8), "RGBA")
out = out.resize((WIDTH, round(WIDTH * h / w)), Image.LANCZOS)
out.save(dst, optimize=True)

ax, aw = (art[0] - x0) / w, (art[2] - art[0]) / w
ay, ah = (y1 - art[3]) / h, (art[3] - art[1]) / h
print(f"source crop {x0},{y0}-{x1},{y1}; output {out.size[0]}x{out.size[1]}")
print(f"ART_RECT = new Rect({ax:.4f}f, {ay:.4f}f, {aw:.4f}f, {ah:.4f}f)")

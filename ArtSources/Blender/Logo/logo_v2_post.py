# Starlit Horde logo v2 post: outline, glow halo and soft element clouds; preview sheet over the hub.
# Run: py -3 logo_v2_post.py <pass_dir> <out_dir> [hub_screenshot]
import sys, os
from PIL import Image, ImageFilter, ImageChops, ImageDraw, ImageFont

PASS, OUT = sys.argv[1], sys.argv[2]
HUB = sys.argv[3] if len(sys.argv) > 3 else None
TTF = r"D:/UnityProjects/ProjectB/Assets/_UI/Fonts/RussoOne-Regular.ttf"
OUTLINE = (10, 8, 26)

def scaled(img, f):
    return img.point(lambda p: min(255, int(p * f)))

def finish():
    col = Image.open(f"{PASS}/v2_Col.png").convert("RGBA")
    glow = Image.open(f"{PASS}/v2_Glow.png").convert("RGB")
    a = col.split()[3]
    vox = col.width / 110.0  # ~pixels per voxel
    # Dark outline keeps the letters readable over the live arena.
    oa = a.filter(ImageFilter.MaxFilter(2 * int(vox * 0.45) + 1)).filter(ImageFilter.GaussianBlur(vox * 0.08))
    outline = Image.new("RGBA", col.size, OUTLINE + (255,)); outline.putalpha(oa)
    # Element glow: a tight halo and wide soft clouds (lightning gold, ice cyan, lava orange, poison green).
    g1 = glow.filter(ImageFilter.GaussianBlur(vox * 0.7))
    g2 = glow.filter(ImageFilter.GaussianBlur(vox * 2.2))
    g3 = glow.filter(ImageFilter.GaussianBlur(vox * 5.5))
    halo = ImageChops.add(ImageChops.add(scaled(g1, 0.7), scaled(g2, 0.9)), scaled(g3, 1.3))
    r, g, b = halo.split(); mx = ImageChops.lighter(ImageChops.lighter(r, g), b)
    halo_rgba = scaled(halo, 2.4).convert("RGBA"); halo_rgba.putalpha(scaled(mx, 2.0).point(lambda p: int(p * 0.85)))
    # A deep night haze behind STARLIT separates the dark letters from a dark background.
    haze_a = a.filter(ImageFilter.MaxFilter(2 * int(vox * 1.2) + 1)).filter(ImageFilter.GaussianBlur(vox * 2.5))
    haze = Image.new("RGBA", col.size, (60, 70, 170, 255)); haze.putalpha(haze_a.point(lambda p: int(p * 0.45)))
    out = Image.new("RGBA", col.size, (0, 0, 0, 0))
    out = Image.alpha_composite(out, haze)
    out = Image.alpha_composite(out, halo_rgba)
    out = Image.alpha_composite(out, outline)
    out = Image.alpha_composite(out, col)
    # Light bloom over glowing faces.
    over = scaled(g1, 0.45)
    rgb = ImageChops.add(out.convert("RGB"), Image.composite(over, Image.new("RGB", col.size), a))
    res = rgb.convert("RGBA"); res.putalpha(out.split()[3])
    bbox = res.split()[3].point(lambda p: 255 if p > 6 else 0).getbbox()
    res = res.crop(bbox)
    res = res.resize((2048, round(res.height * 2048 / res.width)), Image.LANCZOS)
    res.save(f"{OUT}/logo_v2.png")
    return res

# Hub mock-up: the old text logo is painted over with arena background, the new logo
# sits on top of the left column and PLAY / Constellation move down under it.
# Coordinates are for the 907x510 landscape hub frame.
COL_X0, COL_X1 = 27, 252          # left column (PLAY width)
PLAY_BOX = (20, 111, 260, 173)    # PLAY with its lip and shadow
CONST_BOX = (20, 184, 260, 233)   # Constellation button
FREE_BOTTOM = 385                 # icon rows start below this
FILL_W = 300                      # width painted over with arena background

def hub_mock(hub, logo, target):
    h = hub.copy()
    play = hub.crop(PLAY_BOX); const = hub.crop(CONST_BOX)
    fill = Image.new("RGB", (FILL_W, FREE_BOTTOM))
    strip = hub.crop((0, 236, FILL_W, FREE_BOTTOM))
    y = 0
    while y < FREE_BOTTOM:
        fill.paste(strip.crop((0, 0, FILL_W, min(strip.height, FREE_BOTTOM - y))), (0, y)); y += strip.height
    mask = Image.new("L", (FILL_W, FREE_BOTTOM), 255)
    md = ImageDraw.Draw(mask)
    for x in range(FILL_W - 40, FILL_W):      # feather the right edge into the live frame
        md.line([(x, 0), (x, FREE_BOTTOM)], fill=round(255 * (FILL_W - x) / 40))
    for y in range(FREE_BOTTOM - 20, FREE_BOTTOM):
        md.line([(0, y), (FILL_W, y)], fill=min(255, round(255 * (FREE_BOTTOM - y) / 20)))
    h.paste(fill, (0, 0), mask)
    lh = round(logo.height * target / logo.width)
    lg = logo.resize((target, lh), Image.LANCZOS)
    cx = (COL_X0 + COL_X1) / 2
    top = 2
    # the image has a glow margin: letters start ~10 % below its top edge
    h.paste(lg, (round(cx - target / 2), top), lg)
    letters_bottom = top + round(lh * 1051 / 1178)
    py = letters_bottom + 8
    h.paste(play, (PLAY_BOX[0], py))
    h.paste(const, (CONST_BOX[0], py + (CONST_BOX[1] - PLAY_BOX[1])))
    return h

def sheet(logo):
    lab = ImageFont.truetype(TTF, 22)
    W = 1900
    tiles = []
    if HUB and os.path.exists(HUB):
        hub = Image.open(HUB).convert("RGB")
        for target in (260, 300):
            tiles.append((f"hub 907x510, logo {target} px, PLAY moved down", hub_mock(hub, logo, target)))
    big = Image.new("RGB", (900, round(logo.height * 820 / logo.width) + 80), (19, 18, 46))
    lg = logo.resize((820, round(logo.height * 820 / logo.width)), Image.LANCZOS)
    big.paste(lg, (40, 40), lg)
    tiles.append(("loading screen, 820 px", big))
    H = 40 + sum(t[1].height + 50 for t in tiles[:2]) if len(tiles) > 2 else 0
    rows = [tiles[:2], tiles[2:]] if len(tiles) > 2 else [tiles]
    H = 30 + sum(max(t[1].height for t in row) + 50 for row in rows)
    s = Image.new("RGB", (W, H), (12, 12, 24)); d = ImageDraw.Draw(s)
    y = 20
    for row in rows:
        x = 20
        for name, im in row:
            d.text((x, y), name, font=lab, fill=(220, 220, 240)); s.paste(im, (x, y + 34)); x += im.width + 30
        y += max(t[1].height for t in row) + 50
    s.save(f"{OUT}/logo_v2_sheet.jpg", quality=92)

if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    sheet(finish())

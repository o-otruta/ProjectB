import sys, os
from PIL import Image, ImageFilter, ImageChops, ImageDraw, ImageFont
PASS, OUT = sys.argv[1], sys.argv[2]
BG = (19, 18, 46)
GOLD = (255, 203, 50)
TTF = r"D:/UnityProjects/ProjectB/Assets/_UI/Fonts/RussoOne-Regular.ttf"
NAMES = {"A": "A_SixElements", "B": "B_FourMaps", "C": "C_StarlitNight", "D": "D_StarEmblem"}
DESC = {"A": "A - six elements", "B": "B - four maps", "C": "C - starlit night", "D": "D - star emblem"}
def finish(letter):
    col = Image.open(f"{PASS}/{letter}_Col.png").convert("RGBA")
    glow = Image.open(f"{PASS}/{letter}_Glow.png").convert("RGB")
    a = col.split()[3]
    # dark outline
    oa = a.filter(ImageFilter.MaxFilter(17)).filter(ImageFilter.GaussianBlur(1.5))
    out = Image.new("RGBA", col.size, (0, 0, 0, 0))
    outline = Image.new("RGBA", col.size, (9, 7, 22, 255)); outline.putalpha(oa)
    # glow halo (behind and over)
    g1 = glow.filter(ImageFilter.GaussianBlur(14)); g2 = glow.filter(ImageFilter.GaussianBlur(44))
    halo = ImageChops.add(g1.point(lambda p: int(p * 0.55)), g2.point(lambda p: int(p * 0.75)))
    ha = halo.convert("L").point(lambda p: min(255, int(p * 2.2)))
    r, g, b = halo.split(); mx = ImageChops.lighter(ImageChops.lighter(r, g), b)
    norm = halo.point(lambda p: min(255, int(p * 2.6)))
    halo_rgba = norm.convert("RGBA"); halo_rgba.putalpha(ImageChops.lighter(ha, mx).point(lambda p: int(p * 0.8)))
    out = Image.alpha_composite(out, halo_rgba)
    out = Image.alpha_composite(out, outline)
    out = Image.alpha_composite(out, col)
    # light bloom over the faces
    over = g1.point(lambda p: int(p * 0.35)).convert("RGBA"); over.putalpha(g1.convert("L").point(lambda p: int(p * 0.5)))
    rgb = ImageChops.add(out.convert("RGB"), Image.composite(over.convert("RGB"), Image.new("RGB", col.size), a))
    res = rgb.convert("RGBA"); res.putalpha(out.split()[3])
    bbox = res.split()[3].point(lambda p: 255 if p > 4 else 0).getbbox()
    res = res.crop(bbox)
    res = res.resize((2048, round(res.height * 2048 / res.width)), Image.LANCZOS)
    path = f"{OUT}/logo_{NAMES[letter]}.png"; res.save(path); return res
def current(width):
    S = 4
    f1 = ImageFont.truetype(TTF, 74 * S); f2 = ImageFont.truetype(TTF, 78 * S)
    b1 = f1.getbbox("STARLIT"); b2 = f2.getbbox("HORDE")
    W = max(b1[2] - b1[0], b2[2] - b2[0]); line1 = (74 + 4) * S; H = line1 + (78 + 4) * S
    im = Image.new("RGBA", (W, H), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
    d.text((W / 2, line1 / 2), "STARLIT", font=f1, fill=GOLD + (255,), anchor="mm")
    d.text((W / 2, line1 + (82 * S) / 2), "HORDE", font=f2, fill=GOLD + (255,), anchor="mm")
    im = im.crop(im.getbbox())
    return im.resize((width, round(im.height * width / im.width)), Image.LANCZOS)
def sheet(imgs):
    lab = ImageFont.truetype(TTF, 22)
    cur6, cur3 = current(600), current(300)
    items = [("Current (TMP text)", cur6, cur3)] + [(DESC[k], im.resize((600, round(im.height * 600 / im.width)), Image.LANCZOS),
                                                    im.resize((300, round(im.height * 300 / im.width)), Image.LANCZOS)) for k, im in imgs.items()]
    rowh = max(i[1].height for i in items) + 70
    W = 40 + 600 + 60 + 300 + 40; H = 60 + rowh * len(items)
    s = Image.new("RGB", (W, H), BG); d = ImageDraw.Draw(s)
    d.text((40, 16), "600 px", font=lab, fill=(150, 150, 190)); d.text((700, 16), "300 px", font=lab, fill=(150, 150, 190))
    y = 60
    for name, a, b in items:
        d.text((40, y), name, font=lab, fill=(244, 241, 255))
        cy = y + 36 + (rowh - 70) // 2
        s.paste(a, (40 + (600 - a.width) // 2, cy - a.height // 2), a); s.paste(b, (700, cy - b.height // 2), b)
        y += rowh
    s.save(f"{OUT}/logo_sheet.jpg", quality=93)
imgs = {}
for k in NAMES:
    if os.path.exists(f"{PASS}/{k}_Col.png"): imgs[k] = finish(k)
sheet(imgs)

# Sprint 22.5b3. Composes the author's sheets from the renders of map3_finalize.py (plain Python + Pillow):
#   Docs/Handoff/img/22/enemies_map3_sheet.jpg   close-ups at the game angle + game-size panel
#   Docs/Handoff/img/22/enemies_map3_front.jpg   the same models from the front (faces, sides)
#
#   python ArtSources/Blender/enemies/Map3/tools/make_sheet.py
import os

from PIL import Image, ImageDraw, ImageFont

REPO = os.path.normpath(os.path.join(os.path.dirname(__file__), "..", "..", "..", "..", ".."))
SHOTS = os.path.join(REPO, "Screenshots", "Sprint22", "enemies_map3")
OUT = os.path.join(REPO, "Docs", "Handoff", "img", "22")
FONT_B = os.path.join(REPO, "Assets", "_UI", "Fonts", "Rubik-Bold.ttf")
FONT_M = os.path.join(REPO, "Assets", "_UI", "Fonts", "Rubik-Medium.ttf")
# Clean start-of-run frame of Ice Waste (Knight in the middle, slate paving + snow lawns, ~30 px/m at 907x510).
FLOOR_SHOT = os.path.join(SHOTS, "ice_floor_1920x1080.png")
FLOOR_CROP = (110, 46, 900, 336)

BG = (16, 20, 30)
INK = (232, 230, 220)
DIM = (150, 156, 172)
GOLD = (236, 196, 92)

# (title, [(tile, caption)], full_row)
BLOCKS = [
    ("Ледяной слайм · 1:10 · перекраска слайма", [
        ("ref_Slime", "сейчас: Slime леса"),
        ("FrostSlime_A", "A · ледяной кристалл: голубое желе, грани льда сверху и иней у низа"),
        ("FrostSlime_B", "B · ледниковый: тёмно-синяя слизь, светящиеся трещины и белая шапка"),
    ], False),
    ("Снежок · 0:00 · слабые стаи и коридор", [
        ("ref_Skeleton", "та же роль на болоте: Скелет"),
        ("Snowling_A", "A · ледяной бесёнок: рога из льда, шипы на спине, тёмный пояс и когти"),
        ("Snowling_B", "B · снежный гремлин: комок в тёмном шарфе, хохолок льда и варежки"),
    ], False),
    ("Йети · 1:45 · медленный и крепкий", [
        ("ref_SwampZombie", "та же роль на болоте: Болотный зомби"),
        ("Yeti_A", "A · снежная обезьяна: широкие плечи, белый мех, рога и тёмные кулаки"),
        ("Yeti_B", "B · ледогривый здоровяк: тёмный мех, шипы на спине и ледяная рука"),
    ], False),
    ("Снеговик-стрелок · 6:45 · стреляет носом-морковкой", [
        ("Carrot", "снаряд · морковка 1,0 м, остриём вперёд"),
        ("SnowmanArcher_A", "A · в цилиндре: синий шарф, пуговицы-угли и яркий съёмный нос-морковка"),
        ("SnowmanArcher_B", "B · в ведре: наплечная накидка и колчан с запасными морковками за спиной"),
    ], False),
    ("Ледяной маг · 10:30 · бросает стихию лужи", [
        ("ref_GoblinShaman", "та же роль в лесу: гоблин-шаман"),
        ("IceMage_A", "A · криомант в капюшоне: синяя шуба с белым мехом, посох-полумесяц со сферой"),
        ("IceMage_B", "B · ледяная жрица: веер кристаллов за спиной, копьё и сфера над ладонью"),
    ], False),
    ("Уже на карте и для масштаба", [
        ("ref_Knight", "герой Knight"),
        ("ref_FrostWisp", "Frost Wisp (2:20) — уже есть"),
        ("ref_VoidAcolyte", "Void Summoner (8:45) — уже есть"),
    ], False),
    ("Ледяной голем · 11:45 · панцирь, затем быстрое ядро", [
        ("ref_SiegeGolemite", "та же роль в лесу: Siege Golemite"),
        ("IceGolem_A", "A · кристаллический колосс: глыбы льда, шпили на плечах и открытое ядро в груди"),
        ("IceGolemCore_A", "ядро A · ледяной паук с ярким кристаллом на четырёх лапах-сосульках"),
        ("IceGolem_B", "B · вечномёрзлый монолит: тёмный камень, рунные трещины, снег и гребень льда"),
        ("IceGolemCore_B", "ядро B · быстрый ледяной осколок-бегун с заведёнными назад клинками"),
    ], True),
]


def font(path, size):
    return ImageFont.truetype(path, size)


def tile(name, size, suffix=""):
    im = Image.open(os.path.join(SHOTS, "tiles", f"{name}{suffix}.png")).convert("RGB")
    return im.resize((size, size), Image.LANCZOS)


def wrap(draw, text, fnt, width):
    words, lines, cur = text.split(), [], ""
    for w in words:
        t = (cur + " " + w).strip()
        if draw.textlength(t, font=fnt) <= width:
            cur = t
        else:
            lines.append(cur)
            cur = w
    if cur:
        lines.append(cur)
    return lines


def closeup_section(suffix="", title_note=""):
    T = 300
    gap = 14
    block_w = 3 * T + 2 * gap
    col_gap = 60
    margin = 40
    head_h = 46
    cap_h = 80
    W = margin * 2 + 2 * block_w + col_gap
    full_tw = T  # same scale on every row (3 m per tile; Carrot uses 1.8 m)
    half = [b for b in BLOCKS if not b[2]]
    full = [b for b in BLOCKS if b[2]]
    rows = [(half[i:i + 2], T) for i in range(0, len(half), 2)] + [([b], full_tw) for b in full]
    y0 = 160
    H = y0 + sum(head_h + tw + cap_h + 20 for _blocks, tw in rows)
    img = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(img)
    fh = font(FONT_B, 40)
    fb = font(FONT_B, 26)
    fm = font(FONT_M, 19)
    d.text((margin, 30), "Враги Ледяной пустоши (Лич, лёд) — варианты A / B" + title_note, font=fh, fill=INK)
    sub = ("Один масштаб на всех плитках (3 м по ширине плитки; морковка увеличена до 1,8 м). Кадры из Blender: "
           "холодная мостовая пустоши, лунный свет и тёплый свет слева. В игре свет и шейдер VoxelLit дадут немного другую картинку.")
    for j, line in enumerate(wrap(d, sub, fm, W - 2 * margin)):
        d.text((margin, 82 + j * 24), line, font=fm, fill=DIM)
    placed = []
    y = y0
    for blocks, tw in rows:
        for c, b in enumerate(blocks):
            placed.append((b, c, y, tw))
        y += head_h + tw + cap_h + 20
    for (title, tiles, is_full), c, y, tw in placed:
        x = margin + c * (block_w + col_gap)
        d.text((x, y + 8), title, font=fb, fill=GOLD)
        for k, (n, cap) in enumerate(tiles):
            tx = x + k * (tw + gap)
            img.paste(tile(n, tw, suffix), (tx, y + head_h))
            if k == 0:
                d.rectangle((tx, y + head_h, tx + tw - 1, y + head_h + tw - 1), outline=(70, 76, 92), width=2)
            for j, line in enumerate(wrap(d, cap, fm, tw - 6)[:3]):
                d.text((tx + 3, y + head_h + tw + 6 + j * 22), line, font=fm, fill=INK if k else DIM)
    return img


def sprite(name, rot):
    im = Image.open(os.path.join(SHOTS, "sprites", f"{name}_{rot}.png")).convert("RGBA")
    return im.resize((im.width // 4, im.height // 4), Image.LANCZOS)  # 120 px per metre -> 30


COLUMNS = [
    ("FrostSlime", "Ледяной\nслайм"),
    ("Snowling", "Снежок"),
    ("Yeti", "Йети"),
    ("SnowmanArcher", "Снеговик-\nстрелок"),
    ("IceMage", "Ледяной\nмаг"),
    ("IceGolem", "Ледяной\nголем"),
    ("IceGolemCore", "Ядро\nголема"),
]
COL_X = [46, 126, 206, 500, 578, 660, 748]
ROWS = [(52, "A", 0), (118, "B", 0), (188, "A", 180), (254, "B", 180)]


def game_panel():
    """Enemies composited at game scale (30 px per metre) on a real start-of-run Ice Waste frame around Knight."""
    base = Image.open(FLOOR_SHOT).convert("RGBA").resize((907, 510), Image.LANCZOS).crop(FLOOR_CROP)
    for (v, _lab), cx in zip(COLUMNS, COL_X):
        for (ry, var, rot) in ROWS:
            s = sprite(f"{v}_{var}", rot)
            base.alpha_composite(s, (cx - s.width // 2, ry - s.height // 2))
    # existing / reference models + carrot projectile around the top center above Knight
    for n, rot, x, y in (
        ("ref_Skeleton", 0, 286, 56),
        ("ref_FrostWisp", 0, 336, 54),
        ("ref_GoblinShaman", 0, 388, 56),
        ("ref_SiegeGolemite", 0, 442, 62),
        ("Carrot", 0, 304, 118),
        ("Carrot", 180, 396, 118),
    ):
        s = sprite(n, rot)
        base.alpha_composite(s, (x - s.width // 2, y - s.height // 2))
    return base.convert("RGB")


def game_section(width):
    panel = game_panel()
    margin = 40
    scale = 2
    big = panel.resize((panel.width * scale, panel.height * scale), Image.NEAREST)
    fb = font(FONT_B, 26)
    fm = font(FONT_M, 19)
    fs = font(FONT_B, 18)
    H = 90 + big.height + 70 + panel.height + 60
    img = Image.new("RGB", (width, H), BG)
    d = ImageDraw.Draw(img)
    d.text((margin, 20), "В игровом размере: ~30 px на метр, как в кадре 907×510 (фон — кадр начала забега на Ледяной пустоши)",
           font=fb, fill=GOLD)
    d.text((margin, 56), "Увеличено ×2 без сглаживания. Ряды: A спереди, B спереди, A со спины, B со спины. В центре — "
                         "Knight, морковки и образцы (Скелет, Frost Wisp, шаман, Siege Golemite).",
           font=fm, fill=DIM)
    bx = margin + 70
    by = 90
    img.paste(big, (bx, by))
    for (_v, lab), cx in zip(COLUMNS, COL_X):
        for j, line in enumerate(lab.split("\n")):
            tw = d.textlength(line, font=fs)
            d.text((bx + cx * scale - tw / 2, by + big.height + 6 + j * 20), line, font=fs, fill=INK)
    for (ry, var, rot) in ROWS:
        d.text((margin - 10, by + ry * scale - 10), var, font=fb, fill=INK)
        d.text((margin - 22, by + ry * scale + 18), "спереди" if rot == 0 else "со спины",
               font=font(FONT_M, 15), fill=DIM)
    y1 = by + big.height + 60
    d.text((margin, y1), "Тот же кадр 1:1 — так он выглядит на экране 907×510:", font=fm, fill=DIM)
    img.paste(panel, (margin, y1 + 30))
    return img


def main():
    os.makedirs(OUT, exist_ok=True)
    top = closeup_section()
    bottom = game_section(top.width)
    sheet = Image.new("RGB", (top.width, top.height + bottom.height), BG)
    sheet.paste(top, (0, 0))
    sheet.paste(bottom, (0, top.height))
    sheet.save(os.path.join(OUT, "enemies_map3_sheet.jpg"), quality=90)
    front = closeup_section("_front", " (вид спереди)")
    front.save(os.path.join(OUT, "enemies_map3_front.jpg"), quality=90)
    game_panel().save(os.path.join(SHOTS, "game_panel_1x.png"))
    print("sheet", sheet.size, "front", front.size)


if __name__ == "__main__":
    main()

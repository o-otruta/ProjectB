# Sprint 22.3. Composes the author's sheets from the renders of map1_finalize.py (plain Python + Pillow):
#   Docs/Handoff/img/22/enemies_map1_sheet.jpg   close-ups at the game angle + game-size panel
#   Docs/Handoff/img/22/enemies_map1_front.jpg   the same models from the front (faces, sides)
#
#   python ArtSources/Blender/enemies/Map1/tools/make_sheet.py
import os

from PIL import Image, ImageDraw, ImageFont

REPO = os.path.normpath(os.path.join(os.path.dirname(__file__), "..", "..", "..", "..", ".."))
SHOTS = os.path.join(REPO, "Screenshots", "Sprint22", "enemies")
OUT = os.path.join(REPO, "Docs", "Handoff", "img", "22")
FONT_B = os.path.join(REPO, "Assets", "_UI", "Fonts", "Rubik-Bold.ttf")
FONT_M = os.path.join(REPO, "Assets", "_UI", "Fonts", "Rubik-Medium.ttf")
# Clean start-of-run frame (no enemies yet, hero in the middle, ~30 px per metre at 907x510).
FLOOR_SHOT = os.path.join(REPO, "Screenshots", "Sprint21", "21_16", "step1_controls_907x510.png")
FLOOR_CROP = (110, 46, 900, 336)
HERO_IN_CROP = (452 - 110, 258 - 46)

BG = (16, 20, 30)
INK = (232, 230, 220)
DIM = (150, 156, 172)
GOLD = (236, 196, 92)

# enemy -> (title, current ref or None, note for the ref, A caption, B caption)
BLOCKS = [
    ("Гоблин ближнего боя (новый)", "ref_GoblinShooter", "для сравнения: Goblin Shooter",
     "A · тесак: без шапки, широкий светлый клинок впереди", "B · дубина: топ-узел, дубина с костяными шипами"),
    ("Нефтяной слайм (новый)", "ref_Slime", "сейчас: Slime",
     "A · радужная плёнка и светлая кромка, капли у основания", "B · смоляная капля, светящиеся пузыри и глаза"),
    ("Гоблин-маг (новый)", "ref_GoblinShooter", "для сравнения: Goblin Shooter",
     "A · балахон-конус, капюшон, посох со сферой", "B · костяная маска, рога, меховая накидка, тотем"),
    ("Goblin Shooter: бросает камни", "ref_GoblinShooter", "сейчас: арбалет",
     "A · камень над головой, мешочек камней", "B · корзина камней за спиной, праща"),
    ("Orc Charger (перерисовка)", "ref_OrcCharger", "сейчас",
     "A · бык: горб, наплечники, рога вперёд", "B · таран: бревно с железным оголовком"),
    ("Орк со щитом (перерисовка)", "ref_ShieldOrc", "сейчас: Shield Bearer",
     "A · высокий щит из досок, череп, топор", "B · круглый железный щит с шипом, меч"),
]
VARIANTS = ["GoblinBrawler", "OilSlime", "GoblinMage", "GoblinShooter", "OrcCharger", "ShieldOrc"]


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
    cols = 2
    margin = 40
    head_h = 46
    cap_h = 58
    row_h = head_h + T + cap_h + 26
    rows = (len(BLOCKS) + 1) // 2 + 1  # + the bat / hero row
    W = margin * 2 + cols * block_w + (cols - 1) * 60
    H = 120 + rows * row_h
    img = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(img)
    fh = font(FONT_B, 40)
    fb = font(FONT_B, 26)
    fm = font(FONT_M, 19)
    d.text((margin, 30), "Враги первой карты (Голем, нефть) — варианты A / B" + title_note, font=fh, fill=INK)
    d.text((margin, 82), "Один масштаб на всех плитках (3 м по ширине плитки). Кадры из Blender: вид — ночь Starlit,"
                         " тёплый свет слева. В игре свет и шейдер VoxelLit дадут немного другую картинку.",
           font=fm, fill=DIM)
    y0 = 120
    for i, (title, ref, ref_note, cap_a, cap_b) in enumerate(BLOCKS):
        r, c = divmod(i, cols)
        x = margin + c * (block_w + 60)
        y = y0 + r * row_h
        d.text((x, y + 8), title, font=fb, fill=GOLD)
        names = [ref, f"{VARIANTS[i]}_A", f"{VARIANTS[i]}_B"]
        caps = [ref_note, cap_a, cap_b]
        for k, (n, cap) in enumerate(zip(names, caps)):
            tx = x + k * (T + gap)
            img.paste(tile(n, T, suffix), (tx, y + head_h))
            if k == 0:
                d.rectangle((tx, y + head_h, tx + T - 1, y + head_h + T - 1), outline=(70, 76, 92), width=2)
            for j, line in enumerate(wrap(d, cap, fm, T - 6)[:3]):
                d.text((tx + 3, y + head_h + T + 6 + j * 22), line, font=fm, fill=INK if k else DIM)
    # last row: bat (unchanged) and the hero for scale
    r = (len(BLOCKS) + 1) // 2
    y = y0 + r * row_h
    x = margin
    d.text((x, y + 8), "Летучая мышь (бывший Bat Shooter) — без перерисовки", font=fb, fill=GOLD)
    img.paste(tile("ref_Bat", T, suffix), (x, y + head_h))
    note = ("Нынешняя модель не выглядит стрелком: оружия нет, крылья и тельце. "
            "Перерисовка не нужна; для ближнего боя хватит кадра атаки (бросок вперёд с раскрытой пастью).")
    for j, line in enumerate(wrap(d, note, fm, 2 * T)):
        d.text((x + T + gap, y + head_h + 10 + j * 24), line, font=fm, fill=INK)
    x2 = margin + block_w + 60
    d.text((x2, y + 8), "Для масштаба: герой Knight и Bomb Slime", font=fb, fill=GOLD)
    img.paste(tile("ref_Knight", T, suffix), (x2, y + head_h))
    img.paste(tile("ref_BombSlime", T, suffix), (x2 + T + gap, y + head_h))
    return img


def sprite(name, rot):
    im = Image.open(os.path.join(SHOTS, "sprites", f"{name}_{rot}.png")).convert("RGBA")
    return im.resize((im.width // 4, im.height // 4), Image.LANCZOS)  # 120 px per metre -> 30


def game_panel():
    """Enemies composited at game scale (30 px per metre) on a real start-of-run frame around the Knight."""
    base = Image.open(FLOOR_SHOT).convert("RGBA").crop(FLOOR_CROP)
    hx, hy = HERO_IN_CROP
    # columns left -> right: brawler, oil, mage, shooter, charger, shield; rows: A front, B front, A back, B back
    col_x = [48, 136, 224, 524, 620, 716]
    rows = [(52, "A", 0), (110, "B", 0), (178, "A", 180), (244, "B", 180)]
    for ci, v in enumerate(VARIANTS):
        for (ry, var, rot) in rows:
            s = sprite(f"{v}_{var}", rot)
            base.alpha_composite(s, (col_x[ci] - s.width // 2, ry - s.height // 2))
    # current models next to the hero for comparison
    for n, x, y in (("ref_Slime", 288, 70), ("ref_GoblinShooter", 340, 64), ("ref_OrcCharger", 398, 64),
                    ("ref_ShieldOrc", 452, 70), ("ref_Bat", 372, 128)):
        s = sprite(n, 0)
        base.alpha_composite(s, (x - s.width // 2, y - s.height // 2))
    return base.convert("RGB"), col_x, rows


def game_section(width):
    panel, col_x, rows = game_panel()
    margin = 40
    scale = 2
    big = panel.resize((panel.width * scale, panel.height * scale), Image.NEAREST)
    fb = font(FONT_B, 26)
    fm = font(FONT_M, 19)
    fs = font(FONT_B, 18)
    H = 90 + big.height + 70 + panel.height + 60
    img = Image.new("RGB", (width, H), BG)
    d = ImageDraw.Draw(img)
    d.text((margin, 20), "В игровом размере: ~30 px на метр, как в кадре 907×510 (фон — настоящий кадр начала забега)",
           font=fb, fill=GOLD)
    d.text((margin, 56), "Увеличено ×2 без сглаживания. Ряды: A спереди, B спереди, A со спины, B со спины."
                         " В центре — Knight и нынешние Slime, Goblin Shooter, Orc Charger, Shield Bearer, мышь.",
           font=fm, fill=DIM)
    bx = margin + 70
    by = 90
    img.paste(big, (bx, by))
    labels = ["Гоблин\nб. боя", "Нефтяной\nслайм", "Гоблин-\nмаг", "Goblin\nShooter", "Orc\nCharger", "Орк со\nщитом"]
    for cx, lab in zip(col_x, labels):
        for j, line in enumerate(lab.split("\n")):
            tw = d.textlength(line, font=fs)
            d.text((bx + cx * scale - tw / 2, by + big.height + 6 + j * 20), line, font=fs, fill=INK)
    for (ry, var, rot) in rows:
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
    sheet.save(os.path.join(OUT, "enemies_map1_sheet.jpg"), quality=90)
    front = closeup_section("_front", " (вид спереди)")
    front.save(os.path.join(OUT, "enemies_map1_front.jpg"), quality=90)
    # working copy of the game panel at 1:1 for checking
    game_panel()[0].save(os.path.join(SHOTS, "game_panel_1x.png"))
    print("sheet", sheet.size, "front", front.size)


if __name__ == "__main__":
    main()

# Sprint 22.5a3. Composes the author's sheets from the renders of map2_finalize.py (plain Python + Pillow):
#   Docs/Handoff/img/22/enemies_map2_sheet.jpg   close-ups at the game angle + game-size panel
#   Docs/Handoff/img/22/enemies_map2_front.jpg   the same models from the front (faces, sides)
#
#   python ArtSources/Blender/enemies/Map2/tools/make_sheet.py
import os

from PIL import Image, ImageDraw, ImageFont

REPO = os.path.normpath(os.path.join(os.path.dirname(__file__), "..", "..", "..", "..", ".."))
SHOTS = os.path.join(REPO, "Screenshots", "Sprint22", "enemies_map2")
OUT = os.path.join(REPO, "Docs", "Handoff", "img", "22")
FONT_B = os.path.join(REPO, "Assets", "_UI", "Fonts", "Rubik-Bold.ttf")
FONT_M = os.path.join(REPO, "Assets", "_UI", "Fonts", "Rubik-Medium.ttf")
# Clean start-of-run frame of the forest (no enemies yet, hero in the middle, ~30 px per metre at 907x510);
# the swamp has no floor of its own yet (its palette is 22.5a4).
FLOOR_SHOT = os.path.join(REPO, "Screenshots", "Sprint21", "21_16", "step1_controls_907x510.png")
FLOOR_CROP = (110, 46, 900, 336)

BG = (16, 20, 30)
INK = (232, 230, 220)
DIM = (150, 156, 172)
GOLD = (236, 196, 92)

# (title, [(tile, caption)], full_row)
BLOCKS = [
    ("Ядовитый слайм · 1:10 · перекраска слайма", [
        ("ref_Slime", "сейчас: Slime леса"),
        ("ToxicSlime_A", "A · лаймовое желе, светящиеся пузыри сверху, капли у основания"),
        ("ToxicSlime_B", "B · мутная тёмно-оливковая слизь, яд светится пятнами, лаймовые глаза"),
    ], False),
    ("Болотный зомби · 1:45 · медленный и крепкий", [
        ("ref_Skeleton", "для сравнения: Скелет (0:00)"),
        ("SwampZombie_A", "A · утопленник: руки вперёд, отвисшая челюсть, мох и камыш на голове"),
        ("SwampZombie_B", "B · болотный горбун: торф до пояса, мох и грибы на горбу, огромная рука"),
    ], False),
    ("Раздутый труп · 2:20 · лопается лужей яда", [
        ("ref_BombSlime", "та же роль в лесу: Bomb Slime"),
        ("BloatedCorpse_A", "A · огромное брюхо, лаймовые трещины и волдыри, маленькая голова"),
        ("BloatedCorpse_B", "B · горбун с тремя большими волдырями, зашитое брюхо, яд изо рта"),
    ], False),
    ("Скелет-лучник · 6:45 · стреляет издалека", [
        ("ref_Skeleton", "сейчас: Скелет"),
        ("SkeletonArcher_A", "A · капюшон и плащ, лук натянут почти плашмя, колчан за спиной"),
        ("SkeletonArcher_B", "B · железная шляпа-котелок, костяной лук в рост, колчан на бедре"),
    ], False),
    ("Болотная ведьма · 10:30 · бросает стихию лужи", [
        ("ref_GoblinShaman", "та же роль в лесу: гоблин-шаман"),
        ("BogWitch_A", "A · широкая кривая шляпа, седые волосы, посох с фонарём"),
        ("BogWitch_B", "B · плащ из мха, корона из коряг, посох с черепом, шар над ладонью"),
    ], False),
    ("Без изменений и для масштаба", [
        ("ref_Knight", "герой Knight"),
        ("ref_Bat", "летучая мышь (0:35) — как в лесу"),
        ("ref_ShieldOrc", "орки (3:00 и 5:00) — как в лесу"),
    ], False),
    ("Костяной голем · 11:45 · панцирь, затем быстрое ядро", [
        ("ref_SiegeGolemite", "та же роль в лесу: Siege Golemite"),
        ("BoneGolem_A", "A · оссуарий: рёбра, лиловое сердце внутри, черепа на плечах"),
        ("BoneGolemCore_A", "ядро A · скелетик с тем же сердцем"),
        ("BoneGolem_B", "B · могильный: плиты и корни, надгробие за спиной, лиловые трещины"),
        ("BoneGolemCore_B", "ядро B · череп на четырёх костяных лапах"),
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
    full_tw = T  # the same scale as the other rows: 3 m per tile
    half = [b for b in BLOCKS if not b[2]]
    full = [b for b in BLOCKS if b[2]]
    # rows of two half-width blocks, then the full-width ones; each row as tall as its tiles and captions
    rows = [(half[i:i + 2], T) for i in range(0, len(half), 2)] + [([b], full_tw) for b in full]
    y0 = 160
    H = y0 + sum(head_h + tw + cap_h + 20 for _blocks, tw in rows)
    img = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(img)
    fh = font(FONT_B, 40)
    fb = font(FONT_B, 26)
    fm = font(FONT_M, 19)
    d.text((margin, 30), "Враги Ядовитого болота (Некромант, яд) — варианты A / B" + title_note, font=fh, fill=INK)
    sub = ("Один масштаб на всех плитках (3 м по ширине плитки). Кадры из Blender: холодный пол болота (палитра A), "
           "лунный свет и тёплый свет слева. В игре свет и шейдер VoxelLit дадут немного другую картинку.")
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


COLUMNS = [("ToxicSlime", "Ядовитый\nслайм"), ("SwampZombie", "Болотный\nзомби"), ("BloatedCorpse", "Раздутый\nтруп"),
           ("SkeletonArcher", "Скелет-\nлучник"), ("BogWitch", "Болотная\nведьма"), ("BoneGolem", "Костяной\nголем"),
           ("BoneGolemCore", "Ядро\nголема")]
COL_X = [46, 126, 206, 500, 578, 660, 748]
ROWS = [(52, "A", 0), (118, "B", 0), (188, "A", 180), (254, "B", 180)]


def game_panel():
    """Enemies composited at game scale (30 px per metre) on a real start-of-run frame around the Knight."""
    base = Image.open(FLOOR_SHOT).convert("RGBA").crop(FLOOR_CROP)
    for (v, _lab), cx in zip(COLUMNS, COL_X):
        for (ry, var, rot) in ROWS:
            s = sprite(f"{v}_{var}", rot)
            base.alpha_composite(s, (cx - s.width // 2, ry - s.height // 2))
    # current models next to the hero for comparison
    for n, x, y in (("ref_Slime", 290, 68), ("ref_Skeleton", 336, 62), ("ref_BombSlime", 380, 70),
                    ("ref_GoblinShaman", 428, 60), ("ref_SiegeGolemite", 362, 128)):
        s = sprite(n, 0)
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
    d.text((margin, 20), "В игровом размере: ~30 px на метр, как в кадре 907×510 (фон — кадр начала забега в лесу: "
                         "пола болота ещё нет)", font=fb, fill=GOLD)
    d.text((margin, 56), "Увеличено ×2 без сглаживания. Ряды: A спереди, B спереди, A со спины, B со спины. В центре — "
                         "Knight и враги леса: Slime, Скелет, Bomb Slime, гоблин-шаман, Siege Golemite.",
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
    sheet.save(os.path.join(OUT, "enemies_map2_sheet.jpg"), quality=90)
    front = closeup_section("_front", " (вид спереди)")
    front.save(os.path.join(OUT, "enemies_map2_front.jpg"), quality=90)
    game_panel().save(os.path.join(SHOTS, "game_panel_1x.png"))
    print("sheet", sheet.size, "front", front.size)


if __name__ == "__main__":
    main()

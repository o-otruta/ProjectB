# Sprint 22.5b3. Check sheet of the final ice-waste enemies (plain Python + Pillow), from map3_final_finalize.py:
#   Docs/Handoff/img/22/enemies_map3_final.jpg   every frame at the game angle + game-size panel next to the Knight
#
#   python ArtSources/Blender/enemies/Map3/tools/make_final_sheet.py
import os

from PIL import Image, ImageDraw, ImageFont

REPO = os.path.normpath(os.path.join(os.path.dirname(__file__), "..", "..", "..", "..", ".."))
SHOTS = os.path.join(REPO, "Screenshots", "Sprint22", "enemies_map3")
FINAL_SHOTS = os.path.join(SHOTS, "final")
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
FRAME = (70, 76, 92)

WALK = ["Idle", "Walk_00", "Walk_01", "Walk_02", "Walk_03"]
LABELS = {
    "Attack_00": "Attack_00 · замах", "Attack_01": "Attack_01 · удар",
    "Shoot_00": "Shoot_00 · откинулся", "Shoot_01": "Shoot_01 · без носа",
    "Cast_00": "Cast_00 · сфера вверх", "Cast_01": "Cast_01 · сфера вперёд",
}
# (name, title, [frame groups]); each group after the first gets a gap and a gold outline.
ROWS = [
    ("FrostSlime", "Frost Slime — ледяной слайм (прыжок, после смерти ледяная лужа)", [WALK]),
    ("Snowling", "Snowling — снежок (стаи и коридор; взмах когтями и выпад)", [WALK, ["Attack_00", "Attack_01"]]),
    ("Yeti", "Yeti — йети (медленный и крепкий; удар огромной ледяной рукой)", [WALK, ["Attack_00", "Attack_01"]]),
    ("SnowmanArcher", "Snowman Archer — снеговик-стрелок (съёмный нос-морковка, вылетает на Shoot_01)",
     [WALK, ["Shoot_00", "Shoot_01"]]),
    ("IceMage", "Ice Mage — ледяной маг (сфера стихии лужи, как у шамана)", [WALK, ["Cast_00", "Cast_01"]]),
    ("IceGolem", "Ice Golem — ледяной голем: панцирь (Shell) и ядро-паук (Core), как Siege Golemite",
     [["Shell_" + f for f in WALK], ["Core_" + f for f in WALK]]),
]
T = 190
GAP = 10
BREAK = 26


def font(path, size):
    return ImageFont.truetype(path, size)


def tile(key, size):
    im = Image.open(os.path.join(FINAL_SHOTS, "tiles", f"{key}.png")).convert("RGB")
    return im.resize((size, size), Image.LANCZOS)


def frames_section():
    margin = 40
    head_h = 40
    cap_h = 30
    row_h = head_h + T + cap_h + 14
    widest = max(sum(len(g) for g in groups) * (T + GAP) + (len(groups) - 1) * BREAK for _n, _t, groups in ROWS)
    W = margin * 2 + widest
    H = 130 + len(ROWS) * row_h
    img = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(img)
    fh = font(FONT_B, 38)
    fb = font(FONT_B, 24)
    fm = font(FONT_M, 18)
    fs = font(FONT_M, 15)
    d.text((margin, 28), "Враги Ледяной пустоши — финальные модели и кадры", font=fh, fill=INK)
    d.text((margin, 78), "Угол камеры 59°, один масштаб на плитках (3 м по ширине; маг и панцирь голема — 3,4 м, морковка — 1,6 м)."
                         " Кадры из Blender на холодной мостовой пустоши.",
           font=fm, fill=DIM)
    y0 = 120
    for r, (name, title, groups) in enumerate(ROWS):
        y = y0 + r * row_h
        d.text((margin, y + 8), title, font=fb, fill=GOLD)
        x = margin
        for gi, frames in enumerate(groups):
            if gi:
                x += BREAK
            for fr in frames:
                img.paste(tile(f"{name}_{fr}", T), (x, y + head_h))
                special = gi > 0 and name != "IceGolem"
                if special:
                    d.rectangle((x, y + head_h, x + T - 1, y + head_h + T - 1), outline=GOLD, width=2)
                d.text((x + 4, y + head_h + T + 5), LABELS.get(fr, fr), font=fs, fill=INK if special else DIM)
                x += T + GAP
        if name == "FrostSlime":  # spare room in the slime row: the carrot projectile and the Knight for scale
            for key, cap in (("Carrot_Carrot", "Carrot · морковка 1 м"),
                             ("ref_Knight", "Knight · масштаб")):
                x += BREAK
                img.paste(tile(key, T), (x, y + head_h))
                d.rectangle((x, y + head_h, x + T - 1, y + head_h + T - 1), outline=FRAME, width=2)
                d.text((x + 4, y + head_h + T + 5), cap, font=fs, fill=INK)
                x += T
    return img


def sprite(key, rot):
    im = Image.open(os.path.join(FINAL_SHOTS, "sprites", f"{key}_{rot}.png")).convert("RGBA")
    return im.resize((im.width // 4, im.height // 4), Image.LANCZOS)  # 120 px per metre -> 30


COLUMNS = [
    ("FrostSlime", "Walk_00", "Ледяной\nслайм"),
    ("Snowling", "Attack_01", "Снежок"),
    ("Yeti", "Attack_01", "Йети"),
    ("SnowmanArcher", "Shoot_01", "Снеговик-\nстрелок"),
    ("IceMage", "Cast_01", "Ледяной\nмаг"),
    ("IceGolem_Shell", "Walk_00", "Голем:\nпанцирь"),
    ("IceGolem_Core", "Walk_00", "Голем:\nядро"),
]
COL_X = [46, 126, 206, 478, 558, 646, 742]
PANEL_ROWS = [(54, "Idle", 0, "Idle\nспереди"), (142, None, 0, "атака /\nшаг"), (236, "Idle", 180, "Idle\nсо спины")]


def game_panel():
    """Final enemies composited at game scale (30 px per metre) on a real start-of-run Ice Waste frame around Knight."""
    base = Image.open(FLOOR_SHOT).convert("RGBA").resize((907, 510), Image.LANCZOS).crop(FLOOR_CROP)
    for name, attack, _lab in COLUMNS:
        cx = COL_X[[c[0] for c in COLUMNS].index(name)]
        for (ry, fr, rot, _) in PANEL_ROWS:
            s = sprite(f"{name}_{fr or attack}", rot)
            base.alpha_composite(s, (cx - s.width // 2, ry - s.height // 2))
    # Carrot projectile flying right out of SnowmanArcher on Shoot_01
    c_spr = sprite("Carrot_Carrot", 0)
    base.alpha_composite(c_spr, (478 - c_spr.width // 2, 168 - c_spr.height // 2))
    return base.convert("RGB")


def game_section(width):
    panel = game_panel()
    margin = 40
    scale = 2
    big = panel.resize((panel.width * scale, panel.height * scale), Image.NEAREST)
    fb = font(FONT_B, 24)
    fm = font(FONT_M, 18)
    fs = font(FONT_B, 17)
    H = 90 + big.height + 70 + panel.height + 50
    img = Image.new("RGB", (width, H), BG)
    d = ImageDraw.Draw(img)
    d.text((margin, 20), "В игровом размере: ~30 px на метр, как в кадре 907×510 (фон — кадр начала забега на Ледяной пустоши)",
           font=fb, fill=GOLD)
    d.text((margin, 54), "Увеличено ×2 без сглаживания. Ряды: Idle спереди; атака (у слайма и голема — шаг, у снеговика — выстрел морковкой); Idle со спины. В центре — Knight.",
           font=fm, fill=DIM)
    bx = margin + 90
    by = 90
    img.paste(big, (bx, by))
    for (_n, _a, lab), cx in zip(COLUMNS, COL_X):
        for j, line in enumerate(lab.split("\n")):
            tw = d.textlength(line, font=fs)
            d.text((bx + cx * scale - tw / 2, by + big.height + 6 + j * 20), line, font=fs, fill=INK)
    for (ry, _, _, lab) in PANEL_ROWS:
        for j, line in enumerate(lab.split("\n")):
            d.text((margin - 8, by + ry * scale - 18 + j * 20), line, font=font(FONT_M, 16), fill=DIM)
    y1 = by + big.height + 60
    d.text((margin, y1), "Тот же кадр 1:1 — так он выглядит на экране 907×510:", font=fm, fill=DIM)
    img.paste(panel, (margin, y1 + 30))
    return img


def main():
    os.makedirs(OUT, exist_ok=True)
    top = frames_section()
    bottom = game_section(top.width)
    sheet = Image.new("RGB", (top.width, top.height + bottom.height), BG)
    sheet.paste(top, (0, 0))
    sheet.paste(bottom, (0, top.height))
    sheet.save(os.path.join(OUT, "enemies_map3_final.jpg"), quality=90)
    game_panel().save(os.path.join(FINAL_SHOTS, "game_panel_final_1x.png"))
    print("sheet", sheet.size)


if __name__ == "__main__":
    main()

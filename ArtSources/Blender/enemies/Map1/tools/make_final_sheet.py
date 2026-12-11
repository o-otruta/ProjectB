# Sprint 22.3. Check sheet of the final map-1 enemies (plain Python + Pillow), from map1_final_finalize.py renders:
#   Docs/Handoff/img/22/enemies_map1_final.jpg   every frame at the game angle + game-size panel next to the Knight
#
#   python ArtSources/Blender/enemies/Map1/tools/make_final_sheet.py
import os

from PIL import Image, ImageDraw, ImageFont

REPO = os.path.normpath(os.path.join(os.path.dirname(__file__), "..", "..", "..", "..", ".."))
SHOTS = os.path.join(REPO, "Screenshots", "Sprint22", "enemies", "final")
OUT = os.path.join(REPO, "Docs", "Handoff", "img", "22")
FONT_B = os.path.join(REPO, "Assets", "_UI", "Fonts", "Rubik-Bold.ttf")
FONT_M = os.path.join(REPO, "Assets", "_UI", "Fonts", "Rubik-Medium.ttf")
# Clean start-of-run frame (no enemies yet, hero in the middle, ~30 px per metre at 907x510).
FLOOR_SHOT = os.path.join(REPO, "Screenshots", "Sprint21", "21_16", "step1_controls_907x510.png")
FLOOR_CROP = (110, 46, 900, 336)

BG = (16, 20, 30)
INK = (232, 230, 220)
DIM = (150, 156, 172)
GOLD = (236, 196, 92)
FRAME = (70, 76, 92)

FRAME_LABELS = {
    "Idle": "Idle", "Walk_00": "Walk_00", "Walk_01": "Walk_01", "Walk_02": "Walk_02", "Walk_03": "Walk_03",
    "Attack_00": "Attack_00 · замах", "Attack_01": "Attack_01 · удар",
    "Cast_00": "Cast_00 · посох вверх", "Cast_01": "Cast_01 · посох вперёд",
    "Throw_00": "Throw_00 · над головой", "Throw_01": "Throw_01 · бросок",
    "Charge": "Charge · рывок (0,8 с)",
}
WALK = ["Idle", "Walk_00", "Walk_01", "Walk_02", "Walk_03"]
# name -> (title, frames)
ROWS = [
    ("GoblinRaider", "Goblin Raider — гоблин ближнего боя (тесак)", WALK + ["Attack_00", "Attack_01"]),
    ("OilSlime", "Oil Slime — нефтяной слайм (прыжок, атаки нет)", WALK),
    ("GoblinShaman", "Goblin Shaman — гоблин-маг (сфера на glow, бледная)", WALK + ["Cast_00", "Cast_01"]),
    ("GoblinShooter", "Goblin Shooter — корзина камней, праща", WALK + ["Throw_00", "Throw_01"]),
    ("OrcCharger", "Orc Charger — бык", WALK + ["Charge", "Attack_00", "Attack_01"]),
    ("ShieldOrc", "Shield Orc — орк со щитом и топором", WALK + ["Attack_00", "Attack_01"]),
]


def font(path, size):
    return ImageFont.truetype(path, size)


def tile(key, size):
    im = Image.open(os.path.join(SHOTS, "tiles", f"{key}.png")).convert("RGB")
    return im.resize((size, size), Image.LANCZOS)


def frames_section():
    T = 210
    gap = 10
    margin = 40
    head_h = 40
    cap_h = 30
    row_h = head_h + T + cap_h + 14
    W = margin * 2 + 8 * T + 7 * gap + 24
    H = 130 + len(ROWS) * row_h
    img = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(img)
    fh = font(FONT_B, 38)
    fb = font(FONT_B, 24)
    fm = font(FONT_M, 18)
    fs = font(FONT_M, 16)
    d.text((margin, 28), "Враги первой карты — финальные модели и кадры", font=fh, fill=INK)
    d.text((margin, 78), "Угол камеры 59°, один масштаб на всех плитках (3 м по ширине). Кадры из Blender (ночь Starlit,"
                         " тёплый свет слева); в игре VoxelLit даст немного другую картинку.", font=fm, fill=DIM)
    y0 = 120
    for r, (name, title, frames) in enumerate(ROWS):
        y = y0 + r * row_h
        d.text((margin, y + 8), title, font=fb, fill=GOLD)
        x = margin
        for k, fr in enumerate(frames):
            if k == len(WALK):
                x += 24  # visual break between the walk cycle and the attack frames
            img.paste(tile(f"{name}_{fr}", T), (x, y + head_h))
            if k >= len(WALK):
                d.rectangle((x, y + head_h, x + T - 1, y + head_h + T - 1), outline=GOLD, width=2)
            d.text((x + 4, y + head_h + T + 5), FRAME_LABELS[fr], font=fs, fill=INK if k >= len(WALK) else DIM)
            x += T + gap
        if name == "OilSlime":  # spare room in the slime row: the shooter's stone
            x += 24
            img.paste(tile("Stone_Stone", T), (x, y + head_h))
            d.rectangle((x, y + head_h, x + T - 1, y + head_h + T - 1), outline=FRAME, width=2)
            d.text((x + 4, y + head_h + T + 5), "Stone · снаряд 3×3×3", font=fs, fill=INK)
    return img


def sprite(key, rot):
    im = Image.open(os.path.join(SHOTS, "sprites", f"{key}_{rot}.png")).convert("RGBA")
    return im.resize((im.width // 4, im.height // 4), Image.LANCZOS)  # 120 px per metre -> 30


NAMES = [r[0] for r in ROWS]
ATTACK = {"GoblinRaider": "Attack_01", "OilSlime": "Walk_00", "GoblinShaman": "Cast_01",
          "GoblinShooter": "Throw_00", "OrcCharger": "Charge", "ShieldOrc": "Attack_01"}
COL_X = [52, 142, 232, 452, 552, 662]
PANEL_ROWS = [(54, "Idle", 0, "Idle\nспереди"), (140, None, 0, "атака /\nрывок"), (236, "Idle", 180, "Idle\nсо спины")]


def game_panel():
    """Final enemies composited at game scale (30 px per metre) on a real start-of-run frame around the Knight."""
    base = Image.open(FLOOR_SHOT).convert("RGBA").crop(FLOOR_CROP)
    for ci, n in enumerate(NAMES):
        for (ry, fr, rot, _) in PANEL_ROWS:
            s = sprite(f"{n}_{fr or ATTACK[n]}", rot)
            base.alpha_composite(s, (COL_X[ci] - s.width // 2, ry - s.height // 2))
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
    d.text((margin, 20), "В игровом размере: ~30 px на метр, как в кадре 907×510 (фон — настоящий кадр начала забега,"
                         " в центре Knight)", font=fb, fill=GOLD)
    d.text((margin, 54), "Увеличено ×2 без сглаживания. Ряды: Idle спереди; атака (у слайма — кадр прыжка, у Orc Charger —"
                         " поза рывка); Idle со спины.", font=fm, fill=DIM)
    bx = margin + 90
    by = 90
    img.paste(big, (bx, by))
    labels = ["Goblin\nRaider", "Oil\nSlime", "Goblin\nShaman", "Goblin\nShooter", "Orc\nCharger", "Shield\nOrc"]
    for cx, lab in zip(COL_X, labels):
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
    sheet.save(os.path.join(OUT, "enemies_map1_final.jpg"), quality=90)
    game_panel().save(os.path.join(SHOTS, "game_panel_final_1x.png"))
    print("sheet", sheet.size)


if __name__ == "__main__":
    main()

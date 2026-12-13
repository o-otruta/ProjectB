# Sprint 22.5a3. Check sheet of the final poison-swamp enemies (plain Python + Pillow), from map2_final_finalize.py:
#   Docs/Handoff/img/22/enemies_map2_final.jpg   every frame at the game angle + game-size panel next to the Knight
#
#   python ArtSources/Blender/enemies/Map2/tools/make_final_sheet.py
import os

from PIL import Image, ImageDraw, ImageFont

REPO = os.path.normpath(os.path.join(os.path.dirname(__file__), "..", "..", "..", "..", ".."))
SHOTS = os.path.join(REPO, "Screenshots", "Sprint22", "enemies_map2", "final")
OUT = os.path.join(REPO, "Docs", "Handoff", "img", "22")
FONT_B = os.path.join(REPO, "Assets", "_UI", "Fonts", "Rubik-Bold.ttf")
FONT_M = os.path.join(REPO, "Assets", "_UI", "Fonts", "Rubik-Medium.ttf")
# Clean start-of-run frame of the forest (no enemies yet, hero in the middle, ~30 px per metre at 907x510);
# the swamp floor is 22.5a4.
FLOOR_SHOT = os.path.join(REPO, "Screenshots", "Sprint21", "21_16", "step1_controls_907x510.png")
FLOOR_CROP = (110, 46, 900, 336)

BG = (16, 20, 30)
INK = (232, 230, 220)
DIM = (150, 156, 172)
GOLD = (236, 196, 92)
FRAME = (70, 76, 92)

WALK = ["Idle", "Walk_00", "Walk_01", "Walk_02", "Walk_03"]
LABELS = {
    "Attack_00": "Attack_00 · замах", "Attack_01": "Attack_01 · удар",
    "Spit_00": "Spit_00 · набрал яд", "Spit_01": "Spit_01 · плевок",
    "Shoot_00": "Shoot_00 · натянул", "Shoot_01": "Shoot_01 · выстрел",
    "Cast_00": "Cast_00 · сфера вверх", "Cast_01": "Cast_01 · сфера вперёд",
}
# (name, title, [frame groups]); each group after the first gets a gap and a gold outline.
ROWS = [
    ("ToxicSlime", "Toxic Slime — ядовитый слайм (прыжок, атаки нет)", [WALK]),
    ("SwampZombie", "Swamp Zombie — болотный зомби (удар огромной рукой)", [WALK, ["Attack_00", "Attack_01"]]),
    ("BloatedCorpse", "Bloated Corpse — раздутый труп (плевок ядом, между плевками бьёт рукой)",
     [WALK, ["Spit_00", "Spit_01"], ["Attack_00", "Attack_01"]]),
    ("SkeletonArcher", "Skeleton Archer — скелет-лучник (Idle — лук наполовину натянут)",
     [WALK, ["Shoot_00", "Shoot_01"]]),
    ("BogWitch", "Bog Witch — болотная ведьма (сфера стихии лужи, как у шамана)", [WALK, ["Cast_00", "Cast_01"]]),
    ("BoneGolem", "Bone Golem — костяной голем: панцирь (Shell) и ядро (Core), как Siege Golemite",
     [["Shell_" + f for f in WALK], ["Core_" + f for f in WALK]]),
]
T = 190
GAP = 10
BREAK = 26


def font(path, size):
    return ImageFont.truetype(path, size)


def tile(key, size):
    im = Image.open(os.path.join(SHOTS, "tiles", f"{key}.png")).convert("RGB")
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
    d.text((margin, 28), "Враги Ядовитого болота — финальные модели и кадры", font=fh, fill=INK)
    d.text((margin, 78), "Угол камеры 59°, один масштаб на плитках (3 м по ширине; ведьма и панцирь голема — 3,4 м)."
                         " Кадры из Blender на холодном торфяном полу; в игре VoxelLit даст немного другую картинку.",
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
                special = gi > 0 and name != "BoneGolem"
                if special:
                    d.rectangle((x, y + head_h, x + T - 1, y + head_h + T - 1), outline=GOLD, width=2)
                d.text((x + 4, y + head_h + T + 5), LABELS.get(fr, fr), font=fs, fill=INK if special else DIM)
                x += T + GAP
        if name == "ToxicSlime":  # spare room in the slime row: the archer's arrow and the Knight for scale
            for key, cap in (("BoneArrow_BoneArrow", "BoneArrow · стрела 1 м"),
                             ("ref_Knight", "Knight · масштаб")):
                x += BREAK
                img.paste(tile(key, T), (x, y + head_h))
                d.rectangle((x, y + head_h, x + T - 1, y + head_h + T - 1), outline=FRAME, width=2)
                d.text((x + 4, y + head_h + T + 5), cap, font=fs, fill=INK)
                x += T
    return img


def sprite(key, rot):
    im = Image.open(os.path.join(SHOTS, "sprites", f"{key}_{rot}.png")).convert("RGBA")
    return im.resize((im.width // 4, im.height // 4), Image.LANCZOS)  # 120 px per metre -> 30


COLUMNS = [("ToxicSlime", "Walk_00", "Ядовитый\nслайм"), ("SwampZombie", "Attack_01", "Болотный\nзомби"),
           ("BloatedCorpse", "Spit_01", "Раздутый\nтруп"), ("SkeletonArcher", "Shoot_00", "Скелет-\nлучник"),
           ("BogWitch", "Cast_01", "Болотная\nведьма"), ("BoneGolem_Shell", "Walk_00", "Голем:\nпанцирь"),
           ("BoneGolem_Core", "Walk_00", "Голем:\nядро")]
COL_X = [46, 124, 204, 478, 556, 646, 742]
PANEL_ROWS = [(54, "Idle", 0, "Idle\nспереди"), (142, None, 0, "атака /\nшаг"), (236, "Idle", 180, "Idle\nсо спины")]


def game_panel():
    """Final enemies composited at game scale (30 px per metre) on a real start-of-run frame around the Knight."""
    base = Image.open(FLOOR_SHOT).convert("RGBA").crop(FLOOR_CROP)
    for name, attack, _lab in COLUMNS:
        cx = COL_X[[c[0] for c in COLUMNS].index(name)]
        for (ry, fr, rot, _) in PANEL_ROWS:
            s = sprite(f"{name}_{fr or attack}", rot)
            base.alpha_composite(s, (cx - s.width // 2, ry - s.height // 2))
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
    d.text((margin, 20), "В игровом размере: ~30 px на метр, как в кадре 907×510 (фон — кадр начала забега в лесу:"
                         " пола болота ещё нет)", font=fb, fill=GOLD)
    d.text((margin, 54), "Увеличено ×2 без сглаживания. Ряды: Idle спереди; атака (у слайма и голема — шаг); Idle со"
                         " спины. В центре — Knight.", font=fm, fill=DIM)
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
    sheet.save(os.path.join(OUT, "enemies_map2_final.jpg"), quality=90)
    game_panel().save(os.path.join(SHOTS, "game_panel_final_1x.png"))
    print("sheet", sheet.size)


if __name__ == "__main__":
    main()

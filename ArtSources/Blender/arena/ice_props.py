"""Ice Waste arena voxels. Run after voxel_boss_builder.py in the same namespace."""

import math
import random

PALETTE = [
    "#222939", "#354354", "#4d5e72", "#657d92",  # slate and recessed mortar
    "#748da5", "#9bb4c9", "#c4d7e7", "#e0ebf3",  # snow shadow to crest
    "#162f35", "#25474b", "#335b57", "#4b7066",  # spruce needles
    "#282a2d", "#3e3b3c", "#534848",             # bark
    "#4d9fc8", "#7ccbe9", "#b8ecf8", "#eefdff",  # crystal facets: shaded, body, lit, ridge and tip
    "#26a8d7", "#65def5", "#d7faff",             # flame
    "#52656a", "#708589", "#92a6aa",             # frozen grass
]
MORTAR, SLATE, SLATE_MID, SLATE_TOP = range(4)
SNOW_SHADOW, SNOW_EDGE, SNOW, SNOW_TOP = range(4, 8)
NEEDLES_DARK, NEEDLES, NEEDLES_MID, NEEDLES_TIP = range(8, 12)
BARK_DARK, BARK, BARK_TOP = range(12, 15)
ICE_DARK, ICE, ICE_LIGHT, ICE_TIP = range(15, 19)
FLAME_BLUE, FLAME_CYAN, FLAME_CORE = range(19, 22)
GRASS_DARK, GRASS, GRASS_TIP = range(22, 25)


def model(name, scale=1.0):
    m = VoxelModel(name, PALETTE)
    m.export_scale = scale
    return m, m.add(Part("Main", (0, 0, 0)))


def paint_bark(p, seed):
    def color(pos, voxel):
        x, y, z = pos
        if voxel[0] != BARK:
            return None
        n = vnoise(x, y, z * 0.25, 2.5, seed)
        return (BARK_DARK if n < 0.34 else BARK_TOP if n > 0.68 else BARK, False)
    p.paint(color)


def stone(p, x0, x1, y0, y1, z0, z1, seed):
    """One masonry block. Use broad color patches and a lighter tread."""
    for z in range(z0, z1 + 1):
        for y in range(y0, y1 + 1):
            for x in range(x0, x1 + 1):
                if (x in (x0, x1)) and (y in (y0, y1)) and (z in (z0, z1)):
                    continue
                n = vnoise(x, y, z, 4.0, seed)
                col = (SLATE_TOP if n > 0.35 else SLATE_MID) if z == z1 else (
                    SLATE if n < 0.61 else SLATE_MID)
                p.vox[x, y, z] = (col, False)


def snow_cap(p, x0, x1, y0, y1, z, seed, depth=2):
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            n = vnoise(x, y, 0, 3.5, seed)
            edge = min(x - x0, x1 - x, y - y0, y1 - y)
            if edge == 0 and n < 0.37:
                continue
            h = depth + int(n > 0.55) - int(edge == 0)
            for k in range(max(1, h)):
                col = SNOW_EDGE if k == 0 and edge <= 1 else SNOW_TOP if n > 0.52 else SNOW
                p.vox[x, y, z + k] = (col, False)


def drift(p, cx, cy, rx, ry, height, seed):
    for z in range(height):
        for y in range(cy - ry, cy + ry + 1):
            for x in range(cx - rx, cx + rx + 1):
                n = vnoise(x, y, 0, 3.0, seed)
                radius = ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2
                if radius + (z / height) ** 1.45 > 0.92 + n * 0.25:
                    continue
                col = SNOW_SHADOW if z == 0 and radius > 0.53 else SNOW_EDGE if z == 0 else (
                    SNOW_TOP if n > 0.60 else SNOW)
                p.vox[x, y, z] = (col, False)


def spruce(name, small):
    m, p = model(name)
    trunk_radius = 1 if small else 2
    p.box(-trunk_radius, trunk_radius, -trunk_radius, trunk_radius, 0, 23 if small else 38, BARK)
    paint_bark(p, 801 if small else 802)
    tiers = [(5, 8, 7), (10, 7, 7), (15, 5, 7), (20, 3, 6)] if small else [
        (7, 13, 10), (13, 11, 10), (20, 9, 10), (27, 7, 9), (33, 4, 9)]
    for i, (start, radius, height) in enumerate(tiers):
        phase = i * 0.63 + (0.45 if small else 0)
        for k in range(height):
            r = radius * (1 - 0.86 * k / (height - 1))
            limit = math.ceil(r * 1.21)
            for y in range(-limit, limit + 1):
                for x in range(-limit, limit + 1):
                    angle = math.atan2(y, x) + phase
                    lobe = 0.89 + 0.13 * math.cos(angle * 5) + 0.08 * math.sin(angle * 3)
                    d = math.hypot(x, y)
                    if d > r * lobe:
                        continue
                    n = vnoise(x, y, k, 4.0, 830 + i)
                    if k <= 1 or (k <= 3 and n < 0.42):
                        col = NEEDLES_DARK if k == 0 else NEEDLES if n < 0.60 else NEEDLES_MID
                        if d > r * 0.75 and n > 0.57:
                            col = NEEDLES_TIP
                    else:
                        col = SNOW_EDGE if k <= 3 else SNOW_TOP if n > 0.55 else SNOW
                    p.vox[x, y, start + k] = (col, False)
    drift(p, -3, 2, 6 if small else 8, 4, 2, 900)
    drift(p, 4, -3, 4 if small else 6, 4, 2, 903)
    return m


def crystal(p, x, y, h, width, lean_x, lean_y, heading, seed):
    """A shard after the author's mockup (outline 15.12.2026): widest at the foot and narrowing all the way up to a
    sharp tip, a flattened diamond in section like a blade with a ridge, a lit and a shaded half, a white tip."""
    cs, sn = math.cos(heading), math.sin(heading)
    for z in range(h):
        t = z / max(1, h - 1)
        cx, cy = x + lean_x * t, y + lean_y * t
        r = max(0.55, width * (1.0 - t ** 1.5) ** 0.9 * (1.12 if t < 0.06 else 1.0))
        flat = r * 0.72
        for py in range(math.floor(cy - r), math.ceil(cy + r) + 1):
            for px in range(math.floor(cx - r), math.ceil(cx + r) + 1):
                dx, dy = px - cx, py - cy
                u, v = dx * cs + dy * sn, dy * cs - dx * sn
                if abs(u) / max(0.55, flat) + abs(v) / r > 1.0:
                    continue
                if t < 0.08:
                    col = ICE_DARK
                elif u > -0.2:
                    col = ICE_LIGHT
                else:
                    col = ICE
                if t > 0.82:
                    col = ICE_TIP
                p.vox[px, py, z] = (col, col == ICE_TIP and t > 0.94)


CRYSTAL_VOXEL = 0.7  # the large crystal uses 7 cm voxels instead of 10 cm: finer steps along the blades (author 15.12.2026)


def crystals(name, large):
    # The small cluster already uses 5 cm voxels.
    k = 1.0 / CRYSTAL_VOXEL if large else 1.0
    m, p = model(name, CRYSTAL_VOXEL if large else 0.5)
    # One tall central blade with a smaller ring of blades at its foot, leaning out a little (mockup outline).
    # Sizes are in 10 cm voxels and scaled to the finer grid.
    specs = [(0, 0, 40, 6.6, 1, 0), (-9, 1, 26, 3.3, -2, 0),
             (9, -1, 21, 3.3, 2, 0), (-5, -8, 13, 2.6, -1, -1),
             (5, -8, 11, 2.4, 1, -1), (2, 8, 17, 2.8, 0, 1)] if large else [
        (0, 0, 16, 3.2, 0, 0), (-5, 0, 10, 2.0, -1, 0),
        (5, -1, 8, 1.8, 1, -1), (1, 5, 7, 1.6, 0, 1)]
    for i, (x, y, h, w, lx, ly) in enumerate(specs):
        crystal(p, round(x * k), round(y * k), round(h * k), w * k, lx * k, ly * k, 0.20 + i * 0.52, 960 + i)
    drift(p, 0, 0, round((8 if large else 5) * k), round(5 * k), round(2 * k), 947)
    for i, (x, y, h) in enumerate([(-10, -1, 4), (8, -6, 5), (4, 8, 4)] if large else [(-6, -4, 3), (7, 5, 3)]):
        crystal(p, round(x * k), round(y * k), round(h * k), 1.2 * k, 0, 0, i, 980 + i)
    return m


def icicle(p, x, y, lip, length):
    for k in range(length):
        r = 1 if k < length // 3 else 0
        p.box(x - r, x, y - r, y, lip - k, lip - k, ICE if k < length - 2 else ICE_LIGHT)


def wall():
    m, p = model("IceRuinWall")
    stone(p, -18, 17, -5, 4, 0, 2, 1000)
    skyline = [5, 5, 4, 4, 3, 4]
    for course in range(5):
        for i in range(7):
            lo = max(-17, -17 + i * 6 - (3 if course % 2 else 0))
            hi = min(16, -12 + i * 6 - (3 if course % 2 else 0))
            if hi < lo or course >= skyline[min(i, len(skyline) - 1)]:
                continue
            z = 3 + course * 4
            p.box(lo, hi, -3, 2, z, z + 3, MORTAR)
            stone(p, lo, hi - (hi > lo), -4, 3, z + 1, z + 3, 1007 + i + course * 11)
    for i, (lo, hi, z) in enumerate([(-18, -7, 23), (-6, 4, 19), (5, 9, 15), (10, 17, 19)]):
        snow_cap(p, lo, hi, -5, 4, z, 1070 + i)
        icicle(p, lo + 2, -5, z, 6 - i % 3)
        icicle(p, hi - 1, 4, z, 4 + i % 3)
    drift(p, -11, -5, 7, 4, 3, 1100)
    drift(p, 12, 6, 7, 5, 3, 1107)
    return m


def arch():
    m, p = model("IceArch")
    for i, cx in enumerate((-12, 12)):
        stone(p, cx - 5, cx + 5, -5, 4, 0, 2, 1140 + i)
        for course in range(5):
            z = 3 + course * 4
            stone(p, cx - 4, cx + 4, -4, 3, z, z + 2, 1150 + i * 11 + course)
            p.box(cx - 3, cx + 3, -3, 2, z + 3, z + 3, MORTAR)
        stone(p, cx - 5, cx + 5, -5, 4, 23, 25, 1170 + i)
    for i, x in enumerate(range(-13, 15, 6)):
        stone(p, x, x + 5, -4, 3, 25, 29 if i != 4 else 28, 1180 + i)
    p.ellipsoid((0, 0, 21), (11.4, 7, 6.0), carve=True)
    snow_cap(p, -16, 10, -5, 4, 30, 1190)
    snow_cap(p, 11, 16, -5, 4, 29, 1191)
    for x, y, h in ((-13, -5, 5), (-8, -5, 3), (12, -5, 7), (4, 4, 4)):
        icicle(p, x, y, 30, h)
    drift(p, 14, 2, 6, 5, 2, 1192)
    return m


def gravestone():
    m, p = model("IceGravestone")
    stone(p, -5, 5, -4, 3, 0, 1, 1200)
    stone(p, -4, 4, -2, 2, 2, 10, 1204)
    stone(p, -3, 3, -2, 2, 11, 12, 1205)
    stone(p, -2, 2, -2, 2, 13, 13, 1206)
    snow_cap(p, -3, 3, -3, 3, 14, 1207, 1)
    for x, z in ((-2, 8), (-1, 8), (0, 8), (1, 8), (0, 7), (0, 6)):
        p.vox[x, -2, z] = (MORTAR, False)
    drift(p, 4, 1, 4, 3, 2, 1208)
    return m


def pedestal():
    m, p = model("IcePedestal")
    for i, (r, a, b) in enumerate([(6, 0, 1), (5, 2, 3), (3, 4, 8), (5, 9, 10), (6, 11, 13)]):
        stone(p, -r, r, -r, r, a, b, 1250 + i)
    p.box(-4, 4, -4, 4, 12, 13, carve=True)
    p.box(-4, 4, -4, 4, 12, 12, ICE_DARK)
    for i, (cx, cy, height, lean) in enumerate([(-1, 0, 10, 2), (-3, -2, 6, -2), (2, 1, 7, 2)]):
        for k in range(height):
            t = k / max(1, height - 1)
            x = cx + round(lean * t)
            y = cy + round(t * 1.4)
            radius = max(0, round((2.8 - i * 0.5) * (1 - t)))
            for dy in range(-radius, radius + 1):
                for dx in range(-radius, radius + 1):
                    if dx * dx + dy * dy > radius * radius + 0.6:
                        continue
                    col = FLAME_BLUE if k < 2 else FLAME_CORE if abs(dx) + abs(dy) < 2 and t < 0.69 else FLAME_CYAN
                    p.vox[x + dx, y + dy, 13 + k] = (col, True)
    p.box(1, 2, 2, 2, 24, 24, FLAME_CYAN, glow=True)
    p.box(-5, -5, -1, -1, 21, 21, FLAME_BLUE, glow=True)
    return m


def rubble():
    m, p = model("IceRubble", 0.5)
    for i, (x, y, size, h) in enumerate([(-8, -3, 7, 4), (1, -5, 9, 6), (2, 6, 5, 4), (-7, 6, 4, 2)]):
        stone(p, x, x + size - 1, y, y + size - 1, 0, h, 1300 + i)
        if i < 2:
            snow_cap(p, x + 1, x + size - 2, y, y + size - 2, h + 1, 1310 + i, 1)
    return m


def boulder():
    m, p = model("IceBoulder")
    for z in range(10):
        for y in range(-7, 7):
            for x in range(-8, 9):
                n = vnoise(x, y, z, 4.0, 1330)
                if (x / 8.0) ** 2 + ((y - 1) / 6.4) ** 2 + (z / 9.0) ** 2 > 0.87 + n * 0.31:
                    continue
                col = SLATE if n < 0.58 else SLATE_MID
                if z >= 5:
                    col = SNOW_EDGE if z <= 6 else SNOW_TOP if n > 0.66 else SNOW
                p.vox[x, y, z] = (col, False)
    drift(p, -4, -3, 5, 4, 2, 1334)
    return m


def snow_tuft():
    m, p = model("IceSnowTuft", 0.5)
    drift(p, -2, 0, 5, 3, 3, 1350)
    drift(p, 2, 1, 4, 3, 2, 1352)
    return m


def frozen_grass():
    m, p = model("IceFrozenGrass", 0.5)
    drift(p, 0, 0, 4, 3, 2, 1376)
    rng = random.Random(1370)
    for x, y in [(-2, -1), (-2, 1), (2, 0), (1, -2), (0, 1), (2, 2)]:
        h = rng.randint(4, 7)
        dx = -1 if x < 0 else 1
        for k in range(h):
            col = GRASS_DARK if k < 2 else GRASS_TIP if k == h - 1 else GRASS
            p.vox[x + dx * (k // 3), y, k] = (col, False)
    return m


def geyser():
    m, p = model("IceGeyser")
    rng = random.Random(2285)
    for y in range(-9, 10):
        for x in range(-10, 11):
            angle = math.atan2(y, x)
            radius = math.hypot(x, y * 1.16)
            lip = 6.6 + math.cos(angle * 3) * 0.85 + math.sin(angle * 5) * 0.4
            if radius > lip + rng.uniform(1.4, 3.1):
                continue
            height = 0 if radius < lip - 2.5 else max(1, round(
                4 - abs(radius - lip) + math.sin(angle * 4) + rng.uniform(-0.7, 0.7)))
            for z in range(height + 1):
                if height == 0:
                    color = MORTAR if radius < lip - 3.4 else ICE_DARK
                elif z == height:
                    color = rng.choice((ICE, ICE_LIGHT, SNOW, SNOW_TOP))
                else:
                    color = ICE_DARK if radius < lip else rng.choice((SLATE_MID, ICE_DARK, ICE))
                p.box(x, x, y, y, z, z, color)
    return m


def build_models(only=None):
    builders = {
        "IceSpruce": lambda: spruce("IceSpruce", False),
        "IceSpruceSmall": lambda: spruce("IceSpruceSmall", True),
        "IceCrystals": lambda: crystals("IceCrystals", True),
        "IceCrystalsSmall": lambda: crystals("IceCrystalsSmall", False),
        "IceRuinWall": wall,
        "IceArch": arch,
        "IceGravestone": gravestone,
        "IcePedestal": pedestal,
        "IceRubble": rubble,
        "IceBoulder": boulder,
        "IceSnowTuft": snow_tuft,
        "IceFrozenGrass": frozen_grass,
        "IceGeyser": geyser,
    }
    return {name: build() for name, build in builders.items() if only is None or name in only}


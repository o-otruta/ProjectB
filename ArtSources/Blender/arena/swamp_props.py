"""Sprint 22.5a4: arena props of the Poison Swamp (map 2), one model per ArenaConfig slot.

Run after voxel_boss_builder.py in the same namespace (see tools/swamp_props_preview.py):

    models = ns["build_models"]()          # {"SwampDeadTree": VoxelModel, ...}

Palette: blue-grey grave stone and cold grey-brown wood, after the author's Gemini mockup (14.12.2026) moss is lime,
like the floor moss, and so are the hanging moss, the glowing mushrooms and the green fire of the braziers: on the mockup
lime does not hide the poison, which stays the brightest and glowing thing on screen (author 14.12.2026). Red belongs
to danger only. All models share one palette (one material pair in Unity, like the arena border). The game camera looks
down at ~59 degrees, so every model is designed by its top: wide readable tops (grave slabs, capitals, crowns), not thin
vertical detail.

Slots:
    obstacles   SwampDeadTree, SwampSnag, SwampStump, SwampCrypt, SwampGrave, SwampReeds, SwampFence (the forest's seven
                slots) and the mockup's ruins and trees: SwampPillar, SwampPillarBroken, SwampRuinWall, SwampMossTree
    lights      SwampCandles, SwampLantern, SwampBrazier (green fire)
    small props SwampBones, SwampMushrooms, SwampCross, SwampRubble, SwampRoots
    canals      SwampBridge
"""

import math

PALETTE = [
    "#25222a", "#37323a", "#4c4649", "#665e5b", "#827970",   # 0-4   dead wood, cold grey, dark -> bleached
    "#2a2f37", "#3c434d", "#545d69", "#6d7784", "#8b95a2",   # 5-9   grave stone, cool blue-grey
    "#34501a", "#4a7020", "#64912a",                         # 10-12 moss, lime like the floor moss (mockup)
    "#4f7d1f", "#72a82c",                                    # 13-14 hanging moss, lime
    "#3d4529", "#57603a", "#757b4c",                         # 15-17 reed stems
    "#3b2b24", "#5b4333",                                    # 18-19 cattail heads
    "#8e887a", "#b6b09e", "#d9d3c0",                         # 20-22 bone
    "#2f5c18", "#5aa524", "#8fd843",                         # 23-25 mushroom caps, lime; the top glows
    "#b5ada5",                                               # 26    mushroom stem
    "#eeffd6",                                               # 27    mushroom spots (glow)
    "#c9bfa7", "#e7dfc9",                                    # 28-29 candle wax
    "#e8812f", "#ffb04a", "#ffe08a", "#fff6dc",              # 30-33 ember, flame, flame light, core (glow)
    "#22242a", "#383b43", "#545862",                         # 34-36 iron
    "#ffd88f", "#fff0c8",                                    # 37-38 lantern glass (glow)
    "#2a2426", "#3b3335",                                    # 39-40 peat
    "#7a6e72", "#a29498",                                    # 41-42 bracket fungus
    "#3f2f24", "#5e4734", "#7a5f45", "#93765a",              # 43-46 bridge planks, warm brown (author's mockup)
    "#17291c", "#203a26", "#2c4f31", "#3b663b",              # 47-50 leaves, dark swamp green
    "#2c8a26", "#55d035", "#a3fb66", "#eaffd4",              # 51-54 green fire: base, flame, light, core (glow)
]

WOOD_DK, WOOD_1, WOOD, WOOD_LT, WOOD_HI = range(0, 5)
STONE_DK, STONE_1, STONE, STONE_LT, STONE_HI = range(5, 10)
MOSS_DK, MOSS, MOSS_LT = range(10, 13)
LICHEN, LICHEN_LT = 13, 14
REED_DK, REED, REED_LT, CATTAIL_DK, CATTAIL = range(15, 20)
BONE_DK, BONE, BONE_HI = range(20, 23)
CAP_DK, CAP, CAP_LT, STEM, SPOT = range(23, 28)
WAX, WAX_LT = 28, 29
EMBER, FLAME, FLAME_LT, FLAME_CORE = range(30, 34)
IRON_DK, IRON, IRON_HI = range(34, 37)
GLASS, GLASS_HI = 37, 38
PEAT_DK, PEAT = 39, 40
FUNGUS, FUNGUS_LT = 41, 42
PLANK_DK, PLANK_1, PLANK, PLANK_LT = range(43, 47)
LEAF_DK, LEAF_1, LEAF, LEAF_LT = range(47, 51)
GFIRE_DK, GFIRE, GFIRE_LT, GFIRE_CORE = range(51, 55)

WOOD_COLS = (WOOD_DK, WOOD_1, WOOD, WOOD_LT, WOOD_HI)
STONE_COLS = (STONE_DK, STONE_1, STONE, STONE_LT, STONE_HI)
MOSS_COLS = (MOSS_DK, MOSS, MOSS_LT)
LEAF_COLS = (LEAF_DK, LEAF_1, LEAF, LEAF_LT)


# --- shading ------------------------------------------------------------------------------------------------------
def _is_top(part, p):
    x, y, z = p
    return (x, y, z + 1) not in part.vox


def wood_shade(part, seed, moss=0.0):
    """Bark: vertical streaks (noise stretched along z), lighter tops, optional olive moss on top faces."""

    def fn(p, v):
        col, glow = v
        if glow or col not in WOOD_COLS:
            return None
        x, y, z = p
        streak = vnoise(x * 2.2, y * 2.2, z * 0.35, 3.0, seed)
        c = WOOD_1 if streak < 0.33 else (WOOD_LT if streak > 0.7 else WOOD)
        if _is_top(part, p):
            c = WOOD_HI if streak > 0.55 else WOOD_LT
            if moss > 0 and vnoise(x, y, z, 2.5, seed + 11) < moss:
                c = MOSS_LT if streak > 0.5 else MOSS
        return (c, False)

    part.paint(fn)


def stone_shade(part, seed, moss=0.35, cracks=0.0):
    """Weathered grave stone: blotchy value noise, light tops, moss creeping from ledges, a few dark cracks."""

    def fn(p, v):
        col, glow = v
        if glow or col not in STONE_COLS:
            return None
        x, y, z = p
        n = vnoise(x, y, z, 3.0, seed)
        c = STONE_1 if n < 0.32 else (STONE_LT if n > 0.72 else STONE)
        if cracks > 0 and vnoise(x * 3, y * 3, z, 2.0, seed + 5) < cracks:
            c = STONE_DK
        if _is_top(part, p):
            c = STONE_HI if n > 0.55 else STONE_LT
            if vnoise(x, y, z, 2.6, seed + 7) < moss:
                c = MOSS_LT if n > 0.5 else MOSS
        return (c, False)

    part.paint(fn)


def peat_mound(part, cx, cy, rx, ry, h, seed, moss=0.5):
    """Low earth mound (grave, reed bed) with olive moss on top."""
    part.ellipsoid((cx, cy, 0.0), (rx, ry, h), PEAT)

    def fn(p, v):
        col, glow = v
        if col not in (PEAT, PEAT_DK):
            return None
        x, y, z = p
        n = vnoise(x, y, z, 2.4, seed)
        if _is_top(part, p) and n < moss:
            return (MOSS_LT if n < moss * 0.35 else (MOSS if n < moss * 0.75 else MOSS_DK), False)
        return (PEAT_DK if n > 0.6 else PEAT, False)

    part.paint(fn)


def hang_strands(part, seed, chance=0.18, min_len=2, max_len=6, min_z=10, cols=WOOD_COLS):
    """Grey-olive moss hanging from the undersides of branches (swamp 'beards')."""
    adds = {}
    for (x, y, z), (col, glow) in list(part.vox.items()):
        if glow or col not in cols or z < min_z:
            continue
        if (x, y, z - 1) in part.vox:
            continue
        r = vnoise(x * 5.1, y * 5.1, z * 5.1, 1.0, seed)
        if r > chance:
            continue
        length = min_len + int(vnoise(x, y, z, 1.7, seed + 3) * (max_len - min_len + 1))
        for k in range(1, length + 1):
            q = (x, y, z - k)
            if q in part.vox:
                break
            adds[q] = (LICHEN_LT if k <= 1 else LICHEN, False)
    part.vox.update(adds)


def mushroom(part, x, y, z, cap_r, stem_h, seed):
    """Lime swamp mushroom (mockup): the cap top glows, with a few pale spots; the cap rim and underside stay dark."""
    part.box(x, x, y, y, z, z + stem_h - 1, STEM)
    part.ellipsoid((x + 0.5, y + 0.5, z + stem_h + 0.2), (cap_r, cap_r, max(1.1, cap_r * 0.6)), CAP)

    def fn(p, v):
        col, glow = v
        if col not in (CAP, CAP_DK, CAP_LT):
            return None
        px, py, pz = p
        if abs(px - x) > cap_r + 1 or abs(py - y) > cap_r + 1 or pz < z + stem_h - 1:
            return None
        if pz < z + stem_h:
            return (CAP_DK, False)
        if _is_top(part, p):
            if vnoise(px * 4.3, py * 4.3, pz, 1.0, seed) > 0.72:
                return (SPOT, True)
            return (CAP_LT, True)
        return (CAP, False)

    part.paint(fn)


def moss_drape(part, seed, depth=2, chance=0.4):
    """Lime moss over the tops of stone and creeping a few voxels down the faces below them (mockup ruins)."""
    adds = {}
    for (x, y, z), (col, glow) in part.vox.items():
        if glow or col not in STONE_COLS or not _is_top(part, (x, y, z)):
            continue
        n = vnoise(x, y, z, 2.6, seed)
        if n > chance:
            continue
        adds[(x, y, z)] = (MOSS_LT if n < chance * 0.4 else MOSS, False)
        reach = int(depth * (1.0 - n / chance) + 0.5)
        for k in range(1, reach + 1):
            q = (x, y, z - k)
            v = part.vox.get(q)
            if v is None or v[0] not in STONE_COLS:
                break
            if part.exposed(q, 0, 1) or part.exposed(q, 0, -1) or part.exposed(q, 1, 1) or part.exposed(q, 1, -1):
                adds[q] = (MOSS if k < reach else MOSS_DK, False)
    part.vox.update(adds)


def stone_block(part, x0, x1, y0, y1, z0, z1, seed):
    """One masonry block in its own shade (ruins read as stacked blocks from afar, not as a noisy wall)."""
    n = _hash_int(x0 * 31 + y0 * 17 + z0, seed)
    col = STONE_1 if n < 0.3 else (STONE_LT if n > 0.75 else STONE)
    part.box(x0, x1, y0, y1, z0, z1, col)


def shade_blocks(part, seed, moss_chance):
    """Lighter block tops, a dark joint at the bottom of every block face; keeps each block's own shade."""

    def fn(p, v):
        col, glow = v
        if glow or col not in STONE_COLS:
            return None
        x, y, z = p
        if _is_top(part, p):
            return (STONE_HI if vnoise(x, y, z, 2.0, seed) > 0.6 else STONE_LT, False)
        below = part.vox.get((x, y, z - 1))
        if below is not None and below[0] in STONE_COLS and below[0] != col and part.exposed(p):
            return (STONE_DK, False)
        return None

    part.paint(fn)
    moss_drape(part, seed + 1, depth=2, chance=moss_chance)


def rubble(part, spots, seed):
    """Loose fallen blocks at the foot of ruins: (x, y, size) in voxels, each slightly sunk and mossy on top."""
    for i, (x, y, size) in enumerate(spots):
        h = max(1, size - 1)
        stone_block(part, x, x + size - 1, y, y + size - 2, 0, h - 1, seed + i)


# --- obstacles ----------------------------------------------------------------------------------------------------
def build_dead_tree():
    """Crooked bare tree (~2.6 x 3.4 m): leaning twisted trunk, flared roots, a crown of bent branches with moss
    beards; replaces the oak. The crown is wide so the camera reads a dark spiky star from above."""
    m = VoxelModel("SwampDeadTree", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    # Trunk in three bends.
    p.capsule((0, 0, 0), (2, 1, 10), 3.6, 2.8, WOOD)
    p.capsule((2, 1, 10), (-1, 2, 18), 2.8, 2.2, WOOD)
    p.capsule((-1, 2, 18), (0, 1, 23), 2.2, 1.7, WOOD)
    # Roots.
    for dx, dy in ((8, 3), (-7, 4), (5, -6), (-6, -5), (1, 8)):
        p.capsule((0, 0, 2.5), (dx, dy, 0.3), 2.2, 1.0, WOOD)
    # Branches: (start, mid, end, r0, r1) - thick enough to read as a crown of bent limbs from above.
    branches = [
        ((-1, 2, 17), (-7, 1, 22), (-13, -2, 27), 1.7, 1.0),
        ((1, 1, 13), (8, -1, 18), (13, -4, 24), 1.6, 1.0),
        ((0, 1, 22), (3, 5, 28), (5, 10, 32), 1.5, 1.0),
        ((-1, 2, 20), (-5, 8, 25), (-9, 11, 27), 1.4, 0.9),
        ((1, 1, 21), (7, 4, 25), (11, 8, 29), 1.4, 0.9),
        ((0, 1, 22), (-2, -4, 27), (-3, -8, 30), 1.3, 0.9),
    ]
    for a, b, c, r0, r1 in branches:
        mid_r = (r0 + r1) * 0.5
        p.capsule(a, b, r0, mid_r, WOOD)
        p.capsule(b, c, mid_r, r1, WOOD)
    # Twigs off branch ends.
    for a, b in (((-13, -2, 27), (-16, -5, 30)), ((-13, -2, 27), (-16, 0, 29)), ((13, -4, 24), (16, -5, 27)),
                 ((13, -4, 24), (15, -1, 26)), ((5, 10, 32), (4, 13, 34)), ((5, 10, 32), (8, 12, 33)),
                 ((11, 8, 29), (14, 10, 31)), ((-9, 11, 27), (-11, 13, 29)), ((-3, -8, 30), (-5, -10, 32)),
                 ((-3, -8, 30), (0, -10, 31))):
        p.capsule(a, b, 0.8, 0.6, WOOD)
    # Hollow (dark knot) on the front of the trunk.
    p.ellipsoid((1.2, -2.4, 7.5), (1.5, 1.3, 2.0), WOOD_DK)
    p.ellipsoid((1.2, -3.4, 7.5), (1.1, 1.1, 1.5), carve=True)
    wood_shade(p, seed=3, moss=0.4)
    p.ellipsoid((1.2, -2.2, 7.5), (1.0, 0.6, 1.3), WOOD_DK)
    hang_strands(p, seed=9, chance=0.24, min_len=3, max_len=8, min_z=14)
    return m


def build_snag():
    """Tall broken dead trunk (~1.9 x 3.8 m) with a jagged top and bracket fungi; replaces the pine."""
    m = VoxelModel("SwampSnag", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    p.capsule((0, 0, 0), (2, 0, 32), 4.0, 2.8, WOOD)
    for dx, dy in ((7, 2), (-6, 3), (3, -6), (-5, -5), (1, 7)):
        p.capsule((0, 0, 2.0), (dx, dy, 0.3), 2.2, 1.0, WOOD)
    # Broken stubs and two long dead limbs.
    p.capsule((0, 0, 15), (-7, -1, 19), 1.5, 1.0, WOOD)
    p.capsule((1, 0, 21), (8, 2, 24), 1.4, 0.9, WOOD)
    p.capsule((2, 0, 26), (7, -5, 33), 1.3, 0.9, WOOD)
    p.capsule((-7, -1, 19), (-9, -4, 23), 1.0, 0.8, WOOD)
    # Jagged break: carve everything above a noisy line, then hollow the top so it reads from above.
    for (x, y, z) in list(p.vox):
        if z >= 26 and abs(x - 2) <= 4 and abs(y) <= 4 and z > 27 + vnoise(x * 3, y * 3, 0, 1.2, 4) * 7:
            p.vox.pop((x, y, z), None)
    p.capsule((2, 0, 24), (2, 0, 36), 1.6, 1.6, carve=True)
    wood_shade(p, seed=5, moss=0.25)
    for x in range(0, 5):
        for y in range(-2, 3):
            if (x, y, 23) in p.vox and (x, y, 24) not in p.vox:
                p.vox[(x, y, 23)] = (WOOD_DK, False)
    # Bracket fungi: half discs on the trunk.
    for cx, cy, cz, r in ((-3.5, -2.0, 8, 2.4), (3.8, -1.5, 12, 2.0), (-2.0, 3.0, 18, 1.8)):
        p.ellipsoid((cx, cy, cz), (r, r, 0.6), FUNGUS)
        p.ellipsoid((cx, cy, cz + 1.0), (r - 0.5, r - 0.5, 0.5), FUNGUS_LT)
    hang_strands(p, seed=21, chance=0.2, min_len=3, max_len=7, min_z=14)
    return m


def build_stump():
    """Hollow rotten stump (~1.5 x 0.9 m) with moss on the rim and lilac mushrooms at its foot."""
    m = VoxelModel("SwampStump", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    p.capsule((0, 0, 0), (0, 0, 6), 5.0, 4.4, WOOD)
    for dx, dy in ((7, 1), (-6, 3), (2, -7), (-3, -6)):
        p.capsule((0, 0, 2.0), (dx, dy, 0.3), 1.7, 0.8, WOOD)
    # Hollow top with a jagged rim.
    p.capsule((0, 0, 4), (0, 0, 9), 3.3, 3.3, carve=True)
    for (x, y, z) in list(p.vox):
        if z >= 5 and z > 5 + vnoise(x * 2.5, y * 2.5, 0, 1.3, 8) * 3.5:
            p.vox.pop((x, y, z), None)
    wood_shade(p, seed=13, moss=0.55)
    for x in range(-3, 4):
        for y in range(-3, 4):
            if x * x + y * y <= 9 and (x, y, 3) not in p.vox:
                p.vox[(x, y, 3)] = (PEAT_DK, False)
    mushroom(p, 5, -4, 0, 1.6, 2, seed=1)
    mushroom(p, 3, -6, 0, 1.1, 1, seed=2)
    mushroom(p, -6, -2, 1, 1.3, 2, seed=3)
    return m


def build_crypt():
    """Stone sarcophagus on a plinth with an arched headstone (~1.9 x 1.3 x 1.5 m); replaces the large boulder.
    The lid with a relief cross is the part the camera sees."""
    m = VoxelModel("SwampCrypt", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    p.box(-10, 9, -7, 6, 0, 1, STONE)          # plinth
    p.box(-9, 8, -5, 4, 2, 6, STONE)            # chest
    p.box(-10, 9, -6, 5, 7, 7, STONE)           # lid, overhangs the chest
    p.box(-8, 7, -5, 4, 8, 8, STONE)            # raised lid top
    # Relief cross on the lid (lighter, one voxel proud).
    p.box(-6, 5, -1, 0, 9, 9, STONE_HI)
    p.box(-3, -2, -4, 3, 9, 9, STONE_HI)
    # Arched headstone behind the head end.
    p.box(-6, 5, 6, 7, 2, 12, STONE)
    p.ellipsoid((-0.5, 6.5, 12.0), (6.0, 1.0, 3.5), STONE)
    p.box(-1, 0, 5, 5, 8, 13, STONE_DK)         # carved cross on its face
    p.box(-3, 2, 5, 5, 11, 11, STONE_DK)
    # Broken corner of the plinth.
    p.box(7, 9, -7, -5, 0, 1, carve=True)
    p.ellipsoid((9, -7, 0), (2.5, 2.0, 1.6), STONE_1)
    stone_shade(p, seed=17, moss=0.4, cracks=0.08)
    # Keep the relief and the carved cross readable after shading.
    p.box(-6, 5, -1, 0, 9, 9, STONE_HI)
    p.box(-3, -2, -4, 3, 9, 9, STONE_HI)
    p.box(-1, 0, 5, 5, 8, 13, STONE_DK)
    p.box(-3, 2, 5, 5, 11, 11, STONE_DK)
    return m


def build_grave():
    """Leaning rounded headstone over a mossy grave mound (~1.0 x 1.4 x 1.0 m); replaces the small boulder."""
    m = VoxelModel("SwampGrave", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    peat_mound(p, 0.0, -2.5, 4.2, 6.5, 2.0, seed=31, moss=0.3)
    # Headstone leaning back: every 3 voxels up, one voxel further back; thick so its top reads from above.
    for z in range(0, 12):
        off = z // 3
        p.box(-5, 4, 4 + off, 6 + off, z, z, STONE)
    p.ellipsoid((-0.5, 9.0, 12.0), (5.0, 1.6, 2.6), STONE)
    stone_shade(p, seed=37, moss=0.4, cracks=0.06)
    # Carved cross on the front face.
    for z in range(4, 11):
        off = z // 3
        p.vox[(-1, 4 + off, z)] = (STONE_DK, False)
        p.vox[(0, 4 + off, z)] = (STONE_DK, False)
    for x in (-2, 1):
        p.vox[(x, 7, 9)] = (STONE_DK, False)
    return m


def build_reeds():
    """Reed bed (~1.5 x 1.3 x 1.3 m): peat mound, a dense clump of stems and leaves, brown cattails on top;
    replaces the bush."""
    m = VoxelModel("SwampReeds", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    peat_mound(p, 0.0, 0.0, 7.0, 6.0, 1.8, seed=41, moss=0.35)
    # Blades: thin straight stems fanning out from the bed; every fourth one carries a fat cattail head.
    for i in range(34):
        a = i * 2.39996 + vnoise(i * 7.3, 0, 0, 1.0, 43)
        r = math.sqrt((i + 0.5) / 34.0) * 5.5
        x, y = math.cos(a) * r, math.sin(a) * r * 0.85
        h = 8 + int(vnoise(i * 5.7, 2, 0, 1.0, 45) * 9)
        lean = 0.35 + vnoise(i * 1.3, 3, 0, 1.0, 46) * 0.25
        col = (REED_DK, REED, REED_LT)[i % 3]
        top = (x * (1 + lean), y * (1 + lean), 1.0 + h)
        p.capsule((x, y, 1.0), top, 0.55, 0.5, col)
        if i % 4 == 0:
            cx, cy = int(math.floor(top[0])), int(math.floor(top[1]))
            cz = int(top[2])
            p.box(cx, cx + 1, cy, cy + 1, cz - 1, cz + 2, CATTAIL)
            p.box(cx, cx + 1, cy, cy + 1, cz - 1, cz - 1, CATTAIL_DK)
            p.vox[(cx, cy, cz + 3)] = (REED_LT, False)
    # Lighter blade tips so the clump reads as spiky from above.

    def tips(pt, v):
        col, glow = v
        if col in (REED_DK, REED) and _is_top(p, pt) and pt[2] > 8:
            return (REED_LT, False)
        return None

    p.paint(tips)
    return m


def build_fence():
    """Broken wooden graveyard fence (~2.3 x 0.6 x 1.1 m): three posts, one leaning, a sagging and a broken rail;
    replaces the fallen log."""
    m = VoxelModel("SwampFence", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    # Posts with pointed tops.
    for px_, lean in ((-11, 0), (0, 0), (10, 3)):
        for z in range(0, 10):
            off = (z * lean) // 10
            p.box(px_ + off, px_ + off + 1, 0, 1, z, z, WOOD)
        tip = px_ + lean
        p.box(tip, tip + 1, 0, 1, 10, 10, WOOD_LT)
    # Upper rail between the first two posts, lower rail sagging, the right rail broken and lying on the ground.
    p.box(-10, -1, 0, 0, 7, 7, WOOD)
    for x in range(-10, 0):
        sag = 1 if -7 <= x <= -4 else 0
        p.vox[(x, 1, 3 - sag)] = (WOOD, False)
    p.capsule((1.5, 0.5, 7.5), (5.0, -0.5, 4.5), 0.6, 0.6, WOOD)
    p.capsule((4.0, -2.0, 0.5), (10.0, -3.0, 0.5), 0.6, 0.6, WOOD)
    p.capsule((1.5, 1.0, 3.5), (9.5, 1.0, 3.5), 0.6, 0.6, WOOD)
    # Weeds at the foot of the posts.
    peat_mound(p, -11.0, 0.5, 2.5, 2.2, 1.2, seed=51, moss=0.8)
    peat_mound(p, 10.0, 0.5, 2.5, 2.2, 1.2, seed=52, moss=0.8)
    wood_shade(p, seed=53, moss=0.35)
    return m


def build_bridge():
    """Plank bridge over a poison canal (3.0 m wide, 4.0 m long), after the author's mockup: planks across the walking
    direction with gaps the poison glows through, two stringers under them, rails with posts on both sides over the
    canal span, grey moss hanging from the rails. Walked along y; the canal span is y = -15..14 (3 m, the canal width),
    the deck runs 0.5 m onto each bank. The deck top is z = 0 (0.1 m): the prefab sinks it to just above the floor.
    Must match CanalSettings.Width / BridgeWidth (3 / 3) and the rail colliders of SwampArenaPropsBuilder."""
    m = VoxelModel("SwampBridge", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    # Stringers under the deck, full length.
    for x0 in (-12, 10):
        p.box(x0, x0 + 1, -20, 19, -2, -1, PLANK_DK)
    # Posts at both canal edges and in the middle, on both sides; a rail along the top and a lower one inside.
    for x0 in (-15, 13):
        inner = x0 + 1 if x0 < 0 else x0
        for y0 in (-15, -1, 13):
            p.box(x0, x0 + 1, y0, y0 + 1, -2, 8, PLANK_1)
        p.box(x0, x0 + 1, -15, 14, 7, 7, PLANK)
        p.box(inner, inner, -15, 14, 4, 4, PLANK_1)
    # The lower rail on the right is broken in its far half.
    p.box(13, 13, 5, 9, 4, 4, carve=True)

    def rails(pt, v):
        col, glow = v
        if col not in (PLANK_1, PLANK) or pt[2] < 1:
            return None
        if _is_top(p, pt):
            return ((MOSS if vnoise(*pt, 2.0, 105) < 0.3 else PLANK_LT), False)
        return ((PLANK_1 if vnoise(pt[0] * 2.0, pt[1] * 2.0, pt[2] * 0.4, 2.5, 106) < 0.4 else PLANK), False)

    p.paint(rails)
    # Planks across the walking direction, 3 voxels deep, each its own shade and length; over the canal span some are
    # followed by a 1-voxel gap the poison glows through. Moss creeps onto the ends that lie on the banks.
    y = -20
    k = 0
    while y <= 19:
        over_canal = -15 <= y <= 12
        x_lo = -15 + (1 if _hash_int(k, 3) < 0.3 else 0)
        x_hi = 14 - (1 if _hash_int(k, 5) < 0.3 else 0)
        shade = _hash_int(k, 7)
        col = PLANK_1 if shade < 0.25 else (PLANK_LT if shade > 0.7 else PLANK)
        y1 = min(19, y + 2)
        p.box(x_lo, x_hi, y, y1, 0, 0, col)
        p.box(x_lo, x_hi, y1, y1, 0, 0, PLANK_1 if col != PLANK_1 else PLANK_DK)   # the shaded edge of the plank
        if not over_canal:
            for x in range(x_lo, x_hi + 1):
                for yy in range(y, y1 + 1):
                    if vnoise(x, yy, 0, 2.2, 107) < 0.3:
                        p.vox[(x, yy, 0)] = (MOSS if vnoise(x, yy, 1, 1.5, 109) < 0.5 else MOSS_DK, False)
        gap = 1 if over_canal and _hash_int(k, 11) < 0.45 else 0
        y = y1 + 1 + gap
        k += 1
    # Grey moss hanging from the rails.
    hang_strands(p, seed=103, chance=0.22, min_len=1, max_len=3, min_z=4, cols=(PLANK_1, PLANK, PLANK_LT))
    return m


def _hash_int(k, seed):
    return vnoise(k * 7.31, seed * 3.17, 0.5, 1.0, seed)


# --- lights -------------------------------------------------------------------------------------------------------
def build_candles():
    """Candles on a sunken grave slab (~0.9 x 0.7 m): a warm low light; replaces the stone lantern."""
    m = VoxelModel("SwampCandles", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    p.box(-5, 4, -4, 3, 0, 1, STONE)
    p.box(-4, 3, 3, 4, 2, 6, STONE)              # small headstone at the back
    stone_shade(p, seed=61, moss=0.35, cracks=0.05)
    candles = ((-3, -2, 4), (-1, 0, 6), (1, -2, 3), (2, 1, 5), (-3, 1, 2), (0, -3, 2))
    for cx, cy, h in candles:
        p.box(cx, cx, cy, cy, 2, 1 + h, WAX)
        p.vox[(cx, cy, 1 + h)] = (WAX_LT, False)
        # Melted wax pool around the base.
        for dx, dy in ((1, 0), (0, 1), (-1, 0), (0, -1)):
            q = (cx + dx, cy + dy, 2)
            if q not in p.vox:
                p.vox[q] = (WAX, False)
        p.vox[(cx, cy, 2 + h)] = (FLAME, True)
        p.vox[(cx, cy, 3 + h)] = (FLAME_LT, True)
    return m


def build_lantern():
    """Iron lantern hanging from a crooked wooden pole (~1.0 x 2.4 m); replaces the brazier."""
    m = VoxelModel("SwampLantern", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    p.capsule((0, 0, 0), (-1, 0, 12), 1.4, 1.1, WOOD)
    p.capsule((-1, 0, 12), (0, 1, 23), 1.1, 0.9, WOOD)
    p.capsule((0, 1, 21), (6, 0, 23), 0.7, 0.6, WOOD)     # arm
    for dx, dy in ((3, 1), (-3, 2), (1, -3)):
        p.capsule((0, 0, 1.5), (dx, dy, 0.3), 1.2, 0.7, WOOD)
    peat_mound(p, 0.0, 0.0, 3.5, 3.5, 1.2, seed=71, moss=0.7)
    wood_shade(p, seed=73, moss=0.3)
    # Chain and lantern.
    p.box(6, 6, 0, 0, 19, 21, IRON)
    p.box(4, 8, -2, 2, 18, 18, IRON_DK)                  # cap
    p.box(5, 7, -1, 1, 19, 19, IRON)
    p.box(4, 8, -2, 2, 12, 17, GLASS, glow=True)
    p.box(5, 7, -1, 1, 13, 16, GLASS_HI, glow=True)
    for cx in (4, 8):
        for cy in (-2, 2):
            p.box(cx, cx, cy, cy, 12, 17, IRON)
    p.box(4, 8, -2, 2, 11, 11, IRON_DK)                  # base
    hang_strands(p, seed=77, chance=0.25, min_len=2, max_len=4, min_z=18)
    return m


# --- small props (instanced, many) ---------------------------------------------------------------------------------
def build_bones():
    """Skull and scattered bones (~0.6 x 0.45 m); replaces the mossy ruin."""
    m = VoxelModel("SwampBones", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    # Skull looking at the camera.
    p.ellipsoid((0.0, 0.0, 1.8), (1.8, 2.0, 1.7), BONE)
    p.box(-1, 0, -2, -2, 0, 1, BONE)                     # jaw
    p.box(-1, -1, -2, -2, 2, 2, PEAT_DK)                # eye sockets
    p.box(0, 0, -2, -2, 2, 2, PEAT_DK)
    p.vox[(-1, -2, 2)] = (PEAT_DK, False)
    p.vox[(0, -2, 2)] = (PEAT_DK, False)
    # Long bones with knobby ends.
    for a, b in (((2.5, -1.0, 0.5), (5.5, 1.5, 0.5)), ((-2.5, 1.5, 0.5), (-5.0, -1.0, 0.5)),
                 ((1.0, 2.5, 0.5), (3.5, 3.5, 0.5))):
        p.capsule(a, b, 0.55, 0.55, BONE)
        p.ellipsoid(a, (0.9, 0.9, 0.7), BONE_HI)
        p.ellipsoid(b, (0.9, 0.9, 0.7), BONE_HI)

    def fn(pt, v):
        col, glow = v
        if col != BONE:
            return None
        if _is_top(p, pt):
            return (BONE_HI, False)
        if pt[2] == 0:
            return (BONE_DK, False)
        return None

    p.paint(fn)
    return m


def build_mushrooms():
    """Cluster of glowing lime swamp mushrooms with pale spots (~0.8 x 0.6 m), after the mockup: three on tall stems,
    apart so each cap reads on its own, and a small one."""
    m = VoxelModel("SwampMushrooms", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    p.ellipsoid((0.0, 0.0, 0.0), (4.0, 3.0, 0.9), MOSS)
    mushroom(p, -2, 0, 0, 2.3, 4, seed=81)
    mushroom(p, 3, -1, 0, 1.7, 3, seed=82)
    mushroom(p, 1, 3, 0, 1.3, 2, seed=83)
    mushroom(p, -4, -3, 0, 0.9, 1, seed=84)
    return m


def build_cross():
    """Small leaning wooden grave cross on a low mound (~0.5 x 0.5 x 0.6 m); replaces the wild flower."""
    m = VoxelModel("SwampCross", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    peat_mound(p, 0.0, -1.0, 2.6, 3.2, 1.0, seed=91, moss=0.3)
    for z in range(0, 6):
        off = z // 3
        p.vox[(0, 1 + off, z)] = (WOOD, False)
    p.box(-2, 2, 2, 2, 4, 4, WOOD)
    p.vox[(0, 2, 5)] = (WOOD_LT, False)
    wood_shade(p, seed=93, moss=0.0)
    return m


# --- ruins and trees of the mockup (obstacles) ----------------------------------------------------------------------
def _pillar_shaft(p, z0, z1, seed, half=3):
    """Square shaft of stacked blocks, 0.7 m wide, each course 4 voxels high and nudged a voxel off true."""
    z = z0
    k = 0
    while z <= z1:
        n = _hash_int(k, seed)
        ox = -1 if n < 0.2 else (1 if n > 0.85 else 0)
        oy = -1 if 0.4 < n < 0.55 else 0
        top = min(z1, z + 3)
        stone_block(p, -half + ox, half + ox, -half + oy, half + oy, z, top, seed + k)
        z = top + 1
        k += 1


def build_pillar():
    """Ruined column (~1.1 x 1.1 x 2.9 m), after the mockup: stepped plinth, a shaft of stacked blocks, a heavy capital
    with a broken corner, lime moss over the capital and hanging from it, fallen blocks at the foot."""
    m = VoxelModel("SwampPillar", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    stone_block(p, -5, 5, -5, 5, 0, 2, 241)
    stone_block(p, -4, 4, -4, 4, 3, 4, 242)
    _pillar_shaft(p, 5, 22, 243)
    stone_block(p, -4, 4, -4, 4, 23, 24, 244)
    stone_block(p, -5, 5, -5, 5, 25, 27, 245)
    p.box(2, 5, 1, 5, 25, 27, carve=True)          # broken corner of the capital
    p.box(3, 5, 3, 5, 23, 24, carve=True)
    rubble(p, ((7, 2, 3), (6, -6, 2), (-8, -4, 3), (2, 7, 2)), 246)
    shade_blocks(p, 247, moss_chance=0.38)
    hang_strands(p, seed=248, chance=0.26, min_len=2, max_len=7, min_z=20, cols=STONE_COLS + MOSS_COLS)
    return m


def build_pillar_broken():
    """Broken column stump (~1.6 x 1.3 x 1.5 m): plinth, a short shaft with a jagged top, its fallen top section lying
    beside it, rubble and moss."""
    m = VoxelModel("SwampPillarBroken", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    stone_block(p, -5, 5, -5, 5, 0, 2, 251)
    _pillar_shaft(p, 3, 14, 252)
    for (x, y, z) in list(p.vox):
        if z >= 9 and z > 9 + vnoise(x * 1.7, y * 1.7, 0, 1.0, 253) * 6:
            p.vox.pop((x, y, z), None)
    # The fallen section, lying along +x on the ground beside the plinth.
    for i, x0 in enumerate((6, 10, 14)):
        stone_block(p, x0, x0 + 3, -3 + (i % 2), 3 + (i % 2), 0, 5, 254 + i)
    stone_block(p, 18, 20, -4, 4, 0, 6, 258)           # a piece of the capital
    rubble(p, ((-8, 3, 3), (-6, -7, 2), (3, 7, 2)), 259)
    shade_blocks(p, 260, moss_chance=0.4)
    return m


def build_ruin_wall():
    """Broken wall of grave stone (~3.4 x 0.9 x 2.0 m), after the mockup: courses of bricks with recessed mortar joints
    (they catch the light, so the brickwork reads from the game camera), a jagged top that steps down in whole bricks,
    a taller pier at one end, lime moss on the top and fallen bricks at its foot. Long along x."""
    m = VoxelModel("SwampRuinWall", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    stone_block(p, -17, 16, -4, 3, 0, 1, 261)           # footing
    # Courses 3 voxels high: a mortar row, then 2 rows of brick; bricks 6 long with a mortar column at their end.
    # The mortar sits a voxel inside the faces.
    courses = 6
    for course in range(courses):
        z0 = 2 + course * 3
        stagger = 0 if course % 2 == 0 else 3
        b = 0
        x = -16 - stagger
        while x <= 10:
            xs, xe = max(-16, x), min(10, x + 5)
            if xs <= xe:
                skyline = 2 + int(vnoise(b * 0.6 + stagger * 0.13, 0, 0, 1.0, 262) * 4.6)
                if x < -10:
                    skyline += 1
                if course < skyline:
                    p.box(xs, xe, -2, 1, z0, z0 + 2, STONE_DK)                       # mortar core
                    stone_block(p, xs, xe - 1 if xe < 10 else xe, -3, 2, z0 + 1, z0 + 2, 263 + course * 13 + b)
            x += 6
            b += 1
    # Pier at the +x end: taller, a voxel wider than the wall, blocks with joints, a cap.
    for k, z0 in enumerate(range(2, 20, 4)):
        p.box(11, 16, -3, 2, z0, z0, STONE_DK)
        stone_block(p, 11, 16, -4, 3, z0 + 1, z0 + 3, 290 + k)
    stone_block(p, 10, 17, -5, 4, 22, 23, 296)
    # Fallen bricks on both sides.
    rubble(p, ((-12, -8, 3), (-4, -7, 2), (3, 6, 3), (-9, 6, 2), (6, -7, 2)), 297)
    shade_blocks(p, 300, moss_chance=0.38)
    hang_strands(p, seed=301, chance=0.22, min_len=1, max_len=4, min_z=12, cols=STONE_COLS + MOSS_COLS)
    return m


def build_moss_tree():
    """Swamp tree with a dark leafy crown (~3.2 x 3.0 x 3.6 m), after the mockup: a crooked trunk, the crown in blocky
    lobes with lighter tops, long lime moss hanging from its underside. From above it reads as a dark green cushion
    with lime fringes."""
    m = VoxelModel("SwampMossTree", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    p.capsule((0, 0, 0), (1, -1, 11), 3.2, 2.5, WOOD)
    p.capsule((1, -1, 11), (-1, 1, 19), 2.5, 2.0, WOOD)
    for dx, dy in ((7, 2), (-6, 4), (4, -6), (-5, -5)):
        p.capsule((0, 0, 2.0), (dx, dy, 0.3), 2.0, 0.9, WOOD)
    for end in ((-8, -2, 23), (8, 3, 22), (1, -7, 22), (-2, 7, 24)):
        p.capsule((-1, 1, 18), end, 1.5, 1.0, WOOD)
    wood_shade(p, seed=311, moss=0.2)
    lobes = (
        ((0, 0, 27), (10.5, 10.0, 5.5)), ((-8, -3, 24), (6.5, 6.0, 4.0)), ((8, 3, 24), (6.5, 6.5, 4.2)),
        ((2, -8, 23.5), (6.0, 5.0, 3.6)), ((-3, 8, 25), (6.5, 5.5, 4.0)), ((1, 1, 31.5), (6.5, 6.0, 3.0)),
    )
    for c, r in lobes:
        p.ellipsoid(c, r, LEAF)
    # A flat crown top: the tip of a voxel ellipsoid is a small plus-shaped plateau that reads as a symbol from above.
    p.box(-20, 20, -20, 20, 33, 40, carve=True)

    def leaves(pt, v):
        col, glow = v
        if col not in LEAF_COLS:
            return None
        x, y, z = pt
        # Chunky 2-voxel cells: the crown reads as blocks, not as per-voxel noise.
        n = vnoise(x // 2 * 2.0, y // 2 * 2.0, z // 2 * 2.0, 4.0, 313)
        if _is_top(p, pt):
            # Rotated noise for the top: on the axis-aligned lattice the darker cells lined up into a plus sign.
            nt = vnoise(x * 0.87 - y * 0.5 + 0.3, x * 0.5 + y * 0.87 + 0.6, 0, 4.5, 318)
            return (LEAF_LT if nt > 0.4 else LEAF, False)
        if (x, y, z - 1) not in p.vox:
            return (LEAF_DK, False)
        # Lime moss dripping down the crown's sides in short vertical streaks.
        if p.exposed(pt) and vnoise(x * 1.3, y * 1.3, 0, 1.0, 315) < 0.2 and vnoise(x, y, z * 0.5, 2.0, 316) < 0.6:
            return (LICHEN_LT if z % 3 else LICHEN, False)
        return (LEAF_1 if n < 0.5 else LEAF, False)

    p.paint(leaves)
    hang_strands(p, seed=317, chance=0.4, min_len=4, max_len=12, min_z=18, cols=LEAF_COLS + (LICHEN, LICHEN_LT))
    return m


# --- green fire (light) -------------------------------------------------------------------------------------------
def build_brazier():
    """Stone brazier with green fire (~0.9 x 0.9 x 1.8 m), after the mockup: a stepped pedestal, a bowl with a glowing
    coal bed and separate flame tongues of glowing green voxels, wide and deep green at the base, pale and thin at the
    tips, the tallest in the middle."""
    m = VoxelModel("SwampBrazier", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    stone_block(p, -4, 4, -4, 4, 0, 1, 321)
    stone_block(p, -3, 3, -3, 3, 2, 3, 322)
    stone_block(p, -2, 2, -2, 2, 4, 8, 323)
    stone_block(p, -3, 3, -3, 3, 9, 9, 324)
    stone_block(p, -4, 4, -4, 4, 10, 12, 325)
    p.box(-3, 3, -3, 3, 11, 12, carve=True)
    shade_blocks(p, 326, moss_chance=0.3)
    p.box(-3, 3, -3, 3, 11, 11, GFIRE_DK, glow=True)        # coal bed
    # Tongues: (x, y, height, lean x, lean y); 2 voxels wide in their lower half, 1 above.
    tongues = ((-1, -1, 9, 0, 0), (1, 0, 7, 1, 0), (-2, 1, 6, -1, 1), (0, 2, 5, 0, 1), (2, -2, 4, 1, -1),
               (-3, -2, 3, -1, 0), (2, 2, 4, 1, 1))
    for x, y, h, lx, ly in tongues:
        for k in range(h):
            z = 12 + k
            t = k / max(1, h - 1)
            col = GFIRE if t < 0.45 else GFIRE_LT
            if h >= 7 and 0.2 < t < 0.6:
                col = GFIRE_CORE
            ox, oy = int(round(lx * t * 1.5)), int(round(ly * t * 1.5))
            w = 1 if t < 0.5 else 0
            p.box(x + ox, x + ox + w, y + oy, y + oy + w, z, z, col, glow=True)
    for x, y, z in ((1, -2, 23), (-3, 1, 20), (2, 2, 19)):
        p.vox[(x, y, z)] = (GFIRE_LT, True)
    return m


# --- small props of the mockup --------------------------------------------------------------------------------------
def build_rubble():
    """Fallen masonry (~0.9 x 0.7 m): three blocks, one tipped, moss on top."""
    m = VoxelModel("SwampRubble", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    stone_block(p, -4, 0, -2, 2, 0, 3, 331)
    stone_block(p, 1, 4, -3, 0, 0, 2, 332)
    stone_block(p, -1, 2, 2, 4, 0, 1, 333)
    stone_block(p, -2, -1, -1, 1, 4, 4, 334)
    shade_blocks(p, 335, moss_chance=0.35)
    return m


def build_roots():
    """Dead roots and branches lying on the ground (~1.5 x 1.0 m), after the mockup: a forked limb and loose twigs."""
    m = VoxelModel("SwampRoots", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    p.capsule((-7, -2, 0.6), (0, 0, 1.0), 1.1, 0.9, WOOD)
    p.capsule((0, 0, 1.0), (7, 3, 0.6), 0.9, 0.6, WOOD)
    p.capsule((0, 0, 1.0), (4, -4, 0.5), 0.8, 0.5, WOOD)
    p.capsule((-3, -1, 0.8), (-5, 4, 0.5), 0.7, 0.5, WOOD)
    p.capsule((3, 4, 0.5), (6, 6, 0.5), 0.6, 0.5, WOOD)
    wood_shade(p, seed=341, moss=0.3)
    return m


def build_models(only=None):
    builders = {
        "SwampDeadTree": build_dead_tree,
        "SwampSnag": build_snag,
        "SwampStump": build_stump,
        "SwampCrypt": build_crypt,
        "SwampGrave": build_grave,
        "SwampReeds": build_reeds,
        "SwampFence": build_fence,
        "SwampBridge": build_bridge,
        "SwampCandles": build_candles,
        "SwampLantern": build_lantern,
        "SwampBones": build_bones,
        "SwampMushrooms": build_mushrooms,
        "SwampCross": build_cross,
        "SwampPillar": build_pillar,
        "SwampPillarBroken": build_pillar_broken,
        "SwampRuinWall": build_ruin_wall,
        "SwampMossTree": build_moss_tree,
        "SwampBrazier": build_brazier,
        "SwampRubble": build_rubble,
        "SwampRoots": build_roots,
    }
    return {name: fn() for name, fn in builders.items() if only is None or name in only}

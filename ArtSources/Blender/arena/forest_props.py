"""Sprint 22.3g2: arena props of the Night Forest (map 1), one model per ArenaConfig slot, after the author's Gemini
mockup (Docs/Handoff/img/22/forest_mockup.jpg) and answers (14.12.2026).

Run after voxel_boss_builder.py in the same namespace (see tools/forest_props_preview.py):

    models = ns["build_models"]()          # {"ForestTree": VoxelModel, ...}

Palette: tall red-brown trunks with vertical grooves and crowns of separate flat "cushions" in dark olive green; ruins of
the Golem's own grey stone (the Golem reads as risen from them), olive moss on their tops; warm fire in stone braziers;
rune stelae with the Golem's cyan glow; yellow glowing mushrooms, red amanitas and blue crystals as small props. Red is
danger only: the amanita cap is a muted crimson. All models share one palette (one material pair in Unity). The game
camera looks down at ~59 degrees, so every model is designed by its top: wide readable tops (cushions, capitals, bowls).

Slots:
    obstacles   ForestTree, ForestTreeSmall, ForestStump, ForestLog (grove) and ForestPillar, ForestArch,
                ForestRuinWall, ForestRubble, ForestStele (ruins)
    lights      ForestBrazier (warm fire)
    small props ForestGlowMushrooms, ForestAmanita, ForestCrystals, ForestStones
"""

import math
import random

PALETTE = [
    "#2f1c15", "#44291e", "#5c3727", "#744632", "#8d5a3f",   # 0-4   bark, red-brown, dark -> light
    "#383c46", "#4c525c", "#626872", "#8a9098", "#b0b4b8",   # 5-9   ruin stone: the Golem's stone
    "#3b4925", "#50602e", "#69793a",                         # 10-12 moss, olive like the floor moss
    "#1c241a", "#29331f", "#36432a", "#4a5534", "#5c663e",   # 13-17 leaves, dark olive: underside -> lit top
    "#20301b", "#30452a",                                    # 18-19 hanging strands
    "#170f0c",                                               # 20    hollow, deep shade
    "#987414", "#c9a020", "#e8c63a", "#fff2b0",              # 21-24 yellow mushroom: rim, cap, crown, spots (glow)
    "#e4dac0", "#b9ad8e",                                    # 25-26 mushroom stem, its shade
    "#5e1520", "#8f2532", "#b03844", "#eadcd2",              # 27-30 amanita: rim, cap, crown, spots
    "#1c5592", "#3486cc", "#7cc3f0", "#d6f2ff",              # 31-34 crystals (glow)
    "#5b2611", "#c4541d", "#ee8f35", "#ffc35a", "#fff0c4",   # 35-39 coals, ember, flame, flame light, core (glow)
    "#127684", "#1cc8dc", "#8ff5f6",                         # 40-42 runes: the Golem's cyan (glow)
    "#2a2e37",                                               # 43    deep joint, carved shade
    "#6e6150", "#8a7b65",                                    # 44-45 cut wood face (stump top, log end)
]

BARK_DK, BARK_1, BARK, BARK_LT, BARK_HI = range(0, 5)
STONE_DK, STONE_1, STONE, STONE_LT, STONE_HI = range(5, 10)
MOSS_DK, MOSS, MOSS_LT = range(10, 13)
LEAF_DK, LEAF_1, LEAF, LEAF_LT, LEAF_HI = range(13, 18)
VINE, VINE_LT = 18, 19
HOLLOW = 20
MUSH_RIM, MUSH_CAP, MUSH_CROWN, MUSH_SPOT = range(21, 25)
STEM, STEM_DK = 25, 26
AMA_RIM, AMA_CAP, AMA_CROWN, AMA_SPOT = range(27, 31)
CRYS_DK, CRYS, CRYS_LT, CRYS_HI = range(31, 35)
COAL, EMBER, FLAME, FLAME_LT, FLAME_CORE = range(35, 40)
RUNE_DK, RUNE, RUNE_HI = range(40, 43)
JOINT = 43
CUT, CUT_LT = 44, 45

BARK_COLS = (BARK_DK, BARK_1, BARK, BARK_LT, BARK_HI)
STONE_COLS = (STONE_DK, STONE_1, STONE, STONE_LT, STONE_HI)
MOSS_COLS = (MOSS_DK, MOSS, MOSS_LT)
LEAF_COLS = (LEAF_DK, LEAF_1, LEAF, LEAF_LT, LEAF_HI)


def _is_top(part, p):
    x, y, z = p
    return (x, y, z + 1) not in part.vox


def _hash_int(k, seed):
    return vnoise(k * 7.31, seed * 3.17, 0.5, 1.0, seed)


# --- shading ------------------------------------------------------------------------------------------------------
def bark_shade(part, seed, moss=0.0, along=2):
    """Bark in long plank-like strips with dark grooves between them (noise stretched along the trunk axis `along`:
    0 = x for a lying log, 2 = z for a standing trunk), lighter tops, optional olive moss on top faces."""

    def fn(p, v):
        col, glow = v
        if glow or col not in BARK_COLS:
            return None
        x, y, z = p
        s = [x * 2.4, y * 2.4, z * 2.4]
        s[along] *= 0.12
        streak = vnoise(s[0], s[1], s[2], 3.0, seed)
        c = BARK_DK if streak < 0.24 else (BARK_1 if streak < 0.44 else (BARK_LT if streak > 0.74 else BARK))
        if _is_top(part, p):
            c = BARK_HI if streak > 0.55 else BARK_LT
            if moss > 0 and vnoise(x, y, z, 2.5, seed + 11) < moss:
                c = MOSS_LT if streak > 0.5 else MOSS
        return (c, False)

    part.paint(fn)


def moss_drape(part, seed, depth=2, chance=0.4):
    """Olive moss over the tops of stone, creeping a few voxels down the faces below them."""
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
            return (STONE_HI if vnoise(x, y, z, 2.0, seed) > 0.72 else STONE_LT, False)
        below = part.vox.get((x, y, z - 1))
        if below is not None and below[0] in STONE_COLS and below[0] != col and part.exposed(p):
            return (STONE_DK, False)
        return None

    part.paint(fn)
    moss_drape(part, seed + 1, depth=2, chance=moss_chance)


def _pillar_shaft(p, z0, z1, seed, half=3, course=4):
    """Square shaft of stacked blocks, each course `course` voxels high and nudged a voxel off true."""
    z = z0
    k = 0
    while z <= z1:
        n = _hash_int(k, seed)
        ox = -1 if n < 0.2 else (1 if n > 0.85 else 0)
        oy = -1 if 0.4 < n < 0.55 else 0
        top = min(z1, z + course - 1)
        stone_block(p, -half + ox, half + ox, -half + oy, half + oy, z, top, seed + k)
        z = top + 1
        k += 1


def cushion(part, cx, cy, z0, a, b, h, top=(3, 1), bottom=(2, 1)):
    """A flat 'pillow' of leaves (the mockup crown): a rounded-square slab of h layers. Its top layers step in by `top`
    voxels (from the top layer down) and its bottom layers by `bottom` (from the bottom up), so the edge reads as
    terraces from the game camera."""
    for k in range(h):
        inset = 0
        if k < len(bottom):
            inset = bottom[k]
        if h - 1 - k < len(top):
            inset = max(inset, top[h - 1 - k])
        ra, rb = a - inset, b - inset
        if ra <= 0.5 or rb <= 0.5:
            continue
        for x in range(math.floor(cx - ra) - 1, math.ceil(cx + ra) + 1):
            for y in range(math.floor(cy - rb) - 1, math.ceil(cy + rb) + 1):
                dx = (x + 0.5 - cx) / ra
                dy = (y + 0.5 - cy) / rb
                if dx ** 4 + dy ** 4 <= 1.0:
                    part.vox[(x, y, z0 + k)] = (LEAF, False)


def leaf_shade(part, seed):
    """Cushion tops in a blocky mosaic of three greens (2-voxel cells mixed with slow blotches, never a lattice), the
    sides a shade darker, the undersides darkest."""

    def fn(p, v):
        col, glow = v
        if col not in LEAF_COLS:
            return None
        x, y, z = p
        if _is_top(part, p):
            cell = _hash_int((x // 2) * 92821 + (y // 2) * 68917 + z * 31, seed)
            blot = vnoise(x * 0.87 - y * 0.5 + 0.3, x * 0.5 + y * 0.87 + 0.6, z * 0.5, 4.0, seed + 1)
            t = 0.55 * cell + 0.45 * blot
            return (LEAF_HI if t > 0.62 else (LEAF_LT if t > 0.36 else LEAF), False)
        if (x, y, z - 1) not in part.vox:
            return (LEAF_DK, False)
        n = vnoise(x // 2 * 2.0, y // 2 * 2.0, z // 2 * 2.0, 4.0, seed + 3)
        # The layer just under the top rim catches light like the top.
        if (x, y, z + 2) not in part.vox and n > 0.5:
            return (LEAF, False)
        return (LEAF_1 if n < 0.55 else LEAF, False)

    part.paint(fn)


def hang_strands(part, seed, count, min_len, max_len, min_r2=0.0, spacing=4):
    """Thin strands hanging from the undersides of the cushions, spaced so they read as separate lines."""
    candidates = [(x, y, z) for (x, y, z), (col, _) in part.vox.items()
                  if col in LEAF_COLS and x * x + y * y >= min_r2 and (x, y, z - 1) not in part.vox]
    anchors = []
    for x, y, z in sorted(candidates, key=lambda v: vnoise(*v, 1.0, seed)):
        if any((x - ax) ** 2 + (y - ay) ** 2 < spacing * spacing for ax, ay in anchors):
            continue
        length = min_len + int(vnoise(x, y, z, 2.0, seed + 3) * (max_len - min_len + 1))
        if any((x, y, z - k) in part.vox for k in range(1, length + 1)):
            continue
        for k in range(1, length + 1):
            part.vox[x, y, z - k] = (VINE_LT if k < 3 else VINE, False)
        anchors.append((x, y))
        if len(anchors) == count:
            break


def root_flare(part, roots, start):
    """Blocky buttress roots at the foot of a trunk, stepping down as they spread (the mockup trees):
    (angle, length, height, half width) per root, starting `start` voxels from the trunk axis."""
    for ang, length, height, half in roots:
        ca, sa = math.cos(ang), math.sin(ang)
        for d in range(length):
            px, py = ca * (start + d), sa * (start + d)
            hh = max(1, int(height * (1.0 - d / length) + 0.5))
            w = half if d < length - 2 else max(0, half - 1)
            x0, y0 = int(math.floor(px)), int(math.floor(py))
            part.box(x0 - w, x0 + w, y0 - w, y0 + w, 0, hh - 1, BARK)


# --- grove --------------------------------------------------------------------------------------------------------
def _tree(name, trunk, roots, root_start, branch_from, cushions, seed, strands):
    m = VoxelModel(name, PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    for a, b, r0, r1 in trunk:
        p.capsule(a, b, r0, r1, BARK)
    root_flare(p, roots, root_start)
    for (x, y, z) in [q for q in p.vox if q[2] < 0]:
        p.vox.pop((x, y, z), None)
    for (cx, cy, cz), a, b, h in cushions:
        p.capsule(branch_from, (cx * 0.75, cy * 0.75, cz + 1), 1.7, 1.1, BARK)
    bark_shade(p, seed, moss=0.15)
    for (cx, cy, cz), a, b, h in cushions:
        cushion(p, cx, cy, cz, a, b, h)
    leaf_shade(p, seed + 5)
    hang_strands(p, seed + 9, count=strands, min_len=4, max_len=9, min_r2=30.0)
    return m


def build_tree():
    """Tall forest tree (~3.8 x 3.6 x 4.8 m), after the mockup: a red-brown grooved trunk on blocky buttress roots, the
    crown in five separate flat cushions with terraced edges at different heights, thin strands hanging from them."""
    trunk = (((0, 0, 0), (1, -1, 18), 4.4, 3.6), ((1, -1, 18), (0, 1, 38), 3.6, 2.6))
    roots = ((0.4, 6, 6, 1), (1.7, 5, 5, 1), (2.9, 6, 7, 1), (4.2, 5, 5, 1), (5.4, 5, 6, 1))
    # Cushions around and above the trunk, apart from each other, so the trunk shows between them (the mockup).
    cushions = (
        ((0, 3, 41), 10.0, 9.0, 11),
        ((-12, -2, 33), 7.5, 7.0, 10),
        ((12, 6, 34), 8.0, 7.5, 10),
        ((10, -8, 28), 6.0, 5.5, 8),
        ((-7, 12, 29), 6.5, 6.5, 8),
    )
    return _tree("ForestTree", trunk, roots, 3.5, (0, 0, 29), cushions, seed=3, strands=4)


def build_tree_small():
    """Young forest tree (~2.8 x 2.6 x 3.7 m): a slimmer trunk and three cushions."""
    trunk = (((0, 0, 0), (-1, 1, 13), 3.4, 2.7), ((-1, 1, 13), (0, 1, 27), 2.7, 2.0))
    roots = ((0.8, 4, 4, 1), (2.4, 4, 3, 1), (4.0, 5, 4, 1), (5.5, 4, 3, 0))
    cushions = (
        ((0, 2, 29), 8.0, 7.5, 10),
        ((-9, 2, 23), 6.0, 5.5, 8),
        ((8, -3, 21), 5.5, 5.0, 8),
    )
    return _tree("ForestTreeSmall", trunk, roots, 2.5, (0, 0, 22), cushions, seed=13, strands=3)


def build_stump():
    """Cut stump (~1.4 x 1.4 x 0.7 m) on blocky buttress roots: a cut face with faint growth rings, moss on part of it."""
    m = VoxelModel("ForestStump", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    p.capsule((0, 0, 0), (0, 0, 5), 4.6, 4.2, BARK)
    root_flare(p, ((0.2, 4, 4, 1), (1.5, 3, 3, 1), (2.8, 4, 4, 1), (4.1, 3, 3, 1), (5.3, 4, 4, 1)), 3.5)
    for (x, y, z) in [q for q in p.vox if q[2] > 6 or q[2] < 0]:
        p.vox.pop((x, y, z), None)
    bark_shade(p, seed=23, moss=0.3)
    # Cut face: faint rings around the centre, moss creeping over one side of it.
    top = max(z for (_x, _y, z) in p.vox)
    for (x, y, z) in list(p.vox):
        if z == top:
            r = math.hypot(x + 0.5, y + 0.5)
            if r < 3.8:
                col = CUT if r < 0.8 else CUT_LT
                if vnoise(x, y, 0, 2.5, 27) < 0.32 + 0.06 * x:
                    col = MOSS if vnoise(x, y, 1, 1.5, 28) < 0.5 else MOSS_LT
                p.vox[(x, y, z)] = (col, False)
    return m


def build_log():
    """Hollow fallen log (~2.9 x 1.1 x 0.8 m), after the mockup: bark in long strips, a dark hollow at one end, a cut
    face at the other, a broken branch stub, olive moss on its back near the hollow end. Long along x."""
    m = VoxelModel("ForestLog", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    p.capsule((-14, 0, 3.6), (13, 0, 3.6), 3.9, 3.6, BARK)
    for (x, y, z) in [q for q in p.vox if q[2] < 0 or q[0] < -14 or q[0] > 13]:
        p.vox.pop((x, y, z), None)
    # Branch stubs: one along the ground, one up.
    p.capsule((-3, -2, 4), (-6, -9, 1.0), 1.3, 0.9, BARK)
    p.capsule((4, 1, 6), (6, 2, 9.5), 1.1, 0.9, BARK)
    bark_shade(p, seed=31, along=0)
    # Hollow from the +x end, its inside in deep shade, the rim a pale cut.
    p.capsule((3, 0, 3.6), (16, 0, 3.6), 2.4, 2.4, carve=True)
    for (x, y, z) in list(p.vox):
        r = math.hypot(y + 0.5, z + 0.5 - 3.6)
        if x >= 2 and r < 3.4 and p.exposed((x, y, z)):
            p.vox[(x, y, z)] = (HOLLOW, False)
        if x == 13 and r >= 2.4:
            p.vox[(x, y, z)] = (CUT if r > 3.2 else CUT_LT, False)
        if x == -14:
            p.vox[(x, y, z)] = (CUT_LT if int(r) % 2 == 0 else CUT, False)
    # Moss on the back near the hollow end.
    for (x, y, z) in list(p.vox):
        if 1 <= x <= 10 and _is_top(p, (x, y, z)) and p.vox[(x, y, z)][0] in BARK_COLS:
            if vnoise(x, y, z, 2.4, 37) < 0.42 + 0.03 * (x - 1):
                p.vox[(x, y, z)] = (MOSS_LT if vnoise(x, y, 0, 1.5, 38) < 0.4 else MOSS, False)
    return m


# --- ruins --------------------------------------------------------------------------------------------------------
def build_pillar():
    """Ruined column (~2.0 x 1.1 x 2.9 m), after the mockup: stepped plinth, a shaft of stacked blocks, a capital with
    the broken spring of an arch reaching out to one side."""
    m = VoxelModel("ForestPillar", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    stone_block(p, -5, 5, -5, 5, 0, 2, 101)
    stone_block(p, -4, 4, -4, 4, 3, 4, 102)
    _pillar_shaft(p, 5, 21, 103)
    stone_block(p, -5, 5, -5, 5, 22, 24, 104)
    stone_block(p, -9, -4, -4, 4, 24, 26, 105)          # the short side of the capital
    stone_block(p, 4, 9, -4, 4, 25, 28, 106)            # the arch spring, two blocks out
    stone_block(p, 10, 14, -4, 3, 26, 28, 107)
    p.box(12, 14, -4, 3, 28, 28, carve=True)            # broken end
    p.box(13, 14, -4, -1, 27, 27, carve=True)
    shade_blocks(p, 108, moss_chance=0.26)
    return m


def build_arch():
    """Ruined arch (~3.2 x 0.9 x 3.0 m): two block columns under a lintel with a round opening, the lintel broken over
    one column. Long along x."""
    m = VoxelModel("ForestArch", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    for k, cx in enumerate((-12, 12)):
        stone_block(p, cx - 4, cx + 4, -4, 4, 0, 2, 121 + k)
        p_shaft = Part("Shaft", (0, 0, 0))
        _pillar_shaft(p_shaft, 3, 20, 123 + k * 7)
        for (x, y, z), v in p_shaft.vox.items():
            p.vox[(x + cx, y, z)] = v
    # Lintel blocks over the opening, then the round opening carved under them.
    x = -16
    k = 0
    while x <= 15:
        w = 5 + int(_hash_int(k, 131) * 3)
        stone_block(p, x, min(15, x + w - 1), -3, 3, 21, 24, 132 + k)
        x += w
        k += 1
    stone_block(p, -16, -5, -4, 4, 25, 27, 141)
    stone_block(p, -4, 6, -4, 4, 25, 26, 142)
    p.ellipsoid((0.0, 0.0, 19.0), (8.6, 6.0, 5.0), carve=True)
    # Broken over the right column: the lintel stops in steps.
    p.box(9, 16, -4, 4, 23, 27, carve=True)
    p.box(13, 16, -4, 4, 21, 22, carve=True)
    shade_blocks(p, 145, moss_chance=0.26)
    return m


def build_ruin_wall():
    """Broken wall (~2.3 x 0.9 x 2.5 m), after the mockup: courses of large blocks with recessed joints, a round-headed
    window through it, a top that steps down in whole blocks. Long along x."""
    m = VoxelModel("ForestRuinWall", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    stone_block(p, -12, 11, -5, 4, 0, 1, 151)           # footing
    courses = 6
    for course in range(courses):
        z0 = 2 + course * 4
        stagger = 0 if course % 2 == 0 else 4
        b = 0
        x = -11 - stagger
        while x <= 10:
            xs, xe = max(-11, x), min(10, x + 7)
            if xs <= xe:
                skyline = 3 + int(vnoise(b * 0.7 + stagger * 0.13, 0, 0, 1.0, 152) * 4.2)
                if x < -6:
                    skyline += 1
                if course < skyline:
                    p.box(xs, xe, -3, 2, z0, z0 + 3, JOINT)                                # mortar core
                    stone_block(p, xs, xe - 1 if xe < 10 else xe, -4, 3, z0 + 1, z0 + 3, 153 + course * 13 + b)
            x += 8
            b += 1
    # Round-headed window.
    p.box(-3, 2, -6, 5, 7, 14, carve=True)
    p.ellipsoid((0.0, 0.0, 14.5), (3.6, 7.0, 3.6), carve=True)
    # Two blocks fallen at its foot.
    stone_block(p, 12, 16, -7, -3, 0, 3, 171)
    stone_block(p, -16, -13, 4, 7, 0, 2, 172)
    shade_blocks(p, 175, moss_chance=0.24)
    return m


def build_rubble():
    """Fallen column drums and a block lying together (~2.0 x 1.3 x 0.7 m), after the mockup."""
    m = VoxelModel("ForestRubble", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    for i, x0 in enumerate((-10, -5, 0)):
        stone_block(p, x0, x0 + 4, -3 + (i % 2), 3 + (i % 2), 0, 6, 181 + i)
    stone_block(p, 6, 10, -6, 0, 0, 4, 185)
    stone_block(p, 5, 9, 2, 6, 0, 3, 186)
    p.box(4, 4, -2, 2, 0, 6, carve=True)                # gap between the drum and the blocks
    shade_blocks(p, 188, moss_chance=0.3)
    return m


# Runes, 3 x 5 voxels, rows from the top: angular futhark-like marks.
RUNES = (
    ("X.X", "X.X", ".X.", ".X.", ".X."),     # algiz
    (".X.", "X.X", ".X.", ".X.", ".X."),     # tiwaz
    (".X.", "X.X", ".X.", "X.X", "X.X"),     # othala
    ("X..", "XX.", "X.X", "XX.", "X.."),     # thurisaz
    ("X..", "XX.", ".X.", ".XX", "..X"),     # sowilo
    ("..X", ".X.", "X..", ".X.", "..X"),     # kenaz
)


def _paint_rune(p, rune, x0, z_top, face_y, sign):
    """Paints a rune flush into the broad face at y = face_y in the Golem's glowing cyan; `sign` is the face direction
    (-1 front, +1 back), so a rune on the back reads unmirrored."""
    for row, line in enumerate(rune):
        for col, ch in enumerate(line):
            if ch != "X":
                continue
            x = x0 + col if sign < 0 else x0 + 2 - col
            p.vox[(x, face_y, z_top - row)] = (RUNE if (row * 3 + col) % 4 else RUNE_HI, True)


def build_stele():
    """Rune stele (~1.0 x 0.8 x 2.0 m) instead of the mockup's gravestones (author 14.12.2026): a slab on a stepped
    plinth under a cap, two runes on each broad face glowing with the Golem's cyan, moss on the cap."""
    m = VoxelModel("ForestStele", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    stone_block(p, -5, 4, -4, 3, 0, 1, 201)
    stone_block(p, -4, 3, -3, 2, 2, 3, 202)
    p.box(-3, 2, -2, 1, 4, 17, STONE)                   # slab 0.6 x 0.4 x 1.4 m
    stone_block(p, -4, 3, -3, 2, 18, 19, 203)           # cap
    p.box(-4, -4, -3, 2, 19, 19, carve=True)
    p.box(3, 3, -3, 2, 19, 19, carve=True)
    shade_blocks(p, 204, moss_chance=0.35)
    # The slab in a darker shade with a few lighter stones, so the runes stand out from the camera.
    for (x, y, z) in list(p.vox):
        if 4 <= z <= 17 and p.vox[(x, y, z)][0] in STONE_COLS:
            n = vnoise(x, y, z, 2.0, 205)
            p.vox[(x, y, z)] = (STONE_1 if n < 0.55 else STONE, False)
    rng = random.Random(207)
    for face_y, sign in ((-2, -1), (1, 1)):
        picks = rng.sample(range(len(RUNES)), 2)
        _paint_rune(p, RUNES[picks[0]], -2, 16, face_y, sign)
        _paint_rune(p, RUNES[picks[1]], -2, 10, face_y, sign)
    return m


# --- light --------------------------------------------------------------------------------------------------------
def build_brazier():
    """Stone brazier (~1.0 x 1.0 x 1.8 m), after the mockup: a stepped base, a square shaft, a wide bowl with a pale
    rim, a glowing coal bed and separate warm flame tongues, wide and deep orange at the base, pale at the tips."""
    m = VoxelModel("ForestBrazier", PALETTE)
    p = m.add(Part("Main", (0, 0, 0)))
    stone_block(p, -5, 4, -5, 4, 0, 1, 221)
    stone_block(p, -4, 3, -4, 3, 2, 3, 222)
    stone_block(p, -2, 1, -2, 1, 4, 8, 223)
    stone_block(p, -3, 2, -3, 2, 9, 9, 224)
    stone_block(p, -4, 3, -4, 3, 10, 12, 225)
    p.box(-3, 2, -3, 2, 11, 12, carve=True)
    shade_blocks(p, 226, moss_chance=0.15)
    for (x, y, z) in list(p.vox):
        if z == 12:
            p.vox[(x, y, z)] = (STONE_HI, False)     # pale rim, as on the mockup
    p.box(-3, 2, -3, 2, 11, 11, COAL, glow=True)    # coal bed
    for x, y in ((-2, -1), (0, 1), (1, -2), (-1, 2), (2, 0)):
        p.vox[(x, y, 11)] = (EMBER, True)
    fire(p, -0.5, -0.5, 12, 2.6, 8, seed=227)
    return m


def fire(p, cx, cy, z0, r0, height, seed):
    """One flame, as on the mockup: wide over the whole bowl, narrowing upwards with a ragged edge into two or three
    tips; orange at the edge and the base, pale yellow inside and a near-white core low in the middle."""
    for k in range(height):
        t = k / max(1, height - 1)
        r = r0 * (1.0 - t) ** 0.75 + 0.35
        for x in range(math.floor(cx - r0) - 1, math.ceil(cx + r0) + 2):
            for y in range(math.floor(cy - r0) - 1, math.ceil(cy + r0) + 2):
                d = math.hypot(x + 0.5 - cx, y + 0.5 - cy)
                n = vnoise(x * 1.9, y * 1.9, k * 0.8, 2.0, seed)
                if d > r * (0.7 + 0.6 * n):
                    continue
                # What the camera sees is the shell, so the colour goes by height: an orange foot, a pale body with
                # a near-white heart, orange tips.
                inner = d / max(0.5, r)
                if k == 0:
                    col = EMBER if inner > 0.6 else FLAME
                elif t < 0.55:
                    col = FLAME_CORE if inner < 0.5 and n > 0.35 else FLAME_LT
                elif t < 0.8:
                    col = FLAME_LT if inner < 0.5 else FLAME
                else:
                    col = FLAME
                p.vox[(x, y, z0 + k)] = (col, True)
    # Loose tips above the flame and a few sparks.
    for x, y, z in ((0, -1, z0 + height), (0, -1, z0 + height + 1), (-2, 0, z0 + height - 1), (1, 1, z0 + height - 2)):
        p.vox[(x, y, z)] = (FLAME_LT if z < z0 + height + 1 else FLAME, True)
    for x, y, z in ((2, -2, z0 + height + 3), (-3, 1, z0 + height + 1)):
        p.vox[(x, y, z)] = (FLAME, True)


# --- small props (instanced, many; 5 cm voxels) --------------------------------------------------------------------
def _spots(p, part_vox, cx, cy, reach, count, col, glow, seed, min_z):
    """Freckles scattered with a gap between them, some one voxel and some two: never a lattice."""
    rng = random.Random(seed)
    tops = [at for at in part_vox if (at[0], at[1], at[2] + 1) not in part_vox and at[2] >= min_z
            and (at[0] + 0.5 - cx) ** 2 + (at[1] + 0.5 - cy) ** 2 <= reach * reach]
    rng.shuffle(tops)
    taken = []
    for at in tops:
        if len(taken) >= count:
            break
        if any(max(abs(at[0] - t[0]), abs(at[1] - t[1])) < 3 for t in taken):
            continue
        part_vox[at] = (col, glow)
        if rng.random() < 0.5 and (at[0] + 1, at[1], at[2]) in part_vox:
            part_vox[(at[0] + 1, at[1], at[2])] = (col, glow)
        taken.append(at)


def _mushroom(p, x, y, cap_r, stem_h, stem_r, cols, glow, seed, spot_count):
    """A thick pale stem under a boxy stepped cap (the mockup's mushrooms): cols = (rim, cap, crown, spot)."""
    rim, cap, crown, spot = cols
    cx, cy = x + 0.5, y + 0.5
    p.capsule((cx, cy, 0.5), (cx, cy, stem_h), stem_r + 0.6, stem_r, STEM)
    for (vx, vy, vz) in list(p.vox):
        if p.vox[(vx, vy, vz)][0] == STEM and (vx + vy) % 5 == 0 and vz < stem_h * 0.5:
            p.vox[(vx, vy, vz)] = (STEM_DK, False)
    h = max(4, int(cap_r * 0.8 + 0.5))
    c = Part("Cap", (0, 0, 0))
    z0 = int(stem_h) - 1
    cushion_cap(c, cx, cy, z0, cap_r, h)
    for at in c.vox:
        k = at[2] - z0
        col = rim if k == 0 else (crown if k >= h - 2 and _is_top(c, at) else cap)
        # Only the crown glows: the cap's sides stay unlit so bloom does not melt the three caps into one yellow blob.
        c.vox[at] = (col, glow and col == crown)
    _spots(p, c.vox, cx, cy, cap_r * 0.7, spot_count, spot, glow, seed, z0 + h - 3)
    p.vox.update(c.vox)


def cushion_cap(part, cx, cy, z0, r, h):
    """Mushroom cap: a rounded-square block whose top layers step in, so the dome reads boxy and terraced."""
    steps = (0.0, 0.0, 0.8, 1.8, 3.0)
    for k in range(h):
        inset = steps[max(0, k - (h - len(steps)))] if k >= h - len(steps) else 0.0
        if k == 0:
            inset = 0.6
        rr = r - inset
        if rr <= 0.5:
            continue
        for x in range(math.floor(cx - rr) - 1, math.ceil(cx + rr) + 1):
            for y in range(math.floor(cy - rr) - 1, math.ceil(cy + rr) + 1):
                dx = (x + 0.5 - cx) / rr
                dy = (y + 0.5 - cy) / rr
                if dx ** 4 + dy ** 4 <= 1.0:
                    part.vox[(x, y, z0 + k)] = (0, False)


def build_glow_mushrooms():
    """Three yellow glowing mushrooms (~0.8 x 0.6 m), after the mockup: boxy stepped caps with paler spots, thick pale
    stems. 5 cm voxels."""
    m = VoxelModel("ForestGlowMushrooms", PALETTE)
    m.export_scale = 0.5
    p = m.add(Part("Main", (0, 0, 0)))
    cols = (MUSH_RIM, MUSH_CAP, MUSH_CROWN, MUSH_SPOT)
    _mushroom(p, -3, 1, 6.0, 12, 1.8, cols, True, seed=241, spot_count=4)
    _mushroom(p, 7, -3, 4.0, 8, 1.4, cols, True, seed=242, spot_count=2)
    _mushroom(p, -9, -6, 3.5, 7, 1.3, cols, True, seed=243, spot_count=2)
    return m


def build_amanita():
    """Red amanita (~0.5 x 0.4 m), a big one and a small one: muted crimson caps with pale spots (red stays the colour
    of danger, so the cap is darker than the danger red), pale stems. 5 cm voxels."""
    m = VoxelModel("ForestAmanita", PALETTE)
    m.export_scale = 0.5
    p = m.add(Part("Main", (0, 0, 0)))
    cols = (AMA_RIM, AMA_CAP, AMA_CROWN, AMA_SPOT)
    _mushroom(p, 0, 0, 5.0, 8, 1.4, cols, False, seed=251, spot_count=5)
    _mushroom(p, 6, 4, 3.0, 4, 1.0, cols, False, seed=252, spot_count=2)
    return m


def build_crystals():
    """Blue crystal cluster on the ground (~0.4 x 0.4 x 0.35 m), after the mockup: five square prisms of different
    heights leaning out from the centre, dark blue at the foot, pale at the tips. 5 cm voxels, glowing."""
    m = VoxelModel("ForestCrystals", PALETTE)
    m.export_scale = 0.5
    p = m.add(Part("Main", (0, 0, 0)))
    # (x, y, height, width, lean): square prisms 2 voxels wide (the tallest 3), a 1-voxel tip, leaning outwards a voxel
    # every few layers, with gaps between them so each reads on its own.
    prisms = ((0, 0, 8, 3, (0, 0)), (4, -1, 6, 2, (1, 0)), (-4, 2, 5, 2, (-1, 1)), (1, 4, 4, 2, (0, 1)),
              (-3, -4, 4, 2, (-1, -1)))
    for x, y, h, w, (lx, ly) in prisms:
        for k in range(h):
            t = k / max(1, h - 1)
            ox, oy = int(lx * k / 3), int(ly * k / 3)
            col = CRYS_DK if t < 0.3 else (CRYS if t < 0.75 else CRYS_LT)
            if k == h - 1:
                p.box(x + ox, x + ox, y + oy, y + oy, k, k, CRYS_HI, glow=True)
            else:
                p.box(x + ox, x + ox + w - 1, y + oy, y + oy + w - 1, k, k, col, glow=True)
    return m


def build_stones():
    """Bevelled stone cubes (~0.8 x 0.6 x 0.4 m), after the mockup: a big one and a small one, the Golem's stone with
    lighter tops. 5 cm voxels."""
    m = VoxelModel("ForestStones", PALETTE)
    m.export_scale = 0.5
    p = m.add(Part("Main", (0, 0, 0)))

    def cube(x0, y0, s, h, seed):
        p.box(x0, x0 + s - 1, y0, y0 + s - 1, 0, h - 1, STONE)
        for (cx, cy) in ((x0, y0), (x0 + s - 1, y0), (x0, y0 + s - 1), (x0 + s - 1, y0 + s - 1)):
            p.box(cx, cx, cy, cy, 0, h - 1, carve=True)
        for x in range(x0, x0 + s):
            for y in range(y0, y0 + s):
                if x in (x0, x0 + s - 1) or y in (y0, y0 + s - 1):
                    p.vox.pop((x, y, h - 1), None)
        for (x, y, z) in list(p.vox):
            if x0 <= x < x0 + s and y0 <= y < y0 + s:
                n = vnoise(x, y, z, 3.0, seed)
                if _is_top(p, (x, y, z)):
                    p.vox[(x, y, z)] = (STONE_HI if n > 0.55 else STONE_LT, False)
                else:
                    p.vox[(x, y, z)] = (STONE_1 if n < 0.35 else STONE, False)

    cube(-8, -5, 10, 8, 261)
    cube(4, 1, 6, 5, 262)
    return m


def build_models(only=None):
    builders = {
        "ForestTree": build_tree,
        "ForestTreeSmall": build_tree_small,
        "ForestStump": build_stump,
        "ForestLog": build_log,
        "ForestPillar": build_pillar,
        "ForestArch": build_arch,
        "ForestRuinWall": build_ruin_wall,
        "ForestRubble": build_rubble,
        "ForestStele": build_stele,
        "ForestBrazier": build_brazier,
        "ForestGlowMushrooms": build_glow_mushrooms,
        "ForestAmanita": build_amanita,
        "ForestCrystals": build_crystals,
        "ForestStones": build_stones,
    }
    return {name: fn() for name, fn in builders.items() if only is None or name in only}

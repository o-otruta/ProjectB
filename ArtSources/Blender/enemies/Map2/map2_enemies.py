"""Map 2 (Necromancer / poison, Poison Swamp) enemy candidates for the author's pick (Sprint 22.5a3). Two variants per enemy.
Needs voxel_boss_builder.py and enemies/slimes.py in the same namespace, in this order:

    ns = {}
    exec(open(r"<repo>/ArtSources/Blender/voxel_boss_builder.py", encoding="utf-8").read(), ns)
    exec(open(r"<repo>/ArtSources/Blender/enemies/slimes.py", encoding="utf-8").read(), ns)
    exec(open(r"<repo>/ArtSources/Blender/enemies/Map2/map2_enemies.py", encoding="utf-8").read(), ns)
    models = ns["build_models"]()      # {"SwampZombie_A": VoxelModel, ...}

Conventions (voxel_boss_builder): voxel 0.1 m, X right, -Y = FRONT, Z up, ground z = 0, centred on x = 0.
Every model is a single part "Idle" pivoted at the ground centre; walk / attack frames come after the pick.

Art direction (CONTEXT decision 27, Docs/Handoff/22.5a_swamp.md, author's palette A on 13.12.2026):
- Cold swamp: blue-grey peat, pale lilac fog, olive moss. Only poison is light green (lime): the toxic slime and the
  corpse's blisters, like the poison puddles. Zombies, the witch and the floor stay grey-blue and peat.
- Light silhouettes on the dark floor (CONTEXT 7.1): skin and bone are the light values, cloth and peat the dark ones.
- No red (danger only). Undead eyes glow ghost cyan like the current Skeleton; necromancy (the bone golem's core) is violet.
  The witch's orb is near white on palette_glow: the game tints it to the puddle element, like the goblin shaman's.
- One shared palette (MAP2) for the family; the toxic slime keeps the slimes.py layout (its own 11-colour palette).
"""

import math

# ---------------------------------------------------------------------------------------------------------
# Shared palette (sRGB). Names -> index. Ramps are dark, base, light(, highlight).
_PAL = [
    # bone (the current Skeleton's bone)
    ("bo_d", "#8f8672"), ("bo", "#b8ae96"), ("bo_l", "#d6ccb2"), ("bo_h", "#ece4cc"),
    # zombie skin: cold grey-blue, lighter than the floor
    ("zs_d", "#4a5860"), ("zs", "#6e8088"), ("zs_l", "#91a3a6"), ("zs_h", "#b6c5c2"),
    # drowned, swollen skin (bloated corpse): paler and bluer
    ("bl_d", "#5e6874"), ("bl", "#8a95a0"), ("bl_l", "#aeb8be"), ("bl_h", "#d0d7d8"),
    # peat rags
    ("pe_d", "#2e2722"), ("pe", "#4a3e34"), ("pe_l", "#66564a"), ("pe_h", "#857260"),
    # slate cloth (witch hat, shawl)
    ("sl_d", "#1f2433"), ("sl", "#31394b"), ("sl_l", "#4a5469"), ("sl_h", "#68758f"),
    # olive moss and reeds
    ("mo_d", "#3a4428"), ("mo", "#58653a"), ("mo_l", "#77844e"), ("mo_h", "#97a266"),
    # driftwood
    ("wo_d", "#3b3229"), ("wo", "#5c4e3e"), ("wo_l", "#7e6c56"),
    # dark iron
    ("ir_d", "#1f222a"), ("ir", "#363b47"), ("ir_l", "#545b6b"), ("ir_h", "#808a9c"),
    # grave stone
    ("gr_d", "#40464b"), ("gr", "#646c71"), ("gr_l", "#878f93"), ("gr_h", "#abb2b3"),
    # grey hair
    ("ha", "#8e949c"), ("ha_l", "#b9bec4"),
    # poison (palette_glow only)
    ("po_d", "#3f7a18"), ("po", "#7cc832"), ("po_l", "#b8ec5a"), ("po_h", "#e6ffa0"),
    # necromantic violet (palette_glow only)
    ("nv_d", "#4c3288"), ("nv", "#9a6cf0"), ("nv_h", "#d6c2ff"),
    # eyes, mouths, the witch's orb (tinted to the puddle element in game)
    ("eye", "#8ff4e6"), ("pupil", "#15121a"), ("mouth", "#1b1417"), ("orb", "#ece8ff"),
]
assert len(_PAL) <= 64, len(_PAL)
MAP2 = [hx for _n, hx in _PAL]
C = {n: i for i, (n, _hx) in enumerate(_PAL)}

# Ramps used by the automatic top-light pass: base colour -> colour of top-facing voxels.
TOP_LIGHT = {
    "bo_d": "bo", "bo": "bo_l", "bo_l": "bo_h",
    "zs_d": "zs", "zs": "zs_l", "zs_l": "zs_h",
    "bl_d": "bl", "bl": "bl_l", "bl_l": "bl_h",
    "pe_d": "pe", "pe": "pe_l", "pe_l": "pe_h",
    "sl_d": "sl", "sl": "sl_l", "sl_l": "sl_h",
    "mo_d": "mo", "mo": "mo_l", "mo_l": "mo_h",
    "wo_d": "wo", "wo": "wo_l",
    "ir_d": "ir", "ir": "ir_l", "ir_l": "ir_h",
    "gr_d": "gr", "gr": "gr_l", "gr_l": "gr_h",
    "ha": "ha_l",
}

# Toxic slime: the forest Slime's shape (slimes.build_slime) in poison colours. slimes.py index layout:
# 0 deep base, 1 dark, 2 mid, 3 mid alt, 4 light, 5 highlight, 6 eye/glow, 7 mouth, 8 glow 2, 9 accent, 10 spark.
TOXIC_A = ["#2c4a12", "#467a1c", "#6fae2c", "#67a32a", "#9fd448", "#dcf7a0", "#f4ffd8", "#1c2e0c",
           "#e2ff8a", "#4a6a2a", "#ffffff"]
TOXIC_B = ["#171c14", "#232b1d", "#36412d", "#313c29", "#4f5d45", "#7f8f6e", "#d2ff76", "#0f130b",
           "#b4ee4c", "#4a6a2a", "#ffffff"]


# ---------------------------------------------------------------------------------------------------------
# helpers (as map1_enemies.py, on the MAP2 palette)
def B(part, x0, x1, y0, y1, z0, z1, col, glow=False):
    part.box(x0, x1, y0, y1, z0, z1, C[col], glow)


def S(part, x0, x1, y0, y1, z0, z1, col, glow=False):
    """Symmetric box: given for the right half (x >= 0), mirrored to x' = -1 - x."""
    part.box(x0, x1, y0, y1, z0, z1, C[col], glow)
    part.box(-1 - x1, -1 - x0, y0, y1, z0, z1, C[col], glow)


def V(part, x, y, z, col, glow=False):
    part.vox[(x, y, z)] = (C[col], glow)


def carve(part, x0, x1, y0, y1, z0, z1):
    part.box(x0, x1, y0, y1, z0, z1, carve=True)


def line(part, a, b, col, r=0.6, r1=None, glow=False):
    """A bone, branch or limb: a capsule between voxel-space points (centres at +0.5)."""
    part.capsule(a, b, r, r if r1 is None else r1, C[col], glow)


def top_light(part, skip=()):
    """Voxels facing the sky get the next lighter tone of their ramp (the 59 deg camera sees tops most)."""
    lut = {C[k]: C[v] for k, v in TOP_LIGHT.items()}
    skip_ids = {C[s] for s in skip}

    def fn(p, v):
        col, glow = v
        if glow or col in skip_ids or col not in lut:
            return None
        x, y, z = p
        if (x, y, z + 1) in part.vox:
            return None
        return (lut[col], False)

    part.paint(fn)


def front_y(part, x, z):
    ys = [p[1] for p in part.vox if p[0] == x and p[2] == z]
    return min(ys) if ys else None


def paint_front(part, cells, col, glow=False):
    for x, z in cells:
        y = front_y(part, x, z)
        if y is not None:
            part.vox[(x, y, z)] = (C[col], glow)


def column_top(part, x, y):
    zs = [p[2] for p in part.vox if p[0] == x and p[1] == y]
    return max(zs) if zs else None


def blister(part, cx, cy, cz, r, col="po", hi="po_h"):
    """A glowing poison blister: a dome of glow voxels with a bright crown voxel."""
    part.ellipsoid((cx, cy, cz), (r, r, r * 0.85), C[col], True)
    top = max(p[2] for p in part.vox if (p[0], p[1]) == (math.floor(cx), math.floor(cy)))
    part.vox[(math.floor(cx), math.floor(cy), top)] = (C[hi], True)


def skull(part, x0, y0, z0, col="bo", eye="eye", eye_glow=True, teeth=True):
    """4 x 4 x 4 skull with its front face at y0: dark sockets with a glowing pupil, a nose hole, a teeth row."""
    B(part, x0, x0 + 3, y0, y0 + 3, z0, z0 + 3, col)
    carve(part, x0, x0, y0, y0, z0, z0)
    carve(part, x0 + 3, x0 + 3, y0, y0, z0, z0)
    V(part, x0, y0, z0 + 2, eye, eye_glow)
    V(part, x0 + 3, y0, z0 + 2, eye, eye_glow)
    V(part, x0 + 1, y0, z0 + 1, "pupil")
    V(part, x0 + 2, y0, z0 + 1, "pupil")
    if teeth:
        V(part, x0 + 1, y0, z0, "bo_h")
        V(part, x0 + 2, y0, z0, "pupil")


# ---------------------------------------------------------------------------------------------------------
# Swamp Zombie (1:45, slow and tough, Regular tier): ~1.7 m, wider than the Skeleton.
def build_swamp_zombie_a(name="SwampZombie_A"):
    """A - "Drowned walker": the classic shamble - hunched, both arms stretched forward (two pale prongs from the game
    camera), the head hanging forward with the jaw open, a torn peat shirt over grey-blue skin, a clump of olive moss
    with reeds on the head and on one shoulder."""
    m = VoxelModel(name, MAP2)
    p = m.add(Part("Idle", (0, 0, 0)))
    # dragging stride: left leg forward, right leg back; torn trousers over bare shins
    B(p, 1, 2, -2, -1, 0, 2, "zs_d")
    B(p, 1, 2, -2, -1, 3, 5, "pe_d")
    B(p, 1, 2, -3, -1, 0, 0, "zs")
    B(p, -3, -2, 1, 2, 0, 2, "zs_d")
    B(p, -3, -2, 0, 1, 3, 5, "pe_d")
    B(p, -3, -2, 1, 3, 0, 0, "zs")
    # torso leaning forward as it rises
    B(p, -4, 3, -1, 2, 6, 8, "pe_l")
    B(p, -5, 4, -2, 1, 9, 10, "pe_l")
    B(p, -5, 4, -3, 0, 11, 12, "pe_l")
    # torn hem and a tear on the chest show the skin
    carve(p, 3, 3, -1, -1, 6, 7)
    carve(p, -4, -4, -1, -1, 6, 6)
    V(p, -1, -1, 6, "zs"); V(p, 1, -1, 7, "zs")
    B(p, -1, 0, -2, -2, 9, 10, "zs_l")
    # head hanging forward and low
    B(p, -1, 0, -4, -3, 12, 12, "zs")              # neck
    B(p, -3, 2, -7, -3, 12, 16, "zs")
    carve(p, -3, -3, -7, -7, 16, 16)
    carve(p, 2, 2, -7, -7, 16, 16)
    B(p, -2, 1, -7, -7, 12, 13, "mouth")           # open mouth
    B(p, -2, 1, -7, -6, 11, 11, "zs_d")            # hanging jaw
    V(p, -2, -7, 15, "eye", True); V(p, 1, -7, 15, "eye", True)
    B(p, -3, 2, -7, -7, 16, 16, "zs_d")            # brow
    # a few wet dark strands of hair hanging
    V(p, -3, -5, 15, "pe_d"); V(p, -3, -5, 14, "pe_d"); V(p, -3, -5, 13, "pe_d")
    V(p, 2, -4, 15, "pe_d"); V(p, 2, -4, 14, "pe_d"); V(p, 0, -3, 16, "pe_d")
    # moss clump and reeds on the head
    B(p, -2, 1, -6, -4, 17, 17, "mo")
    B(p, -1, 0, -5, -5, 18, 18, "mo")
    V(p, 1, -5, 18, "mo_l"); V(p, 1, -5, 19, "mo_l"); V(p, 1, -4, 20, "mo_l")
    # arms stretched forward: torn sleeves, then bare forearms and hands
    B(p, -7, -6, -3, -1, 10, 11, "pe_l")
    B(p, -7, -6, -9, -4, 10, 11, "zs")
    B(p, -7, -6, -10, -10, 10, 10, "zs_l")
    V(p, -7, -11, 10, "zs_l"); V(p, -6, -11, 10, "zs_l")
    B(p, 5, 6, -3, -1, 9, 10, "pe_l")
    B(p, 5, 6, -8, -4, 9, 10, "zs")
    B(p, 5, 6, -9, -9, 9, 9, "zs_l")
    V(p, 5, -10, 9, "zs_l")
    # moss draped over the left shoulder
    B(p, 3, 6, -3, 0, 13, 13, "mo")
    V(p, 6, -1, 12, "mo_d"); V(p, 6, 0, 11, "mo_d"); V(p, 5, 1, 12, "mo_d")
    top_light(p)
    return m


def build_swamp_zombie_b(name="SwampZombie_B"):
    """B - "Mire hulk": a broad hunchback caked in peat mud to the waist, patches of olive moss on the hump with two
    pale mushrooms and a pair of cattails, the head sunk low between the shoulders and one huge arm dragging its fist
    on the ground."""
    m = VoxelModel(name, MAP2)
    p = m.add(Part("Idle", (0, 0, 0)))
    # short thick legs
    S(p, 2, 4, -1, 1, 0, 4, "pe_d")
    S(p, 2, 4, -2, 1, 0, 0, "zs_d")
    # round torso and a hump, peat mud up to the belly with an uneven edge
    p.ellipsoid((0.0, 0.3, 9.0), (6.0, 3.9, 4.6), C["zs"])
    p.ellipsoid((0.0, 1.8, 12.0), (5.2, 3.6, 3.4), C["zs"])

    def mud(q, v):
        x, y, z = q
        edge = 7 + (1 if vnoise(x, y, 0, scale=2.5, seed=5) > 0.5 else 0)
        return (C["pe"], False) if z <= edge else None

    p.paint(mud)
    for x in (-5, -1, 4):
        V(p, x, -4, 5, "pe_d")                      # drips
    # moss patches on the top of the hump, strands hanging at the edges
    tops = {}
    for (x, y, z) in p.vox:
        tops[(x, y)] = max(tops.get((x, y), -1), z)
    for (x, y), z in tops.items():
        if z >= 12 and vnoise(x, y, 0, scale=3.0, seed=9) > 0.38:
            p.vox[(x, y, z)] = (C["mo"], False)
            if z >= 14 and vnoise(x, y, 1, scale=2.0, seed=4) > 0.7:
                p.vox[(x, y, z + 1)] = (C["mo"], False)
    for x, y in ((-6, 0), (5, 1), (-3, -3), (3, -3)):
        z = column_top(p, x, y)
        if z is not None:
            B(p, x, x, y, y, z - 3, z - 1, "mo_d")
    # head sunk low and forward between the shoulders
    B(p, -2, 1, -7, -4, 9, 12, "zs")
    V(p, -2, -7, 11, "eye", True); V(p, 1, -7, 11, "eye", True)
    B(p, -1, 0, -7, -7, 9, 9, "mouth")
    V(p, -2, -7, 9, "bo_h"); V(p, 1, -7, 9, "bo_h")
    B(p, -2, 1, -7, -7, 12, 12, "zs_d")
    # two pale mushrooms on the left shoulder
    z = column_top(p, 4, 0)
    V(p, 4, 0, z + 1, "bo_d")
    B(p, 3, 5, -1, 1, z + 2, z + 2, "bo_l")
    z = column_top(p, 4, 2)
    V(p, 4, 2, z + 1, "bo_d")
    B(p, 4, 5, 2, 3, z + 2, z + 2, "bo_l")
    # cattails sticking out of the moss on the back
    for x, y, h in ((-3, 3, 5), (-1, 4, 4)):
        z = column_top(p, x, y)
        B(p, x, x, y, y, z + 1, z + h, "mo_l")
        B(p, x, x, y, y, z + h + 1, z + h + 2, "wo_d")
    # huge right arm hanging, fist on the ground
    B(p, -9, -7, -2, 1, 8, 13, "zs")
    B(p, -10, -7, -3, 1, 3, 8, "zs")
    B(p, -11, -6, -4, 1, 0, 3, "zs_l")
    for y in (-4, -2, 0):
        V(p, -11, y, 3, "zs_d")                     # knuckle creases
    # small left arm reaching forward
    B(p, 6, 7, -3, -1, 9, 11, "zs")
    B(p, 6, 7, -7, -4, 9, 10, "zs")
    V(p, 6, -8, 9, "zs_l"); V(p, 7, -8, 10, "zs_l")
    top_light(p)
    return m


# ---------------------------------------------------------------------------------------------------------
# Bloated Corpse (2:20, runs up and bursts: area hit + poison puddle; the Bomb Slime's role). ~1.3 m.
def build_bloated_corpse_a(name="BloatedCorpse_A"):
    """A - "Swollen belly": a drowned corpse that is mostly a huge round belly, pale and blue, its skin split by glowing
    lime cracks and blisters (the poison it bursts into); a small head on top, stubby legs and tiny arms."""
    m = VoxelModel(name, MAP2)
    p = m.add(Part("Idle", (0, 0, 0)))
    S(p, 1, 2, -1, 0, 0, 2, "bl_d")
    S(p, 1, 3, -2, 0, 0, 0, "zs_d")
    p.ellipsoid((0.0, -0.5, 6.8), (5.4, 5.0, 4.6), C["bl"])

    def shade(q, v):
        if v[1]:
            return None
        return (C["bl_d"], False) if q[2] <= 3 else None

    p.paint(shade)
    # torn collar
    B(p, -3, 2, -4, -2, 9, 9, "pe")
    # glowing cracks: a jagged broken ring around the belly
    zc = 6

    def crack(q, v):
        x, y, z = q
        if not p.exposed(q):
            return None
        a = math.atan2(y + 1.0, x + 0.5)
        wob = int(round(1.3 * math.sin(a * 4.0)))
        if math.sin(a * 3.0 + 0.4) > -0.3 and z == zc + wob:
            return (C["po"], True)
        return None

    p.paint(crack)

    def veins(q, v):
        x, y, z = q
        if z < 9 or (x, y, z + 1) in p.vox:
            return None
        a = math.atan2(y + 0.5, x + 0.5)
        r = math.hypot(x + 0.5, y + 0.5)
        if r > 1.2 and abs(math.sin(a * 2.5 + r * 0.35)) < 0.22:
            return (C["po"], True)
        return None

    p.paint(veins)
    # blisters on top of the belly
    blister(p, -2.5, 0.5, 10.6, 1.3)
    blister(p, 2.5, 1.5, 10.2, 1.2)
    blister(p, 0.5, 3.0, 9.4, 1.0)
    blister(p, 0.0, -0.5, 11.2, 1.5)
    # small head on top front
    B(p, -2, 1, -6, -3, 9, 11, "zs")
    V(p, -2, -6, 10, "eye", True); V(p, 1, -6, 10, "eye", True)
    B(p, -1, 0, -6, -6, 9, 9, "mouth")
    V(p, 0, -7, 8, "po", True)                      # poison drool
    # tiny arms
    S(p, 5, 5, -3, -2, 6, 8, "zs")
    top_light(p)
    return m


def build_bloated_corpse_b(name="BloatedCorpse_B"):
    """B - "Blistered hunchback": a pear-shaped corpse leaning forward, a hump covered with three big glowing lime
    blisters (three bright dots from the game camera), a stitched belly, the head hanging low with poison gas
    puffing from the mouth, long arms dangling."""
    m = VoxelModel(name, MAP2)
    p = m.add(Part("Idle", (0, 0, 0)))
    B(p, 1, 2, -2, -1, 0, 3, "zs_d")
    B(p, -3, -2, 1, 2, 0, 3, "zs_d")
    B(p, 1, 2, -3, -1, 0, 0, "zs")
    B(p, -3, -2, 1, 3, 0, 0, "zs")
    B(p, -3, 2, -2, 2, 3, 4, "pe")                  # loincloth
    p.ellipsoid((0.0, -0.5, 7.2), (4.6, 4.4, 4.2), C["bl"])
    p.ellipsoid((0.0, 2.0, 10.5), (4.2, 3.6, 3.2), C["bl"])

    def shade(q, v):
        if v[1]:
            return None
        return (C["bl_d"], False) if q[2] <= 4 else None

    p.paint(shade)
    # stitched belly: a dark seam with cross stitches
    for z in range(5, 10):
        paint_front(p, [(-1, z)], "pupil")
        if z % 2:
            paint_front(p, [(-2, z), (0, z)], "pupil")
    # three big blisters on the hump
    blister(p, -2.2, 2.5, 13.2, 1.7)
    blister(p, 2.2, 1.5, 13.0, 1.6)
    blister(p, 0.0, 4.6, 11.4, 1.4)
    # head hanging low in front
    B(p, -2, 1, -7, -4, 8, 11, "zs")
    V(p, -2, -7, 10, "eye", True); V(p, 1, -7, 10, "eye", True)
    B(p, -1, 0, -7, -7, 8, 8, "mouth")
    # poison gas puffing from the mouth
    V(p, -1, -8, 8, "po_l", True); V(p, 0, -9, 9, "po_l", True); V(p, -1, -9, 10, "po", True)
    # long dangling arms
    S(p, 4, 5, -3, -2, 3, 9, "zs")
    S(p, 4, 5, -4, -2, 2, 2, "zs_l")
    top_light(p)
    return m


# ---------------------------------------------------------------------------------------------------------
# Skeleton Archer (6:45, shoots from range; the Goblin Shooter's role, the projectile is an arrow). ~1.6 m like the
# Skeleton, but must differ from it at a glance from above.
def skeleton_frame(p, z_pelvis=6, legs=True):
    """Thin bone legs, pelvis, spine and a hollow two-rib cage; returns the shoulder row z."""
    if legs:
        for x in (1, -2):
            B(p, x, x, 0, 0, 1, z_pelvis - 1, "bo")
            V(p, x, -1, 3, "bo_d")                  # knee
            B(p, x, x, -2, 0, 0, 0, "bo")           # foot
    B(p, -2, 1, -1, 0, z_pelvis, z_pelvis, "bo")
    B(p, -1, 0, 0, 0, z_pelvis + 1, z_pelvis + 5, "bo_d")
    for z in (z_pelvis + 2, z_pelvis + 4):
        B(p, -3, 2, -2, 1, z, z, "bo")
        carve(p, -2, 1, -1, 0, z, z)
        V(p, -1, 0, z, "bo_d"); V(p, 0, 0, z, "bo_d")
    B(p, -3, 2, -1, 0, z_pelvis + 5, z_pelvis + 5, "bo")
    return z_pelvis + 5


def build_skeleton_archer_a(name="SkeletonArcher_A"):
    """A - "Hooded bowman": a faded peat hood and tattered cape (a dark shape from above, unlike the bone-white
    Skeleton), the bow drawn and canted almost flat in front of it - a wide pale arc with the arrow pointing at the
    target - and a quiver with pale fletchings on the back."""
    m = VoxelModel(name, MAP2)
    p = m.add(Part("Idle", (0, 0, 0)))
    zs = skeleton_frame(p)
    # cape on the back, tattered hem
    B(p, -3, 2, 1, 2, 5, zs, "pe_l")
    for x in (-3, -1, 1):
        carve(p, x, x, 1, 2, 5, 5)
    carve(p, 2, 2, 1, 2, 5, 6)
    # skull inside the hood
    B(p, -3, 2, -2, 2, zs + 1, zs + 5, "pe_l")
    skull(p, -2, -3, zs + 1)
    B(p, -3, 2, -3, -3, zs + 5, zs + 5, "pe_l")     # hood brim over the face
    S(p, 2, 2, -3, -3, zs + 1, zs + 4, "pe_l")
    B(p, -2, 1, -1, 1, zs + 6, zs + 6, "pe_l")
    V(p, -1, 2, zs + 6, "pe_l"); V(p, -1, 3, zs + 5, "pe")   # hood tip falling back
    # quiver over the cape, fletchings above the shoulder
    B(p, 1, 2, 3, 4, zs - 3, zs + 2, "wo_d")
    V(p, 1, 3, zs + 3, "bo_h"); V(p, 2, 4, zs + 4, "bo_h"); V(p, 2, 3, zs + 3, "bo_h")
    # bow arms: left reaches to the grip in front, right draws the string back to the chin
    za = zs - 1
    line(p, (2.5, 0.5, zs + 0.5), (0.8, -6.5, za + 0.5), "bo", 0.55)
    line(p, (-3.5, 0.5, zs + 0.5), (-0.5, -2.5, za + 0.5), "bo", 0.55)
    # bow canted almost flat: an arc in front, ends at y = -6, grip at y = -8
    pts = []
    for x in range(-6, 7):
        t = (x + 0.5) / 6.5
        y = -6 - int(round(2.2 * math.cos(t * math.pi / 2)))
        z = za + (1 if x > 3 else 0) - (1 if x < -4 else 0)
        pts.append((x, y, z))
        V(p, x, y, z, "wo_l")
        V(p, x, y, z + 1, "wo")
    for x, y, z in (pts[0], pts[-1]):
        V(p, x, y + 1, z, "wo_d")                   # tips curl back
    # string from both tips to the drawing hand
    for (x0, y0, z0) in (pts[0], pts[-1]):
        n = 8
        for i in range(1, n):
            t = i / n
            V(p, int(round(x0 + (0 - x0) * t)), int(round(y0 + 1 + (-2 - y0 - 1) * t)), za, "bo_h")
    # the arrow: shaft along -Y, iron head, pale fletching at the string
    B(p, 0, 0, -11, -3, za + 1, za + 1, "wo_l")
    B(p, 0, 0, -13, -12, za + 1, za + 1, "ir_l")
    V(p, -1, -12, za + 1, "ir_l"); V(p, 1, -12, za + 1, "ir_l")
    V(p, -1, -3, za + 1, "bo_h"); V(p, 1, -3, za + 1, "bo_h")
    top_light(p, skip=("bo_h",))
    return m


def build_skeleton_archer_b(name="SkeletonArcher_B"):
    """B - "Iron helm longbow": no cloak - ribs and bones show - under a wide dark iron kettle helmet (a grey disc with
    a light rim from above), a bone longbow taller than itself held upright at the side, a quiver on the hip and a
    torn peat sash across the chest."""
    m = VoxelModel(name, MAP2)
    p = m.add(Part("Idle", (0, 0, 0)))
    zs = skeleton_frame(p)
    skull(p, -2, -2, zs + 1)
    # kettle helmet: wide brim with a light rim, low dome
    for x in range(-5, 5):
        for y in range(-5, 5):
            r = math.hypot(x + 0.5, y + 0.5)
            if r <= 4.8:
                V(p, x, y, zs + 5, "ir_l" if r > 3.9 else "ir")
    B(p, -2, 1, -2, 1, zs + 6, zs + 6, "ir")
    B(p, -1, 0, -1, 0, zs + 7, zs + 7, "ir")
    # torn sash across the chest and a loincloth
    for z in range(zs - 4, zs + 1):
        V(p, -3 + (z - zs + 4), -2, z, "pe")
    B(p, -2, 1, -2, -2, zs - 7, zs - 6, "pe")
    B(p, -2, 1, -2, -1, zs - 6, zs - 6, "pe")
    V(p, -1, -2, zs - 7, "pe"); V(p, 0, -2, zs - 8, "pe")
    # arms: left hangs holding the bow, right rests on the quiver
    line(p, (2.5, 0.5, zs + 0.5), (4.5, -1.5, zs - 2.5), "bo", 0.55)
    line(p, (-3.5, 0.5, zs + 0.5), (-4.5, 0.5, zs - 3.5), "bo", 0.55)
    # bone longbow upright at the left side, bowed forward, string behind
    zc = zs - 2
    for z in range(1, 21):
        t = (z - zc) / 10.0
        y = -2 - int(round(1.6 * math.cos(max(-1.0, min(1.0, t)) * math.pi / 2)))
        V(p, 5, y, z, "bo_l")
    V(p, 5, -1, 0, "bo_d"); V(p, 5, -1, 21, "bo_d")
    for z in range(1, 21):
        V(p, 5, 0, z, "pe_h")
    B(p, 5, 5, -4, -3, zc - 1, zc + 1, "wo_d")      # grip wrap
    # quiver on the right hip with fletchings
    B(p, -5, -4, 0, 1, zs - 7, zs - 2, "wo_d")
    V(p, -5, 0, zs - 1, "bo_h"); V(p, -4, 1, zs, "bo_h"); V(p, -4, 0, zs - 1, "bo_h")
    top_light(p, skip=("bo_l", "pe_h"))
    return m


# ---------------------------------------------------------------------------------------------------------
# Bog Witch (10:30, stands in a puddle and throws its element; the goblin shaman's role). ~2.2 m with the hat.
def build_bog_witch_a(name="BogWitch_A"):
    """A - "Crooked hat and lantern": a hunched hag in a ragged peat skirt and slate shawl, long grey hair and a hooked
    nose, a wide crooked hat (a big dark disc with a lit rim from above) and a driftwood staff with a hanging
    lantern - the orb inside takes the puddle's element colour in game."""
    m = VoxelModel(name, MAP2)
    p = m.add(Part("Idle", (0, 0, 0)))
    # skirt cone, ragged hem
    for z in range(0, 8):
        w = 5 - z // 3
        d = 4 - z // 4
        B(p, -w, w - 1, -d, d - 1, z, z, "pe_d" if z == 0 else "pe")
    for x, y in ((-5, -2), (4, 1), (-2, -4), (2, 3), (4, -3), (-5, 2)):
        carve(p, x, x, y, y, 0, 0)
    # hunched upper body and shawl
    B(p, -3, 2, -3, 1, 8, 10, "pe")
    B(p, -4, 3, -4, 2, 10, 11, "sl")
    for x in (-4, -2, 0, 2):
        V(p, x, -4, 9, "sl"); V(p, x + 1, 2, 9, "sl")
    # head forward, hooked nose
    B(p, -2, 1, -7, -4, 11, 14, "zs")
    B(p, -1, 0, -8, -8, 12, 13, "zs_l")
    B(p, -1, 0, -9, -9, 11, 11, "zs_l")
    V(p, -2, -7, 13, "eye", True); V(p, 1, -7, 13, "eye", True)
    B(p, -1, 0, -7, -7, 11, 11, "mouth")
    # long grey hair: back and sides, strands over the shawl
    B(p, -3, 2, -4, -3, 10, 14, "ha")
    S(p, 2, 2, -7, -5, 10, 14, "ha")
    B(p, -3, 2, -2, 2, 9, 11, "ha")
    # wide crooked hat: brim drooping on the right, a moss band, cone bending back and flopping left
    hcx, hcy = 0.0, -5.0
    for x in range(-9, 9):
        for y in range(-13, 4):
            r = math.hypot(x + 0.5 - hcx, y + 0.5 - hcy)
            if r <= 7.4:
                z = 15 if x < 4 else 14
                V(p, x, y, z, "sl_h" if r > 6.4 else "sl_l")
    cx, cy = hcx, hcy
    for z in range(16, 21):
        k = (z - 16) / 5.0
        r = 2.6 * (1.0 - k) + 0.7
        cy = hcy + 0.6 + (z - 16) * 0.9
        cx = hcx - max(0, z - 18) * 0.5
        for x in range(-5, 5):
            for y in range(-10, 6):
                if math.hypot(x + 0.5 - cx, y + 0.5 - cy) <= r:
                    V(p, x, y, z, "mo" if z == 16 else "sl_l")
    tx, ty = int(math.floor(cx)), int(math.floor(cy))
    V(p, tx - 1, ty + 1, 20, "sl_l"); V(p, tx - 2, ty + 1, 19, "sl_l"); V(p, tx - 2, ty + 2, 18, "sl_l")
    # left claw reaching forward
    B(p, 4, 5, -6, -2, 8, 9, "sl")
    V(p, 4, -7, 8, "zs_l"); V(p, 5, -7, 8, "zs_l"); V(p, 5, -7, 9, "zs_l")
    # right arm holds the staff; staff with a hook and a hanging lantern
    B(p, -6, -5, -4, -1, 8, 10, "sl")
    for z in range(0, 21):
        dx = 0 if z < 7 else (1 if z < 14 else 0)
        V(p, -7 + dx, -5, z, "wo")
    V(p, -6, -5, 9, "zs_l")
    B(p, -7, -7, -8, -5, 21, 21, "wo")
    V(p, -7, -8, 20, "ir")
    B(p, -8, -6, -9, -7, 18, 18, "ir")              # lantern cap
    B(p, -8, -6, -9, -7, 14, 14, "ir")              # lantern base
    for x, y in ((-8, -9), (-6, -9), (-8, -7), (-6, -7)):
        B(p, x, x, y, y, 15, 17, "ir")
    V(p, -7, -8, 19, "ir")
    B(p, -7, -7, -9, -7, 15, 17, "orb", True)
    B(p, -8, -6, -8, -8, 15, 17, "orb", True)
    top_light(p)
    return m


def build_bog_witch_b(name="BogWitch_B"):
    """B - "Moss cloak and skull staff": a hag hidden under a cloak of olive moss with hanging reeds, a crown of
    driftwood branches growing from her hood (wide and pale from above), a hooked nose and glowing eyes in the hood's
    shadow, a staff topped with a skull and the element orb floating over her open left hand."""
    m = VoxelModel(name, MAP2)
    p = m.add(Part("Idle", (0, 0, 0)))
    # moss cloak cone with reed streaks
    for z in range(0, 11):
        w = 5 - z // 3
        d = 4 - z // 4
        yc = -(z // 4)
        B(p, -w, w - 1, yc - d, yc + d - 1, z, z, "mo_d" if z < 2 else "mo")
    for x in (-4, -2, 1, 3):
        for z in range(1, 9):
            if (x + z) % 3:
                paint_front(p, [(x, z)], "mo_l")
    for x, y in ((-5, -1), (4, 0), (-3, 3), (2, -4)):
        carve(p, x, x, y, y, 0, 0)
    # hood, hunched forward
    B(p, -3, 2, -6, -1, 11, 15, "mo_d")
    B(p, -2, 1, -5, 0, 16, 16, "mo_d")
    # face in the hood's shadow
    B(p, -2, 1, -7, -7, 11, 14, "pupil")
    B(p, -1, 0, -8, -8, 12, 13, "zs_l")
    B(p, -1, 0, -9, -9, 11, 11, "zs_l")
    V(p, -2, -7, 13, "eye", True); V(p, 1, -7, 13, "eye", True)
    B(p, -3, 2, -7, -7, 15, 15, "mo_d")
    S(p, 2, 2, -7, -7, 11, 14, "mo_d")
    # grey hair strands from the hood
    S(p, 2, 2, -8, -8, 9, 12, "ha")
    # branch crown: driftwood tines out and up from the hood
    for sx, ox in ((1, 0), (-1, 0)):
        line(p, (ox + sx * 1.5, -3.0, 16.5), (ox + sx * 4.5, -2.5, 19.5), "wo_l", 0.6, 0.55)
        line(p, (ox + sx * 4.5, -2.5, 19.5), (ox + sx * 6.5, -1.5, 22.0), "wo_l", 0.55, 0.5)
        line(p, (ox + sx * 3.5, -2.8, 18.5), (ox + sx * 3.0, -5.0, 21.0), "wo_l", 0.5, 0.5)
        line(p, (ox + sx * 5.5, -2.0, 20.5), (ox + sx * 7.5, -3.5, 21.0), "wo_l", 0.5, 0.5)
    # left hand open in front, orb floating above it
    B(p, 4, 5, -6, -2, 8, 9, "mo")
    B(p, 4, 5, -8, -7, 8, 8, "zs_l")
    p.ellipsoid((5.0, -7.5, 11.8), (1.6, 1.6, 1.6), C["orb"], True)
    # right hand and the skull staff
    B(p, -6, -5, -4, -1, 8, 10, "mo")
    for z in range(0, 18):
        V(p, -7 + (1 if 6 <= z < 12 else 0), -5, z, "wo")
    V(p, -6, -5, 9, "zs_l")
    skull(p, -9, -7, 18, col="bo")
    top_light(p, skip=("bo",))
    return m


# ---------------------------------------------------------------------------------------------------------
# Bone Golem (11:45, an armoured shell, then a fast core; the Siege Golemite's role). Shell ~1.9 m, core ~1.1 m.
def build_bone_golem_a(name="BoneGolem_A"):
    """A - "Ossuary": a hulk stacked from bones - a giant hollow ribcage with a violet necromantic heart glowing
    through the ribs, two big skulls as pauldrons, femur arms with knuckle-bone fists and a small horned skull for a
    head. Its core is a small skeletal runner carrying the same heart."""
    m = VoxelModel(name, MAP2)
    p = m.add(Part("Idle", (0, 0, 0)))
    # legs of stacked bones, joint rows darker
    S(p, 2, 3, -1, 1, 1, 7, "bo")
    S(p, 2, 3, -1, 1, 4, 4, "bo_d")
    S(p, 2, 4, -3, 1, 0, 1, "bo")
    B(p, -5, 4, -2, 2, 8, 9, "bo_d")                # pelvis
    # hollow ribcage: rib rings on odd rows, spine and sternum between
    for z in range(10, 17):
        rx, ry = 6.2 - abs(z - 13) * 0.35, 4.2 - abs(z - 13) * 0.25
        for x in range(-7, 7):
            for y in range(-5, 5):
                e = ((x + 0.5) / rx) ** 2 + ((y + 0.5) / ry) ** 2
                if z % 2 == 1 and 0.55 < e <= 1.0:
                    V(p, x, y, z, "bo")
    B(p, -1, 0, 3, 4, 10, 17, "bo_d")               # spine
    B(p, -1, 0, -4, -4, 10, 16, "bo")               # sternum
    p.ellipsoid((0.0, 0.0, 13.6), (2.6, 2.2, 2.6), C["nv"], True)
    for q in [q for q in p.vox if p.vox[q][0] == C["nv"] and abs(q[0] + 0.5) < 1.2 and q[1] <= 0]:
        if (q[0], q[1], q[2] + 1) not in p.vox or q[1] == -2:
            p.vox[q] = (C["nv_h"], True)
    S(p, 3, 6, -1, 1, 17, 17, "bo_d")               # collarbones, the cage stays open on top
    # skull pauldrons, faces to the front
    S(p, 6, 9, -2, 2, 15, 18, "bo")
    S(p, 6, 6, -2, -2, 17, 17, "pupil")
    S(p, 8, 8, -2, -2, 17, 17, "pupil")
    S(p, 7, 7, -2, -2, 16, 16, "pupil")
    S(p, 6, 9, -2, -2, 15, 15, "bo_h")
    # femur arms and knuckle-bone fists
    S(p, 7, 8, -1, 1, 7, 14, "bo")
    S(p, 7, 8, -1, 1, 10, 10, "bo_d")
    S(p, 6, 9, -3, 1, 3, 6, "bo")
    S(p, 6, 9, -3, -3, 4, 4, "bo_d")
    S(p, 6, 9, -3, -3, 6, 6, "bo_h")
    # vertebra ridge down the back
    for z in range(10, 18, 2):
        B(p, -1, 0, 5, 5, z, z, "bo")
    # small horned skull for a head, low between the shoulders
    B(p, -2, 1, -5, -2, 17, 20, "bo")
    V(p, -2, -5, 19, "nv", True); V(p, 1, -5, 19, "nv", True)
    B(p, -1, 0, -6, -6, 17, 18, "bo")               # muzzle
    V(p, -1, -6, 17, "pupil"); V(p, 0, -6, 17, "pupil")
    for sx, ox in ((1, 0), (-1, 0)):
        line(p, (ox + sx * 2.0, -3.0, 20.0), (ox + sx * 4.5, -3.5, 20.5), "bo_l", 0.7, 0.6)
        line(p, (ox + sx * 4.5, -3.5, 20.5), (ox + sx * 5.0, -4.5, 23.0), "bo_l", 0.6, 0.4)
    top_light(p, skip=("bo_l",))
    return m


def build_bone_golem_core_a(name="BoneGolemCore_A"):
    """Core of A: a small hunched skeletal runner with the violet heart in its ribs, leaning into a sprint."""
    m = VoxelModel(name, MAP2)
    p = m.add(Part("Idle", (0, 0, 0)))
    B(p, 1, 1, -2, -2, 1, 4, "bo"); B(p, 1, 1, -3, -2, 0, 0, "bo")
    B(p, -2, -2, 1, 1, 1, 4, "bo"); B(p, -2, -2, 1, 2, 0, 0, "bo")
    B(p, -2, 1, -1, 0, 5, 5, "bo")
    for z, y0 in ((6, -1), (8, -2)):
        B(p, -3, 2, y0 - 1, y0 + 2, z, z, "bo")
        carve(p, -2, 1, y0, y0 + 1, z, z)
    p.ellipsoid((0.0, -0.5, 7.5), (1.6, 1.4, 1.5), C["nv"], True)
    V(p, -1, -2, 7, "nv_h", True)
    B(p, -1, 0, 1, 1, 6, 9, "bo_d")
    skull(p, -2, -6, 9, eye="nv")
    line(p, (2.5, -1.5, 9.5), (4.5, 1.5, 6.5), "bo", 0.55)
    line(p, (-3.5, -1.5, 9.5), (-5.5, -3.5, 7.5), "bo", 0.55)
    top_light(p)
    return m


def build_bone_golem_b(name="BoneGolem_B"):
    """B - "Grave golem": a body of grave slabs and bones bound with roots, violet light leaking from its cracks, a
    tall tombstone on its back as a shield (a big pale slab with moss on top from above), a skull set in the chest
    and slab arms ending in bone claws. Its core is a skull scuttling on four bone legs."""
    m = VoxelModel(name, MAP2)
    p = m.add(Part("Idle", (0, 0, 0)))
    # stone stumps bound with roots
    S(p, 2, 4, -2, 1, 0, 6, "gr")
    S(p, 2, 4, -2, -2, 3, 3, "wo_d")
    # slab torso with seams
    B(p, -6, 5, -3, 3, 7, 15, "gr")
    B(p, -6, 5, -3, -3, 10, 10, "gr_d")
    B(p, -6, 5, -3, -3, 13, 13, "gr_d")
    B(p, -1, -1, -3, -3, 7, 15, "gr_d")
    # roots wrapping the body
    for z in (8, 12):
        B(p, -7, 6, -4, 4, z, z, "wo_d")
        carve(p, -6, 5, -3, 3, z, z)
        B(p, -6, 5, -3, 3, z, z, "gr")
    # violet light from a jagged crack across the front
    for x, z in ((-5, 9), (-4, 9), (-3, 10), (-2, 10), (0, 11), (1, 11), (2, 13), (3, 13), (4, 14)):
        V(p, x, -3, z, "nv", True)
    # bones poking out of the sides
    S(p, 6, 8, 0, 0, 11, 11, "bo")
    S(p, 6, 7, 1, 1, 9, 9, "bo")
    # skull set in the chest
    skull(p, -2, -4, 11, eye="nv")
    # tombstone on the back: rounded top, moss on it, carved lines on the back face
    B(p, -6, 5, 3, 5, 9, 22, "gr_l")
    for x, z in ((-6, 22), (5, 22), (-6, 21), (5, 21), (-5, 22), (4, 22)):
        carve(p, x, x, 3, 5, z, z)
    B(p, -4, 3, 3, 5, 22, 22, "mo")
    B(p, -3, 2, 3, 5, 23, 23, "mo")
    for z in (14, 16, 18):
        B(p, -3, 2, 6, 6, z, z, "gr_d")
    # slab arms with bone claws
    S(p, 7, 9, -2, 1, 8, 15, "gr")
    S(p, 7, 9, -4, 1, 3, 7, "gr")
    for x in (7, 9):
        S(p, x, x, -6, -5, 3, 3, "bo_h")
        S(p, x, x, -5, -5, 4, 4, "bo_h")
    top_light(p, skip=("bo_h",))
    return m


def build_bone_golem_core_b(name="BoneGolemCore_B"):
    """Core of B: a big skull with a violet crack on top, scuttling on four thin bone legs."""
    m = VoxelModel(name, MAP2)
    p = m.add(Part("Idle", (0, 0, 0)))
    B(p, -3, 2, -3, 2, 4, 8, "bo")
    carve(p, -3, -3, -3, -3, 8, 8); carve(p, 2, 2, -3, -3, 8, 8)
    carve(p, -3, -3, 2, 2, 8, 8); carve(p, 2, 2, 2, 2, 8, 8)
    B(p, -2, 1, -4, -4, 4, 6, "bo")                 # jaw and teeth
    V(p, -2, -4, 7, "nv", True); V(p, 1, -4, 7, "nv", True)
    V(p, -1, -4, 6, "pupil"); V(p, 0, -4, 6, "pupil")
    for x in (-2, 0):
        V(p, x, -4, 4, "bo_h")
    for x, y in ((-1, -2), (0, -1), (-1, 0), (0, 1)):
        V(p, x, y, 8, "nv", True)
    for sx, ox in ((1, 0), (-1, 0)):
        for fy, by in ((-2.0, -4.5), (1.5, 3.5)):
            line(p, (ox + sx * 2.5, fy, 5.5), (ox + sx * 5.5, by, 6.5), "bo", 0.55)
            line(p, (ox + sx * 5.5, by, 6.5), (ox + sx * 6.5, by - 0.5 * (1 if by < 0 else -1), 0.5), "bo", 0.55)
    top_light(p)
    return m


# ---------------------------------------------------------------------------------------------------------
# Toxic Slime (1:10, leaves a poison puddle on death): the forest Slime recoloured, Idle only for the pick.
def _toxic_slime(name, palette, seed):
    m = VoxelModel(name, palette)
    p = m.add(Part("Idle", (0, 0, 0)))
    rx, ry, h = 6.0, 5.6, 9.6
    add_blob(p, 0, 0, rx, ry, h, 0)
    shade_jelly(p, 0, h, seed=seed)
    face(p, int(round(h * 0.42)), eye_dx=1, eye_w=2, eye_h=3)
    return m, p


def _surface_top(p, x, y):
    zs = [q[2] for q in p.vox if q[0] == x and q[1] == y]
    return max(zs) if zs else None


def build_toxic_slime_a(name="ToxicSlime_A"):
    """A - "Lime jelly": the Slime's shape in the poison puddles' lime, glowing bubbles breaking on top and drips at
    the base."""
    m, p = _toxic_slime(name, TOXIC_A, 11)
    for bx, by, rise in ((2, 0, 1), (-4, 1, 0), (0, 3, 0), (-1, -2, 0)):
        for x in (bx, bx + 1):
            for y in (by, by + 1):
                z = _surface_top(p, x, y)
                if z is not None:
                    p.vox[(x, y, z + rise)] = (CORE, True)
    for x, y in ((-7, -1), (-7, 0), (6, 1), (6, 2), (-2, -6), (3, -6), (4, 5), (-4, 5)):
        p.vox[(x, y, 0)] = (DARK, False)
    return m


def build_toxic_slime_b(name="ToxicSlime_B"):
    """B - "Murky bog slime": the Slime's shape in murky dark olive, poison glowing through it in lime spots, lime
    eyes. Darker than A; it reads by the glow, like the oil slime by its rim."""
    m, p = _toxic_slime(name, TOXIC_B, 13)
    spots = ((2, -2), (-4, 0), (1, 2), (-2, 3), (3, 1), (-1, -1))
    for bx, by in spots:
        for x, y in ((bx, by), (bx + 1, by), (bx, by + 1)):
            z = _surface_top(p, x, y)
            if z is not None:
                p.vox[(x, y, z)] = (CORE, True)
    for x, z in ((-5, 3), (4, 4), (-4, 6), (5, 2)):
        ys = [q[1] for q in p.vox if q[0] == x and q[2] == z]
        if ys:
            p.vox[(x, min(ys), z)] = (CORE, True)
    return m


BUILDERS = {
    "ToxicSlime_A": build_toxic_slime_a,
    "ToxicSlime_B": build_toxic_slime_b,
    "SwampZombie_A": build_swamp_zombie_a,
    "SwampZombie_B": build_swamp_zombie_b,
    "BloatedCorpse_A": build_bloated_corpse_a,
    "BloatedCorpse_B": build_bloated_corpse_b,
    "SkeletonArcher_A": build_skeleton_archer_a,
    "SkeletonArcher_B": build_skeleton_archer_b,
    "BogWitch_A": build_bog_witch_a,
    "BogWitch_B": build_bog_witch_b,
    "BoneGolem_A": build_bone_golem_a,
    "BoneGolemCore_A": build_bone_golem_core_a,
    "BoneGolem_B": build_bone_golem_b,
    "BoneGolemCore_B": build_bone_golem_core_b,
}


def build_models(names=None):
    return {n: BUILDERS[n]() for n in (names or BUILDERS)}

"""Golem v2 — mossy stone titan (Sprint 19.6.1). Needs voxel_boss_builder.py executed in the same namespace.

Silhouette: gorilla-like, huge forearms and fists resting on the ground, small head sunk between boulder
pauldrons, glowing cyan crystals on the hunched back (readable from the 45° top-down camera).
Parts: Body (root, pivot at the hips), Head / ArmL / ArmR (children of Body), LegL / LegR (root).
"""

import os

REPO = r"D:\UnityProjects\ProjectB"

PALETTE = [
    "#383c46",  # 0 stone dark
    "#4c525c",  # 1 stone mid-dark
    "#626872",  # 2 stone
    "#8a9098",  # 3 stone light
    "#b0b4b8",  # 4 stone pale (top highlights)
    "#34702c",  # 5 moss dark
    "#54a236",  # 6 moss
    "#8acc48",  # 7 moss light
    "#845c26",  # 8 bark
    "#e2b03e",  # 9 gold
    "#1cdaee",  # 10 cyan glow
    "#9efffc",  # 11 cyan pale glow
    "#e23026",  # 12 mushroom red
    "#eee4ca",  # 13 cream
    "#f2d24a",  # 14 flower yellow
    "#e86aa0",  # 15 flower pink
    "#5a3c1c",  # 16 root brown
    "#22252c",  # 17 deep crack
]
STONE_DARK, STONE_MD, STONE, STONE_L, STONE_P = 0, 1, 2, 3, 4
MOSS_D, MOSS, MOSS_L = 5, 6, 7
GOLD, CYAN, CYAN_P = 9, 10, 11
RED, CREAM, FLOWER_Y, FLOWER_P, ROOT, CRACK = 12, 13, 14, 15, 16, 17

model = VoxelModel("GolemV2", PALETTE)

# --- Body: pelvis, barrel torso, hunched upper back, shoulder yoke, back crystals -------------------
body = model.add(Part("Body", (0, 1, 12)))
body.ellipsoid((0, 1, 14), (11, 8, 6), STONE)
body.ellipsoid((0, 0, 26), (14, 10.5, 13), STONE)
body.ellipsoid((0, -4, 29), (12, 8, 9), STONE)
body.ellipsoid((0, 4, 35), (13, 9, 8), STONE)
body.ellipsoid((0, 3, 34), (15, 8, 5), STONE)

# --- Head: small, sunk forward between the shoulders --------------------------------------------
head = model.add(Part("Head", (0, -8, 36), parent="Body"))
head.ellipsoid((0, -12, 39), (6.5, 6, 5.5), STONE)
head.box(-7, 6, -19, -16, 41, 43, STONE_DARK)          # heavy brow
head.box(-5, 4, -18, -13, 33, 35, STONE_MD)            # jaw
head.box(-4, 3, -19, -18, 35, 35, STONE_DARK)          # mouth slit
head.box(-4, -3, -19, -17, 39, 40, CYAN, glow=True)    # eyes
head.box(2, 3, -19, -17, 39, 40, CYAN, glow=True)

# --- Arms: boulder pauldron, upper arm, huge forearm, fist on the ground -------------------------
arm = Part("ArmL", (15, 1, 37), parent="Body")
arm.ellipsoid((16, 1, 39), (8.5, 8.5, 6.5), STONE)     # boulder pauldron, built from chunky lumps
arm.ellipsoid((19, -2, 42), (5, 5, 4), STONE)
arm.ellipsoid((13, 4, 42), (5, 5, 4), STONE)
arm.capsule((17, 0, 35), (23, 1, 24), 5, 4.5, STONE)   # upper arm, elbow out
arm.capsule((23, 1, 24), (21, -6, 12), 5, 6.5, STONE)  # huge forearm
arm.ellipsoid((21, -7, 7), (7.5, 7.5, 7), STONE)       # fist on the ground
arm.box(13, 30, -16, 2, -6, -1, carve=True)
model.add(arm)
model.add(arm.mirrored("ArmR"))

# --- Legs: short thick stumps -------------------------------------------------------------------
leg = Part("LegL", (7, 1, 11))
leg.capsule((7, 1, 11), (8, 0, 4), 5.5, 5, STONE)
leg.ellipsoid((8, -1, 2.5), (6, 7, 3), STONE)
leg.box(0, 16, -9, 8, -4, -1, carve=True)              # flat sole at z = 0
model.add(leg)
model.add(leg.mirrored("LegR"))

# --- Stone shading: noise in world coordinates, lit tops, dark undersides ------------------------
def shade(p, v):
    if v[1]:
        return None
    x, y, z = p
    n = vnoise(x, y, z, 7.5, seed=11)
    col = STONE_MD if n < 0.36 else (STONE if n < 0.7 else STONE_L)
    if current.exposed(p, 2, 1) and n > 0.45:
        col = STONE_P
    elif current.exposed(p, 2, -1):
        col = STONE_DARK
    return (col, False)

for current in model.parts:
    current.paint(shade)

# --- Cracks: thin dark veins on exposed surfaces -------------------------------------------------
def cracks(p, v):
    x, y, z = p
    if v[1] or not current.exposed(p):
        return None
    n = vnoise(x, y, z, 7.0, seed=23)
    return (CRACK, False) if 0.495 < n < 0.515 else None

for current in model.parts:
    current.paint(cracks)

# --- Moss on top-facing surfaces (thicker on shoulders and back) ---------------------------------
def moss(p, v):
    x, y, z = p
    if v[1] or not current.exposed(p, 2, 1):
        return None
    bias = 0.1 if z > 36 else (-0.25 if z < 20 else 0.0)
    n = vnoise(x, y, z, 5.0, seed=5) + bias
    if n < 0.6:
        return None
    m = vnoise(x, y, z, 3.0, seed=6)
    return ((MOSS_D if m < 0.33 else (MOSS if m < 0.7 else MOSS_L)), False)

for current in model.parts:
    current.paint(moss)

# Moss drips down one or two voxels from the moss edge.
for current in model.parts:
    drips = {}
    for (x, y, z), (c, g) in current.vox.items():
        if c in (MOSS_D, MOSS, MOSS_L) and _hash(x, y, z, 7) < 0.22:
            for dz in (1, 2):
                q = (x, y, z - dz)
                if q in current.vox and current.exposed(q) and not current.vox[q][1]:
                    drips[q] = (MOSS_D, False)
                else:
                    break
    current.vox.update(drips)

# --- Glowing runes: chest circle, forearm bands, knuckle studs -----------------------------------
def front_surface(part, x, z):
    ys = [p[1] for p in part.vox if p[0] == x and p[2] == z]
    return min(ys) if ys else None

for x in range(-7, 7):
    for z in range(21, 35):
        d = ((x + 0.5) ** 2 + ((z + 0.5 - 28) * 1.1) ** 2) ** 0.5
        if 4.6 <= d <= 5.8 or (abs(x + 0.5) < 0.6 and 24 <= z <= 32) or (abs(z + 0.5 - 28) < 0.6 and abs(x + 0.5) < 3.2):
            y = front_surface(body, x, z)
            if y is not None:
                body.vox[(x, y, z)] = (CYAN, True)

for current in (model.part("ArmL"), model.part("ArmR")):
    def band(p, v):
        x, y, z = p
        if not current.exposed(p):
            return None
        if z in (14, 15):
            return (GOLD, False)
        if z == 13 and _hash(x, y, z, 31) < 0.5:
            return (CYAN, True)
        return None
    current.paint(band)

# --- Back crystals (glowing, readable from above) -----------------------------------------------
for base, tip, r in (((-6, 7, 34), (-9, 14, 49), 4.0), ((3, 8, 35), (4, 16, 53), 4.4),
                     ((9, 6, 32), (14, 12, 45), 3.2), ((-2, 9, 28), (-3, 18, 38), 3.0),
                     ((-12, 5, 31), (-16, 11, 42), 2.8)):
    body.cone(base, tip, r, CYAN, glow=True)
    # pale core towards the tip
    mid = tuple(base[i] + (tip[i] - base[i]) * 0.72 for i in range(3))
    body.cone(mid, tip, r * 0.3, CYAN_P, glow=True)

# --- Mushrooms and flowers on moss (asymmetric, placed after mirroring) --------------------------
def top_of(part, x, y):
    zs = [p[2] for p in part.vox if p[0] == x and p[1] == y]
    return max(zs) if zs else None

def mushroom(part, x, y, stem=2, cap=1):
    z = top_of(part, x, y)
    if z is None:
        return
    for dz in range(1, stem + 1):
        part.vox[(x, y, z + dz)] = (CREAM, False)
    zc = z + stem + 1
    # Domed cap: full layer, a narrower layer on top, a single crown voxel; cream spots on the sides.
    for layer, r in enumerate((cap, max(cap - 1, 1), 0)):
        for dx in range(-r, r + 1):
            for dy in range(-r, r + 1):
                if layer < 2 and r > 1 and abs(dx) == r and abs(dy) == r:
                    continue
                part.vox[(x + dx, y + dy, zc + layer)] = (RED, False)
    part.vox[(x - cap, y, zc)] = (CREAM, False)
    part.vox[(x, y - cap, zc)] = (CREAM, False)
    part.vox[(x + 1, y + 1, zc + 2)] = (CREAM, False)

arm_l, arm_r = model.part("ArmL"), model.part("ArmR")
mushroom(arm_l, 15, 2, stem=3, cap=2)
mushroom(arm_l, 20, -3, stem=2, cap=1)
mushroom(arm_r, -14, 5, stem=2, cap=1)
mushroom(head, 2, -11, stem=1, cap=1)

for current in model.parts:
    adds = {}
    for (x, y, z), (c, g) in current.vox.items():
        if c in (MOSS, MOSS_L) and (x, y, z + 1) not in current.vox:
            h = _hash(x, y, z, 41)
            if h < 0.018:
                adds[(x, y, z + 1)] = (FLOWER_Y if h < 0.012 else FLOWER_P, False)
    current.vox.update(adds)

report = model.build()
stats = model.stats()

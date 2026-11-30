"""Frost Lich v2 — hovering ice sovereign (Sprint 19.6.2). Needs voxel_boss_builder.py executed in the same namespace.

Silhouette from the 45-60 degree top-down camera: tall glowing ice crown, a mantle of huge ice spikes fanning out from
the shoulders, a long tattered cape whose hem breaks into icicles, a glowing phylactery in the chest and two giant
skeletal hands floating free at the sides. The body hovers: the robe tapers into icicles above the ground.
Parts: Body (root, pivot at the pelvis), Head (child of Body, pivot in the neck), Mantle (child of Body, pivot between
the shoulders), Cape (child of Body, pivot at the upper back), HandL / HandR (root, pivot at the wrist — float in 19.6.4).
"""

PALETTE = [
    "#0c1426",  # 0 navy black
    "#162a4e",  # 1 navy
    "#22427a",  # 2 royal blue
    "#3466a8",  # 3 blue
    "#4a92d0",  # 4 ice blue
    "#8cc4ec",  # 5 ice light
    "#cce8f8",  # 6 ice pale
    "#f2fbff",  # 7 frost white
    "#7e90a2",  # 8 bone shade
    "#b8c8d6",  # 9 bone
    "#e2ecf4",  # 10 bone pale
    "#6c7c94",  # 11 silver dark
    "#a8b6ca",  # 12 silver
    "#2ab8f0",  # 13 cyan glow
    "#7ae8ff",  # 14 cyan light glow
    "#d4fdff",  # 15 cyan pale glow
    "#060a14",  # 16 void
]
NAVY_K, NAVY, ROYAL, BLUE = 0, 1, 2, 3
ICE, ICE_L, ICE_P, FROST = 4, 5, 6, 7
BONE_S, BONE, BONE_P = 8, 9, 10
SILVER_D, SILVER = 11, 12
CYAN, CYAN_L, CYAN_P, VOID = 13, 14, 15, 16

CLOTH_SET = (NAVY_K, NAVY, ROYAL, BLUE)
ICE_SET = (ICE, ICE_L, ICE_P)
BONE_SET = (BONE_S, BONE, BONE_P)

model = VoxelModel("FrostLichV2", PALETTE)


def front_surface(part, x, z):
    ys = [p[1] for p in part.vox if p[0] == x and p[2] == z]
    return min(ys) if ys else None


def ice_spike(part, base, tip, r):
    """Ice cone that pales towards the tip."""
    part.cone(base, tip, r, ICE)
    mid = tuple(base[i] + (tip[i] - base[i]) * 0.55 for i in range(3))
    part.cone(mid, tip, r * 0.62, ICE_L)
    tip_in = tuple(base[i] + (tip[i] - base[i]) * 0.82 for i in range(3))
    part.cone(tip_in, tip, r * 0.4, ICE_P)


# --- Body: hovering robe that breaks into icicles, armoured torso, phylactery -------------------
body = model.add(Part("Body", (0, 0, 26)))
body.capsule((0, 0, 13), (0, 0, 34), 5.5, 10.5, ROYAL)         # robe tapering down into a wisp
body.ellipsoid((0, 0, 40), (11, 8, 9), NAVY)                   # torso
body.ellipsoid((0, 0, 32), (11.5, 9, 3), SILVER_D)             # belt plate
body.box(-20, 20, -20, 20, -10, 9, carve=True)                 # cut the bottom of the robe ...
for i in range(11):                                            # ... and hang icicles from the hem
    a = i / 11.0 * 6.2832
    r = 5.0 + 0.8 * _hash(i, 0, 0, 5)
    bx, by = round(math.cos(a) * r), round(math.sin(a) * r)
    length = 6 + int(_hash(i, 1, 0, 5) * 6)
    body.cone((bx, by, 11), (bx * 0.85, by * 0.85, 10 - length), 2.2, ICE)
body.cone((0, 0, 11), (0, 0, 1), 3.2, ICE_L)                  # central icicle (lowest point ~0.1 m)

grooves = [p for p in body.vox if 10 <= p[2] <= 31 and body.exposed(p)
           and math.sin(math.atan2(p[1], p[0]) * 9 + vnoise(p[0], p[1], p[2], 8.0, seed=3) * 2.5) > 0.55]
for p in grooves:                                              # one voxel deep: real fold relief on the robe
    body.vox.pop(p, None)

# Phylactery: glowing ice heart in the chest, framed by silver ribs.
body.ellipsoid((0, -7.5, 41), (3.2, 2.2, 4), CYAN, glow=True)
body.ellipsoid((0, -8.5, 41), (1.6, 1.4, 2.2), CYAN_P, glow=True)
for z in (36, 46):
    for x in range(-6, 6):
        y = front_surface(body, x, z)
        if y is not None and not body.vox[(x, y, z)][1]:
            body.vox[(x, y, z)] = (SILVER, False)

# --- Mantle: pauldrons and a fan of huge ice spikes (reads from above) --------------------------
mantle = model.add(Part("Mantle", (0, 2, 46), parent="Body"))
mantle.ellipsoid((0, 1.5, 46), (16, 9.5, 4.5), NAVY)
for sx in (-1, 1):
    mantle.ellipsoid((sx * 13, 0, 47), (6, 6, 4), SILVER)      # pauldron plate
    ice_spike(mantle, (sx * 13, 1, 48), (sx * 27, 3, 62), 3.8)
    ice_spike(mantle, (sx * 9, 5, 48), (sx * 17, 11, 67), 3.2)
    ice_spike(mantle, (sx * 16, -2, 46), (sx * 25, -6, 52), 2.2)
    ice_spike(mantle, (sx * 6, 7, 47), (sx * 12, 21, 57), 2.8)      # backward spikes: volume in side view
    ice_spike(mantle, (sx * 11, 5, 45), (sx * 18, 17, 50), 2.2)
ice_spike(mantle, (0, 7, 48), (0, 15, 66), 3.0)
mantle.box(-7, 6, 5, 8, 47, 56, ICE_L)                         # high ice collar behind the head
mantle.box(-6, 5, 6, 8, 57, 59, ICE_P)

# --- Cape: long and tattered, the hem breaks into icicles --------------------------------------
cape = model.add(Part("Cape", (0, 8, 46), parent="Body"))
for z in range(10, 47):
    t = (46 - z) / 36.0
    half_w = int(11 - t * 4)
    y0 = 7 + int(t * 1.5)
    for x in range(-half_w, half_w):
        cape.box(x, x, y0, y0 + 1, z, z, NAVY)
for x in range(-12, 12):                                       # torn hem, icicles hang from the longest strips
    cut = int(_hash(x // 2, 0, 0, 17) * 12)
    for z in range(10, 10 + cut):
        for y in range(6, 14):
            cape.vox.pop((x, y, z), None)
    if cut < 3 and x % 3 == 0:
        cape.cone((x, 10, 11), (x, 11, 4), 1.6, ICE_L)
cape.box(-10, 9, 7, 8, 44, 46, SILVER_D)                       # clasp line under the mantle

# --- Head: skull with glowing eyes and a tall glowing ice crown --------------------------------
head = model.add(Part("Head", (0, -1, 50), parent="Body"))
head.ellipsoid((0, -2, 55.5), (5, 5, 5.5), BONE)
head.box(-3, 2, -7, -3, 49, 51, BONE_S)                        # jaw
for ex in (-3, -2, 1, 2):
    for ez in (55, 56):
        y = front_surface(head, ex, ez)
        if y is not None:
            head.vox.pop((ex, y, ez), None)
            head.vox[(ex, y + 1, ez)] = (CYAN_P if ez == 56 else CYAN, True)
for ex in range(-3, 3):
    y = front_surface(head, ex, 50)
    if y is not None:
        head.vox[(ex, y, 50)] = (VOID if ex % 2 else BONE_P, False)
y = front_surface(head, -1, 53)
if y is not None:
    head.vox[(-1, y, 53)] = (VOID, False)
    head.vox[(0, y, 53)] = (VOID, False)
# Crown band and spikes.
for x in range(-7, 7):
    for y in range(-8, 5):
        d = ((x + 0.5) ** 2 + ((y + 0.5 + 2) * 1.05) ** 2) ** 0.5
        if 4.6 <= d <= 6.2:
            head.box(x, x, y, y, 59, 60, SILVER)
for ang, h, r, splay in ((-90, 17, 1.7, 0.0), (-125, 12, 1.4, 1.0), (-55, 12, 1.4, 1.0), (-160, 9, 1.3, 1.6),
                         (-20, 9, 1.3, 1.6), (140, 7, 1.2, 1.4), (40, 7, 1.2, 1.4)):
    a = math.radians(ang)
    ca, sa = math.cos(a), math.sin(a)
    base = (ca * 5.4 - 0.5, sa * 5.4 - 2.5, 60)
    tip = (base[0] + ca * splay * 3, base[1] + sa * splay * 2, 60 + h)
    head.cone(base, tip, r, CYAN, glow=True)
    mid = tuple(base[i] + (tip[i] - base[i]) * 0.55 for i in range(3))
    head.cone(mid, tip, r * 0.55, CYAN_P, glow=True)
head.box(-1, 0, -9, -8, 60, 61, CYAN_P, glow=True)             # gem in the front of the band


# --- Floating hands: big skeletal claws with ice talons and a glowing palm ---------------------
def hand(part, wx, wy, wz, side):
    """Wrist pivot at (wx, wy, wz); the hand hangs down with clawed fingers spread along X."""
    for k in range(8):                                             # ice cuff: ring of short shards
        a = k / 8.0 * 6.2832
        part.cone((wx + math.cos(a) * 2.5, wy + math.sin(a) * 2.5, wz),
                  (wx + math.cos(a) * 4.5, wy + math.sin(a) * 4.5, wz + 3), 1.3, ICE_L)
    part.ellipsoid((wx, wy, wz), (3, 3, 2), ICE)
    part.ellipsoid((wx, wy - 0.5, wz - 4.5), (5.2, 2.4, 3.6), BONE)        # palm
    for fx in (-4.0, -1.3, 1.3, 4.0):
        base = (wx + fx, wy - 0.5, wz - 7.5)
        knuckle = (wx + fx * 1.25, wy - 2.5, wz - 12.5)
        tip = (wx + fx * 1.35, wy - 5.5, wz - 16.5)
        part.capsule(base, knuckle, 1.15, 1.0, BONE)
        part.capsule(knuckle, tip, 1.0, 0.45, ICE_P)
    part.capsule((wx - side * 5, wy - 1, wz - 4), (wx - side * 8, wy - 4, wz - 9), 1.15, 0.5, BONE)  # thumb (inner side)
    part.ellipsoid((wx, wy - 2.8, wz - 5), (2.2, 0.8, 2.2), CYAN, glow=True)            # palm glow


hand_l = model.add(Part("HandL", (24, -6, 42)))                  # model's left (+X)
hand(hand_l, 24, -6, 42, 1)
model.add(hand_l.mirrored("HandR"))


# --- Shading ------------------------------------------------------------------------------------
def shade(p, v):
    col, glow = v
    if glow:
        return None
    x, y, z = p
    if col in CLOTH_SET and col != NAVY_K:
        n = vnoise(x * 1.6, y * 1.6, z * 0.3, 9.0, seed=41)
        base = col
        c = base if 0.25 <= n < 0.8 else (max(NAVY, base - 1) if n < 0.25 else min(BLUE, base + 1))
        # The robe tapers downwards, so every voxel step faces down: no underside darkening there, just a
        # gradient towards the icicles. Mantle, cape and torso keep dark undersides.
        if current is body and z < 33:
            if z < 18 and c != min(BLUE, base + 1):
                c = NAVY
        elif current.exposed(p, 2, -1):
            c = NAVY_K
        elif current.exposed(p, 2, 1) and n > 0.6:
            c = min(BLUE, base + 1)
        return (c, False)
    if col in ICE_SET:
        n = vnoise(x, y, z, 3.0, seed=43)
        if current.exposed(p, 2, 1) and n > 0.55:
            return (min(FROST, col + 1), False)
        if current.exposed(p, 2, -1):
            return (max(ICE, col - 1), False)
        return None
    if col in (BONE, BONE_S):
        n = vnoise(x, y, z, 3.5, seed=47)
        c = BONE_S if n < 0.3 else BONE
        if current.exposed(p, 2, 1) and n > 0.6:
            c = BONE_P
        return (c, False)
    return None


for current in model.parts:
    current.paint(shade)

# Frost rime on top-facing cloth (mantle, cape top, shoulders).
for current in (body, mantle, cape):
    def rime(p, v):
        col, glow = v
        if glow or col not in CLOTH_SET or not current.exposed(p, 2, 1):
            return None
        return (ICE_P, False) if vnoise(p[0], p[1], p[2], 4.0, seed=53) > 0.62 else None
    current.paint(rime)

# Glowing rune seam down the robe front.
for z in range(12, 32):
    y = front_surface(body, 0, z)
    if y is not None and not body.vox[(0, y, z)][1]:
        body.vox[(0, y, z)] = (CYAN if z % 3 else CYAN_L, True)

report = model.build()
stats = model.stats()

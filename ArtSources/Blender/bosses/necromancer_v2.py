"""Necromancer v2 — towering grave-lord (Sprint 19.6.2). Needs voxel_boss_builder.py executed in the same namespace.

Silhouette from the 45-60 degree top-down camera: wide tattered robe, broad mantle with skull pauldrons and a fan of
bone spikes behind the hood, tall staff with a glowing green skull lantern in the right hand, raised left hand holding
a green soul orb, three floating skulls with glowing eyes around the body.
Parts: Body (root, pivot at the hips), Head / ArmL / ArmR (children of Body), Staff (child of ArmR, pivot in the hand),
Skull1..3 (root, pivot at the skull centre — orbit procedurally in 19.6.4).
"""

PALETTE = [
    "#140d1e",  # 0 robe black
    "#2a1544",  # 1 robe dark purple
    "#4c247a",  # 2 robe purple
    "#7542a8",  # 3 robe light purple
    "#5e5648",  # 4 bone dark
    "#8e8674",  # 5 bone shade
    "#d6ceba",  # 6 bone
    "#f8f4e6",  # 7 bone pale
    "#2e3240",  # 8 iron dark
    "#5a6276",  # 9 iron
    "#26181e",  # 10 wood dark
    "#422c34",  # 11 wood
    "#146e22",  # 12 green dark glow
    "#24d834",  # 13 green glow
    "#aaff52",  # 14 green pale glow
    "#b08a3c",  # 15 tarnished gold
    "#0a0610",  # 16 void (eye sockets, mouth)
]
ROBE_K, ROBE_D, ROBE, ROBE_L = 0, 1, 2, 3
BONE_D, BONE_S, BONE, BONE_P = 4, 5, 6, 7
IRON_D, IRON, WOOD_D, WOOD = 8, 9, 10, 11
GREEN_D, GREEN, GREEN_P, GOLD, VOID = 12, 13, 14, 15, 16

ROBE_SET = (ROBE_K, ROBE_D, ROBE, ROBE_L)
BONE_SET = (BONE_D, BONE_S, BONE, BONE_P)

model = VoxelModel("NecromancerV2", PALETTE)


def front_surface(part, x, z):
    ys = [p[1] for p in part.vox if p[0] == x and p[2] == z]
    return min(ys) if ys else None


def skull(part, c, r=3.4, eye=GREEN):
    """Skull facing -Y: cranium, cheekbones, jaw, glowing eye sockets, dark nose."""
    cx, cy, cz = c
    part.ellipsoid((cx, cy, cz + 0.5), (r, r * 1.05, r), BONE)
    part.box(round(cx - r * 0.6), round(cx + r * 0.6) - 1, round(cy - r * 0.9), round(cy + r * 0.2), round(cz - r * 1.05), round(cz - r * 0.55), BONE_S)
    mid = cx - 0.5                                               # centre column coordinate (symmetry axis)
    d = r * 0.38
    left, right = math.floor(mid - d), math.ceil(mid + d)
    eyes = [left, right] + ([left - 1, right + 1] if r >= 3.5 else [])
    for ex in eyes:
        for ez in (round(cz), round(cz) + 1):
            y = front_surface(part, ex, ez)
            if y is not None:
                part.vox.pop((ex, y, ez), None)                  # recessed socket, glowing at the back
                part.vox[(ex, y + 1, ez)] = (eye, True)
    nz = round(cz - r * 0.35)
    for nx in ((int(mid),) if mid == int(mid) else (math.floor(mid), math.ceil(mid))):
        y = front_surface(part, nx, nz)
        if y is not None:
            part.vox[(nx, y, nz)] = (VOID, False)


# --- Body: tattered robe, torso, mantle, skull pauldrons, bone collar ----------------------------
body = model.add(Part("Body", (0, 0, 20)))
body.capsule((0, 1, 3), (0, 0, 32), 15, 9, ROBE)                 # flared robe
body.box(-20, 20, -20, 20, -16, -1, carve=True)                  # flat hem at z = 0
body.ellipsoid((0, 0, 38), (11, 8, 9), ROBE)                     # torso
body.ellipsoid((0, 1.5, 45), (18, 10, 5), ROBE_D)                # mantle
body.ellipsoid((0, 4, 41), (16, 8, 7), ROBE_D)                   # mantle drape on the back

# Tattered hem: notches cut into the bottom of the robe.
for x in range(-16, 17):
    for y in range(-16, 17):
        h = _hash(x // 2, y // 2, 0, 3)
        if h < 0.45:
            for z in range(0, 1 + int(h * 9)):
                p = (x, y, z)
                if p in body.vox and body.exposed(p):
                    body.vox.pop(p, None)

# Skull pauldrons with green eyes on both shoulders.
for sx in (-15, 15):
    skull(body, (sx, -1, 47), r=4.6)

# Fan of bone spikes behind the hood (reads from above as a crown of the silhouette).
for bx, tilt, h in ((-13, -9, 13), (-7, -5, 16), (0, 0, 18), (7, 5, 16), (13, 9, 13)):
    body.cone((bx, 6, 45), (bx + tilt, 12, 45 + h), 2.6, BONE)

# Belt with a skull buckle.
for x in range(-12, 13):
    for z in (31, 32):
        y = front_surface(body, x, z)
        if y is not None:
            body.vox[(x, y, z)] = (IRON_D, False)
skull(body, (0, -10, 31.5), r=2.4)

# --- Head: deep hood with a skull face and green eyes --------------------------------------------
head = model.add(Part("Head", (0, -1, 48), parent="Body"))
head.ellipsoid((0, 0, 54), (8, 8.5, 8.5), ROBE_D)
head.capsule((0, 3, 59), (0, 10, 66), 4.5, 1.2, ROBE_D)          # hood tip falls back
head.ellipsoid((0, -9, 53), (5.5, 5, 6.5), carve=True)           # face opening
head.ellipsoid((0, -2.5, 52.5), (5, 5, 5.8), BONE)               # skull face, recessed
for ex in (-3, -2, 1, 2):
    for ez in (53, 54):
        y = front_surface(head, ex, ez)
        if y is not None and head.vox[(ex, y, ez)][0] == BONE:
            head.vox[(ex, y, ez)] = (GREEN_P if ez == 54 else GREEN, True)
for ex in range(-3, 3):
    y = front_surface(head, ex, 49)
    if y is not None and head.vox[(ex, y, 49)][0] == BONE:
        head.vox[(ex, y, 49)] = (VOID if ex % 2 else BONE_P, False)
y = front_surface(head, 0, 51)
if y is not None:
    head.vox[(-1, y, 51)] = (VOID, False)
    head.vox[(0, y, 51)] = (VOID, False)


# --- Arms: wide sleeves with bony hands --------------------------------------------------------
def sleeve(part, shoulder, elbow, cuff, hand):
    part.capsule(shoulder, elbow, 5, 5, ROBE)
    part.capsule(elbow, cuff, 5, 5.8, ROBE)
    part.capsule(cuff, hand, 2.2, 1.6, BONE)
    part.ellipsoid(hand, (2.6, 2.6, 2.6), BONE)


arm_r = model.add(Part("ArmR", (-14, 0, 43), parent="Body"))      # model's right (-X): holds the staff
sleeve(arm_r, (-14, 0, 43), (-19, -5, 34), (-21, -10, 31), (-22, -13, 32))
arm_l = model.add(Part("ArmL", (14, 0, 43), parent="Body"))       # model's left (+X): raised, holds the soul orb
sleeve(arm_l, (14, 0, 43), (21, -3, 49), (23, -7, 56), (23, -10, 59))
arm_l.ellipsoid((23, -11, 64), (3.6, 3.6, 3.6), GREEN, glow=True)
arm_l.ellipsoid((23, -11, 64), (1.8, 1.8, 1.8), GREEN_P, glow=True)
for i, (ox, oz) in enumerate(((-2, 3), (2, 2), (0, -3))):         # bony fingers cradling the orb
    arm_l.capsule((23, -10, 60), (23 + ox, -12, 64 + oz), 0.9, 0.6, BONE)

# --- Staff: long shaft, bone prongs, green skull lantern ---------------------------------------
staff = model.add(Part("Staff", (-22, -13, 32), parent="ArmR"))
staff.box(-23, -22, -14, -13, 2, 58, WOOD)
for z in (18, 36, 52):
    staff.box(-24, -21, -15, -12, z, z + 1, IRON)
skull(staff, (-22.5, -13.5, 61), r=3.4)
for side in (-1, 1):
    staff.capsule((-22.5, -13.5, 57), (-22.5 + side * 5, -13.5, 65), 1.0, 0.8, BONE_S)
    staff.capsule((-22.5 + side * 5, -13.5, 65), (-22.5 + side * 3, -13.5, 71), 0.8, 0.5, BONE_S)
staff.cone((-22.5, -13.5, 65), (-22.5, -13.5, 75), 2.4, GREEN, glow=True)
staff.cone((-22.5, -13.5, 67), (-22.5, -13.5, 74), 1.0, GREEN_P, glow=True)

# --- Floating skulls (orbit in 19.6.4) ---------------------------------------------------------
for i, c in enumerate(((25, -8, 38), (-27, 9, 46), (6, 25, 52))):
    s = model.add(Part(f"Skull{i + 1}", c))
    skull(s, c, r=3.9)
    s.capsule((c[0], c[1] + 2, c[2] - 2), (c[0], c[1] + 6, c[2] - 8), 1.6, 0.5, GREEN_D, glow=True)   # soul wisp


# --- Shading: robe folds and highlights, bone wear --------------------------------------------
def shade(p, v):
    col, glow = v
    if glow:
        return None
    x, y, z = p
    if col in ROBE_SET and col != ROBE_K:
        n = vnoise(x * 1.6, y * 1.6, z * 0.25, 9.0, seed=13)    # soft vertical folds
        c = ROBE_D if n < 0.27 else (ROBE if n < 0.8 else ROBE_L)
        if current.exposed(p, 2, -1):
            c = ROBE_K
        elif current.exposed(p, 2, 1) and n > 0.68:
            c = ROBE_L
        if z < 4 and c != ROBE_K:
            c = ROBE_D
        return (c, False)
    if col in BONE_SET and col != BONE_P:
        n = vnoise(x, y, z, 3.5, seed=29)
        c = BONE_S if n < 0.3 else BONE
        if current.exposed(p, 2, -1):
            c = BONE_D
        elif current.exposed(p, 2, 1) and n > 0.6:
            c = BONE_P
        return (c, False)
    return None


for current in model.parts:
    current.paint(shade)

# Glowing green rune seam down the robe front and a gold hem band.
for z in range(4, 30):
    y = front_surface(body, 0, z)
    if y is not None:
        body.vox[(0, y, z)] = (GREEN if z % 3 else GREEN_P, True)
        body.vox[(-1, y, z)] = (ROBE_K, False)
for p, v in list(body.vox.items()):
    x, y, z = p
    if 5 <= z <= 6 and not v[1] and body.exposed(p) and v[0] in ROBE_SET:
        body.vox[p] = (GOLD, False)
    elif z == 7 and not v[1] and body.exposed(p) and v[0] in ROBE_SET and _hash(x, y, z, 9) < 0.18:
        body.vox[p] = (GREEN, True)                              # rune dots above the hem

# Ribcage visible through the open robe front.
for z in (34, 36, 38, 40):
    for x in range(-5, 5):
        y = front_surface(body, x, z)
        if y is not None:
            body.vox[(x, y, z)] = (BONE if abs(x + 0.5) > 0.6 else BONE_S, False)
    for x in range(-5, 5):
        y = front_surface(body, x, z + 1)
        if y is not None:
            body.vox[(x, y, z + 1)] = (ROBE_K, False)

report = model.build()
stats = model.stats()

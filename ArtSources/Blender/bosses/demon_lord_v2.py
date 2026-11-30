"""Demon Lord v2 — horned infernal tyrant (Sprint 19.6.3). Needs voxel_boss_builder.py executed in the same namespace.

Silhouette from the 45-60 degree top-down camera: huge bat wings swept back and up (they give the model its depth, so
the body never reads as a board in profile), big ivory ram horns, broad armoured shoulders, a molten furnace in the
chest behind an obsidian grate, an obsidian cleaver with a lava edge in the right hand and a fireball in the left palm,
a long tail curling to the side. Skin is dark cooled-lava crimson with glowing cracks; eyes, maw, cracks, the furnace,
wing veins, the blade edge and the fireball sit on the glow material.
Parts: Body (root, pivot at the pelvis), Head (child of Body, pivot in the neck), ArmL / ArmR (children of Body, pivot
in the shoulder), Blade (child of ArmR, pivot in the fist), WingL / WingR (children of Body, pivot at the wing root on
the upper back), Tail (child of Body, pivot at the tailbone), LegL / LegR (root, pivot in the hip — planted feet).
"""

PALETTE = [
    "#100608",  # 0 shadow black-red
    "#280a0e",  # 1 skin darkest
    "#461016",  # 2 skin dark
    "#6c1a1c",  # 3 skin
    "#962a20",  # 4 skin light
    "#c04a28",  # 5 skin highlight
    "#18121a",  # 6 obsidian black
    "#2c2430",  # 7 obsidian
    "#4a3e46",  # 8 obsidian light
    "#7a6248",  # 9 horn dark
    "#c4ac86",  # 10 horn
    "#efe2c4",  # 11 horn pale
    "#4a1424",  # 12 membrane dark
    "#76223a",  # 13 membrane
    "#a03a48",  # 14 membrane light
    "#c42208",  # 15 lava deep (glow)
    "#ff6a12",  # 16 lava orange (glow)
    "#ffb428",  # 17 lava yellow (glow)
    "#fff2b0",  # 18 white-hot (glow)
    "#a8822e",  # 19 gold
    "#5e4418",  # 20 gold dark
    "#08040a",  # 21 void (mouth, sockets)
]
SHADOW, SKIN_K, SKIN_D, SKIN, SKIN_L, SKIN_H = 0, 1, 2, 3, 4, 5
OBS_K, OBS, OBS_L = 6, 7, 8
HORN_D, HORN, HORN_P = 9, 10, 11
MEM_D, MEM, MEM_L = 12, 13, 14
LAVA_D, LAVA, LAVA_Y, LAVA_W = 15, 16, 17, 18
GOLD, GOLD_D, VOID = 19, 20, 21

SKIN_SET = (SKIN_K, SKIN_D, SKIN, SKIN_L, SKIN_H)
OBS_SET = (OBS_K, OBS, OBS_L)
HORN_SET = (HORN_D, HORN, HORN_P)
MEM_SET = (MEM_D, MEM, MEM_L)

model = VoxelModel("DemonLordV2", PALETTE)


def front_surface(part, x, z):
    ys = [p[1] for p in part.vox if p[0] == x and p[2] == z]
    return min(ys) if ys else None


def lerp3(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))


def triangle(part, a, b, c, col, glow=False, thick=2):
    """Fills a flat triangle `thick` voxels thick (along the dominant axis of its normal)."""
    ux, uy, uz = (b[i] - a[i] for i in range(3))
    vx, vy, vz = (c[i] - a[i] for i in range(3))
    n = (uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx)
    axis = max(range(3), key=lambda i: abs(n[i]))
    span = max(math.dist(a, b), math.dist(a, c), math.dist(b, c))
    steps = int(span * 2.5) + 2
    for i in range(steps + 1):
        for j in range(steps + 1 - i):
            s, t = i / steps, j / steps
            p = [a[k] + (b[k] - a[k]) * s + (c[k] - a[k]) * t for k in range(3)]
            q = [math.floor(v) for v in p]
            for d in range(thick):
                r = list(q)
                r[axis] += d
                part.vox[tuple(r)] = (col, glow)


def horn(part, pts, r0, r1):
    """Curved horn along a polyline; pales from a dark base to an ivory tip."""
    segs = len(pts) - 1
    for i in range(segs):
        t0, t1 = i / segs, (i + 1) / segs
        ra, rb = r0 + (r1 - r0) * t0, r0 + (r1 - r0) * t1
        col = HORN_D if t0 < 0.2 else (HORN if t0 < 0.65 else HORN_P)
        part.capsule(pts[i], pts[i + 1], ra, rb, col)


def claw(part, base, tip, r=1.0):
    part.capsule(base, tip, r, 0.4, HORN_P)


# --- Body: pelvis, belly, massive chest, shoulders, loincloth, furnace -------------------------
body = model.add(Part("Body", (0, 0, 24)))
body.ellipsoid((0, 1, 25), (11, 8, 6), SKIN_D)                   # pelvis
body.ellipsoid((0, 0, 32), (10, 7.5, 7), SKIN)                    # belly
body.ellipsoid((0, 0.5, 41), (15, 10, 9), SKIN)                   # chest
body.ellipsoid((0, 3, 48), (10, 7, 5), SKIN)                      # trapezius hump
for sx in (-1, 1):
    body.ellipsoid((sx * 6, -6.5, 43), (6, 4, 4.5), SKIN)        # pectorals
    body.ellipsoid((sx * 16, 1, 46), (7.5, 7.5, 6.5), OBS)        # obsidian pauldron
    body.ellipsoid((sx * 16, 1, 49.5), (6.5, 6.5, 2.5), GOLD)     # gold rim on top of the pauldron
    for k, (dx, dy, h) in enumerate(((2, -2, 9), (6, 2, 7), (1, 5, 8))):
        body.cone((sx * (15 + dx), 1 + dy, 50), (sx * (16 + dx * 1.6), 1 + dy * 1.4, 50 + h), 1.9, OBS_L)
# Spine ridge between the wings: short obsidian spikes with glowing tips.
for i, z in enumerate((30, 35, 40, 45)):
    body.cone((0, 7, z), (0, 13, z + 4), 2.0, OBS)
    body.box(0, 0, 12, 12, z + 3, z + 3, LAVA_Y, glow=True)

# Belt and tattered loincloth (front and back).
for p in [p for p in body.vox if 25 <= p[2] <= 27 and body.exposed(p)]:
    body.vox[p] = (GOLD_D if p[2] == 25 else GOLD, False)
body.box(-4, 3, -10, -8, 12, 25, MEM_D)
body.box(-4, 3, -11, -11, 24, 25, GOLD)
body.box(-5, 4, 8, 10, 12, 25, MEM_D)
for x in range(-5, 5):
    cut = int(_hash(x // 2, 0, 0, 7) * 6)
    for z in range(10, 10 + cut):
        for y in (-10, -9, -8, 8, 9, 10):
            body.vox.pop((x, y, z), None)

# Furnace: the chest opens on a molten core behind an obsidian grate.
body.ellipsoid((0, -10.5, 39.5), (6, 4.5, 5.5), carve=True)
body.ellipsoid((0, -6.5, 39.5), (5.5, 2.5, 5), LAVA, glow=True)
body.ellipsoid((0, -7.5, 39.5), (3.4, 1.6, 3.2), LAVA_Y, glow=True)
body.ellipsoid((0, -8, 39.5), (1.8, 1.0, 1.6), LAVA_W, glow=True)
for z in (36, 40, 44):                                            # horizontal grate bars, sitting in front of the core
    for x in range(-6, 6):
        y = front_surface(body, x, z)
        if y is not None and body.vox[(x, y, z)][1]:
            body.vox[(x, y - 1, z)] = (OBS_K, False)

# --- Head: horned skull-face, glowing eyes and maw ---------------------------------------------
head = model.add(Part("Head", (0, -2, 51), parent="Body"))
head.ellipsoid((0, -4, 56), (6.2, 6, 5.8), SKIN)
head.ellipsoid((0, -7, 52), (4.5, 3.5, 2.5), SKIN_D)              # heavy jaw
head.box(-6, 5, -10, -9, 59, 59, SKIN_K)                          # brow ridge
for ex in (-4, -3, 2, 3):                                         # slanted burning eyes, readable from above
    for ez, col in ((57, LAVA_W if ex in (-3, 2) else LAVA_Y), (56, LAVA_Y)):
        y = front_surface(head, ex, ez)
        if y is not None:
            head.vox[(ex, y, ez)] = (col, True)
    y = front_surface(head, ex, 58)
    if y is not None and ex in (-4, 3):
        head.vox[(ex, y, 58)] = (LAVA, True)
for x in range(-3, 3):                                            # glowing maw with fangs
    y = front_surface(head, x, 52)
    if y is not None:
        head.vox[(x, y, 52)] = (LAVA, True)
        head.vox[(x, y, 51)] = (HORN_P if x in (-3, 2) else LAVA_D, x not in (-3, 2))
for sx in (-1, 1):                                                # great ram horns, sweeping out, up and forward
    horn(head, [(sx * 4, -3, 59), (sx * 10, -1, 61), (sx * 14, 1, 63), (sx * 16, -1, 65), (sx * 15, -5, 67)], 3.2, 1.0)
    horn(head, [(sx * 3, 0, 60), (sx * 5, 5, 62), (sx * 6, 9, 63)], 1.8, 0.6)   # back horns
    head.ellipsoid((sx * 15, -5.5, 67), (1.3, 1.3, 1.3), LAVA_Y, glow=True)        # ember tips


# --- Arms: muscular, obsidian bracers, claws ---------------------------------------------------
def arm(part, shoulder, elbow, wrist, side):
    part.capsule(shoulder, elbow, 4.6, 4.0, SKIN)
    part.capsule(elbow, wrist, 4.0, 4.6, SKIN)
    a = lerp3(elbow, wrist, 0.35)
    b = lerp3(elbow, wrist, 0.85)
    part.capsule(a, b, 5.0, 5.2, OBS)                             # bracer
    part.ellipsoid(lerp3(a, b, 0.5), (5.6, 5.6, 1.4), GOLD)
    part.cone(lerp3(a, b, 0.4), (a[0] + side * 7, a[1] + 3, a[2] + 2), 1.6, OBS_L)   # elbow spike outward


arm_r = model.add(Part("ArmR", (-17, 1, 45), parent="Body"))     # model's right (-X): holds the cleaver
arm(arm_r, (-17, 1, 45), (-21, -1, 34), (-22, -7, 25), -1)
arm_r.ellipsoid((-22, -8, 21.5), (3.6, 3.6, 3.6), SKIN)           # fist around the grip

arm_l = model.add(Part("ArmL", (17, 1, 45), parent="Body"))      # model's left (+X): fireball in the palm
arm(arm_l, (17, 1, 45), (21, -1, 34), (22, -10, 30), 1)
arm_l.ellipsoid((22, -12.5, 30), (3.8, 3.4, 2.4), SKIN)           # palm up
for fx in (-2.5, 0, 2.5):
    claw(arm_l, (22 + fx, -15, 31), (22 + fx * 1.3, -17, 35))
claw(arm_l, (19, -12, 31), (17.5, -14, 35))
arm_l.ellipsoid((22, -14, 36), (3.8, 3.8, 3.8), LAVA, glow=True)  # fireball
arm_l.ellipsoid((22, -14.5, 36.5), (2.2, 2.2, 2.2), LAVA_W, glow=True)
arm_l.cone((22, -14, 38), (22, -13, 44), 2.4, LAVA_Y, glow=True)  # flame licking upwards

# --- Blade: broad obsidian cleaver with a molten edge, held point-down, flat side to the front ----
blade = model.add(Part("Blade", (-22, -8, 21), parent="ArmR"))
blade.box(-23, -22, -9, -8, 17, 27, OBS_K)                        # grip
blade.box(-24, -21, -10, -7, 27, 28, GOLD)                        # pommel
blade.box(-27, -15, -10, -7, 15, 16, GOLD)                        # crossguard
blade.cone((-27, -9, 15.5), (-29.5, -9, 19), 1.4, GOLD_D)           # hooked guard ends
blade.cone((-15, -9, 15.5), (-13, -9, 19), 1.4, GOLD_D)
for z in range(1, 15):
    t = (14 - z) / 13.0                                           # 0 under the guard, 1 at the tip end
    x1 = -18                                                      # straight spine on the inner side
    x0 = -24 - round(3.5 * math.sin(math.pi * min(1.0, t * 1.15) * 0.85))   # belly of the cleaver bulges outward
    if z <= 4:
        x0 += (5 - z) * 2                                         # diagonal cut up to the point at the spine
    y0 = -10 - int(t * 3)                                         # leans forward
    for x in range(x0, x1 + 1):
        blade.box(x, x, y0, y0 + 1, z, z, OBS_L if vnoise(x, 0, z, 3.0, seed=91) > 0.68 else OBS)
    notch = z % 3 == 0
    ex = x0 - (0 if notch else 1)
    blade.box(ex, ex, y0, y0 + 1, z, z, LAVA, glow=True)          # serrated molten edge
    if not notch:
        blade.box(ex + 1, ex + 1, y0 - 1, y0 - 1, z, z, LAVA_D, glow=True)
    if z > 3:
        blade.box(-21, -21, y0 - 1, y0 - 1, z, z, LAVA_Y, glow=True)   # fuller
    blade.box(x1, x1, y0 - 1, y0 + 1, z, z, OBS_K)                # thick spine


# --- Wings: bone arm + fingers, membrane between them, scalloped trailing edge ---------------
def wing(part, side):
    s = side
    root = (s * 7, 7, 47)
    elbow = (s * 16, 11, 60)
    wrist = (s * 24, 15, 62)
    top = (s * 26, 13, 68)                                        # wing claw
    fingers = [(s * 29, 19, 50), (s * 27, 24, 38), (s * 20, 24, 30), (s * 11, 17, 34)]
    part.capsule(root, elbow, 2.6, 2.2, OBS)
    part.capsule(elbow, wrist, 2.2, 2.0, OBS)
    part.capsule(wrist, top, 1.6, 0.6, HORN_P)
    for f in fingers:
        part.capsule(wrist, f, 1.4, 0.8, OBS)
    for i in range(len(fingers) - 1):
        triangle(part, wrist, fingers[i], fingers[i + 1], MEM)
    triangle(part, wrist, fingers[-1], root, MEM)
    triangle(part, root, elbow, wrist, MEM)
    triangle(part, wrist, top, fingers[0], MEM)
    for i in range(len(fingers) - 1):                             # scalloped trailing edge
        a, b = fingers[i], fingers[i + 1]
        mid = lerp3(a, b, 0.5)
        notch = lerp3(mid, wrist, -0.05)
        r = math.dist(a, b) * 0.26
        part.ellipsoid(notch, (r, r, r), carve=True)
    for f in fingers:                                             # re-grow the finger tips after carving
        part.capsule(lerp3(wrist, f, 0.7), f, 1.0, 0.8, OBS)
        claw(part, f, lerp3(wrist, f, 1.12), 0.9)
    for f in fingers[:3]:                                         # glowing veins beside the fingers, both faces
        for k in range(5, 18):
            p = lerp3(wrist, f, k / 20.0)
            for dy in (-2, 2):
                q = (math.floor(p[0]), math.floor(p[1]) + dy, math.floor(p[2]) + 2)
                if q in part.vox and part.vox[q][0] in MEM_SET and part.exposed(q):
                    part.vox[q] = (LAVA_D if k % 3 else LAVA, True)


wing_l = model.add(Part("WingL", (7, 7, 46), parent="Body"))
wing(wing_l, 1)
wing_r = model.add(Part("WingR", (-7, 7, 46), parent="Body"))
wing(wing_r, -1)

# --- Tail: thick, curls to the model's left, spade tip with a glowing core --------------------
tail = model.add(Part("Tail", (0, 8, 24), parent="Body"))
pts = [(0, 8, 24), (0, 15, 17), (3, 22, 10), (9, 27, 5), (16, 27, 3)]
radii = [3.6, 3.0, 2.4, 1.8, 1.3]
for i in range(len(pts) - 1):
    tail.capsule(pts[i], pts[i + 1], radii[i], radii[i + 1], SKIN)
triangle(tail, (15, 25, 3), (22, 23, 3), (17, 31, 3), OBS, thick=2)  # spade
triangle(tail, (15, 25, 3), (22, 23, 3), (24, 30, 3), OBS, thick=2)
tail.box(19, 20, 26, 27, 5, 5, LAVA_Y, glow=True)

# --- Legs: digitigrade, obsidian greaves, cloven hooves ---------------------------------------
leg = Part("LegL", (8, 1, 24))
leg.capsule((8, 1, 24), (10, -4, 14), 5.2, 4.2, SKIN)              # thigh
leg.capsule((10, -4, 14), (10, 2, 6), 3.8, 3.0, SKIN)              # shin bends back
leg.capsule((10, 2, 6), (10, -1, 2), 3.0, 2.8, SKIN_D)             # ankle
leg.capsule((10, -3, 13), (10, 1, 7), 4.4, 3.6, OBS)               # greave
leg.cone((10, -6, 14), (11, -10, 16), 1.8, OBS_L)                  # knee spike
leg.box(7, 13, -5, 2, 0, 2, OBS_K)                                 # hoof
leg.box(10, 10, -5, -2, 0, 2, carve=True)                          # cloven
model.add(leg)
model.add(leg.mirrored("LegR"))


# --- Shading: cooled-lava skin with molten cracks ---------------------------------------------
def shade(p, v):
    col, glow = v
    if glow:
        return None
    x, y, z = p
    if col in SKIN_SET:
        n = vnoise(x, y, z, 4.0, seed=61)
        c = SKIN_D if n < 0.28 else (SKIN if n < 0.75 else SKIN_L)
        if current.exposed(p, 2, -1):
            c = SKIN_K
        elif current.exposed(p, 2, 1) and n > 0.55:
            c = SKIN_H if n > 0.78 else SKIN_L
        return (c, False)
    if col in OBS_SET and col != OBS_K:
        n = vnoise(x, y, z, 3.0, seed=67)
        c = OBS if n < 0.7 else OBS_L
        if current.exposed(p, 2, -1):
            c = OBS_K
        return (c, False)
    if col in MEM_SET:
        n = vnoise(x, y, z, 5.0, seed=71)
        c = MEM_D if n < 0.3 else (MEM if n < 0.78 else MEM_L)
        return (c, False)
    if col in (HORN, HORN_D):
        n = vnoise(x, y, z, 2.0, seed=73)
        if current.exposed(p, 2, -1):
            return (HORN_D, False)
        if n > 0.7:
            return (HORN_P if col == HORN else HORN, False)
        return None
    return None


for current in model.parts:
    current.paint(shade)

# Molten cracks: ridged noise on exposed skin, white-hot in the middle of the widest seams.
for current in (body, arm_l, arm_r, tail, model.part("LegL"), model.part("LegR")):
    def crack(p, v):
        col, glow = v
        if glow or col not in SKIN_SET or not current.exposed(p):
            return None
        x, y, z = p
        n = vnoise(x, y, z * 0.8, 8.5, seed=83)
        d = abs(n - 0.5)
        if d < 0.012:
            return (LAVA_Y, True)
        if d < 0.028:
            return (LAVA, True)
        return None
    current.paint(crack)

report = model.build()
stats = model.stats()

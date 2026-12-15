"""21.20f: Dragon Whelp v2 - a small fire dragon that flies over the arena and drops fire on enemies.

Run after voxel_boss_builder.py in the same namespace (see tools/dragon_whelp_v2_build.py):

    model = ns["build_model"]()   # VoxelModel "DragonWhelp" with parts Body, LeftWing, RightWing

The game sees it from above at about 3.3 m over the floor, so the silhouette is carried by wide bat wings with a
light membrane and dark bones, a long tail and horns; the body is amber, the belly cream. Fire colours only:
no red, red is reserved for danger. Eyes and a throat ember glow.

Blender axes: -Y is the front (the head), Z up. The model is centred on the body: pivot (0, 0, 6).
The wings are separate parts with pivots at the shoulders, so Unity flaps them around the body's long axis.
"""

MODEL_VOXEL = 0.05

PALETTE = [
    "#d9772a",  # 0 body
    "#f0973c",  # 1 body light (top)
    "#a8551f",  # 2 body dark (patches, sides)
    "#f2cf86",  # 3 belly
    "#d6a660",  # 4 belly shade
    "#f5a85a",  # 5 membrane
    "#de8440",  # 6 membrane dark (near the trailing edge)
    "#6e3618",  # 7 bone, spines, claws
    "#f4e2b6",  # 8 horn
    "#ffe56a",  # 9 eye (glow)
    "#ffb43c",  # 10 throat ember (glow)
]
BODY, BODY_LT, BODY_DK, BELLY, BELLY_DK, MEMBRANE, MEMBRANE_DK, BONE, HORN, EYE, EMBER = range(len(PALETTE))

BODY_PIVOT = (0.0, 0.0, 6.0)
SHOULDER = (3.0, -2.0, 8.0)          # left wing pivot (+X is the dragon's left in Blender, mirrored for the right)
WING_SPAN = 22                        # voxels from the shoulder to the wing tip
WING_DIHEDRAL = 0.12                  # z rise per voxel along the span

# Wing outline in (x, y) voxels: leading edge from the shoulder over the wrist to the tip, then the scalloped
# trailing edge between the finger tips back to the body.
SPAN_SCALE = 0.8                     # the outline below is drawn for a 22-voxel span; the whelp's is shorter


def _span(points):
    return [(SHOULDER[0] + (x - SHOULDER[0]) * SPAN_SCALE, y) for x, y in points]


WING_OUTLINE = _span([
    (3.0, -3.0), (9.0, -5.2), (14.0, -6.0), (19.5, -4.2), (25.0, -1.0),
    (24.0, 5.0), (21.0, 4.6), (18.5, 8.6), (15.5, 6.4), (12.5, 9.6), (9.5, 6.8), (6.5, 8.4), (3.0, 5.0),
])
WRIST = _span([(14.0, -5.6)])[0]
FINGER_TIPS = _span([(25.0, -1.0), (24.0, 5.0), (18.5, 8.6), (12.5, 9.6), (6.5, 8.4)])


def _inside(poly, x, y):
    inside = False
    j = len(poly) - 1
    for i in range(len(poly)):
        xi, yi = poly[i]
        xj, yj = poly[j]
        if (yi > y) != (yj > y) and x < (xj - xi) * (y - yi) / (yj - yi) + xi:
            inside = not inside
        j = i
    return inside


def _wing_z(x):
    return SHOULDER[2] + (x - SHOULDER[0]) * WING_DIHEDRAL


def build_wing(part):
    # Membrane: one voxel thick, rising with the dihedral.
    for x in range(2, 27):
        for y in range(-8, 12):
            cx, cy = x + 0.5, y + 0.5
            if _inside(WING_OUTLINE, cx, cy):
                z = int(round(_wing_z(cx)))
                trailing = cy > 3.0 + 0.12 * (cx - 3.0)
                part.vox[(x, y, z)] = (MEMBRANE_DK if trailing else MEMBRANE, False)
    # Arm and fingers: thicker bones on top of the membrane.
    sz = _wing_z(SHOULDER[0]) + 0.6
    wz = _wing_z(WRIST[0]) + 0.6
    part.capsule((SHOULDER[0], SHOULDER[1] - 1.0, sz), (WRIST[0], WRIST[1], wz), 1.05, 0.85, BONE)
    for tx, ty in FINGER_TIPS:
        part.capsule((WRIST[0], WRIST[1], wz), (tx, ty, _wing_z(tx) + 0.4), 0.6, 0.4, BONE)
    # A small claw at the wrist.
    part.cone((WRIST[0], WRIST[1], wz), (WRIST[0] + 0.5, WRIST[1] - 2.2, wz + 0.4), 0.7, HORN)


def build_body(part, vnoise):
    # Torso, chest and neck.
    part.ellipsoid((0.0, 0.5, 6.0), (3.9, 6.4, 3.2), BODY)
    part.capsule((0.0, -4.5, 6.8), (0.0, -9.0, 8.8), 2.9, 2.2, BODY)
    # Head with a short snout and a jaw.
    part.ellipsoid((0.0, -11.2, 9.6), (2.7, 3.0, 2.4), BODY)
    part.ellipsoid((0.0, -14.2, 9.0), (1.8, 2.3, 1.5), BODY)
    part.box(-1, 0, -16, -15, 8, 9, BODY)
    # Horns sweeping back.
    for s in (-1, 1):
        part.capsule((s * 1.6, -10.6, 11.4), (s * 2.4, -7.6, 13.8), 0.85, 0.4, HORN)
    # Tail: three tapering segments with a flat spade at the tip.
    part.capsule((0.0, 5.5, 5.8), (0.0, 10.5, 5.2), 2.2, 1.5, BODY)
    part.capsule((0.0, 10.5, 5.2), (0.6, 15.5, 6.2), 1.5, 0.9, BODY)
    part.capsule((0.6, 15.5, 6.2), (1.4, 18.5, 6.8), 0.9, 0.6, BODY)
    part.ellipsoid((1.6, 19.6, 6.8), (2.2, 1.6, 0.7), BODY_DK)
    # Legs tucked under the body.
    for s in (-1, 1):
        part.ellipsoid((s * 2.4, -2.2, 3.6), (1.2, 1.6, 1.6), BODY)
        part.ellipsoid((s * 2.4, 4.2, 3.4), (1.3, 1.8, 1.6), BODY)
        part.box(int(s * 2.4) - (1 if s < 0 else 0), int(s * 2.4) - (1 if s < 0 else 0), -3, -3, 2, 2, BONE)
        part.box(int(s * 2.4) - (1 if s < 0 else 0), int(s * 2.4) - (1 if s < 0 else 0), 3, 3, 2, 2, BONE)

    # Paint: light top, cream belly, darker patches on the sides; 3-4 discrete tones.
    def paint(p, v):
        col, glow = v
        if col in (HORN, BONE):
            return None
        x, y, z = p
        top = part.exposed(p, 2, 1)
        bottom = part.exposed(p, 2, -1)
        if bottom and y < 12:
            return (BELLY_DK if vnoise(x, y, z, 3.0, 7) > 0.62 else BELLY, False)
        if top:
            return (BODY_LT if col != BODY_DK else BODY, False)
        if col == BODY and vnoise(x, y, z, 2.5, 3) > 0.7:
            return (BODY_DK, False)
        return None

    part.paint(paint)

    # Low back spines along the ridge, from the neck to the tail.
    for y in range(-8, 16, 4):
        top_z = max((z for (x, yy, z) in part.vox if x in (-1, 0) and yy == y), default=None)
        if top_z is None:
            continue
        part.box(-1, 0, y, y, top_z + 1, top_z + 1, BODY_DK)

    # Glowing eyes and a throat ember: they read at night.
    for s in (-1, 1):
        ex = 2 if s > 0 else -3
        part.box(ex, ex, -13, -12, 10, 10, EYE, glow=True)
    for (x, y, z) in list(part.vox):
        if -9 <= y <= -6 and z <= 7 and part.exposed((x, y, z), 2, -1) and abs(x + 0.5) < 1.6:
            part.vox[(x, y, z)] = (EMBER, True)


def build_model():
    model = VoxelModel("DragonWhelp", PALETTE)
    body = model.add(Part("Body", BODY_PIVOT))
    build_body(body, vnoise)
    left = model.add(Part("LeftWing", SHOULDER, parent="Body"))
    build_wing(left)
    model.add(left.mirrored("RightWing", parent="Body"))
    return model

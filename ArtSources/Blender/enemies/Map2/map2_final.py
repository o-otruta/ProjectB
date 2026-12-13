"""Poison Swamp enemies picked by the author on 13.12.2026 (Sprint 22.5a3), with their animation frames.
Needs voxel_boss_builder.py, enemies/slimes.py and map2_enemies.py (palettes, helpers) in the same namespace:

    ns = {}
    exec(open(r"<repo>/ArtSources/Blender/voxel_boss_builder.py", encoding="utf-8").read(), ns)
    exec(open(r"<repo>/ArtSources/Blender/enemies/slimes.py", encoding="utf-8").read(), ns)
    exec(open(r"<repo>/ArtSources/Blender/enemies/Map2/map2_enemies.py", encoding="utf-8").read(), ns)
    exec(open(r"<repo>/ArtSources/Blender/enemies/Map2/map2_final.py", encoding="utf-8").read(), ns)
    models = ns["build_final_models"]()     # {"ToxicSlime": VoxelModel, ..., "BoneArrow": VoxelModel}

Picks (variant -> final name): ToxicSlime_A -> ToxicSlime, SwampZombie_B -> SwampZombie, BloatedCorpse_B ->
BloatedCorpse, SkeletonArcher_A -> SkeletonArcher, BogWitch_B -> BogWitch, BoneGolem_A + BoneGolemCore_B -> BoneGolem
(parts Shell_* and Core_*, like SiegeGolemite).

Frames (one Part each, all pivoted at the ground centre; exported as <Name>_<Frame>.obj like the current models):
- every model: Idle, Walk_00..03 (VoxelMeshAnimator: idleMesh + frames). Walkers: contact (left foot forward) ->
  passing (right foot lifted, body up 1 voxel) -> contact (right forward) -> passing. ToxicSlime: the slimes.py hop.
  BogWitch: the hem sways like the goblin shaman's. BoneGolem core: the four legs step in diagonal pairs.
- SwampZombie Attack_00..01 (the huge arm raised, then slammed down in front), BloatedCorpse Spit_00..01 (head pulled
  back, then thrust forward with a jet of poison) and Attack_00..01 (a punch), SkeletonArcher Shoot_00..01 (full draw,
  release; Idle is the half-drawn aim and Walk carries the bow unstrung), BogWitch Cast_00..01 (orb raised, then
  thrust forward).
- BoneArrow: the archer's arrow, 1.0 m, pivot at its centre, pointing forward (-Y here, +Z in Unity); the head glows
  ghost cyan so it reads on the dark floor.
The toxic slime keeps its own slime palette (TOXIC_A); the rest share MAP2.
"""

import math

# (left leg dy, dz), (right leg dy, dz), body bob, arm swing. "Left" = the model's left = +X side here
# (the model faces -Y). dy < 0 is forward.
GAIT = {
    "Idle": ((0, 0), (0, 0), 0, 0),
    "Walk_00": ((-1, 0), (1, 0), 0, 1),
    "Walk_01": ((0, 0), (0, 1), 1, 0),
    "Walk_02": ((1, 0), (-1, 0), 0, -1),
    "Walk_03": ((0, 1), (0, 0), 1, 0),
}
WALK = ["Idle", "Walk_00", "Walk_01", "Walk_02", "Walk_03"]


def merge(dst, src, dx=0, dy=0, dz=0):
    for (x, y, z), v in src.vox.items():
        dst.vox[(x + dx, y + dy, z + dz)] = v


def legs(p, xl, xr, hip, gait, leg, foot, depth=(-1, 0), foot_front=1):
    """Two legs: xl / xr = (x0, x1) of the left (+X) and right (-X) leg; hip = first torso row."""
    (ldy, ldz), (rdy, rdz), bob, _ = gait
    for (x0, x1), dy, dz in ((xl, ldy, ldz), (xr, rdy, rdz)):
        B(p, x0, x1, depth[0] + dy, depth[1] + dy, dz, hip + bob - 1, leg)
        B(p, x0, x1, depth[0] + dy - foot_front, depth[1] + dy, dz, dz, foot)


def fill_to_floor(p, col, bob):
    """A staff foot must not float above the floor when the body bobs."""
    if bob <= 0:
        return
    for q in [q for q in p.vox if q[2] == bob and p.vox[q][0] == C[col]]:
        for z in range(0, bob):
            p.vox[(q[0], q[1], z)] = (C[col], False)


# ---------------------------------------------------------------------------------------------------------
def toxic_slime(frame):
    sw, sh, lift = HOP[frame]
    p = Part(frame, (0, 0, 0))
    rx, ry, h = 6.0 * sw, 5.6 * sw, 9.6 * sh
    add_blob(p, 0, 0, rx, ry, h, lift)
    shade_jelly(p, lift, h, seed=11)
    face(p, lift + int(round(h * 0.42)), eye_dx=1, eye_w=2, eye_h=3 if sh >= 0.95 else 2)
    for bx, by, rise in ((2, 0, 1), (-4, 1, 0), (0, 3, 0), (-1, -2, 0)):
        for x in (int(round(bx * sw)), int(round(bx * sw)) + 1):
            for y in (int(round(by * sw)), int(round(by * sw)) + 1):
                z = _surface_top(p, x, y)
                if z is not None:
                    p.vox[(x, y, z + rise)] = (CORE, True)
    if lift == 0:
        for x, y in ((-7, -1), (-7, 0), (6, 1), (6, 2), (-2, -6), (3, -6), (4, 5), (-4, 5)):
            p.vox[(int(round(x * sw)), int(round(y * sw)), 0)] = (DARK, False)
    return p


# ---------------------------------------------------------------------------------------------------------
def _zombie_body(u):
    """Variant B's torso, hump, mud, moss, head, mushrooms and cattails (no arms)."""
    u.ellipsoid((0.0, 0.3, 9.0), (6.0, 3.9, 4.6), C["zs"])
    u.ellipsoid((0.0, 1.8, 12.0), (5.2, 3.6, 3.4), C["zs"])

    def mud(q, v):
        x, y, z = q
        edge = 7 + (1 if vnoise(x, y, 0, scale=2.5, seed=5) > 0.5 else 0)
        return (C["pe"], False) if z <= edge else None

    u.paint(mud)
    for x in (-5, -1, 4):
        V(u, x, -4, 5, "pe_d")
    tops = {}
    for (x, y, z) in u.vox:
        tops[(x, y)] = max(tops.get((x, y), -1), z)
    for (x, y), z in tops.items():
        if z >= 12 and vnoise(x, y, 0, scale=3.0, seed=9) > 0.38:
            u.vox[(x, y, z)] = (C["mo"], False)
            if z >= 14 and vnoise(x, y, 1, scale=2.0, seed=4) > 0.7:
                u.vox[(x, y, z + 1)] = (C["mo"], False)
    for x, y in ((-6, 0), (5, 1), (-3, -3), (3, -3)):
        z = column_top(u, x, y)
        if z is not None:
            B(u, x, x, y, y, z - 3, z - 1, "mo_d")
    B(u, -2, 1, -7, -4, 9, 12, "zs")
    V(u, -2, -7, 11, "eye", True); V(u, 1, -7, 11, "eye", True)
    B(u, -1, 0, -7, -7, 9, 9, "mouth")
    V(u, -2, -7, 9, "bo_h"); V(u, 1, -7, 9, "bo_h")
    B(u, -2, 1, -7, -7, 12, 12, "zs_d")
    z = column_top(u, 4, 0)
    V(u, 4, 0, z + 1, "bo_d")
    B(u, 3, 5, -1, 1, z + 2, z + 2, "bo_l")
    z = column_top(u, 4, 2)
    V(u, 4, 2, z + 1, "bo_d")
    B(u, 4, 5, 2, 3, z + 2, z + 2, "bo_l")
    for x, y, h in ((-3, 3, 5), (-1, 4, 4)):
        z = column_top(u, x, y)
        B(u, x, x, y, y, z + 1, z + h, "mo_l")
        B(u, x, x, y, y, z + h + 1, z + h + 2, "wo_d")


def swamp_zombie(frame):
    p = Part(frame, (0, 0, 0))
    gait = GAIT.get(frame, GAIT["Idle"])
    lean = 0
    if frame == "Attack_00":
        gait = ((0, 0), (1, 0), 0, 0)
    elif frame == "Attack_01":
        gait = ((-1, 0), (1, 0), 0, 0)
        lean = -1
    bob, swing = gait[2], gait[3]
    legs(p, (2, 4), (-5, -3), 5, gait, leg="pe_d", foot="zs_d", depth=(-1, 1))
    u = Part("u", (0, 0, 0))
    _zombie_body(u)
    # small left arm reaching forward, swinging with the steps
    B(u, 6, 7, -3 - swing, -1 - swing, 9, 11, "zs")
    B(u, 6, 7, -7 - swing, -4 - swing, 9, 10, "zs")
    V(u, 6, -8 - swing, 9, "zs_l"); V(u, 7, -8 - swing, 10, "zs_l")
    # the huge right arm: hanging with the fist dragging, raised, slammed down in front
    if frame == "Attack_00":
        B(u, -9, -7, -1, 2, 12, 16, "zs")
        B(u, -10, -7, 0, 3, 16, 20, "zs")
        B(u, -11, -6, 0, 4, 20, 23, "zs_l")
        for y in (0, 2, 4):
            V(u, -11, y, 20, "zs_d")
    elif frame == "Attack_01":
        B(u, -9, -7, -6, -1, 9, 12, "zs")
        B(u, -10, -7, -10, -6, 4, 9, "zs")
        B(u, -11, -6, -13, -8, 0, 3, "zs_l")
        for y in (-13, -11, -9):
            V(u, -11, y, 3, "zs_d")
    else:
        s = swing
        B(u, -9, -7, -2 + s, 1 + s, 8, 13, "zs")
        B(u, -10, -7, -3 + s, 1 + s, 3, 8, "zs")
        B(u, -11, -6, -4 + s, 1 + s, 0, 3, "zs_l")
        for y in (-4, -2, 0):
            V(u, -11, y + s, 3, "zs_d")
    merge(p, u, 0, lean, bob)
    # the dragging fist stays on the floor when the body bobs
    if bob and not frame.startswith("Attack"):
        for q in [q for q in p.vox if q[2] == bob and p.vox[q][0] == C["zs_l"] and q[0] <= -6]:
            p.vox[(q[0], q[1], 0)] = (C["zs_l"], False)
    top_light(p)
    return p


# ---------------------------------------------------------------------------------------------------------
def bloated_corpse(frame):
    p = Part(frame, (0, 0, 0))
    gait = GAIT.get(frame, GAIT["Idle"])
    lean, head, arm = 0, "hang", "dangle"
    if frame == "Spit_00":
        lean, head = 1, "back"
    elif frame == "Spit_01":
        gait = ((-1, 0), (1, 0), 0, 0)
        lean, head = -1, "spit"
    elif frame == "Attack_00":
        gait = ((0, 0), (1, 0), 0, 0)
        arm = "raised"
    elif frame == "Attack_01":
        gait = ((-1, 0), (1, 0), 0, 0)
        lean, arm = -1, "swing"
    bob, swing = gait[2], gait[3]
    legs(p, (1, 2), (-3, -2), 4, gait, leg="zs_d", foot="zs")
    u = Part("u", (0, 0, 0))
    B(u, -3, 2, -2, 2, 3, 4, "pe")                  # loincloth
    u.ellipsoid((0.0, -0.5, 7.2), (4.6, 4.4, 4.2), C["bl"])
    u.ellipsoid((0.0, 2.0, 10.5), (4.2, 3.6, 3.2), C["bl"])

    def shade(q, v):
        if v[1]:
            return None
        return (C["bl_d"], False) if q[2] <= 4 else None

    u.paint(shade)
    for z in range(5, 10):
        paint_front(u, [(-1, z)], "pupil")
        if z % 2:
            paint_front(u, [(-2, z), (0, z)], "pupil")
    blister(u, -2.2, 2.5, 13.2, 1.7)
    blister(u, 2.2, 1.5, 13.0, 1.6)
    blister(u, 0.0, 4.6, 11.4, 1.4)
    if head == "back":
        # head pulled back and up, cheeks puffed with the poison it is about to spit
        B(u, -1, 0, -5, -4, 10, 11, "zs")
        B(u, -2, 1, -6, -3, 11, 14, "zs")
        V(u, -2, -6, 13, "eye", True); V(u, 1, -6, 13, "eye", True)
        V(u, -3, -5, 12, "zs_l"); V(u, 2, -5, 12, "zs_l")
        B(u, -1, 0, -6, -6, 11, 11, "zs_d")
    elif head == "spit":
        # head thrust forward, jaw dropped, a jet of poison arcing down in front
        B(u, -1, 0, -6, -5, 9, 10, "zs")
        B(u, -2, 1, -9, -6, 8, 11, "zs")
        V(u, -2, -9, 10, "eye", True); V(u, 1, -9, 10, "eye", True)
        B(u, -1, 0, -9, -9, 8, 9, "mouth")
        B(u, -2, 1, -9, -7, 7, 7, "zs_d")
        for x, y, z, col in ((-1, -10, 9, "po_l"), (0, -10, 8, "po_l"), (-1, -11, 8, "po_h"), (0, -11, 9, "po_l"),
                             (-1, -12, 7, "po"), (0, -12, 8, "po_l"), (-1, -13, 6, "po"), (0, -13, 7, "po"),
                             (-1, -14, 5, "po"), (0, -14, 5, "po_d"), (1, -13, 6, "po_d"), (-2, -12, 7, "po_d")):
            V(u, x, y, z, col, True)
    else:
        B(u, -2, 1, -7, -4, 8, 11, "zs")
        V(u, -2, -7, 10, "eye", True); V(u, 1, -7, 10, "eye", True)
        B(u, -1, 0, -7, -7, 8, 8, "mouth")
        V(u, -1, -8, 8, "po_l", True); V(u, 0, -9, 9, "po_l", True); V(u, -1, -9, 10, "po", True)
    # arms: the left one always dangles; the right one dangles, winds up or punches
    B(u, 4, 5, -3 - swing, -2 - swing, 3, 9, "zs")
    B(u, 4, 5, -4 - swing, -2 - swing, 2, 2, "zs_l")
    if arm == "raised":
        B(u, -6, -5, -1, 1, 9, 14, "zs")
        B(u, -6, -5, 0, 2, 15, 16, "zs_l")
    elif arm == "swing":
        B(u, -6, -5, -8, -2, 8, 9, "zs")
        B(u, -6, -5, -10, -9, 8, 9, "zs_l")
    else:
        B(u, -6, -5, -3 + swing, -2 + swing, 3, 9, "zs")
        B(u, -6, -5, -4 + swing, -2 + swing, 2, 2, "zs_l")
    merge(p, u, 0, lean, bob)
    top_light(p)
    return p


# ---------------------------------------------------------------------------------------------------------
def _archer_bow(u, za, draw=None):
    """The bow canted almost flat in front: tips at y = -6, grip at y = -8. draw = y of the drawing hand, or None
    for a straight string between the tips."""
    pts = []
    for x in range(-6, 7):
        t = (x + 0.5) / 6.5
        y = -6 - int(round(2.2 * math.cos(t * math.pi / 2)))
        z = za + (1 if x > 3 else 0) - (1 if x < -4 else 0)
        pts.append((x, y, z))
        V(u, x, y, z, "wo_l")
        V(u, x, y, z + 1, "wo")
    for x, y, z in (pts[0], pts[-1]):
        V(u, x, y + 1, z, "wo_d")
    if draw is None:
        ys = max(pts[0][1], pts[-1][1]) + 1
        for x in range(pts[0][0] + 1, pts[-1][0]):
            V(u, x, ys, za, "bo_h")
    else:
        for (x0, y0, _z0) in (pts[0], pts[-1]):
            n = 8
            for i in range(1, n):
                t = i / n
                V(u, int(round(x0 * (1 - t))), int(round(y0 + 1 + (draw - y0 - 1) * t)), za, "bo_h")


def _archer_arrow(u, za, tail):
    B(u, 0, 0, tail - 8, tail, za + 1, za + 1, "wo_l")
    B(u, 0, 0, tail - 10, tail - 9, za + 1, za + 1, "ir_l")
    V(u, -1, tail - 9, za + 1, "ir_l"); V(u, 1, tail - 9, za + 1, "ir_l")
    V(u, -1, tail, za + 1, "bo_h"); V(u, 1, tail, za + 1, "bo_h")


def skeleton_archer(frame):
    p = Part(frame, (0, 0, 0))
    gait = GAIT.get(frame, GAIT["Idle"])
    if frame.startswith("Shoot"):
        gait = ((-1, 0), (1, 0), 0, 0)
    (ldy, ldz), (rdy, rdz), bob, swing = gait
    for x, dy, dz in ((1, ldy, ldz), (-2, rdy, rdz)):
        B(p, x, x, dy, dy, dz + 1, 5 + bob, "bo")
        V(p, x, dy - 1, dz + 3, "bo_d")
        B(p, x, x, dy - 2, dy, dz, dz, "bo")
    u = Part("u", (0, 0, 0))
    zs = skeleton_frame(u, legs=False)
    B(u, -3, 2, 1, 2, 5, zs, "pe_l")
    for x in (-3, -1, 1):
        carve(u, x, x, 1, 2, 5, 5)
    carve(u, 2, 2, 1, 2, 5, 6)
    if swing:
        for x in (-2, 0, 2):                          # the cape's hem flutters with the steps
            carve(u, x, x, 1, 2, 5, 5)
    B(u, -3, 2, -2, 2, zs + 1, zs + 5, "pe_l")
    skull(u, -2, -3, zs + 1)
    B(u, -3, 2, -3, -3, zs + 5, zs + 5, "pe_l")
    S(u, 2, 2, -3, -3, zs + 1, zs + 4, "pe_l")
    B(u, -2, 1, -1, 1, zs + 6, zs + 6, "pe_l")
    V(u, -1, 2, zs + 6, "pe_l"); V(u, -1, 3, zs + 5, "pe")
    B(u, 1, 2, 3, 4, zs - 3, zs + 2, "wo_d")
    V(u, 1, 3, zs + 3, "bo_h"); V(u, 2, 4, zs + 4, "bo_h"); V(u, 2, 3, zs + 3, "bo_h")
    za = zs - 1
    if frame == "Idle":
        # half drawn: the aim the author picked
        line(u, (2.5, 0.5, zs + 0.5), (0.8, -6.5, za + 0.5), "bo", 0.55)
        line(u, (-3.5, 0.5, zs + 0.5), (-0.5, -2.5, za + 0.5), "bo", 0.55)
        _archer_bow(u, za, draw=-2)
        _archer_arrow(u, za, -3)
    elif frame == "Shoot_00":
        # full draw: the string pulled back to the chin, the body leaning into it
        line(u, (2.5, 0.5, zs + 0.5), (0.8, -6.5, za + 0.5), "bo", 0.55)
        line(u, (-3.5, 0.5, zs + 0.5), (-0.5, -0.5, za + 0.5), "bo", 0.55)
        _archer_bow(u, za, draw=0)
        _archer_arrow(u, za, -1)
    elif frame == "Shoot_01":
        # release: the string snapped straight, the drawing hand flung back
        line(u, (2.5, 0.5, zs + 0.5), (0.8, -6.5, za + 0.5), "bo", 0.55)
        line(u, (-3.5, 0.5, zs + 0.5), (-5.5, 2.5, zs + 1.5), "bo", 0.55)
        _archer_bow(u, za)
    else:
        # walking: the bow carried low in front, unstrung arm swinging
        line(u, (2.5, 0.5, zs + 0.5), (0.8, -5.5, za - 1.5), "bo", 0.55)
        line(u, (-3.5, 0.5, zs + 0.5), (-3.5, 0.5 + swing, zs - 3.5), "bo", 0.55)
        _archer_bow(u, za - 2)
    merge(p, u, 0, 0, bob)
    top_light(p, skip=("bo_h",))
    return p


# ---------------------------------------------------------------------------------------------------------
def bog_witch(frame):
    p = Part(frame, (0, 0, 0))
    gait = GAIT.get(frame, GAIT["Idle"])
    bob, swing = gait[2], gait[3]
    lean = -1 if frame == "Cast_01" else 0
    # hem: the two bottom rows stay on the floor and sway with the steps
    for z in range(0, 2):
        B(p, -5 + swing, 4 + swing, -4, 3, z, z, "mo_d")
    for x, y in ((-5, -1), (4, 0), (-3, 3), (2, -4)):
        carve(p, x + swing, x + swing, y, y, 0, 0)
    u = Part("u", (0, 0, 0))
    for z in range(2, 11):
        w = 5 - z // 3
        d = 4 - z // 4
        yc = -(z // 4)
        B(u, -w, w - 1, yc - d, yc + d - 1, z, z, "mo")
    for x in (-4, -2, 1, 3):
        for z in range(2, 9):
            if (x + z) % 3:
                paint_front(u, [(x, z)], "mo_l")
    B(u, -3, 2, -6, -1, 11, 15, "mo_d")
    B(u, -2, 1, -5, 0, 16, 16, "mo_d")
    B(u, -2, 1, -7, -7, 11, 14, "pupil")
    B(u, -1, 0, -8, -8, 12, 13, "zs_l")
    B(u, -1, 0, -9, -9, 11, 11, "zs_l")
    V(u, -2, -7, 13, "eye", True); V(u, 1, -7, 13, "eye", True)
    B(u, -3, 2, -7, -7, 15, 15, "mo_d")
    S(u, 2, 2, -7, -7, 11, 14, "mo_d")
    S(u, 2, 2, -8, -8, 9, 12, "ha")
    for sx in (1, -1):
        line(u, (sx * 1.5, -3.0, 16.5), (sx * 4.5, -2.5, 19.5), "wo_l", 0.6, 0.55)
        line(u, (sx * 4.5, -2.5, 19.5), (sx * 6.5, -1.5, 22.0), "wo_l", 0.55, 0.5)
        line(u, (sx * 3.5, -2.8, 18.5), (sx * 3.0, -5.0, 21.0), "wo_l", 0.5, 0.5)
        line(u, (sx * 5.5, -2.0, 20.5), (sx * 7.5, -3.5, 21.0), "wo_l", 0.5, 0.5)
    # left hand and the element orb: in front, raised, thrust at the target
    if frame == "Cast_00":
        B(u, 4, 5, -3, -1, 10, 15, "mo")
        B(u, 4, 5, -3, -2, 16, 16, "zs_l")
        u.ellipsoid((5.0, -2.5, 19.2), (1.6, 1.6, 1.6), C["orb"], True)
    elif frame == "Cast_01":
        B(u, 4, 5, -9, -3, 11, 12, "mo")
        B(u, 4, 5, -10, -10, 11, 12, "zs_l")
        u.ellipsoid((5.0, -12.2, 12.5), (1.6, 1.6, 1.6), C["orb"], True)
    else:
        B(u, 4, 5, -6 - swing, -2 - swing, 8, 9, "mo")
        B(u, 4, 5, -8 - swing, -7 - swing, 8, 8, "zs_l")
        u.ellipsoid((5.0, -7.5 - swing, 11.8), (1.6, 1.6, 1.6), C["orb"], True)
    # right hand and the skull staff, swinging with the steps
    s = swing
    B(u, -6, -5, -4 + s, -1 + s, 8, 10, "mo")
    for z in range(0, 18):
        V(u, -7 + (1 if 6 <= z < 12 else 0), -5 + s, z, "wo")
    V(u, -6, -5 + s, 9, "zs_l")
    skull(u, -9, -7 + s, 18, col="bo")
    merge(p, u, 0, lean, bob)
    fill_to_floor(p, "wo", bob)
    top_light(p, skip=("bo",))
    return p


# ---------------------------------------------------------------------------------------------------------
def bone_golem_shell(frame):
    """Variant A, the armoured phase."""
    p = Part(frame, (0, 0, 0))
    (ldy, ldz), (rdy, rdz), bob, swing = GAIT[frame.split("_", 1)[1]]
    for (x0, x1, f0, f1), dy, dz in (((2, 3, 2, 4), ldy, ldz), ((-4, -3, -5, -3), rdy, rdz)):
        B(p, x0, x1, -1 + dy, 1 + dy, 2 + dz, 7 + bob, "bo")
        B(p, x0, x1, -1 + dy, 1 + dy, 4 + dz, 4 + dz, "bo_d")
        B(p, f0, f1, -3 + dy, 1 + dy, dz, dz + 1, "bo")
    u = Part("u", (0, 0, 0))
    B(u, -5, 4, -2, 2, 8, 9, "bo_d")
    for z in range(10, 17):
        rx, ry = 6.2 - abs(z - 13) * 0.35, 4.2 - abs(z - 13) * 0.25
        for x in range(-7, 7):
            for y in range(-5, 5):
                e = ((x + 0.5) / rx) ** 2 + ((y + 0.5) / ry) ** 2
                if z % 2 == 1 and 0.55 < e <= 1.0:
                    V(u, x, y, z, "bo")
    B(u, -1, 0, 3, 4, 10, 17, "bo_d")
    B(u, -1, 0, -4, -4, 10, 16, "bo")
    u.ellipsoid((0.0, 0.0, 13.6), (2.6, 2.2, 2.6), C["nv"], True)
    for q in [q for q in u.vox if u.vox[q][0] == C["nv"] and abs(q[0] + 0.5) < 1.2 and q[1] <= 0]:
        if (q[0], q[1], q[2] + 1) not in u.vox or q[1] == -2:
            u.vox[q] = (C["nv_h"], True)
    S(u, 3, 6, -1, 1, 17, 17, "bo_d")
    S(u, 6, 9, -2, 2, 15, 18, "bo")
    S(u, 6, 6, -2, -2, 17, 17, "pupil")
    S(u, 8, 8, -2, -2, 17, 17, "pupil")
    S(u, 7, 7, -2, -2, 16, 16, "pupil")
    S(u, 6, 9, -2, -2, 15, 15, "bo_h")
    # femur arms and knuckle fists, swinging against the legs
    for side, s in ((1, -swing), (-1, swing)):
        a0, a1 = (7, 8) if side > 0 else (-9, -8)
        f0, f1 = (6, 9) if side > 0 else (-10, -7)
        B(u, a0, a1, -1 + s, 1 + s, 7, 14, "bo")
        B(u, a0, a1, -1 + s, 1 + s, 10, 10, "bo_d")
        B(u, f0, f1, -3 + s, 1 + s, 3, 6, "bo")
        B(u, f0, f1, -3 + s, -3 + s, 4, 4, "bo_d")
        B(u, f0, f1, -3 + s, -3 + s, 6, 6, "bo_h")
    for z in range(10, 18, 2):
        B(u, -1, 0, 5, 5, z, z, "bo")
    B(u, -2, 1, -5, -2, 17, 20, "bo")
    V(u, -2, -5, 19, "nv", True); V(u, 1, -5, 19, "nv", True)
    B(u, -1, 0, -6, -6, 17, 18, "bo")
    V(u, -1, -6, 17, "pupil"); V(u, 0, -6, 17, "pupil")
    for sx in (1, -1):
        line(u, (sx * 2.0, -3.0, 20.0), (sx * 4.5, -3.5, 20.5), "bo_l", 0.7, 0.6)
        line(u, (sx * 4.5, -3.5, 20.5), (sx * 5.0, -4.5, 23.0), "bo_l", 0.6, 0.4)
    merge(p, u, 0, 0, bob)
    top_light(p, skip=("bo_l",))
    return p


# Core gait: (lift of the diagonal pair A, lift of pair B, body bob). Pair A = front-left + back-right.
CORE_GAIT = {"Idle": (0, 0, 0), "Walk_00": (1, 0, 0), "Walk_01": (0, 0, 1), "Walk_02": (0, 1, 0), "Walk_03": (0, 0, 1)}


def bone_golem_core(frame):
    """Variant B's core: a big skull scuttling on four bone legs."""
    p = Part(frame, (0, 0, 0))
    la, lb, bob = CORE_GAIT[frame.split("_", 1)[1]]
    u = Part("u", (0, 0, 0))
    B(u, -3, 2, -3, 2, 4, 8, "bo")
    for x, y in ((-3, -3), (2, -3), (-3, 2), (2, 2)):
        carve(u, x, x, y, y, 8, 8)
    B(u, -2, 1, -4, -4, 4, 6, "bo")
    V(u, -2, -4, 7, "nv", True); V(u, 1, -4, 7, "nv", True)
    V(u, -1, -4, 6, "pupil"); V(u, 0, -4, 6, "pupil")
    for x in (-2, 0):
        V(u, x, -4, 4, "bo_h")
    for x, y in ((-1, -2), (0, -1), (-1, 0), (0, 1)):
        V(u, x, y, 8, "nv", True)
    merge(p, u, 0, 0, bob)
    for sx in (1, -1):
        for front in (True, False):
            lift = la if (front == (sx > 0)) else lb
            fy, ky = (-2.0, -4.5) if front else (1.5, 3.5)
            ty = (ky - 0.5) if front else (ky + 0.5)
            step = -1.0 if lift else 0.0                # a lifted leg reaches forward
            line(p, (sx * 2.5, fy, 5.5 + bob), (sx * 5.5, ky + step, 6.5 + bob + lift), "bo", 0.55)
            line(p, (sx * 5.5, ky + step, 6.5 + bob + lift), (sx * 6.5, ty + step, 0.5 + lift), "bo", 0.55)
    top_light(p)
    return p


# ---------------------------------------------------------------------------------------------------------
def bone_arrow_part():
    p = Part("BoneArrow", (0.5, 0.5, 0.5))         # pivot at the centre of voxel (0, 0, 0)
    B(p, 0, 0, -3, 3, 0, 0, "bo")
    B(p, 0, 0, -5, -4, 0, 0, "eye", True)
    V(p, -1, -4, 0, "eye", True); V(p, 1, -4, 0, "eye", True)
    V(p, -1, 3, 0, "pe_l"); V(p, 1, 3, 0, "pe_l"); V(p, 0, 4, 0, "pe_l")
    V(p, -1, 4, 0, "pe"); V(p, 1, 4, 0, "pe")
    return p


FINAL = {
    # name: (builder, frames, palette)
    "ToxicSlime": (toxic_slime, WALK, "toxic"),
    "SwampZombie": (swamp_zombie, WALK + ["Attack_00", "Attack_01"], "map2"),
    "BloatedCorpse": (bloated_corpse, WALK + ["Spit_00", "Spit_01", "Attack_00", "Attack_01"], "map2"),
    "SkeletonArcher": (skeleton_archer, WALK + ["Shoot_00", "Shoot_01"], "map2"),
    "BogWitch": (bog_witch, WALK + ["Cast_00", "Cast_01"], "map2"),
}


def build_final_models(names=None):
    out = {}
    for name in names or list(FINAL) + ["BoneGolem", "BoneArrow"]:
        if name == "BoneArrow":
            m = VoxelModel(name, MAP2)
            m.add(bone_arrow_part())
        elif name == "BoneGolem":
            m = VoxelModel(name, MAP2)
            for f in WALK:
                m.add(bone_golem_shell("Shell_" + f))
            for f in WALK:
                m.add(bone_golem_core("Core_" + f))
        else:
            fn, frames, pal = FINAL[name]
            m = VoxelModel(name, TOXIC_A if pal == "toxic" else MAP2)
            for f in frames:
                m.add(fn(f))
        out[name] = m
    return out

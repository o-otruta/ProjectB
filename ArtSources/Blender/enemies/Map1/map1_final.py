"""Map 1 enemies picked by the author on 11.12.2026 (Sprint 22.3), with their animation frames.
Needs voxel_boss_builder.py and map1_enemies.py (palette MAP1, helpers, variant sources) in the same namespace:

    ns = {}
    exec(open(r"<repo>/ArtSources/Blender/voxel_boss_builder.py", encoding="utf-8").read(), ns)
    exec(open(r"<repo>/ArtSources/Blender/enemies/Map1/map1_enemies.py", encoding="utf-8").read(), ns)
    exec(open(r"<repo>/ArtSources/Blender/enemies/Map1/map1_final.py", encoding="utf-8").read(), ns)
    models = ns["build_final_models"]()     # {"GoblinRaider": VoxelModel, ..., "Stone": VoxelModel}

Picks (variant -> final name): GoblinBrawler_A -> GoblinRaider, OilSlime_A -> OilSlime, GoblinMage_A -> GoblinShaman,
GoblinShooter_B -> GoblinShooter, OrcCharger_A -> OrcCharger (narrowed to 1.6 m), ShieldOrc_A -> ShieldOrc.

Frames (one Part each, all pivoted at the ground centre; exported as <Name>_<Frame>.obj like the current models):
- every model: Idle, Walk_00..03 (VoxelMeshAnimator: idleMesh + frames). Walkers: contact (left foot forward) ->
  passing (right foot lifted, body up 1 voxel) -> contact (right forward) -> passing; the weapon swings with the
  steps. OilSlime: the slimes.py hop (squash -> launch -> apex -> fall).
- GoblinRaider Attack_00..01, OrcCharger Charge + Attack_00..01, ShieldOrc Attack_00..01,
  GoblinShooter Throw_00..01, GoblinShaman Cast_00..01.
- Stone: the thrown rock, 3x3x3, pivot at its centre.
Every frame of a model keeps both submeshes (palette, palette_glow): the eyes glow in every frame.
"""

import math

# (left leg dy, dz), (right leg dy, dz), body bob, weapon swing. "Left" = the model's left = +X side here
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


def legs(p, xl, xr, hip, gait, leg="le", foot="ir", depth=(-1, 0), foot_front=1):
    """Two legs: xl / xr = (x0, x1) of the left (+X) and right (-X) leg; hip = first torso row."""
    (ldy, ldz), (rdy, rdz), bob, _ = gait
    for (x0, x1), dy, dz in ((xl, ldy, ldz), (xr, rdy, rdz)):
        B(p, x0, x1, depth[0] + dy, depth[1] + dy, dz, hip + bob - 1, leg)
        B(p, x0, x1, depth[0] + dy - foot_front, depth[1] + dy, dz, dz, foot)


# ---------------------------------------------------------------------------------------------------------
def goblin_raider(frame):
    p = Part(frame, (0, 0, 0))
    gait = GAIT.get(frame, GAIT["Idle"])
    lean = 0
    if frame == "Attack_01":
        gait = ((-2, 0), (1, 0), 0, 0)
        lean = -1
    elif frame == "Attack_00":
        gait = ((0, 0), (1, 0), 0, 0)
    bob, swing = gait[2], gait[3]
    legs(p, (1, 2), (-3, -2), 3, gait, leg="gs_d", foot="le_d")
    u = Part("u", (0, 0, 0))
    B(u, -3, 2, -2, 1, 3, 3, "le_d")
    V(u, -1, -2, 3, "br"); V(u, 0, -2, 3, "br")
    B(u, -3, 2, -2, 1, 4, 5, "gs")
    B(u, -3, 2, -3, 0, 6, 6, "gs")
    goblin_head(u, 7, w=4, d=3, h=4, yc=-2, ear_len=4)
    B(u, -3, 2, -4, 0, 11, 11, "gs")
    B(u, -4, 3, 0, 1, 7, 9, "in_d")
    B(u, -1, 0, 2, 3, 9, 9, "in")
    B(u, -1, 0, 4, 4, 8, 8, "in_d")
    # free arm with claws, swings against the weapon arm
    B(u, 3, 4, -3 - swing, -1 - swing, 4, 5, "gs")
    V(u, 3, -4 - swing, 4, "bo_h"); V(u, 4, -4 - swing, 4, "bo_h")
    w = Part("w", (0, 0, 0))
    if frame == "Attack_00":
        # wind-up: the cleaver lifted high behind the head, broad face up
        B(w, -6, -5, -1, 0, 6, 11, "gs")
        B(w, -6, -5, 0, 1, 12, 12, "le")
        B(w, -8, -4, 1, 5, 13, 14, "st")
        B(w, -8, -5, 6, 6, 13, 14, "st")
        B(w, -9, -9, 1, 5, 13, 14, "st_d")
        B(w, -3, -3, 1, 5, 13, 13, "st_h")
    elif frame == "Attack_01":
        # strike: arm thrown forward and down, the blade chopping in front at knee height
        B(w, -6, -5, -5, -1, 5, 6, "gs")
        B(w, -6, -5, -7, -6, 4, 5, "le")
        B(w, -8, -4, -12, -8, 2, 3, "st")
        B(w, -8, -5, -13, -13, 2, 3, "st")
        B(w, -9, -9, -12, -8, 2, 3, "st_d")
        B(w, -3, -3, -12, -8, 2, 2, "st_h")
    else:
        B(w, -6, -5, -4, -1, 6, 7, "gs")
        B(w, -6, -5, -6, -5, 7, 7, "le")
        B(w, -8, -4, -11, -7, 7, 8, "st")
        B(w, -8, -5, -12, -12, 7, 8, "st")
        B(w, -9, -9, -11, -7, 7, 8, "st_d")
        B(w, -3, -3, -11, -7, 7, 7, "st_h")
    merge(u, w, 0, swing, 0)
    merge(p, u, 0, lean, bob)
    top_light(p)
    return p


# ---------------------------------------------------------------------------------------------------------
# Oil slime hop: (width scale, height scale, lift) - the slimes.py HOP.
OIL_HOP = {
    "Idle": (1.0, 1.0, 0),
    "Walk_00": (1.13, 0.8, 0),
    "Walk_01": (0.9, 1.14, 1),
    "Walk_02": (0.98, 1.02, 2),
    "Walk_03": (0.94, 1.08, 1),
}


def oil_slime(frame):
    sw, sh, lift = OIL_HOP[frame]
    p = Part(frame, (0, 0, 0))
    _blob(p, 0, 0, 6.6 * sw, 6.2 * sw, 8.4 * sh, lift, "oil", belly=0.34, bottom=0.86)
    if lift == 0:
        # oil spreading at the base while it sits on the floor
        for (x, y) in ((-8, -2), (-8, -1), (7, 1), (7, 2), (8, 1), (-3, -7), (-2, -7), (3, -7), (5, -6),
                       (-6, 5), (2, 6), (3, 6), (-7, 3)):
            q = (x, y, 0)
            p.vox[q] = (C["oil_d"], False)
    cols = {(q[0], q[1]) for q in p.vox if q[2] >= lift + 2}
    ring = {c for c in cols if any((c[0] + dx, c[1] + dy) not in cols for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)))}
    col_top = {}
    for q in p.vox:
        col_top[(q[0], q[1])] = max(col_top.get((q[0], q[1]), -1), q[2])
    top = max(col_top.values())

    def shade(q, v):
        x, y, z = q
        if v[1]:
            return None
        if z == lift:
            return (C["oil_k"], False)
        if (x, y) in ring and z >= lift + 2 and z >= col_top[(x, y)] - 1:
            return (C["oil_rim"], False)
        if z <= lift + 1:
            return (C["oil_d"], False)
        if (x, y, z + 1) not in p.vox:
            return (C["oil_l"], False)
        return None

    p.paint(shade)
    hx, hy = -1.5 * sw, 0.5 * sw

    def film(q, v):
        x, y, z = q
        if v[1] or (x, y, z + 1) in p.vox or z < top - 2 or v[0] == C["oil_rim"]:
            return None
        u = (x + 0.5 - hx) * 0.8 + (y + 0.5 - hy) * 0.6
        w = -(x + 0.5 - hx) * 0.6 + (y + 0.5 - hy) * 0.8
        d = abs(w - 1.1 * math.sin(u * 0.9))
        if abs(u) > 4.6 * sw:
            return None
        if d < 0.6 and abs(u) < 1.6:
            return (C["sh_h"], False)
        if d < 1.1:
            return (C["sh_g"], False)
        if d < 1.9:
            return (C["sh_v"], False)
        if d < 2.7:
            return (C["sh_t"], False)
        return None

    p.paint(film)
    z_eye = lift + max(2, int(round(8.4 * sh * 0.36)))
    _slime_eyes(p, z_eye, 1, h=2 if sh >= 0.95 else 1)
    return p


# ---------------------------------------------------------------------------------------------------------
def goblin_shaman(frame):
    p = Part(frame, (0, 0, 0))
    gait = GAIT.get(frame, GAIT["Idle"])
    bob, swing = gait[2], gait[3]
    lean = -1 if frame == "Cast_01" else 0
    # hem: the bottom two rows stay on the floor and sway with the steps
    hem = swing
    for z in range(0, 4):
        w = 5 - z // 3
        d = 4 - z // 4
        sx = hem if z < 2 else 0
        B(p, -w + sx, w - 1 + sx, -d, d - 1, z, z, "vi" if z > 0 else "vi_d")
    u = Part("u", (0, 0, 0))
    for z in range(3, 9):
        w = 5 - z // 3
        d = 4 - z // 4
        B(u, -w, w - 1, -d, d - 1, z, z, "vi")
    B(u, -4, 3, -4, 3, 3, 3, "vi_d")
    B(u, -3, 2, -3, -3, 5, 5, "br")
    B(u, -4, 3, -3, 3, 9, 13, "vi")
    B(u, -3, 2, -4, -4, 9, 12, "vi_d")
    B(u, -2, 1, -4, -4, 10, 11, "pupil")
    V(u, -2, -4, 11, "eye", True); V(u, 1, -4, 11, "eye", True)
    V(u, -1, -5, 10, "gs"); V(u, 0, -5, 10, "gs")
    B(u, -3, 2, -2, 2, 14, 14, "vi")
    B(u, -2, 1, -1, 2, 15, 15, "vi")
    B(u, -1, 0, 1, 3, 16, 16, "vi")
    B(u, -1, 0, 3, 4, 17, 17, "vi_l")
    S(u, 4, 6, 0, 0, 11, 11, "gs")
    S(u, 4, 4, 0, 0, 12, 12, "gs")
    B(u, 4, 5, -2 - swing, 0 - swing, 5, 7, "vi")                       # free sleeve
    if frame == "Cast_00":
        # staff raised high overhead
        B(u, -7, -5, -2, 0, 8, 12, "vi")
        B(u, -6, -6, -2, -2, 12, 12, "gs")
        B(u, -7, -7, -2, -2, 4, 22, "wo")
        B(u, -8, -6, -2, -2, 23, 23, "wo_d")
        V(u, -8, -2, 24, "wo_d"); V(u, -6, -2, 24, "wo_d")
        u.ellipsoid((-6.5, -1.5, 25.5), (1.7, 1.7, 1.8), C["orb"], True)
    elif frame == "Cast_01":
        # staff thrust forward, the orb pointing at the target
        B(u, -7, -5, -5, -1, 7, 8, "vi")
        B(u, -6, -6, -6, -6, 8, 8, "gs")
        u.capsule((-6.5, 2.5, 4.5), (-6.5, -10.5, 11.5), 0.6, 0.6, C["wo"])
        u.ellipsoid((-6.5, -12.0, 12.8), (1.7, 1.7, 1.7), C["orb"], True)
    else:
        B(u, -7, -5, -2, 0, 5, 7, "vi")
        B(u, -6, -6, -2, -2, 6, 6, "gs")
        B(u, -7, -7, -2 + swing, -2 + swing, 0, 18, "wo")
        B(u, -8, -6, -2 + swing, -2 + swing, 19, 19, "wo_d")
        V(u, -8, -2 + swing, 20, "wo_d"); V(u, -6, -2 + swing, 20, "wo_d")
        u.ellipsoid((-6.5, -1.5 + swing, 21.5), (1.7, 1.7, 1.8), C["orb"], True)
    merge(p, u, 0, lean, bob)
    # the staff foot must not float above the floor when the body bobs
    for q in [q for q in p.vox if q[2] == bob and bob > 0 and p.vox[q][0] == C["wo"]]:
        for z in range(0, bob):
            p.vox[(q[0], q[1], z)] = (C["wo"], False)
    top_light(p)
    return p


# ---------------------------------------------------------------------------------------------------------
def goblin_shooter(frame):
    p = Part(frame, (0, 0, 0))
    gait = GAIT.get(frame, GAIT["Idle"])
    lean = 0
    if frame == "Throw_00":
        gait = ((-1, 0), (1, 0), 0, 0)
    elif frame == "Throw_01":
        gait = ((1, 0), (-2, 0), 0, 0)
        lean = -1
    bob, swing = gait[2], gait[3]
    legs(p, (1, 2), (-3, -2), 3, gait, leg="le_d", foot="le_d")
    u = Part("u", (0, 0, 0))
    B(u, -3, 2, -2, 1, 3, 7, "le")
    B(u, -3, 2, -2, 1, 3, 3, "le_d")
    V(u, 0, -2, 3, "br"); V(u, -1, -2, 3, "br")
    B(u, 3, 4, -1 - swing, 0 - swing, 3, 7, "gs")                      # free arm
    for z in range(4, 8):
        V(u, -3 + (z - 4), -2, z, "le_d")
    goblin_head(u, 8, w=4, d=3, h=5, yc=0, ear_len=4)
    goblin_cap(u, 13)
    # basket of stones on the back
    B(u, -4, 3, 2, 5, 5, 13, "wo")
    for z in (6, 9, 12):
        B(u, -4, 3, 2, 5, z, z, "wo_d")
    B(u, -3, 2, 2, 5, 14, 14, "rk")
    B(u, -2, 1, 3, 4, 15, 15, "rk")
    for (x, y, z) in ((-4, 3, 14), (3, 4, 14), (-1, 2, 16), (0, 4, 16), (2, 2, 15)):
        V(u, x, y, z, "rk")
    for (x, y, z) in ((-3, 5, 14), (1, 3, 15), (-2, 2, 15)):
        V(u, x, y, z, "rk_d")
    if frame == "Throw_00":
        # wind-up: the stone lifted over the head (variant A's pose)
        B(u, -6, -5, 0, 1, 6, 12, "gs")
        u.ellipsoid((-5.5, 0.5, 14.8), (2.1, 2.1, 1.9), C["rk"])
        V(u, -7, 0, 15, "rk_d"); V(u, -4, 1, 13, "rk_d")
    elif frame == "Throw_01":
        # release: the arm whipped forward at shoulder height, hand open, the sling strap flying
        B(u, -6, -5, -6, -1, 8, 9, "gs")
        B(u, -6, -5, -7, -7, 9, 9, "gs_l")
        for y in range(-9, -6):
            V(u, -6, y, 10, "le_h")
    else:
        B(u, -6, -5, -3 + swing, -1 + swing, 6, 8, "gs")
        B(u, -7, -5, -5 + swing, -3 + swing, 8, 10, "rk")
        for z in range(4, 8):
            V(u, -6, -4 + swing, z, "le_h")
    merge(p, u, 0, lean, bob)
    top_light(p)
    return p


# ---------------------------------------------------------------------------------------------------------
def orc_charger(frame):
    """Variant A narrowed to 1.6 m: torso x -5..4, arms and pauldrons x 5..7, horn tips inside x -8..7."""
    p = Part(frame, (0, 0, 0))
    gait = GAIT.get(frame, GAIT["Idle"])
    charge = frame == "Charge"
    if charge:
        gait = ((-2, 0), (2, 0), 0, 0)
    elif frame == "Attack_00":
        gait = ((-1, 0), (1, 0), 0, 0)
    elif frame == "Attack_01":
        gait = ((-2, 0), (2, 0), 0, 0)
    bob, swing = gait[2], gait[3]
    legs(p, (2, 3), (-4, -3), 4, gait, leg="le", foot="ir", depth=(-1, 1), foot_front=1)
    u = Part("u", (0, 0, 0))
    B(u, -5, 4, -3, 3, 4, 5, "le_d")
    B(u, -1, 0, -4, -4, 4, 5, "br")
    hl = -1 if charge else 0          # upper torso leans forward in the charge
    hz = -1 if charge else 0
    B(u, -5, 4, -3, 3, 6, 9, "os")
    B(u, -4, 3, -4, -4, 6, 9, "os_l")
    B(u, -5, 4, -4 + hl, 2 + hl, 10 + hz, 12 + hz, "os")
    B(u, -4, 3, 3 + hl, 4 + hl, 10 + hz, 12 + hz, "os")                # hump
    S(u, 5, 7, -3 + hl, 2 + hl, 11 + hz, 13 + hz, "ir")
    S(u, 5, 7, -3 + hl, 2 + hl, 11 + hz, 11 + hz, "ir_d")
    S(u, 7, 7, -3 + hl, 2 + hl, 11 + hz, 13 + hz, "br")
    # arms: hanging (walk swings them), swept back in the charge, one fist raised / punching in the attack
    left_arm = right_arm = "hang"
    if charge:
        left_arm = right_arm = "back"
    elif frame == "Attack_00":
        right_arm = "raised"
    elif frame == "Attack_01":
        left_arm = right_arm = "swing"
    for side, mode in ((1, left_arm), (-1, right_arm)):
        x0, x1 = (5, 7) if side > 0 else (-8, -6)
        s = swing * side
        if mode == "hang":
            B(u, x0, x1, -3 - s, 0 - s, 6, 10, "os")
            B(u, x0, x1, -3 - s, 0 - s, 3, 5, "ir")
        elif mode == "back":
            B(u, x0, x1, -1, 2, 7, 10, "os")
            B(u, x0, x1, 2, 4, 5, 7, "ir")
        elif mode == "raised":
            B(u, x0, x1, -1, 2, 9, 12, "os")
            B(u, x0, x1, 1, 4, 13, 15, "ir")
        elif mode == "swing":
            # both fists swung forward beside the goring head
            B(u, x0, x1, -6, -2, 6, 9, "os")
            B(u, x0, x1, -8, -5, 4, 6, "ir")
    # head + helmet + horns; the charge drops the head two rows and pushes it forward, the gore thrusts it
    if charge:
        hy, hzz = -3, -3
    elif frame == "Attack_00":
        hy, hzz = 1, 1
    elif frame == "Attack_01":
        hy, hzz = -3, -1
    else:
        hy, hzz = 0, 0
    h = Part("h", (0, 0, 0))
    B(h, -3, 2, -8, -4, 10, 13, "os")
    orc_face(h, 10, -9, eye_z=12)
    B(h, -3, 2, -9, -9, 10, 11, "os")
    V(h, -2, -9, 12, "eye", True); V(h, 1, -9, 12, "eye", True)
    B(h, -4, 3, -8, -3, 14, 15, "ir")
    B(h, -3, 2, -7, -4, 16, 16, "ir")
    B(h, -4, 3, -9, -9, 13, 13, "ir_d")
    B(h, -1, 0, -7, -3, 17, 17, "br")
    tip_drop = -3.0 if charge else (-1.0 if frame == "Attack_01" else 0.0)
    for sx, ox in ((1, 0), (-1, -1)):
        h.capsule((ox + sx * 3.5, -6.0, 15.0), (ox + sx * 5.8, -8.0, 15.5), 1.3, 1.1, C["bo"])
        h.capsule((ox + sx * 5.8, -8.0, 15.5), (ox + sx * 6.0, -12.0, 16.0 + tip_drop * 0.5), 1.1, 0.9, C["bo"])
        h.capsule((ox + sx * 6.0, -12.0, 16.0 + tip_drop * 0.5), (ox + sx * 4.6, -14.5, 17.0 + tip_drop),
                  0.9, 0.5, C["bo_h"])
    merge(u, h, 0, hy, hzz)
    merge(p, u, 0, 0, bob)
    top_light(p, skip=("bo",))
    return p


# ---------------------------------------------------------------------------------------------------------
def shield_orc(frame):
    p = Part(frame, (0, 0, 0))
    gait = GAIT.get(frame, GAIT["Idle"])
    if frame.startswith("Attack"):
        gait = ((-1, 0), (1, 0), 0, 0)
    bob, swing = gait[2], gait[3]
    legs(p, (1, 3), (-4, -2), 5, gait, leg="le", foot="ir", depth=(-1, 1))
    u = Part("u", (0, 0, 0))
    B(u, -5, 4, -2, 2, 5, 6, "le_d")
    B(u, -5, 4, -2, 2, 7, 12, "os")
    B(u, -5, 4, 2, 3, 9, 12, "os")
    S(u, 4, 7, -2, 2, 12, 13, "ir")
    B(u, -3, 2, -3, 2, 13, 16, "os")
    B(u, -4, 3, -3, 2, 17, 17, "ir")
    B(u, -3, 2, -2, 1, 18, 18, "ir")
    S(u, 4, 5, -1, -1, 17, 17, "bo")
    S(u, 5, 5, -2, -2, 18, 18, "bo")
    V(u, -2, -4, 15, "eye", True); V(u, 1, -4, 15, "eye", True)
    # axe arm
    if frame == "Attack_00":
        # axe raised high behind the head
        B(u, -7, -6, -1, 0, 10, 15, "os")
        B(u, -7, -7, 0, 0, 15, 22, "wo")
        B(u, -8, -7, 1, 4, 19, 21, "st")
        B(u, -8, -7, 5, 5, 19, 21, "st_l")
    elif frame == "Attack_01":
        # axe chopping forward over the top of the shield (the shield stays in front)
        B(u, -7, -6, -5, -1, 13, 14, "os")
        B(u, -7, -7, -10, -5, 15, 15, "wo")
        B(u, -8, -7, -12, -9, 15, 19, "st")
        B(u, -8, -7, -13, -13, 15, 19, "st_l")
    else:
        B(u, -7, -6, -1 + swing, 0 + swing, 7, 11, "os")
        B(u, -7, -7, -1 + swing, -1 + swing, 12, 18, "wo")
        B(u, -8, -8, -3 + swing, 1 + swing, 16, 18, "st")
        B(u, -8, -8, -4 + swing, -4 + swing, 16, 18, "st_l")
    # heater shield (as ShieldOrc_A)
    tilt = math.tan(math.radians(15))
    face_cells = {}
    for z in range(1, 18):
        hw = 7 if z >= 8 else max(2, int(round(2 + (z - 1) * 5 / 7)))
        if z == 17:
            hw = 6
        for x in range(-hw, hw):
            edge = x in (-hw, hw - 1) or z in (1, 17)
            y0 = -6 + int(round((z - 9) * tilt))
            face_cells[(x, z)] = y0
            col = "ir" if edge else ("wo_d" if (x + 7) % 4 == 0 else "wo_l")
            for y in (y0, y0 + 1):
                V(u, x, y, z, col)
    for z in (16, 17):
        for x in range(-7, 7):
            if (x, z) in face_cells:
                V(u, x, face_cells[(x, z)], z, "ir_l")
    for (x, z, col) in ((-2, 11, "bo"), (-1, 11, "bo"), (0, 11, "bo"), (1, 11, "bo"),
                        (-2, 12, "bo"), (1, 12, "bo"), (-1, 12, "pupil"), (0, 12, "pupil"),
                        (-2, 13, "bo"), (-1, 13, "bo"), (0, 13, "bo"), (1, 13, "bo"),
                        (-1, 10, "bo_d"), (0, 10, "bo_d"), (-3, 14, "bo"), (2, 14, "bo"),
                        (-4, 15, "bo"), (3, 15, "bo")):
        V(u, x, face_cells[(x, z)] - 1, z, col)
    merge(p, u, 0, 0, bob)
    # the shield's bottom tip sits on the floor (z=1) in idle; when the body bobs keep a 1-voxel gap only
    top_light(p, skip=("bo",))
    return p


# ---------------------------------------------------------------------------------------------------------
def stone_part():
    p = Part("Stone", (0.5, 0.5, 0.5))      # pivot at the centre of the 3x3x3 block
    B(p, -1, 1, -1, 1, -1, 1, "rk")
    for q in ((-1, -1, -1), (1, 1, -1), (1, -1, 0), (-1, 1, 1)):
        p.vox[q] = (C["rk_d"], False)
    top_light(p)
    return p


FINAL = {
    # name: (builder, frames)
    "GoblinRaider": (goblin_raider, WALK + ["Attack_00", "Attack_01"]),
    "OilSlime": (oil_slime, WALK),
    "GoblinShaman": (goblin_shaman, WALK + ["Cast_00", "Cast_01"]),
    "GoblinShooter": (goblin_shooter, WALK + ["Throw_00", "Throw_01"]),
    "OrcCharger": (orc_charger, WALK + ["Charge", "Attack_00", "Attack_01"]),
    "ShieldOrc": (shield_orc, WALK + ["Attack_00", "Attack_01"]),
}


def build_final_models(names=None):
    out = {}
    for name in names or list(FINAL) + ["Stone"]:
        m = VoxelModel(name, MAP1)
        if name == "Stone":
            m.add(stone_part())
        else:
            fn, frames = FINAL[name]
            for f in frames:
                m.add(fn(f))
        out[name] = m
    return out

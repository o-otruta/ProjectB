"""Ice Waste enemies picked by the author on 15.12.2026 (Sprint 22.5b3), with their animation frames.
Needs voxel_boss_builder.py, enemies/slimes.py and map3_enemies.py (palettes, helpers) in the same namespace:

    ns = {}
    exec(open(r"<repo>/ArtSources/Blender/voxel_boss_builder.py", encoding="utf-8").read(), ns)
    exec(open(r"<repo>/ArtSources/Blender/enemies/slimes.py", encoding="utf-8").read(), ns)
    exec(open(r"<repo>/ArtSources/Blender/enemies/Map3/map3_enemies.py", encoding="utf-8").read(), ns)
    exec(open(r"<repo>/ArtSources/Blender/enemies/Map3/map3_final.py", encoding="utf-8").read(), ns)
    models = ns["build_final_models"]()     # {"FrostSlime": VoxelModel, ..., "Carrot": VoxelModel}

Picks (variant -> final name): FrostSlime_A -> FrostSlime, Snowling_A -> Snowling, Yeti_B -> Yeti,
SnowmanArcher_A -> SnowmanArcher (with separate Nose part), IceMage_B -> IceMage,
IceGolem_B + IceGolemCore_A -> IceGolem (parts Shell_* and Core_*, like BoneGolem / SiegeGolemite),
Carrot -> Carrot.

Frames (each pivoted at the ground centre; exported as <Name>_<Frame>.obj):
- every enemy: Idle, Walk_00..03 (VoxelMeshAnimator: idleMesh + frames). Walkers: contact (left foot forward) ->
  passing (right foot lifted, body up 1 voxel) -> contact (right forward) -> passing. FrostSlime: the slimes.py hop.
  IceMage: the robe hem sways like BogWitch / GoblinShaman. IceGolem core: four icicle legs step in diagonal pairs.
- Snowling Attack_00..01 (claws raised, then lunging slash forward).
- Yeti Attack_00..01 (huge glacial-ice arm raised overhead, then slammed down in front).
- SnowmanArcher Shoot_00..01 (leaned back, then lunged forward as the nose flies off); Nose is a separate part at
  (0, -3, 14) voxels = (0, 1.4, 0.3) m in Unity so gameplay hides and regrows it cleanly.
- IceMage Cast_00..01 (tintable orb raised, then thrust forward).
- Carrot: the snowman's projectile, 1.0 m, pivot at its centre, pointing forward (-Y here, +Z in Unity), non-glow.
FrostSlime keeps its own slime palette (FROST_A); the rest share MAP3.
"""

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

# Core gait: (lift of the diagonal pair A, lift of pair B, body bob). Pair A = front-left + back-right.
CORE_GAIT = {"Idle": (0, 0, 0), "Walk_00": (1, 0, 0), "Walk_01": (0, 0, 1), "Walk_02": (0, 1, 0), "Walk_03": (0, 0, 1)}


def merge(dst, src, dx=0, dy=0, dz=0):
    for (x, y, z), v in src.vox.items():
        dst.vox[(x + dx, y + dy, z + dz)] = v


def legs(p, xl, xr, hip, gait, leg, foot, depth=(-1, 0), foot_front=1, foot_h=1):
    """Two legs: xl / xr = (x0, x1) of the left (+X) and right (-X) leg; hip = first torso row."""
    (ldy, ldz), (rdy, rdz), bob, _ = gait
    for (x0, x1), dy, dz in ((xl, ldy, ldz), (xr, rdy, rdz)):
        B(p, x0, x1, depth[0] + dy, depth[1] + dy, dz, hip + bob - 1, leg)
        B(p, x0, x1, depth[0] + dy - foot_front, depth[1] + dy, dz, dz + foot_h - 1, foot)


def fill_to_floor(p, col, bob):
    """A staff foot must not float above the floor when the body bobs."""
    if bob <= 0:
        return
    for q in [q for q in p.vox if q[2] == bob and p.vox[q][0] == C[col]]:
        for z in range(0, bob):
            p.vox[(q[0], q[1], z)] = (C[col], False)


# ---------------------------------------------------------------------------------------------------------
def frost_slime(frame):
    """Variant A with the slimes.py hop flipbook."""
    sw, sh, lift = HOP[frame]
    p = Part(frame, (0, 0, 0))
    rx, ry, h = 6.0 * sw, 5.6 * sw, 9.6 * sh
    add_blob(p, 0, 0, rx, ry, h, lift)
    shade_jelly(p, lift, h, seed=17)
    face(p, lift + int(round(h * 0.42)), eye_dx=1, eye_w=2, eye_h=3 if sh >= 0.95 else 2)
    # Chunky faceted crystal shards on the dome, scaled with the hop squash/stretch
    for cx, cy, z0b, z1b, tdx, tdy in (
        (-3, 0, 7, 10, 0, 1),
        (1, 0, 7, 9, 1, 1),
        (-1, 2, 6, 8, 1, 1),
    ):
        x0 = int(round(cx * sw))
        y0 = int(round(cy * sw))
        z0 = lift + int(round(z0b * sh))
        z1 = max(z0 + 1, lift + int(round(z1b * sh)))
        p.box(x0, x0 + 1, y0, y0 + 1, z0, z1, LIGHT, False)
        p.box(x0, x0 + 1, y0, y0 + 1, z1, z1, HI, False)
        p.vox[(x0 + tdx, y0 + tdy, z1 + 1)] = (CORE, True)
    if lift == 0:
        for x, y in ((-7, -1), (-6, 3), (6, 0), (5, 3), (-2, -6), (2, -6)):
            sx, sy = int(round(x * sw)), int(round(y * sw))
            p.vox[(sx, sy, 0)] = (LIGHT, False)
            if abs(x) >= 6:
                p.vox[(sx, sy, 1)] = (HI, False)
    return p


# ---------------------------------------------------------------------------------------------------------
def snowling(frame):
    """Variant A (ice imp): Idle, Walk_00..03, Attack_00..01 (claws raised, then forward slash)."""
    p = Part(frame, (0, 0, 0))
    gait = GAIT.get(frame, GAIT["Idle"])
    lean = 0
    if frame == "Attack_00":
        gait = ((1, 0), (1, 0), 0, 0)
        lean = 1
    elif frame == "Attack_01":
        gait = ((-1, 0), (1, 0), 0, 0)
        lean = -2
    bob, swing = gait[2], gait[3]
    legs(p, (1, 2), (-3, -2), 4, gait, leg="nv", foot="nv_d", depth=(-1, 0), foot_front=1)

    u = Part("u", (0, 0, 0))
    B(u, -2, 1, -1, 1, 4, 4, "nv")                   # dark pelvis
    B(u, -3, 2, -2, 1, 5, 7, "ic_l")
    B(u, -3, 2, -3, 0, 8, 9, "sn_l")
    B(u, -2, 1, -2, -2, 6, 7, "nv_l")                 # dark chest belt
    # Icicle spines down the back (gl_d is glow-only so MAP3 body/glow masks stay strictly disjoint)
    V(u, -1, 2, 8, "gl_d", True); V(u, 0, 2, 8, "gl_d", True)
    V(u, -1, 2, 6, "ic_l"); V(u, 0, 2, 6, "ic_l")
    # Forward hunched head with glowing eyes
    B(u, -3, 2, -4, 0, 10, 12, "sn")
    B(u, -2, 1, -5, -4, 10, 11, "pupil")
    V(u, -2, -5, 11, "eye", True); V(u, 1, -5, 11, "eye", True)
    B(u, -2, 1, -4, 0, 13, 13, "ic_l")
    # Swept-back ice horns
    for sx, ox in ((1, 0), (-1, -1)):
        ice_spike(u, (ox + sx * 1.8, -1.0, 12.5), (ox + sx * 4.0, 2.0, 15.5), 0.95, "ic", "ic_h")

    # Clawed arms
    if frame == "Attack_00":
        S(u, 3, 4, -1, 1, 9, 11, "ic_l")
        S(u, 4, 5, -2, 0, 11, 13, "nv")
        S(u, 4, 5, -3, -2, 13, 14, "ic_h")
    elif frame == "Attack_01":
        S(u, 3, 4, -6, -2, 7, 8, "ic_l")
        S(u, 3, 4, -9, -6, 5, 7, "nv")
        S(u, 2, 4, -10, -10, 5, 6, "ic_h")
    else:
        # Left (+X) swings -swing, right (-X) swings +swing
        B(u, 3, 4, -2 - swing, -swing, 7, 8, "ic_l")
        B(u, 3, 4, -5 - swing, -2 - swing, 6, 7, "nv")
        V(u, 3, -6 - swing, 6, "ic_h")
        B(u, -5, -4, -2 + swing, swing, 7, 8, "ic_l")
        B(u, -5, -4, -5 + swing, -2 + swing, 6, 7, "nv")
        V(u, -4, -6 + swing, 6, "ic_h")

    merge(p, u, 0, lean, bob)
    top_light(p)
    return p


# ---------------------------------------------------------------------------------------------------------
def _yeti_body(u):
    """Variant B torso, frosty mane, glacier back spikes, tusks and left arm placeholder (no arms)."""
    u.ellipsoid((0.0, 0.3, 9.5), (5.5, 4.0, 4.6), C["fu_d"])
    u.ellipsoid((0.0, 1.8, 12.5), (5.2, 3.8, 3.8), C["fu"])
    B(u, -4, 3, -4, 2, 14, 16, "sn_l")              # frosty white shoulder mane
    # Glacier crystal ridge erupting from the hunched back
    ice_spike(u, (-1.5, 2.5, 14.5), (-2.5, 5.0, 21.5), 1.8, "ic_d", "ic_h")
    ice_spike(u, (2.0, 2.0, 14.0), (3.5, 4.5, 20.5), 1.6, "ic", "ic_h")
    ice_spike(u, (0.0, 3.5, 12.5), (0.5, 6.5, 18.0), 1.4, "ic", "gl_l", glow_tip=True)
    # Recessed fierce face with upturned tusks
    B(u, -2, 1, -7, -3, 10, 14, "sk")
    V(u, -2, -7, 13, "eye", True); V(u, 1, -7, 13, "eye", True)
    B(u, -1, 0, -7, -7, 10, 11, "mouth")
    V(u, -2, -8, 10, "sn_h"); V(u, -2, -8, 11, "sn_h")
    V(u, 1, -8, 10, "sn_h"); V(u, 1, -8, 11, "sn_h")
    B(u, -3, 2, -7, -4, 14, 15, "sn_l")


def yeti(frame):
    """Variant B (glacier-backed hulk): Idle, Walk_00..03, Attack_00..01 (ice club arm raised, then slammed)."""
    p = Part(frame, (0, 0, 0))
    gait = GAIT.get(frame, GAIT["Idle"])
    lean = 0
    left_s = -gait[3]
    if frame == "Attack_00":
        gait = ((0, 0), (1, 0), 0, 0)
        left_s = -1
    elif frame == "Attack_01":
        gait = ((-1, 0), (1, 0), 0, 0)
        lean = -1
        left_s = 1
    bob, swing = gait[2], gait[3]
    legs(p, (2, 4), (-5, -3), 6, gait, leg="fu_d", foot="sk_d", depth=(-1, 1), foot_front=1, foot_h=2)

    u = Part("u", (0, 0, 0))
    _yeti_body(u)
    # Left arm (+X)
    B(u, 5, 7, -3 + left_s, 0 + left_s, 9, 13, "fu")
    B(u, 5, 7, -6 + left_s, -3 + left_s, 8, 10, "sk")
    # Enormous right arm (-X) encased in a glacial-ice club/gauntlet
    if frame == "Attack_00":
        B(u, -9, -5, -1, 2, 12, 17, "fu")
        B(u, -10, -6, 0, 3, 17, 22, "ic")
        B(u, -11, -6, -1, 4, 21, 24, "ic_l")
        ice_spike(u, (-9.5, 1.5, 22.0), (-11.5, 3.5, 26.0), 1.3, "ic_l", "ic_h")
    elif frame == "Attack_01":
        B(u, -9, -5, -6, -1, 9, 13, "fu")
        B(u, -10, -6, -10, -5, 4, 9, "ic")
        B(u, -11, -6, -14, -8, 0, 4, "ic_l")
        ice_spike(u, (-9.5, -11.0, 3.0), (-11.5, -15.5, 5.5), 1.2, "ic_l", "ic_h")
    else:
        s = swing
        B(u, -8, -5, -2 + s, 1 + s, 9, 14, "fu")
        B(u, -10, -5, -4 + s, 1 + s, 2, 9, "ic")
        B(u, -10, -6, -5 + s, 1 + s, 0, 3, "ic_l")
        ice_spike(u, (-9.0, -1.0 + s, 6.0), (-11.2, -2.0 + s, 10.5), 1.2, "ic_l", "ic_h")

    merge(p, u, 0, lean, bob)
    if bob and not frame.startswith("Attack"):
        for q in [q for q in p.vox if q[2] == bob and p.vox[q][0] == C["ic_l"] and q[0] <= -6]:
            p.vox[(q[0], q[1], 0)] = (C["ic_l"], False)
    top_light(p)
    return p


# ---------------------------------------------------------------------------------------------------------
def snowman_archer(frame):
    """Variant A (top-hat gentleman): Idle, Walk_00..03, Shoot_00..01.
    Face socket stays solid at x in [-1, 0], y = -3, z in [13, 14] on Idle/Walk/Shoot_00 so the separate
    child Nose at pivot (0, -3, 14) sits flush without gaps or clipping."""
    p = Part(frame, (0, 0, 0))
    bob = 1 if frame in ("Walk_01", "Walk_03") else 0
    waddle = -1 if frame == "Walk_00" else (1 if frame == "Walk_02" else 0)
    arm_swing = 1 if frame == "Walk_00" else (-1 if frame == "Walk_02" else 0)

    if frame == "Shoot_00":
        # Wind-up: leaned back, arms pulled wide back; front face still touches y = -3 for the attached Nose
        p.ellipsoid((0.0, -0.4, 3.6), (4.6, 4.4, 3.6), C["sn"])
        p.ellipsoid((0.0, 0.7, 8.6), (3.7, 3.6, 3.0), C["sn_l"])
        for z in (7, 9):
            V(p, -1, -3, z, "coal"); V(p, 0, -3, z, "coal")
        B(p, -4, 3, -3, 4, 11, 12, "nv")
        B(p, 2, 4, -4, -2, 9, 11, "nv_l")
        B(p, 3, 4, -4, -3, 7, 8, "nv_l")
        # Head tilted back (+Y) with extended front depth so y = -3 stays solid behind Nose
        p.ellipsoid((0.0, 0.3, 14.1), (3.4, 3.6, 2.8), C["sn_l"])
        V(p, -2, -3, 15, "eye", True); V(p, 1, -3, 15, "eye", True)
        V(p, -3, -3, 15, "coal"); V(p, 2, -3, 15, "coal")
        V(p, -2, -3, 13, "coal"); V(p, 1, -3, 13, "coal")
        # Top hat tilted back
        for x in range(-5, 5):
            for y in range(-1, 7):
                if math_hypot(x + 0.5, y - 2.0) <= 4.1:
                    V(p, x, y, 17, "nv_d")
        for z in range(18, 22):
            for x in range(-3, 3):
                for y in range(0, 6):
                    if math_hypot(x + 0.5, y - 2.0) <= 2.8:
                        V(p, x, y, z, "ic" if z == 18 else "nv")
        # Twig arms flung back in wind-up
        line(p, (3.8, 0.5, 10.0), (5.5, 2.8, 12.2), "wo", 0.55, 0.45)
        line(p, (5.5, 2.8, 12.2), (6.0, 3.8, 13.5), "wo_l", 0.4, 0.35)
        line(p, (-4.0, 0.5, 10.0), (-5.8, 2.5, 11.5), "wo", 0.55, 0.45)
        top_light(p)
        return p

    if frame == "Shoot_01":
        # Release: lunged forward as the carrot nose fires off (rendered without Nose)
        p.ellipsoid((0.0, 0.5, 3.6), (4.6, 4.4, 3.6), C["sn"])
        p.ellipsoid((0.0, -1.2, 8.5), (3.7, 3.5, 3.0), C["sn_l"])
        for z in (7, 9):
            V(p, -1, -5, z, "coal"); V(p, 0, -5, z, "coal")
        B(p, -4, 3, -5, 2, 11, 12, "nv")
        # Scarf tail whipped backward (+Y) by the lunge
        B(p, 2, 4, 1, 3, 9, 11, "nv_l")
        B(p, 3, 4, 3, 4, 8, 9, "nv_l")
        # Head pitched forward (clean intact face, no nose)
        p.ellipsoid((0.0, -2.2, 13.6), (3.4, 3.3, 2.8), C["sn_l"])
        V(p, -2, -5, 15, "eye", True); V(p, 1, -5, 15, "eye", True)
        V(p, -3, -5, 15, "coal"); V(p, 2, -5, 15, "coal")
        V(p, -2, -5, 13, "coal"); V(p, 1, -5, 13, "coal")
        # Top hat pitched forward
        for x in range(-5, 5):
            for y in range(-4, 4):
                if math_hypot(x + 0.5, y + 1.0) <= 4.1:
                    V(p, x, y, 16, "nv_d")
        for z in range(17, 21):
            for x in range(-3, 3):
                for y in range(-3, 3):
                    if math_hypot(x + 0.5, y + 1.0) <= 2.8:
                        V(p, x, y, z, "ic" if z == 17 else "nv")
        # Both twig arms thrust forward
        line(p, (3.8, -1.5, 9.8), (5.6, -6.5, 11.4), "wo", 0.55, 0.45)
        line(p, (5.6, -6.5, 11.4), (5.2, -7.8, 12.6), "wo_l", 0.4, 0.35)
        line(p, (-4.0, -1.5, 9.8), (-5.6, -6.2, 11.0), "wo", 0.55, 0.45)
        top_light(p)
        return p

    # Idle & Walk_00..03
    p.ellipsoid((waddle * 0.5, 0.2, 3.6), (4.6, 4.4, 3.6), C["sn"])
    u = Part("u", (0, 0, 0))
    u.ellipsoid((0.0, 0.0, 8.6), (3.7, 3.5, 3.0), C["sn_l"])
    for z in (7, 9):
        V(u, -1, -4, z, "coal"); V(u, 0, -4, z, "coal")
    B(u, -4, 3, -4, 3, 11, 12, "nv")
    B(u, 2 + waddle, 4 + waddle, -5, -3, 9, 11, "nv_l")
    B(u, 3 + waddle, 4 + waddle, -5, -4, 7, 8, "nv_l")
    # Solid snow face at y = -3
    u.ellipsoid((0.0, -0.2, 14.0), (3.4, 3.3, 2.8), C["sn_l"])
    V(u, -2, -3, 15, "eye", True); V(u, 1, -3, 15, "eye", True)
    V(u, -3, -3, 15, "coal"); V(u, 2, -3, 15, "coal")
    V(u, -2, -3, 13, "coal"); V(u, 1, -3, 13, "coal")
    # Tall navy top hat shifted back (+Y), gently swaying with waddle
    hat_dx = -waddle * 0.6
    for x in range(-5, 5):
        for y in range(-2, 6):
            if math_hypot(x + 0.5 - hat_dx, y - 1.0) <= 4.1:
                V(u, x, y, 17, "nv_d")
    for z in range(18, 22):
        for x in range(-4, 4):
            for y in range(-1, 5):
                if math_hypot(x + 0.5 - hat_dx, y - 1.0) <= 2.8:
                    V(u, x, y, z, "ic" if z == 18 else "nv")
    # Twig arms
    line(u, (3.8, 0.0, 9.8), (6.2, -4.2 - arm_swing, 10.8), "wo", 0.55, 0.45)
    line(u, (6.2, -4.2 - arm_swing, 10.8), (6.2, -5.6 - arm_swing, 12.2), "wo_l", 0.4, 0.35)
    line(u, (-4.0, 0.0, 9.8), (-6.2, -2.5 + arm_swing, 8.5), "wo", 0.55, 0.45)
    merge(p, u, 0, 0, bob)
    top_light(p)
    return p


def snowman_nose():
    """Separate Nose part at face-socket pivot (0, -3, 14) voxels -> (0, 1.4, 0.3) m in Unity."""
    nose = Part("Nose", (0.0, -3.0, 14.0))
    _build_carrot_nose(nose, -1, 0, y_socket=-3, zc=13, length=6)
    return nose


def math_hypot(a, b):
    return (a * a + b * b) ** 0.5


# ---------------------------------------------------------------------------------------------------------
def ice_mage(frame):
    """Variant B (glacial priestess): Idle, Walk_00..03 (hem sways), Cast_00..01 (orb raised, then thrust)."""
    p = Part(frame, (0, 0, 0))
    gait = GAIT.get(frame, GAIT["Idle"])
    bob, swing = gait[2], gait[3]
    lean = -1 if frame == "Cast_01" else 0
    # Bottom hem stays grounded on z = 0..1 and sways with the steps
    for z in range(0, 2):
        B(p, -5 + swing, 4 + swing, -4, 3, z, z, "ic_d")
    for x, y in ((-5, -1), (4, 0), (-3, 3), (2, -4)):
        carve(p, x + swing, x + swing, y, y, 0, 0)

    u = Part("u", (0, 0, 0))
    for z in range(2, 11):
        w = 5 - z // 3
        d = 4 - z // 4
        col = "nv" if z < 7 else "ic"
        B(u, -w, w - 1, -d, d - 1, z, z, col)
    B(u, -2, 1, -4, -3, 2, 11, "ic_l")                # pale front panel
    # High dramatic fan collar of blue ice shards
    for sx in (-1, 1):
        ice_spike(u, (sx * 3.0, 1.5, 12.0), (sx * 6.5, 2.5, 20.5), 1.3, "ic", "ic_h")
        ice_spike(u, (sx * 5.0, 1.0, 11.5), (sx * 8.0, 1.5, 17.0), 1.1, "ic_d", "ic_l")
    ice_spike(u, (0.0, 2.0, 13.0), (0.0, 3.0, 22.0), 1.4, "ic", "ic_h")
    # Head, glowing eyes, silver braids, frost tiara
    B(u, -2, 1, -5, -2, 12, 16, "sk_l")
    V(u, -2, -5, 14, "eye", True); V(u, 1, -5, 14, "eye", True)
    B(u, -3, 2, -3, 0, 13, 17, "sn_h")
    S(u, 2, 2, -4, -4, 9, 13, "sn_h")
    B(u, -3, 2, -5, -4, 17, 17, "ic_h")
    V(u, -3, -5, 18, "ic_h"); V(u, 2, -5, 18, "ic_h")
    B(u, -1, 0, -5, -5, 18, 19, "gl_l", True)

    # Left hand (+X) and tintable near-white orb: idle/walk, raised, thrust forward
    if frame == "Cast_00":
        B(u, 4, 5, -3, -1, 10, 15, "nv")
        B(u, 4, 5, -3, -2, 16, 16, "ic_l")
        u.ellipsoid((5.0, -2.5, 19.2), (1.7, 1.7, 1.7), C["orb"], True)
    elif frame == "Cast_01":
        B(u, 4, 5, -9, -3, 11, 12, "nv")
        B(u, 4, 5, -10, -10, 11, 12, "ic_l")
        u.ellipsoid((5.0, -12.5, 12.5), (1.7, 1.7, 1.7), C["orb"], True)
    else:
        B(u, 4, 5, -6 - swing, -2 - swing, 8, 9, "nv")
        B(u, 4, 5, -8 - swing, -7 - swing, 8, 8, "ic_l")
        u.ellipsoid((5.0, -7.5 - swing, 11.8), (1.6, 1.6, 1.6), C["orb"], True)

    # Right hand (-X) holding tall icicle spear-staff, swinging with the steps
    s = 1 if frame == "Cast_00" else (-1 if frame == "Cast_01" else swing)
    B(u, -6, -5, -4 + s, -1 + s, 8, 10, "nv")
    for z in range(0, 18):
        V(u, -7, -5 + s, z, "ir")
    ice_spike(u, (-7.0, -5.0 + s, 18.0), (-7.0, -5.0 + s, 23.0), 1.2, "ic", "ic_h")

    merge(p, u, 0, lean, bob)
    fill_to_floor(p, "ir", bob)
    top_light(p)
    return p


# ---------------------------------------------------------------------------------------------------------
def ice_golem_shell(frame):
    """Variant B (permafrost monolith): Shell_Idle, Shell_Walk_00..03."""
    p = Part(frame, (0, 0, 0))
    (ldy, ldz), (rdy, rdz), bob, swing = GAIT[frame.split("_", 1)[1]]
    for (x0, x1), dy, dz in (((2, 4), ldy, ldz), ((-5, -3), rdy, rdz)):
        B(p, x0, x1, -2 + dy, 1 + dy, 2 + dz, 6 + bob, "st")
        B(p, x0, x1, -2 + dy, 1 + dy, dz, 1 + dz, "ic_d")

    u = Part("u", (0, 0, 0))
    B(u, -5, 4, -3, 3, 7, 17, "st")
    B(u, -5, 4, -3, -3, 11, 11, "st_d")
    B(u, -5, 4, 3, 3, 11, 11, "st_d")
    B(u, -6, 5, -2, 3, 17, 18, "sn_l")
    carve(u, -3, 2, -2, 0, 17, 18)
    for x, z in ((-4, 9), (-3, 9), (-2, 10), (-1, 11), (0, 12), (1, 12), (2, 13), (3, 14), (4, 15)):
        V(u, x, -3, z, "gl", True)
    for x, y in ((-4, 0), (-3, 1), (-1, 1), (0, 2), (2, 1), (3, 2), (-2, -1), (1, -1)):
        z = column_top(u, x, y)
        if z is not None:
            V(u, x, y, z, "gl_l", True)
    ice_spike(u, (-3.0, 2.5, 17.5), (-4.0, 4.0, 22.8), 1.5, "ic", "gl_l", glow_tip=True)
    ice_spike(u, (3.0, 2.5, 17.5), (4.0, 4.0, 22.4), 1.5, "ic", "gl_l", glow_tip=True)
    ice_spike(u, (0.0, 3.0, 17.5), (0.0, 4.8, 23.5), 1.7, "ic_d", "ic_h")
    B(u, -2, 1, -5, -2, 14, 17, "st_l")
    B(u, -2, 1, -5, -5, 15, 15, "pupil")
    V(u, -2, -5, 15, "eye", True); V(u, 1, -5, 15, "eye", True)
    # Massive permafrost hammer arms swinging opposite the legs
    for side, s in ((1, -swing), (-1, swing)):
        a0, a1 = (6, 9) if side > 0 else (-10, -7)
        B(u, a0, a1, -2 + s, 2 + s, 9, 17, "st")
        B(u, a0, a1, -4 + s, 1 + s, 2, 8, "st_d")
        B(u, a0, a1, -5 + s, -4 + s, 2, 4, "ic_l")

    merge(p, u, 0, 0, bob)
    top_light(p)
    return p


def ice_golem_core(frame):
    """Variant A's core (frost-crystal spider): Core_Idle, Core_Walk_00..03."""
    p = Part(frame, (0, 0, 0))
    la, lb, bob = CORE_GAIT[frame.split("_", 1)[1]]
    u = Part("u", (0, 0, 0))
    u.ellipsoid((0.0, -0.5, 6.2), (2.8, 2.6, 2.5), C["gl"], True)
    u.ellipsoid((0.0, -0.5, 7.2), (1.6, 1.6, 1.6), C["gl_h"], True)
    B(u, -3, 2, -3, 2, 4, 5, "ic_d")
    B(u, -2, 1, -4, -3, 5, 7, "nv")
    S(u, 2, 2, -2, 1, 7, 8, "ic_l")
    V(u, -2, -4, 6, "eye", True); V(u, 1, -4, 6, "eye", True)
    merge(p, u, 0, 0, bob)

    for sx in (1, -1):
        for front in (True, False):
            lift = la if (front == (sx > 0)) else lb
            fy, ky = (-2.0, -4.5) if front else (1.5, 3.8)
            ty = (ky - 0.6) if front else (ky + 0.6)
            step = -1.2 if lift else 0.0
            line(p, (sx * 2.5, fy, 5.5 + bob), (sx * 5.2, ky + step, 6.8 + bob + lift), "ic_l", 0.65, 0.55)
            line(p, (sx * 5.2, ky + step, 6.8 + bob + lift), (sx * 6.5, ty + step, 0.5 + lift), "ic_h", 0.55, 0.35)
    top_light(p)
    return p


# ---------------------------------------------------------------------------------------------------------
def carrot_part():
    """Symmetric voxel carrot projectile, 1.0 m long, centred at (0.5, 0.5, 0.5), tip pointing forward (-Y)."""
    p = Part("Carrot", (0.5, 0.5, 0.5))
    for y, col in ((1, "ca_d"), (0, "ca")):
        B(p, -1, 1, y, y, 0, 0, col)
        B(p, 0, 0, y, y, -1, 1, col)
    B(p, -1, 1, -1, -1, 0, 0, "ca_l")
    B(p, 0, 0, -4, -2, 0, 0, "ca_l")
    V(p, 0, -5, 0, "ca_h")
    V(p, 0, 2, 0, "lf")
    V(p, -1, 3, 1, "lf_l"); V(p, -2, 4, 1, "lf_l")
    V(p, 1, 3, 1, "lf_l"); V(p, 2, 4, 1, "lf_l")
    V(p, 0, 3, -1, "lf_d"); V(p, 0, 4, -1, "lf")
    top_light(p)
    return p


FINAL = {
    "FrostSlime": (frost_slime, WALK, "frost"),
    "Snowling": (snowling, WALK + ["Attack_00", "Attack_01"], "map3"),
    "Yeti": (yeti, WALK + ["Attack_00", "Attack_01"], "map3"),
    "SnowmanArcher": (snowman_archer, WALK + ["Shoot_00", "Shoot_01"], "map3"),
    "IceMage": (ice_mage, WALK + ["Cast_00", "Cast_01"], "map3"),
}


def _assert_disjoint_glow_palette(models):
    """GlowMaskBaker merges body + glow in one draw call only if glow and body texels never overlap on a palette."""
    by_pal = {}
    for m in models.values():
        key = tuple(m.palette)
        body, glow = by_pal.setdefault(key, (set(), set()))
        for part in m.parts:
            for col, is_glow in part.vox.values():
                (glow if is_glow else body).add(col)
    for key, (body, glow) in by_pal.items():
        overlap = body & glow
        assert not overlap, f"Palette glow/body colour conflict on indices {sorted(overlap)}"


def build_final_models(names=None):
    out = {}
    for name in names or list(FINAL) + ["IceGolem", "Carrot"]:
        if name == "Carrot":
            m = VoxelModel(name, MAP3)
            m.add(carrot_part())
        elif name == "IceGolem":
            m = VoxelModel(name, MAP3)
            for f in WALK:
                m.add(ice_golem_shell("Shell_" + f))
            for f in WALK:
                m.add(ice_golem_core("Core_" + f))
        else:
            fn, frames, pal = FINAL[name]
            m = VoxelModel(name, FROST_A if pal == "frost" else MAP3)
            for f in frames:
                m.add(fn(f))
            if name == "SnowmanArcher":
                m.add(snowman_nose())
        out[name] = m
    _assert_disjoint_glow_palette(out)
    return out

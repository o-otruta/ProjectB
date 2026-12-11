"""Map 1 (Golem / oil, night forest) enemy candidates for the author's pick (Sprint 22.3). Two variants per enemy.
Needs voxel_boss_builder.py in the same namespace:

    ns = {}
    exec(open(r"<repo>/ArtSources/Blender/voxel_boss_builder.py", encoding="utf-8").read(), ns)
    exec(open(r"<repo>/ArtSources/Blender/enemies/Map1/map1_enemies.py", encoding="utf-8").read(), ns)
    models = ns["build_models"]()      # {"GoblinBrawler_A": VoxelModel, ...}

Conventions (voxel_boss_builder): voxel 0.1 m, X right, -Y = FRONT, Z up, ground z = 0, centred on x = 0.
Every model is a single part "Idle" pivoted at the ground centre; walk / attack frames come after the pick.

Art direction (CONTEXT 7, Docs/Handoff/20_art_pass.md):
- Shape is carried by big blocks and a silhouette that reads from the 59 deg camera at ~30 px per metre;
  one or two colour accents per model, 3-4 discrete tones per material (lighter on top-facing voxels).
- Night palette: muted bodies, light silhouettes, no red (red = danger only), no lime (poison), no sea-green
  (slimes). Goblin caps stay dark indigo. Glow (palette_glow) is reserved for eyes, orbs and oil bubbles.
- One shared 64-entry palette (MAP1) for the whole family, so the picked models can share one atlas.
"""

import math

# ---------------------------------------------------------------------------------------------------------
# Shared palette (sRGB). Names -> index. Ramps are dark, base, light(, highlight).
_PAL = [
    # goblin skin (olive, from the night goblin remap)
    ("gs_d", "#3d4b30"), ("gs", "#6c814e"), ("gs_l", "#97a870"), ("gs_h", "#b8c690"),
    # indigo cloth (goblin caps and hoods)
    ("in_d", "#252a40"), ("in", "#38405e"), ("in_l", "#535e7e"), ("in_h", "#7280a6"),
    # leather
    ("le_d", "#3a2a22"), ("le", "#5e3c28"), ("le_l", "#885834"), ("le_h", "#b67e4c"),
    # wood
    ("wo_d", "#3e2a1c"), ("wo", "#64452a"), ("wo_l", "#8c663e"),
    # steel (blades)
    ("st_d", "#4a5262"), ("st", "#7d889a"), ("st_l", "#b4c0d0"), ("st_h", "#e6eef8"),
    # bone / tusks
    ("bo_d", "#968a6c"), ("bo", "#cbbf9e"), ("bo_h", "#ece4cc"),
    # stones (thrown rocks): grey-brown, so they read as stone, not steel
    ("rk_d", "#554e46"), ("rk", "#847a6e"), ("rk_l", "#b0a798"),
    # orc skin (grey-green, darker and cooler than the goblins)
    ("os_d", "#2c3b31"), ("os", "#4a6150"), ("os_l", "#6d8a6c"), ("os_h", "#94ad8c"),
    # dark iron (orc armour)
    ("ir_d", "#1f222a"), ("ir", "#363b47"), ("ir_l", "#545b6b"), ("ir_h", "#808a9c"),
    # brass trim
    ("br_d", "#6a4f26"), ("br", "#a07a3a"), ("br_l", "#d2aa5c"),
    # violet robe (goblin mage)
    ("vi_d", "#2c2340"), ("vi", "#483a66"), ("vi_l", "#6a588e"),
    # fur
    ("fu_d", "#463c34"), ("fu", "#6c5f50"), ("fu_l", "#968873"),
    # oil (variant A)
    ("oil_k", "#07080d"), ("oil_d", "#10121b"), ("oil", "#1b1e2b"), ("oil_l", "#2c3146"), ("oil_rim", "#8a9cc0"),
    ("sh_t", "#3fb4b4"), ("sh_v", "#8a62cc"), ("sh_g", "#d6b04e"), ("sh_h", "#eaf4ff"),
    # tar (variant B) and its glowing bubbles
    ("ta_d", "#140e0b"), ("ta", "#251b15"), ("ta_l", "#3c2e24"), ("bub", "#ffd462"),
    # eyes, mouths, glows
    ("eye", "#ffe27a"), ("eye_w", "#f2f0e2"), ("pupil", "#15121a"),
    # shaman orb: used by nothing else, near white, on palette_glow - tinted to the puddle element in game
    ("orb", "#ece8ff"),
]
assert len(_PAL) <= 64, len(_PAL)
MAP1 = [hx for _n, hx in _PAL]
C = {n: i for i, (n, _hx) in enumerate(_PAL)}

# Ramps used by the automatic top-light pass: base colour -> colour of top-facing voxels.
TOP_LIGHT = {
    "gs": "gs_l", "gs_l": "gs_h", "in": "in_l", "in_l": "in_h", "le": "le_l", "le_l": "le_h", "wo": "wo_l",
    "st": "st_l", "st_l": "st_h", "bo": "bo_h", "rk": "rk_l", "os": "os_l", "os_l": "os_h", "ir": "ir_l",
    "ir_l": "ir_h", "br": "br_l", "vi": "vi_l", "fu": "fu_l", "gs_d": "gs", "in_d": "in", "le_d": "le",
    "wo_d": "wo", "ir_d": "ir", "os_d": "os", "rk_d": "rk", "vi_d": "vi", "fu_d": "fu", "bo_d": "bo",
    "st_d": "st", "br_d": "br",
}


# ---------------------------------------------------------------------------------------------------------
# helpers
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


def top_light(part, skip=()):
    """Voxels facing the sky get the next lighter tone of their ramp (the 59 deg camera sees tops most)."""
    inv = {v: k for k, v in C.items()}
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


# --- goblin anatomy -----------------------------------------------------------------------------------
def goblin_head(part, z0, w=4, d=3, h=5, yc=0, skin="gs", ears=True, ear_len=3, eye="eye", nose=True,
                teeth=True):
    """Big goblin head: half-width w (x -w..w-1), half-depth d around yc, height h from z0.
    Long horizontal ears, two glowing eyes, a nose voxel and a dark mouth with one bone tooth."""
    B(part, -w, w - 1, yc - d, yc + d - 1, z0, z0 + h - 1, skin)
    # jaw: slightly narrower bottom row reads as a chin from the front
    carve(part, -w, -w, yc - d, yc - d, z0, z0)
    carve(part, w - 1, w - 1, yc - d, yc - d, z0, z0)
    if ears:
        ez = z0 + h - 3
        for i in range(ear_len):
            # long ears angled up like the current Goblin Shooter's: 2 tall near the head, 1 at the tip
            zt = ez + i
            hh = 1 if i >= ear_len - 1 else 2
            S(part, w + i, w + i, yc - 1, yc, zt, zt + hh - 1, "gs" if skin == "gs" else skin)
    fy = yc - d
    ez = z0 + h - 3
    for x in (-3, -2, 1, 2) if w >= 4 else (-2, 1):
        V(part, x, fy, ez, eye, glow=True)
    if nose:
        V(part, -1, fy - 1, ez - 1, "gs_l" if skin == "gs" else skin)
        V(part, 0, fy - 1, ez - 1, "gs_l" if skin == "gs" else skin)
    for x in range(-2, 2):
        V(part, x, fy, z0, "pupil")
    if teeth:
        V(part, 1, fy, z0, "bo_h")
        V(part, -2, fy, z0 + 0, "bo_h")


def goblin_body(part, z_hip=3, z_top=7, w=3, d=2, tunic="le", legs="le_d", feet="le_d", skin_arms="gs",
                arm_l=True, arm_r=True):
    # legs + feet
    S(part, 1, 2, -1, 0, 0, z_hip - 1, legs)
    S(part, 1, 2, -2, 0, 0, 0, feet)
    # torso
    B(part, -w, w - 1, -d, d - 1, z_hip, z_top, tunic)
    B(part, -w, w - 1, -d, d - 1, z_hip, z_hip, "le_d")  # belt
    V(part, 0, -d, z_hip, "br")
    V(part, -1, -d, z_hip, "br")
    if arm_l:
        B(part, w, w + 1, -1, 0, z_hip, z_top, skin_arms)
    if arm_r:
        B(part, -w - 2, -w - 1, -1, 0, z_hip, z_top, skin_arms)


def goblin_cap(part, z0, w=4, d=3, yc=0, col="in"):
    """The night goblin's dark indigo cap: a band and a domed top."""
    B(part, -w, w - 1, yc - d, yc + d - 1, z0, z0, "in_d")
    B(part, -w + 1, w - 2, yc - d + 1, yc + d - 2, z0 + 1, z0 + 1, col)
    B(part, -w + 2, w - 3, yc - d + 2, yc + d - 3, z0 + 2, z0 + 2, col)


# ---------------------------------------------------------------------------------------------------------
# Goblin Brawler (new melee fodder): smaller than the shooter (~1.2 m), crouched, weapon up.
def build_goblin_brawler_a(name="GoblinBrawler_A"):
    """A - "Cleaver runner": hunched, head pushed forward, tight indigo hood with a tail,
    a big pale steel cleaver raised over the shoulder. Steel is the light accent."""
    m = VoxelModel(name, MAP1)
    p = m.add(Part("Idle", (0, 0, 0)))
    # stride: one leg forward, one back
    B(p, 1, 2, -2, -1, 0, 2, "gs_d")
    B(p, -3, -2, 0, 1, 0, 2, "gs_d")
    B(p, 1, 2, -3, -1, 0, 0, "le_d")
    B(p, -3, -2, 0, 2, 0, 0, "le_d")
    # loincloth + hunched torso (shifted forward as it rises)
    B(p, -3, 2, -2, 1, 3, 3, "le_d")
    V(p, -1, -2, 3, "br"); V(p, 0, -2, 3, "br")
    B(p, -3, 2, -2, 1, 4, 5, "gs")
    B(p, -3, 2, -3, 0, 6, 6, "gs")
    # head forward and low
    goblin_head(p, 7, w=4, d=3, h=4, yc=-2, ear_len=4)
    # bare olive skull (melee goblins go capless: the top of the head reads skin, not the shooter's indigo);
    # only a dark rag tied at the back of the neck, its tail flapping back
    B(p, -3, 2, -4, 0, 11, 11, "gs")
    B(p, -4, 3, 0, 1, 7, 9, "in_d")
    B(p, -1, 0, 2, 3, 9, 9, "in")
    B(p, -1, 0, 4, 4, 8, 8, "in_d")
    # free arm reaching forward (claws)
    B(p, 3, 4, -3, -1, 4, 5, "gs")
    V(p, 3, -4, 4, "bo_h"); V(p, 4, -4, 4, "bo_h")
    # weapon arm thrust forward with a broad cleaver held flat: a big pale slab in front, seen from above
    B(p, -6, -5, -4, -1, 6, 7, "gs")
    B(p, -6, -5, -6, -5, 7, 7, "le")             # grip
    B(p, -9, -4, -11, -7, 7, 7, "st")            # blade (2 thick)
    B(p, -9, -4, -11, -7, 8, 8, "st")
    B(p, -8, -5, -12, -12, 7, 8, "st")           # rounded tip
    B(p, -10, -10, -11, -7, 7, 8, "st_d")        # spine on the outer side
    B(p, -3, -3, -11, -7, 7, 7, "st_h")          # edge glint on the inner side
    top_light(p)
    return m


def build_goblin_brawler_b(name="GoblinBrawler_B"):
    """B - "Bone club": stockier, bandana with a knot instead of a cap, bone necklace,
    a wooden club studded with bone spikes slung over the shoulder (crosses the silhouette diagonally)."""
    m = VoxelModel(name, MAP1)
    p = m.add(Part("Idle", (0, 0, 0)))
    S(p, 1, 2, -1, 0, 0, 1, "gs_d")
    S(p, 1, 3, -2, 0, 0, 0, "le_d")
    B(p, -3, 2, -2, 1, 2, 2, "le_d")
    B(p, -4, 3, -2, 1, 3, 6, "gs")               # wide belly
    B(p, -3, 2, -3, -3, 3, 5, "gs")              # pot belly
    B(p, -4, 3, -2, 1, 2, 2, "le")               # skirt
    V(p, -1, -3, 2, "br"); V(p, 0, -3, 2, "br")
    # bone necklace
    for x in (-3, -1, 1):
        V(p, x, -3, 6, "bo_h")
    goblin_head(p, 7, w=4, d=3, h=5, yc=-1, ear_len=4)
    # bald olive dome with a dark topknot tied up with a bone ring
    B(p, -3, 2, -3, 0, 12, 12, "gs")
    B(p, -1, 0, -1, 0, 13, 14, "in_d")
    B(p, -1, 0, -1, 0, 13, 13, "bo")
    B(p, -1, 0, 0, 2, 15, 15, "in_d")
    V(p, -1, 3, 14, "in_d"); V(p, 0, 3, 14, "in_d")
    # arms: left fist forward, right hand on the club
    B(p, 4, 5, -3, -1, 3, 5, "gs")
    B(p, -6, -5, -1, 0, 4, 7, "gs")
    # club over the right shoulder: from the fist in front up and back
    for i in range(9):
        x = -6
        y = -2 + i
        z = 7 + i // 2 + (1 if i > 4 else 0)
        r = 0 if i < 3 else 1
        B(p, x - r, x + 1, y, y, z - r, z + 1, "wo")
    # bone spikes on the head of the club
    for (x, y, z) in ((-8, 4, 11), (-8, 6, 12), (-4, 5, 12), (-6, 5, 14), (-6, 7, 14), (-4, 7, 13)):
        V(p, x, y, z, "bo_h")
    top_light(p)
    return m


# ---------------------------------------------------------------------------------------------------------
# Goblin Shooter (rock thrower): the shooter's body and indigo cap, ~1.5 m, the crossbow replaced.
def _shooter_base(p, arm_r=True):
    goblin_body(p, z_hip=3, z_top=7, w=3, d=2, tunic="le", arm_r=arm_r)
    # shoulder strap
    for z in range(4, 8):
        V(p, -3 + (z - 4), -2, z, "le_d")
    goblin_head(p, 8, w=4, d=3, h=5, yc=0, ear_len=5)
    goblin_cap(p, 13)


def build_goblin_shooter_a(name="GoblinShooter_A"):
    """A - "Rock overhead": the right arm cocked high with a big grey stone above the head,
    a pouch of stones on the hip. The stone is the light accent seen from above."""
    m = VoxelModel(name, MAP1)
    p = m.add(Part("Idle", (0, 0, 0)))
    _shooter_base(p, arm_r=False)
    B(p, -6, -5, 0, 1, 6, 12, "gs")              # raised arm, slightly back
    p.ellipsoid((-5.5, 0.5, 14.8), (2.3, 2.3, 2.1), C["rk"])   # stone, round
    V(p, -7, -1, 15, "rk_d"); V(p, -4, 2, 13, "rk_d"); V(p, -4, -1, 14, "rk_d"); V(p, -6, 2, 16, "rk_d")
    # pouch with stones on the left hip
    B(p, 3, 5, -2, 0, 2, 4, "le")
    V(p, 4, -1, 5, "rk"); V(p, 3, -2, 5, "rk_d"); V(p, 5, 0, 5, "rk")
    top_light(p)
    return m


def build_goblin_shooter_b(name="GoblinShooter_B"):
    """B - "Stone carrier": a wicker basket heaped with stones on the back (a grey pile above the cap
    from the game camera) and a sling stone in the forward hand."""
    m = VoxelModel(name, MAP1)
    p = m.add(Part("Idle", (0, 0, 0)))
    _shooter_base(p)
    # basket on the back
    B(p, -4, 3, 2, 5, 5, 13, "wo")
    B(p, -3, 2, 3, 4, 13, 13, "rk", )
    for z in (6, 9, 12):
        B(p, -4, 3, 2, 5, z, z, "wo_d")             # wicker bands
    # stone heap
    B(p, -3, 2, 2, 5, 14, 14, "rk")
    B(p, -2, 1, 3, 4, 15, 15, "rk")
    for (x, y, z) in ((-4, 3, 14), (3, 4, 14), (-1, 2, 16), (0, 4, 16), (2, 2, 15)):
        V(p, x, y, z, "rk")
    for (x, y, z) in ((-3, 5, 14), (1, 3, 15), (-2, 2, 15)):
        V(p, x, y, z, "rk_d")
    # forward throwing arm with a stone
    carve(p, -5, -4, -1, 0, 3, 7)
    B(p, -6, -5, -3, -1, 6, 8, "gs")
    B(p, -7, -5, -5, -3, 8, 10, "rk")
    # sling strap hanging from the fist
    for z in range(4, 8):
        V(p, -6, -4, z, "le_h")
    top_light(p)
    return m


# ---------------------------------------------------------------------------------------------------------
# Goblin Mage (new): must differ from the shooter at a glance from above.
def build_goblin_mage_a(name="GoblinMage_A"):
    """A - "Hooded caster": a floor-length violet robe (a cone, no legs), a tall pointed hood
    bent backwards, the face in shadow with two glowing eyes, a staff taller than him with a glowing orb.
    The orb is the colour slot for the puddle element (tinted in game)."""
    m = VoxelModel(name, MAP1)
    p = m.add(Part("Idle", (0, 0, 0)))
    # robe cone
    for z in range(0, 9):
        w = 5 - z // 3
        d = 4 - z // 4
        B(p, -w, w - 1, -d, d - 1, z, z, "vi" if z > 0 else "vi_d")
    B(p, -4, 3, -4, 3, 3, 3, "vi_d")                 # hem band shadow
    B(p, -3, 2, -3, -3, 5, 5, "br")                  # sash
    # hood around the head
    B(p, -4, 3, -3, 3, 9, 13, "vi")
    B(p, -3, 2, -4, -4, 9, 12, "vi_d")               # hood opening frame
    B(p, -2, 1, -4, -4, 10, 11, "pupil")             # dark face
    V(p, -2, -4, 11, "eye", True); V(p, 1, -4, 11, "eye", True)
    V(p, -1, -5, 10, "gs"); V(p, 0, -5, 10, "gs")    # nose poking out
    # pointed hood tip, bending back
    B(p, -3, 2, -2, 2, 14, 14, "vi")
    B(p, -2, 1, -1, 2, 15, 15, "vi")
    B(p, -1, 0, 1, 3, 16, 16, "vi")
    B(p, -1, 0, 3, 4, 17, 17, "vi_l")
    # ears poke through the hood
    S(p, 4, 6, 0, 0, 11, 11, "gs")
    S(p, 4, 4, 0, 0, 12, 12, "gs")
    # sleeves; staff hand
    B(p, -7, -5, -2, 0, 5, 7, "vi")
    B(p, -6, -6, -2, -2, 6, 6, "gs")
    B(p, 4, 5, -2, 0, 5, 7, "vi")
    # staff
    B(p, -7, -7, -2, -2, 0, 18, "wo")
    B(p, -8, -6, -2, -2, 19, 19, "wo_d")             # claw
    V(p, -8, -2, 20, "wo_d"); V(p, -6, -2, 20, "wo_d")
    p.ellipsoid((-6.5, -1.5, 21.5), (1.7, 1.7, 1.8), C["orb"], True)   # orb
    top_light(p)
    return m


def build_goblin_mage_b(name="GoblinMage_B"):
    """B - "Antler shaman": a pale bone skull mask with glowing eye holes and wide antlers
    (the widest, palest shape from above), a fur mantle, bare goblin legs, a crooked totem staff
    with a glowing crystal."""
    m = VoxelModel(name, MAP1)
    p = m.add(Part("Idle", (0, 0, 0)))
    goblin_body(p, z_hip=3, z_top=7, w=3, d=2, tunic="le", arm_r=False)
    # fur mantle over shoulders and back
    B(p, -4, 3, -2, 2, 7, 8, "fu_d")
    B(p, -4, 3, 1, 2, 2, 6, "fu_d")
    S(p, 3, 4, -2, 2, 7, 8, "fu_d")
    goblin_head(p, 9, w=4, d=3, h=4, yc=0, ear_len=3, eye="eye", nose=False, teeth=False)
    # skull mask over the face (front layer + brow)
    B(p, -4, 3, -4, -4, 9, 12, "bo")
    B(p, -3, 2, -4, -4, 9, 9, "bo_d")
    carve(p, -3, -2, -4, -4, 11, 11)
    carve(p, 1, 2, -4, -4, 11, 11)
    V(p, -3, -3, 11, "eye", True); V(p, -2, -3, 11, "eye", True)
    V(p, 1, -3, 11, "eye", True); V(p, 2, -3, 11, "eye", True)
    for x in (-3, -1, 0, 2):
        V(p, x, -5, 9, "bo_h")                       # teeth row
    B(p, -4, 3, -3, 2, 13, 13, "in_d")               # dark cap under the antlers
    # antlers: thick beams up and outwards with two tines each (pale, the widest shape from above)
    for side in (-1, 1):
        sx = 1 if side > 0 else -1
        ox = 0 if side > 0 else -1
        p.capsule((ox + sx * 2.5, 0.5, 14.5), (ox + sx * 6.0, 0.5, 16.5), 1.0, 0.9, C["bo"])
        p.capsule((ox + sx * 6.0, 0.5, 16.5), (ox + sx * 9.0, 0.5, 17.5), 0.9, 0.7, C["bo"])
        p.capsule((ox + sx * 4.5, 0.0, 16.0), (ox + sx * 4.5, -1.5, 18.5), 0.8, 0.6, C["bo"])
        p.capsule((ox + sx * 7.5, 0.5, 17.0), (ox + sx * 7.5, 1.5, 20.0), 0.8, 0.6, C["bo"])
    # staff arm + crooked totem staff
    B(p, -6, -5, -2, -1, 4, 7, "gs")
    B(p, -8, -8, -2, -2, 0, 9, "wo")
    B(p, -7, -7, -2, -2, 10, 14, "wo")
    B(p, -8, -6, -3, -1, 15, 16, "wo_d")             # carved head
    V(p, -8, -4, 16, "bo_h")
    B(p, -8, -6, -3, -1, 17, 18, "orb", True)        # crystal
    V(p, -7, -2, 19, "orb", True); V(p, -7, -2, 20, "orb", True)
    # bone charms hanging from the staff
    V(p, -9, -2, 13, "bo_h"); V(p, -9, -2, 12, "le_l")
    top_light(p, skip=("bo",))
    return m


# ---------------------------------------------------------------------------------------------------------
# Orcs: grey-green skin, dark iron, brass trim, bone tusks. ~1.8-1.9 m like the current orcs.
def orc_face(p, z0, yc, w=3, eye_z=None, tusks=True):
    fy = yc
    ez = z0 + 2 if eye_z is None else eye_z
    V(p, -2, fy, ez, "eye", True); V(p, 1, fy, ez, "eye", True)
    B(p, -2, 1, fy, fy, ez + 1, ez + 1, "os_d")      # heavy brow
    if tusks:
        V(p, -3, fy - 1, z0, "bo_h"); V(p, 2, fy - 1, z0, "bo_h")
        V(p, -3, fy - 1, z0 + 1, "bo_h"); V(p, 2, fy - 1, z0 + 1, "bo_h")
    B(p, -1, 0, fy, fy, z0, z0, "pupil")


def build_orc_charger_a(name="OrcCharger_A"):
    """A - "Bull rusher": a hunched wedge - huge iron pauldrons, head low and forward under a helmet
    with long forward-curving bone horns (a V pointing where it will charge), small bowed legs, big fists."""
    m = VoxelModel(name, MAP1)
    p = m.add(Part("Idle", (0, 0, 0)))
    # bowed legs and boots
    S(p, 2, 4, -1, 1, 0, 3, "le")
    S(p, 2, 4, -2, 1, 0, 0, "ir")
    # belt and loin
    B(p, -5, 4, -3, 3, 4, 5, "le_d")
    B(p, -1, 0, -4, -4, 4, 5, "br")
    # big hunched torso leaning forward
    B(p, -6, 5, -3, 3, 6, 9, "os")
    B(p, -6, 5, -4, 2, 10, 12, "os")
    B(p, -5, 4, -4, -4, 6, 9, "os_l")                # chest front
    B(p, -5, 4, 3, 4, 10, 12, "os")                  # hump
    # pauldrons
    S(p, 5, 7, -3, 2, 11, 13, "ir")
    S(p, 5, 7, -3, 2, 11, 11, "ir_d")
    S(p, 7, 7, -3, 2, 11, 13, "br")
    # arms hanging forward with iron fists
    S(p, 6, 8, -3, 0, 6, 11, "os")
    S(p, 6, 9, -3, 0, 3, 5, "ir")
    # head forward and low
    B(p, -3, 2, -8, -4, 10, 13, "os")
    orc_face(p, 10, -9, eye_z=12)
    B(p, -3, 2, -9, -9, 10, 11, "os")                # snout front
    V(p, -2, -9, 12, "eye", True); V(p, 1, -9, 12, "eye", True)
    # helmet
    B(p, -4, 3, -8, -3, 14, 15, "ir")
    B(p, -3, 2, -7, -4, 16, 16, "ir")
    B(p, -4, 3, -9, -9, 13, 13, "ir_d")              # visor rim
    B(p, -1, 0, -7, -3, 17, 17, "br")                # crest
    # horns: thick, out of the helmet sides, forward, then up (a pale V pointing at the charge)
    for sx, ox in ((1, 0), (-1, -1)):
        p.capsule((ox + sx * 3.5, -6.0, 15.0), (ox + sx * 7.0, -8.0, 15.5), 1.4, 1.3, C["bo"])
        p.capsule((ox + sx * 7.0, -8.0, 15.5), (ox + sx * 7.5, -12.0, 16.0), 1.3, 1.0, C["bo"])
        p.capsule((ox + sx * 7.5, -12.0, 16.0), (ox + sx * 5.5, -14.5, 17.0), 1.0, 0.5, C["bo_h"])
    top_light(p, skip=("bo",))
    return m


def build_orc_charger_b(name="OrcCharger_B"):
    """B - "Ram bearer": an upright orc with a dark topknot carrying a log battering ram with an iron cap
    and brass bands under both arms - a long beam pointing in the charge direction."""
    m = VoxelModel(name, MAP1)
    p = m.add(Part("Idle", (0, 0, 0)))
    # legs in a stride
    B(p, 1, 3, -3, -1, 0, 5, "le")
    B(p, -4, -2, 1, 3, 0, 5, "le")
    B(p, 1, 3, -4, -1, 0, 0, "ir")
    B(p, -4, -2, 1, 4, 0, 0, "ir")
    # torso
    B(p, -5, 4, -2, 2, 6, 7, "le_d")
    B(p, -5, 4, -2, 2, 8, 12, "os")
    B(p, -4, 3, -3, -3, 8, 11, "os_l")
    B(p, -5, 4, -2, 2, 6, 6, "le")
    # shoulder strap and single pauldron
    for z in range(7, 13):
        V(p, 2 - (z - 7), -3, z, "le_d")
    B(p, 4, 7, -2, 2, 12, 13, "ir")
    B(p, 7, 7, -2, 2, 12, 13, "br")
    # head + topknot
    B(p, -3, 2, -3, 2, 13, 16, "os")
    orc_face(p, 13, -4, eye_z=15)
    B(p, -3, 2, -4, -4, 13, 14, "os")
    V(p, -2, -4, 15, "eye", True); V(p, 1, -4, 15, "eye", True)
    B(p, -1, 0, 0, 1, 17, 18, "in_d")
    B(p, -1, 0, 1, 3, 19, 19, "in_d")
    V(p, -1, 4, 18, "in_d"); V(p, 0, 4, 18, "in_d")
    # arms wrapped around the ram
    S(p, 5, 6, -2, 1, 8, 11, "os")
    S(p, 5, 6, -4, -1, 7, 8, "os")
    # ram: log along -Y at chest height, iron cap in front, brass bands
    B(p, -1, 0, -13, 5, 7, 9, "wo")
    B(p, -2, 1, -13, 5, 8, 8, "wo")
    B(p, -1, 0, -13, 5, 10, 10, "wo")
    B(p, -1, 0, -13, 5, 6, 6, "wo_d")
    B(p, -3, 2, -16, -14, 6, 10, "ir")
    B(p, -2, 1, -17, -17, 7, 9, "ir_l")
    for y in (-9, -4, 2):
        B(p, -2, 1, y, y, 6, 10, "br")
    top_light(p)
    return m


def build_shield_orc_a(name="ShieldOrc_A"):
    """A - "Door shield" (family of Charger A): a short horned helmet and a wide plank tower shield held
    in front, wider than the body, with an iron rim and a bone skull boss. Its iron top edge is a thick
    bar across the front from the game camera."""
    m = VoxelModel(name, MAP1)
    p = m.add(Part("Idle", (0, 0, 0)))
    S(p, 1, 3, -1, 1, 0, 4, "le")
    S(p, 1, 3, -2, 1, 0, 0, "ir")
    B(p, -5, 4, -2, 2, 5, 6, "le_d")
    B(p, -5, 4, -2, 2, 7, 12, "os")
    B(p, -5, 4, 2, 3, 9, 12, "os")
    S(p, 4, 7, -2, 2, 12, 13, "ir")
    B(p, -3, 2, -3, 2, 13, 16, "os")
    B(p, -4, 3, -3, 2, 17, 17, "ir")
    B(p, -3, 2, -2, 1, 18, 18, "ir")
    S(p, 4, 5, -1, -1, 17, 17, "bo")
    S(p, 5, 5, -2, -2, 18, 18, "bo")
    V(p, -2, -4, 15, "eye", True); V(p, 1, -4, 15, "eye", True)
    # axe in the right hand, raised behind the shield
    B(p, -7, -6, -1, 0, 7, 11, "os")
    B(p, -7, -7, -1, -1, 12, 18, "wo")
    B(p, -8, -8, -3, 1, 16, 18, "st")
    B(p, -8, -8, -4, -4, 16, 18, "st_l")
    # tall heater shield (straight top, pointed bottom), vertical planks, iron rim, bone horned-skull emblem;
    # tilted back ~15 deg so its face catches the light from the game camera
    tilt = math.tan(math.radians(15))
    face_cells = {}
    for z in range(1, 18):
        hw = 7 if z >= 8 else max(2, int(round(2 + (z - 1) * 5 / 7)))
        if z == 17:
            hw = 6
        for x in range(-hw, hw):
            edge = x in (-hw, hw - 1) or z in (1, 17) or (z < 8 and x in (-hw + 1, hw - 2) and False)
            y0 = -6 + int(round((z - 9) * tilt))
            face_cells[(x, z)] = y0
            col = "ir" if edge else ("wo_d" if (x + 7) % 4 == 0 else "wo_l")
            for y in (y0, y0 + 1):
                V(p, x, y, z, col)
    for z in (16, 17):
        for x in range(-7, 7):
            if (x, z) in face_cells:
                V(p, x, face_cells[(x, z)], z, "ir_l")       # bright top rim
    # emblem: bone skull with two small horns
    for (x, z, col) in ((-2, 11, "bo"), (-1, 11, "bo"), (0, 11, "bo"), (1, 11, "bo"),
                        (-2, 12, "bo"), (1, 12, "bo"), (-1, 12, "pupil"), (0, 12, "pupil"),
                        (-2, 13, "bo"), (-1, 13, "bo"), (0, 13, "bo"), (1, 13, "bo"),
                        (-1, 10, "bo_d"), (0, 10, "bo_d"), (-3, 14, "bo"), (2, 14, "bo"),
                        (-4, 15, "bo"), (3, 15, "bo")):
        V(p, x, face_cells[(x, z)] - 1, z, col)
    top_light(p, skip=("bo",))
    return m


def build_shield_orc_b(name="ShieldOrc_B"):
    """B - "Spiked round shield" (family of Charger B): topknot orc behind a big round iron shield with
    a brass rim and a steel spike boss; the disc tilts slightly up so its face catches the light from above."""
    m = VoxelModel(name, MAP1)
    p = m.add(Part("Idle", (0, 0, 0)))
    S(p, 1, 3, -1, 1, 0, 4, "le")
    S(p, 1, 3, -2, 1, 0, 0, "ir")
    B(p, -5, 4, -2, 2, 5, 6, "le_d")
    B(p, -5, 4, -2, 2, 7, 12, "os")
    B(p, 4, 7, -2, 2, 12, 13, "ir")
    B(p, -3, 2, -3, 2, 13, 16, "os")
    V(p, -2, -4, 15, "eye", True); V(p, 1, -4, 15, "eye", True)
    V(p, -3, -4, 13, "bo_h"); V(p, 2, -4, 13, "bo_h")
    B(p, -1, 0, 0, 1, 17, 18, "in_d")
    B(p, -1, 0, 1, 3, 19, 19, "in_d")
    # sword arm
    B(p, -7, -6, -1, 0, 7, 11, "os")
    B(p, -7, -7, -2, -2, 6, 6, "br")
    B(p, -7, -7, -3, -3, 7, 15, "st_l")
    # round shield, centre (x=-0.5, z=8.5), tilted back by ~20 deg
    cx, cz, R = -0.5, 8.5, 7.6
    tilt = math.radians(20)
    for x in range(-9, 9):
        for z in range(0, 18):
            dx, dz = x + 0.5 - cx, z + 0.5 - cz
            r = math.hypot(dx, dz)
            if r > R:
                continue
            y0 = -6 + int(round(dz * math.tan(tilt)))
            col = "br" if r > R - 1.2 else ("ir_l" if r < 2.2 else "ir")
            if R - 3.2 < r <= R - 2.2:
                col = "ir_d"
            for y in (y0, y0 + 1):
                V(p, x, y, z, col)
    # spike boss
    B(p, -1, 0, -8, -7, 8, 9, "st")
    V(p, -1, -9, 8, "st_h")
    top_light(p)
    return m


# ---------------------------------------------------------------------------------------------------------
# Oil slime (new): leaves a small oil puddle on death. Must not vanish on the dark night floor.
def _blob(part, cx, cy, rx, ry, h, lift, col, belly=0.4, bottom=0.78, tip=0.0):
    """Jelly drop (as slimes.py); `tip` > 0 pinches the top into a drop point."""
    low = belly * h / math.sqrt(1.0 - bottom * bottom)
    high = (1.0 - belly) * h
    zc = lift + belly * h

    def inside(x, y, z):
        if z < lift or z > lift + h:
            return False
        dz = z - zc
        rz = low if dz < 0 else high
        k = 1.0
        if tip > 0 and dz > 0:
            k = 1.0 - tip * (dz / high) ** 1.5
            if k <= 0.05:
                return False
        return ((x - cx) / (rx * k)) ** 2 + ((y - cy) / (ry * k)) ** 2 + (dz / rz) ** 2 <= 1.0

    part._bounds_apply((cx - rx, cy - ry, lift), (cx + rx, cy + ry, lift + h), inside, C[col], False, False)


def _slime_eyes(p, z, dx, col="eye_w", h=3, pupil=True):
    for side in (-1, 1):
        x0 = dx if side > 0 else -dx - 2
        cells = [(x, zz) for x in range(x0, x0 + 2) for zz in range(z, z + h)]
        paint_front(p, cells, col, glow=True)
        if pupil:
            inner = x0 if side > 0 else x0 + 1
            paint_front(p, [(inner, z)], "pupil")


def build_oil_slime_a(name="OilSlime_A"):
    """A - "Rainbow film": a wide, low oil puddle-blob, near-black indigo body; a pale blue rim lights the
    edge of its top so the silhouette stays outlined on the dark floor, a rainbow oil film (teal / violet /
    gold bands) and a white specular spot on top, pale glowing eyes, drips spreading at the base."""
    m = VoxelModel(name, MAP1)
    p = m.add(Part("Idle", (0, 0, 0)))
    _blob(p, 0, 0, 6.6, 6.2, 8.4, 0, "oil", belly=0.34, bottom=0.86)
    # drips / spreading film at the base
    for (x, y) in ((-8, -2), (-8, -1), (7, 1), (7, 2), (8, 1), (-3, -7), (-2, -7), (3, -7), (5, -6), (-6, 5),
                   (2, 6), (3, 6), (-7, 3)):
        V(p, x, y, 0, "oil_d")

    # Rim = the outermost ring of the dome's footprint (columns next to an empty column), lit on top and on
    # the upper part of the side: it outlines the silhouette from above without greying the whole top.
    cols = {(q[0], q[1]) for q in p.vox if q[2] >= 2}
    ring = {c for c in cols if any((c[0] + dx, c[1] + dy) not in cols for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)))}
    col_top = {}
    for q in p.vox:
        col_top[(q[0], q[1])] = max(col_top.get((q[0], q[1]), -1), q[2])

    def shade(q, v):
        x, y, z = q
        if v[1]:
            return None
        if z == 0:
            return (C["oil_k"], False)
        top_open = (x, y, z + 1) not in p.vox
        if (x, y) in ring and z >= 2 and z >= col_top[(x, y)] - 1:
            return (C["oil_rim"], False)
        if z <= 1:
            return (C["oil_d"], False)
        if top_open:
            return (C["oil_l"], False)
        return None

    p.paint(shade)
    # rainbow film: concentric discrete bands around a point on the top-left-back of the dome
    hx, hy = -1.5, 0.5

    def film(q, v):
        x, y, z = q
        if v[1] or (x, y, z + 1) in p.vox or z < 6:
            return None
        if v[0] == C["oil_rim"]:
            return None
        # distance across a wavy diagonal streak: bands teal / violet / gold, white glint in the middle
        u = (x + 0.5 - hx) * 0.8 + (y + 0.5 - hy) * 0.6
        w = -(x + 0.5 - hx) * 0.6 + (y + 0.5 - hy) * 0.8
        d = abs(w - 1.1 * math.sin(u * 0.9))
        if abs(u) > 4.6:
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
    _slime_eyes(p, 3, 1, h=2)
    return m


def build_oil_slime_b(name="OilSlime_B"):
    """B - "Bubbling tar drop": a taller drop with a curled tip (a different silhouette from the round
    Slime and the round Bomb Slime), dark brown tar, glowing amber bubbles breaking on its surface,
    a big cold specular patch on top and glowing amber eyes."""
    m = VoxelModel(name, MAP1)
    p = m.add(Part("Idle", (0, 0, 0)))
    _blob(p, 0, 0, 5.6, 5.4, 11.5, 0, "ta", belly=0.32, bottom=0.82, tip=0.75)
    top = max(q[2] for q in p.vox)
    # curled tip
    V(p, 0, 1, top + 1, "ta"); V(p, 0, 2, top + 1, "ta"); V(p, 0, 2, top + 2, "ta_l")
    # puddle lip at the base
    for (x, y) in ((-7, 0), (-7, 1), (6, -1), (6, 0), (-2, -7), (1, -6), (4, 4), (-4, 5)):
        V(p, x, y, 0, "ta_d")

    def shade(q, v):
        x, y, z = q
        if v[1]:
            return None
        if z <= 1:
            return (C["ta_d"], False)
        if (x, y, z + 1) not in p.vox and z > 4:
            return (C["ta_l"], False)
        return None

    p.paint(shade)
    # specular patch (cold, upper front-left)
    for q, v in list(p.vox.items()):
        x, y, z = q
        if (x, y, z + 1) in p.vox:
            continue
        d = math.hypot(x + 0.5 + 2.0, y + 0.5 + 1.0)
        if d < 1.1 and z > 6:
            p.vox[q] = (C["sh_h"], False)
        elif d < 2.0 and z > 6:
            p.vox[q] = (C["oil_rim"], False)
    # glowing bubbles: 2x2 on the surface, one rising above the top
    for (bx, by) in ((2, -1), (-1, 2), (3, 2), (-4, 1)):
        for x in (bx, bx + 1):
            for y in (by, by + 1):
                col = [q for q in p.vox if q[0] == x and q[1] == y]
                if col:
                    zq = max(q[2] for q in col)
                    p.vox[(x, y, zq + (1 if (bx, by) == (2, -1) else 0))] = (C["bub"], True)
    _slime_eyes(p, 4, 1, col="bub", h=2, pupil=True)
    return m


BUILDERS = {
    "GoblinBrawler_A": build_goblin_brawler_a,
    "GoblinBrawler_B": build_goblin_brawler_b,
    "OilSlime_A": build_oil_slime_a,
    "OilSlime_B": build_oil_slime_b,
    "GoblinMage_A": build_goblin_mage_a,
    "GoblinMage_B": build_goblin_mage_b,
    "GoblinShooter_A": build_goblin_shooter_a,
    "GoblinShooter_B": build_goblin_shooter_b,
    "OrcCharger_A": build_orc_charger_a,
    "OrcCharger_B": build_orc_charger_b,
    "ShieldOrc_A": build_shield_orc_a,
    "ShieldOrc_B": build_shield_orc_b,
}


def build_models(names=None):
    return {n: BUILDERS[n]() for n in (names or BUILDERS)}

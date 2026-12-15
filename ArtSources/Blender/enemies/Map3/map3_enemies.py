"""Map 3 (Frost Lich / ice, Ice Waste) enemy candidates for the author's pick (Sprint 22.5b3). Two variants per enemy.
Needs voxel_boss_builder.py and enemies/slimes.py in the same namespace, in this order:

    ns = {}
    exec(open(r"<repo>/ArtSources/Blender/voxel_boss_builder.py", encoding="utf-8").read(), ns)
    exec(open(r"<repo>/ArtSources/Blender/enemies/slimes.py", encoding="utf-8").read(), ns)
    exec(open(r"<repo>/ArtSources/Blender/enemies/Map3/map3_enemies.py", encoding="utf-8").read(), ns)
    models = ns["build_models"]()      # {"Snowling_A": VoxelModel, ...}

Conventions (voxel_boss_builder): voxel 0.1 m, X right, -Y = FRONT, Z up, ground z = 0, centred on x = 0.
Every model is a single part "Idle" pivoted at the ground centre (SnowmanArcher_* also have a detachable child
part "Nose" so the carrot nose can hide after shooting and regrow during reload). Walk / attack frames come after
the author's pick.

Art direction (CONTEXT decision 32, Docs/Handoff/22.5b_ice.md, Docs/Handoff/img/22/ice_mockup.jpg):
- Cold ice waste: bright snow and glacial ice with deep navy/slate/permafrost accents so silhouettes read on both
  the dark slate paving and the pale blue-grey snow lawns.
- No red (danger only). Only element glow (ice crystals/cores, eyes, mage orb) uses palette_glow.
  Exception explicitly requested by the author: the snowman's orange carrot nose and carrot projectile (non-glow).
- Ice Mage's orb is near white on palette_glow: the game tints it to the puddle element, like the goblin shaman's.
- One shared palette (MAP3) for the family; the frost slime keeps the slimes.py layout (its own 11-colour palette).
"""

import math

# ---------------------------------------------------------------------------------------------------------
# Shared palette (sRGB). Names -> index. Ramps are dark, base, light(, highlight).
_PAL = [
    # snow (sn): cold blue-white
    ("sn_d", "#8ca8c2"), ("sn", "#b8d0e4"), ("sn_l", "#dcebf6"), ("sn_h", "#f4faff"),
    # glacial ice (ic): saturated arctic blue-cyan
    ("ic_d", "#2c6ca8"), ("ic", "#4a94d0"), ("ic_l", "#84c4ee"), ("ic_h", "#c8eafc"),
    # deep frost navy (nv): high-contrast cloth, belts, hat, shadow accents
    ("nv_d", "#121e36"), ("nv", "#1e3358"), ("nv_l", "#325080"), ("nv_h", "#5074a8"),
    # yeti fur (fu): frosty silver-blue white
    ("fu_d", "#5a7086"), ("fu", "#849cb2"), ("fu_l", "#b0c6d8"), ("fu_h", "#d8e8f4"),
    # yeti bare skin / cold slate (sk)
    ("sk_d", "#2a3a52"), ("sk", "#425878"), ("sk_l", "#627ca0"), ("sk_h", "#88a2c4"),
    # permafrost rock (st)
    ("st_d", "#242c3c"), ("st", "#3a465c"), ("st_l", "#566680"), ("st_h", "#7a8ca6"),
    # frozen wood / twigs (wo)
    ("wo_d", "#2d2422"), ("wo", "#4c3c36"), ("wo_l", "#6e584e"), ("wo_h", "#92786a"),
    # frost iron / silver (ir)
    ("ir_d", "#344256"), ("ir", "#586c84"), ("ir_l", "#889eb6"), ("ir_h", "#b8cce0"),
    # carrot orange (ca) - non-glow
    ("ca_d", "#b0480c"), ("ca", "#de6818"), ("ca_l", "#f88e30"), ("ca_h", "#ffba5c"),
    # carrot leaf green (lf)
    ("lf_d", "#285a32"), ("lf", "#428248"), ("lf_l", "#68aa64"),
    # ice energy glow (gl, palette_glow only)
    ("gl_d", "#1c92dc"), ("gl", "#4ed4ff"), ("gl_l", "#a4f2ff"), ("gl_h", "#e4feff"),
    # eyes, sockets, mouth, coal, tintable orb
    ("eye", "#7ef0ff"), ("pupil", "#111826"), ("mouth", "#172030"), ("coal", "#181e2c"), ("orb", "#eef8ff"),
]
assert len(_PAL) <= 64, len(_PAL)
MAP3 = [hx for _n, hx in _PAL]
C = {n: i for i, (n, _hx) in enumerate(_PAL)}

# Ramps used by the automatic top-light pass: base colour -> colour of top-facing voxels.
TOP_LIGHT = {
    "sn_d": "sn", "sn": "sn_l", "sn_l": "sn_h",
    "ic_d": "ic", "ic": "ic_l", "ic_l": "ic_h",
    "nv_d": "nv", "nv": "nv_l", "nv_l": "nv_h",
    "fu_d": "fu", "fu": "fu_l", "fu_l": "fu_h",
    "sk_d": "sk", "sk": "sk_l", "sk_l": "sk_h",
    "st_d": "st", "st": "st_l", "st_l": "st_h",
    "wo_d": "wo", "wo": "wo_l", "wo_l": "wo_h",
    "ir_d": "ir", "ir": "ir_l", "ir_l": "ir_h",
    "ca_d": "ca", "ca": "ca_l", "ca_l": "ca_h",
    "lf_d": "lf", "lf": "lf_l",
}

# Frost slime: the forest Slime's shape (slimes.build_slime) in frost colours. slimes.py index layout:
# 0 deep base, 1 dark, 2 mid, 3 mid alt, 4 light, 5 highlight, 6 eye/glow, 7 mouth, 8 glow 2, 9 accent, 10 spark.
FROST_A = ["#18426e", "#24649c", "#4698d4", "#3c8cc8", "#84cef4", "#d6f4ff", "#e8feff", "#122a48",
           "#7aeaff", "#b8ecff", "#ffffff"]
FROST_B = ["#0f1d36", "#183058", "#264c82", "#224476", "#4c7cb4", "#96c4ea", "#7cf0ff", "#0a1222",
           "#5ce4ff", "#d4eeff", "#ffffff"]


# ---------------------------------------------------------------------------------------------------------
# helpers (matching map2_enemies.py on the MAP3 palette)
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


def column_top(part, x, y):
    zs = [p[2] for p in part.vox if p[0] == x and p[1] == y]
    return max(zs) if zs else None


def ice_spike(part, base, tip, r0, col_base="ic", col_tip="ic_h", glow_tip=False):
    """Tapered ice crystal cone that lightens towards the tip."""
    part.cone(base, tip, r0, C[col_base], False)
    mid = tuple(base[i] + (tip[i] - base[i]) * 0.55 for i in range(3))
    part.cone(mid, tip, max(0.45, r0 * 0.65), C[col_tip], glow_tip)


# ---------------------------------------------------------------------------------------------------------
# Frost Slime (1:10, leaves an ice puddle on death): the forest Slime recoloured, Idle only for the pick.
def _frost_slime(name, palette, seed):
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


def build_frost_slime_a(name="FrostSlime_A"):
    """A - "Crystal frost jelly": bright arctic cyan slime with chunky faceted ice crystals growing from its crown
    and frost chips around the base."""
    m, p = _frost_slime(name, FROST_A, 17)
    # Chunky faceted crystal shards poking out of the top/back dome (2x2 base tapering cleanly, no thin antennae)
    for x0, x1, y0, y1, z0, z1, tip in (
        (-3, -2, 0, 1, 7, 10, (-3, 1, 11)),
        (1, 2, 0, 1, 7, 9, (2, 1, 10)),
        (-1, 0, 2, 3, 6, 8, (0, 3, 9)),
    ):
        p.box(x0, x1, y0, y1, z0, z1, LIGHT, False)
        p.box(x0, x1, y0, y1, z1, z1, HI, False)
        p.vox[tip] = (CORE, True)
    # Frost crystals around the base rim
    for x, y in ((-7, -1), (-6, 3), (6, 0), (5, 3), (-2, -6), (2, -6)):
        p.vox[(x, y, 0)] = (LIGHT, False)
        if abs(x) >= 6:
            p.vox[(x, y, 1)] = (HI, False)
    return m


def build_frost_slime_b(name="FrostSlime_B"):
    """B - "Glacier core slime": deep dark-glacier navy jelly split by glowing cyan frost fractures across the
    dome, frosty pale top cap and sharp glowing eyes."""
    m, p = _frost_slime(name, FROST_B, 29)
    # Pale frost cap at the very top
    for (x, y, z), v in list(p.vox.items()):
        if not v[1] and z >= 8 and (x, y, z + 1) not in p.vox:
            p.vox[(x, y, z)] = (ACCENT, False)

    # Glowing frost fracture veins branching over the top and upper flanks
    def crack(q, v):
        if v[1]:
            return None
        x, y, z = q
        if z < 3 or not p.exposed(q):
            return None
        a = math.atan2(y + 0.5, x + 0.5)
        r = math.hypot(x + 0.5, y + 0.5)
        if z >= 6 and abs(math.sin(a * 3.0 + r * 0.45)) < 0.22 and r > 1.0:
            return (CORE, True)
        if 3 <= z <= 5 and abs(math.sin(a * 4.0 + 0.8)) < 0.18 and y > -4:
            return (CORE, True)
        return None

    p.paint(crack)
    return m


# ---------------------------------------------------------------------------------------------------------
# Snowling (0:00, weak swarms & corridor; the Skeleton's role): ~1.0 m wide, 1.2-1.4 m tall.
def build_snowling_a(name="Snowling_A"):
    """A - "Ice imp": compact hunched frost-imp inspired by the mockup - pale ice-blue skin, two swept-back sharp
    ice horns, icicle spines down the back, dark navy loincloth & claws, glowing cyan eyes visible from 59 deg."""
    m = VoxelModel(name, MAP3)
    p = m.add(Part("Idle", (0, 0, 0)))
    # Compact dark navy legs & claws
    S(p, 1, 2, -1, 0, 1, 3, "nv")
    S(p, 1, 2, -2, 0, 0, 0, "nv_d")
    B(p, -2, 1, -1, 1, 4, 4, "nv")                   # dark pelvis for contrast on snow
    # Hunched pale snow-ice torso
    B(p, -3, 2, -2, 1, 5, 7, "ic_l")
    B(p, -3, 2, -3, 0, 8, 9, "sn_l")
    B(p, -2, 1, -2, -2, 6, 7, "nv_l")                 # dark chest belt
    # Icicle spines down the back
    V(p, -1, 2, 8, "ic", True); V(p, 0, 2, 8, "ic", True)
    V(p, -1, 2, 6, "ic_l"); V(p, 0, 2, 6, "ic_l")
    # Forward hunched head with exposed glowing eyes for 59 deg readability
    B(p, -3, 2, -4, 0, 10, 12, "sn")
    B(p, -2, 1, -5, -4, 10, 11, "pupil")             # dark face shadow pushed 1 voxel forward
    V(p, -2, -5, 11, "eye", True); V(p, 1, -5, 11, "eye", True)
    B(p, -2, 1, -4, 0, 13, 13, "ic_l")               # narrower icy brow behind eye plane
    # Two sharp swept-back ice crystal horns
    for sx, ox in ((1, 0), (-1, -1)):
        ice_spike(p, (ox + sx * 1.8, -1.0, 12.5), (ox + sx * 4.0, 2.0, 15.5), 0.95, "ic", "ic_h")
    # Clawed arms reaching forward
    S(p, 3, 4, -2, 0, 7, 8, "ic_l")
    S(p, 3, 4, -5, -2, 6, 7, "nv")
    S(p, 3, 3, -6, -6, 6, 6, "ic_h")
    top_light(p)
    return m


def build_snowling_b(name="Snowling_B"):
    """B - "Frost gremlin": squat round snowball sprite with a thick dark-navy scarf/collar around the shoulders,
    grumpy brow over glowing cyan eyes, compact dark-navy clawed mittens, twig ear-spikes and an asymmetrical
    ice-shard tuft on top."""
    m = VoxelModel(name, MAP3)
    p = m.add(Part("Idle", (0, 0, 0)))
    # Wide stubby dark feet
    S(p, 2, 3, -2, 1, 0, 1, "nv_d")
    S(p, 2, 3, -1, 1, 2, 2, "nv")
    # Squat round snow body
    p.ellipsoid((0.0, -0.2, 5.2), (4.2, 3.6, 3.5), C["sn"])
    # High-contrast dark navy collar/scarf across upper chest & back (reads clearly on snow lawns)
    for x in range(-4, 4):
        for y in range(-4, 4):
            if (x, y, 6) in p.vox or (x, y, 7) in p.vox:
                V(p, x, y, 6, "nv")
                V(p, x, y, 7, "nv_l")
    B(p, -1, 0, 3, 5, 5, 6, "nv")                   # scarf knot trailing behind
    # Wide grumpy face pushed forward so eyes peek at 59 deg
    B(p, -3, 2, -4, -1, 7, 10, "sn_l")
    B(p, -2, 1, -5, -4, 7, 8, "pupil")
    V(p, -2, -5, 8, "eye", True); V(p, 1, -5, 8, "eye", True)
    B(p, -3, 2, -4, -1, 10, 10, "sn_h")              # brow set 1 voxel behind eyes
    # Crooked icy crystal tuft on top
    ice_spike(p, (-0.5, 0.5, 10.0), (-1.8, 2.2, 13.0), 1.0, "ic", "gl_l", glow_tip=True)
    ice_spike(p, (1.0, 0.0, 10.0), (2.2, 1.5, 11.8), 0.85, "ic", "ic_h")
    # Side frozen twig ear-spikes
    S(p, 4, 5, -1, 0, 8, 9, "wo")
    # Compact dark-navy mittens forward
    S(p, 4, 4, -3, -1, 5, 7, "sn")
    S(p, 4, 5, -5, -3, 4, 6, "nv")
    top_light(p)
    return m


# ---------------------------------------------------------------------------------------------------------
# Yeti (1:45, slow and tough, Regular tier; the Swamp Zombie's role): ~1.9 m wide, ~2.1-2.2 m tall.
def build_yeti_a(name="Yeti_A"):
    """A - "Snow ape brute": broad-shouldered white-furred yeti in a heavy knuckle-walking stance, huge shaggy arms
    at the sides with dark slate fists, bare dark-slate roaring face, curved dark-slate horns and glowing cyan
    eyes, icicles hanging from the shoulders."""
    m = VoxelModel(name, MAP3)
    p = m.add(Part("Idle", (0, 0, 0)))
    # Thick shaggy legs & dark slate feet
    S(p, 2, 4, -1, 2, 2, 5, "fu")
    S(p, 2, 4, -2, 2, 0, 1, "sk_d")
    # Dark leather/slate belt
    B(p, -5, 4, -2, 2, 5, 6, "nv")
    # Broad muscular torso & high shaggy shoulders
    p.ellipsoid((0.0, 0.4, 10.5), (6.0, 4.1, 5.2), C["fu_l"])
    p.ellipsoid((0.0, 1.6, 13.5), (5.6, 3.8, 3.8), C["fu_h"])
    # Shaggy chest tufts in snow white
    B(p, -3, 2, -4, -3, 9, 13, "sn_h")
    B(p, -2, 1, -4, -4, 7, 9, "sn_l")
    # Bare dark-slate roaring face sunk forward between shoulders
    B(p, -3, 2, -7, -3, 12, 16, "sk")
    B(p, -2, 1, -7, -7, 12, 13, "mouth")
    V(p, -2, -7, 12, "sn_h"); V(p, 1, -7, 12, "sn_h")   # fangs
    V(p, -2, -7, 15, "eye", True); V(p, 1, -7, 15, "eye", True)
    B(p, -3, 2, -7, -6, 16, 17, "fu_h")              # thick white brow & crown fur
    # Curved dark-slate horns sweeping out & up
    for sx, ox in ((1, 0), (-1, -1)):
        line(p, (ox + sx * 3.0, -4.5, 16.0), (ox + sx * 5.5, -4.0, 17.2), "sk_d", 0.9, 0.7)
        line(p, (ox + sx * 5.5, -4.0, 17.2), (ox + sx * 6.2, -5.5, 20.0), "sk_l", 0.7, 0.45)
    # Huge shaggy arms hanging at sides (total width 2.0 m)
    S(p, 6, 8, -2, 2, 10, 15, "fu_l")
    S(p, 6, 9, -3, 1, 4, 10, "fu")
    S(p, 6, 9, -4, 1, 0, 3, "sk_d")
    # Small icicles hanging under the shoulder fur
    S(p, 6, 6, -3, -3, 7, 9, "ic_l")
    S(p, 8, 8, 1, 1, 7, 9, "ic_l")
    top_light(p)
    return m


def build_yeti_b(name="Yeti_B"):
    """B - "Glacier-backed hulk": darker slate-furred tundra berserker with a pale frost mane, jagged blue glacier
    crystals erupting across its hunched back, upturned ivory tusks, and one enormous right arm encased in a
    jagged ice gauntlet/club."""
    m = VoxelModel(name, MAP3)
    p = m.add(Part("Idle", (0, 0, 0)))
    # Staggered stride legs
    B(p, 2, 4, -2, 0, 2, 5, "fu_d"); B(p, 2, 4, -3, 0, 0, 1, "sk_d")
    B(p, -5, -3, 0, 2, 2, 5, "fu_d"); B(p, -5, -3, -1, 2, 0, 1, "sk_d")
    # Heavy hunched torso: darker slate-blue fur below, frosty mane above
    p.ellipsoid((0.0, 0.3, 9.5), (5.5, 4.0, 4.6), C["fu_d"])
    p.ellipsoid((0.0, 1.8, 12.5), (5.2, 3.8, 3.8), C["fu"])
    B(p, -4, 3, -4, 2, 14, 16, "sn_l")              # frosty white shoulder mane
    # Jagged glacier crystal ridge erupting from the hunched back (reads immediately from 59 deg)
    ice_spike(p, (-1.5, 2.5, 14.5), (-2.5, 5.0, 21.5), 1.8, "ic_d", "ic_h")
    ice_spike(p, (2.0, 2.0, 14.0), (3.5, 4.5, 20.5), 1.6, "ic", "ic_h")
    ice_spike(p, (0.0, 3.5, 12.5), (0.5, 6.5, 18.0), 1.4, "ic", "gl_l", glow_tip=True)
    # Recessed fierce face with upturned tusks
    B(p, -2, 1, -7, -3, 10, 14, "sk")
    V(p, -2, -7, 13, "eye", True); V(p, 1, -7, 13, "eye", True)
    B(p, -1, 0, -7, -7, 10, 11, "mouth")
    V(p, -2, -8, 10, "sn_h"); V(p, -2, -8, 11, "sn_h")
    V(p, 1, -8, 10, "sn_h"); V(p, 1, -8, 11, "sn_h")
    B(p, -3, 2, -7, -4, 14, 15, "sn_l")
    # Normal left arm forward
    B(p, 5, 7, -3, 0, 9, 13, "fu")
    B(p, 5, 7, -6, -3, 8, 10, "sk")
    # Enormous right arm encased in a jagged glacial-ice club/gauntlet (total width ~1.9 m)
    B(p, -8, -5, -2, 1, 9, 14, "fu")
    B(p, -10, -5, -4, 1, 2, 9, "ic")
    B(p, -10, -6, -5, 1, 0, 3, "ic_l")
    ice_spike(p, (-9.0, -1.0, 6.0), (-11.2, -2.0, 10.5), 1.2, "ic_l", "ic_h")
    top_light(p)
    return m


# ---------------------------------------------------------------------------------------------------------
# Snowman Archer (6:45, shoots from range; the Goblin Shooter's role; projectile is its Carrot nose).
# Nose is a separate child Part("Nose", pivot, parent="Idle") so gameplay can hide it during reload.
def _build_carrot_nose(part, x0, x1, y_socket, zc, length=6):
    """Tapered orange carrot jutting towards -Y from y_socket (intact snow face sits behind y_socket)."""
    for d in range(length):
        y = y_socket - 1 - d
        if d < 2:
            B(part, x0, x1, y, y, zc, zc + 1, "ca")
        elif d < 4:
            B(part, x0, x1, y, y, zc, zc, "ca_l")
        else:
            V(part, x1 if (x1 - x0) >= 1 else x0, y, zc, "ca_h")


def build_snowman_archer_a(name="SnowmanArcher_A"):
    """A - "Top-hat gentleman": classic 3-tier snow body with dark coal buttons, deep royal-navy scarf with a
    fluttering tail, tall navy stovepipe top hat set back so eyes and nose peek cleanly from 59 deg, twig arms
    aiming forward, and a bold orange carrot nose."""
    m = VoxelModel(name, MAP3)
    p = m.add(Part("Idle", (0, 0, 0)))
    # Lower & mid snowballs (wide stable base, high-contrast scarf + coal buttons)
    p.ellipsoid((0.0, 0.2, 3.6), (4.6, 4.4, 3.6), C["sn"])
    p.ellipsoid((0.0, 0.0, 8.6), (3.7, 3.5, 3.0), C["sn_l"])
    # Coal buttons down the front
    for z in (7, 9):
        V(p, -1, -4, z, "coal"); V(p, 0, -4, z, "coal")
    # Royal-navy scarf around neck + fluttering tail on the left (+X)
    B(p, -4, 3, -4, 3, 11, 12, "nv")
    B(p, 2, 4, -5, -3, 9, 11, "nv_l")
    B(p, 3, 4, -5, -4, 7, 8, "nv_l")
    # Round head (solid snow front at y = -3 so face is intact when Nose is hidden)
    p.ellipsoid((0.0, -0.2, 14.0), (3.4, 3.3, 2.8), C["sn_l"])
    # Dark coal eye sockets + glowing cyan eyes
    V(p, -2, -3, 15, "eye", True); V(p, 1, -3, 15, "eye", True)
    V(p, -3, -3, 15, "coal"); V(p, 2, -3, 15, "coal")
    # Coal smile dots
    V(p, -2, -3, 13, "coal"); V(p, 1, -3, 13, "coal")
    # Tall navy top hat with ice-blue band, shifted back (+Y) so eyes & nose are unobscured from 59 deg
    for x in range(-5, 5):
        for y in range(-2, 6):
            if math.hypot(x + 0.5, y - 1.0) <= 4.1:
                V(p, x, y, 17, "nv_d")
    for z in range(18, 22):
        for x in range(-3, 3):
            for y in range(-1, 5):
                if math.hypot(x + 0.5, y - 1.0) <= 2.8:
                    V(p, x, y, z, "ic" if z == 18 else "nv")
    # Frozen twig arms (left reaches forward to aim, right slightly back)
    line(p, (3.8, 0.0, 9.8), (6.2, -4.2, 10.8), "wo", 0.55, 0.45)
    line(p, (6.2, -4.2, 10.8), (6.2, -5.6, 12.2), "wo_l", 0.4, 0.35)
    line(p, (-4.0, 0.0, 9.8), (-6.2, -2.5, 8.5), "wo", 0.55, 0.45)
    top_light(p)

    # Detachable carrot nose (6 voxels = 0.6 m long so it reads clearly past the hat brim from 59 deg)
    nose = m.add(Part("Nose", (0.0, -3.0, 14.0), parent="Idle"))
    _build_carrot_nose(nose, -1, 0, y_socket=-3, zc=13, length=6)
    return m


def build_snowman_archer_b(name="SnowmanArcher_B"):
    """B - "Bucket-helm marksman": chunkier battle-snowman with a tilted silver-iron bucket helmet, dark slate
    shoulder cloak, a wooden quiver of spare orange carrots with green tops on its back, twig bow-arm raised, and
    a thick orange carrot nose."""
    m = VoxelModel(name, MAP3)
    p = m.add(Part("Idle", (0, 0, 0)))
    # Chunky 2.5-tier snow body
    p.ellipsoid((0.0, 0.2, 4.0), (5.0, 4.6, 4.0), C["sn"])
    p.ellipsoid((0.0, 0.0, 9.0), (4.2, 3.9, 3.3), C["sn_l"])
    # Slate-blue shoulder wrap / cloak
    B(p, -5, 4, -2, 4, 10, 11, "nv_l")
    B(p, -4, 3, 2, 4, 7, 10, "nv")
    carve(p, -2, 1, -2, -2, 10, 11)                 # open front V-neck showing snow chest
    V(p, -1, -4, 8, "coal"); V(p, 0, -4, 8, "coal")
    # Head (solid front at y = -3)
    p.ellipsoid((0.0, -0.3, 14.0), (3.5, 3.4, 2.8), C["sn_l"])
    V(p, -2, -3, 15, "eye", True); V(p, 1, -3, 15, "eye", True)
    B(p, -3, 2, -3, -3, 16, 16, "ic_l")              # icy brow kept at y=-3 so eyes & nose stay bright
    # Silver-iron bucket helmet tilted slightly back (+Y) so face and nose are open from above
    for z in range(16, 20):
        r = 3.5 - (z - 16) * 0.2
        yc = 0.8 + (z - 16) * 0.35
        for x in range(-4, 4):
            for y in range(-2, 6):
                if math.hypot(x + 0.5, y + 0.5 - yc) <= r:
                    V(p, x, y, z, "ir_h" if z == 16 else ("ir_l" if z >= 18 else "ir"))
    V(p, -4, 0, 17, "ir_l"); V(p, 3, 0, 17, "ir_l")   # bucket handle rivets
    # Wooden quiver on back holding 2 spare orange carrots with green leafy tops!
    B(p, 2, 4, 4, 5, 9, 15, "wo")
    B(p, 2, 2, 4, 5, 16, 17, "ca_l"); V(p, 2, 5, 18, "lf_l")
    B(p, 4, 4, 4, 5, 15, 16, "ca"); V(p, 4, 5, 17, "lf")
    # Gnarled twig arms (right drawing/aiming forward, left out)
    line(p, (-4.3, -0.5, 10.0), (-5.8, -5.2, 12.0), "wo", 0.6, 0.45)
    line(p, (4.3, 0.0, 10.0), (6.2, -3.5, 10.0), "wo", 0.6, 0.45)
    top_light(p)

    # Detachable thick orange carrot nose
    nose = m.add(Part("Nose", (0.0, -3.0, 14.0), parent="Idle"))
    _build_carrot_nose(nose, -1, 0, y_socket=-3, zc=13, length=6)
    return m


# ---------------------------------------------------------------------------------------------------------
# Carrot projectile (~1.0 m long, sharp tip pointing forward along -Y in Blender = +Z in Unity).
def build_carrot(name="Carrot"):
    """Symmetric voxel carrot projectile, 1.0 m long, centred at (0.5, 0.5, 0.5), sharp orange tip pointing
    forward (-Y) and a three-prong splayed green leafy tuft at the rear (+Y)."""
    m = VoxelModel(name, MAP3)
    p = m.add(Part("Idle", (0.5, 0.5, 0.5)))
    # Tapered carrot root: y from -5 (tip) to +1 (shoulder), symmetric around x = 0, z = 0
    for y, col in ((1, "ca_d"), (0, "ca")):
        B(p, -1, 1, y, y, 0, 0, col)
        B(p, 0, 0, y, y, -1, 1, col)
    B(p, -1, 1, -1, -1, 0, 0, "ca_l")
    B(p, 0, 0, -4, -2, 0, 0, "ca_l")
    V(p, 0, -5, 0, "ca_h")                           # sharp orange tip
    # 3-prong symmetric green leafy tuft at rear (y = +2..+4)
    V(p, 0, 2, 0, "lf")
    V(p, -1, 3, 1, "lf_l"); V(p, -2, 4, 1, "lf_l")
    V(p, 1, 3, 1, "lf_l"); V(p, 2, 4, 1, "lf_l")
    V(p, 0, 3, -1, "lf_d"); V(p, 0, 4, -1, "lf")
    top_light(p)
    return m


# ---------------------------------------------------------------------------------------------------------
# Ice Mage (10:30, stands in a puddle and throws its element; the Goblin Shaman's role): ~2.2-2.3 m tall.
def build_ice_mage_a(name="IceMage_A"):
    """A - "Frost-hooded cryomancer": flowing deep royal-navy winter robe with bold snow-white fur trim on the hem,
    cuffs and deep pointed hood, shadowed face with glowing cyan eyes, and a gnarled staff topped with an ice-crystal
    crescent cradling the glowing tintable element orb."""
    m = VoxelModel(name, MAP3)
    p = m.add(Part("Idle", (0, 0, 0)))
    # Fur-trimmed robe cone
    for z in range(0, 11):
        w = 5 - z // 3
        d = 4 - z // 4
        col = "sn_h" if z < 2 else ("nv" if z % 3 else "nv_d")
        B(p, -w, w - 1, -d, d - 1, z, z, col)
    # Fur sash down the front
    B(p, -1, 0, -4, -3, 2, 10, "sn_l")
    # Wide sleeves & fur cuffs
    B(p, 4, 6, -4, -1, 8, 10, "nv")
    B(p, 5, 6, -5, -4, 8, 10, "sn_h")
    B(p, 5, 6, -6, -6, 8, 9, "ic_l")                 # frost-blue hand
    B(p, -7, -5, -4, -1, 8, 10, "nv")
    B(p, -7, -6, -5, -4, 8, 10, "sn_h")
    # Deep pointed hood with snow-fur rim
    B(p, -4, 3, -5, 1, 11, 16, "nv")
    B(p, -3, 2, -4, 2, 17, 18, "nv")
    B(p, -2, 1, -2, 4, 19, 19, "nv_l")
    V(p, -1, 5, 18, "nv_l"); V(p, 0, 5, 18, "nv_l")  # drooping hood tip
    # Fur trim around the hood opening (top row stepped back so eyes peek at 59 deg)
    B(p, -4, 3, -6, -6, 11, 15, "sn_h")
    B(p, -3, 2, -5, -5, 16, 16, "sn_h")
    carve(p, -3, 2, -6, -6, 11, 15)
    # Shadowed face with bright cyan eyes
    B(p, -2, 1, -5, -4, 11, 15, "pupil")
    V(p, -2, -5, 14, "eye", True); V(p, 1, -5, 14, "eye", True)
    # Staff in right hand (-X) topped by a curved ice crescent cradling the tintable orb (~2.3 m tall)
    for z in range(0, 18):
        V(p, -7, -5, z, "wo_l" if z % 4 == 0 else "wo")
    V(p, -7, -5, 9, "ic_l")                          # hand grip
    # Ice crescent cradle around the orb
    B(p, -9, -5, -5, -5, 18, 18, "ic_l")
    B(p, -9, -9, -5, -5, 19, 22, "ic_h")
    B(p, -5, -5, -5, -5, 19, 21, "ic_h")
    p.ellipsoid((-7.0, -5.0, 20.3), (1.4, 1.4, 1.4), C["orb"], True)
    top_light(p)
    return m


def build_ice_mage_b(name="IceMage_B"):
    """B - "Glacial priestess": layered ice-blue & navy mantle with a dramatic fan-shaped collar of translucent ice
    shards behind the head, silver braids, a 3-spike ice tiara, an icicle spear-staff in the right hand and the
    tintable element orb floating openly above the extended left palm."""
    m = VoxelModel(name, MAP3)
    p = m.add(Part("Idle", (0, 0, 0)))
    # Layered icicle-hem robe
    for z in range(0, 11):
        w = 5 - z // 3
        d = 4 - z // 4
        col = "ic_d" if z < 2 else ("nv" if z < 7 else "ic")
        B(p, -w, w - 1, -d, d - 1, z, z, col)
    # Pale front panel
    B(p, -2, 1, -4, -3, 2, 11, "ic_l")
    # High dramatic fan collar of blue ice shards behind shoulders/head (reads strongly from 59 deg)
    for sx in (-1, 1):
        ice_spike(p, (sx * 3.0, 1.5, 12.0), (sx * 6.5, 2.5, 20.5), 1.3, "ic", "ic_h")
        ice_spike(p, (sx * 5.0, 1.0, 11.5), (sx * 8.0, 1.5, 17.0), 1.1, "ic_d", "ic_l")
    ice_spike(p, (0.0, 2.0, 13.0), (0.0, 3.0, 22.0), 1.4, "ic", "ic_h")
    # Head & silver braids
    B(p, -2, 1, -5, -2, 12, 16, "sk_l")
    V(p, -2, -5, 14, "eye", True); V(p, 1, -5, 14, "eye", True)
    B(p, -3, 2, -3, 0, 13, 17, "sn_h")              # silver hair
    S(p, 2, 2, -4, -4, 9, 13, "sn_h")                # braids in front
    # 3-spike frost tiara
    B(p, -3, 2, -5, -4, 17, 17, "ic_h")
    V(p, -3, -5, 18, "ic_h"); V(p, 2, -5, 18, "ic_h")
    B(p, -1, 0, -5, -5, 18, 19, "gl_l", True)
    # Left hand extended with glowing tintable orb floating above palm
    B(p, 4, 5, -6, -2, 8, 9, "nv")
    B(p, 4, 5, -8, -7, 8, 8, "ic_l")
    p.ellipsoid((5.0, -7.5, 11.8), (1.6, 1.6, 1.6), C["orb"], True)
    # Right hand holding tall icicle spear-staff
    B(p, -6, -5, -4, -1, 8, 10, "nv")
    for z in range(0, 18):
        V(p, -7, -5, z, "ir")
    ice_spike(p, (-7.0, -5.0, 18.0), (-7.0, -5.0, 23.0), 1.2, "ic", "ic_h")
    top_light(p)
    return m


# ---------------------------------------------------------------------------------------------------------
# Ice Golem (11:45, armoured shell, then fast core; the Siege Golemite's role). Shell ~2.0 m, core ~1.1-1.4 m.
def build_ice_golem_a(name="IceGolem_A"):
    """A - "Crystal colossus": angular faceted hulk of thick glacial-ice blocks with huge snow-capped ice spires on
    the shoulders, an open collar and split chest revealing a bright glowing cyan reactor heart visible from 59 deg
    above, and jagged ice gauntlets. Its core is a four-legged frost-crystal spider."""
    m = VoxelModel(name, MAP3)
    p = m.add(Part("Idle", (0, 0, 0)))
    # Heavy block legs
    S(p, 2, 4, -2, 1, 0, 6, "ic_d")
    S(p, 2, 4, -3, 1, 0, 1, "ic")
    B(p, -5, 4, -2, 2, 7, 8, "nv")                   # dark waist belt for contrast
    # Broad faceted glacial-ice torso with open chest & collar window
    B(p, -5, 4, -3, 3, 9, 17, "ic")
    carve(p, -2, 1, -3, 0, 11, 17)                   # open chest cavity
    # Glowing cyan reactor crystal protruding slightly forward so it reads from both 59 deg and front
    p.ellipsoid((0.0, -2.2, 13.5), (2.4, 2.2, 2.5), C["gl"], True)
    for q in [q for q in p.vox if p.vox[q][0] == C["gl"] and q[2] >= 14]:
        p.vox[q] = (C["gl_h"], True)
    # Snow caps & huge crystal shoulder spires (total width 2.0 m)
    S(p, 4, 7, -2, 2, 16, 18, "ic_l")
    for sx, ox in ((1, 0), (-1, -1)):
        ice_spike(p, (ox + sx * 5.5, 0.5, 18.0), (ox + sx * 8.0, 2.5, 22.8), 2.0, "ic", "sn_h")
    # Angular helmeted head set slightly back so chest core stays open from 59 deg
    B(p, -2, 1, -4, -1, 16, 19, "ic_l")
    B(p, -2, 1, -4, -4, 17, 17, "pupil")
    V(p, -2, -4, 17, "eye", True); V(p, 1, -4, 17, "eye", True)
    B(p, -3, 2, -4, -1, 19, 20, "sn_l")             # snow cap on helm
    # Massive faceted gauntlet arms (total width 2.0 m)
    S(p, 6, 9, -2, 2, 9, 16, "ic")
    S(p, 6, 9, -4, 1, 3, 8, "ic_l")
    S(p, 7, 9, -5, -4, 3, 5, "ic_h")
    top_light(p)
    return m


def build_ice_golem_core_a(name="IceGolemCore_A"):
    """Core of A: a glowing cyan frost-crystal prism framed by dark-navy & glacial-ice carapace brackets, scuttling
    on four sharp icicle legs."""
    m = VoxelModel(name, MAP3)
    p = m.add(Part("Idle", (0, 0, 0)))
    # Glowing crystal prism core
    p.ellipsoid((0.0, -0.5, 6.2), (2.8, 2.6, 2.5), C["gl"], True)
    p.ellipsoid((0.0, -0.5, 7.2), (1.6, 1.6, 1.6), C["gl_h"], True)
    # Dark-navy & glacial-ice carapace brackets on top/sides for crisp voxel facet contrast
    B(p, -3, 2, -3, 2, 4, 5, "ic_d")
    B(p, -2, 1, -4, -3, 5, 7, "nv")
    S(p, 2, 2, -2, 1, 7, 8, "ic_l")
    V(p, -2, -4, 6, "eye", True); V(p, 1, -4, 6, "eye", True)
    # Four sharp icicle spider legs
    for sx in (1, -1):
        for fy, by in ((-2.0, -4.5), (1.5, 3.8)):
            line(p, (sx * 2.5, fy, 5.5), (sx * 5.2, by, 6.8), "ic_l", 0.65, 0.55)
            line(p, (sx * 5.2, by, 6.8), (sx * 6.5, by + (0.6 if by > 0 else -0.6), 0.5), "ic_h", 0.55, 0.35)
    top_light(p)
    return m


def build_ice_golem_b(name="IceGolem_B"):
    """B - "Permafrost monolith": heavy dark permafrost-stone body clad in snow-draped hunched shoulders, bright
    glowing cyan runic cracks across the chest and upper back, and a dorsal ridge of jagged blue ice crystals
    erupting across its shoulders (strong contrast on pale snow lawns). Its core is an agile crystal-dart runner."""
    m = VoxelModel(name, MAP3)
    p = m.add(Part("Idle", (0, 0, 0)))
    # Pillar stone legs with frost rime at base
    S(p, 2, 4, -2, 1, 0, 6, "st")
    S(p, 2, 4, -2, 1, 0, 1, "ic_d")
    # Heavy stone monolith torso
    B(p, -5, 4, -3, 3, 7, 17, "st")
    B(p, -5, 4, -3, -3, 11, 11, "st_d")
    B(p, -5, 4, 3, 3, 11, 11, "st_d")
    # Snow-draped shoulder cap + rugged stone collar
    B(p, -6, 5, -2, 3, 17, 18, "sn_l")
    carve(p, -3, 2, -2, 0, 17, 18)
    # Glowing cyan runic cracks across front AND top/collar so they read from 59 deg
    for x, z in ((-4, 9), (-3, 9), (-2, 10), (-1, 11), (0, 12), (1, 12), (2, 13), (3, 14), (4, 15)):
        V(p, x, -3, z, "gl", True)
    for x, y in ((-4, 0), (-3, 1), (-1, 1), (0, 2), (2, 1), (3, 2), (-2, -1), (1, -1)):
        z = column_top(p, x, y)
        if z is not None:
            V(p, x, y, z, "gl_l", True)
    # Dorsal ice-crystal ridge behind shoulders
    ice_spike(p, (-3.0, 2.5, 17.5), (-4.0, 4.0, 22.8), 1.5, "ic", "gl_l", glow_tip=True)
    ice_spike(p, (3.0, 2.5, 17.5), (4.0, 4.0, 22.4), 1.5, "ic", "gl_l", glow_tip=True)
    ice_spike(p, (0.0, 3.0, 17.5), (0.0, 4.8, 23.5), 1.7, "ic_d", "ic_h")
    # Recessed stone head with glowing cyan slit eyes
    B(p, -2, 1, -5, -2, 14, 17, "st_l")
    B(p, -2, 1, -5, -5, 15, 15, "pupil")
    V(p, -2, -5, 15, "eye", True); V(p, 1, -5, 15, "eye", True)
    # Massive permafrost hammer arms & ice knuckles (total width 2.0 m)
    S(p, 6, 9, -2, 2, 9, 17, "st")
    S(p, 6, 9, -4, 1, 2, 8, "st_d")
    S(p, 6, 9, -5, -4, 2, 4, "ic_l")
    top_light(p)
    return m


def build_ice_golem_core_b(name="IceGolemCore_B"):
    """Core of B: an agile glowing cyan crystal-dart runner with swept-back frost shard arms and fast legs,
    immediately recognizable when the dark monolith shell shatters."""
    m = VoxelModel(name, MAP3)
    p = m.add(Part("Idle", (0, 0, 0)))
    # Fast forward-leaning stride legs
    B(p, 1, 2, -2, -1, 1, 4, "ic"); B(p, 1, 2, -3, -1, 0, 0, "ic_l")
    B(p, -3, -2, 1, 2, 1, 4, "ic"); B(p, -3, -2, 1, 3, 0, 0, "ic_l")
    # Lean glowing crystal torso & pointed crown shard
    B(p, -2, 1, -1, 1, 5, 9, "gl", True)
    ice_spike(p, (0.0, 0.0, 8.0), (0.0, 1.5, 13.5), 1.6, "gl", "gl_h", glow_tip=True)
    # Sharp forward head with dark visor & bright eyes
    B(p, -2, 1, -4, -1, 8, 11, "ic_l")
    B(p, -2, 1, -4, -4, 9, 9, "pupil")
    V(p, -2, -4, 9, "gl_h", True); V(p, 1, -4, 9, "gl_h", True)
    # Swept-back frost shard arms
    line(p, (2.5, 0.0, 8.5), (4.5, 3.0, 6.0), "ic_h", 0.65, 0.35)
    line(p, (-3.5, 0.0, 8.5), (-5.5, 3.0, 6.0), "ic_h", 0.65, 0.35)
    top_light(p)
    return m


BUILDERS = {
    "FrostSlime_A": build_frost_slime_a,
    "FrostSlime_B": build_frost_slime_b,
    "Snowling_A": build_snowling_a,
    "Snowling_B": build_snowling_b,
    "Yeti_A": build_yeti_a,
    "Yeti_B": build_yeti_b,
    "SnowmanArcher_A": build_snowman_archer_a,
    "SnowmanArcher_B": build_snowman_archer_b,
    "Carrot": build_carrot,
    "IceMage_A": build_ice_mage_a,
    "IceMage_B": build_ice_mage_b,
    "IceGolem_A": build_ice_golem_a,
    "IceGolemCore_A": build_ice_golem_core_a,
    "IceGolem_B": build_ice_golem_b,
    "IceGolemCore_B": build_ice_golem_core_b,
}


def build_models(names=None):
    return {n: BUILDERS[n]() for n in (names or BUILDERS)}

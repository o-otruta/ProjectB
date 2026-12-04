"""Slime family for the Starlit night palette (Sprint 20.3). Needs voxel_boss_builder.py in the same namespace.

    ns = {}
    exec(open(r"<repo>/ArtSources/Blender/voxel_boss_builder.py", encoding="utf-8").read(), ns)
    exec(open(r"<repo>/ArtSources/Blender/enemies/slimes.py", encoding="utf-8").read(), ns)
    models = ns["build_models"]()          # {"Slime": VoxelModel, ...}

Each model has five parts exported as separate OBJs: <Name>_Idle and <Name>_Walk_00..03 (a hop flipbook for
VoxelMeshAnimator: squash -> launch -> apex -> fall). All parts pivot at the ground centre (0, 0, 0).

Art direction (Docs/Handoff/20_art_pass.md, 20.3):
- The slime reads in the dark by value and light, not by saturation: mid-light body (~50% saturation),
  lighter top, dark base, glowing eyes / cores on the palette_glow material (Bloom threshold 1.1).
- Low-contrast, large-scale shade variation (no per-voxel noise - the old lime slime flickered).
- Variants differ by silhouette and accent: Bomb - dark body, glowing cracks and a lit fuse;
  Splitter - a honey jelly caught mid-division (two domes, two nuclei); Slimelet - one small half.
"""

import math

# ---------------------------------------------------------------------------------------------------------
# Palettes (sRGB). Shared index layout so the painter code is the same for every jelly.
# 0 deep base, 1 dark, 2 mid, 3 mid alt, 4 light, 5 highlight, 6 eye/glow, 7 mouth/crease,
# 8 glow 2 (core / nucleus), 9 accent (fuse), 10 spark glow
JADE = ["#1f4a42", "#2f6e5a", "#4a9a74", "#43906d", "#72bd8e", "#b6e6c2", "#e8ffd2", "#173430",
        "#c8ffb0", "#3d6e52", "#ffffff"]
# Honey: cool key light greys warm colours down, so the body is lighter and more saturated than the jade.
AMBER = ["#6a3a14", "#a8622a", "#d9993f", "#cf8f3a", "#f0bc62", "#fbe3a8", "#fff4d8", "#7a4318",
         "#ffe08a", "#7a4a26", "#ffffff"]
BOMB = ["#1d1a25", "#2a2634", "#3a3447", "#353043", "#544b63", "#7c7192", "#ff9c40", "#14121a",
        "#ff7a22", "#6b4a2a", "#fff1a8"]

DEEP, DARK, MID, MID_ALT, LIGHT, HI, EYE, MOUTH, CORE, ACCENT, SPARK = range(11)

# Hop flipbook: (width scale, height scale, lift in voxels).
HOP = {
    "Idle": (1.0, 1.0, 0),
    "Walk_00": (1.13, 0.8, 0),   # squash (landing / anticipation)
    "Walk_01": (0.9, 1.14, 1),   # launch, stretched
    "Walk_02": (0.98, 1.02, 2),  # apex
    "Walk_03": (0.94, 1.08, 1),  # falling
}


def _blob_inside(rx, ry, h, lift, belly=0.4, bottom=0.78):
    """Jelly drop: widest at `belly` of the height, flattened base whose radius is `bottom` of the max."""
    low = belly * h / math.sqrt(1.0 - bottom * bottom)
    high = (1.0 - belly) * h
    zc = lift + belly * h

    def inside(x, y, z):
        if z < lift or z > lift + h:
            return False
        dz = z - zc
        rz = low if dz < 0 else high
        return (x / rx) ** 2 + (y / ry) ** 2 + (dz / rz) ** 2 <= 1.0

    return inside


def add_blob(part, cx, cy, rx, ry, h, lift, col=MID, belly=0.4, bottom=0.78):
    inside = _blob_inside(rx, ry, h, lift, belly, bottom)
    part._bounds_apply((cx - rx, cy - ry, lift), (cx + rx, cy + ry, lift + h),
                       lambda x, y, z: inside(x - cx, y - cy, z), col, False, False)


def shade_jelly(part, lift, h, seed, hi_dir=(-0.45, -0.35)):
    """Value bands by height + soft large-scale variation + a specular cluster on the top-front-left."""
    zs = [p[2] for p in part.vox]
    top = max(zs)

    def fn(p, v):
        x, y, z = p
        if v[1]:
            return None
        t = (z + 0.5 - lift) / max(1.0, h)
        exposed_top = part.exposed(p, 2, 1)
        if z <= lift:
            return (DEEP, False)
        if t < 0.22:
            return (DARK, False)
        n = vnoise(x, y, z, scale=4.0, seed=seed)
        col = MID_ALT if n > 0.62 else MID
        if exposed_top and t > 0.62:
            col = LIGHT
        if t > 0.86 and exposed_top:
            col = LIGHT
        return (col, False)

    part.paint(fn)

    # Specular highlight: a small cluster on the upper front-left of the dome (only exposed top voxels).
    xs = [p[0] for p in part.vox]
    ys = [p[1] for p in part.vox]
    cx = (min(xs) + max(xs) + 1) * 0.5
    cy = (min(ys) + max(ys) + 1) * 0.5
    rx = (max(xs) + 1 - min(xs)) * 0.5
    ry = (max(ys) + 1 - min(ys)) * 0.5
    hx, hy = cx + hi_dir[0] * rx, cy + hi_dir[1] * ry
    rad = max(1.4, rx * 0.28)

    def hi(p, v):
        x, y, z = p
        if v[1] or not part.exposed(p, 2, 1):
            return None
        d = math.hypot(x + 0.5 - hx, y + 0.5 - hy)
        if d <= rad * 0.55:
            return (HI, False)
        if d <= rad:
            return (LIGHT, False)
        return None

    part.paint(hi)


def front_voxel(part, x, z):
    """Front-most (min y) voxel of column (x, *, z), or None."""
    ys = [p[1] for p in part.vox if p[0] == x and p[2] == z]
    return (x, min(ys), z) if ys else None


def stamp_front(part, cells, col, glow=False, depth=1):
    """Paints a face feature onto the front surface; cells = [(x, z), ...]."""
    for x, z in cells:
        p = front_voxel(part, x, z)
        if p is None:
            continue
        for d in range(depth):
            q = (p[0], p[1] + d, p[2])
            if q in part.vox:
                part.vox[q] = (col, glow)


def face(part, z_eye, eye_dx, eye_w=2, eye_h=3, mouth=True, angry=False, pupil=True):
    """Two glowing eyes (with a dark pupil voxel), optional mouth slit. eye_dx = inner edge offset from centre."""
    for side in (-1, 1):
        x0 = eye_dx if side > 0 else -eye_dx - eye_w
        cells = [(x, z) for x in range(x0, x0 + eye_w) for z in range(z_eye, z_eye + eye_h)]
        if angry:
            # Slanted brow: drop the outer-top voxel, keep the inner-top one.
            outer = x0 + eye_w - 1 if side > 0 else x0
            cells = [c for c in cells if not (c[0] == outer and c[1] == z_eye + eye_h - 1)]
        stamp_front(part, cells, EYE, glow=True)
        if pupil:
            inner = x0 if side > 0 else x0 + eye_w - 1
            stamp_front(part, [(inner, z_eye)], MOUTH)
    if mouth:
        stamp_front(part, [(x, z_eye - 2) for x in range(-1, 1)], MOUTH)


# ---------------------------------------------------------------------------------------------------------
def build_slime(name="Slime"):
    """Basic fodder (W1+). Footprint ~1.2 m, height ~1.0 m, jade jelly."""
    model = VoxelModel(name, JADE)
    for frame, (sw, sh, lift) in HOP.items():
        part = model.add(Part(frame, (0, 0, 0)))
        rx, ry, h = 6.0 * sw, 5.6 * sw, 9.6 * sh
        add_blob(part, 0, 0, rx, ry, h, lift)
        shade_jelly(part, lift, h, seed=11)
        z_eye = lift + int(round(h * 0.42))
        face(part, z_eye, eye_dx=1, eye_w=2, eye_h=3 if sh >= 0.95 else 2)
    return model


def build_bomb(name="BombSlime"):
    """Exploder. Dark plum jelly that reads by its glowing cracks, eyes and lit fuse (~1.0 m + fuse)."""
    model = VoxelModel(name, BOMB)
    for frame, (sw, sh, lift) in HOP.items():
        # Heavier hop: half the stretch, lift capped at 1.
        sw = 1.0 + (sw - 1.0) * 0.6
        sh = 1.0 + (sh - 1.0) * 0.6
        lift = min(lift, 1)
        part = model.add(Part(frame, (0, 0, 0)))
        rx, ry, h = 5.0 * sw, 5.0 * sw, 9.0 * sh
        add_blob(part, 0, 0, rx, ry, h, lift, belly=0.45, bottom=0.7)
        shade_jelly(part, lift, h, seed=23, hi_dir=(-0.4, -0.4))

        # Glowing cracks: a jagged ring around the belly, broken into segments.
        zc = lift + int(round(h * 0.45))

        def crack(p, v, zc=zc):
            x, y, z = p
            if not part.exposed(p):
                return None
            a = math.atan2(y + 0.5, x + 0.5)
            wob = int(round(1.4 * math.sin(a * 5.0)))
            seg = math.sin(a * 3.0 + 0.7) > -0.35
            if seg and z == zc + wob:
                return (CORE, True)
            return None

        part.paint(crack)

        # Fuse: short bent cord from the top with a spark at the tip.
        top = max(p[2] for p in part.vox)
        fuse = [(0, 0, top + 1), (0, 0, top + 2), (1, 0, top + 3)]
        for q in fuse:
            part.vox[q] = (ACCENT, False)
        part.vox[(1, 0, top + 4)] = (SPARK, True)
        part.vox[(2, 0, top + 4)] = (EYE, True)
        part.vox[(1, -1, top + 4)] = (EYE, True)

        z_eye = lift + int(round(h * 0.56))
        face(part, z_eye, eye_dx=1, eye_w=2, eye_h=2, mouth=False, angry=True, pupil=False)
    return model


def _lobes():
    # Dividing cell: two overlapping domes side by side, (cx, cy, rx, ry, h) in voxels.
    return [(-3.2, 0.0, 4.3, 5.0, 9.2), (3.2, 0.0, 4.3, 5.0, 9.2)]


def build_splitter(name="SplitterSlime"):
    """Splits on death. A honey jelly caught mid-division (~1.5 m): two domes, a crease between them,
    one eye and one glowing nucleus per half - reads as "about to split" from the top-down camera."""
    model = VoxelModel(name, AMBER)
    for frame, (sw, sh, lift) in HOP.items():
        sw = 1.0 + (sw - 1.0) * 0.8
        sh = 1.0 + (sh - 1.0) * 0.8
        part = model.add(Part(frame, (0, 0, 0)))
        lobes = _lobes()
        for cx, cy, rx, ry, h in lobes:
            add_blob(part, cx * sw, cy * sw, rx * sw, ry * sw, h * sh, lift)
        shade_jelly(part, lift, 9.2 * sh, seed=37)

        # No painted crease: the waist between the domes shades itself (a painted band read as a strap).

        # Nucleus: a 2x2 glowing spot on top of each half, slightly behind the eyes.
        for cx, cy, rx, ry, h in lobes:
            gx = int(math.floor(cx * sw))
            gy = int(math.floor(cy * sw)) + 1
            for dx in (-1, 0):
                for dy in (0, 1):
                    col = [p for p in part.vox if p[0] == gx + dx + (1 if cx > 0 else 0) and p[1] == gy + dy]
                    if col:
                        q = max(col, key=lambda p: p[2])
                        part.vox[q] = (CORE, True)

        z_eye = lift + int(round(9.2 * sh * 0.44))
        face(part, z_eye, eye_dx=3, eye_w=2, eye_h=3 if sh >= 0.95 else 2, mouth=False)
    return model


def build_slimelet(name="SplitSlimelet"):
    """Splitter fragment: a single small amber lobe (~0.7 m) with one nucleus and small eyes."""
    model = VoxelModel(name, AMBER)
    for frame, (sw, sh, lift) in HOP.items():
        part = model.add(Part(frame, (0, 0, 0)))
        rx, ry, h = 3.6 * sw, 3.4 * sw, 6.0 * sh
        add_blob(part, 0, 0, rx, ry, h, lift)
        shade_jelly(part, lift, h, seed=41, hi_dir=(-0.4, -0.2))
        col = [p for p in part.vox if p[0] in (0, -1) and p[1] in (0, 1)]
        for xy in {(p[0], p[1]) for p in col}:
            q = max((p for p in col if (p[0], p[1]) == xy), key=lambda p: p[2])
            part.vox[q] = (CORE, True)
        z_eye = lift + int(round(h * 0.4))
        face(part, z_eye, eye_dx=0, eye_w=1, eye_h=2, mouth=False, pupil=False)
    return model


BUILDERS = {
    "Slime": build_slime,
    "BombSlime": build_bomb,
    "SplitterSlime": build_splitter,
    "SplitSlimelet": build_slimelet,
}


def build_models(names=None):
    out = {}
    for n in names or BUILDERS:
        out[n] = BUILDERS[n]()
    return out

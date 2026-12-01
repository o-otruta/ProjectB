"""Procedural voxel generator for ProjectB arena perimeter scenery (mountains, cliffs, rocks, trees).

Uses the same greedy-quad face-winding, coordinate frame, and 256x1 palette UV conventions as
`voxel_boss_builder.py`, with a single material slot per mesh (`ArenaBorder_Palette`) for zero-GC
GPU instancing in Unity (`ProjectB/VoxelLit`).
"""

import math
import os

import bpy

PALETTE_WIDTH = 256
PALETTE_STRIDE = 4

PALETTE = [
    "#808080",  # 0: unused
    # Bark ramp (1..4)
    "#2b180e",
    "#4a2c1a",
    "#6b4226",
    "#8c5a36",
    # Pine foliage ramp (5..8)
    "#143d22",
    "#1b5732",
    "#277844",
    "#3da158",
    # Oak foliage ramp (9..12)
    "#1d5e26",
    "#329a34",
    "#5cc43b",
    "#94df4f",
    # Cliff/mountain slate ramp (13..18)
    "#2c323b",
    "#434b57",
    "#5e6878",
    "#7d8899",
    "#a1acb8",
    "#c8d2dc",
    # Alpine snow (19)
    "#eef3f7",
    # Moss ledges (20..21)
    "#3c692b",
    "#588f35",
    # Earthy talus/base (22..23)
    "#4e4234",
    "#6c5b46",
]

_DIRS = ((0, 1), (0, -1), (1, 1), (1, -1), (2, 1), (2, -1))


def _hash(x, y, z, seed):
    h = (x * 374761393 + y * 668265263 + z * 2147483647 + seed * 974634601) & 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((h ^ (h >> 16)) & 0xFFFFFF) / float(0x1000000)


def vnoise(x, y, z, scale=6.0, seed=0):
    """Smooth value noise in [0, 1) on a lattice of `scale` voxels."""
    fx, fy, fz = x / scale, y / scale, z / scale
    ix, iy, iz = math.floor(fx), math.floor(fy), math.floor(fz)
    tx, ty, tz = fx - ix, fy - iy, fz - iz
    tx, ty, tz = tx * tx * (3.0 - 2.0 * tx), ty * ty * (3.0 - 2.0 * ty), tz * tz * (3.0 - 2.0 * tz)

    def lerp(a, b, t):
        return a + (b - a) * t

    c = [[[_hash(ix + i, iy + j, iz + k, seed) for k in (0, 1)] for j in (0, 1)] for i in (0, 1)]
    x00 = lerp(c[0][0][0], c[1][0][0], tx)
    x10 = lerp(c[0][1][0], c[1][1][0], tx)
    x01 = lerp(c[0][0][1], c[1][0][1], tx)
    x11 = lerp(c[0][1][1], c[1][1][1], tx)
    return lerp(lerp(x00, x10, ty), lerp(x01, x11, ty), tz)


def fbm2(x, y, seed=0):
    return (
        vnoise(x, y, 0.0, 7.0, seed) * 0.55
        + vnoise(x, y, 3.7, 3.5, seed + 17) * 0.30
        + vnoise(x, y, 9.1, 1.8, seed + 53) * 0.15
    )


class VoxelGrid:
    """Single-mesh voxel grid with integer voxel coordinates and customizable meter scale."""

    def __init__(self, name, voxel_size):
        self.name = name
        self.voxel_size = float(voxel_size)
        self.vox = {}

    def set(self, x, y, z, col):
        self.vox[(x, y, z)] = col

    def has(self, x, y, z):
        return (x, y, z) in self.vox

    def fill_column(self, x, y, z_min, z_max, col_fn):
        for z in range(z_min, z_max + 1):
            self.vox[(x, y, z)] = col_fn(x, y, z, z_max)

    def ellipsoid(self, c, r, col, noise_amp=0.0, noise_scale=4.0, seed=0, z_min=-1):
        cx, cy, cz = c
        rx, ry, rz = r
        lo_x, hi_x = math.floor(cx - rx - noise_amp - 1), math.ceil(cx + rx + noise_amp + 1)
        lo_y, hi_y = math.floor(cy - ry - noise_amp - 1), math.ceil(cy + ry + noise_amp + 1)
        lo_z, hi_z = max(z_min, math.floor(cz - rz - noise_amp - 1)), math.ceil(cz + rz + noise_amp + 1)
        for x in range(lo_x, hi_x + 1):
            for y in range(lo_y, hi_y + 1):
                for z in range(lo_z, hi_z + 1):
                    px, py, pz = x + 0.5, y + 0.5, z + 0.5
                    n = (vnoise(px, py, pz, noise_scale, seed) - 0.5) * 2.0 * noise_amp if noise_amp > 0 else 0.0
                    d = ((px - cx) / max(0.5, rx + n)) ** 2 + ((py - cy) / max(0.5, ry + n)) ** 2 + ((pz - cz) / max(0.5, rz + n * 0.7)) ** 2
                    if d <= 1.0:
                        self.vox[(x, y, z)] = col

    def capsule(self, a, b, r0, r1, col, z_min=-1):
        ax, ay, az = a
        bx, by, bz = b
        dx, dy, dz = bx - ax, by - ay, bz - az
        ll = dx * dx + dy * dy + dz * dz or 1e-6
        rm = max(r0, r1) + 1
        for x in range(math.floor(min(ax, bx) - rm), math.ceil(max(ax, bx) + rm) + 1):
            for y in range(math.floor(min(ay, by) - rm), math.ceil(max(ay, by) + rm) + 1):
                for z in range(max(z_min, math.floor(min(az, bz) - rm)), math.ceil(max(az, bz) + rm) + 1):
                    px, py, pz = x + 0.5, y + 0.5, z + 0.5
                    t = max(0.0, min(1.0, ((px - ax) * dx + (py - ay) * dy + (pz - az) * dz) / ll))
                    qx, qy, qz = ax + dx * t, ay + dy * t, az + dz * t
                    rr = r0 + (r1 - r0) * t
                    if (px - qx) ** 2 + (py - qy) ** 2 + (pz - qz) ** 2 <= rr * rr:
                        self.vox[(x, y, z)] = col

    def embed_base(self):
        """Ensure every grounded column at z == 0 also has a skirt voxel at z == -1."""
        base_cols = [(x, y, col) for (x, y, z), col in self.vox.items() if z == 0]
        for x, y, col in base_cols:
            if (x, y, -1) not in self.vox:
                self.vox[(x, y, -1)] = col

    def paint(self, fn):
        updates = {}
        for p, col in self.vox.items():
            nc = fn(p, col)
            if nc is not None:
                updates[p] = nc
        self.vox.update(updates)

    def greedy_quads(self):
        vox = self.vox
        for axis, sign in _DIRS:
            u, v = (axis + 1) % 3, (axis + 2) % 3
            slices = {}
            for p, col in vox.items():
                q = [p[0], p[1], p[2]]
                q[axis] += sign
                if tuple(q) in vox:
                    continue
                plane = p[axis] + (1 if sign > 0 else 0)
                slices.setdefault(plane, {})[(p[u], p[v])] = col
            for plane, mask in slices.items():
                done = set()
                for (a, b) in sorted(mask, key=lambda t: (t[1], t[0])):
                    if (a, b) in done:
                        continue
                    col = mask[(a, b)]
                    w = 1
                    while (a + w, b) in mask and (a + w, b) not in done and mask[(a + w, b)] == col:
                        w += 1
                    h = 1
                    while all((a + i, b + h) in mask and (a + i, b + h) not in done and mask[(a + i, b + h)] == col for i in range(w)):
                        h += 1
                    for i in range(w):
                        for j in range(h):
                            done.add((a + i, b + j))
                    yield axis, sign, plane, a, b, w, h, col

    def bounds_m(self):
        xs = [p[0] for p in self.vox]
        ys = [p[1] for p in self.vox]
        zs = [p[2] for p in self.vox]
        vs = self.voxel_size
        return (
            round((max(xs) + 1 - min(xs)) * vs, 2),
            round((max(ys) + 1 - min(ys)) * vs, 2),
            round((max(zs) + 1 - min(zs)) * vs, 2),
        )


def _ridge_dist(px, py, ax, ay, bx, by):
    dx, dy = bx - ax, by - ay
    ll = dx * dx + dy * dy or 1e-6
    t = max(0.0, min(1.0, ((px - ax) * dx + (py - ay) * dy) / ll))
    qx, qy = ax + dx * t, ay + dy * t
    return math.hypot(px - qx, py - qy), t


def build_mountain_peak():
    """Asymmetric twin-ridge alpine massif (voxel=0.5m, ~15x14x16m)."""
    g = VoxelGrid("BorderMountainPeak", 0.5)
    for x in range(-16, 17):
        for y in range(-15, 16):
            px, py = x + 0.5, y + 0.5
            # Main peak off-center (-1.5, 1.0), secondary shoulder peak (+6.5, -2.5)
            d_main = math.hypot((px + 1.5) * 1.0, (py - 1.0) * 1.08)
            d_sub = math.hypot((px - 6.5) * 1.15, (py + 2.5) * 1.1)

            # Diagonal spine ridges radiating from main summit
            r1, t1 = _ridge_dist(px, py, -1.5, 1.0, -12.0, -7.0)
            r2, t2 = _ridge_dist(px, py, -1.5, 1.0, 9.5, 9.0)
            r3, t3 = _ridge_dist(px, py, -1.5, 1.0, 6.5, -2.5)

            h_main = 31.5 - d_main * 2.15
            h_sub = 21.0 - d_sub * 2.10
            h_r1 = (1.0 - t1) * 26.0 - r1 * 2.4
            h_r2 = (1.0 - t2) * 24.5 - r2 * 2.5
            h_r3 = (1.0 - 0.35 * t3) * 23.0 - r3 * 2.3

            base_h = max(h_main, h_sub, h_r1, h_r2, h_r3)
            # Carve stepped strata and rocky crags
            crag = (fbm2(px, py, seed=101) - 0.5) * 6.5
            crevice = abs(vnoise(px, py, 0.0, 3.2, 207) - 0.5) * 4.5
            raw_h = base_h + crag - crevice

            # Steep terraced quantization for readable voxel ledges
            h = math.floor(raw_h)
            if h >= 1:
                # Slight overhang flare at base
                for z in range(-1, h + 1):
                    g.set(x, y, z, 15)

    def paint_peak(p, _col):
        x, y, z = p
        if z <= 1:
            return 22 if vnoise(x, y, z, 2.5, 11) < 0.55 else 23
        is_top = not g.has(x, y, z + 1)
        n = vnoise(x, y, z, 3.8, 303)
        snow_line = 18.5 + (n - 0.5) * 3.5
        # Snow cap and streaks down upper crevices
        if z >= snow_line + 1.5 or (z >= snow_line and is_top):
            return 19
        if z >= snow_line - 2.0 and is_top and n > 0.40:
            return 18
        # Mossy ledges on flat steps in lower 40%
        if z <= 11 and is_top and vnoise(x, y, z, 2.6, 409) > 0.36:
            return 21 if z >= 5 else 20
        # Stratified slate rock colors
        strata = z * 0.25 + n * 2.2
        if z <= 4:
            return 13 if strata % 2.0 < 1.1 else 14
        if is_top:
            return 17 if z > 13 else 16
        band = int(strata) % 3
        if z > 16:
            return (16, 17, 15)[band]
        return (14, 15, 16)[band]

    g.paint(paint_peak)
    g.embed_base()
    return g


def build_mountain_ridge():
    """Broad 3-pinnacle elongated rocky valley ridge (voxel=0.5m, ~19x11x11m)."""
    g = VoxelGrid("BorderMountainRidge", 0.5)
    peaks = [(-10.5, -0.5, 17.5, 1.5), (-1.0, 1.2, 22.0, 1.45), (9.5, -0.8, 18.5, 1.55)]
    for x in range(-20, 21):
        for y in range(-11, 12):
            px, py = x + 0.5, y + 0.5
            # Spine connecting the 3 pinnacles along X
            r_spine, t_spine = _ridge_dist(px, py, -15.0, 0.0, 15.0, 0.0)
            arch = math.sin(t_spine * math.pi)
            h_spine = (10.0 + 7.5 * arch) - r_spine * 1.95
            h_peaks = max(ph - math.hypot((px - cx) * 0.95, (py - cy) * 1.25) * slope for cx, cy, ph, slope in peaks)
            crag = (fbm2(px, py, seed=512) - 0.5) * 5.2
            h = math.floor(max(h_spine, h_peaks) + crag)
            if h >= 1:
                for z in range(-1, h + 1):
                    g.set(x, y, z, 15)

    def paint_ridge(p, _col):
        x, y, z = p
        if z <= 1:
            return 22 if vnoise(x, y, z, 2.5, 19) < 0.55 else 23
        is_top = not g.has(x, y, z + 1)
        n = vnoise(x, y, z, 3.5, 617)
        if z >= 18 + (n - 0.5) * 2.5 and (is_top or n > 0.55):
            return 19 if z >= 20 else 18
        if z <= 10 and is_top and vnoise(x, y, z, 2.8, 701) > 0.34:
            return 21 if z >= 4 else 20
        if is_top:
            return 17 if z > 12 else 16
        strata = int(z * 0.4 + n * 2.0) % 3
        if z <= 4:
            return 13 if strata == 0 else 14
        return (14, 15, 16)[strata]

    g.paint(paint_ridge)
    g.embed_base()
    return g


def build_cliff_rock():
    """Stepped mossy cliff outcrop wide along X, shallower along Y (voxel=0.25m, ~6.0x4.0x4.5m)."""
    g = VoxelGrid("BorderCliffRock", 0.25)
    # Main blocky crag + flanking step + side buttress
    g.ellipsoid((-1.5, 0.0, 5.5), (8.5, 5.8, 11.5), 15, noise_amp=2.0, noise_scale=3.2, seed=811)
    g.ellipsoid((5.5, 0.8, 3.2), (6.5, 4.8, 7.5), 15, noise_amp=1.6, noise_scale=3.0, seed=823)
    g.ellipsoid((-7.0, -0.8, 2.5), (5.0, 4.5, 6.2), 14, noise_amp=1.4, noise_scale=2.8, seed=839)
    # Flatten bottom slightly and add base talus stones
    g.ellipsoid((-3.5, 3.2, 0.8), (3.0, 2.4, 2.5), 14, noise_amp=0.6, noise_scale=2.0, seed=853)
    g.ellipsoid((4.0, -3.0, 0.8), (2.8, 2.2, 2.2), 14, noise_amp=0.6, noise_scale=2.0, seed=863)

    # Terrace flat shelves on top for voxel crispness
    to_remove = [p for p in g.vox if p[2] > 16 or (p[2] > 12 and vnoise(p[0], p[1], p[2], 2.5, 877) < 0.28)]
    for p in to_remove:
        del g.vox[p]

    def paint_cliff(p, _col):
        x, y, z = p
        if z <= 0:
            return 22 if vnoise(x, y, z, 2.2, 41) < 0.6 else 23
        is_top = not g.has(x, y, z + 1)
        n = vnoise(x, y, z, 3.0, 907)
        if is_top and vnoise(x, y, z, 2.5, 919) > 0.28:
            return 21 if (n > 0.45 or z > 7) else 20
        if is_top:
            return 17
        if z <= 3:
            return 13 if n < 0.5 else 14
        return (14, 15, 16)[int(z * 0.45 + n * 2.0) % 3]

    g.paint(paint_cliff)
    g.embed_base()
    return g


def build_rock_cluster():
    """Cluster of 3 interlocking mossy boulders + pebbles (voxel=0.2m, ~4.4x3.6x2.8m)."""
    g = VoxelGrid("BorderRockCluster", 0.2)
    # Main slanted crag
    g.ellipsoid((-1.8, 0.5, 4.2), (6.5, 5.5, 9.2), 15, noise_amp=1.6, noise_scale=3.0, seed=1009)
    # Secondary mid boulder
    g.ellipsoid((4.8, -1.2, 2.8), (5.2, 4.5, 6.2), 15, noise_amp=1.4, noise_scale=2.8, seed=1021)
    # Low front-left boulder
    g.ellipsoid((-5.8, -3.0, 1.8), (4.2, 3.6, 4.4), 14, noise_amp=1.0, noise_scale=2.5, seed=1033)
    # Small pebbles
    g.ellipsoid((2.2, 4.6, 1.0), (2.4, 2.2, 2.4), 14, noise_amp=0.4, noise_scale=2.0, seed=1049)
    g.ellipsoid((7.8, 2.5, 0.9), (2.2, 2.0, 2.1), 14, noise_amp=0.4, noise_scale=2.0, seed=1061)

    def paint_cluster(p, _col):
        x, y, z = p
        if z <= 0:
            return 22
        is_top = not g.has(x, y, z + 1)
        n = vnoise(x, y, z, 2.8, 1087)
        if is_top and vnoise(x, y, z, 2.2, 1093) > 0.38:
            return 21 if z >= 5 else 20
        if is_top:
            return 17
        if z <= 2:
            return 13 if n < 0.45 else 14
        return 16 if n > 0.58 else (15 if n > 0.25 else 14)

    g.paint(paint_cluster)
    g.embed_base()
    return g


def build_pine_tall():
    """Towering ancient conifer with 5 scalloped bough tiers (voxel=0.2m, ~4.4x4.4x7.6m)."""
    g = VoxelGrid("BorderPineTall", 0.2)
    # Flared root buttresses & sturdy trunk
    g.capsule((0, 0, -1), (0, 0, 29), 2.1, 0.85, 2)
    for rx, ry in ((2.0, 0.5), (-1.8, 1.2), (0.5, -2.0), (-1.2, -1.6)):
        g.capsule((rx, ry, -1), (0, 0, 4.5), 1.25, 0.7, 1)

    # 5 staggered scalloped bough tiers (z0, z1, max_r, lobes, seed)
    tiers = [
        (7, 14, 11.0, 7, 1201),
        (13, 20, 9.2, 6, 1217),
        (19, 25, 7.2, 6, 1231),
        (24, 30, 5.2, 5, 1249),
        (29, 34, 3.4, 5, 1277),
    ]
    for z0, z1, max_r, lobes, seed in tiers:
        span = max(1, z1 - z0)
        for z in range(z0, z1 + 1):
            t = (z - z0) / float(span)
            base_r = max_r * (1.0 - 0.88 * (t ** 0.78))
            rm = math.ceil(base_r + 2)
            for x in range(-rm, rm + 1):
                for y in range(-rm, rm + 1):
                    px, py = x + 0.5, y + 0.5
                    dist = math.hypot(px, py)
                    ang = math.atan2(py, px)
                    lobe = math.sin(ang * lobes + seed * 0.37) * (1.45 * (1.0 - t * 0.65))
                    droop = (vnoise(px, py, z, 2.4, seed) - 0.45) * 1.5
                    if dist <= base_r + lobe + droop:
                        g.set(x, y, z, 6)

    # Crisp spire tip
    for z in range(34, 38):
        r = 1.6 if z == 34 else (1.1 if z == 35 else 0.6)
        for x in range(-2, 3):
            for y in range(-2, 3):
                if math.hypot(x + 0.5, y + 0.5) <= r:
                    g.set(x, y, z, 8 if z >= 36 else 7)

    def paint_pine(p, col):
        x, y, z = p
        if col in (1, 2):
            n = vnoise(x, y, z, 2.2, 1301)
            if z <= 1 or n < 0.25:
                return 1
            return 3 if n > 0.62 else 2
        # Foliage shading: sunlit upper tips vs shadowed underside
        has_above = g.has(x, y, z + 1)
        has_below = g.has(x, y, z - 1)
        n = vnoise(x, y, z, 2.5, 1319)
        if not has_above:
            return 8 if (n > 0.42 or z >= 26) else 7
        if not has_below:
            return 5
        return 7 if n > 0.58 else (6 if n > 0.24 else 5)

    g.paint(paint_pine)
    g.embed_base()
    return g


def build_oak_ancient():
    """Massive ancient forest oak with gnarled trunk and billowy canopy (voxel=0.2m, ~5.2x5.2x6.4m)."""
    g = VoxelGrid("BorderOakAncient", 0.2)
    # Flared roots + thick gnarled trunk + 4 heavy limbs
    g.capsule((0, 0, -1), (0.3, -0.2, 16), 2.5, 1.5, 2)
    for rx, ry in ((2.6, 0.8), (-2.4, 1.4), (0.6, -2.5), (-1.6, -2.0)):
        g.capsule((rx, ry, -1), (0, 0, 5.5), 1.45, 0.85, 1)

    branches = [
        ((0.2, 0.0, 12), (4.2, 2.8, 19.5), 1.35, 0.75),
        ((0.0, 0.0, 13), (-4.5, 2.2, 20.0), 1.35, 0.75),
        ((0.1, -0.2, 12.5), (2.2, -4.4, 19.0), 1.3, 0.75),
        ((-0.2, -0.1, 13.5), (-3.0, -3.8, 20.5), 1.3, 0.75),
        ((0.0, 0.0, 14), (0.0, 0.4, 24.5), 1.4, 0.8),
    ]
    for a, b, r0, r1 in branches:
        g.capsule(a, b, r0, r1, 3)

    # 6 overlapping billowy foliage clusters
    clusters = [
        ((0.0, 0.2, 25.0), (8.5, 8.2, 6.4), 1401),
        ((5.8, 3.2, 21.5), (6.8, 6.4, 5.4), 1423),
        ((-6.0, 2.8, 22.0), (6.8, 6.4, 5.6), 1439),
        ((3.2, -5.8, 21.0), (6.6, 6.2, 5.2), 1451),
        ((-4.2, -5.0, 22.2), (6.5, 6.0, 5.4), 1471),
        ((0.5, 5.2, 23.0), (6.2, 5.8, 5.0), 1487),
    ]
    for center, radii, seed in clusters:
        g.ellipsoid(center, radii, 10, noise_amp=1.6, noise_scale=3.0, seed=seed, z_min=14)

    def paint_oak(p, col):
        x, y, z = p
        if col in (1, 2, 3):
            n = vnoise(x, y, z, 2.2, 1511)
            if z <= 1:
                return 1
            if n > 0.68:
                return 4
            return 3 if n > 0.32 else 2
        has_above = g.has(x, y, z + 1)
        has_below = g.has(x, y, z - 1)
        n = vnoise(x, y, z, 2.6, 1523)
        if not has_above:
            if z >= 26 or n > 0.48:
                return 12
            return 11
        if not has_below or z <= 17:
            return 9
        return 11 if n > 0.52 else (10 if n > 0.2 else 9)

    g.paint(paint_oak)
    g.embed_base()
    return g


def create_palette_image():
    name = "arena_border_palette"
    img = bpy.data.images.get(name)
    if img is None or tuple(img.size) != (PALETTE_WIDTH, 1):
        if img is not None:
            bpy.data.images.remove(img)
        img = bpy.data.images.new(name, PALETTE_WIDTH, 1, alpha=False)
    px = [0.5, 0.5, 0.5, 1.0] * PALETTE_WIDTH
    for i, hx in enumerate(PALETTE):
        r, g, b = (int(hx[k : k + 2], 16) / 255.0 for k in (1, 3, 5))
        for j in range(PALETTE_STRIDE):
            o = (i * PALETTE_STRIDE + j) * 4
            px[o : o + 4] = [r, g, b, 1.0]
    img.colorspace_settings.name = "sRGB"
    img.pixels = px
    img.update()
    return img


def get_or_create_material(image):
    name = "ArenaBorder_Palette"
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = image
    tex.interpolation = "Closest"
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.9
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def grid_to_blender_object(grid, mat, collection, location=(0.0, 0.0, 0.0)):
    verts, faces, uvs = [], [], []
    vs = grid.voxel_size
    for axis, sign, plane, a, b, w, h, col in grid.greedy_quads():
        u, v = (axis + 1) % 3, (axis + 2) % 3
        corners = ((a, b), (a + w, b), (a + w, b + h), (a, b + h))
        if sign < 0:
            corners = corners[::-1]
        base = len(verts)
        for ca, cb in corners:
            q = [0.0, 0.0, 0.0]
            q[axis] = plane
            q[u] = ca
            q[v] = cb
            verts.append((q[0] * vs, q[1] * vs, q[2] * vs))
        faces.append((base, base + 1, base + 2, base + 3))
        uvs.append(((col * PALETTE_STRIDE + PALETTE_STRIDE * 0.5) / PALETTE_WIDTH, 0.5))

    me = bpy.data.meshes.new(grid.name)
    me.from_pydata(verts, [], faces)
    me.materials.append(mat)
    uv_layer = me.uv_layers.new(name="UVMap")
    for fi, poly in enumerate(me.polygons):
        poly.material_index = 0
        for li in poly.loop_indices:
            uv_layer.data[li].uv = uvs[fi]
    me.validate()
    me.update()

    obj = bpy.data.objects.new(grid.name, me)
    obj.location = location
    collection.objects.link(obj)
    return obj, {"quads": len(faces), "verts": len(verts), "voxels": len(grid.vox), "size_m": grid.bounds_m()}


def build_all(showcase_layout=True):
    coll_name = "ArenaBorderProps"
    coll = bpy.data.collections.get(coll_name)
    if coll is None:
        coll = bpy.data.collections.new(coll_name)
        bpy.context.scene.collection.children.link(coll)
    for o in list(coll.objects):
        me = o.data
        bpy.data.objects.remove(o)
        if me is not None and me.users == 0:
            bpy.data.meshes.remove(me)

    img = create_palette_image()
    mat = get_or_create_material(img)

    builders = [
        (build_mountain_peak, (-22.0, 12.0, 0.0)),
        (build_mountain_ridge, (4.0, 12.0, 0.0)),
        (build_cliff_rock, (-16.0, -4.0, 0.0)),
        (build_rock_cluster, (-5.0, -4.0, 0.0)),
        (build_pine_tall, (4.0, -4.0, 0.0)),
        (build_oak_ancient, (14.0, -4.0, 0.0)),
    ]

    objects = []
    report = {}
    for fn, loc in builders:
        grid = fn()
        obj, stats = grid_to_blender_object(grid, mat, coll, loc if showcase_layout else (0.0, 0.0, 0.0))
        objects.append(obj)
        report[grid.name] = stats
    return objects, img, report


def export_all(objects, img, out_dir):
    os.makedirs(out_dir, exist_ok=True)
    img.filepath_raw = os.path.join(out_dir, "arena_border_palette.png")
    img.file_format = "PNG"
    img.save()

    win = bpy.context.window_manager.windows[0]
    area = next((a for a in win.screen.areas if a.type == "VIEW_3D"), win.screen.areas[0])
    exported = []
    for obj in objects:
        saved_loc = obj.location.copy()
        obj.location = (0.0, 0.0, 0.0)
        with bpy.context.temp_override(window=win, area=area):
            bpy.ops.object.select_all(action="DESELECT")
            obj.select_set(True)
            bpy.context.view_layer.objects.active = obj
            out_path = os.path.join(out_dir, f"{obj.name}.obj")
            bpy.ops.wm.obj_export(
                filepath=out_path,
                export_selected_objects=True,
                export_materials=True,
                export_uv=True,
                export_normals=True,
                forward_axis="NEGATIVE_Z",
                up_axis="Y",
            )
            exported.append(out_path)
        obj.location = saved_loc
    return exported

"""Challenge Shrine v2 (arena): octagonal two-tier dais, four rune obelisks, a pedestal and a floating crystal.

Run after voxel_boss_builder.py in the same namespace (see tools/shrine_finalize.py):

    models = ns["build_models"]()          # {"ChallengeShrine": VoxelModel}

Parts (each exported as its own OBJ, Unity animates and tints them):
    Main     - stone: dais, obelisks, pedestal. Never glows.
    Glyphs   - static glowing runes: obelisk slits, inlaid ring on the dais, pedestal bowl.
    Crystal  - floating crystal above the pedestal (bobs and spins in code).
    Orbit    - three shards circling the crystal (ChallengeShrine.runeRingVisual spins it).

Glyphs / Crystal / Orbit use only the neutral GLOW_* entries: ChallengeShrine tints them per state through
_BaseColor / _EmissionColor (idle arcane violet, active danger red, completed gold). Stone follows the night
palette of the arena lanterns.
"""

PALETTE = [
    "#252a32",  # 0 stone deep (cracks, under ledges)
    "#30363f",  # 1 stone dark
    "#3c434e",  # 2 stone
    "#4b535f",  # 3 stone light
    "#5d6673",  # 4 stone highlight (top faces)
    "#29493f",  # 5 moss
    "#335a4c",  # 6 moss light
    "#22262d",  # 7 obsidian (obelisk caps, glyph sockets)
    "#343944",  # 8 obsidian light
    "#ffffff",  # 9 glow hot (tinted in Unity)
    "#d2d2dc",  # 10 glow
    "#9696a6",  # 11 glow low
]

DEEP, STONE_DK, STONE, STONE_LT, STONE_HI, MOSS, MOSS_LT, OBS, OBS_LT, GLOW_HI, GLOW, GLOW_LO = range(12)

DAIS_R1 = 15      # lower tier half-width, voxels (3.0 m across)
DAIS_R2 = 11      # upper tier
CRYSTAL_Z = 19    # crystal centre height, voxels
OBELISKS = (      # (x, y, top z): the two in front are shorter so the crystal stays visible from the game camera
    (-11, -11, 19), (10, -11, 19),
    (-11, 10, 25), (10, 10, 25),
)


def _octagon(x, y, r):
    cx, cy = abs(x + 0.5), abs(y + 0.5)
    return cx <= r and cy <= r and cx + cy <= r * 1.42


def _dais(p, glyphs):
    for x in range(-DAIS_R1 - 1, DAIS_R1 + 1):
        for y in range(-DAIS_R1 - 1, DAIS_R1 + 1):
            if _octagon(x, y, DAIS_R1):
                # Chipped rim: the outer ring loses voxels on the top layer by noise.
                edge = not _octagon(x, y, DAIS_R1 - 1.2)
                top = 1
                if edge and vnoise(x, y, 0, 2.2, 11) > 0.62:
                    top = 0
                p.box(x, x, y, y, 0, top, STONE)
            if _octagon(x, y, DAIS_R2):
                edge = not _octagon(x, y, DAIS_R2 - 1.2)
                top = 3
                if edge and vnoise(x, y, 0, 2.0, 23) > 0.7:
                    top = 2
                p.box(x, x, y, y, 2, top, STONE)

    # Inlaid rune ring on the upper tier with eight radial notches: flush glow voxels in Glyphs.
    for x in range(-DAIS_R2, DAIS_R2):
        for y in range(-DAIS_R2, DAIS_R2):
            cx, cy = x + 0.5, y + 0.5
            r = (cx * cx + cy * cy) ** 0.5
            ring = 7.4 <= r <= 8.4
            ang = math.degrees(math.atan2(cy, cx)) % 45.0
            notch = 8.4 < r <= 9.8 and (ang < 5.0 or ang > 40.0)
            if (ring or notch) and (x, y, 3) in p.vox:
                del p.vox[(x, y, 3)]
                glyphs.vox[(x, y, 3)] = (GLOW if ring else GLOW_LO, True)


GLYPH_STAMPS = (  # (u, z) offsets on a 2-wide face column pair; stacked bottom to top with one row gap
    ((0, 0), (0, 1), (0, 2), (1, 1)),
    ((1, 0), (1, 1), (1, 2), (0, 2)),
    ((0, 0), (1, 0), (0, 2), (1, 2)),
    ((0, 0), (1, 1), (0, 2)),
    ((1, 0), (0, 1), (1, 1), (1, 2)),
)


def _obelisk(p, glyphs, ox, oy, top, seed):
    """Plinth, 6x6 foot, 4x4 shaft with chipped edges, 2x2 obsidian cap and a glowing tip that reads from above."""
    p.box(ox - 2, ox + 3, oy - 2, oy + 3, 0, 3, STONE_DK)
    p.box(ox - 2, ox + 3, oy - 2, oy + 3, 4, 6, STONE)
    p.box(ox - 1, ox + 2, oy - 1, oy + 2, 7, top - 4, STONE)
    p.box(ox - 1, ox + 2, oy - 1, oy + 2, top - 3, top - 3, OBS_LT)   # dark band under the cap
    p.box(ox, ox + 1, oy, oy + 1, top - 2, top - 2, OBS)
    glyphs.box(ox, ox + 1, oy, oy + 1, top - 1, top - 1, GLOW, glow=True)
    glyphs.box(ox, ox + 1, oy, oy + 1, top, top, GLOW_HI, glow=True)
    # Chip the vertical edges of the shaft so it reads as old stone, never on the collar.
    for cx in (ox - 1, ox + 2):
        for cy in (oy - 1, oy + 2):
            for z in range(8, top - 4):
                if vnoise(cx, cy, z, 2.0, seed) > 0.66:
                    p.vox.pop((cx, cy, z), None)
    # Rune stamps up the middle two columns of every face.
    faces = ((oy - 1, 0), (oy + 2, 0), (ox - 1, 1), (ox + 2, 1))
    for fi, (fixed, axis) in enumerate(faces):
        z = 9
        k = (seed + fi * 2) % len(GLYPH_STAMPS)
        while z + 2 <= top - 5:
            for u, dz in GLYPH_STAMPS[k]:
                if axis == 0:
                    pos = (ox + u, fixed, z + dz)
                else:
                    pos = (fixed, oy + u, z + dz)
                if pos in p.vox:
                    del p.vox[pos]
                glyphs.vox[pos] = (GLOW, True)
            k = (k + 3) % len(GLYPH_STAMPS)
            z += 5


def _pedestal(p, glyphs):
    p.box(-3, 2, -3, 2, 4, 5, STONE_DK)          # foot
    p.box(-2, 1, -2, 1, 6, 7, STONE)             # column
    p.box(-3, 2, -3, 2, 8, 8, STONE_DK)          # cap underside
    p.box(-4, 3, -4, 3, 9, 9, STONE)             # bowl rim
    p.box(-2, 1, -2, 1, 9, 9, STONE, carve=True)
    p.box(-2, 1, -2, 1, 8, 8, OBS)               # bowl floor
    # Glowing well in the bowl: the crystal's light pooling below it.
    glyphs.box(-1, 0, -1, 0, 9, 9, GLOW_HI, glow=True)
    for x, y in ((-2, -1), (-2, 0), (1, -1), (1, 0), (-1, -2), (0, -2), (-1, 1), (0, 1)):
        glyphs.vox[(x, y, 9)] = (GLOW_LO, True)


def _shade_stone(p, seed):
    """Value noise on stone, lighter on top faces, deep cracks, moss creeping on horizontal ledges."""

    def fn(pt, v):
        col, glow = v
        if glow or col not in (STONE_DK, STONE):
            return None
        x, y, z = pt
        n = vnoise(x, y, z, 3.0, seed)
        top = (x, y, z + 1) not in p.vox
        c = col
        if n < 0.24:
            c = DEEP if col == STONE_DK else STONE_DK
        elif n > 0.74:
            c = STONE_LT
        if top:
            c = STONE_HI if n > 0.68 else STONE_LT
            if z <= 3 and vnoise(x, y, z, 2.6, seed + 7) > 0.7:
                c = MOSS_LT if n > 0.5 else MOSS
        elif _hash(x, y, z, seed + 3) > 0.985:
            c = DEEP
        return (c, False)

    p.paint(fn)


def _crystal(part):
    """Elongated octahedron, ~0.8 m wide and 1.3 m tall: bright edges and tip, cooler faces, dim underside."""
    c = CRYSTAL_Z
    rx, rz = 4.2, 6.6
    for x in range(-5, 5):
        for y in range(-5, 5):
            for z in range(c - 8, c + 8):
                ax, ay, az = abs(x + 0.5), abs(y + 0.5), abs(z + 0.5 - c)
                d = (ax + ay) / rx + az / rz
                if d > 1.0:
                    continue
                upper = z + 0.5 >= c
                on_edge = ax < 1.0 or ay < 1.0          # the four vertical ridges
                if on_edge and upper:
                    col = GLOW_HI
                elif upper:
                    col = GLOW
                else:
                    col = GLOW if on_edge else GLOW_LO
                part.vox[(x, y, z)] = (col, True)


def _orbit(part):
    # Three shards at 120 degrees, radius ~0.85 m, slightly different heights.
    for i, (ang, dz) in enumerate(((90.0, 0), (210.0, -1), (330.0, 1))):
        a = math.radians(ang)
        sx, sy = round(math.cos(a) * 8.5), round(math.sin(a) * 8.5)
        z0 = CRYSTAL_Z - 2 + dz
        part.box(sx - 1, sx, sy - 1, sy, z0, z0 + 2, GLOW, glow=True)
        part.vox[(sx - 1, sy - 1, z0 + 3)] = (GLOW_HI, True)
        part.vox[(sx, sy, z0 - 1)] = (GLOW_LO, True)


def build_shrine():
    model = VoxelModel("ChallengeShrine", PALETTE)
    main = model.add(Part("Main", (0, 0, 0)))
    glyphs = model.add(Part("Glyphs", (0, 0, 0)))
    crystal = model.add(Part("Crystal", (0, 0, CRYSTAL_Z)))
    orbit = model.add(Part("Orbit", (0, 0, CRYSTAL_Z)))

    _dais(main, glyphs)
    for i, (ox, oy, top) in enumerate(OBELISKS):
        _obelisk(main, glyphs, ox, oy, top, seed=41 + i * 7)
    _pedestal(main, glyphs)
    _shade_stone(main, seed=37)
    _crystal(crystal)
    _orbit(orbit)
    return model


def build_models():
    return {"ChallengeShrine": build_shrine()}

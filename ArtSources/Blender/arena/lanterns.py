"""Sprint 20.6: arena light props - stone lantern and brazier, night palette.

Run after voxel_boss_builder.py in the same namespace (see tools/lanterns_finalize.py):

    models = ns["build_models"]()          # {"Lantern": VoxelModel, "Brazier": VoxelModel}

Both share one palette (Assets/_VoxelModels/ArenaLights/arena_lights.png) and one material pair.
Warm light only - amber and yellow, never red: red is reserved for danger.
"""

PALETTE = [
    "#3a414c",  # 0 stone dark
    "#535c68",  # 1 stone
    "#6f7985",  # 2 stone light
    "#8e98a2",  # 3 stone highlight
    "#2f5a4c",  # 4 moss
    "#3f7360",  # 5 moss light
    "#23272d",  # 6 iron dark
    "#3a4049",  # 7 iron
    "#59616b",  # 8 iron highlight
    "#ffd88f",  # 9 lantern glass (glow)
    "#fff0c8",  # 10 lantern glass hot (glow)
    "#e8812f",  # 11 ember (glow)
    "#ffb04a",  # 12 flame (glow)
    "#ffe08a",  # 13 flame light (glow)
    "#fff6dc",  # 14 flame core (glow)
    "#2a211c",  # 15 coal
]

STONE_DK, STONE, STONE_LT, STONE_HI, MOSS, MOSS_LT, IRON_DK, IRON, IRON_HI = range(9)
GLASS, GLASS_HI, EMBER, FLAME, FLAME_LT, FLAME_CORE, COAL = range(9, 16)


def _stone_shade(part, seed, moss_from_top=True):
    """Value noise on stone, lighter on top faces, moss creeping down from horizontal ledges."""

    def fn(p, v):
        col, glow = v
        if glow or col not in (STONE_DK, STONE, STONE_LT):
            return None
        x, y, z = p
        n = vnoise(x, y, z, 3.0, seed)
        top = not ((x, y, z + 1) in part.vox)
        c = STONE
        if n < 0.3:
            c = STONE_DK
        elif n > 0.72:
            c = STONE_LT
        if top:
            c = STONE_HI if n > 0.5 else STONE_LT
            if moss_from_top and vnoise(x, y, z, 2.5, seed + 7) > 0.62:
                c = MOSS_LT if n > 0.5 else MOSS
        return (c, False)

    part.paint(fn)


def build_lantern():
    """Stone post lantern, ~2.3 m: plinth, pillar, glowing chamber with windows on four sides, low roof."""
    model = VoxelModel("Lantern", PALETTE)
    p = model.add(Part("Main", (0, 0, 0)))
    p.box(-4, 3, -4, 3, 0, 1, STONE)          # plinth
    p.box(-3, 2, -3, 2, 2, 3, STONE)          # step
    p.box(-2, 1, -2, 1, 4, 11, STONE)         # pillar
    p.box(-3, 2, -3, 2, 12, 12, STONE)        # chamber floor
    # Chamber: glowing core, thin stone corner posts, big windows on every side so the glow reads from above.
    p.box(-3, 2, -3, 2, 13, 18, GLASS, glow=True)
    p.box(-2, 1, -2, 1, 14, 17, GLASS_HI, glow=True)
    for cx in (-3, 2):
        for cy in (-3, 2):
            p.box(cx, cx, cy, cy, 13, 18, STONE)
    # Roof: one voxel of overhang, stepped to a finial; the game camera looks down ~45-55 degrees.
    p.box(-4, 3, -4, 3, 19, 19, STONE_DK)
    p.box(-3, 2, -3, 2, 20, 20, STONE)
    p.box(-1, 0, -1, 0, 21, 22, STONE_LT)
    _stone_shade(p, seed=31)
    return model


def build_brazier():
    """Iron brazier on four legs, ~1.3 m with flames: bowl of embers, amber tongues, hot yellow core."""
    model = VoxelModel("Brazier", PALETTE)
    p = model.add(Part("Main", (0, 0, 0)))
    # Legs with feet.
    for lx in (-5, 4):
        for ly in (-5, 4):
            p.box(lx, lx, ly, ly, 0, 5, IRON_DK)
            p.box(min(lx, lx + (1 if lx < 0 else -1)), max(lx, lx + (1 if lx < 0 else -1)),
                  min(ly, ly + (1 if ly < 0 else -1)), max(ly, ly + (1 if ly < 0 else -1)), 5, 6, IRON)
    # Bowl: shell of an ellipsoid, open top.
    p.ellipsoid((0, 0, 9.5), (6.6, 6.6, 3.8), IRON)
    p.box(-8, 8, -8, 8, 10, 14, IRON, carve=True)
    p.ellipsoid((0, 0, 10.0), (5.6, 5.6, 3.0), IRON, carve=True)

    def rim(pt, v):
        x, y, z = pt
        if z == 9 and not ((x, y, z + 1) in p.vox):
            return (IRON_HI, False)
        if z <= 7:
            return (IRON_DK, False)
        return None

    p.paint(rim)
    # Bed of embers and coal.
    for x in range(-6, 6):
        for y in range(-6, 6):
            if (x + 0.5) ** 2 + (y + 0.5) ** 2 <= 5.4 ** 2:
                n = vnoise(x, y, 0, 2.0, 5)
                p.vox[(x, y, 9)] = (COAL, False) if n < 0.32 else (EMBER, True)
                if n > 0.55:
                    p.vox[(x, y, 10)] = (EMBER, True)
    # Flame tongues: amber outside, yellow inside, hot core in the middle.
    tongues = [((0, 0), 6.5, 2.6), ((-2.5, 1.5), 4.8, 1.6), ((2.5, -1), 5.2, 1.7),
               ((1, 3), 4.0, 1.4), ((-1.5, -3), 4.2, 1.4), ((3.2, 2.4), 3.2, 1.1)]
    for (tx, ty), h, r in tongues:
        p.cone((tx, ty, 10.0), (tx * 0.7, ty * 0.7, 10.0 + h), r, FLAME, glow=True)
    p.cone((0, 0, 10.0), (0, 0, 15.0), 1.7, FLAME_LT, glow=True)
    p.cone((0, 0, 10.0), (0, 0, 13.0), 1.0, FLAME_CORE, glow=True)
    # Lighter tips on every tongue so the fire reads from above.

    def tips(pt, v):
        col, glow = v
        if not glow or col != FLAME:
            return None
        x, y, z = pt
        if (x, y, z + 1) not in p.vox and z >= 12:
            return (FLAME_LT, True)
        return None

    p.paint(tips)
    return model


def build_models():
    return {"Lantern": build_lantern(), "Brazier": build_brazier()}

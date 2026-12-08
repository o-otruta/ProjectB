"""Sprint 21.7: models of the two new element abilities - Rain Cloud (water) and Tar Flask (tar).

Run after voxel_boss_builder.py in the same namespace (see tools/abilities_finalize.py):

    models = ns["build_models"]()          # {"RainCloud": VoxelModel, "TarFlask": VoxelModel}

Each model is one part named "Body" (static prop, no rig) with its own palette:
- RainCloud: voxel 0.1 m, pivot at the centre of the underside (z = 0 is the cloud bottom; Unity lifts it to the
  hover height). Storm blues, light moonlit top, water-blue glow specks on the belly. No lightning.
- TarFlask: voxel 0.045 m (the Poison Flask's scale, see MODEL_VOXEL), pivot at the model centre (it spins in
  flight). Dark amber glass, near-black tar inside, amber glints. Never red: red is reserved for danger.

The builder's VOXEL is a module global: the finalize tool sets ns["VOXEL"] = MODEL_VOXEL[name] before it builds
and exports each model.
"""

MODEL_VOXEL = {"RainCloud": 0.1, "TarFlask": 0.045}

# --- Rain Cloud -------------------------------------------------------------------------------------------------
CLOUD_PALETTE = [
    "#26304a",  # 0 underside dark
    "#323e5c",  # 1 underside
    "#4a5a7c",  # 2 side dark
    "#5d6f92",  # 3 side
    "#7588ad",  # 4 side light
    "#8ea2c6",  # 5 top
    "#a6b7d8",  # 6 top light
    "#b9c9e4",  # 7 top highlight
    "#5aa2ff",  # 8 water glow (glow)
    "#9fcbff",  # 9 water glow light (glow)
]
C_UNDER_DK, C_UNDER, C_SIDE_DK, C_SIDE, C_SIDE_LT, C_TOP, C_TOP_LT, C_TOP_HI, C_GLOW, C_GLOW_LT = range(10)

CLOUD_BELLY = 2  # z of the flat underside; the hanging lumps reach down to z = 0

# (centre, radii) in voxels. Lobed, slightly asymmetric outline; the tall puffs sit left of centre and back.
CLOUD_PUFFS = [
    ((-1.0, 0.5, 5.0), (9.8, 7.2, 6.6)),     # main body
    ((-11.0, 1.0, 4.0), (6.6, 6.2, 5.0)),    # left lobe
    ((10.5, -1.5, 4.5), (7.0, 6.6, 5.6)),    # right lobe
    ((-4.5, 6.5, 6.0), (6.4, 6.0, 6.6)),     # back-left tall puff
    ((5.5, -7.0, 4.0), (5.8, 5.4, 4.6)),     # front-right lobe
    ((6.5, 8.0, 3.5), (5.6, 5.0, 4.2)),      # back-right lobe
    ((-7.0, -6.5, 3.5), (5.2, 4.6, 4.2)),    # front-left lobe
    ((3.0, -0.5, 8.0), (6.0, 5.6, 5.6)),     # crown
    ((14.5, 3.5, 3.0), (3.4, 3.4, 3.0)),     # small far-right puff
    # Small puffs on the dome so the top reads as billows from the game camera.
    ((-6.5, -1.5, 9.0), (3.6, 3.4, 3.0)),
    ((8.5, -4.0, 7.5), (3.4, 3.2, 3.0)),
    ((-12.0, 2.0, 6.8), (3.2, 3.0, 2.8)),
    ((11.0, 1.5, 8.0), (3.4, 3.2, 2.8)),
    ((0.0, -6.0, 7.2), (3.6, 3.0, 3.0)),
    ((2.5, 7.0, 7.6), (3.4, 3.0, 3.0)),
]
CLOUD_LUMPS = [
    ((-6.0, 1.0, 2.2), (4.2, 3.6, 2.4)),
    ((5.0, -2.0, 2.2), (3.6, 3.2, 2.2)),
    ((0.0, 5.0, 2.0), (3.0, 2.6, 1.7)),
    ((10.5, 1.0, 2.0), (2.6, 2.4, 1.6)),
    ((-10.5, -1.0, 2.0), (2.4, 2.2, 1.5)),
]


def build_rain_cloud():
    model = VoxelModel("RainCloud", CLOUD_PALETTE)
    p = model.add(Part("Body", (0, 0, 0)))
    for c, r in CLOUD_PUFFS:
        p.ellipsoid(c, r, C_SIDE)
    p.box(-30, 30, -30, 30, -10, CLOUD_BELLY - 1, carve=True)      # flat underside
    for c, r in CLOUD_LUMPS:
        p.ellipsoid(c, r, C_SIDE)
    p.box(-30, 30, -30, 30, -10, -1, carve=True)

    vox = p.vox
    col_top = {}
    for (x, y, z) in vox:
        col_top[(x, y)] = max(col_top.get((x, y), -99), z)
    z_max = max(col_top.values())

    def shade(pt, v):
        x, y, z = pt
        if not p.exposed(pt):
            return (C_SIDE, False)
        up = (x, y, z + 1) not in vox
        down = (x, y, z - 1) not in vox
        n = vnoise(x, y, z, 5.0, 11)
        t = (z - CLOUD_BELLY) / float(z_max - CLOUD_BELLY) + (n - 0.5) * 0.28
        if up:
            # Crests of puffs catch the moonlight, the creases between puffs stay darker.
            around = [col_top.get((x + i, y + j), CLOUD_BELLY - 2) for i in (-2, 0, 2) for j in (-2, 0, 2)]
            relief = z - sum(around) / len(around)
            t += 0.2 + max(-0.3, min(0.16, relief * 0.1))
        elif down:
            t -= 0.3
        if z < CLOUD_BELLY:
            t -= 0.12
        for limit, c in ((0.12, C_UNDER_DK), (0.27, C_UNDER), (0.42, C_SIDE_DK), (0.56, C_SIDE),
                         (0.70, C_SIDE_LT), (0.84, C_TOP), (0.98, C_TOP_LT)):
            if t < limit:
                return (c, False)
        return (C_TOP_HI, False)

    p.paint(shade)

    # Water-blue specks on the belly (and its lower rim, so a few read from the game camera).
    def glow(pt, v):
        x, y, z = pt
        if z > CLOUD_BELLY or (x, y, z - 1) in vox:
            return None
        h = _hash(x, y, z, 41)
        if h < 0.024:
            return (C_GLOW_LT if h < 0.008 else C_GLOW, True)
        return None

    p.paint(glow)
    return model


# --- Tar Flask --------------------------------------------------------------------------------------------------
FLASK_PALETTE = [
    "#16110c",  # 0 tar dark
    "#2a1f15",  # 1 tar
    "#5a3712",  # 2 glass dark
    "#734819",  # 3 glass
    "#8c591f",  # 4 glass light
    "#b47a30",  # 5 glass highlight
    "#7a6444",  # 6 cork dark
    "#a08a62",  # 7 cork
    "#c2b08a",  # 8 cord
    "#e09a3c",  # 9 amber glint (glow)
    "#ffc56b",  # 10 amber glint hot (glow)
]
F_TAR_DK, F_TAR, F_GLASS_DK, F_GLASS, F_GLASS_LT, F_GLASS_HI, F_CORK_DK, F_CORK, F_CORD, F_GLINT, F_GLINT_HI = range(11)

# Radius of each layer around the centre of voxel (0, 0), bottom to top: 3.2 -> 7 wide, 2.3 -> 5 wide,
# 1.5 -> 3 wide.
FLASK_LAYERS = [
    (2.3, F_GLASS_DK),   # 0 base
    (3.2, F_GLASS_DK),   # 1 belly
    (3.2, F_GLASS),      # 2
    (3.2, F_GLASS),      # 3
    (3.2, F_GLASS),      # 4
    (3.2, F_GLASS_LT),   # 5 belly top, above the tar line
    (2.3, F_GLASS_LT),   # 6 shoulder
    (1.5, F_GLASS),      # 7 neck
    (1.5, F_CORD),       # 8 cord around the neck
    (1.5, F_GLASS_LT),   # 9 lip
    (1.5, F_CORK),       # 10 cork
    (1.5, F_CORK_DK),    # 11 cork top
]
FLASK_TAR_TOP = 4  # the tar fills the belly up to this layer


def build_tar_flask():
    model = VoxelModel("TarFlask", FLASK_PALETTE)
    p = model.add(Part("Body", (0.5, 0.5, len(FLASK_LAYERS) / 2.0)))
    for z, (r, col) in enumerate(FLASK_LAYERS):
        for x in range(-3, 5):
            for y in range(-3, 5):
                if x * x + y * y <= r * r:
                    p.vox[(x, y, z)] = (col, False)

    # Tar seen through the glass: the flat faces of the belly are near-black, the rounded corners stay amber
    # glass, so the flask reads as "dark liquid in an amber bottle" from every side while it spins.
    def tar(pt, v):
        x, y, z = pt
        if not 1 <= z <= FLASK_TAR_TOP:
            return None
        if max(abs(x), abs(y)) == 3 and min(abs(x), abs(y)) <= 1:
            return (F_TAR if (z == FLASK_TAR_TOP or _hash(x, y, z, 5) > 0.7) else F_TAR_DK, False)
        return None

    p.paint(tar)

    def put(x, y, z, col, glow=False):
        p.vox[(x, y, z)] = (col, glow)

    # Tar drip: from the cork down the neck (one voxel proud of it) onto the shoulder, on the front-right.
    put(1, -1, 11, F_TAR_DK)
    put(1, -1, 10, F_TAR_DK)
    put(2, -1, 9, F_TAR)
    put(2, -1, 8, F_TAR_DK)
    put(2, -1, 7, F_TAR_DK)
    put(2, -1, 6, F_TAR_DK)
    put(3, -1, 5, F_TAR_DK)
    # Cork: lighter crown.
    put(0, 0, 11, F_CORK)
    put(-1, 0, 11, F_CORK)
    put(0, 1, 11, F_CORK)
    put(-1, 1, 11, F_CORK)
    # Amber glints so the dark flask reads at night: a hot streak on two opposite corners of the belly and a
    # dimmer one on the other two, so some glint faces the camera at every moment of the spin.
    put(-2, -2, 4, F_GLINT_HI, True)
    put(-2, -2, 3, F_GLINT, True)
    put(2, 2, 4, F_GLINT_HI, True)
    put(2, 2, 3, F_GLINT, True)
    put(-2, 2, 4, F_GLINT, True)
    put(2, -2, 4, F_GLINT, True)
    # Glass highlights (not emissive) on the shoulder.
    put(-2, -1, 6, F_GLASS_HI)
    put(-1, -2, 6, F_GLASS_HI)
    put(2, 1, 6, F_GLASS_HI)
    put(1, 2, 6, F_GLASS_HI)
    return model


def build_models():
    return {"RainCloud": build_rain_cloud(), "TarFlask": build_tar_flask()}

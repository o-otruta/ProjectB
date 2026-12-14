# Starlit Horde logo v2 (after the author's sketch, 14.12.2026): pure-Python voxel model, no bpy.
# STARLIT: night-sky letters with icy rims, lightning and ice; HORDE: stone blocks with lava seams turning to poison.
# Front faces carry an N x N sub-texture; logo_v2_build.py turns the model into a mesh and renders it.
import math, random

N = 4  # sub-quads per voxel edge on textured front faces

# ---------------------------------------------------------------- noise
def h2(ix, iz, seed=0):
    n = (ix * 374761393 + iz * 668265263 + seed * 2246822519) & 0xffffffff
    n = ((n ^ (n >> 13)) * 1274126177) & 0xffffffff
    return ((n ^ (n >> 16)) & 0xffff) / 65535.0

def vnoise(x, z, seed=0):
    ix, iz = math.floor(x), math.floor(z)
    fx, fz = x - ix, z - iz
    u, w = fx * fx * (3 - 2 * fx), fz * fz * (3 - 2 * fz)
    a, b = h2(ix, iz, seed), h2(ix + 1, iz, seed)
    c, d = h2(ix, iz + 1, seed), h2(ix + 1, iz + 1, seed)
    return a + (b - a) * u + (c - a) * w + (a - b - c + d) * u * w

def fbm(x, z, seed=0, octaves=3):
    s, amp, tot = 0.0, 1.0, 0.0
    for o in range(octaves):
        s += vnoise(x, z, seed + o * 17) * amp
        tot += amp; x *= 2.03; z *= 2.03; amp *= 0.5
    return s / tot

def hexrgb(h):
    h = h.lstrip("#")
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16))

def mix(a, b, t):
    t = max(0.0, min(1.0, t))
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))

def scale(c, f):
    return tuple(ch * f for ch in c)

def smooth(e0, e1, x):
    t = max(0.0, min(1.0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)

# ---------------------------------------------------------------- glyphs: set of (x, row), row 0 = top
def rect(s, x0, x1, r0, r1):
    for x in range(x0, x1):
        for r in range(r0, r1):
            s.add((x, r))

def cut(s, W, H, corner, n):
    """Chamfer an outer corner: drop cells with dx + dy < n."""
    for dx in range(n):
        for dy in range(n - dx):
            x = dx if corner[1] == "l" else W - 1 - dx
            r = dy if corner[0] == "t" else H - 1 - dy
            s.discard((x, r))

def g_S(W, H, v, h):
    s = set(); m0 = (H - h) // 2; m1 = m0 + h
    rect(s, 0, W, 0, h); rect(s, 0, v, 0, m1); rect(s, 0, W, m0, m1); rect(s, W - v, W, m0, H); rect(s, 0, W, H - h, H)
    rect(s, W - v, W, h, h + 1)              # top terminal
    rect(s, 0, v, H - h - 1, H - h)          # bottom terminal
    cut(s, W, H, "tl", 3); cut(s, W, H, "br", 3); cut(s, W, H, "tr", 1); cut(s, W, H, "bl", 1)
    s.discard((0, m1 - 1)); s.discard((W - 1, m0))
    s.add((v, h)); s.add((W - v - 1, H - h - 1))   # round the counters
    return s

def g_T(W, H, v, h):
    s = set(); rect(s, 0, W, 0, h); x = (W - v) // 2; rect(s, x, x + v, 0, H)
    cut(s, W, H, "tl", 1); cut(s, W, H, "tr", 1)
    return s

def g_A(W, H, v, h):
    s = set(); rect(s, 0, v, 0, H); rect(s, W - v, W, 0, H); rect(s, 0, W, 0, h)
    c0 = (H * 55) // 100; rect(s, 0, W, c0, c0 + h)
    cut(s, W, H, "tl", 5); cut(s, W, H, "tr", 5)
    return s

def g_R(W, H, v, h):
    s = set(); m0 = (H - h) // 2; m1 = m0 + h; bx = W - v - 1  # bowl right side starts at bx
    rect(s, 0, v, 0, H); rect(s, 0, W - 1, 0, h); rect(s, bx, W - 1, 0, m1); rect(s, 0, W - 1, m0, m1)
    rect(s, bx + 1, W, m1, H); rect(s, bx, bx + v, m1, m1 + 1)   # leg steps out under the bowl
    for c in ((W - 2, 0), (W - 3, 0), (W - 2, 1), (W - 2, m1 - 1)): s.discard(c)
    cut(s, W, H, "tl", 1); cut(s, W, H, "bl", 1)
    return s

def g_L(W, H, v, h):
    s = set(); rect(s, 0, v, 0, H); rect(s, 0, W, H - h, H)
    cut(s, W, H, "tl", 1); cut(s, W, H, "bl", 1)
    return s

def g_I(W, H, v, h):
    s = set(); rect(s, 0, W, 0, H); return s

def g_H(W, H, v, h):
    s = set(); rect(s, 0, v, 0, H); rect(s, W - v, W, 0, H); m = (H - h) // 2; rect(s, 0, W, m, m + h)
    for c in ("tl", "tr", "bl", "br"): cut(s, W, H, c, 1)
    s.discard((v - 1, 0)); s.discard((W - v, 0)); s.discard((v - 1, H - 1)); s.discard((W - v, H - 1))
    return s

def g_O(W, H, v, h):
    s = set(); rect(s, 0, v, 0, H); rect(s, W - v, W, 0, H); rect(s, 0, W, 0, h); rect(s, 0, W, H - h, H)
    for c in ("tl", "tr", "bl", "br"): cut(s, W, H, c, 4)
    for c in ((v, h), (W - v - 1, h), (v, H - h - 1), (W - v - 1, H - h - 1)): s.add(c)
    return s

def g_D(W, H, v, h):
    s = set(); rect(s, 0, v, 0, H); rect(s, W - v, W, 0, H); rect(s, 0, W, 0, h); rect(s, 0, W, H - h, H)
    cut(s, W, H, "tr", 5); cut(s, W, H, "br", 5); cut(s, W, H, "tl", 1); cut(s, W, H, "bl", 1)
    for c in ((W - v - 1, h), (W - v - 1, H - h - 1)): s.add(c)
    return s

def g_E(W, H, v, h):
    s = set(); m0 = (H - h) // 2
    rect(s, 0, v, 0, H); rect(s, 0, W, 0, h); rect(s, 0, W - 2, m0, m0 + h); rect(s, 0, W, H - h, H)
    cut(s, W, H, "tl", 1); cut(s, W, H, "bl", 1)
    return s

GLYPH = dict(S=g_S, T=g_T, A=g_A, R=g_R, L=g_L, I=g_I, H=g_H, O=g_O, D=g_D, E=g_E)

# ---------------------------------------------------------------- layout
TOP = dict(text="STARLIT", H=15, v=4, h=3, widths=[12, 12, 13, 13, 10, 4, 12], gap=2, depth=5)
BOT = dict(text="HORDE", H=18, v=5, h=4, widths=[15, 15, 15, 15, 13], gap=3, depth=6)
LINE_GAP = 3

def word_width(w):
    return sum(w["widths"]) + w["gap"] * (len(w["widths"]) - 1)

# ---------------------------------------------------------------- palette
SKY_LO = hexrgb("#22288a"); SKY_HI = hexrgb("#4f6cf2"); NEB = hexrgb("#8c48e6"); BAND = hexrgb("#8fb6ff")
RIM_HI = hexrgb("#e4f8ff"); RIM = hexrgb("#9ad9ff"); RIM_LO = hexrgb("#5aa6e6"); SKY_SIDE = hexrgb("#33408f")
STAR_W = hexrgb("#fff6d8"); STAR_B = hexrgb("#d6e6ff"); SPARK = hexrgb("#fff1b0")
STONES = [hexrgb(c) for c in ("#6a5241", "#765c48", "#5e4838", "#7f6550", "#67503e")]
SEAM = hexrgb("#45342a"); STONE_SIDE = hexrgb("#3a2a20"); STONE_HI = hexrgb("#b39472"); STONE_LO = hexrgb("#2a1e17")
LAVA_C = hexrgb("#ffd36a"); LAVA = hexrgb("#ff7a1e"); LAVA_E = hexrgb("#c2410f")
POIS_C = hexrgb("#d4ff7a"); POIS = hexrgb("#6ee83a"); POIS_E = hexrgb("#2f9a2a"); MOSS = hexrgb("#4d5a33")
ICE_HI = hexrgb("#f2fdff"); ICE = hexrgb("#a6e9ff"); ICE_D = hexrgb("#5bb5ec")
BOLT_C = hexrgb("#fff8c8"); BOLT = hexrgb("#ffe066")
FIRE_O = hexrgb("#ff5a14"); FIRE_M = hexrgb("#ff9a2a"); FIRE_Y = hexrgb("#ffe38a")
WATER = hexrgb("#4aa0ff"); WATER_HI = hexrgb("#bfe4ff")
PURPLE = hexrgb("#d9b8ff"); CYAN = hexrgb("#b8f4ff")

# ---------------------------------------------------------------- model
class Model:
    def __init__(self):
        self.v = {}        # (x, y, z) -> mat ("sky", "stone", or a decoration colour key)
        self.flat = {}     # decoration mat -> (rgb, glow)
        self.glyph = {}    # (x, z) -> (word, letter index) for letter cells
        self.block = {}    # (x, z) -> stone block id
        self.block_col = {}
        self.lava_pairs = {}   # frozenset(block ids) -> "lava" / "pois"
        self.letter_kind = {}  # HORDE letter index -> mix of lava / poison (0 = lava, 1 = poison)
        self.top_bounds = None
        self.sparkles = {}  # (sub x, sub z) -> (rgb, glow) big stars painted on STARLIT faces

    def put(self, x, y, z, mat):
        self.v[(x, y, z)] = mat

    def deco(self, key, rgb, glow):
        self.flat[key] = (rgb, glow)
        return key

def build():
    m = Model()
    wt, wb = word_width(TOP), word_width(BOT)
    W = max(wt, wb)
    # HORDE: z 0 .. H-1, STARLIT above
    layout = ((BOT, (W - wb) // 2, 0, "HORDE"), (TOP, (W - wt) // 2, BOT["H"] + LINE_GAP, "STARLIT"))
    for w, x0, zbase, name in layout:
        x = x0
        for i, ch in enumerate(w["text"]):
            Wl = w["widths"][i]
            for (gx, r) in GLYPH[ch](Wl, w["H"], w["v"], w["h"]):
                z = zbase + w["H"] - 1 - r
                m.glyph[(x + gx, z)] = (name, i)
                for y in range(w["depth"]):
                    m.put(x + gx, y, z, "sky" if name == "STARLIT" else "stone")
            x += Wl + w["gap"]
        if name == "STARLIT":
            m.top_bounds = (x0, x0 + wt, zbase, zbase + w["H"])
        else:
            m.bot_bounds = (x0, x0 + wb, zbase, zbase + w["H"])
    m.width = W
    stone_blocks(m)
    decorate(m)
    return m

# ---------------------------------------------------------------- HORDE stone blocks
def stone_blocks(m):
    rng = random.Random(7)
    cells = sorted((c for c, (w, i) in m.glyph.items() if w == "HORDE"), key=lambda c: (-c[1], c[0]))
    bid = 0
    for (x, z) in cells:
        if (x, z) in m.block: continue
        bw, bh = rng.choice((3, 4, 4, 5)), rng.choice((2, 3, 3, 4))
        li = m.glyph[(x, z)][1]
        for dx in range(bw):
            for dz in range(bh):
                c = (x + dx, z - dz)
                if c in m.glyph and m.glyph[c] == ("HORDE", li) and c not in m.block:
                    m.block[c] = bid
        m.block_col[bid] = rng.choice(STONES)
        bid += 1
    # Letter element: H, O, R lava; D lava fading to poison; E poison.
    kinds = {0: 0.0, 1: 0.0, 2: 0.1, 3: 0.6, 4: 1.0}
    m.letter_kind = kinds
    for (x, z), b in m.block.items():
        for (nx, nz) in ((x + 1, z), (x, z + 1)):
            nb = m.block.get((nx, nz))
            if nb is None or nb == b: continue
            key = frozenset((b, nb))
            if key in m.lava_pairs: continue
            li = m.glyph[(x, z)][1]
            p = h2(b * 31 + nb, b ^ nb, 99)
            if p < 0.42:
                k = kinds[li]
                # D mixes by height: lava below, poison above
                if li == 3: k = 1.0 if z > 8 else 0.0
                m.lava_pairs[key] = "pois" if k >= 0.5 else "lava"

# ---------------------------------------------------------------- decorations
def stamp(m, rows, x, ztop, cmap, y0, y1):
    for j, row in enumerate(rows):
        for i, c in enumerate(row):
            if c in cmap:
                for y in range(y0, y1):
                    m.put(x + i, y, ztop - j, cmap[c])

def top_of(m, x, zlo, zhi):
    for z in range(zhi, zlo - 1, -1):
        if (x, 0, z) in m.v: return z
    return None

def bottom_of(m, x, zlo, zhi):
    for z in range(zlo, zhi + 1):
        if (x, 0, z) in m.v: return z
    return None

def decorate(m):
    D = m.deco
    D("bolt", BOLT, 1.0); D("boltC", BOLT_C, 1.0)
    D("ice", ICE, 0.35); D("iceHi", ICE_HI, 0.45); D("iceD", ICE_D, 0.25)
    D("fireO", FIRE_O, 1.0); D("fireM", FIRE_M, 1.0); D("fireY", FIRE_Y, 1.0); D("ember", FIRE_M, 0.9)
    D("pois", POIS, 0.85); D("poisC", POIS_C, 1.0); D("poisE", POIS_E, 0.5)
    D("water", WATER, 0.35); D("waterHi", WATER_HI, 0.5)
    D("spark", SPARK, 1.0); D("sparkP", PURPLE, 0.9); D("sparkC", CYAN, 0.9)
    tx0, tx1, tz0, tz1 = m.top_bounds
    bx0, bx1, bz0, bz1 = m.bot_bounds
    top = tz1 - 1
    xs = []  # letter starts of STARLIT
    x = tx0
    for wl in TOP["widths"]:
        xs.append(x); x += wl + TOP["gap"]
    hx = []
    x = bx0
    for wl in BOT["widths"]:
        hx.append(x); x += wl + BOT["gap"]

    # Lightning: a bolt falls onto the A, a second one onto the I; both stay above the letters.
    # Lightning: two iconic bolts strike the A and the I; a thin arc crackles off each tip.
    ZAP = ["....WWW",
           "...WYY.",
           "..WYY..",
           ".WYYYYY",
           "WYYYYW.",
           "...YY..",
           "..YY...",
           ".YY....",
           "Y......"]
    ZMAP = {"W": "boltC", "Y": "bolt"}
    stamp(m, ZAP, xs[2] + 2, top + 11, ZMAP, -1, 1)
    stamp(m, ZAP, xs[5] - 1, top + 11, ZMAP, -1, 1)
    for (sx, sz) in ((xs[2] + 1, top + 2), (xs[2] + 3, top + 1), (xs[5] - 2, top + 2), (xs[5], top + 1)):
        m.put(sx, -1, sz, "boltC")

    # Ice crystals on the last T; icicles under the L bar; frost caps on R, L and I.
    T = xs[6]
    CRYS = [(T + 8, 7, 1), (T + 10, 5, 1), (T + 6, 4, -1), (T + 11, 3, 1)]
    for (cx, hgt, lean) in CRYS:
        for k in range(hgt):
            x = cx + (k // 3) * lean
            key = "iceHi" if k >= hgt - 1 else ("ice" if k % 2 == 0 else "iceD")
            for y in range(0, 2):
                m.put(x, y, top + 1 + k, key)
                if k < hgt - 2: m.put(x + 1, y, top + 1 + k, "iceD" if y == 1 else "ice")
    for x in range(xs[5], xs[5] + TOP["widths"][5]):
        zt = top_of(m, x, tz0, tz1)
        if zt is not None:
            for y in range(-1, 2):
                m.put(x, y, zt + 1, "iceHi" if y == -1 else "ice")
    L = xs[4]
    # A splash of water off the end of the L bar.
    stamp(m, ["..w.", "w..w", ".ww."], L + TOP["widths"][4], tz0 + 3, {"w": "water"}, -1, 1)
    m.put(L + TOP["widths"][4] + 1, -1, tz0 + 3, "waterHi")

    # Fire on the H: flames climb its left stem and lick over the top.
    FLAME = ["...y....",
             "...y..o.",
             "..oy....",
             ".o.yyo..",
             "..oyYyo.",
             ".ooyYyoo",
             ".oyYYYyo",
             "ooyYYYyo"]
    FMAP = {"o": "fireO", "y": "fireM", "Y": "fireY"}
    stamp(m, FLAME, hx[0] - 2, bz1 + 6, FMAP, -1, 1)
    FL2 = ["..y..", ".oy.o", ".oYy.", "oyYyo"]
    stamp(m, FL2, hx[0] - 4, bz1 - 6, FMAP, -1, 1)
    for (ex, ez) in ((hx[0] + 9, bz1 + 3), (hx[1] + 3, bz1 + 2), (hx[1] + 9, bz1 + 4), (hx[0] - 5, bz1 + 1), (hx[2] + 5, bz1 + 2)):
        m.put(ex, -1, ez, "ember")

    # Poison: slime over the top of the E, drips under D and E, bubbles rising.
    E = hx[4]
    for i, n in enumerate([2, 3, 2, 2, 4, 2, 2, 3, 2, 2, 3, 2, 2]):
        x = E + i
        zt = top_of(m, x, bz0, bz1)
        if zt is None: continue
        for k in range(n):
            if (x, 0, zt - k) not in m.v: break
            m.put(x, -1, zt - k, "poisC" if k == 0 else "pois")
        m.put(x, 0, zt + 1, "pois")
    for (dx, ln) in ((hx[3] + 6, 2), (hx[3] + 11, 3), (E + 2, 3), (E + 7, 4), (E + 11, 2)):
        zb = bottom_of(m, dx, bz0, bz1)
        if zb is None: continue
        for k in range(ln):
            m.put(dx, -1, zb - 1 - k, "poisC" if k == ln - 1 else "pois")
    for (px, pz) in ((E + 14, bz1 - 2), (E + 15, bz1 + 1), (E + 13, bz1 + 3), (hx[3] + 14, bz1 + 2)):
        m.put(px, -1, pz, "pois")

    # Sparkles in the night above and around STARLIT.
    PLUS_B = [".#.", "#o#", ".#."]
    PLUS_L = ["..#..", "..#..", "##o##", "..#..", "..#.."]
    for (cx, cz, rows, key) in ((tx0 - 4, top - 2, PLUS_L, "spark"), (tx0 + 14, top + 5, PLUS_B, "sparkP"),
                                (xs[3] + 4, top + 7, PLUS_L, "sparkP"), (tx1 + 2, top - 6, PLUS_B, "sparkC"),
                                (xs[4] + 2, top + 6, PLUS_B, "spark"),
                                (tx1 + 4, top + 4, PLUS_B, "sparkP")):
        stamp(m, rows, cx - len(rows[0]) // 2, cz + len(rows) // 2, {"#": key, "o": "boltC"}, -1, 0)

    # Big painted stars on the STARLIT faces (sub-quad coordinates).
    for (lx, lz) in ((xs[0] + 6, top - 1), (xs[1] + 2, top - 1), (xs[2] + 6, top - 9), (xs[3] + 1, top - 11),
                     (xs[6] + 6, top - 9), (xs[4] + 1, top - 5)):
        if (lx, lz) not in m.glyph: continue
        cx, cz = lx * N + N // 2, lz * N + N // 2
        for d in range(-3, 4):
            a = 1.0 - abs(d) / 4.0
            for (sx, sz) in ((cx + d, cz), (cx, cz + d)):
                m.sparkles[(sx, sz)] = (mix(SPARK, (255, 255, 255), a), 0.6 + 0.4 * a)

def lightning(m, x0, z0, x1, z1, seed, branch):
    """A thin jagged arc from (x0, z0) down to (x1, z1): diagonal runs with sudden sideways jogs."""
    rng = random.Random(seed)
    x, path = x0, []
    steps = z0 - z1
    for k in range(steps + 1):
        z = z0 - k
        path.append((x, z))
        if k == steps: break
        want = (x1 - x) / max(1, steps - k)
        dx = int(round(want + rng.choice((-1, 0, 0, 1))))
        if rng.random() < 0.18: dx += rng.choice((-2, 2))
        for j in range(1, abs(dx)):
            path.append((x + j * (1 if dx > 0 else -1), z))
        x += dx
    for (px, pz) in path:
        m.put(px, -1, pz, "boltC")
    if branch:
        bx, bz = path[len(path) // 3]
        d = 1 if rng.random() < 0.5 else -1
        for k in range(1, 5):
            bx += d * rng.choice((1, 1, 2)); m.put(bx, -1, bz - k, "bolt")
    ex, ez = path[-1]
    for (dx, dz) in ((-1, 0), (1, 0), (-2, 1), (2, 1)):
        m.put(ex + dx, -1, ez + dz, "bolt")

# ---------------------------------------------------------------- textures
def is_edge(m, x, z, dx, dz):
    return (x + dx, z + dz) not in m.glyph

def sky_front(m, x, z, sx, sz):
    tx0, tx1, tz0, tz1 = m.top_bounds
    fx, fz = x + (sx + 0.5) / N, z + (sz + 0.5) / N
    # Icy rim: one voxel along the outline, lit from the top-left.
    up, dn, lf, rt = is_edge(m, x, z, 0, 1), is_edge(m, x, z, 0, -1), is_edge(m, x, z, -1, 0), is_edge(m, x, z, 1, 0)
    if up or dn or lf or rt:
        c = RIM
        if up or lf: c = RIM_HI if (up and sz == N - 1) or (lf and sx == 0) else mix(RIM, RIM_HI, 0.5)
        if dn or rt: c = RIM_LO if (dn and sz == 0) or (rt and sx == N - 1) else RIM
        return c, 0.12
    t = (fz - tz0) / (tz1 - tz0)
    n = fbm(fx * 0.22, fz * 0.22, 3)
    c = mix(SKY_LO, SKY_HI, t * 0.65 + n * 0.45 - 0.1)
    neb = fbm(fx * 0.14 + 5, fz * 0.14, 11)
    c = mix(c, NEB, smooth(0.5, 0.75, neb) * 0.55)
    band = math.exp(-(((fx - tx0) * 0.32 - (fz - tz0) * 1.1 - 4.0) / 3.2) ** 2)
    c = mix(c, BAND, band * 0.32 * (0.5 + fbm(fx * 0.5, fz * 0.5, 21)))
    gx, gz = x * N + sx, z * N + sz
    if (gx, gz) in m.sparkles:
        return m.sparkles[(gx, gz)]
    r = h2(gx, gz, 5)
    if r < 0.022 + band * 0.03:
        b = h2(gx, gz, 6)
        return mix(STAR_B, STAR_W, b), 0.35 + 0.5 * b
    return c, 0.0

def stone_front(m, x, z, sx, sz):
    b = m.block.get((x, z))
    base = m.block_col.get(b, STONES[0])
    li = m.glyph[(x, z)][1]
    gx, gz = x * N + sx, z * N + sz
    # Seams between blocks: dark, or lava / poison.
    seam = None
    for (dx, dz, cond) in ((1, 0, sx == N - 1), (-1, 0, sx == 0), (0, 1, sz == N - 1), (0, -1, sz == 0)):
        if not cond: continue
        nb = m.block.get((x + dx, z + dz))
        if nb is None or nb == b: continue
        seam = m.lava_pairs.get(frozenset((b, nb)), "dark")
        break
    near = None
    if seam is None:
        for (dx, dz, cond) in ((1, 0, sx == N - 2), (-1, 0, sx == 1), (0, 1, sz == N - 2), (0, -1, sz == 1)):
            if not cond: continue
            nb = m.block.get((x + dx, z + dz))
            if nb is None or nb == b: continue
            k = m.lava_pairs.get(frozenset((b, nb)))
            if k: near = k
            break
    if seam == "dark": return SEAM, 0.0
    if seam == "lava": return (LAVA_C if h2(gx, gz, 8) < 0.55 else LAVA), 1.0
    if seam == "pois": return (POIS_C if h2(gx, gz, 8) < 0.55 else POIS), 1.0
    c = base
    # Mossy, poison-stained stone on D and E.
    k = m.letter_kind.get(li, 0.0)
    if li == 3: k = 0.75 if z > 8 else 0.15
    c = mix(c, MOSS, k * 0.55 * smooth(0.35, 0.7, fbm(gx * 0.12, gz * 0.12, 31)))
    c = scale(c, 0.9 + 0.2 * h2(gx // 2, gz // 2, 12))
    if (is_edge(m, x, z, 0, 1) and sz == N - 1) or (is_edge(m, x, z, -1, 0) and sx == 0): return STONE_HI, 0.0
    if (is_edge(m, x, z, 0, -1) and sz == 0) or (is_edge(m, x, z, 1, 0) and sx == N - 1): return STONE_LO, 0.0
    if (is_edge(m, x, z, 0, 1) and sz == N - 2) or (is_edge(m, x, z, -1, 0) and sx == 1): c = mix(c, STONE_HI, 0.35)
    if near == "lava": return mix(c, LAVA_E, 0.55), 0.45
    if near == "pois": return mix(c, POIS_E, 0.55), 0.4
    return c, 0.0

def front(m, x, y, z, mat):
    """N*N (rgb, glow) for a textured front face, or None for a flat colour."""
    if y != 0 or (x, z) not in m.glyph: return None
    out = []
    for sz in range(N):
        for sx in range(N):
            out.append((sky_front if mat == "sky" else stone_front)(m, x, z, sx, sz))
    return out

def base_colour(m, mat):
    if mat == "sky": return SKY_SIDE, 0.0
    if mat == "stone": return STONE_SIDE, 0.0
    return m.flat[mat]

def ascii_preview(m):
    xs = [x for (x, z) in m.glyph]; zs = [z for (x, z) in m.glyph]
    lines = []
    for z in range(max(zs), min(zs) - 1, -1):
        lines.append("".join("#" if (x, z) in m.glyph else "." for x in range(min(xs), max(xs) + 1)))
    return "\n".join(lines)

if __name__ == "__main__":
    mm = build()
    print(ascii_preview(mm))
    print("voxels", len(mm.v), "width", mm.width)

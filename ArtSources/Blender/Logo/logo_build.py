# Starlit Horde voxel logo concepts. Run: blender --background --factory-startup --python logo_build.py -- <out_blend> <pass_dir> [variants]
import bpy, sys, math, random
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT_BLEND = argv[0] if len(argv) > 0 else None
PASS_DIR = argv[1] if len(argv) > 1 else None
ONLY = argv[2].split(",") if len(argv) > 2 else None
RES_X = 2048
DEPTH = 4

# ---------------------------------------------------------------- palette (sRGB 0-255, glow 0-1)
PAL = {
    "gold":   ((255, 203, 50), 0.0),   # UiTheme.gold
    "goldHi": ((255, 232, 130), 0.0),
    "goldLo": ((232, 160, 28), 0.0),
    "pale":   ((255, 244, 205), 0.55),  # starlight
    "paleG":  ((255, 226, 120), 0.0),
    "fireO":  ((255, 98, 24), 1.0),
    "fireM":  ((255, 150, 36), 1.0),    # ~ElementConfig.fireColor, pushed away from gold
    "fireY":  ((255, 238, 150), 1.0),
    "ember":  ((255, 128, 30), 0.6),
    "frost":  ((140, 232, 255), 0.35),  # ElementConfig.frostColor
    "frostD": ((84, 176, 232), 0.2),
    "white":  ((238, 250, 255), 0.45),
    "bolt":   ((184, 199, 255), 1.0),   # ElementConfig.lightningColor
    "boltW":  ((245, 248, 255), 1.0),
    "water":  ((61, 143, 250), 0.3),    # ElementConfig.waterColor
    "waterHi":((150, 205, 255), 0.4),
    "pois":   ((140, 224, 56), 0.8),    # ElementConfig.poisonColor
    "poisHi": ((208, 255, 120), 0.9),
    "poisD":  ((84, 160, 34), 0.5),
    "tar":    ((62, 42, 30), 0.0),
    "tarHi":  ((140, 89, 31), 0.0),     # ElementConfig.tarColor
    "tarGl":  ((244, 222, 180), 0.0),
    "ind":    ((50, 48, 112), 0.0),     # UiTheme.surface / surfaceRaised
    "indHi":  ((104, 98, 196), 0.0),
    "indLo":  ((36, 34, 84), 0.0),
}

# ---------------------------------------------------------------- glyphs (set of (x,row), row 0 = top)
def rect(s, x0, x1, r0, r1):
    for x in range(x0, x1):
        for r in range(r0, r1):
            s.add((x, r))

def g_H(W, H, t, b):
    s = set(); rect(s, 0, t, 0, H); rect(s, W - t, W, 0, H); m = (H - b) // 2; rect(s, 0, W, m, m + b); return s
def g_O(W, H, t, b):
    s = set(); rect(s, 0, t, 0, H); rect(s, W - t, W, 0, H); rect(s, 0, W, 0, b); rect(s, 0, W, H - b, H)
    for c in ((0, 0), (W - 1, 0), (0, H - 1), (W - 1, H - 1)): s.discard(c)
    return s
def g_D(W, H, t, b):
    s = set(); rect(s, 0, t, 0, H); rect(s, W - t, W, 0, H); rect(s, 0, W, 0, b); rect(s, 0, W, H - b, H)
    for c in ((W - 1, 0), (W - 1, H - 1)): s.discard(c)
    return s
def g_E(W, H, t, b):
    s = set(); rect(s, 0, t, 0, H); rect(s, 0, W, 0, b); rect(s, 0, W, H - b, H); m = (H - b) // 2; rect(s, 0, W - 2, m, m + b); return s
def g_L(W, H, t, b):
    s = set(); rect(s, 0, t, 0, H); rect(s, 0, W, H - b, H); return s
def g_I(W, H, t, b):
    s = set(); rect(s, 1, 1 + t, 0, H); rect(s, 0, t + 2, 0, b); rect(s, 0, t + 2, H - b, H); return s
def g_T(W, H, t, b):
    s = set(); rect(s, 0, W, 0, b); x = (W - t) // 2; rect(s, x, x + t, 0, H); return s
def g_S(W, H, t, b):
    s = set(); m = (H + b) // 2 - 1  # last row of the mid bar
    rect(s, 0, W, 0, b); rect(s, 0, t, 0, m); rect(s, 0, W, m - b + 1, m + 1); rect(s, W - t, W, m, H); rect(s, 0, W, H - b, H)
    for c in ((0, 0), (W - 1, H - 1), (W - 1, m - b + 1), (0, m)): s.discard(c)
    return s
def g_R(W, H, t, b):
    s = set(); m = (H + b) // 2 - 1
    rect(s, 0, t, 0, H); rect(s, 0, W, 0, b); rect(s, 0, W, m - b + 1, m + 1); rect(s, W - t, W, 0, m + 1)
    s.discard((W - 1, 0)); s.discard((W - 1, m))
    n = H - m - 1
    for i in range(n):
        x = W - t - 2 + (i * 3) // n
        rect(s, x, x + t, m + 1 + i, m + 2 + i)
    return s
def g_A(W, H, t, b):
    s = set()
    xl = [4, 4, 3, 3, 2, 2, 2, 1, 1, 1, 0, 0]
    for r in range(H):
        rect(s, xl[r], xl[r] + t, r, r + 1); rect(s, W - xl[r] - t, W - xl[r], r, r + 1)
    rect(s, 4, W - 4, 0, 2); rect(s, 2, W - 2, 8, 10)
    return s
GLYPH = dict(H=g_H, O=g_O, D=g_D, E=g_E, L=g_L, I=g_I, T=g_T, S=g_S, R=g_R, A=g_A)

class Vox:
    def __init__(self):
        self.v = {}      # (x,y,z) -> palette key
        self.letters = {}  # name -> (x0, x1, z0, z1)
    def put(self, x, z, key, y0=0, y1=DEPTH):
        for y in range(y0, y1):
            self.v[(x, y, z)] = key
    def has(self, x, z, y=0):
        return (x, y, z) in self.v
    def word(self, text, x, zbase, H, t, b, widths, gap, key="gold", tag=""):
        for i, ch in enumerate(text):
            W = widths[i]
            for (gx, r) in GLYPH[ch](W, H, t, b):
                self.put(x + gx, zbase + H - 1 - r, key)
            self.letters[f"{tag}{ch}{i}"] = (x, x + W, zbase, zbase + H)
            x += W + gap
    def stamp(self, rows, x, ztop, cmap, y0=0, y1=DEPTH):
        for j, row in enumerate(rows):
            for i, c in enumerate(row):
                if c in cmap:
                    self.put(x + i, ztop - j, cmap[c], y0, y1)
    def top(self, x, zlo, zhi):
        for z in range(zhi, zlo - 1, -1):
            if self.has(x, z): return z
        return None
    def bottom(self, x, zlo, zhi):
        for z in range(zlo, zhi + 1):
            if self.has(x, z): return z
        return None
    def pour(self, x0, lens, zlo, zhi, body, hi=None, tip=None, hang=True, proud=1):
        """Coat letter columns from the top down; lens[i] cells per column. Coat stands 'proud' voxels in front."""
        for i, n in enumerate(lens):
            x = x0 + i
            if n <= 0: continue
            zt = self.top(x, zlo, zhi)
            if zt is None: continue
            for k in range(n):
                z = zt - k
                on = self.has(x, z)
                if not on and not hang: break
                key = body
                if hi and k == 0: key = hi
                if tip and k == n - 1 and n > 1: key = tip
                self.put(x, z, key, -proud, DEPTH)
    def rise(self, x0, lens, zlo, zhi, body, hi=None, proud=1):
        """Coat letter columns from the bottom up (dipped in something)."""
        for i, n in enumerate(lens):
            x = x0 + i
            if n <= 0: continue
            zb = self.bottom(x, zlo, zhi)
            if zb is None: continue
            for k in range(n):
                z = zb + k
                if not self.has(x, z): continue
                self.put(x, z, hi if (hi and k == n - 1) else body, -proud, DEPTH)
    def grad(self, zlo, zhi, steps):
        """Recolour gold cells by row: steps = [(z, key), ...]."""
        for (x, y, z), k in list(self.v.items()):
            if k == "gold":
                for zz, key in steps:
                    if z == zz: self.v[(x, y, z)] = key

# ---------------------------------------------------------------- shared layout
TOP_Z, TOP_H = 18, 12     # STARLIT rows 18..29
BOT_Z, BOT_H = 0, 15      # HORDE rows 0..14
SW = [10, 11, 12, 10, 8, 5, 11]
def words(v):
    v.word("STARLIT", 0, TOP_Z, TOP_H, 3, 2, SW, 2, tag="s")
    v.word("HORDE", 1, BOT_Z, BOT_H, 4, 3, [13] * 5, 3, tag="h")
# STARLIT x: S 0-9, T 12-22, A 25-36, R 39-48, L 51-58, I 61-65, T 68-78 ; HORDE x: H 1-13, O 17-29, R 33-45, D 49-61, E 65-77

FLAME = ["....y....",
         "....y..o.",
         "...oy....",
         ".o.yyo...",
         "..oyyyo.o",
         ".ooyYyoo.",
         ".oyyYYyo.",
         "ooyYYYyoo"]
FLAME_S = ["..y...",
           "..yo..",
           ".oyy.o",
           ".oyYo.",
           "ooYYyo"]
FMAP = {"o": "fireO", "y": "fireM", "Y": "fireY"}
STAR_B = ["...#...", "...#...", "..#o#..", "##ooo##", "..#o#..", "...#...", "...#..."]
STAR_M = ["..#..", "..#..", "##o##", "..#..", "..#.."]
STAR_S = [".#.", "#o#", ".#."]
SMAP = {"#": "pale", "o": "boltW"}
BOLT = ["......bbb",
        ".....bbb.",
        "....bWb..",
        "...bWbbbb",
        "..bbbbWb.",
        ".....bWb.",
        "....bWb..",
        "...bWb...",
        "...bb....",
        "..bb.....",
        "..b......"]
BMAP = {"b": "bolt", "W": "boltW"}
def star(v, rows, cx, cz):
    v.stamp(rows, cx - len(rows[0]) // 2, cz + len(rows) // 2, SMAP, 1, 3)

def frost_T(v, x0=68):
    v.pour(x0, [2, 4, 2, 2, 3, 2, 2, 5, 2, 3, 2], TOP_Z, 29, "frost", "white", "white")
    v.stamp(["..w..", "..w..", ".wfw.", ".wfw.", "wfffw"], x0 + 6, 35, {"w": "white", "f": "frost"})
    v.stamp(["w.", "w.", "fw"], x0 + 2, 32, {"w": "white", "f": "frost"})

def variant_A(v):  # all six elements, small doses
    words(v)
    v.stamp(FLAME, 0, 37, FMAP)                                   # fire on S
    v.pour(0, [1, 2, 2, 2, 2, 2, 2, 2, 2, 1], TOP_Z, 29, "ember", "fireO", hang=False, proud=0)
    frost_T(v)                                                    # ice on the last T
    v.stamp(BOLT, 37, 40, BMAP, 1, 3)                             # lightning hits R
    v.pour(39, [0, 0, 1, 1, 1, 1, 0, 0], TOP_Z, 29, "boltW", hang=False, proud=0)
    v.pour(68, [2, 3, 5, 3, 3, 7, 3, 3, 5, 3], BOT_Z, 14, "tar", "tarHi", hang=True)   # tar over the corner of E
    v.put(69, 14, "tarHi", -1, 0); v.put(70, 14, "tarGl", -1, 0); v.put(75, 13, "tarHi", -1, 0)
    v.rise(1, [2, 3, 2, 2], BOT_Z, 14, "pois", "poisHi")           # poison under H
    v.stamp(["pPp.", ".p..", ".p..", "....", ".p.."], 1, -1, {"p": "pois", "P": "poisD"})
    v.rise(10, [2, 2, 3, 2], BOT_Z, 14, "pois", "poisHi")
    v.stamp(["pp", "p."], 11, -1, {"p": "pois"})
    v.rise(33, [2, 3, 2, 2, 0, 0, 0, 0, 0, 2, 2, 3, 2], BOT_Z, 14, "water", "waterHi")  # water at R
    v.stamp(["..w....", ".......", "w.....w", "ww.wwww"], 37, 3, {"w": "water"}, 0, 2)
    v.stamp(["wwwwwwwwwwwwwww"], 32, -1, {"w": "water"}, -1, DEPTH)
    v.put(31, -1, "waterHi", -1, DEPTH); v.put(47, -1, "waterHi", -1, DEPTH)
    star(v, STAR_M, 28, 35); star(v, STAR_S, 55, 33); star(v, STAR_S, 16, 33)

def variant_B(v):  # four map elements, one per corner
    words(v)
    # fire, top-left
    v.stamp(FLAME, 0, 37, FMAP); v.stamp(FLAME_S, 13, 34, FMAP)
    v.pour(0, [2, 3, 3, 2, 3, 3, 2, 3, 2, 2], TOP_Z, 29, "ember", "fireO", hang=False, proud=0)
    v.pour(12, [1, 2, 2, 1, 2, 2, 1, 1, 0, 0, 0], TOP_Z, 29, "ember", "fireO", hang=False, proud=0)
    # ice, top-right
    frost_T(v)
    v.pour(61, [2, 2, 3, 2, 2], TOP_Z, 29, "frost", "white", "white", hang=False)
    v.stamp(["w", "w", "f"], 63, 32, {"w": "white", "f": "frost"})
    # tar, bottom-left: poured over H, running down both legs
    v.pour(1, [5, 5, 8, 5], BOT_Z, 14, "tar", "tarHi"); v.pour(10, [5, 7, 5, 5], BOT_Z, 14, "tar", "tarHi")
    for (x, z, k) in ((2, 14, "tarGl"), (3, 14, "tarHi"), (11, 14, "tarGl"), (12, 14, "tarHi"), (3, 8, "tarHi"), (11, 9, "tarHi")): v.put(x, z, k, -1, 0)
    # poison, bottom-right: slime over E, dripping
    v.pour(65, [3, 5, 3, 3, 7, 3, 4, 3, 6, 3, 3, 4, 3], BOT_Z, 14, "pois", "poisHi", "poisD", hang=True)
    v.stamp(["p..pp...p.pp.", "p...p.....p..", "....p........", "..........p.."], 65, -1, {"p": "pois"})
    v.rise(65, [1, 1, 0, 1, 2, 1, 0, 0, 1, 1, 2, 1, 1], BOT_Z, 14, "pois")
    star(v, STAR_M, 40, 35); star(v, STAR_S, 28, 33); star(v, STAR_S, 53, 34)

def variant_C(v):  # starlit night: stars + ember glow
    words(v)
    v.grad(0, 0, [(29, "pale"), (28, "pale"), (27, "paleG"), (26, "paleG")])
    for (cx, cz, s) in ((39, 37, STAR_B), (20, 35, STAR_M), (58, 35, STAR_M), (6, 33, STAR_S), (73, 33, STAR_S),
                        (30, 39, STAR_S), (49, 39, STAR_S), (-3, 26, STAR_S), (82, 26, STAR_S)):
        star(v, s, cx, cz)
    v.grad(0, 0, [(0, "fireO"), (1, "ember"), (2, "goldLo")])
    for (x, z, k) in ((5, -2, "fireM"), (20, -2, "fireO"), (24, -3, "fireM"), (39, -2, "fireM"), (55, -2, "fireO"),
                      (58, -3, "fireM"), (72, -2, "fireM"), (-2, 3, "fireO"), (81, 4, "fireM"), (46, -4, "fireO")):
        v.put(x, z, k, 1, 3)

def variant_D(v):  # emblem: words on a night plaque with a star crest and four element gems
    words(v)
    x0, x1, z0, z1 = -5, 84, -5, 34
    for x in range(x0, x1):
        for z in range(z0, z1):
            cx = min(x - x0, x1 - 1 - x); cz = min(z - z0, z1 - 1 - z)
            if cx + cz < 3: continue
            edge = cx == 0 or cz == 0 or cx + cz == 3
            v.put(x, z, "gold" if edge else "indLo", DEPTH + 1, DEPTH + 3)
    crest = ["....#....", "....#....", "...###...", "..##o##..", "###ooo###", "..##o##..", "...###...", "....#....", "....#...."]
    v.stamp(crest, 35, 41, SMAP, DEPTH, DEPTH + 3)
    gem = ["..#..", ".#o#.", "#ooo#", ".#o#.", "..#.."]
    for (gx, gz, a, b) in ((x0 + 1, z1 - 2, "fireO", "fireY"), (x1 - 2, z1 - 2, "frost", "white"),
                           (x0 + 1, z0 + 1, "tarHi", "tar"), (x1 - 2, z0 + 1, "pois", "poisHi")):
        v.stamp(gem, gx - 2, gz + 2, {"#": a, "o": b}, DEPTH, DEPTH + 3)

VARIANTS = {"A": ("A_SixElements", variant_A), "B": ("B_FourMaps", variant_B),
            "C": ("C_StarlitNight", variant_C), "D": ("D_StarEmblem", variant_D)}

# ---------------------------------------------------------------- mesh
def lin(c):
    c /= 255.0
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
DIRS = {  # dir -> (shade, quad corner offsets CCW seen from outside)
    (0, -1, 0): (1.00, ((0, 0, 0), (1, 0, 0), (1, 0, 1), (0, 0, 1))),
    (0, 1, 0):  (0.40, ((1, 1, 0), (0, 1, 0), (0, 1, 1), (1, 1, 1))),
    (1, 0, 0):  (0.66, ((1, 0, 0), (1, 1, 0), (1, 1, 1), (1, 0, 1))),
    (-1, 0, 0): (0.82, ((0, 1, 0), (0, 0, 0), (0, 0, 1), (0, 1, 1))),
    (0, 0, 1):  (1.14, ((0, 0, 1), (1, 0, 1), (1, 1, 1), (0, 1, 1))),
    (0, 0, -1): (0.50, ((0, 1, 0), (1, 1, 0), (1, 0, 0), (0, 0, 0))),
}
def shade(rgb, f, glow):
    if glow > 0.5: f = max(f, 0.78)
    r, g, b = rgb
    if f <= 1: return (r * f, g * f ** 1.2, b * f ** 1.45)
    k = f - 1
    return (r + (255 - r) * k, g + (255 - g) * k, b + (255 - b) * k)

def build_mesh(name, vox):
    verts, faces, cols, glows = [], [], [], []
    def quad(pts, rgb, glow):
        n = len(verts); verts.extend(pts); faces.append((n, n + 1, n + 2, n + 3))
        c = tuple(lin(max(0, min(255, ch))) for ch in rgb) + (1.0,)
        g = tuple(lin(max(0, min(255, ch))) * glow for ch in rgb) + (1.0,)
        cols.extend([c] * 4); glows.extend([g] * 4)
    I = 0.07
    for (x, y, z), key in vox.items():
        rgb, glow = PAL[key]
        for d, (f, offs) in DIRS.items():
            if (x + d[0], y + d[1], z + d[2]) in vox: continue
            pts = [(x + o[0], y + o[1], z + o[2]) for o in offs]
            if d == (0, -1, 0):
                rnd = random.Random(hash((x, z, 7)) & 0xffff).uniform(-0.035, 0.035)
                base = rgb
                if (x, y, z + 1) not in vox and glow < 0.5:
                    base = tuple(c + (255 - c) * 0.30 for c in rgb)
                elif (x, y, z - 1) not in vox:
                    base = shade(rgb, 0.88, glow)
                base = tuple(c * (1 + rnd) for c in base)
                quad(pts, shade(base, 0.80 if glow > 0.5 else 0.70, glow), glow)   # groove
                quad([(x + I, y - 0.03, z + I), (x + 1 - I, y - 0.03, z + I), (x + 1 - I, y - 0.03, z + 1 - I), (x + I, y - 0.03, z + 1 - I)], base, glow)
            else:
                quad(pts, shade(rgb, f, glow), glow)
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    for an, data in (("Col", cols), ("Glow", glows)):
        a = me.color_attributes.new(an, 'FLOAT_COLOR', 'CORNER')
        a.data.foreach_set("color", [c for col in data for c in col])
    me.update()
    return me

def material():
    m = bpy.data.materials.new("LogoVoxel"); m.use_nodes = True
    nt = m.node_tree; nt.nodes.clear()
    a = nt.nodes.new("ShaderNodeAttribute"); a.attribute_name = "Col"; a.name = "ATTR"
    e = nt.nodes.new("ShaderNodeEmission"); o = nt.nodes.new("ShaderNodeOutputMaterial")
    nt.links.new(a.outputs["Color"], e.inputs["Color"]); nt.links.new(e.outputs[0], o.inputs["Surface"])
    return m

def main():
    for o in list(bpy.data.objects): bpy.data.objects.remove(o)
    for c in list(bpy.data.collections): bpy.data.collections.remove(c)
    sc = bpy.context.scene
    for eng in ("BLENDER_EEVEE", "BLENDER_EEVEE_NEXT"):
        try: sc.render.engine = eng; break
        except Exception: pass
    sc.render.film_transparent = True
    sc.view_settings.view_transform = 'Standard'
    try: sc.view_settings.look = 'None'
    except Exception: pass
    sc.render.image_settings.file_format = 'PNG'; sc.render.image_settings.color_mode = 'RGBA'
    try: sc.eevee.taa_render_samples = 32
    except Exception: pass
    mat = material()
    from mathutils import Matrix
    # Oblique (cabinet) projection: a straight front camera and a sheared object, so the lines of text stay level.
    SHEAR = Matrix.Identity(4); SHEAR[0][1] = 0.24; SHEAR[2][1] = -0.38
    off = Vector((0, -1, 0)); r = Vector((1, 0, 0)); u = Vector((0, 0, 1))
    quat = Matrix((r, u, off)).transposed().to_quaternion()
    built = []
    for letter, (cname, fn) in VARIANTS.items():
        v = Vox(); fn(v)
        col = bpy.data.collections.new(cname); sc.collection.children.link(col)
        ob = bpy.data.objects.new(cname + "_Voxels", build_mesh(cname, v.v)); ob.data.materials.append(mat); col.objects.link(ob); ob.matrix_world = SHEAR
        pr = [(SHEAR @ Vector(p)).dot(r) for (x, y, z) in v.v for p in ((x, y, z), (x + 1, y + 1, z + 1), (x + 1, y, z), (x, y + 1, z + 1), (x, y, z + 1), (x + 1, y + 1, z))]
        pu = [(SHEAR @ Vector(p)).dot(u) for (x, y, z) in v.v for p in ((x, y, z), (x + 1, y + 1, z + 1), (x + 1, y, z), (x, y + 1, z + 1), (x, y, z + 1), (x + 1, y + 1, z))]
        w = max(pr) - min(pr); h = max(pu) - min(pu); pad = 5.0
        cam = bpy.data.cameras.new(cname + "_Cam"); cam.type = 'ORTHO'; cam.ortho_scale = w + pad * 2; cam.clip_end = 1000
        co = bpy.data.objects.new(cname + "_Cam", cam); col.objects.link(co)
        co.rotation_mode = 'QUATERNION'; co.rotation_quaternion = quat
        co.location = r * ((max(pr) + min(pr)) / 2) + u * ((max(pu) + min(pu)) / 2) + off * 300
        ry = int(round(RES_X * (h + pad * 2) / (w + pad * 2)))
        co["res_y"] = ry
        built.append((letter, col, co, ry))
        print("VARIANT", letter, cname, "voxels", len(v.v), "cells", round(w, 1), round(h, 1), "res", RES_X, ry)
    if bpy.data.texts.get("logo_build.py") is None:
        t = bpy.data.texts.new("logo_build.py"); t.write(open(__file__, encoding="utf-8").read())
    if PASS_DIR:
        import time
        attr = mat.node_tree.nodes["ATTR"]
        for letter, col, co, ry in built:
            if ONLY and letter not in ONLY: continue
            for other in built: other[1].hide_render = other[1] is not col
            sc.camera = co; sc.render.resolution_x = RES_X; sc.render.resolution_y = ry; sc.render.resolution_percentage = 100
            for an in ("Col", "Glow"):
                attr.attribute_name = an
                sc.render.filepath = f"{PASS_DIR}/{letter}_{an}.png"
                t0 = time.time(); bpy.ops.render.render(write_still=True); print("RENDER", letter, an, round(time.time() - t0, 2), "s")
        attr.attribute_name = "Col"
        for other in built: other[1].hide_render = False
    sc.camera = built[0][2]; sc.render.resolution_y = built[0][3]; sc.render.filepath = "//"
    if OUT_BLEND:
        bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND, compress=True)
main()

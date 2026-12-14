# Starlit Horde logo v2: builds the voxel mesh from logo_v2_model.py and renders colour and glow passes.
# Run: blender --background --factory-startup --python logo_v2_build.py -- <out_blend> <pass_dir>
import bpy, sys, os, random
from mathutils import Vector, Matrix

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import logo_v2_model as M

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT_BLEND = argv[0] if len(argv) > 0 else None
PASS_DIR = argv[1] if len(argv) > 1 else None
RES_X = 2400

def lin(c):
    c = max(0.0, min(255.0, c)) / 255.0
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4

# dir -> (shade, quad corners CCW seen from outside)
DIRS = {
    (0, -1, 0): (1.00, ((0, 0, 0), (1, 0, 0), (1, 0, 1), (0, 0, 1))),
    (0, 1, 0):  (0.40, ((1, 1, 0), (0, 1, 0), (0, 1, 1), (1, 1, 1))),
    (1, 0, 0):  (0.62, ((1, 0, 0), (1, 1, 0), (1, 1, 1), (1, 0, 1))),
    (-1, 0, 0): (0.82, ((0, 1, 0), (0, 0, 0), (0, 0, 1), (0, 1, 1))),
    (0, 0, 1):  (1.16, ((0, 0, 1), (1, 0, 1), (1, 1, 1), (0, 1, 1))),
    (0, 0, -1): (0.48, ((0, 1, 0), (1, 1, 0), (1, 0, 0), (0, 0, 0))),
}

def shade(rgb, f, glow):
    if glow > 0.5: f = max(f, 0.8)
    r, g, b = rgb
    if f <= 1: return (r * f, g * f ** 1.15, b * f ** 1.3)
    k = f - 1
    return (r + (255 - r) * k, g + (255 - g) * k, b + (255 - b) * k)

def build_mesh(name, m):
    verts, faces, cols, glows = [], [], [], []
    def quad(pts, rgb, glow):
        n = len(verts); verts.extend(pts); faces.append((n, n + 1, n + 2, n + 3))
        c = tuple(lin(ch) for ch in rgb) + (1.0,)
        g = tuple(lin(ch) * glow for ch in rgb) + (1.0,)
        cols.extend([c] * 4); glows.extend([g] * 4)
    N = M.N
    for (x, y, z), mat in m.v.items():
        rgb, glow = M.base_colour(m, mat)
        for d, (f, offs) in DIRS.items():
            if (x + d[0], y + d[1], z + d[2]) in m.v: continue
            if d == (0, -1, 0):
                tex = M.front(m, x, y, z, mat)
                if tex:
                    for sz in range(N):
                        for sx in range(N):
                            c, gl = tex[sz * N + sx]
                            x0, x1 = x + sx / N, x + (sx + 1) / N
                            z0, z1 = z + sz / N, z + (sz + 1) / N
                            quad([(x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1)], c, gl)
                    continue
                jit = 1 + random.Random(hash((x, z, 3)) & 0xffff).uniform(-0.04, 0.04)
                quad([(x + o[0], y + o[1], z + o[2]) for o in offs], tuple(ch * jit for ch in rgb), glow)
            else:
                quad([(x + o[0], y + o[1], z + o[2]) for o in offs], shade(rgb, f, glow), glow)
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    for an, data in (("Col", cols), ("Glow", glows)):
        a = me.color_attributes.new(an, 'FLOAT_COLOR', 'CORNER')
        a.data.foreach_set("color", [c for col in data for c in col])
    me.update()
    return me

def material():
    mt = bpy.data.materials.new("LogoV2"); mt.use_nodes = True
    nt = mt.node_tree; nt.nodes.clear()
    a = nt.nodes.new("ShaderNodeAttribute"); a.attribute_name = "Col"; a.name = "ATTR"
    e = nt.nodes.new("ShaderNodeEmission"); o = nt.nodes.new("ShaderNodeOutputMaterial")
    nt.links.new(a.outputs["Color"], e.inputs["Color"]); nt.links.new(e.outputs[0], o.inputs["Surface"])
    return mt

def main():
    for o in list(bpy.data.objects): bpy.data.objects.remove(o)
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
    m = M.build()
    mat = material()
    # Cabinet projection: straight front camera, sheared object, so the lines of text stay level.
    SHEAR = Matrix.Identity(4); SHEAR[0][1] = 0.26; SHEAR[2][1] = -0.42
    ob = bpy.data.objects.new("LogoV2_Voxels", build_mesh("LogoV2", m)); ob.data.materials.append(mat)
    sc.collection.objects.link(ob); ob.matrix_world = SHEAR
    off = Vector((0, -1, 0)); r = Vector((1, 0, 0)); u = Vector((0, 0, 1))
    pts = [SHEAR @ Vector((x + a, y + b, z + c)) for (x, y, z) in m.v for (a, b, c) in ((0, 0, 0), (1, 1, 1), (1, 0, 0), (0, 1, 1), (0, 0, 1), (1, 1, 0))]
    pr = [p.dot(r) for p in pts]; pu = [p.dot(u) for p in pts]
    w = max(pr) - min(pr); h = max(pu) - min(pu); pad = 8.0
    cam = bpy.data.cameras.new("LogoV2_Cam"); cam.type = 'ORTHO'; cam.ortho_scale = w + pad * 2; cam.clip_end = 1000
    co = bpy.data.objects.new("LogoV2_Cam", cam); sc.collection.objects.link(co)
    co.rotation_mode = 'QUATERNION'; co.rotation_quaternion = Matrix((r, u, off)).transposed().to_quaternion()
    co.location = r * ((max(pr) + min(pr)) / 2) + u * ((max(pu) + min(pu)) / 2) + off * 300
    sc.camera = co
    sc.render.resolution_x = RES_X; sc.render.resolution_y = int(round(RES_X * (h + pad * 2) / (w + pad * 2)))
    sc.render.resolution_percentage = 100
    print("LOGO voxels", len(m.v), "res", RES_X, sc.render.resolution_y)
    if PASS_DIR:
        os.makedirs(PASS_DIR, exist_ok=True)
        attr = mat.node_tree.nodes["ATTR"]
        for an in ("Col", "Glow"):
            attr.attribute_name = an
            sc.render.filepath = os.path.join(PASS_DIR, f"v2_{an}.png")
            bpy.ops.render.render(write_still=True)
        attr.attribute_name = "Col"
    sc.render.filepath = "//"
    if OUT_BLEND:
        bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND, compress=True)

main()

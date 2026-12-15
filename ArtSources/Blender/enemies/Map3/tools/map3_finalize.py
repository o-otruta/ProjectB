# Sprint 22.5b3. Builds the ice-waste enemy candidates, renders one tile per model (and the current references)
# from the game camera on a cold ice-waste slate floor, renders transparent game-scale sprites for the compositor,
# exports OBJ + palette into ArtSources/Blender/enemies/Map3/export/ (NOT into Unity) and saves Map3Enemies.blend.
#
#   blender -b --python ArtSources/Blender/enemies/Map3/tools/map3_finalize.py -- [--no-export] [--tiles-only] [--only A,B]
import json
import math
import os
import sys

import bpy

REPO = os.path.normpath(r"D:/UnityProjects/ProjectB")
SRC = os.path.join(REPO, "ArtSources", "Blender")
MAP3 = os.path.join(SRC, "enemies", "Map3")
SHOTS = os.path.join(REPO, "Screenshots", "Sprint22", "enemies_map3")
VOXEL_MODELS = os.path.join(REPO, "Assets", "_VoxelModels")
MAP1_PALETTE = os.path.join(VOXEL_MODELS, "Map1Palette", "map1_enemies.png")
MAP2_PALETTE = os.path.join(VOXEL_MODELS, "Map2Palette", "map2_enemies.png")
VOID_PALETTE = os.path.join(VOXEL_MODELS, "VoidAcolyte", "void_acolyte.png")

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
DO_EXPORT = "--no-export" not in argv
TILES_ONLY = "--tiles-only" in argv
ONLY = argv[argv.index("--only") + 1].split(",") if "--only" in argv else None

# Preview stage on cold ice-waste slate paving (~0.19, 0.24, 0.32 sRGB).
ns = {}
exec(open(os.path.join(SRC, "enemies", "Map1", "tools", "stage.py"), encoding="utf-8").read(), ns)
ns["FLOOR_SRGB"] = (0.19, 0.24, 0.32)
ns["reset_scene"]()

builder_src = open(os.path.join(SRC, "voxel_boss_builder.py"), encoding="utf-8").read()
slimes_src = open(os.path.join(SRC, "enemies", "slimes.py"), encoding="utf-8").read()
models_src = open(os.path.join(MAP3, "map3_enemies.py"), encoding="utf-8").read()
mns = {}
exec(builder_src, mns)
exec(slimes_src, mns)
exec(models_src, mns)
models = mns["build_models"](ONLY)


def own_palette_name(name):
    """FrostSlime variants have their own 11-colour palettes; the rest share MAP3."""
    return name if name.startswith("FrostSlime") else None


def bind_palette_image(mat, img):
    for n in mat.node_tree.nodes:
        if n.type == "TEX_IMAGE":
            n.image = img
            n.interpolation = "Closest"


objs = {}       # name -> [root_obj, child_obj, ...]
stats = {}
shared_pal_img = None

for name, m in models.items():
    m.build()
    stats[name] = m.stats()
    stats[name]["parts"] = [p.name for p in m.parts]
    parts_objs = [bpy.data.objects[f"{name}_{p.name}"] for p in m.parts]
    root = parts_objs[0]
    for p, child in zip(m.parts[1:], parts_objs[1:]):
        child.parent = root
        child.matrix_parent_inverse.identity()
        child.location = tuple(c * 0.1 for c in p.pivot)
        if p.name == "Nose":
            stats[name]["nose_pivot_m"] = [round(c * 0.1, 3) for c in p.pivot]
    objs[name] = parts_objs

    own = own_palette_name(name)
    if own:
        for o in parts_objs:
            me = o.data
            for i, mat in enumerate(me.materials):
                copy = bpy.data.materials.get(f"{mat.name}_{own}") or mat.copy()
                copy.name = f"{mat.name}_{own}"
                bind_palette_image(copy, m.palette_image())
                me.materials[i] = copy
    else:
        shared_pal_img = m.palette_image()

    for o in parts_objs:
        for mat in o.data.materials:
            for n in mat.node_tree.nodes:
                if n.type == "BSDF_PRINCIPLED" and n.inputs["Emission Strength"].default_value > 0:
                    n.inputs["Emission Strength"].default_value = 2.2

if shared_pal_img is not None:
    for mat_name in ("palette", "palette_glow"):
        mat = bpy.data.materials.get(mat_name)
        if mat:
            bind_palette_image(mat, shared_pal_img)

# Current models for scale and comparison (read-only imports from Assets/_VoxelModels).
REFS = {
    "ref_Knight": ["Knight/Knight_Idle.obj"],
    "ref_Slime": ["Slime/Slime_Idle.obj"],
    "ref_Skeleton": ["Skeleton/Skeleton_Idle.obj"],
    "ref_SwampZombie": ["SwampZombie/SwampZombie_Idle.obj"],
    "ref_GoblinShaman": ["GoblinShaman/GoblinShaman_Idle.obj"],
    "ref_SiegeGolemite": ["SiegeGolemite/SiegeGolemite_Shell_Idle.obj"],
    "ref_FrostWisp": ["FrostWisp/FrostWisp_Idle.obj"],
    "ref_VoidAcolyte": ["VoidAcolyte/VoidAcolyte_Idle.obj"],
    "ref_Bat": ["Bat/Bat_Fly_00.obj"],
    "ref_ShieldOrc": ["ShieldOrc/ShieldOrc_Idle.obj"],
}


def resolve_ref_palette(rel_path, img_hint=""):
    hint = img_hint.lower()
    if "map1_enemies" in hint:
        return MAP1_PALETTE
    if "map2_enemies" in hint:
        return MAP2_PALETTE
    if "void_acolyte" in hint:
        return VOID_PALETTE
    top = rel_path.split("/")[0]
    if top in ("SwampZombie", "SkeletonArcher", "BogWitch", "BoneGolem", "BloatedCorpse", "BoneArrow"):
        return MAP2_PALETTE
    if top == "VoidAcolyte":
        return VOID_PALETTE
    if top in ("GoblinShaman", "GoblinShooter", "GoblinRaider", "OrcCharger", "ShieldOrc", "OilSlime", "SiegeGolemite"):
        return MAP1_PALETTE
    folder = os.path.join(VOXEL_MODELS, top)
    if os.path.isdir(folder):
        for fn in sorted(os.listdir(folder)):
            if fn.endswith(".png") and "glow_mask" not in fn.lower():
                return os.path.join(folder, fn)
    return MAP1_PALETTE


def fix_ref_palette(obj, rel_path):
    """Map1/Map2 MTLs point at ../map*_enemies.png and VoidAcolyte has C:/void_acolyte.png; resolve in Blender."""
    for mat in obj.data.materials:
        if not mat or not mat.use_nodes:
            continue
        for n in mat.node_tree.nodes:
            if n.type == "TEX_IMAGE":
                ap = bpy.path.abspath(n.image.filepath) if n.image else ""
                hint = n.image.filepath if n.image else ""
                if n.image is None or not os.path.exists(ap):
                    n.image = bpy.data.images.load(resolve_ref_palette(rel_path, hint), check_existing=True)
                n.interpolation = "Closest"


groups = {}
if ONLY is None:
    for rname, rels in REFS.items():
        parts = []
        for rel in rels:
            imported = ns["import_ref"](rel, (0, 0, 0))
            for o in imported:
                fix_ref_palette(o, rel)
            parts += imported
        parts[0].name = rname
        groups[rname] = parts
for name, parts_objs in objs.items():
    groups[name] = parts_objs

ns["setup_stage"]()


def default_z(name):
    if name == "ref_Bat":
        return 0.9
    if name == "ref_FrostWisp":
        return 0.65
    if name == "Carrot":
        return 0.8
    return 0.0


def set_group_loc(name, x, y):
    z = default_z(name)
    for o in groups[name]:
        if o.parent is None:
            o.location = (x, y, z)


def set_group_rot_z(name, deg):
    rad = math.radians(deg)
    for o in groups[name]:
        if o.parent is None:
            o.rotation_euler.z = rad


for name in groups:
    set_group_loc(name, 0, 0)


def solo(name):
    for other, parts in groups.items():
        for o in parts:
            o.hide_render = other != name


# --- 1. close-up tiles: same ortho scale for every model (3 m wide) ------------------------------------
os.makedirs(os.path.join(SHOTS, "tiles"), exist_ok=True)
for name in groups:
    solo(name)
    focus_top = (0, 0, 0.8)
    focus_front = (0, 0, 0.8) if name == "Carrot" else (0, 0, 0.9)
    ns["render_view"](os.path.join(SHOTS, "tiles", f"{name}.png"), focus_top, 59, 30, res=(560, 560),
                      ortho_scale=1.8 if name == "Carrot" else 3.0)
    if name == "Carrot":
        set_group_rot_z(name, 70)
    elif name.startswith("SnowmanArcher"):
        set_group_rot_z(name, 24)
    ns["render_view"](os.path.join(SHOTS, "tiles", f"{name}_front.png"), focus_front, 12, 30, res=(560, 560),
                      ortho_scale=1.8 if name == "Carrot" else 3.0)
    set_group_rot_z(name, 0)
    # Verification shot of Snowman without its Nose part (checking intact face behind nose)
    if name.startswith("SnowmanArcher"):
        for o in groups[name]:
            if o.name.endswith("_Nose"):
                o.hide_render = True
        ns["render_view"](os.path.join(SHOTS, "tiles", f"{name}_nonose.png"), focus_top, 59, 30, res=(560, 560),
                          ortho_scale=3.0)
        for o in groups[name]:
            o.hide_render = False

if TILES_ONLY:
    print("MAP3_RESULT", json.dumps({"stats": stats}))
    raise SystemExit(0)

# --- 2. game-scale sprites: transparent, 30 px per metre, Cycles shadow catcher ---------------------------
scene = bpy.context.scene
scene.render.engine = "CYCLES"
scene.cycles.samples = 48
scene.cycles.use_denoising = True
try:
    prefs = bpy.context.preferences.addons["cycles"].preferences
    prefs.compute_device_type = "OPTIX"
    prefs.get_devices()
    for d in prefs.devices:
        d.use = True
    scene.cycles.device = "GPU"
except Exception:
    pass
floor = bpy.data.objects["StageFloor"]
floor.is_shadow_catcher = True
os.makedirs(os.path.join(SHOTS, "sprites"), exist_ok=True)
for rot in (0, 180):
    for name in groups:
        solo(name)
        set_group_rot_z(name, 90 if (name == "Carrot" and rot == 180) else rot)
        # 4 m square at 30 px/m -> 120 px; rendered at 4x (480 px) and downsampled in the compositor.
        ns["render_view"](os.path.join(SHOTS, "sprites", f"{name}_{rot}.png"), (0, 0, 0), 59, 30, res=(480, 480),
                          ortho_scale=4.0, film_alpha=True)
        set_group_rot_z(name, 0)
for parts in groups.values():
    for o in parts:
        o.hide_render = False
floor.is_shadow_catcher = False
scene.render.engine = "BLENDER_EEVEE"

# --- 3. export (ArtSources only) ------------------------------------------------------------------------
exported = []
if DO_EXPORT:
    out = os.path.join(MAP3, "export")
    os.makedirs(out, exist_ok=True)
    for fn in os.listdir(out):
        if fn.endswith((".obj", ".mtl")):
            os.remove(os.path.join(out, fn))
    for name, m in models.items():
        png = "frost_slime_" + name[-1].lower() + ".png" if name.startswith("FrostSlime") else "map3_enemies.png"
        img = m.palette_image()
        img.filepath_raw = os.path.join(out, png)
        img.file_format = "PNG"
        img.save()
        sfx = f"_{own_palette_name(name)}" if own_palette_name(name) else ""
        for part, o in zip(m.parts, objs[name]):
            saved_parent = o.parent
            saved_loc = o.location.copy()
            saved_rot = o.rotation_euler.copy()
            if saved_parent is not None:
                o.parent = None
            o.location = (0.0, 0.0, 0.0)
            o.rotation_euler = (0.0, 0.0, 0.0)
            bpy.ops.object.select_all(action="DESELECT")
            o.select_set(True)
            bpy.context.view_layer.objects.active = o
            part_file = f"{name}_{part.name}"
            bpy.ops.wm.obj_export(filepath=os.path.join(out, f"{part_file}.obj"), export_selected_objects=True,
                                  export_materials=True, export_uv=True, export_normals=True,
                                  forward_axis="NEGATIVE_Z", up_axis="Y")
            if saved_parent is not None:
                o.parent = saved_parent
                o.matrix_parent_inverse.identity()
            o.location = saved_loc
            o.rotation_euler = saved_rot
            # MTL in the project's format (white Kd, palette texture on both slots).
            mtl = ("# ProjectB Voxel Model (map-3 enemy candidates, Sprint 22.5b3)\n\n"
                   f"newmtl palette{sfx}\nillum 1\nKa 0.000 0.000 0.000\nKd 1.000 1.000 1.000\nKs 0.000 0.000 0.000\n"
                   f"map_Kd {png}\n\n"
                   f"newmtl palette_glow{sfx}\nillum 1\nKa 0.000 0.000 0.000\nKd 1.000 1.000 1.000\nKs 0.000 0.000 0.000\n"
                   f"map_Kd {png}\n")
            with open(os.path.join(out, f"{part_file}.mtl"), "w", encoding="utf-8") as f:
                f.write(mtl)
            exported.append(part_file)
    with open(os.path.join(out, "stats.json"), "w", encoding="utf-8") as f:
        json.dump(stats, f, indent=2)

if ONLY is None:
    for tname, src in (("voxel_boss_builder.py", builder_src), ("slimes.py", slimes_src),
                       ("map3_enemies.py", models_src)):
        t = bpy.data.texts.get(tname) or bpy.data.texts.new(tname)
        t.clear()
        t.write(src)
    # lay the models out in a row for whoever opens the file
    for i, name in enumerate(groups):
        set_group_loc(name, -20 + i * 1.8, 0)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(MAP3, "Map3Enemies.blend"), compress=True)

print("MAP3_RESULT", json.dumps({"stats": stats, "exported": exported}))

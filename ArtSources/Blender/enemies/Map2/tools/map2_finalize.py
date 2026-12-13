# Sprint 22.5a3. Builds the poison-swamp enemy candidates, renders one tile per model (and the current references)
# from the game camera on a cold peat floor, renders transparent game-scale sprites for the compositor,
# exports OBJ + palette into ArtSources/Blender/enemies/Map2/export/ (NOT into Unity) and saves Map2Enemies.blend.
#
#   blender -b --python ArtSources/Blender/enemies/Map2/tools/map2_finalize.py -- [--no-export] [--tiles-only] [--only A,B]
import json
import math
import os
import sys

import bpy

REPO = os.path.normpath(r"D:/UnityProjects/ProjectB")
SRC = os.path.join(REPO, "ArtSources", "Blender")
MAP2 = os.path.join(SRC, "enemies", "Map2")
SHOTS = os.path.join(REPO, "Screenshots", "Sprint22", "enemies_map2")
MAP1_PALETTE = os.path.join(REPO, "Assets", "_VoxelModels", "Map1Palette", "map1_enemies.png")
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
DO_EXPORT = "--no-export" not in argv
TILES_ONLY = "--tiles-only" in argv
ONLY = argv[argv.index("--only") + 1].split(",") if "--only" in argv else None

# The map-1 preview stage, on a floor closer to the swamp's palette A (blue-grey peat) than the forest slate.
ns = {}
exec(open(os.path.join(SRC, "enemies", "Map1", "tools", "stage.py"), encoding="utf-8").read(), ns)
ns["FLOOR_SRGB"] = (0.21, 0.23, 0.27)
ns["reset_scene"]()
builder_src = open(os.path.join(SRC, "voxel_boss_builder.py"), encoding="utf-8").read()
slimes_src = open(os.path.join(SRC, "enemies", "slimes.py"), encoding="utf-8").read()
models_src = open(os.path.join(MAP2, "map2_enemies.py"), encoding="utf-8").read()
mns = {}
exec(builder_src, mns)
exec(slimes_src, mns)
exec(models_src, mns)
models = mns["build_models"](ONLY)

def own_palette_name(name):
    """The builder shares the materials "palette" / "palette_glow" between models; models on another palette
    (the toxic slimes) get their own copies, or the last built model's palette image would colour them all."""
    return name if name.startswith("ToxicSlime") else None


objs = {}
stats = {}
for name, m in models.items():
    m.build()
    stats[name] = m.stats()
    objs[name] = bpy.data.objects[f"{name}_Idle"]
    own = own_palette_name(name)
    if own:
        me = objs[name].data
        for i, mat in enumerate(me.materials):
            copy = mat.copy()
            copy.name = f"{mat.name}_{own}"
            for n in copy.node_tree.nodes:
                if n.type == "TEX_IMAGE":
                    n.image = m.palette_image()
            me.materials[i] = copy
    for mat in objs[name].data.materials:
        for n in mat.node_tree.nodes:
            if n.type == "BSDF_PRINCIPLED" and n.inputs["Emission Strength"].default_value > 0:
                n.inputs["Emission Strength"].default_value = 2.2

# Current models for scale and comparison (read-only imports from Assets/_VoxelModels).
REFS = {
    "ref_Knight": ["Knight/Knight_Idle.obj"],
    "ref_Skeleton": ["Skeleton/Skeleton_Idle.obj"],
    "ref_Slime": ["Slime/Slime_Idle.obj"],
    "ref_BombSlime": ["BombSlime/BombSlime_Idle.obj"],
    "ref_GoblinShooter": ["GoblinShooter/GoblinShooter_Idle.obj"],
    "ref_GoblinShaman": ["GoblinShaman/GoblinShaman_Idle.obj"],
    "ref_SiegeGolemite": ["SiegeGolemite/SiegeGolemite_Shell_Idle.obj"],
    "ref_SiegeGolemiteCore": ["SiegeGolemite/SiegeGolemite_Core_Idle.obj"],
    "ref_ShieldOrc": ["ShieldOrc/ShieldOrc_Idle.obj"],
    "ref_Bat": ["Bat/Bat_Fly_00.obj"],
}


def fix_map1_palette(obj):
    """The map-1 MTLs point at ../map1_enemies.png; Unity resolves the shared atlas itself, Blender does not."""
    for mat in obj.data.materials:
        if not mat or not mat.use_nodes:
            continue
        for n in mat.node_tree.nodes:
            if n.type == "TEX_IMAGE" and (n.image is None or not os.path.exists(bpy.path.abspath(n.image.filepath))):
                n.image = bpy.data.images.load(MAP1_PALETTE, check_existing=True)
                n.interpolation = "Closest"


groups = {}
if ONLY is None:
    for rname, rels in REFS.items():
        parts = []
        for rel in rels:
            parts += ns["import_ref"](rel, (0, 0, 0))
        for o in parts:
            fix_map1_palette(o)
        parts[0].name = rname
        groups[rname] = parts
for name, o in objs.items():
    groups[name] = [o]

ns["setup_stage"]()
for name, parts in groups.items():
    for o in parts:
        o.location = (0, 0, 0.9 if name == "ref_Bat" else 0)


def solo(name):
    for other, parts in groups.items():
        for o in parts:
            o.hide_render = other != name


# --- 1. close-up tiles: same ortho scale for every model (3 m wide) ------------------------------------
os.makedirs(os.path.join(SHOTS, "tiles"), exist_ok=True)
for name in groups:
    solo(name)
    ns["render_view"](os.path.join(SHOTS, "tiles", f"{name}.png"), (0, 0, 0.8), 59, 30, res=(560, 560), ortho_scale=3.0)
    ns["render_view"](os.path.join(SHOTS, "tiles", f"{name}_front.png"), (0, 0, 0.9), 12, 30, res=(560, 560),
                      ortho_scale=3.0)

if TILES_ONLY:
    print("MAP2_RESULT", json.dumps({"stats": stats}))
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
    for name, parts in groups.items():
        solo(name)
        for o in parts:
            o.rotation_euler.z = math.radians(rot)
        # 4 m square at 30 px/m -> 120 px; rendered at 4x (480 px) and downsampled in the compositor.
        ns["render_view"](os.path.join(SHOTS, "sprites", f"{name}_{rot}.png"), (0, 0, 0), 59, 30, res=(480, 480),
                          ortho_scale=4.0, film_alpha=True)
        for o in parts:
            o.rotation_euler.z = 0
for parts in groups.values():
    for o in parts:
        o.hide_render = False
floor.is_shadow_catcher = False
scene.render.engine = "BLENDER_EEVEE"

# --- 3. export (ArtSources only) ------------------------------------------------------------------------
exported = []
if DO_EXPORT:
    out = os.path.join(MAP2, "export")
    os.makedirs(out, exist_ok=True)
    for name, m in models.items():
        png = "toxic_slime_" + name[-1].lower() + ".png" if name.startswith("ToxicSlime") else "map2_enemies.png"
        img = m.palette_image()
        img.filepath_raw = os.path.join(out, png)
        img.file_format = "PNG"
        img.save()
        o = objs[name]
        bpy.ops.object.select_all(action="DESELECT")
        o.select_set(True)
        bpy.context.view_layer.objects.active = o
        bpy.ops.wm.obj_export(filepath=os.path.join(out, f"{name}_Idle.obj"), export_selected_objects=True,
                              export_materials=True, export_uv=True, export_normals=True,
                              forward_axis="NEGATIVE_Z", up_axis="Y")
        # MTL in the project's format (white Kd, palette texture on both slots).
        sfx = f"_{own_palette_name(name)}" if own_palette_name(name) else ""
        mtl = ("# ProjectB Voxel Model (map-2 enemy candidates, Sprint 22.5a3)\n\n"
               f"newmtl palette{sfx}\nillum 1\nKa 0.000 0.000 0.000\nKd 1.000 1.000 1.000\nKs 0.000 0.000 0.000\n"
               f"map_Kd {png}\n\n"
               f"newmtl palette_glow{sfx}\nillum 1\nKa 0.000 0.000 0.000\nKd 1.000 1.000 1.000\nKs 0.000 0.000 0.000\n"
               f"map_Kd {png}\n")
        with open(os.path.join(out, f"{name}_Idle.mtl"), "w", encoding="utf-8") as f:
            f.write(mtl)
        exported.append(name)
    with open(os.path.join(out, "stats.json"), "w", encoding="utf-8") as f:
        json.dump(stats, f, indent=2)

if ONLY is None:
    for tname, src in (("voxel_boss_builder.py", builder_src), ("slimes.py", slimes_src),
                       ("map2_enemies.py", models_src)):
        t = bpy.data.texts.get(tname) or bpy.data.texts.new(tname)
        t.clear()
        t.write(src)
    # lay the models out in a row for whoever opens the file
    for i, name in enumerate(groups):
        for o in groups[name]:
            o.location = (-20 + i * 1.8, 0, o.location.z)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(MAP2, "Map2Enemies.blend"), compress=True)

print("MAP2_RESULT", json.dumps({"stats": stats, "exported": exported}))

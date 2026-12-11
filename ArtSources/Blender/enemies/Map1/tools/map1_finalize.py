# Sprint 22.3. Builds the map-1 enemy candidates, renders one tile per model (and the current references)
# from the game camera on the night floor, renders transparent game-scale sprites for the compositor,
# exports OBJ + palette into ArtSources/Blender/enemies/Map1/export/ (NOT into Unity) and saves Map1Enemies.blend.
#
#   blender -b --python ArtSources/Blender/enemies/Map1/tools/map1_finalize.py -- [--no-export] [--only Name,Name]
import json
import math
import os
import sys

import bpy

REPO = os.path.normpath(r"D:/UnityProjects/ProjectB")
SRC = os.path.join(REPO, "ArtSources", "Blender")
MAP1 = os.path.join(SRC, "enemies", "Map1")
SHOTS = os.path.join(REPO, "Screenshots", "Sprint22", "enemies")
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
DO_EXPORT = "--no-export" not in argv
ONLY = None
TILES_ONLY = "--tiles-only" in argv
if "--only" in argv:
    ONLY = argv[argv.index("--only") + 1].split(",")

ns = {}
exec(open(os.path.join(MAP1, "tools", "stage.py"), encoding="utf-8").read(), ns)
ns["reset_scene"]()
builder_src = open(os.path.join(SRC, "voxel_boss_builder.py"), encoding="utf-8").read()
models_src = open(os.path.join(MAP1, "map1_enemies.py"), encoding="utf-8").read()
mns = {}
exec(builder_src, mns)
exec(models_src, mns)
models = mns["build_models"](ONLY)

objs = {}
stats = {}
for name, m in models.items():
    m.build()
    stats[name] = m.stats()
    objs[name] = bpy.data.objects[f"{name}_Idle"]
    for mat in objs[name].data.materials:
        for n in mat.node_tree.nodes:
            if n.type == "BSDF_PRINCIPLED" and n.inputs["Emission Strength"].default_value > 0:
                n.inputs["Emission Strength"].default_value = 2.2

# Current models for scale (read-only imports from Assets/_VoxelModels).
REFS = {
    "ref_Knight": "Knight/Knight_Idle.obj",
    "ref_Slime": "Slime/Slime_Idle.obj",
    "ref_GoblinShooter": "Goblin/Goblin_Idle.obj",
    "ref_OrcCharger": "OrcCharger/OrcCharger_Idle.obj",
    "ref_ShieldOrc": "ShieldOrc/ShieldOrc_Idle.obj",
    "ref_Bat": "Bat/Bat_Fly_00.obj",
    "ref_BombSlime": "BombSlime/BombSlime_Idle.obj",
}
if ONLY is None:
    for rname, rel in REFS.items():
        new = ns["import_ref"](rel, (0, 0, 0))
        new[0].name = rname
        objs[rname] = new[0]

ns["setup_stage"]()
for o in objs.values():
    o.location = (0, 0, 0)
objs.get("ref_Bat") and setattr(objs["ref_Bat"], "location", (0, 0, 0.9))

# --- 1. close-up tiles: same ortho scale for every model (3.6 m wide) ----------------------------------
os.makedirs(os.path.join(SHOTS, "tiles"), exist_ok=True)
tiles = {}
for name, o in objs.items():
    for other in objs.values():
        other.hide_render = other is not o
    tiles[name] = ns["render_view"](os.path.join(SHOTS, "tiles", f"{name}.png"), (0, 0, 0.8), 59, 30,
                                    res=(560, 560), ortho_scale=3.0)
    # front view for the author's curiosity (and to check the sides)
    ns["render_view"](os.path.join(SHOTS, "tiles", f"{name}_front.png"), (0, 0, 0.9), 12, 30,
                      res=(560, 560), ortho_scale=3.0)

if TILES_ONLY:
    print("MAP1_RESULT", stats)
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
sprites = {}
for rot in (0, 180):
    for name, o in objs.items():
        for other in objs.values():
            other.hide_render = other is not o
        o.rotation_euler.z = math.radians(rot)
        # 4 m square at 30 px/m -> 120 px; rendered at 4x (480 px) and downsampled in the compositor.
        sprites[f"{name}_{rot}"] = ns["render_view"](os.path.join(SHOTS, "sprites", f"{name}_{rot}.png"),
                                                     (0, 0, 0), 59, 30, res=(480, 480), ortho_scale=4.0,
                                                     film_alpha=True)
        o.rotation_euler.z = 0
for o in objs.values():
    o.hide_render = False
floor.is_shadow_catcher = False
scene.render.engine = "BLENDER_EEVEE"

# --- 3. export (ArtSources only) ------------------------------------------------------------------------
exported = []
if DO_EXPORT:
    out = os.path.join(MAP1, "export")
    os.makedirs(out, exist_ok=True)
    for name, m in models.items():
        img = m.palette_image()
        img.filepath_raw = os.path.join(out, "map1_enemies.png")
        img.file_format = "PNG"
        img.save()
        o = objs[name]
        bpy.ops.object.select_all(action="DESELECT")
        o.select_set(True)
        bpy.context.view_layer.objects.active = o
        bpy.ops.wm.obj_export(filepath=os.path.join(out, f"{name}_Idle.obj"), export_selected_objects=True,
                              export_materials=True, export_uv=True, export_normals=True,
                              forward_axis="NEGATIVE_Z", up_axis="Y")
        exported.append(name)
    # One shared palette png; MTLs in the project's format (white Kd, palette texture on both slots).
    mtl = ("# ProjectB Voxel Model (map-1 enemy candidates)\n\n"
           "newmtl palette\nillum 1\nKa 0.000 0.000 0.000\nKd 1.000 1.000 1.000\nKs 0.000 0.000 0.000\n"
           "map_Kd map1_enemies.png\n\n"
           "newmtl palette_glow\nillum 1\nKa 0.000 0.000 0.000\nKd 1.000 1.000 1.000\nKs 0.000 0.000 0.000\n"
           "map_Kd map1_enemies.png\n")
    for fn in os.listdir(out):
        if fn.endswith(".mtl"):
            with open(os.path.join(out, fn), "w", encoding="utf-8") as f:
                f.write(mtl)
    with open(os.path.join(out, "stats.json"), "w", encoding="utf-8") as f:
        json.dump(stats, f, indent=2)

if ONLY is None:
    for tname, src in (("voxel_boss_builder.py", builder_src), ("map1_enemies.py", models_src)):
        t = bpy.data.texts.get(tname) or bpy.data.texts.new(tname)
        t.clear()
        t.write(src)
    # lay the models out in a row for whoever opens the file
    for i, name in enumerate(objs):
        objs[name].location = (-16 + i * 1.8, 0, objs[name].location.z)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(MAP1, "Map1Enemies.blend"), compress=True)

print("MAP1_RESULT", json.dumps({"stats": stats, "exported": exported}))

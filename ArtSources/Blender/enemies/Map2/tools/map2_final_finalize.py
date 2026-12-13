# Sprint 22.5a3. Builds the author's swamp picks with all frames (map2_final.py), renders one tile per frame from the
# game camera, transparent game-scale sprites for the sheet, exports OBJ + MTL into
# ArtSources/Blender/enemies/Map2/export_final/<Name>/ (shared palette export_final/map2_enemies.png; the toxic slime
# has its own export_final/toxic_slime.png), writes export_final/stats.json and saves Map2Enemies.blend
# (finals + the A/B variants as a source collection). Nothing goes into Unity from here.
#
#   blender -b --python ArtSources/Blender/enemies/Map2/tools/map2_final_finalize.py -- [--no-export] [--tiles-only]
#                                                                                       [--only Name,Name]
import json
import math
import os
import sys

import bpy

REPO = os.path.normpath(r"D:/UnityProjects/ProjectB")
SRC = os.path.join(REPO, "ArtSources", "Blender")
MAP2 = os.path.join(SRC, "enemies", "Map2")
OUT = os.path.join(MAP2, "export_final")
SHOTS = os.path.join(REPO, "Screenshots", "Sprint22", "enemies_map2", "final")
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
DO_EXPORT = "--no-export" not in argv
TILES_ONLY = "--tiles-only" in argv
ONLY = argv[argv.index("--only") + 1].split(",") if "--only" in argv else None
VOXEL = 0.1
OWN_PALETTE = {"ToxicSlime": "toxic_slime.png"}   # models not on the shared MAP2 palette

ns = {}
exec(open(os.path.join(SRC, "enemies", "Map1", "tools", "stage.py"), encoding="utf-8").read(), ns)
ns["FLOOR_SRGB"] = (0.21, 0.23, 0.27)
ns["reset_scene"]()
builder_src = open(os.path.join(SRC, "voxel_boss_builder.py"), encoding="utf-8").read()
slimes_src = open(os.path.join(SRC, "enemies", "slimes.py"), encoding="utf-8").read()
variants_src = open(os.path.join(MAP2, "map2_enemies.py"), encoding="utf-8").read()
final_src = open(os.path.join(MAP2, "map2_final.py"), encoding="utf-8").read()
mns = {}
exec(builder_src, mns)
exec(slimes_src, mns)
exec(variants_src, mns)
exec(final_src, mns)
models = mns["build_final_models"](ONLY)



def own_materials(o, m, suffix):
    """The builder shares "palette" / "palette_glow" between models (they end up on the last built model's image):
    a model on another palette gets copies named palette_<suffix> / palette_glow_<suffix> on its own image."""
    me = o.data
    for i, mat in enumerate(me.materials):
        if mat.name.endswith(f"_{suffix}"):
            continue
        copy = bpy.data.materials.get(f"{mat.name}_{suffix}")
        if copy is None:
            copy = mat.copy()
            copy.name = f"{mat.name}_{suffix}"
            for n in copy.node_tree.nodes:
                if n.type == "TEX_IMAGE":
                    n.image = m.palette_image()
        me.materials[i] = copy


objs = {}      # "<Name>_<Frame>" -> object
stats = {}
for name, m in models.items():
    m.build(collection_name=f"Final_{name}")
    for part in m.parts:
        key = f"{name}_{part.name}"
        o = bpy.data.objects[key]
        objs[key] = o
        if name in OWN_PALETTE:
            own_materials(o, m, name)
        xs = [q[0] for q in part.vox]
        ys = [q[1] for q in part.vox]
        zs = [q[2] for q in part.vox]
        stats[key] = {
            "size_m": [round((max(xs) + 1 - min(xs)) * VOXEL, 2), round((max(ys) + 1 - min(ys)) * VOXEL, 2),
                       round((max(zs) + 1 - min(zs)) * VOXEL, 2)],
            "x_m": [round(min(xs) * VOXEL, 2), round((max(xs) + 1) * VOXEL, 2)],
            "y_front_back_m": [round(min(ys) * VOXEL, 2), round((max(ys) + 1) * VOXEL, 2)],
            "z_m": [round(min(zs) * VOXEL, 2), round((max(zs) + 1) * VOXEL, 2)],
            "voxels": len(part.vox),
            "quads": len(o.data.polygons),
            "submeshes": sorted({pp.material_index for pp in o.data.polygons}),
        }
for o in objs.values():
    for mat in o.data.materials:
        for n in mat.node_tree.nodes:
            if n.type == "BSDF_PRINCIPLED" and n.inputs["Emission Strength"].default_value > 0:
                n.inputs["Emission Strength"].default_value = 2.2

knight = ns["import_ref"]("Knight/Knight_Idle.obj", (0, 0, 0))[0]
knight.name = "ref_Knight"
objs_render = dict(objs)
objs_render["ref_Knight"] = knight
ns["setup_stage"]()
for k, o in objs_render.items():
    o.location = (0, 0, 0.9 if k.startswith("BoneArrow") else 0)


def tile_scale(key):
    if key.startswith("BoneArrow"):
        return 1.6
    if key.startswith("BoneGolem_Shell") or key.startswith("BogWitch"):
        return 3.4
    return 3.0


# --- tiles ----------------------------------------------------------------------------------------------
os.makedirs(os.path.join(SHOTS, "tiles"), exist_ok=True)
for key, o in objs_render.items():
    for other in objs_render.values():
        other.hide_render = other is not o
    focus = (0, -0.2, 0.9) if key.startswith("BoneArrow") else (0, -0.2, 0.8)
    ns["render_view"](os.path.join(SHOTS, "tiles", f"{key}.png"), focus, 59, 30, res=(440, 440),
                      ortho_scale=tile_scale(key))

if not TILES_ONLY:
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
    sprite_keys = [k for k in objs_render if k.endswith(("_Idle", "_Walk_00", "_Attack_01", "_Cast_01", "_Shoot_00",
                                                         "_Spit_01"))] + ["ref_Knight"]
    for rot in (0, 180):
        for key in sprite_keys:
            o = objs_render[key]
            for other in objs_render.values():
                other.hide_render = other is not o
            o.rotation_euler.z = math.radians(rot)
            ns["render_view"](os.path.join(SHOTS, "sprites", f"{key}_{rot}.png"), (0, 0, 0), 59, 30,
                              res=(480, 480), ortho_scale=4.0, film_alpha=True)
            o.rotation_euler.z = 0
    floor.is_shadow_catcher = False
    scene.render.engine = "BLENDER_EEVEE"
for o in objs_render.values():
    o.hide_render = False


# --- export ---------------------------------------------------------------------------------------------
def mtl_text(png, sfx):
    return ("# ProjectB Voxel Model (map-2 enemies, Sprint 22.5a3)\n\n"
            f"newmtl palette{sfx}\nillum 1\nKa 0.000 0.000 0.000\nKd 1.000 1.000 1.000\nKs 0.000 0.000 0.000\n"
            f"map_Kd ../{png}\n\n"
            f"newmtl palette_glow{sfx}\nillum 1\nKa 0.000 0.000 0.000\nKd 1.000 1.000 1.000\nKs 0.000 0.000 0.000\n"
            f"map_Kd ../{png}\n")


exported = {}
if DO_EXPORT and not TILES_ONLY:
    os.makedirs(OUT, exist_ok=True)
    for name, m in models.items():
        png = OWN_PALETTE.get(name, "map2_enemies.png")
        img = m.palette_image()
        img.filepath_raw = os.path.join(OUT, png)
        img.file_format = "PNG"
        img.save()
        sfx = f"_{name}" if name in OWN_PALETTE else ""
        folder = os.path.join(OUT, name)
        os.makedirs(folder, exist_ok=True)
        for fn in os.listdir(folder):
            if fn.endswith((".obj", ".mtl")):
                os.remove(os.path.join(folder, fn))
        exported[name] = []
        for part in m.parts:
            key = f"{name}_{part.name}"
            o = objs[key]
            saved = o.location.copy()
            o.location = (0, 0, 0)
            bpy.ops.object.select_all(action="DESELECT")
            o.select_set(True)
            bpy.context.view_layer.objects.active = o
            bpy.ops.wm.obj_export(filepath=os.path.join(folder, f"{key}.obj"), export_selected_objects=True,
                                  export_materials=True, export_uv=True, export_normals=True,
                                  forward_axis="NEGATIVE_Z", up_axis="Y")
            o.location = saved
            with open(os.path.join(folder, f"{key}.mtl"), "w", encoding="utf-8") as f:
                f.write(mtl_text(png, sfx))
            exported[name].append(key)
    if ONLY is None:
        with open(os.path.join(OUT, "stats.json"), "w", encoding="utf-8") as f:
            json.dump({"voxel_m": VOXEL, "note": "x = width (right +), y = depth (front -), z = height; "
                                                 "Unity: width = x, height = y, depth = z (front +Z)",
                       "meshes": stats}, f, indent=2)

        # --- Map2Enemies.blend: finals laid out by model / frame, the A/B variants in their own collection ----
        vmodels = mns["build_models"]()
        for i, (vname, vm) in enumerate(vmodels.items()):
            vm.build(collection_name=f"Variant_{vname}")
            if vname.startswith("ToxicSlime"):
                own_materials(bpy.data.objects[f"{vname}_Idle"], vm, vname)
            bpy.data.objects[f"{vname}_Idle"].location = (-12 + i * 2.2, 9.0, 0)
        for r, (name, m) in enumerate(models.items()):
            for c, part in enumerate(m.parts):
                objs[f"{name}_{part.name}"].location = (-8 + c * 2.6, -r * 3.0, 0.9 if name == "BoneArrow" else 0)
        knight.location = (-11, 0, 0)
        for tname, src in (("voxel_boss_builder.py", builder_src), ("slimes.py", slimes_src),
                           ("map2_enemies.py", variants_src), ("map2_final.py", final_src)):
            t = bpy.data.texts.get(tname) or bpy.data.texts.new(tname)
            t.clear()
            t.write(src)
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(MAP2, "Map2Enemies.blend"), compress=True)

print("FINAL_RESULT", json.dumps({k: v["size_m"] for k, v in stats.items()}))

# Sprint 22.5b3. Builds the author's Ice Waste picks with all frames (map3_final.py), renders one tile per frame
# from the game camera, transparent game-scale sprites for the sheet, exports OBJ + MTL into
# ArtSources/Blender/enemies/Map3/export_final/<Name>/ (shared palette export_final/map3_enemies.png; the frost slime
# has its own export_final/frost_slime.png), writes export_final/stats.json and saves Map3Enemies.blend
# (finals + the A/B variants as source collections). Nothing goes into Unity from here.
#
#   blender -b --python ArtSources/Blender/enemies/Map3/tools/map3_final_finalize.py -- [--no-export] [--tiles-only]
#                                                                                       [--only Name,Name]
import json
import math
import os
import sys

import bpy

REPO = os.path.normpath(r"D:/UnityProjects/ProjectB")
SRC = os.path.join(REPO, "ArtSources", "Blender")
MAP3 = os.path.join(SRC, "enemies", "Map3")
OUT = os.path.join(MAP3, "export_final")
SHOTS = os.path.join(REPO, "Screenshots", "Sprint22", "enemies_map3", "final")
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
DO_EXPORT = "--no-export" not in argv
TILES_ONLY = "--tiles-only" in argv
ONLY = argv[argv.index("--only") + 1].split(",") if "--only" in argv else None
VOXEL = 0.1
OWN_PALETTE = {"FrostSlime": "frost_slime.png"}   # models not on the shared MAP3 palette

ns = {}
exec(open(os.path.join(SRC, "enemies", "Map1", "tools", "stage.py"), encoding="utf-8").read(), ns)
ns["FLOOR_SRGB"] = (0.19, 0.24, 0.32)
ns["reset_scene"]()
builder_src = open(os.path.join(SRC, "voxel_boss_builder.py"), encoding="utf-8").read()
slimes_src = open(os.path.join(SRC, "enemies", "slimes.py"), encoding="utf-8").read()
variants_src = open(os.path.join(MAP3, "map3_enemies.py"), encoding="utf-8").read()
final_src = open(os.path.join(MAP3, "map3_final.py"), encoding="utf-8").read()
mns = {}
exec(builder_src, mns)
exec(slimes_src, mns)
exec(variants_src, mns)
exec(final_src, mns)
models = mns["build_final_models"](ONLY)


def bind_palette_image(mat, img):
    for n in mat.node_tree.nodes:
        if n.type == "TEX_IMAGE":
            n.image = img
            n.interpolation = "Closest"


def own_materials(o, m, suffix):
    """The builder shares "palette" / "palette_glow" between models: a model on another palette gets copies
    named palette_<suffix> / palette_glow_<suffix> bound to its own image."""
    me = o.data
    for i, mat in enumerate(me.materials):
        if mat.name.endswith(f"_{suffix}"):
            continue
        copy = bpy.data.materials.get(f"{mat.name}_{suffix}")
        if copy is None:
            copy = mat.copy()
            copy.name = f"{mat.name}_{suffix}"
            bind_palette_image(copy, m.palette_image())
        me.materials[i] = copy


objs = {}      # "<Name>_<Part>" -> object
stats = {}
shared_pal_img = None
for name, m in models.items():
    m.build(collection_name=f"Final_{name}")
    for part in m.parts:
        key = f"{name}_{part.name}"
        o = bpy.data.objects[key]
        objs[key] = o
        if name in OWN_PALETTE:
            own_materials(o, m, name)
        else:
            shared_pal_img = m.palette_image()
        xs = [q[0] for q in part.vox]
        ys = [q[1] for q in part.vox]
        zs = [q[2] for q in part.vox]
        entry = {
            "size_m": [round((max(xs) + 1 - min(xs)) * VOXEL, 2), round((max(ys) + 1 - min(ys)) * VOXEL, 2),
                       round((max(zs) + 1 - min(zs)) * VOXEL, 2)],
            "x_m": [round(min(xs) * VOXEL, 2), round((max(xs) + 1) * VOXEL, 2)],
            "y_front_back_m": [round(min(ys) * VOXEL, 2), round((max(ys) + 1) * VOXEL, 2)],
            "z_m": [round(min(zs) * VOXEL, 2), round((max(zs) + 1) * VOXEL, 2)],
            "voxels": len(part.vox),
            "quads": len(o.data.polygons),
            "submeshes": sorted({pp.material_index for pp in o.data.polygons}),
        }
        if part.name == "Nose":
            px, py, pz = part.pivot
            entry["pivot_blender_m"] = [round(px * VOXEL, 3), round(py * VOXEL, 3), round(pz * VOXEL, 3)]
            entry["pivot_unity_m"] = [round(-px * VOXEL, 3), round(pz * VOXEL, 3), round(-py * VOXEL, 3)]
        stats[key] = entry

if shared_pal_img is not None:
    for mat_name in ("palette", "palette_glow"):
        mat = bpy.data.materials.get(mat_name)
        if mat:
            bind_palette_image(mat, shared_pal_img)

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
    if k == "SnowmanArcher_Nose":
        o.location = (0.0, -0.3, 1.4)
    elif k.startswith("Carrot"):
        o.location = (0.0, 0.0, 0.9)
    else:
        o.location = (0.0, 0.0, 0.0)


def tile_scale(key):
    if key.startswith("Carrot"):
        return 1.6
    if key.startswith("IceGolem_Shell") or key.startswith("IceMage"):
        return 3.4
    return 3.0


nose_obj = objs_render.get("SnowmanArcher_Nose")


def set_solo_with_nose(target_key):
    for other_key, other in objs_render.items():
        other.hide_render = other is not objs_render[target_key]
    if nose_obj is not None and target_key.startswith("SnowmanArcher_") and target_key != "SnowmanArcher_Nose":
        # Shoot_01 is the release frame where the carrot nose has flown off.
        nose_obj.hide_render = (target_key == "SnowmanArcher_Shoot_01")


# --- tiles ----------------------------------------------------------------------------------------------
os.makedirs(os.path.join(SHOTS, "tiles"), exist_ok=True)
for key, o in objs_render.items():
    if key == "SnowmanArcher_Nose":
        continue
    set_solo_with_nose(key)
    focus = (0, -0.2, 0.9) if key.startswith("Carrot") else (0, -0.2, 0.8)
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
                                                         "_Shoot_01"))] + ["Carrot_Carrot", "ref_Knight"]
    for rot in (0, 180):
        rad = math.radians(rot)
        for key in sprite_keys:
            if key not in objs_render:
                continue
            o = objs_render[key]
            set_solo_with_nose(key)
            o.rotation_euler.z = rad
            if nose_obj is not None and not nose_obj.hide_render:
                nose_obj.location = (0.0, -0.3 * math.cos(rad), 1.4)
                nose_obj.rotation_euler.z = rad
            ns["render_view"](os.path.join(SHOTS, "sprites", f"{key}_{rot}.png"), (0, 0, 0), 59, 30,
                              res=(480, 480), ortho_scale=4.0, film_alpha=True)
            o.rotation_euler.z = 0
            if nose_obj is not None:
                nose_obj.location = (0.0, -0.3, 1.4)
                nose_obj.rotation_euler.z = 0
    floor.is_shadow_catcher = False
    scene.render.engine = "BLENDER_EEVEE"

for o in objs_render.values():
    o.hide_render = False


# --- export ---------------------------------------------------------------------------------------------
def mtl_text(png, sfx, has_glow):
    lines = [
        "# ProjectB Voxel Model (map-3 enemies, Sprint 22.5b3)\n",
        f"newmtl palette{sfx}\nillum 1\nKa 0.000 0.000 0.000\nKd 1.000 1.000 1.000\nKs 0.000 0.000 0.000\n",
        f"map_Kd ../{png}\n",
    ]
    if has_glow:
        lines += [
            f"\nnewmtl palette_glow{sfx}\nillum 1\nKa 0.000 0.000 0.000\nKd 1.000 1.000 1.000\nKs 0.000 0.000 0.000\n",
            f"map_Kd ../{png}\n",
        ]
    return "".join(lines)


exported = {}
if DO_EXPORT and not TILES_ONLY:
    os.makedirs(OUT, exist_ok=True)
    for name, m in models.items():
        png = OWN_PALETTE.get(name, "map3_enemies.png")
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
            saved_loc = o.location.copy()
            saved_rot = o.rotation_euler.copy()
            o.location = (0, 0, 0)
            o.rotation_euler = (0, 0, 0)
            bpy.ops.object.select_all(action="DESELECT")
            o.select_set(True)
            bpy.context.view_layer.objects.active = o
            bpy.ops.wm.obj_export(filepath=os.path.join(folder, f"{key}.obj"), export_selected_objects=True,
                                  export_materials=True, export_uv=True, export_normals=True,
                                  forward_axis="NEGATIVE_Z", up_axis="Y")
            o.location = saved_loc
            o.rotation_euler = saved_rot
            has_glow = 1 in stats[key]["submeshes"]
            with open(os.path.join(folder, f"{key}.mtl"), "w", encoding="utf-8") as f:
                f.write(mtl_text(png, sfx, has_glow))
            exported[name].append(key)
    if ONLY is None:
        with open(os.path.join(OUT, "stats.json"), "w", encoding="utf-8") as f:
            json.dump({"voxel_m": VOXEL, "note": "x = width (right +), y = depth (front -), z = height; "
                                                 "Unity: width = x, height = y, depth = z (front +Z)",
                       "meshes": stats}, f, indent=2)

        # --- Map3Enemies.blend: finals laid out by model / frame, the A/B variants in their own collections ---
        vmodels = mns["build_models"]()
        for i, (vname, vm) in enumerate(vmodels.items()):
            vm.build(collection_name=f"Variant_{vname}")
            v_objs = [bpy.data.objects[f"{vname}_{p.name}"] for p in vm.parts]
            if vname.startswith("FrostSlime"):
                for vo in v_objs:
                    own_materials(vo, vm, vname)
            v_root = v_objs[0]
            for vp, vchild in zip(vm.parts[1:], v_objs[1:]):
                vchild.parent = v_root
                vchild.matrix_parent_inverse.identity()
                vchild.location = tuple(c * VOXEL for c in vp.pivot)
            v_root.location = (-14 + i * 2.2, 9.0, 0)
        if shared_pal_img is not None:
            for mat_name in ("palette", "palette_glow"):
                mat = bpy.data.materials.get(mat_name)
                if mat:
                    bind_palette_image(mat, shared_pal_img)

        for r, (name, m) in enumerate(models.items()):
            for c, part in enumerate(m.parts):
                o = objs[f"{name}_{part.name}"]
                if part.name == "Nose":
                    o.location = (-8, -r * 3.0 - 0.3, 1.4)
                else:
                    o.location = (-8 + c * 2.6, -r * 3.0, 0.9 if name == "Carrot" else 0)
        knight.location = (-11, 0, 0)
        for tname, src in (("voxel_boss_builder.py", builder_src), ("slimes.py", slimes_src),
                           ("map3_enemies.py", variants_src), ("map3_final.py", final_src)):
            t = bpy.data.texts.get(tname) or bpy.data.texts.new(tname)
            t.clear()
            t.write(src)
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(MAP3, "Map3Enemies.blend"), compress=True)

print("FINAL_RESULT", json.dumps({k: v["size_m"] for k, v in stats.items()}))

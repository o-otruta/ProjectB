# 21.20f. Builds Dragon Whelp v2 in a fresh Blender file, renders previews as the game camera sees it (the dragon
# 3.3 m over a dark floor, next to a 1.8 m Knight-sized box), and with --export writes the OBJ parts into Unity, the
# palette next to this script (copy it into Assets/_VoxelModels/DragonWhelp/AbilityPalette.asset, which the dragon
# materials use) and saves ArtSources/Blender/DragonWhelp.blend.
#
#   blender --background --factory-startup --python dragon_whelp_v2_build.py -- <preview_dir> [--export]
import math
import os
import sys

import bpy

R = os.path.normpath(r"D:/UnityProjects/ProjectB/ArtSources/Blender")
U = os.path.normpath(r"D:/UnityProjects/ProjectB/Assets/_VoxelModels/DragonWhelp")
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
PREVIEW_DIR = argv[0] if argv else os.path.join(R, "preview")
DO_EXPORT = "--export" in argv
FLIGHT_HEIGHT = 3.3

bpy.ops.wm.read_homefile(use_empty=True)
ns = {}
exec(open(os.path.join(R, "voxel_boss_builder.py"), encoding="utf-8").read(), ns)
exec(open(os.path.join(R, "abilities", "dragon_whelp_v2.py"), encoding="utf-8").read(), ns)
ns["VOXEL"] = ns["MODEL_VOXEL"]
model = ns["build_model"]()
report = model.build()
print("DRAGON", report, model.stats())

objs = {p.name: bpy.data.objects[f"DragonWhelp_{p.name}"] for p in model.parts}
for o in objs.values():
    for mat in o.data.materials:
        for n in mat.node_tree.nodes:
            if n.type == "TEX_IMAGE":
                n.interpolation = "Closest"


def export():
    os.makedirs(U, exist_ok=True)
    img = model.palette_image()
    img.filepath_raw = os.path.join(R, "abilities", "dragon_whelp_palette.png")
    img.file_format = "PNG"
    img.save()
    for name, obj in objs.items():
        saved = obj.location.copy()
        obj.location = (0.0, 0.0, 0.0)
        bpy.ops.object.select_all(action="DESELECT")
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.wm.obj_export(filepath=os.path.join(U, f"DragonWhelp_{name}.obj"), export_selected_objects=True,
                              export_materials=True, export_uv=True, export_normals=True,
                              forward_axis="NEGATIVE_Z", up_axis="Y")
        obj.location = saved
        # Unity splits the palette / glow submeshes by the material groups; the prefab assigns the materials, so
        # the .mtl keeps only the names (no texture maps with absolute paths).
        mtl = os.path.join(U, f"DragonWhelp_{name}.mtl")
        with open(mtl, encoding="utf-8") as f:
            names = [ln.split()[1] for ln in f if ln.startswith("newmtl ")]
        with open(mtl, "w", encoding="utf-8", newline="\n") as f:
            f.write("".join(f"newmtl {n}\nKd 1.000000 1.000000 1.000000\n\n" for n in names))
    vx = ns["VOXEL"]
    body = model.part("Body")
    for part in model.parts:
        if part.parent:
            d = [part.pivot[i] - body.pivot[i] for i in range(3)]
            print("RIG", part.name, "unity localPosition", [round(-d[0] * vx, 4), round(d[2] * vx, 4), round(-d[1] * vx, 4)])


if DO_EXPORT:
    export()

# --- previews -----------------------------------------------------------------------------------------------------
scene = bpy.context.scene
for name, obj in objs.items():
    obj.location.z += FLIGHT_HEIGHT - 6 * ns["VOXEL"]
root = bpy.data.objects.new("DragonRoot", None)
scene.collection.objects.link(root)
body_obj = objs["Body"]
for name, obj in objs.items():
    obj.parent = root
root.location = (0.0, 0.0, 0.0)

floor_mat = bpy.data.materials.new("floor")
floor_mat.use_nodes = True
floor_mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.035, 0.05, 0.07, 1)
bpy.ops.mesh.primitive_plane_add(size=40)
bpy.context.active_object.data.materials.append(floor_mat)
hero_mat = bpy.data.materials.new("hero")
hero_mat.use_nodes = True
hero_mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.15, 0.25, 0.6, 1)
bpy.ops.mesh.primitive_cube_add(size=1, location=(2.6, 1.5, 0.9))
bpy.context.active_object.scale = (0.6, 0.4, 1.8)
bpy.context.active_object.data.materials.append(hero_mat)

world = bpy.data.worlds.new("night")
world.use_nodes = True
world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.02, 0.03, 0.06, 1)
world.node_tree.nodes["Background"].inputs["Strength"].default_value = 1.0
scene.world = world
moon = bpy.data.lights.new("moon", "SUN")
moon.energy = 2.2
moon.color = (0.75, 0.82, 1.0)
moon_obj = bpy.data.objects.new("moon", moon)
moon_obj.rotation_euler = (math.radians(40), 0, math.radians(30))
scene.collection.objects.link(moon_obj)
warm = bpy.data.lights.new("warm", "POINT")
warm.energy = 900
warm.color = (1.0, 0.75, 0.45)
warm_obj = bpy.data.objects.new("warm", warm)
warm_obj.location = (3.0, 2.0, 6.0)
scene.collection.objects.link(warm_obj)

scene.render.engine = "BLENDER_EEVEE"
scene.render.resolution_x = 900
scene.render.resolution_y = 600
scene.view_settings.view_transform = "Standard"

cam_data = bpy.data.cameras.new("cam")
cam = bpy.data.objects.new("cam", cam_data)
scene.collection.objects.link(cam)
scene.camera = cam
os.makedirs(PREVIEW_DIR, exist_ok=True)


def shot(name, location, rotation_deg, lens=50.0, ortho=None):
    cam.location = location
    cam.rotation_euler = tuple(math.radians(a) for a in rotation_deg)
    if ortho:
        cam_data.type = "ORTHO"
        cam_data.ortho_scale = ortho
    else:
        cam_data.type = "PERSP"
        cam_data.lens = lens
    scene.render.filepath = os.path.join(PREVIEW_DIR, name + ".png")
    bpy.ops.render.render(write_still=True)


def flap(angle):
    objs["LeftWing"].rotation_euler = (0.0, math.radians(-angle), 0.0)
    objs["RightWing"].rotation_euler = (0.0, math.radians(angle), 0.0)


# Game camera: high and far, looking down about 55 degrees, a narrow lens.
for a, tag in ((0, "mid"), (24, "up"), (-24, "down")):
    flap(a)
    shot(f"dragon_game_{tag}", (0.0, 19.0, 27.0), (35.0, 0.0, 180.0), lens=85.0)
flap(0)
shot("dragon_close_34", (5.5, -5.5, 7.0), (60.0, 0.0, 45.0), lens=50.0)
shot("dragon_top", (0.0, 0.0, 14.0), (0.0, 0.0, 0.0), ortho=3.2)
shot("dragon_side", (9.0, 0.0, FLIGHT_HEIGHT + 0.3), (90.0, 0.0, 90.0), ortho=2.6)

if DO_EXPORT:
    flap(0)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(R, "DragonWhelp.blend"))

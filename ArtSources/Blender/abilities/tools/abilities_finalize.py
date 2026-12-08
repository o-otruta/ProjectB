# Sprint 21.7. Builds the Rain Cloud and the Tar Flask in a fresh Blender file, renders previews on the night floor
# colour (the cloud hovering 3 m above the Knight, the flask next to the Poison Flask), and (DO_EXPORT) exports
# OBJ + palettes into Unity and saves ArtSources/Blender/abilities/RainCloudTarFlask.blend with the scripts
# embedded as text blocks.
#
#   g = {"SHOT_PREFIX": r"D:/UnityProjects/ProjectB/Screenshots/Sprint21/21_7d/blender", "DO_EXPORT": False}
#   exec(open(r"D:/UnityProjects/ProjectB/ArtSources/Blender/abilities/tools/abilities_finalize.py", encoding="utf-8").read(), g)
import math
import os

import bpy
import mathutils

R = os.path.normpath(r"D:/UnityProjects/ProjectB/ArtSources/Blender")
U = os.path.normpath(r"D:/UnityProjects/ProjectB/Assets/_VoxelModels")
EXPORT = {
    # model -> (Unity folder, palette png); every model has its own palette
    "RainCloud": ("RainCloud", "rain_cloud.png"),
    "TarFlask": ("TarFlask", "tar_flask.png"),
}
HOVER_HEIGHT = 3.0   # the cloud's underside above the ground in the previews, as in the game
FLASK_X = 3.2        # where the two flasks stand in the previews


def ctx():
    win = bpy.context.window_manager.windows[0]
    return win, next(a for a in win.screen.areas if a.type == "VIEW_3D")


win, area = ctx()
with bpy.context.temp_override(window=win, area=area):
    bpy.ops.wm.read_homefile(use_empty=True)
ns = {}
builder_src = open(os.path.join(R, "voxel_boss_builder.py"), encoding="utf-8").read()
props_src = open(os.path.join(R, "abilities", "rain_cloud_tar_flask.py"), encoding="utf-8").read()
exec(builder_src, ns)
exec(props_src, ns)
models = ns["build_models"]()
voxel = ns["MODEL_VOXEL"]
stats = {}
for name, m in models.items():
    ns["VOXEL"] = voxel[name]   # the builder reads its module global when it builds, measures and exports
    report = m.build()
    x0, x1, y0, y1, z0, z1 = m.bounds()
    pv = m.parts[0].pivot
    me = bpy.data.objects[f"{name}_Body"].data
    stats[name] = {
        "voxel_m": voxel[name],
        "size_m": m.stats()["size_m"],
        "voxels": report["Body"]["voxels"],
        "quads": report["Body"]["quads"],
        "glow_quads": sum(1 for poly in me.polygons if poly.material_index == 1),
        # Blender axes, relative to the pivot: [x0, x1, y0, y1, z0, z1]
        "bounds_m": [round((b - pv[i // 2]) * voxel[name], 3) for i, b in enumerate((x0, x1, y0, y1, z0, z1))],
    }
    # The builder reuses materials named "palette" / "palette_glow"; give each model its own pair so the
    # next build does not repaint this one with its palette (submesh order stays palette, glow).
    for mname in ("palette", "palette_glow"):
        mat = bpy.data.materials.get(mname)
        if mat is not None:
            mat.name = f"{name}_{mname}"
own_mats = set(bpy.data.materials)
own_images = set(bpy.data.images)
own_meshes = set(bpy.data.meshes)


# --- preview layout ---------------------------------------------------------------------------------------------
win, area = ctx()
scene = bpy.context.scene
cloud = bpy.data.objects["RainCloud_Body"]
flask = bpy.data.objects["TarFlask_Body"]
cloud.location = (0.0, 0.0, HOVER_HEIGHT)
flask_half = stats["TarFlask"]["size_m"][2] * 0.5
flask.location = (FLASK_X, -1.2, flask_half)
for o in (cloud, flask):
    for mat in o.data.materials:
        for n in mat.node_tree.nodes:
            if n.type == "TEX_IMAGE":
                n.interpolation = "Closest"

helpers = []


def import_ref(path, prefix):
    before = set(bpy.data.objects)
    with bpy.context.temp_override(window=win, area=area):
        bpy.ops.wm.obj_import(filepath=path, forward_axis="NEGATIVE_Z", up_axis="Y")
    obj = next(o for o in bpy.data.objects if o not in before)
    for mat in obj.data.materials:
        # The old models also call their materials "palette" / "palette_glow".
        mat.name = f"{prefix}_{mat.name}"
        for n in mat.node_tree.nodes:
            if n.type == "TEX_IMAGE":
                n.interpolation = "Closest"
    helpers.append(obj)
    return obj


kn = import_ref(os.path.join(U, "Knight", "Knight_Idle.obj"), "RefKnight")
kn.location = (-0.5, -0.9, 0.0)
kn2 = kn.copy()
scene.collection.objects.link(kn2)
kn2.location = (FLASK_X - 1.3, -1.2, 0.0)
helpers.append(kn2)
pf = import_ref(os.path.join(U, "PoisonFlask", "PoisonFlask.obj"), "RefPoison")
pf_min_z = min(v.co.z for v in pf.data.vertices)
pf.location = (FLASK_X + 0.6, -1.2, -pf_min_z)

bpy.ops.mesh.primitive_plane_add(size=60, location=(0, 0, 0))
g = next(o for o in bpy.data.objects if o.name.startswith("Plane"))
g.name = "PreviewGround"
gm = bpy.data.materials.new("PreviewGroundMat")
gm.use_nodes = True
# Dusk groundBase (0.20, 0.27, 0.29) sRGB -> linear.
gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.033, 0.06, 0.069, 1)
g.data.materials.append(gm)
helpers.append(g)

ld = bpy.data.lights.new("PreviewSun", "SUN")
ld.energy = 2.6
ld.color = (0.86, 0.9, 1.0)
sun = bpy.data.objects.new("PreviewSun", ld)
scene.collection.objects.link(sun)
sun.rotation_euler = (math.radians(40), 0, math.radians(-30))
helpers.append(sun)

cd = bpy.data.cameras.new("PreviewCam")
cam = bpy.data.objects.new("PreviewCam", cd)
scene.collection.objects.link(cam)
cam.data.lens_unit = "FOV"
cam.data.angle = math.radians(34)
scene.camera = cam
helpers.append(cam)

world = scene.world or bpy.data.worlds.new("World")
scene.world = world
world.use_nodes = True
world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.13, 0.17, 0.28, 1)
world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.7

scene.render.engine = "BLENDER_EEVEE"
scene.render.resolution_x = 1800
scene.render.resolution_y = 1100
scene.view_settings.view_transform = "Standard"
try:
    scene.eevee.use_bloom = True
except AttributeError:
    pass

shots = {}
cloud_focus = mathutils.Vector((0.6, 0.0, 1.9))
flask_focus = mathutils.Vector((FLASK_X + 0.3, -1.2, 0.3))
for shot, focus, elev, azim, dist in (
        ("game", cloud_focus, 55, 0, 15.0),
        ("front", cloud_focus, 10, 0, 14.0),
        ("top", mathutils.Vector((0.0, 0.0, HOVER_HEIGHT)), 89.9, 0, 9.5),
        ("below", mathutils.Vector((0.0, 0.0, HOVER_HEIGHT)), -35, 0, 9.0),
        ("flask_game", flask_focus, 55, 0, 2.6),
        ("flask_front", flask_focus, 10, 0, 2.4),
        ("flask_back", flask_focus, 30, 180, 2.4),
):
    e, a = math.radians(elev), math.radians(azim)
    cam.location = focus + mathutils.Vector((math.sin(a) * math.cos(e) * dist, -math.cos(a) * math.cos(e) * dist,
                                             math.sin(e) * dist))
    cam.rotation_euler = (focus - cam.location).to_track_quat("-Z", "Y").to_euler()
    g.hide_render = shot == "below"
    scene.render.filepath = SHOT_PREFIX + "_" + shot + ".png"
    with bpy.context.temp_override(window=win, area=area):
        bpy.ops.render.render(write_still=True)
    shots[shot] = scene.render.filepath

for o in helpers:
    bpy.data.objects.remove(o)
for coll, own in ((bpy.data.meshes, own_meshes), (bpy.data.materials, own_mats), (bpy.data.images, own_images)):
    for block in list(coll):
        if block not in own and block.users == 0:
            coll.remove(block)

exported = []
if DO_EXPORT:
    for name, m in models.items():
        ns["VOXEL"] = voxel[name]
        folder, png = EXPORT[name]
        out = os.path.join(U, folder)
        m.export(out, png)
        rig = os.path.join(out, f"{name}_rig.json")
        if os.path.exists(rig):
            os.remove(rig)  # single-part static props, no rig
        exported.append(name)
    for tname, src in (("voxel_boss_builder.py", builder_src), ("rain_cloud_tar_flask.py", props_src)):
        t = bpy.data.texts.get(tname) or bpy.data.texts.new(tname)
        t.clear()
        t.write(src)
    cloud.location = (0.0, 0.0, HOVER_HEIGHT)
    flask.location = (FLASK_X, 0.0, flask_half)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(R, "abilities", "RainCloudTarFlask.blend"), compress=True)

result = {"stats": stats, "shots": shots, "exported": exported}

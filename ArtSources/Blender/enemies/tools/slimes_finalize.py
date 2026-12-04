# Sprint 20.3. Builds the slime family in a fresh Blender file, renders previews next to the Knight on the night
# floor colour, and (DO_EXPORT) exports OBJ frames + palettes into Unity and saves ArtSources/Blender/Slimes.blend
# with the scripts embedded as text blocks.
#
#   g = {"SHOT_PREFIX": r"D:/UnityProjects/ProjectB/Screenshots/Sprint20/20_3_slimes/blender", "DO_EXPORT": False}
#   exec(open(r"D:/UnityProjects/ProjectB/ArtSources/Blender/enemies/tools/slimes_finalize.py", encoding="utf-8").read(), g)
import math
import os

import bpy
import mathutils

R = os.path.normpath(r"D:/UnityProjects/ProjectB/ArtSources/Blender")
U = os.path.normpath(r"D:/UnityProjects/ProjectB/Assets/_VoxelModels")
EXPORT = {
    # model -> (Unity folder, palette png)
    "Slime": ("Slime", "slime.png"),
    "BombSlime": ("BombSlime", "bomb_slime.png"),
    "SplitterSlime": ("SplitterSlime", "splitter_slime.png"),
    "SplitSlimelet": ("SplitSlimelet", "split_slimelet.png"),
}


def ctx():
    win = bpy.context.window_manager.windows[0]
    return win, next(a for a in win.screen.areas if a.type == "VIEW_3D")


win, area = ctx()
with bpy.context.temp_override(window=win, area=area):
    bpy.ops.wm.read_homefile(use_empty=True)
ns = {}
builder_src = open(os.path.join(R, "voxel_boss_builder.py"), encoding="utf-8").read()
slimes_src = open(os.path.join(R, "enemies", "slimes.py"), encoding="utf-8").read()
exec(builder_src, ns)
exec(slimes_src, ns)
models = ns["build_models"]()
stats = {}
for name, m in models.items():
    m.build()
    stats[name] = m.stats()
    # The builder reuses materials named "palette" / "palette_glow"; give each model its own pair so the
    # next build does not repaint this one with its palette (submesh order stays palette, glow).
    for mname in ("palette", "palette_glow"):
        mat = bpy.data.materials.get(mname)
        if mat is not None:
            mat.name = f"{name}_{mname}"


# --- preview layout: one row per model, frames left to right ---------------------------------------------
win, area = ctx()
scene = bpy.context.scene
row_y = {"BombSlime": -2.4, "Slime": 0.0, "SplitterSlime": 2.6, "SplitSlimelet": 4.8}
for name, m in models.items():
    for i, part in enumerate(m.parts):
        o = bpy.data.objects[f"{name}_{part.name}"]
        o.location = (-4.0 + i * 1.9, row_y[name], 0.0)
        for mat in o.data.materials:
            for n in mat.node_tree.nodes:
                if n.type == "TEX_IMAGE":
                    n.interpolation = "Closest"

helpers = []
with bpy.context.temp_override(window=win, area=area):
    bpy.ops.wm.obj_import(filepath=os.path.join(U, "Knight", "Knight_Idle.obj"), forward_axis="NEGATIVE_Z", up_axis="Y")
kn = next(o for o in bpy.data.objects if o.name.startswith("Knight_Idle"))
kn.location = (-6.4, 0.0, 0.0)
helpers.append(kn)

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
focus = mathutils.Vector((-1.4, 1.2, 0.3))
for shot, elev, dist in (("game", 55, 19.0), ("front", 12, 17.0)):
    e = math.radians(elev)
    cam.location = focus + mathutils.Vector((0, -math.cos(e) * dist, math.sin(e) * dist))
    cam.rotation_euler = (focus - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = SHOT_PREFIX + "_" + shot + ".png"
    with bpy.context.temp_override(window=win, area=area):
        bpy.ops.render.render(write_still=True)
    shots[shot] = scene.render.filepath

for o in helpers:
    bpy.data.objects.remove(o)

exported = []
if DO_EXPORT:
    for name, m in models.items():
        folder, png = EXPORT[name]
        out = os.path.join(U, folder)
        m.export(out, png)
        rig = os.path.join(out, f"{name}_rig.json")
        if os.path.exists(rig):
            os.remove(rig)  # single-part flipbook frames, no rig
        exported.append(name)
    for tname, src in (("voxel_boss_builder.py", builder_src), ("slimes.py", slimes_src)):
        t = bpy.data.texts.get(tname) or bpy.data.texts.new(tname)
        t.clear()
        t.write(src)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(R, "Slimes.blend"), compress=True)

result = {"stats": stats, "shots": shots, "exported": exported}

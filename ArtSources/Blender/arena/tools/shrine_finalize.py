# Challenge Shrine v2. Builds the shrine in a fresh Blender file, renders previews next to the Knight on the night
# floor colour (glow parts tinted with the idle arcane violet), and (DO_EXPORT) exports one OBJ per part + the palette
# into Unity and saves ArtSources/Blender/ChallengeShrineV2.blend with the scripts embedded as text blocks.
#
#   g = {"SHOT_PREFIX": r"D:/UnityProjects/ProjectB/Screenshots/Shrine/blender", "DO_EXPORT": False}
#   exec(open(r"D:/UnityProjects/ProjectB/ArtSources/Blender/arena/tools/shrine_finalize.py", encoding="utf-8").read(), g)
import math
import os

import bpy
import mathutils

R = os.path.normpath(r"D:/UnityProjects/ProjectB/ArtSources/Blender")
U = os.path.normpath(r"D:/UnityProjects/ProjectB/Assets/_VoxelModels")
OUT_FOLDER = "ChallengeShrine"
PALETTE_PNG = "challenge_shrine.png"
PREVIEW_TINT = (0.55, 0.28, 1.0, 1.0)  # idle arcane violet (ChallengeShrine.idleGlowColor)


def ctx():
    win = bpy.context.window_manager.windows[0]
    return win, next(a for a in win.screen.areas if a.type == "VIEW_3D")


win, area = ctx()
with bpy.context.temp_override(window=win, area=area):
    bpy.ops.wm.read_homefile(use_empty=True)
ns = {}
builder_src = open(os.path.join(R, "voxel_boss_builder.py"), encoding="utf-8").read()
shrine_src = open(os.path.join(R, "arena", "shrine.py"), encoding="utf-8").read()
exec(builder_src, ns)
exec(shrine_src, ns)
model = ns["build_models"]()["ChallengeShrine"]
model.build()
stats = model.stats()
parts = {p.name: len(p.vox) for p in model.parts}

# --- preview: tint the glow material (preview only; Unity tints at runtime) ------------------------------
glow = bpy.data.materials["palette_glow"]
nt = glow.node_tree
bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
tex = next(n for n in nt.nodes if n.type == "TEX_IMAGE")
mix = nt.nodes.new("ShaderNodeMix")
mix.data_type = "RGBA"
mix.blend_type = "MULTIPLY"
mix.inputs["Factor"].default_value = 1.0
mix.inputs["B"].default_value = PREVIEW_TINT
nt.links.new(tex.outputs["Color"], mix.inputs["A"])
nt.links.new(mix.outputs["Result"], bsdf.inputs["Base Color"])
nt.links.new(mix.outputs["Result"], bsdf.inputs["Emission Color"])
bsdf.inputs["Emission Strength"].default_value = 1.4

win, area = ctx()
scene = bpy.context.scene
helpers = []
with bpy.context.temp_override(window=win, area=area):
    bpy.ops.wm.obj_import(filepath=os.path.join(U, "Knight", "Knight_Idle.obj"), forward_axis="NEGATIVE_Z", up_axis="Y")
kn = next(o for o in bpy.data.objects if o.name.startswith("Knight_Idle"))
kn.location = (-2.9, -0.6, 0.0)
helpers.append(kn)

bpy.ops.mesh.primitive_plane_add(size=60, location=(0, 0, 0))
g = next(o for o in bpy.data.objects if o.name.startswith("Plane"))
g.name = "PreviewGround"
gm = bpy.data.materials.new("PreviewGroundMat")
gm.use_nodes = True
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

pd = bpy.data.lights.new("PreviewGlow", "POINT")
pd.energy = 60
pd.color = PREVIEW_TINT[:3]
pl = bpy.data.objects.new("PreviewGlow", pd)
scene.collection.objects.link(pl)
pl.location = (0, 0, 1.6)
helpers.append(pl)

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
scene.render.resolution_x = 1600
scene.render.resolution_y = 1100
scene.view_settings.view_transform = "Standard"

shots = {}
focus = mathutils.Vector((-0.6, 0.0, 0.9))
for shot, elev, dist in (("game", 55, 10.5), ("front", 14, 9.0)):
    e = math.radians(elev)
    cam.location = focus + mathutils.Vector((0, -math.cos(e) * dist, math.sin(e) * dist))
    cam.rotation_euler = (focus - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = SHOT_PREFIX + "_" + shot + ".png"
    with bpy.context.temp_override(window=win, area=area):
        bpy.ops.render.render(write_still=True)
    shots[shot] = scene.render.filepath

for o in helpers:
    bpy.data.objects.remove(o)

# Back to the plain glow material before export / save.
nt.nodes.remove(mix)
nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
nt.links.new(tex.outputs["Color"], bsdf.inputs["Emission Color"])
bsdf.inputs["Emission Strength"].default_value = 1.8

exported = []
if DO_EXPORT:
    out = os.path.join(U, OUT_FOLDER)
    rig = model.export(out, PALETTE_PNG)
    exported = [p["mesh"] for p in rig["parts"]]
    for tname, src in (("voxel_boss_builder.py", builder_src), ("shrine.py", shrine_src)):
        t = bpy.data.texts.get(tname) or bpy.data.texts.new(tname)
        t.clear()
        t.write(src)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(R, "ChallengeShrineV2.blend"), compress=True)

result = {"stats": stats, "parts": parts, "shots": shots, "exported": exported}

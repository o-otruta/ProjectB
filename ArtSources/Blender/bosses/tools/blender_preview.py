# Sprint 19.6. Blender: renders the built boss next to the Knight from the game camera (~59 deg) and from the front.
# Inputs in the exec namespace: OUT_PREFIX (path without suffix), KNIGHT_X (Knight offset, m). Writes <OUT_PREFIX>_game/_front.png.
import bpy, math, mathutils

scene = bpy.context.scene
win = bpy.context.window_manager.windows[0]
area = next(a for a in win.screen.areas if a.type == "VIEW_3D")

if "Knight_Idle" not in bpy.data.objects:
    with bpy.context.temp_override(window=win, area=area):
        bpy.ops.wm.obj_import(filepath=r"D:\UnityProjects\ProjectB\Assets\_VoxelModels\Knight\Knight_Idle.obj",
                              forward_axis="NEGATIVE_Z", up_axis="Y")
kn = bpy.data.objects["Knight_Idle"]
kn.location = (KNIGHT_X, -1.8, 0)
for m in kn.data.materials:
    if m and m.use_nodes:
        for n in m.node_tree.nodes:
            if n.type == "TEX_IMAGE":
                n.interpolation = "Closest"

if "PreviewGround" not in bpy.data.objects:
    bpy.ops.mesh.primitive_plane_add(size=40, location=(0, 0, 0))
    g = bpy.context.active_object
    g.name = "PreviewGround"
    gm = bpy.data.materials.new("PreviewGroundMat")
    gm.use_nodes = True
    gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.09, 0.16, 0.06, 1)
    g.data.materials.append(gm)

if "PreviewSun" not in bpy.data.objects:
    ld = bpy.data.lights.new("PreviewSun", "SUN")
    ld.energy = 3.5
    sun = bpy.data.objects.new("PreviewSun", ld)
    scene.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(40), 0, math.radians(-30))

if "PreviewCam" not in bpy.data.objects:
    cd = bpy.data.cameras.new("PreviewCam")
    cam = bpy.data.objects.new("PreviewCam", cd)
    scene.collection.objects.link(cam)
cam = bpy.data.objects["PreviewCam"]
cam.data.lens_unit = "FOV"
cam.data.angle = math.radians(36)
scene.camera = cam

world = scene.world or bpy.data.worlds.new("World")
scene.world = world
world.use_nodes = True
world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.05, 0.055, 0.065, 1)
world.node_tree.nodes["Background"].inputs["Strength"].default_value = 1.2

scene.render.engine = "BLENDER_EEVEE"
scene.render.resolution_x = 1080
scene.render.resolution_y = 1080
scene.view_settings.view_transform = "Standard"

shots = {}
focus = mathutils.Vector((0.6, -0.6, 0.0))
for name, elev, dist, fz in (("game", 59, 23.3, 0.0), ("front", 8, 15.0, 3.0)):
    f = focus + mathutils.Vector((0, 0, fz))
    e = math.radians(elev)
    cam.location = f + mathutils.Vector((0, -math.cos(e) * dist, math.sin(e) * dist))
    d = f - cam.location
    cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = OUT_PREFIX + "_" + name + ".png"
    with bpy.context.temp_override(window=win, area=area):
        bpy.ops.render.render(write_still=True)
    shots[name] = scene.render.filepath
result = {"shots": shots, "knight_dims": list(kn.dimensions)}

# Sprint 22.3. Shared preview stage for the map-1 enemy sheet: night floor, cool moon key, warm side light
# (the hero / lantern), game camera at ~59 deg. Runs in Blender (background is fine).
#
#   exec(open(r"D:/UnityProjects/ProjectB/ArtSources/Blender/enemies/Map1/tools/stage.py", encoding="utf-8").read(), ns)
#   ns["setup_stage"](); ns["import_ref"]("Goblin/Goblin_Idle.obj", (x, y, 0)); ns["render_view"](...)
import math
import os

import bpy
import mathutils

REPO = os.path.normpath(r"D:/UnityProjects/ProjectB")
VOXEL_MODELS = os.path.join(REPO, "Assets", "_VoxelModels")

# Night floor: the arena paving reads ~#28374b in game captures (cool slate); sRGB -> linear below.
FLOOR_SRGB = (0.23, 0.27, 0.32)


def srgb_to_linear(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def reset_scene():
    bpy.ops.wm.read_homefile(use_empty=True)


def _closest(obj):
    for mat in obj.data.materials:
        if mat and mat.use_nodes:
            for n in mat.node_tree.nodes:
                if n.type == "TEX_IMAGE":
                    n.interpolation = "Closest"


def import_ref(rel_path, location, rot_z_deg=0.0, name=None):
    """Imports an existing Unity voxel OBJ (read only) back into Blender axes (front = -Y)."""
    before = set(bpy.data.objects)
    bpy.ops.wm.obj_import(filepath=os.path.join(VOXEL_MODELS, rel_path), forward_axis="NEGATIVE_Z", up_axis="Y")
    new = [o for o in bpy.data.objects if o not in before]
    for o in new:
        o.location = location
        # The importer stores the Y-up -> Z-up conversion as a +90 deg X rotation; keep it, add the turn.
        o.rotation_mode = "XYZ"
        o.rotation_euler = (o.rotation_euler.x, 0, math.radians(rot_z_deg))
        if name:
            o.name = name
        _closest(o)
        # Imported palette materials: matte, emissive slot glows like palette_glow.
        for mat in o.data.materials:
            if not mat or not mat.use_nodes:
                continue
            bsdf = next((n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
            tex = next((n for n in mat.node_tree.nodes if n.type == "TEX_IMAGE"), None)
            if bsdf is None:
                continue
            bsdf.inputs["Roughness"].default_value = 0.9
            if "glow" in mat.name.lower() and tex is not None:
                mat.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Emission Color"])
                bsdf.inputs["Emission Strength"].default_value = 1.8
    return new


def setup_stage(floor_size=80.0, warm_from=(-1.0, -0.4)):
    scene = bpy.context.scene
    bpy.ops.mesh.primitive_plane_add(size=floor_size, location=(0, 0, 0))
    g = bpy.context.active_object
    g.name = "StageFloor"
    gm = bpy.data.materials.new("StageFloorMat")
    gm.use_nodes = True
    bsdf = gm.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = tuple(srgb_to_linear(c) for c in FLOOR_SRGB) + (1,)
    bsdf.inputs["Roughness"].default_value = 0.95
    g.data.materials.append(gm)

    # Cool moon key from above-front.
    ld = bpy.data.lights.new("StageMoon", "SUN")
    ld.energy = 2.2
    ld.color = (0.78, 0.86, 1.0)
    ld.angle = math.radians(3)
    moon = bpy.data.objects.new("StageMoon", ld)
    scene.collection.objects.link(moon)
    moon.rotation_euler = (math.radians(38), 0, math.radians(-25))

    # Warm side light (hero / lantern amber), low from the left.
    lw = bpy.data.lights.new("StageWarm", "SUN")
    lw.energy = 1.6
    lw.color = (1.0, 0.72, 0.42)
    warm = bpy.data.objects.new("StageWarm", lw)
    scene.collection.objects.link(warm)
    warm.rotation_euler = (math.radians(68), 0, math.radians(-70))

    world = scene.world or bpy.data.worlds.new("World")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (0.05, 0.07, 0.13, 1)
    bg.inputs["Strength"].default_value = 0.9

    cd = bpy.data.cameras.new("StageCam")
    cam = bpy.data.objects.new("StageCam", cd)
    scene.collection.objects.link(cam)
    scene.camera = cam

    scene.render.engine = "BLENDER_EEVEE"
    # The game tonemaps with URP Neutral; Khronos PBR Neutral keeps glow hues instead of clipping to white.
    for vt in ("Khronos PBR Neutral", "AgX", "Standard"):
        try:
            scene.view_settings.view_transform = vt
            break
        except TypeError:
            continue
    try:
        scene.eevee.taa_render_samples = 32
    except AttributeError:
        pass
    return cam


def render_view(path, focus, elev_deg, dist, res=(1600, 900), fov_deg=None, ortho_scale=None, film_alpha=False):
    """Camera looks at `focus` from the front (-Y) at `elev_deg` above the ground."""
    scene = bpy.context.scene
    cam = scene.camera
    focus = mathutils.Vector(focus)
    e = math.radians(elev_deg)
    cam.location = focus + mathutils.Vector((0, -math.cos(e) * dist, math.sin(e) * dist))
    cam.rotation_euler = (focus - cam.location).to_track_quat("-Z", "Y").to_euler()
    if ortho_scale is not None:
        cam.data.type = "ORTHO"
        cam.data.ortho_scale = ortho_scale
    else:
        cam.data.type = "PERSP"
        cam.data.lens_unit = "FOV"
        cam.data.angle = math.radians(fov_deg or 30)
    cam.data.clip_end = 500
    scene.render.resolution_x, scene.render.resolution_y = res
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = film_alpha
    scene.render.filepath = path
    scene.render.image_settings.file_format = "PNG"
    bpy.ops.render.render(write_still=True)
    return path

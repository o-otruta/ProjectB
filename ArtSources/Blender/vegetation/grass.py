"""Build the Starlit grass library, export its Unity meshes, and render a preview.

Run with Blender in background mode:
    blender --background --python ArtSources/Blender/vegetation/grass.py
"""

import importlib.util
from pathlib import Path
import sys

import bpy
from mathutils import Vector


HERE = Path(__file__).resolve().parent
BUILDER = HERE.parent / "voxel_boss_builder.py"
UNITY = HERE.parents[2] / "Assets/_VoxelModels/Grass"
PALETTE = (
    "#293e36", "#355346", "#487059", "#6b9a7a",  # cool green from root to tip
    "#3b4133", "#575742", "#786b4d", "#9c8864",  # dry grass
    "#5f829c", "#93b8cc", "#c4c6a1",           # blue flower and pale centre
)
VOXEL = 0.05


def load_builder():
    sys.dont_write_bytecode = True
    spec = importlib.util.spec_from_file_location("voxel_boss_builder", BUILDER)
    builder = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(builder)
    builder.VOXEL = VOXEL
    return builder


def blade(part, x, y, height, lean=(0, 0), palette_start=0):
    """A tapered blade with a connected step and four bands of colour."""
    dx, dy = lean
    bend = height - 2
    for z in range(height):
        color = palette_start + min(3, z * 4 // height)
        if z <= bend:
            part.box(x, x, y, y, z, z, color)
        if z >= bend:
            part.box(x + dx, x + dx, y + dy, y + dy, z, z, color)


def build_grass(builder):
    model = builder.VoxelModel("Grass", PALETTE)
    tuft = model.add(builder.Part("Tuft", (0.5, 0.5, 0)))
    blade(tuft, -2, 0, 5, (-1, 0))
    blade(tuft, 0, 0, 6, (0, -1))
    blade(tuft, 2, 0, 4, (1, 0))
    tuft.box(-2, 2, 0, 1, 0, 0, 0)

    reeds = model.add(builder.Part("Reeds", (0.5, 0.5, 0)))
    blade(reeds, -1, 0, 8, (-1, 0))
    blade(reeds, 1, 0, 9, (1, 0))
    blade(reeds, 0, 2, 7, (0, 1))
    reeds.box(-1, 1, 0, 0, 0, 1, 0)
    reeds.box(0, 0, 0, 2, 0, 0, 0)

    clover = model.add(builder.Part("Clover", (0.5, 0.5, 0)))
    clover.box(0, 0, 0, 0, 0, 1, 0)
    clover.box(-1, 1, -1, 1, 2, 2, 1)
    clover.box(-3, -1, -1, 0, 3, 3, 2)
    clover.box(1, 3, -1, 0, 3, 3, 2)
    clover.box(-1, 1, 1, 3, 3, 3, 2)
    clover.box(-2, -2, -1, 0, 4, 4, 3)
    clover.box(2, 2, -1, 0, 4, 4, 3)
    clover.box(0, 0, 2, 3, 4, 4, 3)
    clover.box(0, 0, -3, 0, 0, 0, 0)
    clover.box(0, 0, -3, -2, 1, 1, 2)

    blossom = model.add(builder.Part("Blossom", (0.5, 0.5, 0)))
    blade(blossom, -2, 0, 5, (-1, 0))
    blossom.box(1, 3, 0, 0, 0, 0, 0)
    blossom.box(2, 3, 0, 0, 1, 1, 2)
    blade(blossom, 0, 0, 7)
    blossom.box(-1, 1, 0, 0, 6, 6, 8)
    blossom.box(0, 0, -1, 1, 6, 6, 8)
    blossom.box(-1, 1, 0, 0, 7, 7, 9)
    blossom.box(0, 0, 0, 0, 7, 7, 10)

    dry = model.add(builder.Part("Dry", (0.5, 0.5, 0)))
    blade(dry, -2, 0, 6, (-1, 0), 4)
    blade(dry, 0, 0, 8, (0, -1), 4)
    blade(dry, 2, 1, 5, (1, 0), 4)
    dry.box(-2, 2, 0, 0, 0, 0, 4)
    dry.box(2, 2, 0, 1, 0, 0, 4)
    return model


def export_meshes(model):
    image = model.palette_image()
    image.filepath_raw = str(UNITY / "grass_starlit.png")
    image.file_format = "PNG"
    image.save()
    image.pack()
    (UNITY / "grass_starlit.mtl").write_text(
        "newmtl palette\nillum 1\nKd 1 1 1\nmap_Kd grass_starlit.png\n", encoding="utf-8"
    )
    bpy.ops.object.select_all(action="DESELECT")
    for part in model.parts:
        obj = bpy.data.objects[f"{model.name}_{part.name}"]
        top = max(vertex.co.z for vertex in obj.data.vertices)
        uv = obj.data.uv_layers.active.data
        # V is free in the one-pixel palette. It stores a per-mesh bend weight without an extra stream.
        for loop in obj.data.loops:
            height = obj.data.vertices[loop.vertex_index].co.z
            uv[loop.index].uv.y = max(0.0, height / top)
        obj.location = (0, 0, 0)
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        path = UNITY / (obj.name + ".obj")
        bpy.ops.wm.obj_export(
            filepath=str(path), export_selected_objects=True, export_materials=False, export_uv=True,
            export_normals=True, forward_axis="NEGATIVE_Z", up_axis="Y",
        )
        obj.select_set(False)
        lines = path.read_text(encoding="utf-8").splitlines()
        lines.insert(next(i for i, line in enumerate(lines) if line.startswith("f ")), "usemtl palette")
        path.write_text("mtllib grass_starlit.mtl\n" + "\n".join(lines) + "\n", encoding="utf-8")


def preview(model):
    scene = bpy.context.scene
    for i, part in enumerate(model.parts):
        bpy.data.objects[f"{model.name}_{part.name}"].location.x = (i - 2) * 0.72
    bpy.ops.mesh.primitive_plane_add(size=30)
    ground = bpy.context.object
    ground.name = "Starlit Preview Ground"
    material = bpy.data.materials.new("Night Moss")
    material.use_nodes = True
    material.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.027, 0.041, 0.035, 1)
    ground.data.materials.append(material)

    def add_aimed(data, position, focus):
        obj = bpy.data.objects.new(data.name, data)
        scene.collection.objects.link(obj)
        obj.location = position
        obj.rotation_euler = (Vector(focus) - obj.location).to_track_quat("-Z", "Y").to_euler()
        return obj

    key = bpy.data.lights.new("Moonlight", "AREA")
    key.energy, key.size, key.color = 155, 3, (0.68, 0.80, 1.0)
    add_aimed(key, (0.6, 1.6, 2.5), (0, 0, 0))
    lantern = bpy.data.lights.new("Warm Bounce", "AREA")
    lantern.energy, lantern.size, lantern.color = 62, 2, (1.0, 0.73, 0.48)
    add_aimed(lantern, (-1.4, -1.6, 1.4), (0, 0, 0))
    camera = bpy.data.cameras.new("Grass Preview")
    camera.type, camera.ortho_scale = "ORTHO", 3.8
    scene.camera = add_aimed(camera, (0, -3.0, 2.8), (0, 0, 0.12))
    scene.world = bpy.data.worlds.new("Starlit Sky")
    scene.world.use_nodes = True
    background = scene.world.node_tree.nodes["Background"]
    background.inputs["Color"].default_value = (0.14, 0.20, 0.3, 1.0)
    background.inputs["Strength"].default_value = 0.45
    scene.view_settings.view_transform = "Standard"
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 1500, 480
    scene.render.filepath = "//grass_preview.png"
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(HERE / "Grass.blend"), compress=True)
    bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    bpy.ops.wm.read_factory_settings(use_empty=True)
    builder = load_builder()
    grass = build_grass(builder)
    stats = grass.build()
    for name, mesh in stats.items():
        print(f"{name}: {mesh['quads']} greedy quads, {mesh['voxels']} voxels")
    for name, mesh in stats.items():
        if mesh["quads"] * 4 > 300:
            raise ValueError(f"{name} exceeds 300 vertices before welding")
    export_meshes(grass)
    preview(grass)

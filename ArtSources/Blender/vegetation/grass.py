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
    "#2b3721", "#3e4f2d", "#566d3e", "#769156",  # olive-moss root -> olive-sage body -> bright sage tip
    "#343122", "#514a32", "#726846", "#968a60",  # warm olive-ochre dry grass -> straw tip
    "#608198", "#88acc4", "#c6c094",             # muted starlight blue petals & cream heart
)
VOXEL = 0.05
MAX_VERTICES = 700


def load_builder():
    sys.dont_write_bytecode = True
    spec = importlib.util.spec_from_file_location("voxel_boss_builder", BUILDER)
    builder = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(builder)
    builder.VOXEL = VOXEL
    return builder


def blade(part, x, y, height, lean, stem, upper, tip):
    """Two-segment splayed blade with early elbow and single-voxel tip cap."""
    dx, dy = lean
    bend = max(1, height // 2)
    part.box(x, x, y, y, 1, bend, stem)
    part.box(min(x, x + dx), max(x, x + dx), min(y, y + dy), max(y, y + dy), bend, bend, stem)
    if height - 2 >= bend + 1:
        part.box(x + dx, x + dx, y + dy, y + dy, bend + 1, height - 2, upper)
    part.box(x + dx, x + dx, y + dy, y + dy, height - 1, height - 1, tip)


def build_grass(builder):
    class GrassModel(builder.VoxelModel):
        @staticmethod
        def _greedy_quads(part):
            # The camera sees the cap and sides of the tuft. Omit underside quads.
            return (quad for quad in builder.VoxelModel._greedy_quads(part) if quad[:2] != (2, -1))

    model = GrassModel("Grass", PALETTE)
    roots = (
        (-2, 0, (-1, 0)), (-2, -1, (-1, 0)), (0, -2, (0, -1)), (1, -2, (0, -1)),
        (2, 0, (1, 0)), (2, 1, (1, 0)), (0, 2, (0, 1)), (-1, 2, (0, 1)),
        (-1, -1, (-1, 0)), (1, -1, (1, 0)), (1, 1, (0, 1)), (-1, 1, (0, 1)),
    )
    tip_indices = {1, 5, 8, 10, 11}

    def tuft(name, heights, palette_start=0, spread=1):
        part = model.add(builder.Part(name, (0.5, 0.5, 0)))
        part.box(-2, 2, -2, 2, 0, 0, palette_start)
        for cx, cy in ((-2, -2), (2, -2), (-2, 2), (2, 2)):
            part.box(cx, cx, cy, cy, 0, 0, carve=True)
        part.box(-1, 1, -1, 1, 1, 1, palette_start + 1)
        for i, ((x, y, lean), height) in enumerate(zip(roots, heights, strict=True)):
            upper = palette_start + 2
            tip = palette_start + (3 if i in tip_indices else 2)
            reach = spread if i < 8 else 1
            blade(part, x, y, height, (lean[0] * reach, lean[1] * reach), palette_start + 1, upper, tip)
        return part

    tuft("Tuft", (3, 4, 3, 4, 3, 4, 3, 4, 5, 5, 6, 5), spread=2)
    tuft("Reeds", (4, 5, 4, 5, 4, 5, 5, 4, 7, 6, 8, 7), spread=1)

    clover = tuft("Clover", (2, 3, 2, 3, 2, 3, 2, 3, 3, 4, 3, 4), spread=2)
    clover.box(-4, -2, -1, 1, 1, 1, 1)
    clover.box(2, 4, -1, 1, 1, 1, 1)
    clover.box(-1, 1, 2, 4, 1, 1, 1)
    clover.box(-1, 1, -4, -2, 1, 1, 1)
    clover.box(-3, -2, -1, 0, 2, 2, 2)
    clover.box(2, 3, 0, 1, 2, 2, 2)
    clover.box(-1, 0, 2, 3, 2, 2, 2)
    clover.box(0, 1, -3, -2, 2, 2, 2)
    clover.box(-4, -3, 0, 0, 2, 2, 3)
    clover.box(3, 4, 0, 0, 2, 2, 3)
    clover.box(0, 0, 3, 4, 2, 2, 3)
    clover.box(0, 0, -4, -3, 2, 2, 3)

    blossom = tuft("Blossom", (3, 4, 3, 4, 3, 4, 3, 4, 5, 4, 5, 5), spread=2)
    blossom.box(0, 0, 0, 0, 2, 4, 1)
    blossom.box(-1, 1, 0, 0, 5, 5, 8)
    blossom.box(0, 0, -1, 1, 5, 5, 9)
    blossom.box(0, 0, 0, 0, 5, 5, 10)
    blossom.box(-2, -2, 1, 1, 2, 3, 1)
    blossom.box(-3, -2, 1, 1, 4, 4, 8)
    blossom.box(-2, -2, 1, 1, 4, 4, 10)
    blossom.box(2, 2, -1, -1, 2, 3, 1)
    blossom.box(2, 3, -1, -1, 4, 4, 9)
    blossom.box(2, 2, -1, -1, 4, 4, 10)

    tuft("Dry", (3, 4, 3, 4, 3, 4, 3, 4, 5, 6, 5, 5), palette_start=4, spread=2)

    # Narrow 1-voxel-wide wisp that sits along a cobblestone groove without spilling onto stones.
    seam = model.add(builder.Part("Seam", (0.5, 0.5, 0)))
    seam.box(-2, 2, 0, 0, 0, 0, 0)
    seam.box(-2, -2, 0, 0, 1, 1, 1)
    seam.box(-2, -2, 0, 0, 2, 2, 2)
    seam.box(-1, -1, 0, 0, 1, 2, 1)
    seam.box(-1, -1, 0, 0, 3, 3, 3)
    seam.box(0, 0, 0, 0, 1, 1, 2)
    seam.box(1, 1, 0, 0, 1, 2, 1)
    seam.box(1, 1, 0, 0, 3, 3, 2)
    seam.box(2, 2, 0, 0, 1, 1, 1)
    seam.box(2, 2, 0, 0, 2, 2, 3)

    # Low fluffy edge cluster (~100 welded verts) for soft grass framing along lawn borders.
    edge = model.add(builder.Part("Edge", (0.5, 0.5, 0)))
    edge.box(-1, 1, -1, 1, 0, 0, 0)
    blade(edge, -1, 0, 3, (-1, 0), 1, 2, 3)
    blade(edge, 1, 0, 3, (1, 0), 1, 2, 2)
    blade(edge, 0, -1, 4, (0, -1), 1, 2, 3)
    blade(edge, 0, 1, 3, (0, 1), 1, 2, 3)
    edge.box(0, 0, 0, 0, 1, 2, 2)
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
    half = (len(model.parts) - 1) * 0.5
    for i, part in enumerate(model.parts):
        bpy.data.objects[f"{model.name}_{part.name}"].location.x = (i - half) * 0.65
    bpy.ops.mesh.primitive_plane_add(size=30)
    ground = bpy.context.object
    ground.name = "Starlit Preview Ground"
    material = bpy.data.materials.new("Night Moss")
    material.use_nodes = True
    material.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.048, 0.068, 0.026, 1)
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
    camera.type, camera.ortho_scale = "ORTHO", 4.9
    scene.camera = add_aimed(camera, (0, -3.0, 3.12), (0, 0, 0.08))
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
        if mesh["quads"] * 4 > MAX_VERTICES:
            raise ValueError(f"{name} exceeds {MAX_VERTICES} vertices before welding")
    export_meshes(grass)
    preview(grass)

"""Sprint 22.5a4: grass library of the Poison Swamp (map 2), exported next to the forest one.

Same voxel size, tuft layout and bend weight (UV.v) as grass.py, so the swamp tufts sway with the same VoxelLit wind.
Palette: deep green sedge with pale green tips and lime-green moss hummocks, after the author's mockup (CONTEXT
decision 27: lime is allowed in the swamp's surroundings, poison stands out by brightness and glow), straw bog grass,
cream cotton-grass heads and lilac heather. No red (danger only).

    blender -b --python ArtSources/Blender/vegetation/swamp_grass.py
"""

import importlib.util
from pathlib import Path
import sys

import bpy

HERE = Path(__file__).resolve().parent
UNITY = HERE.parents[2] / "Assets/_VoxelModels/SwampGrass"
PALETTE_PNG = "grass_swamp.png"
PALETTE = (
    "#1d2e1c", "#2b4826", "#3f6a2c", "#5f8f36",  # 0-3   sedge: root -> deep green body -> pale green tip
    "#3b3426", "#5a4f37", "#7f714d", "#a7976c",  # 4-7   dry bog grass: peat root -> straw tip
    "#bdb8aa", "#e6e1d3",                        # 8-9   cotton-grass heads
    "#2a4219", "#3d6320", "#558a29",             # 10-12 hummock moss, lime green
    "#3a3330", "#7d6894", "#a08bb8",             # 13-15 heather: twigs, lilac flowers
)
MAX_VERTICES = 700


def load(name, path):
    sys.dont_write_bytecode = True
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


forest = load("starlit_grass", HERE / "grass.py")
blade = forest.blade

ROOTS = (
    (-2, 0, (-1, 0)), (-2, -1, (-1, 0)), (0, -2, (0, -1)), (1, -2, (0, -1)),
    (2, 0, (1, 0)), (2, 1, (1, 0)), (0, 2, (0, 1)), (-1, 2, (0, 1)),
    (-1, -1, (-1, 0)), (1, -1, (1, 0)), (1, 1, (0, 1)), (-1, 1, (0, 1)),
)
TIPS = {1, 5, 8, 10, 11}


def build_swamp_grass(builder):
    class GrassModel(builder.VoxelModel):
        @staticmethod
        def _greedy_quads(part):
            return (quad for quad in builder.VoxelModel._greedy_quads(part) if quad[:2] != (2, -1))

    model = GrassModel("SwampGrass", PALETTE)

    def tuft(name, heights, start=0, spread=1):
        part = model.add(builder.Part(name, (0.5, 0.5, 0)))
        part.box(-2, 2, -2, 2, 0, 0, start)
        for cx, cy in ((-2, -2), (2, -2), (-2, 2), (2, 2)):
            part.box(cx, cx, cy, cy, 0, 0, carve=True)
        part.box(-1, 1, -1, 1, 1, 1, start + 1)
        for i, ((x, y, lean), height) in enumerate(zip(ROOTS, heights, strict=True)):
            reach = spread if i < 8 else 1
            tip = start + (3 if i in TIPS else 2)
            blade(part, x, y, height, (lean[0] * reach, lean[1] * reach), start + 1, start + 2, tip)
        return part

    # Tall slender sedge: the most common tuft, a vertical green bristle instead of the forest's round tussock.
    tuft("Sedge", (5, 7, 5, 6, 5, 7, 6, 5, 9, 8, 10, 8), spread=1)

    # Cotton grass: sedge with cream heads on bare stalks - the bog's signature, reads as pale dots at game zoom.
    cotton = tuft("Cotton", (4, 5, 4, 5, 4, 5, 5, 4, 6, 5, 6, 6), spread=1)
    for x, y, top in ((0, 0, 10), (-2, 1, 8), (2, -1, 9)):
        cotton.box(x, x, y, y, 2, top - 1, 1)
        cotton.box(x, x + 1, y, y + 1, top, top, 8)
        cotton.box(x, x + 1, y, y + 1, top + 1, top + 1, 9)

    # Straw bog grass, flatter and splayed.
    tuft("Dry", (3, 4, 3, 5, 3, 4, 4, 3, 5, 6, 5, 5), start=4, spread=2)

    # Moss hummock: a low moss mound with a few short sedge blades on top.
    hummock = model.add(builder.Part("Hummock", (0.5, 0.5, 0)))
    hummock.box(-3, 3, -3, 3, 0, 0, 10)
    for cx, cy in ((-3, -3), (3, -3), (-3, 3), (3, 3)):
        hummock.box(cx, cx, cy, cy, 0, 0, carve=True)
    hummock.box(-2, 2, -2, 2, 1, 1, 11)
    hummock.box(-1, 1, -1, 1, 2, 2, 12)
    mound_top = 2
    for x, y, height, (dx, dy) in ((0, 0, 5, (0, 1)), (-1, 1, 4, (-1, 0)), (1, -1, 4, (1, 0)), (1, 1, 3, (0, 1))):
        hummock.box(x, x, y, y, mound_top + 1, mound_top + height - 2, 2)
        hummock.box(x + dx, x + dx, y + dy, y + dy, mound_top + height - 1, mound_top + height - 1, 3)

    # Heather: a low twiggy clump with lilac flower tips.
    heather = model.add(builder.Part("Heather", (0.5, 0.5, 0)))
    heather.box(-1, 1, -1, 1, 0, 0, 13)
    for x, y, dx, dy, top in ((-1, 0, -1, 0, 3), (1, 0, 1, 0, 3), (0, -1, 0, -1, 4), (0, 1, 0, 1, 3),
                              (-1, -1, -1, -1, 2), (1, 1, 1, 1, 2), (0, 0, 0, 0, 4)):
        heather.box(x, x, y, y, 1, max(1, top - 2), 13)
        heather.box(x + dx, x + dx, y + dy, y + dy, top - 1, top, 14)
    for x, y, z in ((0, 0, 5), (-2, 0, 4), (2, 0, 4), (0, -2, 5), (0, 2, 4), (2, 2, 3), (-2, -2, 3)):
        heather.box(x, x, y, y, z, z, 15)

    # Narrow wisp along cobblestone grooves (same shape as the forest seam, sedge colours).
    seam = model.add(builder.Part("Seam", (0.5, 0.5, 0)))
    seam.box(-2, 2, 0, 0, 0, 0, 0)
    seam.box(-2, -2, 0, 0, 1, 2, 1)
    seam.box(-2, -2, 0, 0, 3, 3, 2)
    seam.box(-1, -1, 0, 0, 1, 3, 1)
    seam.box(-1, -1, 0, 0, 4, 4, 3)
    seam.box(0, 0, 0, 0, 1, 1, 2)
    seam.box(1, 1, 0, 0, 1, 3, 1)
    seam.box(1, 1, 0, 0, 4, 4, 2)
    seam.box(2, 2, 0, 0, 1, 1, 1)
    seam.box(2, 2, 0, 0, 2, 2, 3)

    # Low edge cluster along lawn borders.
    edge = model.add(builder.Part("Edge", (0.5, 0.5, 0)))
    edge.box(-1, 1, -1, 1, 0, 0, 0)
    blade(edge, -1, 0, 4, (-1, 0), 1, 2, 3)
    blade(edge, 1, 0, 3, (1, 0), 1, 2, 2)
    blade(edge, 0, -1, 5, (0, -1), 1, 2, 3)
    blade(edge, 0, 1, 4, (0, 1), 1, 2, 3)
    edge.box(0, 0, 0, 0, 1, 3, 2)
    return model


def export_meshes(model):
    UNITY.mkdir(parents=True, exist_ok=True)
    image = model.palette_image()
    image.filepath_raw = str(UNITY / PALETTE_PNG)
    image.file_format = "PNG"
    image.save()
    mtl = PALETTE_PNG.replace(".png", ".mtl")
    (UNITY / mtl).write_text(f"newmtl palette\nillum 1\nKd 1 1 1\nmap_Kd {PALETTE_PNG}\n", encoding="utf-8")
    bpy.ops.object.select_all(action="DESELECT")
    for part in model.parts:
        obj = bpy.data.objects[f"{model.name}_{part.name}"]
        top = max(vertex.co.z for vertex in obj.data.vertices)
        uv = obj.data.uv_layers.active.data
        # V stores the bend weight like the forest grass (palette is one pixel high).
        for loop in obj.data.loops:
            uv[loop.index].uv.y = max(0.0, obj.data.vertices[loop.vertex_index].co.z / top)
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
        path.write_text(f"mtllib {mtl}\n" + "\n".join(lines) + "\n", encoding="utf-8")


if __name__ == "__main__":
    bpy.ops.wm.read_factory_settings(use_empty=True)
    builder = forest.load_builder()
    grass = build_swamp_grass(builder)
    stats = grass.build()
    for name, mesh in stats.items():
        print(f"{name}: {mesh['quads']} greedy quads, {mesh['voxels']} voxels")
        if mesh["quads"] * 4 > MAX_VERTICES:
            raise ValueError(f"{name} exceeds {MAX_VERTICES} vertices before welding")
    export_meshes(grass)

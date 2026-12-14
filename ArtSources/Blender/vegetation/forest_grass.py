"""Sprint 22.3g2: grass library of the Night Forest (map 1), after the author's Gemini mockup.

The mockup's lawn grass is a few upright flat blades standing apart, each about a mosaic cell wide (10 cm), dark olive
at the root and yellow-olive at the tip - not the round tussocks of grass.py. Same voxel size, bend weight (UV.v) and
export as swamp_grass.py, so the blades sway with the same VoxelLit wind.

    blender -b --python ArtSources/Blender/vegetation/forest_grass.py
"""

import importlib.util
from pathlib import Path
import sys

import bpy

HERE = Path(__file__).resolve().parent
UNITY = HERE.parents[2] / "Assets/_VoxelModels/ForestGrass"
PALETTE_PNG = "grass_forest.png"
PALETTE = (
    "#252f1d", "#344222", "#48572a", "#74843a",  # 0-3 lawn blade: root, lower, upper, tip
    "#38341f", "#565031", "#776d43", "#9e925c",  # 4-7 dry straw blade
)
MAX_VERTICES = 700


def load(name, path):
    sys.dont_write_bytecode = True
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


starlit = load("starlit_grass", HERE / "grass.py")


def blade(part, x, y, height, lean, start):
    """A flat blade: one voxel thin along its lean and two wide across it (5 x 10 cm, a mosaic cell), so from the
    camera it reads as a stroke, not a block. An upright lower half, one voxel of lean, the upper half, a lighter tip
    that narrows to one voxel on its last layer. A diagonal blade is one voxel square."""
    dx, dy = lean
    wx = 0 if dx else 1
    wy = 0 if dy or not dx else 1
    if not dx and not dy:
        wx, wy = 1, 0
    bend = max(2, height // 2)
    part.box(x, x + wx, y, y + wy, 0, 0, start)
    part.box(x, x + wx, y, y + wy, 1, bend - 1, start + 1)
    ux, uy = x + dx, y + dy
    part.box(ux, ux + wx, uy, uy + wy, bend, height - 3, start + 2)
    part.box(ux, ux + wx, uy, uy + wy, height - 2, height - 2, start + 3)
    part.box(ux, ux, uy, uy, height - 1, height - 1, start + 3)


def build_forest_grass(builder):
    class GrassModel(builder.VoxelModel):
        @staticmethod
        def _greedy_quads(part):
            return (quad for quad in builder.VoxelModel._greedy_quads(part) if quad[:2] != (2, -1))

    model = GrassModel("ForestGrass", PALETTE)

    def clump(name, blades, start=0):
        part = model.add(builder.Part(name, (0.5, 0.5, 0)))
        for x, y, height, lean in blades:
            blade(part, x, y, height, lean, start)
        return part

    # The common clump: six blades standing apart over ~45 cm, the middle ones tallest.
    clump("Blades", ((-1, -1, 12, (0, 1)), (2, 1, 10, (1, 0)), (-4, 1, 8, (-1, 0)), (1, -4, 7, (0, -1)),
                     (-3, -4, 6, (-1, -1)), (3, 4, 7, (1, 1))))
    # Tall: four long blades leaning out from a common root.
    clump("Tall", ((0, 0, 14, (0, 1)), (2, -1, 12, (1, 0)), (-2, 0, 11, (-1, 0)), (0, -2, 9, (0, -1))))
    # Sprig: three short blades - the filler between the clumps.
    clump("Sprig", ((-2, 0, 6, (-1, 0)), (1, 1, 7, (0, 1)), (1, -2, 5, (1, -1))))
    # Dry: straw blades, lower and splayed wider.
    clump("Dry", ((-1, 0, 8, (-1, 0)), (2, 1, 7, (1, 1)), (0, -3, 6, (0, -1)), (-3, 3, 5, (-1, 1))), start=4)

    # Narrow wisp along cobblestone grooves: one row of short 1-voxel blades, as in grass.py, in the lawn colours.
    seam = model.add(builder.Part("Seam", (0.5, 0.5, 0)))
    seam.box(-2, 2, 0, 0, 0, 0, 0)
    for x, top in ((-2, 3), (-1, 5), (0, 2), (1, 4), (2, 2)):
        seam.box(x, x, 0, 0, 1, max(1, top - 2), 1)
        if top - 1 >= 2:
            seam.box(x, x, 0, 0, top - 1, top - 1, 2)
        seam.box(x, x, 0, 0, top, top, 3)

    # Low edge cluster along lawn borders: three short blades.
    clump("Edge", ((-2, -1, 5, (-1, 0)), (1, -1, 6, (0, -1)), (0, 1, 4, (0, 1))))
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
    builder = starlit.load_builder()
    grass = build_forest_grass(builder)
    stats = grass.build()
    for name, mesh in stats.items():
        print(f"GRASS {name}: {mesh['quads']} greedy quads, {mesh['voxels']} voxels")
        if mesh["quads"] * 4 > MAX_VERTICES:
            raise ValueError(f"{name} exceeds {MAX_VERTICES} vertices before welding")
    export_meshes(grass)

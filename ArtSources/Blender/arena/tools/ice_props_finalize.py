# Sprint 22.5a4. Builds the ice props (arena/ice_props.py) and exports them into Unity: one OBJ per model
# (submesh 0 = palette, submesh 1 = glow when the model has glowing voxels) and the shared palette png.
# Prefabs, materials and the ArenaConfig_Ice slots are built in Unity by ProjectB/Arena/Build Ice Props
# (IceArenaPropsBuilder.cs).
#
#   blender -b --python ArtSources/Blender/arena/tools/ice_props_finalize.py -- [--only A,B]
import json
import os
import sys
from pathlib import Path

import bpy

REPO = str(Path(__file__).resolve().parents[4])
SRC = os.path.join(REPO, "ArtSources", "Blender")
OUT = os.path.join(REPO, "Assets", "_VoxelModels", "IceProps")
PALETTE_PNG = "ice_props.png"
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ONLY = argv[argv.index("--only") + 1].split(",") if "--only" in argv else None

bpy.ops.wm.read_factory_settings(use_empty=True)
ns = {}
exec(open(os.path.join(SRC, "voxel_boss_builder.py"), encoding="utf-8").read(), ns)
exec(open(os.path.join(SRC, "arena", "ice_props.py"), encoding="utf-8").read(), ns)
models = ns["build_models"](ONLY)
os.makedirs(OUT, exist_ok=True)

stats = {}
palette_saved = False
for name, m in models.items():
    m.build()
    stats[name] = m.stats()
    # A model built at finer voxels (the smallest props) is scaled down on export.
    scale = getattr(m, "export_scale", 1.0)
    if scale != 1.0:
        stats[name]["size_m"] = [round(v * scale, 2) for v in stats[name]["size_m"]]
        stats[name]["top_area_m2"] = round(stats[name]["top_area_m2"] * scale * scale, 2)
    if not palette_saved:
        img = m.palette_image()
        img.filepath_raw = os.path.join(OUT, PALETTE_PNG)
        img.file_format = "PNG"
        img.save()
        palette_saved = True
    for part in m.parts:
        obj = bpy.data.objects[f"{name}_{part.name}"]
        obj.location = (0.0, 0.0, 0.0)
        obj.scale = (scale, scale, scale)
        bpy.ops.object.select_all(action="DESELECT")
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        path = os.path.join(OUT, f"{name}_{part.name}.obj")
        bpy.ops.wm.obj_export(
            filepath=path, export_selected_objects=True, export_materials=True, export_uv=True,
            export_normals=True, forward_axis="NEGATIVE_Z", up_axis="Y",
        )
        # Unity materials are assigned by the prefab builder, but the .mtl stays next to the OBJ: without it Unity's
        # OBJ importer ignores usemtl and merges the glow faces into the palette submesh.

# --only rebuilds some models: keep the stats of the others.
stats_path = os.path.join(SRC, "arena", "ice_props_stats.json")
if ONLY and os.path.exists(stats_path):
    with open(stats_path, encoding="utf-8") as f:
        stats = {**json.load(f), **stats}
with open(stats_path, "w", encoding="utf-8") as f:
    json.dump(stats, f, indent=1)
print("EXPORTED " + json.dumps({k: v.get("size_m") for k, v in stats.items()}))


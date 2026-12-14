# Sprint 22.3g2. Builds the forest prop drafts (arena/forest_props.py) in a fresh scene and renders previews from the
# game camera on a lawn-green floor: a line-up next to the Knight and a close-up tile per model.
# Nothing is exported to Unity here (forest_props_finalize.py does that).
#
#   blender -b --python ArtSources/Blender/arena/tools/forest_props_preview.py -- [--no-tiles] [--only A,B] [--out DIR]
import json
import os
import sys

import bpy

REPO = os.path.normpath(r"D:/UnityProjects/ProjectB")
SRC = os.path.join(REPO, "ArtSources", "Blender")
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ONLY = argv[argv.index("--only") + 1].split(",") if "--only" in argv else None
TILES = "--no-tiles" not in argv
SHOTS = argv[argv.index("--out") + 1] if "--out" in argv else os.path.join(REPO, "Screenshots", "Sprint22", "22_3g",
                                                                           "g2", "props")
os.makedirs(SHOTS, exist_ok=True)

ns = {}
exec(open(os.path.join(SRC, "enemies", "Map1", "tools", "stage.py"), encoding="utf-8").read(), ns)
ns["FLOOR_SRGB"] = (0.19, 0.25, 0.19)
ns["reset_scene"]()
exec(open(os.path.join(SRC, "voxel_boss_builder.py"), encoding="utf-8").read(), ns)
exec(open(os.path.join(SRC, "arena", "forest_props.py"), encoding="utf-8").read(), ns)
models = ns["build_models"](ONLY)
stats = {}
for name, m in models.items():
    m.build()
    stats[name] = m.stats()
    scale = getattr(m, "export_scale", 1.0)
    if scale != 1.0:
        stats[name]["size_m"] = [round(v * scale, 2) for v in stats[name]["size_m"]]

ns["setup_stage"](floor_size=120.0)
scene = bpy.context.scene
scene.world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.07, 0.065, 0.11, 1)

# Line-up: grove in the back row, ruins in the middle, the brazier and small props in front, the Knight for scale.
layout = {
    "ForestTree": (-10.0, 8.0), "ForestTreeSmall": (-4.5, 8.0), "ForestStump": (-0.5, 8.0), "ForestLog": (3.5, 8.0),
    "ForestArch": (-10.5, 3.0), "ForestPillar": (-5.5, 3.0), "ForestRuinWall": (-1.5, 3.0), "ForestRubble": (2.5, 3.0),
    "ForestStele": (6.0, 3.0),
    "ForestBrazier": (-7.0, -1.0), "ForestGlowMushrooms": (-1.0, -1.0), "ForestAmanita": (1.0, -1.0),
    "ForestCrystals": (2.8, -1.0), "ForestStones": (4.6, -1.0),
}
for name in models:
    x, y = layout.get(name, (0.0, 0.0))
    for o in bpy.data.objects:
        if o.name.startswith(name + "_"):
            o.location = (x, y, 0.0)
            o.scale = (getattr(models[name], "export_scale", 1.0),) * 3
            for mat in o.data.materials:
                for n in mat.node_tree.nodes:
                    if n.type == "TEX_IMAGE":
                        n.interpolation = "Closest"
ns["import_ref"]("Knight/Knight_Idle.obj", (-3.6, -1.0, 0.0), name="RefKnight")

if TILES:
    for name in models:
        hidden = []
        for o in bpy.data.objects:
            if o.type == "MESH" and o.name != "StageFloor" and not o.name.startswith(name + "_"):
                if not o.hide_render:
                    o.hide_render = True
                    hidden.append(o)
        x, y = layout.get(name, (0.0, 0.0))
        size = stats[name]["size_m"]
        # Screen extent from the 59-degree camera: width, and depth plus height foreshortened.
        scale = max(1.4, max(size[0], size[1] * 0.86 + size[2] * 0.52) * 1.25)
        ns["render_view"](os.path.join(SHOTS, f"{name}.png"), (x, y, size[2] * 0.5), 59, 40, res=(520, 520),
                          ortho_scale=scale)
        for o in hidden:
            o.hide_render = False

# Game scale: ~30 px per metre at 907x510 -> 60 px per metre at 2x.
ns["render_view"](os.path.join(SHOTS, "lineup.png"), (-2.0, 3.5, 0.0), 59, 60, res=(1800, 900), ortho_scale=30.0)
print("STATS " + json.dumps(stats))

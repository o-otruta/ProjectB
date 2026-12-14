# Sprint 22.5a4. Builds the swamp prop drafts (arena/swamp_props.py) in a fresh scene and renders previews from the
# game camera on a palette-A floor (blue-grey peat): a line-up next to the Knight and a close-up tile per model.
# Nothing is exported to Unity here (export comes after the author's pick).
#
#   blender -b --python ArtSources/Blender/arena/tools/swamp_props_preview.py -- [--no-tiles] [--only A,B]
import os
import sys

import bpy

REPO = os.path.normpath(r"D:/UnityProjects/ProjectB")
SRC = os.path.join(REPO, "ArtSources", "Blender")
SHOTS = os.path.join(REPO, "Screenshots", "Sprint22", "22_5a", "props")
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ONLY = argv[argv.index("--only") + 1].split(",") if "--only" in argv else None
TILES = "--no-tiles" not in argv
os.makedirs(SHOTS, exist_ok=True)

ns = {}
exec(open(os.path.join(SRC, "enemies", "Map1", "tools", "stage.py"), encoding="utf-8").read(), ns)
ns["FLOOR_SRGB"] = (0.21, 0.22, 0.27)
ns["reset_scene"]()
exec(open(os.path.join(SRC, "voxel_boss_builder.py"), encoding="utf-8").read(), ns)
exec(open(os.path.join(SRC, "arena", "swamp_props.py"), encoding="utf-8").read(), ns)
models = ns["build_models"](ONLY)
stats = {}
for name, m in models.items():
    m.build()
    stats[name] = m.stats()
    for o in bpy.data.objects:
        if o.name.startswith(name + "_"):
            for mat in o.data.materials:
                for n in mat.node_tree.nodes:
                    if n.type == "TEX_IMAGE":
                        n.interpolation = "Closest"

ns["setup_stage"](floor_size=120.0)
scene = bpy.context.scene
# Fog-free night look like the enemy sheets.
scene.world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.07, 0.065, 0.11, 1)

# Line-up: obstacles in the back row, lights and small props in front, the Knight for scale.
layout = {
    "SwampPillar": (-11.0, 7.5), "SwampPillarBroken": (-7.0, 7.5), "SwampRuinWall": (-1.5, 7.5),
    "SwampMossTree": (5.0, 7.5), "SwampBridge": (11.0, 7.5),
    "SwampDeadTree": (-12.0, 3.0), "SwampSnag": (-8.0, 3.0), "SwampStump": (-5.0, 3.0), "SwampCrypt": (-1.8, 3.0),
    "SwampGrave": (1.4, 3.0), "SwampReeds": (4.0, 3.0), "SwampFence": (7.4, 3.0),
    "SwampCandles": (-9.0, -1.0), "SwampLantern": (-6.5, -1.0), "SwampBrazier": (-4.2, -1.0), "SwampBones": (0.5, -1.0),
    "SwampMushrooms": (2.5, -1.0), "SwampCross": (4.5, -1.0), "SwampRubble": (6.5, -1.0), "SwampRoots": (9.0, -1.0),
}
for name in models:
    x, y = layout.get(name, (0.0, 0.0))
    for o in bpy.data.objects:
        if o.name.startswith(name + "_"):
            o.location = (x, y, 0.0)
ns["import_ref"]("Knight/Knight_Idle.obj", (-1.6, -1.0, 0.0), name="RefKnight")

# Close-up tiles first (each model alone), then the line-up.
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
        scale = max(1.6, max(size[0], size[2]) * 1.25)
        ns["render_view"](os.path.join(SHOTS, f"{name}.png"), (x, y, size[2] * 0.35), 59, 40, res=(520, 520),
                          ortho_scale=scale)
        for o in hidden:
            o.hide_render = False

# Game scale: ~30 px per metre at 907x510 -> 60 px per metre at 2x.
ns["render_view"](os.path.join(SHOTS, "lineup.png"), (-0.5, 3.0, 0.0), 59, 60, res=(1800, 900), ortho_scale=30.0)
import json
print("STATS " + json.dumps(stats))

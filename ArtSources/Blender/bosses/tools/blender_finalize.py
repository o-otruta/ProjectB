# Sprint 19.6. Builds a boss in a fresh Blender file, renders preview frames next to the Knight, exports OBJ parts +
# palette + rig.json into Unity and saves ArtSources/Blender/<BLEND_NAME> with both scripts embedded as text blocks.
#
# Run in Blender via MCP (paths are examples):
#   g = {"SCRIPT": "frost_lich_v2.py",
#        "MODEL_DIR": r"D:/UnityProjects/ProjectB/Assets/_VoxelModels/FrostLichV2",
#        "PALETTE_PNG": "frost_lich_v2.png", "BLEND_NAME": "FrostLichV2.blend",
#        "SHOT_PREFIX": r"D:/UnityProjects/ProjectB/Screenshots/Sprint19/19_6_2_necro_lich/blender_FrostLichV2",
#        "DO_EXPORT": True}
#   exec(open(r"D:/UnityProjects/ProjectB/ArtSources/Blender/bosses/tools/blender_finalize.py", encoding="utf-8").read(), g)
# DO_EXPORT = False only renders the preview (no OBJ export, no .blend save).
import os

import bpy

R = os.path.normpath(r"D:/UnityProjects/ProjectB/ArtSources/Blender")


def ctx():
    win = bpy.context.window_manager.windows[0]
    return win, next(a for a in win.screen.areas if a.type == "VIEW_3D")


win, area = ctx()
with bpy.context.temp_override(window=win, area=area):
    bpy.ops.wm.read_homefile(use_empty=True)
ns = {}
builder_src = open(os.path.join(R, "voxel_boss_builder.py"), encoding="utf-8").read()
boss_src = open(os.path.join(R, "bosses", SCRIPT), encoding="utf-8").read()
exec(builder_src, ns)
exec(boss_src, ns)
stats = ns["stats"]

# read_homefile replaces the screen, so the area has to be looked up again.
win, area = ctx()
pv = {"OUT_PREFIX": SHOT_PREFIX, "KNIGHT_X": 3.6}
with bpy.context.temp_override(window=win, area=area):
    exec(open(os.path.join(R, "bosses", "tools", "blender_preview.py"), encoding="utf-8").read(), pv)

# Remove preview helpers before export / save.
for name in ("Knight_Idle", "PreviewGround", "PreviewSun", "PreviewCam"):
    o = bpy.data.objects.get(name)
    if o is not None:
        bpy.data.objects.remove(o)

rig = None
if DO_EXPORT:
    rig = ns["model"].export(MODEL_DIR, PALETTE_PNG)
    for tname, src in (("voxel_boss_builder.py", builder_src), (SCRIPT, boss_src)):
        t = bpy.data.texts.get(tname) or bpy.data.texts.new(tname)
        t.clear()
        t.write(src)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(R, BLEND_NAME), compress=True)
result = {"stats": stats, "shots": pv["result"]["shots"], "exported": bool(rig)}

"""Sprint 20.4: night palette remap for vegetation palettes (MagicaVoxel / builder 256x1 PNGs).

Exact colour -> colour map, applied to palette PNGs without touching geometry:
    python ArtSources/Blender/night_vegetation_palette.py            # remap the files listed in TARGETS
Deep, calm greens shifted slightly to blue (no lime); berries / mushroom caps leave red (reserved for danger).
"""
import os
import sys

from PIL import Image

REMAP = {
    # broadleaf ramp (bush, oak, border oak)
    "#1d5e26": "#173a30", "#329a34": "#2b5a45", "#62cc3e": "#3f7a58", "#5cc43b": "#3f7a58",
    "#a2e854": "#6a9f72", "#94df4f": "#6a9f72",
    # conifer ramp (pine, border pine)
    "#124234": "#10302c", "#1e7248": "#1f4c3e", "#38a85a": "#356b52",
    "#143d22": "#10302c", "#1b5732": "#1a4236", "#277844": "#1f4c3e", "#3da158": "#356b52",
    # moss on rocks / ruins
    "#3c692b": "#2e5040", "#588f35": "#446e55", "#388a38": "#2e5a42", "#4da842": "#3f7a58",
    # grass tufts
    "#2aa521": "#3a6e50",
    # flower stems
    "#2e8f33": "#2b5a45", "#47b342": "#3f7a58",
    # bush berries: red -> night blue
    "#e62834": "#4a64c8", "#ff787e": "#9cb2ff",
    # mushroom caps: red -> teal
    "#d92924": "#2f9fa0", "#a31a1a": "#1f6f78",
}

ROOT = os.path.normpath(os.path.join(os.path.dirname(__file__), "..", ".."))
TARGETS = [
    "Assets/_VoxelModels/Grass/grass_1.png", "Assets/_VoxelModels/Grass/grass_2.png", "Assets/_VoxelModels/Grass/grass_3.png",
    "Assets/_VoxelModels/ForestBush/forest_bush.png", "Assets/_VoxelModels/OakTree/oak_tree.png",
    "Assets/_VoxelModels/PineTree/pine_tree.png", "Assets/_VoxelModels/ForestMushroom/forest_mushroom.png",
    "Assets/_VoxelModels/WildFlower/wild_flower.png", "Assets/_VoxelModels/ArenaBorder/arena_border_palette.png",
    "Assets/_VoxelModels/TreeStump/tree_stump.png", "Assets/_VoxelModels/FallenLog/fallen_log.png",
    "Assets/_VoxelModels/MossyRuin/mossy_ruin.png", "Assets/_VoxelModels/BoulderLarge/boulder_large.png",
    "Assets/_VoxelModels/BoulderSmall/boulder_small.png",
]


def _rgb(h):
    return tuple(int(h[i:i + 2], 16) for i in (1, 3, 5))


def remap(path):
    im = Image.open(path)
    mode = im.mode
    px = im.convert("RGBA")
    table = {_rgb(k): _rgb(v) for k, v in REMAP.items()}
    changed = 0
    w, h = px.size
    for y in range(h):
        for x in range(w):
            r, g, b, a = px.getpixel((x, y))
            n = table.get((r, g, b))
            if n is not None:
                px.putpixel((x, y), n + (a,))
                changed += 1
    if changed:
        px.convert(mode).save(path)
    return changed


if __name__ == "__main__":
    for rel in sys.argv[1:] or TARGETS:
        print(rel, remap(os.path.join(ROOT, rel)))

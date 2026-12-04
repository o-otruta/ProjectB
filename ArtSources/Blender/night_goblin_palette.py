"""Remap the Goblin Shooter palette in place, preserving the OBJ palette indices."""
from pathlib import Path

from PIL import Image

PALETTE = Path(__file__).resolve().parents[2] / "Assets/_VoxelModels/Goblin/goblin.png"
REMAP = {
    # Olive skin ramp.
    (62, 98, 34): (61, 75, 48),
    (112, 166, 58): (108, 129, 78),
    (152, 202, 78): (151, 168, 112),
    # Indigo cap, including the darkest seam.
    (54, 18, 26): (27, 29, 47),
    (148, 28, 38): (40, 45, 69),
    (214, 46, 50): (56, 64, 94),
    (245, 88, 74): (83, 94, 126),
}


if __name__ == "__main__":
    with Image.open(PALETTE) as source:
        palette = source.convert("RGBA")
    for x in range(palette.width):
        r, g, b, alpha = palette.getpixel((x, 0))
        replacement = REMAP.get((r, g, b))
        if replacement is not None:
            palette.putpixel((x, 0), (*replacement, alpha))
    palette.save(PALETTE)

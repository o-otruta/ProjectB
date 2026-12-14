# Sprint 22.5a4. Grass speck patterns of the swamp lawns (_SoilSpeckMask of ArenaGround, _GROUND_SOIL).
#
# 32 patterns of 32 x 32 cells stacked vertically (32 x 1024, R8). One cell is 1/16 of a floor tile (6.25 cm): the
# shader draws one pattern into some of its 2.5 m groups, rotated and flipped by a hash, and every marked cell as a
# square grain with a gap around it. The texel value is the grain size (author 14.12.2026: grains of different sizes),
# all of one brightness: SMALL, MEDIUM or LARGE fill part of their cell, and an XL grain is one square over a 2 x 2
# block of cells aligned to even cells of the pattern (all four cells hold XL). Some sprigs grow from an XL grain, the
# rest start LARGE or MEDIUM and thin out towards the tip; loose grains are mostly small. A clump is a few small sprigs: short wandering strokes of grains with
# gaps and a few loose grains around them, no 2 x 2 blocks and no lattice, so it reads as scattered grass and not as
# a checkerboard (author 14.12.2026). Some patterns join 2-3 clumps into a small patch of lawn (author 14.12.2026);
# the shader still reads one texel per pixel.
#
#   py -3 ArtSources/Blender/arena/tools/grass_speck_clusters.py [--preview <png>]
import math
import os
import random
import sys

from PIL import Image, ImageDraw

SIZE = 32
COUNT = 32
# Grain sizes; the shader turns the value v into a square of (0.2 + 0.7 v) of the cell, and XL (below 64) into a
# square of 1.6 cells over its 2 x 2 block.
XL, SMALL, MEDIUM, LARGE = 48, 96, 170, 255
# Share of the sprigs that grow from an XL grain.
XL_SHARE = 0.35
# Share of the patterns that join several clumps into a small patch of lawn.
PATCH_SHARE = 0.4
REPO = os.path.normpath(os.path.join(os.path.dirname(__file__), "..", "..", "..", ".."))
OUT = os.path.join(REPO, "Assets", "_VoxelModels", "SwampGrass", "grass_speck_clusters.png")
DIRS = [(1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1), (0, -1), (1, -1)]


def makes_block(grid, x, y):
    """True when a grain at (x, y) would close a 2 x 2 block (reads as one big square)."""
    for ox in (-1, 0):
        for oy in (-1, 0):
            cells = [(x + ox + i, y + oy + j) for i in (0, 1) for j in (0, 1)]
            if all(c == (x, y) or grid.get(c) for c in cells):
                return True
    return False


def put(grid, x, y, value):
    if not (1 <= x < SIZE - 1 and 1 <= y < SIZE - 1) or grid.get((x, y)) or makes_block(grid, x, y):
        return False
    grid[(x, y)] = value
    return True


def put_xl(grid, x, y):
    """An XL grain on the even-aligned 2 x 2 block holding (x, y), with free cells all round it."""
    bx, by = x - (x & 1), y - (y & 1)
    if not (1 <= bx and bx + 1 < SIZE - 1 and 1 <= by and by + 1 < SIZE - 1):
        return False
    if any(grid.get((bx + i, by + j)) for i in range(-1, 3) for j in range(-1, 3)):
        return False
    for i in (0, 1):
        for j in (0, 1):
            grid[(bx + i, by + j)] = XL
    return True


def clump(rng, grid, cx, cy, target, sizes):
    """Adds a clump of about target grains around (cx, cy) to grid; sizes picks the grain sizes, so the layout
    stays the same as with grains of one size."""
    goal = len(grid) + target
    # An elongated clump: sprig roots spread along a random axis.
    axis = rng.uniform(0.0, math.pi)
    spread_long, spread_short = rng.uniform(1.8, 3.4), rng.uniform(1.0, 2.0)
    sprigs = max(1, min(6, round(target / rng.uniform(4.0, 6.5))))
    tries = 0
    while len(grid) < goal and tries < 400:
        tries += 1
        if tries % 3 == 0 or sprigs <= 0:
            # A loose grain near the clump.
            r = rng.gauss(0.0, 1.0)
            a, b = r * spread_long * 1.15, rng.gauss(0.0, 1.0) * spread_short * 1.3
            x = round(cx + a * math.cos(axis) - b * math.sin(axis))
            y = round(cy + a * math.sin(axis) + b * math.cos(axis))
            r = sizes.random()
            put(grid, x, y, SMALL if r < 0.55 else MEDIUM if r < 0.9 else LARGE)
            continue
        sprigs -= 1
        a, b = rng.gauss(0.0, 1.0) * spread_long, rng.gauss(0.0, 1.0) * spread_short
        x = round(cx + a * math.cos(axis) - b * math.sin(axis))
        y = round(cy + a * math.sin(axis) + b * math.cos(axis))
        heading = rng.randrange(8)
        length = rng.randint(2, 5)
        straight = 0
        size = LARGE if sizes.random() < 0.6 else MEDIUM
        # An XL root counts as two grains towards the clump's size.
        xl_root = sizes.random() < XL_SHARE and put_xl(grid, x, y)
        if xl_root:
            goal += 2
            size = MEDIUM
        for step in range(length):
            if step > 0 or not xl_root:
                put(grid, x, y, size)
            # The sprig thins out towards its tip.
            if size > SMALL and sizes.random() < 0.55:
                size = MEDIUM if size == LARGE else SMALL
            if len(grid) >= goal:
                break
            # Sprigs curl: never more than two steps the same way, so no ruled dashes.
            turn = rng.choice((-1, 0, 0, 1)) if straight < 1 else rng.choice((-1, 1))
            straight = straight + 1 if turn == 0 else 0
            heading = (heading + turn) % 8
            dx, dy = DIRS[heading]
            gap = 2 if rng.random() < 0.3 else 1
            x, y = x + dx * gap, y + dy * gap


def pattern(rng, target, sizes):
    grid = {}
    if rng.random() >= PATCH_SHARE:
        # One clump anywhere in the canvas, so clumps do not sit on the group grid.
        clump(rng, grid, rng.uniform(8.0, 23.0), rng.uniform(8.0, 23.0), target, sizes)
        return grid
    # A small patch of lawn: 2-3 clumps a few grains apart along a bending chain.
    count = 2 if rng.random() < 0.55 else 3
    angle = rng.uniform(0.0, 2.0 * math.pi)
    step = rng.uniform(5.0, 7.5)
    span = step * (count - 1)
    cx = 15.5 - math.cos(angle) * span * 0.5 + rng.uniform(-2.0, 2.0)
    cy = 15.5 - math.sin(angle) * span * 0.5 + rng.uniform(-2.0, 2.0)
    for _ in range(count):
        clump(rng, grid, cx, cy, max(8, round(target * rng.uniform(0.6, 0.9))), sizes)
        angle += rng.uniform(-0.8, 0.8)
        cx, cy = cx + math.cos(angle) * step, cy + math.sin(angle) * step
    return grid


def build(seed=2214):
    rng = random.Random(seed)
    sizes = random.Random(seed + 1)
    img = Image.new("L", (SIZE, SIZE * COUNT), 0)
    # Sizes 5-30, most of them small: a few bigger clumps carry the "a lot of grass" feel.
    targets = [5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 12, 12, 13, 14, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25,
               26, 27, 28, 30]
    rng.shuffle(targets)
    for i, target in enumerate(targets):
        grid = pattern(rng, target, sizes)
        for (x, y), value in grid.items():
            img.putpixel((x, i * SIZE + y), value)
    return img


def preview(img, path):
    cell, pad = 8, 6
    cols = 8
    rows = COUNT // cols
    sheet = Image.new("RGB", (cols * (SIZE * cell + pad) + pad, rows * (SIZE * cell + pad) + pad), (20, 22, 34))
    lawn, speck = (0x15, 0x2E, 0x2E), (0x24, 0x44, 0x3d)
    for i in range(COUNT):
        tile = Image.new("RGB", (SIZE * cell, SIZE * cell), lawn)
        draw = ImageDraw.Draw(tile)
        for x in range(SIZE):
            for y in range(SIZE):
                v = img.getpixel((x, i * SIZE + y)) / 255.0
                if v * 255 >= 64:
                    half = (0.2 + 0.7 * v) * cell * 0.5
                    cx, cy = (x + 0.5) * cell, (y + 0.5) * cell
                    draw.rectangle((cx - half, cy - half, cx + half - 1, cy + half - 1), fill=speck)
                elif v > 0 and x % 2 == 0 and y % 2 == 0:
                    half = 1.6 * cell * 0.5
                    cx, cy = (x + 1) * cell, (y + 1) * cell
                    draw.rectangle((cx - half, cy - half, cx + half - 1, cy + half - 1), fill=speck)
        sheet.paste(tile, (pad + (i % cols) * (SIZE * cell + pad), pad + (i // cols) * (SIZE * cell + pad)))
    sheet.save(path)


if __name__ == "__main__":
    atlas = build()
    atlas.save(OUT)
    print("saved", OUT, atlas.size)
    if "--preview" in sys.argv:
        preview(atlas, sys.argv[sys.argv.index("--preview") + 1])

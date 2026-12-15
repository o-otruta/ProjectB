"""Voxel healing heart (HeartPickup) for Unity: writes HeartPickup.obj, heart_pickup.mtl and heart_pickup.png.

No Blender needed: the heart is a 9x8 pixel shape, 3 voxels deep (the front and back layers are the shape shrunk by
one voxel, so it looks puffy). Only exposed faces are written. Colours sit in a 256x1 palette, 4 px per colour, like
the other voxel pickups; the highlight voxels use the glow material so the heart reads on the night arena.
Main colour = the HUD HP bar (UiTheme.hpFill #FF4F78), not the danger red.

Run: python ArtSources/Blender/HeartPickup/heart_pickup_obj.py
"""
import os
import struct
import zlib

VOXEL = 0.055
SHAPE = [
    ".XX...XX.",
    "XXXX.XXXX",
    "XXXXXXXXX",
    "XXXXXXXXX",
    ".XXXXXXX.",
    "..XXXXX..",
    "...XXX...",
    "....X....",
]
# Palette slots (index -> RGBA); slot 0 is the grey filler of unused texels.
PALETTE = {
    0: (128, 128, 128, 255),
    1: (168, 34, 70, 255),    # dark rose: sides and bottom
    2: (255, 79, 120, 255),   # rose = UiTheme.hpFill: front and back
    3: (255, 140, 168, 255),  # light rose: top faces
    4: (255, 214, 226, 255),  # glow highlight
}
DARK, MAIN, LIGHT, GLOW = 1, 2, 3, 4
HIGHLIGHT = {(1, 1), (2, 1), (1, 2)}  # (column, row) on the front and back layers

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
OUT = os.path.join(ROOT, "Assets", "_VoxelModels", "HeartPickup")


def build_voxels():
    rows = len(SHAPE)
    full = {(c, r) for r, line in enumerate(SHAPE) for c, ch in enumerate(line) if ch == "X"}
    inner = {(c, r) for (c, r) in full
             if all(n in full for n in ((c - 1, r), (c + 1, r), (c, r - 1), (c, r + 1)))}
    voxels = {}
    for (c, r) in full:
        voxels[(c - 4, rows - 1 - r, 0)] = (c, r)
    for (c, r) in inner:
        for z in (-1, 1):
            voxels[(c - 4, rows - 1 - r, z)] = (c, r)
    return voxels


FACES = [
    ((1, 0, 0), [(1, 0, 0), (1, 1, 0), (1, 1, 1), (1, 0, 1)]),
    ((-1, 0, 0), [(0, 0, 1), (0, 1, 1), (0, 1, 0), (0, 0, 0)]),
    ((0, 1, 0), [(0, 1, 0), (0, 1, 1), (1, 1, 1), (1, 1, 0)]),
    ((0, -1, 0), [(0, 0, 0), (1, 0, 0), (1, 0, 1), (0, 0, 1)]),
    ((0, 0, 1), [(1, 0, 1), (1, 1, 1), (0, 1, 1), (0, 0, 1)]),
    ((0, 0, -1), [(0, 0, 0), (0, 1, 0), (1, 1, 0), (1, 0, 0)]),
]


def face_colour(normal, pixel):
    nx, ny, nz = normal
    if nz != 0:
        return GLOW if pixel in HIGHLIGHT else MAIN
    if ny > 0:
        return LIGHT
    return DARK


def write_png(path, pixels):
    width = len(pixels)
    raw = b"\x00" + b"".join(struct.pack("BBBB", *p) for p in pixels)

    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    png = b"\x89PNG\r\n\x1a\n"
    png += chunk(b"IHDR", struct.pack(">IIBBBBB", width, 1, 8, 6, 0, 0, 0))
    png += chunk(b"IDAT", zlib.compress(raw, 9))
    png += chunk(b"IEND", b"")
    with open(path, "wb") as f:
        f.write(png)


def main():
    os.makedirs(OUT, exist_ok=True)
    voxels = build_voxels()
    verts, vindex = [], {}
    normals = [f[0] for f in FACES]
    faces = {"palette": [], "palette_glow": []}

    def vid(p):
        if p not in vindex:
            vindex[p] = len(verts) + 1
            verts.append(p)
        return vindex[p]

    for (x, y, z), pixel in sorted(voxels.items()):
        for ni, (normal, corners) in enumerate(FACES):
            nb = (x + normal[0], y + normal[1], z + normal[2])
            if nb in voxels:
                continue
            ids = [vid((x - 0.5 + cx, y + cy, z - 0.5 + cz)) for cx, cy, cz in corners]
            colour = face_colour(normal, pixel)
            mat = "palette_glow" if colour == GLOW else "palette"
            faces[mat].append((ids, colour, ni + 1))

    lines = ["# ProjectB voxel healing heart (heart_pickup_obj.py)", "mtllib heart_pickup.mtl", "o HeartPickup"]
    lines += [f"v {x * VOXEL:.6f} {y * VOXEL:.6f} {z * VOXEL:.6f}" for x, y, z in verts]
    lines += [f"vt {(slot * 4 + 2) / 256:.6f} 0.500000" for slot in range(len(PALETTE))]
    lines += [f"vn {n[0]:.4f} {n[1]:.4f} {n[2]:.4f}" for n in normals]
    for mat in ("palette", "palette_glow"):
        lines.append(f"usemtl {mat}")
        for ids, colour, n in faces[mat]:
            uv = colour + 1
            lines.append("f " + " ".join(f"{i}/{uv}/{n}" for i in ids))
    with open(os.path.join(OUT, "HeartPickup.obj"), "w", newline="\n") as f:
        f.write("\n".join(lines) + "\n")

    with open(os.path.join(OUT, "heart_pickup.mtl"), "w", newline="\n") as f:
        f.write("# ProjectB Voxel Model\n\n"
                "newmtl palette\nillum 1\nKa 0.000 0.000 0.000\nKd 1.000 1.000 1.000\nKs 0.000 0.000 0.000\n"
                "map_Kd heart_pickup.png\n\n"
                "newmtl palette_glow\nillum 1\nKa 0.000 0.000 0.000\nKd 1.000 1.000 1.000\nKs 0.000 0.000 0.000\n"
                "Ke 1.000 1.000 1.000\nmap_Kd heart_pickup.png\nmap_Ke heart_pickup.png\n")

    pixels = []
    for i in range(64):
        pixels += [PALETTE.get(i, PALETTE[0])] * 4
    write_png(os.path.join(OUT, "heart_pickup.png"), pixels)
    print(f"{len(voxels)} voxels, {len(verts)} vertices, "
          f"{len(faces['palette'])} + {len(faces['palette_glow'])} faces -> {OUT}")


if __name__ == "__main__":
    main()

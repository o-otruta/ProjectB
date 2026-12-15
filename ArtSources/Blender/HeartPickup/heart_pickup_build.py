"""Voxel healing heart (HeartPickup) in Blender, after the author's reference (15.12.2026).

Builds the heart from voxels, saves ArtSources/Blender/HeartPickup.blend and exports
Assets/_VoxelModels/HeartPickup/HeartPickup.obj + heart_pickup.mtl + heart_pickup.png (palette 256x1, 4 px a colour).

Shape: classic 7x6 pixel heart, 3 voxels deep; the front and back layers are the shape shrunk by one voxel, so the
heart is puffy and its edges step back. Colours by face: front and back bright red, top faces crimson, sides and
bottom dark red, one light pink highlight voxel on the upper left lobe (glow material).
Blender axes: X = width, Z = height, Y = depth; the OBJ export (forward -Z, up Y) gives Unity a heart in XY.

Run inside Blender: exec(open(r"<repo>/ArtSources/Blender/HeartPickup/heart_pickup_build.py").read())
"""
import os
import struct
import zlib
import bpy
import bmesh

REPO = r"D:\UnityProjects\ProjectB"
OUT_DIR = os.path.join(REPO, "Assets", "_VoxelModels", "HeartPickup")
BLEND = os.path.join(REPO, "ArtSources", "Blender", "HeartPickup.blend")
PNG = os.path.join(OUT_DIR, "heart_pickup.png")

VOXEL = 0.085
SHAPE = [
    ".XX.XX.",
    "XXXXXXX",
    "XXXXXXX",
    ".XXXXX.",
    "..XXX..",
    "...X...",
]
PALETTE = {
    0: (128, 128, 128),
    1: (128, 12, 34),     # dark red: sides and bottom
    2: (232, 28, 40),     # bright red: front and back
    3: (196, 22, 58),     # crimson: top faces
    4: (250, 176, 176),   # light pink highlight (glow)
}
DARK, MAIN, TOP, GLOW = 1, 2, 3, 4
# Highlight: (column, row) of the shrunk layers. Unity mirrors X on import, so column 5 here ends up on the left
# lobe as the gameplay camera sees the heart.
HIGHLIGHT = {(5, 1)}


def voxels():
    rows = len(SHAPE)
    full = {(c, r) for r, line in enumerate(SHAPE) for c, ch in enumerate(line) if ch == "X"}
    inner = {(c, r) for (c, r) in full
             if all(n in full for n in ((c - 1, r), (c + 1, r), (c, r - 1), (c, r + 1)))}
    vox = {}
    for (c, r) in full:
        vox[(c - 3, 0, rows - 1 - r)] = (c, r)
    for (c, r) in inner:
        for y in (-1, 1):
            vox[(c - 3, y, rows - 1 - r)] = (c, r)
    return vox


# (normal, corners of the unit cube face, counter-clockwise seen from outside), Blender axes.
FACES = [
    ((1, 0, 0), [(1, 0, 0), (1, 1, 0), (1, 1, 1), (1, 0, 1)]),
    ((-1, 0, 0), [(0, 0, 0), (0, 0, 1), (0, 1, 1), (0, 1, 0)]),
    ((0, 1, 0), [(0, 1, 0), (0, 1, 1), (1, 1, 1), (1, 1, 0)]),
    ((0, -1, 0), [(0, 0, 0), (1, 0, 0), (1, 0, 1), (0, 0, 1)]),
    ((0, 0, 1), [(0, 0, 1), (1, 0, 1), (1, 1, 1), (0, 1, 1)]),
    ((0, 0, -1), [(0, 0, 0), (0, 1, 0), (1, 1, 0), (1, 0, 0)]),
]


def colour(normal, pixel):
    if normal[1] != 0:
        return GLOW if pixel in HIGHLIGHT else MAIN
    if normal[2] > 0:
        return TOP
    return DARK


def write_png(path, rgba):
    """Plain PNG writer: Blender's image buffer resets when the colour space changes, which left the palette black."""
    raw = b"\x00" + bytes(v for p in rgba for v in p)

    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", len(rgba), 1, 8, 6, 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


def palette_image():
    os.makedirs(OUT_DIR, exist_ok=True)
    write_png(PNG, [PALETTE.get(i // 4, PALETTE[0]) + (255,) for i in range(256)])
    old = bpy.data.images.get("heart_pickup.png")
    if old is not None:
        bpy.data.images.remove(old)
    return bpy.data.images.load(PNG)


def material(name, img, glow):
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = img
    tex.interpolation = "Closest"
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    if glow:
        nt.links.new(tex.outputs["Color"], bsdf.inputs["Emission Color"])
        bsdf.inputs["Emission Strength"].default_value = 1.0
    bsdf.inputs["Roughness"].default_value = 1.0
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def build():
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    img = palette_image()
    mats = [material("palette", img, False), material("palette_glow", img, True)]

    mesh = bpy.data.meshes.new("HeartPickup")
    obj = bpy.data.objects.new("HeartPickup", mesh)
    bpy.context.scene.collection.objects.link(obj)
    for m in mats:
        mesh.materials.append(m)

    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    verts = {}
    vox = voxels()

    def vert(p):
        if p not in verts:
            verts[p] = bm.verts.new((p[0] * VOXEL, p[1] * VOXEL, p[2] * VOXEL))
        return verts[p]

    for (x, y, z), pixel in sorted(vox.items()):
        for normal, corners in FACES:
            if (x + normal[0], y + normal[1], z + normal[2]) in vox:
                continue
            # Voxel centred on x and y, standing on z.
            pts = [(x - 0.5 + cx, y - 0.5 + cy, z + cz) for cx, cy, cz in corners]
            face = bm.faces.new([vert(p) for p in pts])
            c = colour(normal, pixel)
            face.material_index = 1 if c == GLOW else 0
            u = (c * 4 + 2) / 256.0
            for loop in face.loops:
                loop[uv].uv = (u, 0.5)
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()

    bpy.ops.wm.save_as_mainfile(filepath=BLEND)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.wm.obj_export(
        filepath=os.path.join(OUT_DIR, "HeartPickup.obj"),
        export_selected_objects=True,
        export_materials=True,
        export_normals=True,
        export_uv=True,
        path_mode="RELATIVE",
        forward_axis="NEGATIVE_Z",
        up_axis="Y",
    )
    return {"voxels": len(vox), "verts": len(mesh.vertices), "faces": len(mesh.polygons)}


result = build()

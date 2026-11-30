"""Voxel boss builder for ProjectB (Sprint 19.6).

Run inside Blender (MCP or Text Editor):

    ns = {}
    exec(open(r"<repo>/ArtSources/Blender/voxel_boss_builder.py").read(), ns)
    exec(open(r"<repo>/ArtSources/Blender/bosses/golem_v2.py").read(), ns)

Conventions (match the existing voxel models):
- Voxel = 0.1 m. Grid coordinates are integers; voxel (i, j, k) spans [i, i + 1] in voxel units.
- Blender axes: X right, -Y is the model's FRONT, Z up, ground at z = 0, model centred on x = 0, y = 0.
- OBJ export uses Blender defaults (forward -Z, up Y): OBJ = (x, z, -y). Unity's OBJ importer negates X,
  so a Blender delta (dx, dy, dz) becomes Unity (-dx, dz, -dy) and the front faces Unity +Z.
- Colour comes from a 256x1 palette texture, 4 px per entry (max 64 colours); every quad's UVs sit on
  the centre of its entry. Material slot 0 = "palette", slot 1 = "palette_glow" (emissive).
- Each Part is exported as its own OBJ with vertices relative to its pivot, so Unity can rotate parts
  procedurally. Pivots and the parent chain go to <prefix>_rig.json.
"""

import json
import math
import os

import bpy

VOXEL = 0.1
PALETTE_WIDTH = 256
PALETTE_STRIDE = 4

# Face directions: (axis, sign).
_DIRS = ((0, 1), (0, -1), (1, 1), (1, -1), (2, 1), (2, -1))


def _hash(x, y, z, seed):
    h = (x * 374761393 + y * 668265263 + z * 2147483647 + seed * 974634601) & 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((h ^ (h >> 16)) & 0xFFFFFF) / float(0x1000000)


def vnoise(x, y, z, scale=6.0, seed=0):
    """Smooth value noise in [0, 1) on a lattice of `scale` voxels."""
    fx, fy, fz = x / scale, y / scale, z / scale
    ix, iy, iz = math.floor(fx), math.floor(fy), math.floor(fz)
    tx, ty, tz = fx - ix, fy - iy, fz - iz
    tx, ty, tz = tx * tx * (3 - 2 * tx), ty * ty * (3 - 2 * ty), tz * tz * (3 - 2 * tz)

    def lerp(a, b, t):
        return a + (b - a) * t

    c = [[[_hash(ix + i, iy + j, iz + k, seed) for k in (0, 1)] for j in (0, 1)] for i in (0, 1)]
    x00 = lerp(c[0][0][0], c[1][0][0], tx)
    x10 = lerp(c[0][1][0], c[1][1][0], tx)
    x01 = lerp(c[0][0][1], c[1][0][1], tx)
    x11 = lerp(c[0][1][1], c[1][1][1], tx)
    return lerp(lerp(x00, x10, ty), lerp(x01, x11, ty), tz)


class Part:
    """A rigid piece of the model. `pivot` is in voxel units (world grid), e.g. a shoulder joint."""

    def __init__(self, name, pivot, parent=None):
        self.name = name
        self.pivot = tuple(float(v) for v in pivot)
        self.parent = parent
        self.vox = {}

    # --- primitives (tests at voxel centres) ---------------------------------------------------
    def _bounds_apply(self, lo, hi, inside, col, glow, carve):
        for x in range(math.floor(lo[0]), math.ceil(hi[0]) + 1):
            for y in range(math.floor(lo[1]), math.ceil(hi[1]) + 1):
                for z in range(math.floor(lo[2]), math.ceil(hi[2]) + 1):
                    if inside(x + 0.5, y + 0.5, z + 0.5):
                        if carve:
                            self.vox.pop((x, y, z), None)
                        else:
                            self.vox[(x, y, z)] = (col, glow)

    def box(self, x0, x1, y0, y1, z0, z1, col=0, glow=False, carve=False):
        """Inclusive integer voxel ranges."""
        for x in range(x0, x1 + 1):
            for y in range(y0, y1 + 1):
                for z in range(z0, z1 + 1):
                    if carve:
                        self.vox.pop((x, y, z), None)
                    else:
                        self.vox[(x, y, z)] = (col, glow)

    def ellipsoid(self, c, r, col=0, glow=False, carve=False):
        cx, cy, cz = c
        rx, ry, rz = r

        def inside(x, y, z):
            return ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 + ((z - cz) / rz) ** 2 <= 1.0

        self._bounds_apply((cx - rx, cy - ry, cz - rz), (cx + rx, cy + ry, cz + rz), inside, col, glow, carve)

    def capsule(self, a, b, r0, r1=None, col=0, glow=False, carve=False):
        """Tapered capsule from point a (radius r0) to point b (radius r1)."""
        r1 = r0 if r1 is None else r1
        ax, ay, az = a
        bx, by, bz = b
        dx, dy, dz = bx - ax, by - ay, bz - az
        ll = dx * dx + dy * dy + dz * dz or 1e-6

        def inside(x, y, z):
            t = max(0.0, min(1.0, ((x - ax) * dx + (y - ay) * dy + (z - az) * dz) / ll))
            px, py, pz = ax + dx * t, ay + dy * t, az + dz * t
            rr = r0 + (r1 - r0) * t
            return (x - px) ** 2 + (y - py) ** 2 + (z - pz) ** 2 <= rr * rr

        rm = max(r0, r1)
        lo = (min(ax, bx) - rm, min(ay, by) - rm, min(az, bz) - rm)
        hi = (max(ax, bx) + rm, max(ay, by) + rm, max(az, bz) + rm)
        self._bounds_apply(lo, hi, inside, col, glow, carve)

    def cone(self, base, tip, r, col=0, glow=False, carve=False):
        self.capsule(base, tip, r, 0.35, col, glow, carve)

    # --- painting ------------------------------------------------------------------------------
    def exposed(self, p, axis=None, sign=None):
        x, y, z = p
        dirs = _DIRS if axis is None else ((axis, sign),)
        for a, s in dirs:
            q = [x, y, z]
            q[a] += s
            if tuple(q) not in self.vox:
                return True
        return False

    def paint(self, fn):
        """fn(p, (col, glow)) -> None to keep, or (col, glow)."""
        changes = {}
        for p, v in self.vox.items():
            nv = fn(p, v)
            if nv is not None:
                changes[p] = nv
        self.vox.update(changes)

    def mirrored(self, name, parent=None):
        m = Part(name, (-self.pivot[0], self.pivot[1], self.pivot[2]), parent if parent is not None else self.parent)
        for (x, y, z), v in self.vox.items():
            m.vox[(-1 - x, y, z)] = v
        return m


class VoxelModel:
    def __init__(self, name, palette):
        if len(palette) > PALETTE_WIDTH // PALETTE_STRIDE:
            raise ValueError("palette is limited to 64 colours")
        self.name = name
        self.palette = palette
        self.parts = []

    def add(self, part):
        self.parts.append(part)
        return part

    def part(self, name):
        return next(p for p in self.parts if p.name == name)

    # --- stats -------------------------------------------------------------------------------
    def bounds(self):
        xs, ys, zs = [], [], []
        for p in self.parts:
            for (x, y, z) in p.vox:
                xs.append(x)
                ys.append(y)
                zs.append(z)
        return (min(xs), max(xs) + 1, min(ys), max(ys) + 1, min(zs), max(zs) + 1)

    def stats(self):
        x0, x1, y0, y1, z0, z1 = self.bounds()
        cols = set()
        for p in self.parts:
            for (x, y, _z) in p.vox:
                cols.add((x, y))
        return {
            "size_m": [round((x1 - x0) * VOXEL, 2), round((y1 - y0) * VOXEL, 2), round((z1 - z0) * VOXEL, 2)],
            "top_area_m2": round(len(cols) * VOXEL * VOXEL, 2),
            "voxels": sum(len(p.vox) for p in self.parts),
        }

    # --- meshing -------------------------------------------------------------------------------
    @staticmethod
    def _greedy_quads(part):
        """Yields (axis, sign, plane, a0, b0, w, h, key) quads with key = (col, glow)."""
        vox = part.vox
        for axis, sign in _DIRS:
            u, v = (axis + 1) % 3, (axis + 2) % 3
            slices = {}
            for p, key in vox.items():
                q = list(p)
                q[axis] += sign
                if tuple(q) in vox:
                    continue
                plane = p[axis] + (1 if sign > 0 else 0)
                slices.setdefault(plane, {})[(p[u], p[v])] = key
            for plane, mask in slices.items():
                done = set()
                for (a, b) in sorted(mask, key=lambda t: (t[1], t[0])):
                    if (a, b) in done:
                        continue
                    key = mask[(a, b)]
                    w = 1
                    while (a + w, b) in mask and (a + w, b) not in done and mask[(a + w, b)] == key:
                        w += 1
                    h = 1
                    while all((a + i, b + h) in mask and (a + i, b + h) not in done and mask[(a + i, b + h)] == key
                              for i in range(w)):
                        h += 1
                    for i in range(w):
                        for j in range(h):
                            done.add((a + i, b + j))
                    yield axis, sign, plane, a, b, w, h, key

    def _materials(self, image):
        mats = []
        for name, glow in (("palette", False), ("palette_glow", True)):
            mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
            mat.use_nodes = True
            nt = mat.node_tree
            nt.nodes.clear()
            out = nt.nodes.new("ShaderNodeOutputMaterial")
            bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
            tex = nt.nodes.new("ShaderNodeTexImage")
            tex.image = image
            tex.interpolation = "Closest"
            nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
            if glow:
                nt.links.new(tex.outputs["Color"], bsdf.inputs["Emission Color"])
                bsdf.inputs["Emission Strength"].default_value = 1.8
            bsdf.inputs["Roughness"].default_value = 0.9
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
            mats.append(mat)
        return mats

    def palette_image(self):
        name = self.name.lower() + "_palette"
        img = bpy.data.images.get(name)
        if img is None or tuple(img.size) != (PALETTE_WIDTH, 1):
            if img is not None:
                bpy.data.images.remove(img)
            img = bpy.data.images.new(name, PALETTE_WIDTH, 1, alpha=False)
        px = [0.5, 0.5, 0.5, 1.0] * PALETTE_WIDTH
        for i, hx in enumerate(self.palette):
            r, g, b = (int(hx[k:k + 2], 16) / 255.0 for k in (1, 3, 5))
            for j in range(PALETTE_STRIDE):
                o = (i * PALETTE_STRIDE + j) * 4
                px[o:o + 4] = [r, g, b, 1.0]
        img.colorspace_settings.name = "sRGB"
        img.pixels = px
        img.update()
        return img

    def build(self, collection_name=None):
        """(Re)creates one Blender object per part. Objects sit at their world pivots, unparented."""
        coll_name = collection_name or self.name
        coll = bpy.data.collections.get(coll_name)
        if coll is None:
            coll = bpy.data.collections.new(coll_name)
            bpy.context.scene.collection.children.link(coll)
        for o in list(coll.objects):
            me = o.data
            bpy.data.objects.remove(o)
            if me is not None and me.users == 0:
                bpy.data.meshes.remove(me)

        img = self.palette_image()
        mats = self._materials(img)
        report = {}
        for part in self.parts:
            verts, faces, uvs, mat_idx = [], [], [], []
            px, py, pz = part.pivot
            for axis, sign, plane, a, b, w, h, (col, glow) in self._greedy_quads(part):
                u, v = (axis + 1) % 3, (axis + 2) % 3
                corners = ((a, b), (a + w, b), (a + w, b + h), (a, b + h))
                if sign < 0:
                    corners = corners[::-1]
                base = len(verts)
                for ca, cb in corners:
                    q = [0.0, 0.0, 0.0]
                    q[axis] = plane
                    q[u] = ca
                    q[v] = cb
                    verts.append(((q[0] - px) * VOXEL, (q[1] - py) * VOXEL, (q[2] - pz) * VOXEL))
                faces.append((base, base + 1, base + 2, base + 3))
                uvs.append(((col * PALETTE_STRIDE + PALETTE_STRIDE * 0.5) / PALETTE_WIDTH, 0.5))
                mat_idx.append(1 if glow else 0)
            me = bpy.data.meshes.new(f"{self.name}_{part.name}")
            me.from_pydata(verts, [], faces)
            me.materials.append(mats[0])
            me.materials.append(mats[1])
            uv_layer = me.uv_layers.new(name="UVMap")
            for fi, poly in enumerate(me.polygons):
                poly.material_index = mat_idx[fi]
                for li in poly.loop_indices:
                    uv_layer.data[li].uv = uvs[fi]
            me.validate()
            me.update()
            obj = bpy.data.objects.new(f"{self.name}_{part.name}", me)
            obj.location = (px * VOXEL, py * VOXEL, pz * VOXEL)
            coll.objects.link(obj)
            report[part.name] = {"quads": len(faces), "voxels": len(part.vox)}
        return report

    # --- export --------------------------------------------------------------------------------
    def export(self, out_dir, palette_png_name=None):
        os.makedirs(out_dir, exist_ok=True)
        img = self.palette_image()
        png = palette_png_name or (self.name.lower() + ".png")
        img.filepath_raw = os.path.join(out_dir, png)
        img.file_format = "PNG"
        img.save()

        win = bpy.context.window_manager.windows[0]
        area = next((a for a in win.screen.areas if a.type == "VIEW_3D"), win.screen.areas[0])
        rig = {"model": self.name, "voxel": VOXEL, "palette": png, "parts": []}
        by_name = {p.name: p for p in self.parts}
        for part in self.parts:
            obj = bpy.data.objects[f"{self.name}_{part.name}"]
            saved = obj.location.copy()
            obj.location = (0.0, 0.0, 0.0)
            with bpy.context.temp_override(window=win, area=area):
                bpy.ops.object.select_all(action="DESELECT")
                obj.select_set(True)
                bpy.context.view_layer.objects.active = obj
                bpy.ops.wm.obj_export(
                    filepath=os.path.join(out_dir, f"{self.name}_{part.name}.obj"),
                    export_selected_objects=True,
                    export_materials=True,
                    export_uv=True,
                    export_normals=True,
                    forward_axis="NEGATIVE_Z",
                    up_axis="Y",
                )
            obj.location = saved
            parent = by_name.get(part.parent) if part.parent else None
            ref = parent.pivot if parent else (0.0, 0.0, 0.0)
            dx, dy, dz = (part.pivot[i] - ref[i] for i in range(3))
            rig["parts"].append({
                "name": part.name,
                "mesh": f"{self.name}_{part.name}",
                "parent": part.parent,
                # Unity local position relative to the parent pivot (or the model root).
                "localPosition": [round(-dx * VOXEL, 4), round(dz * VOXEL, 4), round(-dy * VOXEL, 4)],
            })
        rig["stats"] = self.stats()
        with open(os.path.join(out_dir, f"{self.name}_rig.json"), "w", encoding="utf-8") as f:
            json.dump(rig, f, indent=2)
        return rig

"""Rasterize stroke-only line icons (24x24 SVG, single <path>) into white PNGs with transparent background.

Sprint 21.6: Constellation star icons. No third-party SVG renderer is needed: the script parses the path
data (M L H V C S Q T A Z, absolute and relative), flattens curves and arcs to polylines and strokes them with
round caps and joins using Pillow, supersampled 4x for anti-aliasing.

Usage:
    python tools/rasterize_line_icons.py ArtSources/Icons/Constellation Assets/_UI/Icons/Constellation --size 256
"""
import argparse
import math
import os
import re
import sys

from PIL import Image, ImageDraw

TOKEN = re.compile(r"[MmLlHhVvCcSsQqTtAaZz]|[-+]?(?:\d*\.\d+|\d+\.?)(?:[eE][-+]?\d+)?")


def parse_svg(text):
    width = re.search(r'stroke-width="([\d.]+)"', text)
    d = re.search(r'\sd="([^"]+)"', text)
    if not d:
        raise ValueError("no path data")
    return d.group(1), float(width.group(1)) if width else 2.0


def arc_points(x1, y1, rx, ry, phi_deg, large, sweep, x2, y2, steps_per_rad=10):
    """SVG endpoint arc -> list of points (excluding the start point)."""
    if rx == 0 or ry == 0:
        return [(x2, y2)]
    phi = math.radians(phi_deg)
    cp, sp = math.cos(phi), math.sin(phi)
    dx, dy = (x1 - x2) / 2.0, (y1 - y2) / 2.0
    x1p = cp * dx + sp * dy
    y1p = -sp * dx + cp * dy
    rx, ry = abs(rx), abs(ry)
    lam = (x1p * x1p) / (rx * rx) + (y1p * y1p) / (ry * ry)
    if lam > 1:
        s = math.sqrt(lam)
        rx *= s
        ry *= s
    num = rx * rx * ry * ry - rx * rx * y1p * y1p - ry * ry * x1p * x1p
    den = rx * rx * y1p * y1p + ry * ry * x1p * x1p
    coef = math.sqrt(max(0.0, num / den)) if den else 0.0
    if large == sweep:
        coef = -coef
    cxp = coef * rx * y1p / ry
    cyp = -coef * ry * x1p / rx
    cx = cp * cxp - sp * cyp + (x1 + x2) / 2.0
    cy = sp * cxp + cp * cyp + (y1 + y2) / 2.0

    def ang(ux, uy, vx, vy):
        a = math.atan2(ux * vy - uy * vx, ux * vx + uy * vy)
        return a

    t1 = ang(1, 0, (x1p - cxp) / rx, (y1p - cyp) / ry)
    dt = ang((x1p - cxp) / rx, (y1p - cyp) / ry, (-x1p - cxp) / rx, (-y1p - cyp) / ry)
    if not sweep and dt > 0:
        dt -= 2 * math.pi
    elif sweep and dt < 0:
        dt += 2 * math.pi
    n = max(4, int(abs(dt) * steps_per_rad * max(rx, ry) / 4.0) + 4)
    pts = []
    for i in range(1, n + 1):
        t = t1 + dt * i / n
        x = cp * rx * math.cos(t) - sp * ry * math.sin(t) + cx
        y = sp * rx * math.cos(t) + cp * ry * math.sin(t) + cy
        pts.append((x, y))
    return pts


def cubic(p0, p1, p2, p3, n=24):
    out = []
    for i in range(1, n + 1):
        t = i / n
        mt = 1 - t
        x = mt ** 3 * p0[0] + 3 * mt * mt * t * p1[0] + 3 * mt * t * t * p2[0] + t ** 3 * p3[0]
        y = mt ** 3 * p0[1] + 3 * mt * mt * t * p1[1] + 3 * mt * t * t * p2[1] + t ** 3 * p3[1]
        out.append((x, y))
    return out


def quad(p0, p1, p2, n=16):
    out = []
    for i in range(1, n + 1):
        t = i / n
        mt = 1 - t
        out.append((mt * mt * p0[0] + 2 * mt * t * p1[0] + t * t * p2[0],
                    mt * mt * p0[1] + 2 * mt * t * p1[1] + t * t * p2[1]))
    return out


def path_to_polylines(d):
    tokens = TOKEN.findall(d)
    i = 0
    cmd = None
    cur = (0.0, 0.0)
    start = (0.0, 0.0)
    last_ctrl = None
    polylines = []
    poly = None

    def num():
        nonlocal i
        v = float(tokens[i])
        i += 1
        return v

    def is_num(k):
        return k < len(tokens) and not tokens[k].isalpha()

    while i < len(tokens):
        if tokens[i].isalpha():
            cmd = tokens[i]
            i += 1
        rel = cmd.islower()
        c = cmd.upper()
        if c == "Z":
            if poly is not None:
                poly.append(start)
                polylines.append(poly)
                poly = None
            cur = start
            last_ctrl = None
            continue
        if not is_num(i):
            break
        ox, oy = cur if rel else (0.0, 0.0)
        if c == "M":
            x, y = num() + ox, num() + oy
            if poly is not None:
                polylines.append(poly)
            poly = [(x, y)]
            cur = start = (x, y)
            cmd = "l" if rel else "L"
            last_ctrl = None
        elif c == "L":
            x, y = num() + ox, num() + oy
            poly.append((x, y))
            cur = (x, y)
            last_ctrl = None
        elif c == "H":
            x = num() + (cur[0] if rel else 0.0)
            cur = (x, cur[1])
            poly.append(cur)
            last_ctrl = None
        elif c == "V":
            y = num() + (cur[1] if rel else 0.0)
            cur = (cur[0], y)
            poly.append(cur)
            last_ctrl = None
        elif c == "C":
            p1 = (num() + ox, num() + oy)
            p2 = (num() + ox, num() + oy)
            p3 = (num() + ox, num() + oy)
            poly.extend(cubic(cur, p1, p2, p3))
            last_ctrl = p2
            cur = p3
        elif c == "S":
            p1 = (2 * cur[0] - last_ctrl[0], 2 * cur[1] - last_ctrl[1]) if last_ctrl else cur
            p2 = (num() + ox, num() + oy)
            p3 = (num() + ox, num() + oy)
            poly.extend(cubic(cur, p1, p2, p3))
            last_ctrl = p2
            cur = p3
        elif c == "Q":
            p1 = (num() + ox, num() + oy)
            p2 = (num() + ox, num() + oy)
            poly.extend(quad(cur, p1, p2))
            last_ctrl = p1
            cur = p2
        elif c == "T":
            p1 = (2 * cur[0] - last_ctrl[0], 2 * cur[1] - last_ctrl[1]) if last_ctrl else cur
            p2 = (num() + ox, num() + oy)
            poly.extend(quad(cur, p1, p2))
            last_ctrl = p1
            cur = p2
        elif c == "A":
            rx, ry, phi = num(), num(), num()
            large, sweep = int(num()), int(num())
            x, y = num() + ox, num() + oy
            poly.extend(arc_points(cur[0], cur[1], rx, ry, phi, large, sweep, x, y))
            cur = (x, y)
            last_ctrl = None
        else:
            raise ValueError("unsupported command " + cmd)
    if poly is not None:
        polylines.append(poly)
    return polylines


def render(svg_text, size, ss=4, pad=0.0):
    d, stroke = parse_svg(svg_text)
    big = size * ss
    scale = big / (24.0 + 2 * pad)
    img = Image.new("L", (big, big), 0)
    draw = ImageDraw.Draw(img)
    w = stroke * scale
    r = w / 2.0
    for poly in path_to_polylines(d):
        pts = [((x + pad) * scale, (y + pad) * scale) for x, y in poly]
        if len(pts) == 1:
            pts = pts * 2
        for a, b in zip(pts, pts[1:]):
            draw.line([a, b], fill=255, width=max(1, int(round(w))))
        for x, y in pts:
            draw.ellipse([x - r, y - r, x + r, y + r], fill=255)
    alpha = img.resize((size, size), Image.LANCZOS)
    out = Image.new("RGBA", (size, size), (255, 255, 255, 0))
    out.putalpha(alpha)
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("src")
    ap.add_argument("dst")
    ap.add_argument("--size", type=int, default=256)
    ap.add_argument("--pad", type=float, default=0.0, help="extra padding in 24-unit icon space")
    args = ap.parse_args()
    os.makedirs(args.dst, exist_ok=True)
    count = 0
    for name in sorted(os.listdir(args.src)):
        if not name.endswith(".svg"):
            continue
        with open(os.path.join(args.src, name), encoding="utf-8") as f:
            img = render(f.read(), args.size, pad=args.pad)
        img.save(os.path.join(args.dst, name[:-4] + ".png"))
        count += 1
    print(f"rasterized {count} icons -> {args.dst}")
    return 0


if __name__ == "__main__":
    sys.exit(main())

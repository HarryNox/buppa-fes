"""Shared helpers for the night-festival arena: palette texture and a small mesh builder.

All geometry is authored in Blender units (1 unit = 1 m), Z up. A part's local front faces -Y,
which becomes +Z (forward) in Unity with the FBX settings used by build_arena.py.
Every face is coloured by naming a palette cell; the face's UVs all sit on that cell's centre.
"""
import math
import random
from contextlib import contextmanager

from mathutils import Matrix, Vector

TAU = math.tau

# --------------------------------------------------------------------------------------------
# Palette: 256x256 texture, 16x16 cells of 16 px.
#   rows 0-7   opaque colours      (material slot M_Arena_Palette)
#   rows 8-11  emissive colours    (material slot M_Arena_Emissive)
#   rows 12-13 sky cells           (material slot M_Arena_Sky)
#   rows 14-15 sky gradient strip, horizon (u=0) -> zenith (u=1)
# --------------------------------------------------------------------------------------------
OPAQUE = [
    # night / backdrop
    ("navy_deep", "0b1033"), ("navy", "1a2460"), ("indigo", "2b2d6e"), ("dusk_purple", "4a2f73"),
    ("mtn_far", "343a80"), ("mtn_far_lit", "3d4590"), ("mtn_near", "1f2352"), ("mtn_near_lit", "282d63"),
    ("house_wall", "56527a"), ("house_wall_lit", "6a6690"), ("house_roof", "28263f"), ("house_roof_lit", "34314f"),
    # ground & plants
    ("grass_dark", "1f4a39"), ("grass", "2a5e45"), ("grass_light", "3a7650"), ("moss", "4a8a55"),
    ("leaf_dark", "1d5a3e"), ("leaf", "2b7a48"), ("leaf_light", "4ea35d"), ("leaf_pop", "6cc46a"),
    ("cedar", "1e4d3f"), ("cedar_light", "2c6a52"), ("bark", "4f3424"), ("bark_light", "6b4a33"),
    ("sand", "e3c491"), ("sand_dark", "cfa874"), ("sand_light", "f0d7a8"), ("dirt", "ad8a62"),
    ("stone", "b8b1aa"), ("stone_dark", "8d8890"), ("stone_light", "d9d3c9"), ("curb", "9f9aa3"),
    # wood & structure
    ("wood", "96633b"), ("wood_dark", "5f3c25"), ("wood_light", "c99158"), ("wood_pale", "e2b77d"),
    ("vermilion", "ea4a2e"), ("vermilion_dark", "b3321f"), ("red", "dc2c3c"), ("red_dark", "9d1d2c"),
    ("white", "f7f3eb"), ("cream", "fff0cf"), ("canvas", "f1e7d3"), ("black", "1d1a23"),
    ("charcoal", "36313e"), ("grey", "6d6a77"), ("roof_tile", "3b3653"), ("roof_tile_light", "544d70"),
    # pop accents
    ("pink", "ff5aa8"), ("pink_light", "ffb6d8"), ("cyan", "2fd3e6"), ("cyan_light", "aef1f8"),
    ("yellow", "ffd23f"), ("orange", "ff8a2a"), ("green_pop", "4fd26a"), ("blue_pop", "3d7dff"),
    ("blue_light", "9fc6ff"), ("purple_pop", "9b5cff"), ("purple_light", "cfb3ff"), ("gold", "e9b43c"),
    # food & props
    ("water", "47c4ea"), ("water_deep", "2389c4"), ("fish_orange", "ff6a1f"), ("fish_red", "f23a2a"),
    ("takoyaki", "b8722f"), ("sauce", "5a2a14"), ("apple_red", "e3172f"), ("ice", "eef8ff"),
    ("syrup_red", "ff3b5c"), ("syrup_blue", "3aa6ff"), ("syrup_green", "6ee06e"), ("rope", "eadcae"),
    ("mask_white", "fbf8f2"), ("plush_brown", "b07a4f"), ("can_silver", "c9ccd6"), ("box_teal", "2bb3a0"),
]

EMISSIVE = [
    ("lantern_red", "ff3a2a"), ("lantern_orange", "ff9533"), ("lantern_warm", "ffd98a"), ("lantern_pink", "ff6eb4"),
    ("bulb", "fff0b3"), ("neon_pink", "ff2e9a"), ("neon_cyan", "29f0ff"), ("neon_yellow", "ffe14d"),
    ("sign_white", "fff5e1"), ("sign_yellow", "ffd34d"), ("sign_pink", "ffc2df"), ("sign_cyan", "bdf6ff"),
    ("window_warm", "ffc35a"), ("window_orange", "ff9440"), ("window_cool", "a6e4ff"), ("e_red", "ff2e3f"),
    ("e_white", "ffffff"), ("e_orange", "ff7a1a"), ("e_green", "5ee86e"), ("e_blue", "3f7dff"),
    ("e_brown", "a85a22"), ("e_black", "2a1f2a"), ("e_purple", "b06bff"), ("e_gold", "ffc43d"),
]

SKY = [
    ("star", "ffffff"), ("star_warm", "fff1c9"), ("star_blue", "c9dcff"), ("moon", "fff4cc"),
    ("moon_shade", "e9dcae"), ("moon_halo", "33397a"), ("moon_halo2", "262c66"),
]

SKY_GRADIENT = [(0.00, "8a4383"), (0.07, "5e3a86"), (0.20, "2e3277"), (0.45, "16205a"), (1.00, "080c28")]

GRID = 16
CELL = 16
SIZE = 256
KIND_SLOT = {"o": 0, "e": 1, "s": 2}
MATERIAL_NAMES = ["M_Arena_Palette", "M_Arena_Emissive", "M_Arena_Sky"]


def hex_rgb(h):
    return tuple(int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4))


def clamp01(t):
    return 0.0 if t < 0.0 else 1.0 if t > 1.0 else t


def gradient_rgb(t):
    t = clamp01(t)
    for (t0, h0), (t1, h1) in zip(SKY_GRADIENT, SKY_GRADIENT[1:]):
        if t <= t1:
            k = (t - t0) / (t1 - t0) if t1 > t0 else 0.0
            a, b = hex_rgb(h0), hex_rgb(h1)
            return tuple(a[i] + (b[i] - a[i]) * k for i in range(3))
    return hex_rgb(SKY_GRADIENT[-1][1])


class Palette:
    GRAD_V = 1.0 - (14 * CELL + CELL) / SIZE  # centre of the 32 px gradient band

    def __init__(self):
        self.cells = {}
        for lst, start, kind, cap in ((OPAQUE, 0, "o", 128), (EMISSIVE, 128, "e", 64), (SKY, 192, "s", 32)):
            assert len(lst) <= cap, f"too many {kind} colours"
            for i, (name, hx) in enumerate(lst):
                assert name not in self.cells, name
                idx = start + i
                self.cells[name] = (idx % GRID, idx // GRID, kind, hx)

    def uv(self, name):
        cx, cy, _, _ = self.cells[name]
        return ((cx + 0.5) / GRID, 1.0 - (cy + 0.5) / GRID)

    def slot(self, col):
        if isinstance(col, tuple):  # ("grad", [t, ...]) per-corner sky gradient
            return KIND_SLOT["s"]
        return KIND_SLOT[self.cells[col][2]]

    @staticmethod
    def grad_uv(t):
        return (0.03 + 0.94 * clamp01(t), Palette.GRAD_V)

    def pixels(self, emission_mask=False):
        """RGBA floats, bottom row first (Blender image layout)."""
        buf = [0.0] * (SIZE * SIZE * 4)

        def fill(x0, ytop0, w, h, rgb):
            for yt in range(ytop0, ytop0 + h):
                y = SIZE - 1 - yt
                row = (y * SIZE) * 4
                for x in range(x0, x0 + w):
                    i = row + x * 4
                    buf[i:i + 4] = (rgb[0], rgb[1], rgb[2], 1.0)

        unused = (0.0, 0.0, 0.0) if emission_mask else hex_rgb("7f7f7f")
        fill(0, 0, SIZE, SIZE, unused)
        for name, (cx, cy, kind, hx) in self.cells.items():
            if emission_mask and kind != "e":
                rgb = (0.0, 0.0, 0.0)
            else:
                rgb = hex_rgb(hx)
            fill(cx * CELL, cy * CELL, CELL, CELL, rgb)
        if not emission_mask:
            for x in range(SIZE):
                t = (x / (SIZE - 1) - 0.03) / 0.94
                fill(x, 14 * CELL, 1, 2 * CELL, gradient_rgb(t))
        return buf

    def as_json(self):
        out = {"texture_size": SIZE, "cell_px": CELL, "slots": MATERIAL_NAMES, "cells": {}}
        for name, (cx, cy, kind, hx) in sorted(self.cells.items(), key=lambda kv: (kv[1][1], kv[1][0])):
            u, v = self.uv(name)
            out["cells"][name] = {"cell": [cx, cy], "hex": "#" + hx, "kind": {"o": "opaque", "e": "emissive", "s": "sky"}[kind],
                                  "uv": [round(u, 5), round(v, 5)]}
        out["sky_gradient"] = {"rows": [14, 15], "u_horizon": 0.03, "u_zenith": 0.97,
                               "stops": [["%.2f" % t, "#" + h] for t, h in SKY_GRADIENT]}
        return out


# --------------------------------------------------------------------------------------------
# Mesh builder
# --------------------------------------------------------------------------------------------
class MB:
    """Accumulates polygons in world space of the current transform stack."""

    def __init__(self):
        self.V = []
        self.F = []
        self.C = []
        self.M = Matrix.Identity(4)
        self._stack = []

    # ---- transforms
    @contextmanager
    def at(self, loc=(0.0, 0.0, 0.0), rz=0.0, rx=0.0, ry=0.0, s=None):
        m = Matrix.Translation(Vector(loc)) @ Matrix.Rotation(rz, 4, "Z") @ Matrix.Rotation(ry, 4, "Y") @ Matrix.Rotation(rx, 4, "X")
        if s is not None:
            sx, sy, sz = (s, s, s) if isinstance(s, (int, float)) else s
            m = m @ Matrix.Diagonal((sx, sy, sz, 1.0))
        self._stack.append(self.M)
        self.M = self.M @ m
        try:
            yield
        finally:
            self.M = self._stack.pop()

    def world(self, p):
        return self.M @ Vector(p)

    # ---- raw
    def poly(self, pts, col):
        if self.M.to_3x3().determinant() < 0:
            pts = pts[::-1]
            if isinstance(col, tuple):
                col = (col[0], col[1][::-1])
        base = len(self.V)
        M = self.M
        for p in pts:
            self.V.append(tuple(M @ Vector(p)))
        self.F.append(tuple(range(base, base + len(pts))))
        self.C.append(col)

    def poly_facing(self, pts, col, eye):
        """Polygon whose winding is chosen so its front side faces the (local) point eye."""
        v = [Vector(p) for p in pts]
        nrm = (v[1] - v[0]).cross(v[2] - v[0])
        fc = sum(v, Vector()) / len(v)
        if nrm.dot(Vector(eye) - fc) < 0:
            pts = pts[::-1]
            if isinstance(col, tuple):
                col = (col[0], col[1][::-1])
        self.poly(pts, col)

    def merge(self, other):
        base = len(self.V)
        for p in other.V:
            self.V.append(tuple(self.M @ Vector(p)))
        flip = self.M.to_3x3().determinant() < 0
        for f, c in zip(other.F, other.C):
            f2 = tuple(base + i for i in f)
            self.F.append(f2[::-1] if flip else f2)
            self.C.append(c)

    def tri_count(self):
        return sum(len(f) - 2 for f in self.F)

    # ---- primitives
    def hexa(self, b, t, col, skip=""):
        """b, t: 4 bottom / top corners, counter-clockwise seen from above."""
        cols = _faces_cols(col)
        b0, b1, b2, b3 = b
        t0, t1, t2, t3 = t
        if "b" not in skip:
            self.poly([b0, b3, b2, b1], cols["bottom"])
        if "t" not in skip:
            self.poly([t0, t1, t2, t3], cols["top"])
        if "f" not in skip:
            self.poly([b0, b1, t1, t0], cols["front"])
        if "k" not in skip:
            self.poly([b2, b3, t3, t2], cols["back"])
        if "l" not in skip:
            self.poly([b3, b0, t0, t3], cols["left"])
        if "r" not in skip:
            self.poly([b1, b2, t2, t1], cols["right"])

    def box(self, x0, y0, z0, x1, y1, z1, col, skip=""):
        b = [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0)]
        t = [(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]
        self.hexa(b, t, col, skip)

    def boxc(self, cx, cy, cz, sx, sy, sz, col, skip=""):
        self.box(cx - sx / 2, cy - sy / 2, cz - sz / 2, cx + sx / 2, cy + sy / 2, cz + sz / 2, col, skip)

    def slab(self, top4, thick, col, skip=""):
        """Slanted plate: top4 CCW from above, extruded straight down by thick."""
        b = [(p[0], p[1], p[2] - thick) for p in top4]
        self.hexa(b, top4, col, skip)

    def lathe(self, prof, n, col, phase=0.0, cap_bot=True, cap_top=True, inward=False):
        """Surface of revolution around local Z. prof: [(r, z)] bottom -> top. col: name, list per band, or f(i, j)."""
        rings = []
        for r, z in prof:
            rings.append([(r * math.cos(phase + TAU * j / n), r * math.sin(phase + TAU * j / n), z) for j in range(n)])
        nb = len(prof) - 1
        if callable(col):
            colf = col
        elif isinstance(col, list):
            colf = lambda i, j: col[min(i, len(col) - 1)]
        else:
            colf = lambda i, j: col
        for i in range(nb):
            r0, r1 = prof[i][0], prof[i + 1][0]
            for j in range(n):
                j2 = (j + 1) % n
                A, B, C, D = rings[i][j], rings[i][j2], rings[i + 1][j2], rings[i + 1][j]
                if r0 < 1e-9:
                    f = [A, C, D]
                elif r1 < 1e-9:
                    f = [A, B, C]
                else:
                    f = [A, B, C, D]
                self.poly(f[::-1] if inward else f, colf(i, j))
        if cap_bot and prof[0][0] > 1e-9:
            f = rings[0][::-1]
            self.poly(f[::-1] if inward else f, colf(0, 0))
        if cap_top and prof[-1][0] > 1e-9:
            f = rings[-1]
            self.poly(f[::-1] if inward else f, colf(nb - 1, 0))

    def cyl(self, r, z0, z1, n, col, cap_bot=False, cap_top=True, r_top=None, phase=None):
        rt = r if r_top is None else r_top
        ph = (math.pi / n) if phase is None else phase
        self.lathe([(r, z0), (rt, z1)], n, col, phase=ph, cap_bot=cap_bot, cap_top=cap_top)

    def cone(self, r, z0, z1, n, col, cap_bot=True, phase=0.0):
        self.lathe([(r, z0), (0.0, z1)], n, col, phase=phase, cap_bot=cap_bot)

    def tube(self, p0, p1, r, n, col, caps=False):
        """Prism of n sides between two local points."""
        p0, p1 = Vector(p0), Vector(p1)
        d = p1 - p0
        if d.length < 1e-6:
            return
        d.normalize()
        ref = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))
        u = d.cross(ref).normalized()
        v = d.cross(u)
        ring0, ring1 = [], []
        for k in range(n):
            a = TAU * k / n + math.pi / n
            off = u * (math.cos(a) * r) + v * (math.sin(a) * r)
            ring0.append(tuple(p0 + off))
            ring1.append(tuple(p1 + off))
        for k in range(n):
            k2 = (k + 1) % n
            self.poly([ring0[k], ring0[k2], ring1[k2], ring1[k]], col)
        if caps:
            self.poly(ring0[::-1], col)
            self.poly(ring1, col)

    def extrude_xz(self, pts, y0, y1, col, back=True):
        """Polygon drawn in the XZ plane (x right, z up, seen from -Y), extruded from y0 (front) to y1."""
        cols = _faces_cols(col)
        if _area2(pts) < 0:
            pts = pts[::-1]
        self.poly([(x, y0, z) for x, z in pts], cols["front"])
        if back:
            self.poly([(x, y1, z) for x, z in reversed(pts)], cols["back"])
        n = len(pts)
        for i in range(n):
            a, b = pts[i], pts[(i + 1) % n]
            self.poly([(a[0], y0, a[1]), (a[0], y1, a[1]), (b[0], y1, b[1]), (b[0], y0, b[1])], cols["side"])

    def extrude_xy(self, pts, z0, z1, col, bottom=False):
        """Polygon in the XY plane (seen from above), extruded from z0 up to z1."""
        cols = _faces_cols(col)
        if _area2(pts) < 0:
            pts = pts[::-1]
        self.poly([(x, y, z1) for x, y in pts], cols["top"])
        if bottom:
            self.poly([(x, y, z0) for x, y in reversed(pts)], cols["bottom"])
        n = len(pts)
        for i in range(n):
            a, b = pts[i], pts[(i + 1) % n]
            self.poly([(a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1)], cols["side"])

    def disc_xz(self, cx, cz, rx, rz, n, y0, depth, col, back=False, phase=0.0):
        """Elliptical badge facing -Y (front face at y0, extruded towards +Y by depth)."""
        pts = [(cx + rx * math.cos(phase + TAU * k / n), cz + rz * math.sin(phase + TAU * k / n)) for k in range(n)]
        self.extrude_xz(pts, y0, y0 + depth, col, back=back)

    def ring_xz(self, cx, cz, r0, r1, n, y0, depth, col):
        """Flat annulus facing -Y (front face plus outer rim)."""
        for k in range(n):
            a0, a1 = TAU * k / n, TAU * (k + 1) / n
            o0 = (cx + r1 * math.cos(a0), cz + r1 * math.sin(a0))
            o1 = (cx + r1 * math.cos(a1), cz + r1 * math.sin(a1))
            i1 = (cx + r0 * math.cos(a1), cz + r0 * math.sin(a1))
            i0 = (cx + r0 * math.cos(a0), cz + r0 * math.sin(a0))
            self.poly([(x, y0, z) for x, z in (o0, o1, i1, i0)], col)
            self.poly([(o0[0], y0, o0[1]), (o0[0], y0 + depth, o0[1]), (o1[0], y0 + depth, o1[1]), (o1[0], y0, o1[1])], col)

    def convex(self, verts, faces, col, center=None):
        """Closed convex-ish shell; every face is oriented away from center."""
        c = Vector(center) if center is not None else sum((Vector(v) for v in verts), Vector()) / len(verts)
        for f in faces:
            pts = [Vector(verts[i]) for i in f]
            nrm = (pts[1] - pts[0]).cross(pts[2] - pts[0])
            fc = sum(pts, Vector()) / len(pts)
            if nrm.dot(fc - c) < 0:
                pts = pts[::-1]
            self.poly([tuple(p) for p in pts], col(f) if callable(col) else col)

    def octa(self, c, r, col):
        x, y, z = c
        v = [(x + r, y, z), (x - r, y, z), (x, y + r, z), (x, y - r, z), (x, y, z + r), (x, y, z - r)]
        f = [(0, 2, 4), (2, 1, 4), (1, 3, 4), (3, 0, 4), (2, 0, 5), (1, 2, 5), (3, 1, 5), (0, 3, 5)]
        self.convex(v, f, col, center=c)

    def ico(self, c, r, col, sub=0, s=(1, 1, 1), rng=None, jitter=0.0):
        v, f = icosphere(sub)
        out = []
        for p in v:
            j = 1.0 + (rng.uniform(-jitter, jitter) if rng else 0.0)
            out.append((c[0] + p[0] * r * s[0] * j, c[1] + p[1] * r * s[1] * j, c[2] + p[2] * r * s[2] * j))
        self.convex(out, f, col, center=c)


def _faces_cols(col):
    if isinstance(col, dict):
        side = col.get("side", "white")
        return {
            "top": col.get("top", side), "bottom": col.get("bottom", side), "front": col.get("front", side),
            "back": col.get("back", side), "left": col.get("left", side), "right": col.get("right", side),
            "side": side,
        }
    return {k: col for k in ("top", "bottom", "front", "back", "left", "right", "side")}


def _area2(pts):
    return sum(pts[i][0] * pts[(i + 1) % len(pts)][1] - pts[(i + 1) % len(pts)][0] * pts[i][1] for i in range(len(pts)))


_ICO_CACHE = {}


def icosphere(sub):
    if sub in _ICO_CACHE:
        return _ICO_CACHE[sub]
    t = (1.0 + 5 ** 0.5) / 2.0
    v = [(-1, t, 0), (1, t, 0), (-1, -t, 0), (1, -t, 0), (0, -1, t), (0, 1, t), (0, -1, -t), (0, 1, -t),
         (t, 0, -1), (t, 0, 1), (-t, 0, -1), (-t, 0, 1)]
    v = [tuple(c / Vector(p).length for c in p) for p in v]
    f = [(0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6), (7, 1, 8),
         (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1)]
    for _ in range(sub):
        mid = {}
        nf = []

        def m(a, b):
            key = (min(a, b), max(a, b))
            if key not in mid:
                p = (Vector(v[a]) + Vector(v[b])).normalized()
                v.append(tuple(p))
                mid[key] = len(v) - 1
            return mid[key]

        for a, b, c in f:
            ab, bc, ca = m(a, b), m(b, c), m(c, a)
            nf += [(a, ab, ca), (b, bc, ab), (c, ca, bc), (ab, bc, ca)]
        f = nf
    _ICO_CACHE[sub] = (v, f)
    return v, f


def sag_points(a, b, sag, segs):
    a, b = Vector(a), Vector(b)
    out = []
    for i in range(segs + 1):
        t = i / segs
        p = a.lerp(b, t)
        p.z -= sag * 4.0 * t * (1.0 - t)
        out.append(p)
    return out


def polar(r, ang_deg, z=0.0):
    a = math.radians(ang_deg)
    return (r * math.cos(a), r * math.sin(a), z)


def face_center_rz(ang_deg):
    """Rotation about Z that turns a part whose front faces -Y towards the arena centre."""
    return math.radians(ang_deg) - math.pi / 2.0


def rng_for(*key):
    return random.Random(_stable_hash(key))


def _stable_hash(key):
    h = 2166136261
    for ch in repr(key):
        h = ((h ^ ord(ch)) * 16777619) & 0xFFFFFFFF
    return h

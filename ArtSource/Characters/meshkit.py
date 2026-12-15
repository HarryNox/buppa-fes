"""ローポリ部品を組み立てる小さな道具箱（Blender 用）。

座標は「ゲーム座標」で書く： x = 右, y = 上, z = 前（Unity と同じ向き、1 unit = 1 m）。
Blender へは G() で変換する（Blender: -Y が前, +Z が上）。FBX を Unity 向けの設定
（Forward -Z / Up Y / Apply Transform）で書き出すと、ゲーム座標のまま Unity に入る。

各プリミティブは閉じた殻として作り、Blender 座標で符号付き体積を測って
負なら面の向きを反転する（法線が必ず外を向く）。面ごとにパレットの色名を持ち、
最後に三角形へ分割して UV をパレットのマスに置く。
"""
import math

import bpy
from mathutils import Matrix, Vector
from mathutils.geometry import tessellate_polygon

import palette


# ---------------------------------------------------------------- 座標と変換

def G(x, y=None, z=None):
    """ゲーム座標 → Blender 座標。"""
    if y is None:
        x, y, z = x
    return Vector((-x, -z, y))


def T(x=0.0, y=0.0, z=0.0):
    return Matrix.Translation((x, y, z))


def S(x=1.0, y=None, z=None):
    if y is None:
        y = z = x
    m = Matrix.Identity(4)
    m[0][0], m[1][1], m[2][2] = x, y, z
    return m


def Rx(deg):
    return Matrix.Rotation(math.radians(deg), 4, "X")


def Ry(deg):
    return Matrix.Rotation(math.radians(deg), 4, "Y")


def Rz(deg):
    return Matrix.Rotation(math.radians(deg), 4, "Z")


def look_along(direction, up=(0, 1, 0)):
    """局所 +y を direction に向ける回転（lathe の軸を任意方向へ向けるのに使う）。"""
    d = Vector(direction).normalized()
    u = Vector(up)
    if abs(d.dot(u.normalized())) > 0.999:
        u = Vector((0, 0, 1))
    x = u.cross(d).normalized()
    if x.length < 1e-6:
        x = Vector((1, 0, 0))
    z = x.cross(d).normalized()
    m = Matrix.Identity(4)
    for i in range(3):
        m[i][0], m[i][1], m[i][2] = x[i], d[i], z[i]
    return m


AXIS_X = Rz(-90)   # 局所 +y → ゲーム +x
AXIS_Z = Rx(90)    # 局所 +y → ゲーム +z（前）
AXIS_Y = Matrix.Identity(4)


# ---------------------------------------------------------------- 形状の蓄積

class Geo:
    """1 部品ぶんのポリゴンを溜める。頂点は Blender 座標で持つ。"""

    def __init__(self):
        self.verts = []
        self.faces = []   # (頂点 index の tuple, 色名)

    # 内部: 局所頂点（ゲーム座標）を M で変換して追加。closed なら外向きに揃える
    def _add(self, local_verts, faces, M, closed=True):
        base = len(self.verts)
        pts = [G(M @ Vector(v)) for v in local_verts]
        if closed:
            vol = 0.0
            for idx, _c in faces:
                p0 = pts[idx[0]]
                for k in range(1, len(idx) - 1):
                    vol += p0.dot(pts[idx[k]].cross(pts[idx[k + 1]]))
            if vol < 0:
                faces = [(tuple(reversed(idx)), c) for idx, c in faces]
        for c in {c for _i, c in faces}:
            if c not in palette.COLORS:
                raise KeyError("unknown palette color: %s" % c)
        self.verts.extend(pts)
        self.faces.extend([(tuple(base + i for i in idx), c) for idx, c in faces])
        return self

    def merge(self, other):
        base = len(self.verts)
        self.verts.extend(other.verts)
        self.faces.extend([(tuple(base + i for i in idx), c) for idx, c in other.faces])
        return self

    # ------------------------------------------------------------ プリミティブ

    def hexa(self, corners, colors, M=None):
        """8 頂点の六面体。corners: 下 0-3, 上 4-7（同じ回り順）。
        colors: 色名 1 つ、または dict(bottom, top, back, right, front, left)。"""
        M = M or Matrix.Identity(4)
        names = ["bottom", "top", "back", "right", "front", "left"]
        idx = [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
        if isinstance(colors, str):
            cols = [colors] * 6
        else:
            default = colors.get("all")
            cols = [colors.get(n, default) for n in names]
        return self._add(corners, list(zip(idx, cols)), M)

    def box(self, size, colors, M=None, center=(0, 0, 0)):
        sx, sy, sz = (s / 2.0 for s in size)
        cx, cy, cz = center
        c = [(-sx, -sy, -sz), (sx, -sy, -sz), (sx, -sy, sz), (-sx, -sy, sz),
             (-sx, sy, -sz), (sx, sy, -sz), (sx, sy, sz), (-sx, sy, sz)]
        c = [(x + cx, y + cy, z + cz) for x, y, z in c]
        return self.hexa(c, colors, M)

    def tbox(self, bottom, top, height, colors, M=None, top_offset=(0, 0), y0=0.0):
        """台形の箱。bottom=(幅x, 奥行z), top=(幅x, 奥行z)。y0 から height まで。"""
        bx, bz = bottom[0] / 2, bottom[1] / 2
        tx, tz = top[0] / 2, top[1] / 2
        ox, oz = top_offset
        y1 = y0 + height
        c = [(-bx, y0, -bz), (bx, y0, -bz), (bx, y0, bz), (-bx, y0, bz),
             (-tx + ox, y1, -tz + oz), (tx + ox, y1, -tz + oz), (tx + ox, y1, tz + oz), (-tx + ox, y1, tz + oz)]
        return self.hexa(c, colors, M)

    def lathe(self, profile, n, colors, M=None, phase=0.0, cap_colors=None, closed_profile=False,
              sector_colors=None, radial_scale=(1.0, 1.0)):
        """局所 y 軸まわりの回転体。profile = [(r, y), ...]（下から上）。
        colors: 色名 1 つ、または区間ごとの色リスト（len = 区間数）。
        sector_colors: f(segment_index, sector_index) -> 色名 または None（縞模様用）。
        r == 0 の点は 1 頂点にまとめる（とがり・極）。"""
        M = M or Matrix.Identity(4)
        nseg = len(profile) if closed_profile else len(profile) - 1
        if isinstance(colors, str):
            seg_cols = [colors] * nseg
        else:
            seg_cols = list(colors)
            assert len(seg_cols) == nseg, (len(seg_cols), nseg)
        sx, sz = radial_scale
        verts, rings = [], []
        for r, y in profile:
            if r <= 1e-9:
                rings.append([len(verts)] * n)
                verts.append((0.0, y, 0.0))
            else:
                ring = []
                for j in range(n):
                    a = 2 * math.pi * j / n + math.radians(phase)
                    ring.append(len(verts))
                    verts.append((math.cos(a) * r * sx, y, math.sin(a) * r * sz))
                rings.append(ring)
        faces = []
        for i in range(nseg):
            r0, r1 = rings[i], rings[(i + 1) % len(rings)]
            for j in range(n):
                j1 = (j + 1) % n
                q = [r0[j], r0[j1], r1[j1], r1[j]]
                # 極でつぶれた頂点を除く
                dedup = []
                for v in q:
                    if v not in dedup:
                        dedup.append(v)
                if len(dedup) < 3:
                    continue
                c = seg_cols[i]
                if sector_colors:
                    c = sector_colors(i, j) or c
                faces.append((tuple(dedup), c))
        if not closed_profile:
            cc = cap_colors or (seg_cols[0], seg_cols[-1])
            if profile[0][0] > 1e-9:
                faces.append((tuple(reversed(rings[0])), cc[0]))
            if profile[-1][0] > 1e-9:
                faces.append((tuple(rings[-1]), cc[1]))
        return self._add(verts, faces, M)

    def cyl(self, r, y0, y1, n, color, M=None, phase=0.0, cap_colors=None, r1=None):
        r1 = r if r1 is None else r1
        return self.lathe([(r, y0), (r1, y1)], n, color, M, phase=phase, cap_colors=cap_colors)

    def sphere(self, r, n, rings, color, M=None, phase=0.0, squash=1.0, colors=None):
        prof = []
        for i in range(rings + 1):
            t = math.pi * i / rings
            prof.append((math.sin(t) * r, -math.cos(t) * r * squash))
        return self.lathe(prof, n, colors or color, M, phase=phase)

    def cone(self, r, h, n, color, M=None, phase=0.0, base_color=None):
        return self.lathe([(r, 0.0), (0.0, h)], n, color, M, phase=phase,
                          cap_colors=(base_color or color, color))

    def torus(self, R, r, nu, nv, color, M=None, phase=0.0, sector_colors=None):
        prof = []
        for i in range(nv):
            t = 2 * math.pi * i / nv
            prof.append((R + math.cos(t) * r, math.sin(t) * r))
        return self.lathe(prof, nu, color if isinstance(color, str) else color, M, phase=phase,
                          closed_profile=True, sector_colors=sector_colors)

    def ring(self, r_in, r_out, y0, y1, n, color, M=None, phase=0.0, colors=None):
        """厚みのある輪（穴あき円柱）。colors=(外, 上, 内, 下)。"""
        prof = [(r_out, y0), (r_out, y1), (r_in, y1), (r_in, y0)]
        cols = colors or (color, color, color, color)
        return self.lathe(prof, n, list(cols), M, phase=phase, closed_profile=True)

    def extrude(self, pts, depth, colors, M=None, z0=None):
        """xy 平面の多角形（反時計回り推奨、凹でも可）を z 方向に押し出す。
        colors: 色名 1 つ、または dict(front, back, side)、side は辺ごとのリストも可。"""
        M = M or Matrix.Identity(4)
        z0 = -depth / 2 if z0 is None else z0
        z1 = z0 + depth
        k = len(pts)
        verts = [(x, y, z0) for x, y in pts] + [(x, y, z1) for x, y in pts]
        if isinstance(colors, str):
            cf = cb = colors
            cs = [colors] * k
        else:
            cf = colors.get("front", colors.get("all"))
            cb = colors.get("back", cf)
            s = colors.get("side", cf)
            cs = s if isinstance(s, (list, tuple)) else [s] * k
        faces = [(tuple(range(k - 1, -1, -1)), cb), (tuple(range(k, 2 * k)), cf)]
        for i in range(k):
            i1 = (i + 1) % k
            faces.append(((i, i1, k + i1, k + i), cs[i]))
        return self._add(verts, faces, M)

    def prism(self, r, n, depth, colors, M=None, phase=90.0, z0=None):
        """正 n 角形の板（z 方向に厚み）。メダル・目・ボタン用。"""
        pts = [(math.cos(math.radians(phase) + 2 * math.pi * i / n) * r,
                math.sin(math.radians(phase) + 2 * math.pi * i / n) * r) for i in range(n)]
        return self.extrude(pts, depth, colors, M, z0=z0)

    def pyramid(self, base, h, color, M=None, n=4, phase=45.0):
        return self.cone(base, h, n, color, M, phase=phase)

    def octa(self, r, color, M=None):
        return self.sphere(r, 4, 2, color, M)

    def tube_path(self, points, r, n, color, M=None, colors=None):
        """折れ線に沿った角柱（縄・導火線・パイプ）。各節を独立した柱として作る。"""
        for i in range(len(points) - 1):
            a, b = Vector(points[i]), Vector(points[i + 1])
            d = b - a
            m = (M or Matrix.Identity(4)) @ T(*a) @ look_along(d)
            c = colors[i] if colors else color
            self.lathe([(r, 0.0), (r, d.length)], n, c, m)
        return self

    def scale_about(self, center_game, factor):
        """溜めた頂点を、ゲーム座標の点を中心に一様に拡大する（向きは変わらない）。"""
        c = G(center_game)
        self.verts = [c + (v - c) * factor for v in self.verts]
        return self

    def tri_count(self):
        return sum(len(idx) - 2 for idx, _c in self.faces)


# ---------------------------------------------------------------- 三角形化と Mesh 化

def _triangulate(verts, faces):
    tris = []
    for idx, col in faces:
        if len(idx) == 3:
            tris.append((idx, col))
            continue
        pts = [verts[i] for i in idx]
        # Newell 法で面の法線
        nrm = Vector((0, 0, 0))
        for i in range(len(pts)):
            a, b = pts[i], pts[(i + 1) % len(pts)]
            nrm.x += (a.y - b.y) * (a.z + b.z)
            nrm.y += (a.z - b.z) * (a.x + b.x)
            nrm.z += (a.x - b.x) * (a.y + b.y)
        if len(idx) == 4:
            # 凸四角形は短い対角線で分ける
            d02 = (pts[0] - pts[2]).length
            d13 = (pts[1] - pts[3]).length
            if d02 <= d13:
                cand = [(0, 1, 2), (0, 2, 3)]
            else:
                cand = [(0, 1, 3), (1, 2, 3)]
        else:
            cand = tessellate_polygon([pts])
        for t in cand:
            a, b, c = (pts[t[0]], pts[t[1]], pts[t[2]])
            tn = (b - a).cross(c - a)
            tri = (idx[t[0]], idx[t[1]], idx[t[2]])
            if tn.length > 1e-12 and nrm.length > 1e-12 and tn.dot(nrm) < 0:
                tri = (tri[0], tri[2], tri[1])
            tris.append((tri, col))
    return tris


_UV_SPREAD = 0.22 * palette.CELL_UV   # マス中心からのずらし幅（マス内に収まる）
_UV_PATTERN = [(-1, -1), (1, -1), (0, 1)]


def build_mesh(name, geo, origin_bl, material):
    """geo（Blender 座標）を、origin_bl を原点にした Mesh にする。全て三角形・フラット。"""
    tris = _triangulate(geo.verts, geo.faces)
    used = sorted({i for t, _c in tris for i in t})
    remap = {old: new for new, old in enumerate(used)}
    verts = [tuple(geo.verts[i] - origin_bl) for i in used]
    faces = [tuple(remap[i] for i in t) for t, _c in tris]
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    me.validate(clean_customdata=False)
    uv = me.uv_layers.new(name="UVMap")
    for poly, (_t, col) in zip(me.polygons, tris):
        u, v = palette.cell_uv(col)
        for k, li in enumerate(poly.loop_indices):
            du, dv = _UV_PATTERN[k % 3]
            uv.data[li].uv = (u + du * _UV_SPREAD, v + dv * _UV_SPREAD)
        poly.use_smooth = False
    me.materials.append(material)
    me.update()
    return me


# ---------------------------------------------------------------- 部品（オブジェクト）

class Rig:
    """部品の親子関係と、各部品のピボット（ゲーム座標のワールド位置）を管理する。"""

    def __init__(self, collection, material):
        self.coll = collection
        self.mat = material
        self.pivots = {}   # obj -> ゲーム座標 Vector
        self.objects = []

    def _link(self, obj, pivot, parent):
        pivot = Vector(pivot)
        self.pivots[obj] = pivot
        if parent is not None:
            obj.parent = parent
            obj.location = G(pivot) - G(self.pivots[parent])
        else:
            obj.location = G(pivot)
        self.coll.objects.link(obj)
        self.objects.append(obj)
        return obj

    def empty(self, name, pivot, parent=None, size=0.1, kind="PLAIN_AXES"):
        obj = bpy.data.objects.new(name, None)
        obj.empty_display_type = kind
        obj.empty_display_size = size
        return self._link(obj, pivot, parent)

    def part(self, name, geo, pivot, parent=None):
        if not geo.faces:
            raise ValueError("empty part: " + name)
        me = build_mesh(name, geo, G(pivot), self.mat)
        obj = bpy.data.objects.new(name, me)
        return self._link(obj, pivot, parent)

    def tri_total(self):
        return sum(len(o.data.polygons) for o in self.objects if o.type == "MESH")

    def report(self):
        rows = []
        for o in self.objects:
            n = len(o.data.polygons) if o.type == "MESH" else 0
            rows.append((o.name, o.type, o.parent.name if o.parent else "-", tuple(round(c, 3) for c in self.pivots[o]), n))
        return rows

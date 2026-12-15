"""書き出した FBX を、Blender を使わずにバイナリのまま読んで、Unity が受け取る値を確かめる。

  python3 ArtSource/Characters/fbx_inspect.py [FBX ...]   （省略時は担当フォルダの全 FBX）

確かめること：
  - GlobalSettings: UpAxis = Y, FrontAxis = Z, UnitScaleFactor = 100（= 1 unit 1 m。Unity の File Scale 1）
  - 各ノードの Lcl Rotation / Lcl Scaling が 0 / 1（Apply Transform が効いて余計な回転・拡大が無い）
  - Unity 座標（x を反転）でのワールド位置・バウンディングボックス・三角形数・マテリアル数
Unity は右手系 Y-up の FBX を読むとき x を反転して左手系にする。
"""
import glob
import json
import os
import struct
import sys
import zlib

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", ".."))


# ---------------------------------------------------------------- バイナリ FBX の読み取り

class Node:
    __slots__ = ("name", "props", "children")

    def __init__(self, name, props, children):
        self.name, self.props, self.children = name, props, children

    def find(self, name):
        return next((c for c in self.children if c.name == name), None)

    def findall(self, name):
        return [c for c in self.children if c.name == name]


def _read_prop(f):
    t = f.read(1)
    if t == b"Y":
        return struct.unpack("<h", f.read(2))[0]
    if t == b"C":
        return f.read(1) != b"\x00"
    if t == b"I":
        return struct.unpack("<i", f.read(4))[0]
    if t == b"F":
        return struct.unpack("<f", f.read(4))[0]
    if t == b"D":
        return struct.unpack("<d", f.read(8))[0]
    if t == b"L":
        return struct.unpack("<q", f.read(8))[0]
    if t in (b"S", b"R"):
        n = struct.unpack("<I", f.read(4))[0]
        data = f.read(n)
        return data.decode("utf-8", "replace") if t == b"S" else data
    if t in (b"f", b"d", b"l", b"i", b"b"):
        count, enc, clen = struct.unpack("<III", f.read(12))
        data = f.read(clen)
        if enc == 1:
            data = zlib.decompress(data)
        fmt = {b"f": "f", b"d": "d", b"l": "q", b"i": "i", b"b": "b"}[t]
        return list(struct.unpack("<%d%s" % (count, fmt), data))
    raise ValueError("unknown property type %r" % t)


def _read_node(f, version):
    if version >= 7500:
        end, nprops, _plen = struct.unpack("<QQQ", f.read(24))
    else:
        end, nprops, _plen = struct.unpack("<III", f.read(12))
    nlen = f.read(1)[0]
    name = f.read(nlen).decode("ascii", "replace")
    if end == 0:
        return None
    props = [_read_prop(f) for _ in range(nprops)]
    children = []
    while f.tell() < end:
        c = _read_node(f, version)
        if c is None:
            break
        children.append(c)
    f.seek(end)
    return Node(name, props, children)


def read_fbx(path):
    with open(path, "rb") as f:
        head = f.read(27)
        if not head.startswith(b"Kaydara FBX Binary"):
            raise ValueError("not a binary FBX: " + path)
        version = struct.unpack("<I", head[23:27])[0]
        top = []
        size = os.path.getsize(path)
        while f.tell() < size - 160:
            n = _read_node(f, version)
            if n is None:
                break
            top.append(n)
    return Node("root", [], top)


def _props70(node):
    out = {}
    p70 = node.find("Properties70")
    if p70:
        for p in p70.findall("P"):
            out[p.props[0]] = p.props[4:]
    return out


# ---------------------------------------------------------------- 解析

def inspect(path):
    doc = read_fbx(path)
    gs = _props70(doc.find("GlobalSettings"))
    unit = gs.get("UnitScaleFactor", [1.0])[0]
    s = unit / 100.0                                   # Unity の File Scale（Convert Units 有効時）
    objects = doc.find("Objects")
    models, geoms, mats = {}, {}, {}
    for n in objects.children:
        if n.name == "Model":
            models[n.props[0]] = dict(name=n.props[1].split("\x00")[0], type=n.props[2], p=_props70(n))
        elif n.name == "Geometry":
            verts = n.find("Vertices").props[0]
            idx = n.find("PolygonVertexIndex").props[0]
            polys, cur = [], []
            for i in idx:
                if i < 0:
                    cur.append(-i - 1)
                    polys.append(cur)
                    cur = []
                else:
                    cur.append(i)
            geoms[n.props[0]] = dict(v=[verts[i:i + 3] for i in range(0, len(verts), 3)], polys=polys)
        elif n.name == "Material":
            mats[n.props[0]] = n.props[1].split("\x00")[0]
    parent, geom_of, mats_of = {}, {}, {}
    for c in doc.find("Connections").findall("C"):
        if c.props[0] != "OO":
            continue
        child, par = c.props[1], c.props[2]
        if child in models and (par in models or par == 0):
            parent[child] = par
        elif child in geoms and par in models:
            geom_of[par] = child
        elif child in mats and par in models:
            mats_of.setdefault(par, []).append(mats[child])

    def lcl(m, key, default):
        v = m["p"].get(key)
        return list(v[:3]) if v else list(default)

    def world_t(mid):
        m = models[mid]
        t = lcl(m, "Lcl Translation", (0, 0, 0))
        par = parent.get(mid, 0)
        if par and par in models:
            pt = world_t(par)
            return [t[i] + pt[i] for i in range(3)]
        return t

    def to_unity(v):
        return [-v[0] * s, v[1] * s, v[2] * s]

    nodes, all_v = [], []
    tris_total = 0
    mat_names = set()
    issues = []
    for mid, m in models.items():
        rot = lcl(m, "Lcl Rotation", (0, 0, 0))
        scl = lcl(m, "Lcl Scaling", (1, 1, 1))
        pre = m["p"].get("PreRotation")
        if any(abs(r) > 1e-4 for r in rot):
            issues.append("%s: rotation %s" % (m["name"], rot))
        if any(abs(c - 1) > 1e-4 for c in scl):
            issues.append("%s: scale %s" % (m["name"], scl))
        if pre and any(abs(r) > 1e-4 for r in pre[:3]):
            issues.append("%s: PreRotation %s" % (m["name"], pre[:3]))
        wt = world_t(mid)
        tris = 0
        if mid in geom_of:
            g = geoms[geom_of[mid]]
            tris = sum(len(p) - 2 for p in g["polys"])
            for v in g["v"]:
                all_v.append(to_unity([v[i] + wt[i] for i in range(3)]))
            for mn in mats_of.get(mid, []):
                mat_names.add(mn)
        tris_total += tris
        par = parent.get(mid, 0)
        nodes.append(dict(name=m["name"], type=m["type"], parent=models[par]["name"] if par in models else "-",
                          pivot_unity=[round(c, 4) for c in to_unity(wt)], tris=tris))
    lo = [min(v[i] for v in all_v) for i in range(3)] if all_v else [0, 0, 0]
    hi = [max(v[i] for v in all_v) for i in range(3)] if all_v else [0, 0, 0]
    return dict(
        file=os.path.relpath(path, PROJECT),
        up_axis=gs.get("UpAxis", [None])[0], front_axis=gs.get("FrontAxis", [None])[0],
        coord_axis=gs.get("CoordAxis", [None])[0], unit_scale_factor=unit,
        tris=tris_total, materials=sorted(mat_names), nodes=nodes,
        bounds_unity=dict(min=[round(c, 3) for c in lo], max=[round(c, 3) for c in hi],
                          size=[round(hi[i] - lo[i], 3) for i in range(3)]),
        issues=issues,
    )


def main(argv):
    paths = argv or sorted(glob.glob(os.path.join(PROJECT, "Assets/_Project/Art/Enemies/*.fbx"))
                           + glob.glob(os.path.join(PROJECT, "Assets/_Project/Art/Weapons/*.fbx")))
    results = [inspect(p) for p in paths]
    for r in results:
        b = r["bounds_unity"]
        print("%-44s tris=%5d mats=%d up=%s unit=%g size(x,y,z)=%s min=%s max=%s %s" % (
            r["file"], r["tris"], len(r["materials"]), r["up_axis"], r["unit_scale_factor"], b["size"], b["min"],
            b["max"], ("ISSUES: " + "; ".join(r["issues"])) if r["issues"] else "ok"))
    out = os.path.join(HERE, "fbx_inspect_report.json")
    with open(out, "w", encoding="utf-8") as f:
        json.dump(results, f, ensure_ascii=False, indent=1)
    return results


if __name__ == "__main__":
    main(sys.argv[1:])

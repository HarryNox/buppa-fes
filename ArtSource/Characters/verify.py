"""書き出した FBX を Blender に読み戻して検査する。

  /Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup -P ArtSource/Characters/verify.py

各 FBX について：三角形数・マテリアル数・部品とピボット（ゲーム座標 = Unity 座標）・サイズ・
向き（前 = +Z）・武器の Muzzle / Eject を調べ、上限や期待値と照合する。
結果は ArtSource/Characters/verify_report.json と標準出力（表）に出す。
"""
import glob
import json
import os
import sys

sys.dont_write_bytecode = True   # __pycache__ を残さない
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402

import common  # noqa: E402

LIMITS = {"Enemy_Zako": 600, "Enemy_Dash": 800, "Enemy_Deka": 2000, "Enemy_Boss": 15000}
HEIGHT = {"Enemy_Zako": (1.1, 1.3), "Enemy_Dash": (0.9, 1.4), "Enemy_Deka": (2.35, 2.7), "Enemy_Boss": (7.6, 8.3)}
PARTS = {
    "Enemy_Zako": ["Body", "Head", "Arm_L", "Arm_R", "Leg_L", "Leg_R", "Key", "Pinwheel"],
    "Enemy_Dash": ["Body", "Head", "Arm_L", "Arm_R", "Wheel"],
    "Enemy_Deka": ["Body", "Head", "Arm_L", "Arm_R", "Leg_L", "Leg_R"],
    "Enemy_Boss": ["Base", "Body", "Head", "Jaw", "Arm_L", "Arm_R", "Forearm_L", "Forearm_R",
                   "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR"],
}


# 前 = +Z の目印：その部品の前端がこの z より前にあること（後ろ向きに出力されていれば必ず下回る値）
FRONT_MARK = {"Enemy_Zako": ("Head", 0.30), "Enemy_Dash": ("Head", 0.90), "Enemy_Deka": ("Arm_R", 0.70),
              "Enemy_Boss": ("Head", 2.30)}


def g(v):
    """Blender 座標 → ゲーム座標（Unity と同じ）。"""
    return Vector((-v.x, v.z, -v.y))


def check(path):
    common.reset_scene()
    bpy.ops.import_scene.fbx(filepath=path)
    bpy.context.view_layer.update()
    name = os.path.splitext(os.path.basename(path))[0]
    objs = list(bpy.context.scene.objects)
    meshes = [o for o in objs if o.type == "MESH"]
    tris = 0
    mats = set()
    lo = Vector((1e9,) * 3)
    hi = Vector((-1e9,) * 3)
    part_bounds = {}
    for o in meshes:
        me = o.data
        me.calc_loop_triangles()
        tris += len(me.loop_triangles)
        for s in o.material_slots:
            if s.material:
                mats.add(s.material.name)
        plo = Vector((1e9,) * 3)
        phi = Vector((-1e9,) * 3)
        for v in me.vertices:
            w = g(o.matrix_world @ v.co)
            lo = Vector(map(min, lo, w))
            hi = Vector(map(max, hi, w))
            plo = Vector(map(min, plo, w))
            phi = Vector(map(max, phi, w))
        part_bounds[o.name] = (plo, phi)
    nodes = {}
    for o in objs:
        rot = o.matrix_world.to_euler()
        nodes[o.name] = dict(type=o.type, parent=o.parent.name if o.parent else "-",
                             pivot=[round(c, 3) for c in g(o.matrix_world.translation)],
                             tris=len(o.data.polygons) if o.type == "MESH" else 0)
    size = hi - lo
    problems = []
    notes = []
    limit = LIMITS.get(name, 3000 if name.startswith("Weapon_") else None)
    if limit and tris > limit:
        problems.append("tris %d > %d" % (tris, limit))
    if len(mats) != 1:
        problems.append("materials = %d" % len(mats))
    if any(len(p.vertices) != 3 for o in meshes for p in o.data.polygons):
        problems.append("non-triangle faces")
    if name in HEIGHT:
        a, b = HEIGHT[name]
        if not (a <= hi.y <= b):
            problems.append("height %.2f not in %.2f-%.2f" % (hi.y, a, b))
        if abs(lo.y) > 0.02:
            problems.append("feet not on y=0 (min y %.3f)" % lo.y)
        for p in PARTS[name]:
            if p not in nodes:
                problems.append("missing part " + p)
        # 前 = +Z：前に突き出る目印の部品（鼻・面・鼓面・獅子頭）が +Z 側にあること
        part, zmin = FRONT_MARK[name]
        pb = part_bounds.get(part)
        if not pb or pb[1].z < zmin:
            problems.append("%s front is not at +Z" % part)
        notes.append("front mark %s: z %.2f..%.2f (expect max > %.2f)" % (part, pb[0].z, pb[1].z, zmin) if pb else "")
    if name.startswith("Weapon_"):
        for e in ("Muzzle", "Eject"):
            if e not in nodes or nodes[e]["type"] != "EMPTY":
                problems.append("missing empty " + e)
        if "Muzzle" in nodes:
            # 本体（Body）の前端にあること。ロケットの弾頭は銃口より前に出ているので Body で比べる
            mz = nodes["Muzzle"]["pivot"][2]
            bz = part_bounds["Body"][1].z if "Body" in part_bounds else hi.z
            if mz < bz - 0.03:
                problems.append("Muzzle z %.3f is not at the front (body max z %.3f)" % (mz, bz))
            notes.append("Muzzle=%s" % nodes["Muzzle"]["pivot"])
        if "Eject" in nodes:
            if nodes["Eject"]["pivot"][0] <= 0:
                problems.append("Eject is not on the right side")
            notes.append("Eject=%s" % nodes["Eject"]["pivot"])
    # 回転が残っていないこと
    for o in objs:
        # 読み戻し時、Blender は Y-up → Z-up の変換を根に付けることがあるので、ローカル回転で確かめる
        if o.parent and any(abs(a) > 1e-4 for a in o.matrix_local.to_euler()):
            problems.append("%s has local rotation" % o.name)
    # 組み立て時のピボット（build_report.json）と一致すること
    rep = BUILD.get(name)
    if rep:
        for part in rep["parts"]:
            n = nodes.get(part["name"])
            if n is None:
                problems.append("missing node " + part["name"])
                continue
            if (Vector(n["pivot"]) - Vector(part["pivot"])).length > 2e-3:
                problems.append("pivot of %s moved: %s -> %s" % (part["name"], part["pivot"], n["pivot"]))
            if n["parent"] != part["parent"]:
                problems.append("parent of %s: %s != %s" % (part["name"], n["parent"], part["parent"]))
    return dict(name=name, tris=tris, limit=limit, materials=sorted(mats), objects=len(objs),
                size=[round(c, 3) for c in size], min=[round(c, 3) for c in lo], max=[round(c, 3) for c in hi],
                nodes=nodes, notes=notes, problems=problems)


BUILD = {}


def main():
    with open(os.path.join(common.HERE, "build_report.json"), encoding="utf-8") as f:
        BUILD.update({r["name"]: r for r in json.load(f)})
    paths = sorted(glob.glob(os.path.join(common.ENEMY_DIR, "*.fbx")) + glob.glob(os.path.join(common.WEAPON_DIR, "*.fbx")))
    results = [check(p) for p in paths]
    print("\n%-22s %6s %6s %4s %5s  %-22s %s" % ("asset", "tris", "limit", "mat", "objs", "size x/y/z (m)", "result"))
    for r in results:
        print("%-22s %6d %6s %4d %5d  %-22s %s" % (
            r["name"], r["tris"], r["limit"] or "-", len(r["materials"]), r["objects"],
            "%.2f/%.2f/%.2f" % tuple(r["size"]), "OK" if not r["problems"] else "NG: " + "; ".join(r["problems"])))
        for n in r["notes"]:
            print("    " + n)
    with open(os.path.join(common.HERE, "verify_report.json"), "w", encoding="utf-8") as f:
        json.dump(results, f, ensure_ascii=False, indent=1)
    bad = [r["name"] for r in results if r["problems"]]
    print("[verify] %d files, problems: %s" % (len(results), bad or "none"))


if __name__ == "__main__":
    main()

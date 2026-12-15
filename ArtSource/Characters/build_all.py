"""敵 4 種・破片 4 セット・武器 5 種を組み立てて、.blend と FBX を書き出す。

実行（プロジェクト直下で）:
  /Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup \
      -P ArtSource/Characters/build_all.py -- [--only Zako,Shotgun]

出力:
  Assets/_Project/Art/Enemies/Enemy_*.fbx, Enemy_*_Debris.fbx, Textures/T_BuppaPalette*.png
  Assets/_Project/Art/Weapons/Weapon_*.fbx, Textures/T_BuppaPalette*.png
  ArtSource/Characters/blend/*.blend
  ArtSource/Characters/build_report.json（部品ごとの三角形数・ピボット）
"""
import json
import os
import sys

sys.dont_write_bytecode = True   # __pycache__ を残さない
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import bpy  # noqa: E402

import common  # noqa: E402
import enemies  # noqa: E402
import palette  # noqa: E402
import weapons  # noqa: E402
from meshkit import Rig  # noqa: E402

DEBRIS_TRI_LIMIT = {"Zako": 250, "Dash": 250, "Deka": 500, "Boss": 1200}


def _args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    only = None
    if "--only" in argv:
        only = set(argv[argv.index("--only") + 1].split(","))
    return only


def _new_rig(tex_dir):
    common.reset_scene()
    mat = common.palette_material(tex_dir)
    return Rig(bpy.context.scene.collection, mat)


def build_one(kind, name, builder, out_dir, tex_dir, limit, debris_kind=None):
    rig = _new_rig(tex_dir)
    root = builder(rig) if debris_kind is None else builder(rig, debris_kind)
    tris = rig.tri_total()
    mats = {m.name for o in rig.objects if o.type == "MESH" for m in o.data.materials}
    fbx = os.path.join(out_dir, name + ".fbx")
    common.save_blend(os.path.join(common.BLEND_DIR, name + ".blend"))
    common.export_fbx(fbx, root)
    status = "OK" if tris <= limit and len(mats) == 1 else "OVER"
    print("[build] %-24s tris=%5d / %5d  materials=%d  %s" % (name, tris, limit, len(mats), status))
    return {
        "name": name, "kind": kind, "fbx": os.path.relpath(fbx, common.PROJECT), "tris": tris, "limit": limit,
        "materials": sorted(mats), "status": status,
        "parts": [dict(name=n, type=t, parent=p, pivot=list(pv), tris=c) for n, t, p, pv, c in rig.report()],
    }


def main():
    only = _args()
    palette.write_textures(os.path.join(common.ENEMY_DIR, "Textures"), variants=True)
    palette.write_textures(os.path.join(common.WEAPON_DIR, "Textures"))
    palette.write_json(os.path.join(common.HERE, "palette.json"))

    report = []
    tex_e = os.path.join(common.ENEMY_DIR, "Textures")
    tex_w = os.path.join(common.WEAPON_DIR, "Textures")
    for k, fn in enemies.BUILDERS.items():
        if only and k not in only:
            continue
        report.append(build_one("enemy", "Enemy_" + k, fn, common.ENEMY_DIR, tex_e, enemies.LIMITS[k]))
        report.append(build_one("debris", "Enemy_%s_Debris" % k, enemies.build_debris, common.ENEMY_DIR, tex_e,
                                DEBRIS_TRI_LIMIT[k], debris_kind=k))
    for k, fn in weapons.BUILDERS.items():
        if only and k not in only:
            continue
        report.append(build_one("weapon", "Weapon_" + k, fn, common.WEAPON_DIR, tex_w, weapons.LIMIT))

    path = os.path.join(common.HERE, "build_report.json")
    old = []
    if only and os.path.exists(path):
        with open(path, encoding="utf-8") as f:
            old = [r for r in json.load(f) if r["name"] not in {x["name"] for x in report}]
    with open(path, "w", encoding="utf-8") as f:
        json.dump(old + report, f, ensure_ascii=False, indent=1)
    bad = [r["name"] for r in report if r["status"] != "OK"]
    print("[build] done: %d assets, over limit: %s" % (len(report), bad or "none"))
    if bad:
        sys.exit(1)


if __name__ == "__main__":
    main()

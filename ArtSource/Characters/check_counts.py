"""ファイルを書かずに全アセットを組み立て、三角形数だけを表示する軽い確認用。
  Blender -b --factory-startup -P ArtSource/Characters/check_counts.py
"""
import os
import sys

sys.dont_write_bytecode = True   # __pycache__ を残さない
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import bpy  # noqa: E402

import enemies  # noqa: E402
import weapons  # noqa: E402
from meshkit import Rig  # noqa: E402

mat = bpy.data.materials.new("M_Check")
for name, fn, lim in ([("Enemy_" + k, f, enemies.LIMITS[k]) for k, f in enemies.BUILDERS.items()]
                      + [("Debris_" + k, (lambda r, k=k: enemies.build_debris(r, k)), 0) for k in enemies.BUILDERS]
                      + [("Weapon_" + k, f, weapons.LIMIT) for k, f in weapons.BUILDERS.items()]):
    coll = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(coll)
    rig = Rig(coll, mat)
    fn(rig)
    parts = ", ".join("%s:%d" % (n.split(".")[0], c) for n, t, p, pv, c in rig.report() if t == "MESH")
    print("[count] %-20s %5d / %5s  | %s" % (name, rig.tri_total(), lim or "-", parts))

"""一人称視点の武器 5 種。

ゲーム座標（x 右 / y 上 / z 前, m）。原点 = 右手で握るグリップの中心（ビューモデルの置き場所）。
銃身は +z を向く。根は空オブジェクト Weapon_*、子に Body（本体メッシュ）と動く部品、
空オブジェクト Muzzle（銃口。+z が弾の向き）と Eject（排出口。+x が排出方向）。
画面右下に置くとカメラからは主に「左側面と上面」が見えるので、飾りはそちらに寄せる。
"""
import math

from mathutils import Vector

from meshkit import Geo, T, S, Rx, Ry, Rz, look_along, AXIS_X, AXIS_Z
from enemies import beam, rod, side, arc_pts, tomoe_pts, _lantern_v

LIMIT = 3000


def _grip(g, color="WOOD_DARK", guard="BRASS", trigger="INK"):
    """ピストルグリップ・用心金・引き金（原点 = 握りの中心）。"""
    g.hexa([(-0.017, -0.075, -0.045), (0.017, -0.075, -0.045), (0.017, -0.075, -0.005), (-0.017, -0.075, -0.005),
            (-0.017, 0.06, -0.012), (0.017, 0.06, -0.012), (0.017, 0.06, 0.03), (-0.017, 0.06, 0.03)],
           {"all": color, "bottom": "INK"})
    guard_pts = [(0.025, 0.045), (0.025, -0.005), (0.085, -0.005), (0.10, 0.02), (0.095, 0.045),
                 (0.085, 0.01), (0.035, 0.01), (0.035, 0.045)]
    g.extrude(guard_pts, 0.012, guard, side())
    g.box((0.008, 0.035, 0.012), trigger, T(0, 0.03, 0.058) @ Rx(-15))


def _target_sticker(g, pos, r, normal_x):
    """射的の的（赤白の同心円）。normal_x = 貼る面の向き（+1 右 / -1 左）。"""
    m = T(*pos) @ Ry(90 * normal_x)
    g.prism(r, 10, 0.004, "WHITE", m, z0=0.0)
    g.prism(r * 0.66, 10, 0.004, "RED", m, z0=0.002)
    g.prism(r * 0.33, 10, 0.004, "WHITE", m, z0=0.004)


def _charm(g, pos, color="RED"):
    """お守りのチャーム（紐と小袋）。"""
    x, y, z = pos
    beam(g, (x, y, z), (x, y - 0.05, z), 0.004, 0.004, "GOLD")
    g.box((0.008, 0.045, 0.032), {"all": color, "left": color, "right": color}, center=(x, y - 0.075, z))
    g.box((0.010, 0.008, 0.034), "GOLD", center=(x, y - 0.06, z))


# ================================================================ マシンガン（初期装備）
# 射的のコルク銃をガトリングにしたもの。オレンジの機関部、真鍮の 6 連銃身（回転）、
# ドロップ缶風の弾倉、提灯の照星、お守り。

def build_machinegun(rig):
    root = rig.empty("Weapon_MachineGun", (0, 0, 0), size=0.08, kind="ARROWS")
    ay = 0.10   # 銃身軸の高さ
    g = Geo()
    # 機関部
    g.box((0.10, 0.12, 0.30), {"all": "ORANGE", "top": "ORANGE", "bottom": "CHARCOAL"}, center=(0, ay, 0.10))
    g.box((0.104, 0.018, 0.30), "CYAN", center=(0, ay + 0.035, 0.10))
    g.box((0.104, 0.010, 0.30), "WHITE", center=(0, ay - 0.012, 0.10))
    # 機関部前面の受け
    g.lathe([(0.072, 0.0), (0.072, 0.03)], 12, "CHARCOAL", T(0, ay, 0.25) @ AXIS_Z)
    # ボルトのつまみ（左）とリベット
    g.lathe([(0.012, 0.0), (0.012, 0.03), (0.018, 0.04), (0.0, 0.05)], 6, ["SILVER", "SILVER", "SILVER"],
            T(-0.05, ay + 0.025, 0.16) @ Rz(90))
    for zz in (-0.02, 0.20):
        for yy in (ay + 0.045, ay - 0.045):
            g.prism(0.007, 6, 0.006, "GOLD", T(-0.051, yy, zz) @ Ry(-90), z0=0.0)
    # 銃床（木）
    stock = [(-0.04, 0.15), (-0.04, 0.05), (-0.12, 0.03), (-0.30, -0.02), (-0.32, 0.0), (-0.32, 0.12),
             (-0.12, 0.15)]
    g.extrude(stock, 0.07, {"front": "WOOD_LIGHT", "side": "WOOD"}, side(0, 0, 0.0))
    g.box((0.074, 0.13, 0.02), "RED", center=(0, 0.06, -0.33))
    _grip(g, "WOOD", "BRASS")
    # ドロップ缶の弾倉（左右に貫く円筒、ピンクと白の縞）
    g.lathe([(0.075, -0.04), (0.075, 0.04)], 16, "PINK", T(0, 0.01, 0.15) @ AXIS_X,
            sector_colors=lambda i, j: "WHITE" if j % 2 else None, cap_colors=("PINK_LIGHT", "PINK_LIGHT"))
    g.prism(0.035, 8, 0.006, "GOLD", T(-0.042, 0.01, 0.15) @ Ry(-90), z0=0.0)
    # 照星の提灯と照門
    beam(g, (0, ay + 0.06, 0.21), (0, ay + 0.09, 0.21), 0.012, 0.012, "GOLD")
    _lantern_v(g, (0, ay + 0.09, 0.21), 0.055, 0.022, "GLOW_LANTERN", n=6)
    g.box((0.04, 0.03, 0.012), "GOLD", center=(0, ay + 0.075, -0.02))
    # 左側面の的シール、右側面の排莢口
    _target_sticker(g, (-0.051, ay + 0.0, 0.05), 0.032, -1)
    g.box((0.006, 0.03, 0.06), "INK", center=(0.051, ay + 0.02, 0.10))
    # お守り
    _charm(g, (-0.04, 0.03, -0.10), "RED")
    body = rig.part("Body", g, (0, 0, 0), root)

    # 回転する 6 連銃身（z 軸まわり）
    g = Geo()
    for k in range(6):
        a = math.radians(60 * k + 30)
        x, y = math.cos(a) * 0.042, math.sin(a) * 0.042
        g.lathe([(0.017, 0.0), (0.017, 0.30), (0.021, 0.36)], 8, ["BRASS", "RED"], T(x, ay + y, 0.27) @ AXIS_Z,
                cap_colors=("BRASS", "INK"), phase=22.5)
    g.prism(0.066, 12, 0.02, {"front": "GOLD", "side": "BRASS"}, T(0, ay, 0.28), phase=0)
    g.prism(0.066, 12, 0.02, {"front": "GOLD", "side": "BRASS"}, T(0, ay, 0.50), phase=0)
    g.lathe([(0.016, 0.0), (0.016, 0.33)], 8, "STEEL", T(0, ay, 0.27) @ AXIS_Z)
    g.ring(0.061, 0.069, 0.0, 0.025, 12, "GOLD", T(0, ay, 0.40) @ AXIS_Z)
    rig.part("Barrels", g, (0, ay, 0.27), body)

    rig.empty("Muzzle", (0, ay, 0.64), root, size=0.03)
    rig.empty("Eject", (0.055, ay + 0.02, 0.10), root, size=0.03)
    return root


# ================================================================ ショットガン
# 紅白の縞の二連銃身＋ポンプ。真鍮の機関部、左に色とりどりのシェル、金魚のチャーム。

def build_shotgun(rig):
    root = rig.empty("Weapon_Shotgun", (0, 0, 0), size=0.08, kind="ARROWS")
    ay = 0.11
    g = Geo()
    g.box((0.10, 0.11, 0.22), {"all": "BRASS", "bottom": "CHARCOAL"}, center=(0, ay, 0.05))
    for zz in (-0.03, 0.13):
        g.box((0.104, 0.11, 0.012), "RED_DEEP", center=(0, ay, zz))
    # 二連銃身（紅白）
    for sx in (1, -1):
        prof = [(0.028, 0.16 + 0.07 * i) for i in range(9)]
        g.lathe(prof, 12, ["RED" if i % 2 == 0 else "WHITE" for i in range(8)], T(sx * 0.03, ay + 0.012, 0) @ AXIS_Z,
                phase=15, cap_colors=("RED", "INK"))
        g.ring(0.02, 0.034, 0.0, 0.035, 12, "GOLD", T(sx * 0.03, ay + 0.012, 0.70) @ AXIS_Z, phase=15,
               colors=("GOLD", "GOLD", "INK", "GOLD"))
        g.prism(0.021, 12, 0.01, "INK", T(sx * 0.03, ay + 0.012, 0.715), phase=15)
    # 上のリブと発光の照星
    g.box((0.014, 0.012, 0.56), "GOLD", center=(0, ay + 0.044, 0.44))
    g.octa(0.012, "GLOW_CYAN", T(0, ay + 0.058, 0.71))
    # 弾倉チューブ
    g.lathe([(0.02, 0.0), (0.02, 0.50)], 10, "STEEL", T(0, ay - 0.045, 0.14) @ AXIS_Z, phase=18,
            cap_colors=("STEEL", "GOLD"))
    # 銃床
    stock = [(-0.06, 0.15), (-0.06, 0.06), (-0.14, 0.03), (-0.33, -0.03), (-0.35, -0.01), (-0.35, 0.12),
             (-0.14, 0.15)]
    g.extrude(stock, 0.065, {"front": "WOOD_DARK", "side": "WOOD"}, side())
    g.box((0.07, 0.14, 0.02), "RED_DEEP", center=(0, 0.055, -0.36))
    _grip(g, "WOOD_DARK", "GOLD")
    # 左側のシェルホルダー（ピンクとシアンのシェル）
    g.box((0.012, 0.05, 0.13), "CHARCOAL", center=(-0.056, ay, 0.05))
    for k in range(4):
        col = "PINK" if k % 2 == 0 else "CYAN"
        z = 0.0 + k * 0.032
        g.lathe([(0.012, 0.0), (0.012, 0.05), (0.013, 0.06)], 6, [col, "GOLD"],
                T(-0.066, ay - 0.03, z), phase=30)
    # 右の排莢口
    g.box((0.006, 0.035, 0.07), "INK", center=(0.051, ay + 0.015, 0.06))
    # 金魚のチャーム（銃床の下）
    beam(g, (-0.0, 0.035, -0.20), (0.0, -0.02, -0.20), 0.004, 0.004, "GOLD")
    fish = [(0.03, 0.0), (0.015, 0.014), (-0.01, 0.012), (-0.022, 0.004), (-0.045, 0.018), (-0.045, -0.018),
            (-0.022, -0.004), (-0.01, -0.012), (0.015, -0.014)]
    g.extrude(fish, 0.012, {"front": "ORANGE", "side": "RED"}, side(0, -0.04, -0.20))
    body = rig.part("Body", g, (0, 0, 0), root)

    # ポンプ（前後にスライド）
    g = Geo()
    pc = (0, ay - 0.04, 0.38)
    g.lathe([(0.034, -0.09), (0.038, -0.07), (0.038, 0.07), (0.034, 0.09)], 12,
            ["WOOD_LIGHT", "WOOD_LIGHT", "WOOD_LIGHT"], T(*pc) @ AXIS_Z, phase=15,
            sector_colors=lambda i, j: "WOOD" if i == 1 and j % 2 else None)
    for zz in (-0.04, 0.0, 0.04):
        g.lathe([(0.0395, -0.006), (0.0395, 0.006)], 12, "RED", T(pc[0], pc[1], pc[2] + zz) @ AXIS_Z, phase=15)
    rig.part("Pump", g, pc, body)

    rig.empty("Muzzle", (0, ay + 0.012, 0.74), root, size=0.03)
    rig.empty("Eject", (0.055, ay + 0.015, 0.06), root, size=0.03)
    return root


# ================================================================ ロケットランチャー
# 打ち上げ花火の大筒。紅白と金の帯を巻いた紙筒、藁縄の巻き、提灯の照準、先端に花火ロケット。

def build_rocket(rig):
    root = rig.empty("Weapon_Rocket", (0, 0, 0), size=0.08, kind="ARROWS")
    ay = 0.135
    g = Geo()
    # 筒（外側は帯ごとに色を変え、前は口が開いている）
    bands = [(-0.42, "RED"), (-0.30, "GOLD"), (-0.27, "RED"), (-0.05, "PAPER"), (0.10, "RED"), (0.30, "GOLD"),
             (0.33, "RED"), (0.45, None)]
    r_out, r_in = 0.085, 0.068
    prof = [(r_out, z) for z, _c in bands]
    cols = [c for _z, c in bands[:-1]]
    prof += [(r_in, 0.45), (r_in, -0.42)]
    cols += ["GOLD", "CHARCOAL", "INK"]
    g.lathe(prof, 16, cols, T(0, ay, 0) @ AXIS_Z, closed_profile=True)
    # 赤い丸印（紙の帯の上、左側）
    g.prism(0.03, 10, 0.006, "RED", T(-0.084, ay + 0.02, 0.025) @ Ry(-90), z0=0.0)
    # 藁縄の巻き
    for zz in (-0.18, 0.20):
        g.torus(0.089, 0.011, 16, 4, "STRAW", T(0, ay, zz) @ AXIS_Z,
                sector_colors=lambda i, j: "WOOD_LIGHT" if (i + j) % 2 else None)
    # 後ろのラッパ（噴射口）
    g.lathe([(0.084, 0.0), (0.11, -0.08), (0.095, -0.08), (0.07, -0.01)], 16,
            ["STEEL", "CHARCOAL", "INK", "INK"], T(0, ay, -0.42) @ AXIS_Z, closed_profile=True)
    # グリップ・前グリップ・肩当て
    _grip(g, "WOOD_DARK", "GOLD")
    g.box((0.03, 0.09, 0.04), "WOOD_DARK", center=(0, ay - 0.12, 0.24))
    beam(g, (0, ay - 0.08, 0.24), (0, ay - 0.04, 0.24), 0.04, 0.04, "GOLD")
    g.box((0.06, 0.03, 0.16), "PURPLE", center=(0, ay - 0.095, -0.24))
    # 提灯の照準（左上）
    beam(g, (-0.06, ay + 0.06, 0.05), (-0.09, ay + 0.09, 0.05), 0.015, 0.015, "GOLD")
    _lantern_v(g, (-0.095, ay + 0.08, 0.05), 0.07, 0.03, "GLOW_LANTERN", n=6)
    # 右の排気口
    g.box((0.01, 0.04, 0.07), "INK", center=(0.086, ay, -0.12))
    for zz in (-0.14, -0.12, -0.10):
        g.box((0.012, 0.042, 0.006), "STEEL", center=(0.087, ay, zz))
    body = rig.part("Body", g, (0, 0, 0), root)

    # 装填中のロケット（撃つと隠す／飛ばす用に別部品）
    g = Geo()
    rc = (0, ay, 0.30)
    g.lathe([(0.0, -0.06), (0.06, -0.04), (0.062, 0.14), (0.05, 0.22), (0.0, 0.34)], 12,
            ["CHARCOAL", "WHITE", "PINK", "PINK"], T(*rc) @ AXIS_Z, phase=15,
            sector_colors=lambda i, j: "PINK_LIGHT" if i == 3 and j % 2 else None)
    g.lathe([(0.012, 0.32), (0.0, 0.37)], 4, "GOLD", T(*rc) @ AXIS_Z)
    for k in range(4):
        fin = [(0.0, 0.0), (0.035, -0.01), (0.035, 0.04), (0.0, 0.08)]
        g.extrude(fin, 0.008, "CYAN", T(*rc) @ Rz(45 + 90 * k) @ T(0.058, 0, 0.12) @ Rx(90))
    rig.part("Rocket", g, rc, body)

    rig.empty("Muzzle", (0, ay, 0.46), root, size=0.03)
    rig.empty("Eject", (0.09, ay, -0.12), root, size=0.03)
    return root


# ================================================================ レーザー
# 屋台のおもちゃ光線銃。紫の丸い胴、回るシアンのネオン輪、ピンクの発光皿、
# 水ヨーヨーのぶら下がり。

def build_laser(rig):
    root = rig.empty("Weapon_Laser", (0, 0, 0), size=0.08, kind="ARROWS")
    ay = 0.10
    g = Geo()
    prof = [(0.0, -0.17), (0.05, -0.16), (0.072, -0.11), (0.078, -0.02), (0.07, 0.07), (0.045, 0.14),
            (0.034, 0.20), (0.034, 0.42), (0.064, 0.47), (0.056, 0.485), (0.0, 0.47)]
    cols = ["PURPLE", "PURPLE", "LAVENDER", "PURPLE", "INDIGO", "INDIGO", "SLATE", "SILVER", "GLOW_PINK", "GLOW_PINK"]
    g.lathe(prof, 14, cols, T(0, ay, 0) @ AXIS_Z, phase=90 / 7,
            sector_colors=lambda i, j: "GLOW_PURPLE" if i == 2 and j % 7 in (3, 4) else None)
    # 上の窓（発光コア）と枠
    g.box((0.03, 0.02, 0.12), "GLOW_CYAN", center=(0, ay + 0.075, -0.01))
    for zz in (-0.07, -0.02, 0.03, 0.05):
        g.box((0.036, 0.024, 0.008), "INK", center=(0, ay + 0.077, zz))
    # 尾びれ（上・左下・右下）
    fin = [(0.0, 0.0), (0.09, 0.0), (0.07, 0.035), (-0.03, 0.10), (-0.06, 0.10)]
    for k, col in enumerate(("PINK", "MAGENTA", "MAGENTA")):
        ang = 90 + 120 * k
        g.extrude(fin, 0.008, col, T(0, ay, -0.12) @ Rz(ang - 90) @ T(0, 0.06, 0) @ Ry(-90))
    # アンテナ玉
    rod(g, (0.0, ay + 0.06, -0.08), (-0.02, ay + 0.13, -0.11), 0.005, 4, "SILVER")
    g.sphere(0.016, 6, 3, "GLOW_PINK", T(-0.02, ay + 0.135, -0.112))
    # グリップ（光るボタン付き）
    _grip(g, "INDIGO", "LAVENDER", "GLOW_LIME")
    g.octa(0.01, "GLOW_LIME", T(-0.018, 0.03, 0.0))
    g.octa(0.01, "GLOW_PINK", T(-0.018, 0.0, -0.005))
    # 右の排熱口
    for zz in (-0.04, -0.015, 0.01):
        g.box((0.01, 0.05, 0.01), "GLOW_ORANGE", center=(0.075, ay, zz))
    # 水ヨーヨー
    beam(g, (-0.01, -0.07, -0.03), (-0.01, -0.14, -0.03), 0.003, 0.003, "PINK_LIGHT")
    g.sphere(0.035, 10, 5, "SKY", T(-0.01, -0.175, -0.03),
             colors=["SKY", "WHITE", "PINK", "WHITE", "SKY"])
    body = rig.part("Body", g, (0, 0, 0), root)

    # 回転するネオン輪（z 軸まわり）
    g = Geo()
    for k, zz in enumerate((0.24, 0.31, 0.38)):
        g.torus(0.055, 0.009, 14, 4, "GLOW_CYAN" if k != 1 else "GLOW_MAGENTA", T(0, ay, zz) @ AXIS_Z, phase=90 / 7)
    for k in range(3):
        a = math.radians(120 * k + 90)
        beam(g, (math.cos(a) * 0.034, ay + math.sin(a) * 0.034, 0.23),
             (math.cos(a) * 0.034, ay + math.sin(a) * 0.034, 0.39), 0.008, 0.008, "SILVER")
    rig.part("Coils", g, (0, ay, 0.31), body)

    rig.empty("Muzzle", (0, ay, 0.49), root, size=0.03)
    rig.empty("Eject", (0.08, ay, -0.015), root, size=0.03)
    return root


# ================================================================ 花火砲
# 手筒花火の竹筒。藁縄の巻き、紅白の紙帯、口の中で光る火の粉、
# 上に 3 発の花火玉を載せた回転弾倉、赤い房。

def build_hanabi(rig):
    root = rig.empty("Weapon_Hanabi", (0, 0, 0), size=0.08, kind="ARROWS")
    ay = 0.125
    g = Geo()
    # 竹筒（節のふくらみ付き、前は口が開く）
    pts = [(-0.30, 0.078, "BAMBOO_DARK"), (-0.27, 0.075, "BAMBOO"), (-0.06, 0.075, "BAMBOO_DARK"),
           (-0.035, 0.08, "BAMBOO_DARK"), (-0.01, 0.075, "BAMBOO"), (0.20, 0.075, "BAMBOO_DARK"),
           (0.225, 0.08, "BAMBOO_DARK"), (0.25, 0.075, "BAMBOO"), (0.42, 0.075, None)]
    prof = [(r, z) for z, r, _c in pts]
    cols = [c for _z, _r, c in pts[:-1]]
    prof += [(0.06, 0.42), (0.06, -0.30)]
    cols += ["BAMBOO_DARK", "WOOD_DARK", "BAMBOO_DARK"]
    g.lathe(prof, 14, cols, T(0, ay, 0) @ AXIS_Z, closed_profile=True)
    # 紙の帯（紅白）
    g.lathe([(0.078, 0.06), (0.078, 0.15)], 14, "WHITE", T(0, ay, 0) @ AXIS_Z,
            sector_colors=lambda i, j: "RED" if j % 2 else None)
    # 藁縄
    for zz in (-0.15, 0.03, 0.33):
        g.torus(0.08, 0.012, 14, 4, "STRAW", T(0, ay, zz) @ AXIS_Z,
                sector_colors=lambda i, j: "WOOD_LIGHT" if (i + j) % 2 else None)
    # 口の中で光る火の粉
    g.prism(0.058, 14, 0.01, "GLOW_AMBER", T(0, ay, 0.40))
    g.octa(0.03, "GLOW_YELLOW", T(0, ay, 0.405) @ Rz(45))
    # 照星（小さな線香花火の火）
    beam(g, (0, ay + 0.07, 0.36), (0, ay + 0.10, 0.36), 0.006, 0.006, "INK")
    g.octa(0.014, "GLOW_ORANGE", T(0, ay + 0.105, 0.36))
    # 握り（前の握りは筒の下の回転弾倉が兼ねる）
    _grip(g, "WOOD", "BRASS")
    # 赤い房（後ろ）
    beam(g, (0, ay - 0.04, -0.29), (0, ay - 0.10, -0.29), 0.006, 0.006, "GOLD")
    g.lathe([(0.0, -0.20), (0.022, -0.17), (0.016, -0.12), (0.01, -0.10)], 6, ["RED", "RED", "GOLD"],
            T(0, ay, -0.29), phase=30)
    # 右の排出口（燃えかすの紙）
    g.box((0.008, 0.03, 0.06), "INK", center=(0.079, ay, -0.08))
    body = rig.part("Body", g, (0, 0, 0), root)

    # 回転弾倉（花火玉 3 発。z 軸まわり）。視界を遮らないよう筒の下、握りの前に吊る
    g = Geo()
    dc = (0, ay - 0.135, 0.20)
    beam(g, (0, ay - 0.07, 0.20), (0, ay - 0.105, 0.20), 0.02, 0.03, "GOLD")
    g.lathe([(0.03, -0.07), (0.03, 0.07)], 6, "WOOD_DARK", T(*dc) @ AXIS_Z, cap_colors=("GOLD", "GOLD"))
    shells = [("PINK", "YELLOW"), ("CYAN", "WHITE"), ("LIME", "ORANGE")]
    for k, (c1, c2) in enumerate(shells):
        a = math.radians(120 * k + 90)
        c = (dc[0] + math.cos(a) * 0.055, dc[1] + math.sin(a) * 0.055, dc[2])
        g.lathe([(0.0, -0.04), (0.028, -0.028), (0.04, 0.0), (0.028, 0.028), (0.0, 0.04)], 10, c1,
                T(*c) @ AXIS_Z, sector_colors=lambda i, j, c2=c2: c2 if j % 2 else None)
        rod(g, (c[0], c[1], c[2] - 0.04), (c[0], c[1], c[2] - 0.065), 0.004, 3, "INK")
    rig.part("ShellDrum", g, dc, body)

    rig.empty("Muzzle", (0, ay, 0.43), root, size=0.03)
    rig.empty("Eject", (0.08, ay, -0.08), root, size=0.03)
    return root


BUILDERS = {
    "MachineGun": build_machinegun,
    "Shotgun": build_shotgun,
    "Rocket": build_rocket,
    "Laser": build_laser,
    "Hanabi": build_hanabi,
}

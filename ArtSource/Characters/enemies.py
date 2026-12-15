"""敵ロボット 4 種と、その破片セットの組み立て。

座標はゲーム座標（x 右 / y 上 / z 前, m）。各敵は足元中心が原点の空オブジェクトを根に持ち、
部品（Body / Head / Arm / Leg / Wheel ...）は関節の位置にピボットを置いた別オブジェクト。
回転はすべて 0（Unity 側で手続き的に回す前提）。
"""
import math

from mathutils import Vector

from meshkit import Geo, T, S, Rx, Ry, Rz, look_along, AXIS_X, AXIS_Z

# 三角形の上限（受け入れ条件）
LIMITS = {"Zako": 600, "Dash": 800, "Deka": 2000, "Boss": 15000}


# ---------------------------------------------------------------- 小道具

def beam(geo, a, b, w, h, color, M=None):
    """点 a から b へ伸びる角材（断面 w x h）。"""
    a, b = Vector(a), Vector(b)
    d = b - a
    m = T(*a) @ look_along(d)
    if M is not None:
        m = M @ m
    return geo.box((w, d.length, h), color, m, center=(0, d.length / 2, 0))


def rod(geo, a, b, r, n, color, M=None, r_end=None, cap_colors=None):
    """点 a から b へ伸びる n 角柱。"""
    a, b = Vector(a), Vector(b)
    d = b - a
    m = T(*a) @ look_along(d)
    if M is not None:
        m = M @ m
    return geo.lathe([(r, 0.0), (r if r_end is None else r_end, d.length)], n, color, m, cap_colors=cap_colors)


def side(x=0.0, y=0.0, z=0.0):
    """側面図（前, 上）の多角形を x 方向へ押し出すための行列。"""
    return T(x, y, z) @ Ry(-90)


def top(x=0.0, y=0.0, z=0.0):
    """上面図（右, 前）の多角形を y 方向へ押し出すための行列。"""
    return T(x, y, z) @ Rx(90)


def arc_pts(cx, cy, r, a0, a1, n):
    return [(cx + math.cos(math.radians(a0 + (a1 - a0) * i / (n - 1))) * r,
             cy + math.sin(math.radians(a0 + (a1 - a0) * i / (n - 1))) * r) for i in range(n)]


def gear_pts(r_out, r_in, teeth, phase=0.0):
    pts = []
    for i in range(teeth):
        a = 2 * math.pi * i / teeth + math.radians(phase)
        w = math.pi / teeth * 0.55
        pts.append((math.cos(a - w) * r_out, math.sin(a - w) * r_out))
        pts.append((math.cos(a + w) * r_out, math.sin(a + w) * r_out))
        b = a + math.pi / teeth
        pts.append((math.cos(b) * r_in, math.sin(b) * r_in))
    return pts


def tomoe_pts(rot_deg, scale=1.0):
    """三つ巴の 1 つ（頭が丸く、尾が外周に沿って細くなる勾玉形）。"""
    pts_l, pts_r = [], []
    steps = 7
    for i in range(steps):
        t = i / (steps - 1)
        phi = math.radians(rot_deg + 150 * t)
        r = (0.20 + 0.20 * t) * scale
        w = (0.13 * (1 - t) ** 0.8) * scale
        p = Vector((math.cos(phi) * r, math.sin(phi) * r))
        # 進行方向
        phi2 = math.radians(rot_deg + 150 * min(1.0, t + 0.01))
        r2 = (0.20 + 0.20 * min(1.0, t + 0.01)) * scale
        q = Vector((math.cos(phi2) * r2, math.sin(phi2) * r2))
        d = (q - p).normalized() if (q - p).length > 1e-9 else Vector((-math.sin(phi), math.cos(phi)))
        nrm = Vector((-d.y, d.x))
        pts_l.append(p + nrm * w)
        pts_r.append(p - nrm * w)
    # 頭の丸み（尾と反対側の半円）
    head_c = Vector((math.cos(math.radians(rot_deg)) * 0.20 * scale, math.sin(math.radians(rot_deg)) * 0.20 * scale))
    d0 = Vector((-math.sin(math.radians(rot_deg)), math.cos(math.radians(rot_deg))))
    n0 = Vector((-d0.y, d0.x))
    cap = []
    for k in range(1, 5):
        a = math.pi * k / 5
        cap.append(head_c + (-n0 * math.cos(a) - d0 * math.sin(a)) * 0.13 * scale)
    poly = list(reversed(pts_r[1:])) + [pts_r[0]] + cap + [pts_l[0]] + pts_l[1:-1]
    return [(p.x, p.y) for p in poly]


def zigzag_paper(w, h, steps):
    """紙垂（しで）のジグザグ。上端中心が原点、下へ伸びる。"""
    pts = []
    seg = h / steps
    left, right = [], []
    for i in range(steps + 1):
        off = (w * 0.5 if i % 2 else -w * 0.5) if 0 < i < steps else 0.0
        y = -seg * i
        left.append((off - w / 2, y))
        right.append((off + w / 2, y))
    pts = left + list(reversed(right))
    return pts


# ================================================================ ザコ
# きつね面のゼンマイおもちゃロボ。法被（はっぴ）・はちまき・風車。高さ 1.2 m。

def build_zako(rig, origin=(0, 0, 0)):
    ox, oy, oz = origin

    def P(x, y, z):
        return (x + ox, y + oy, z + oz)

    root = rig.empty("Enemy_Zako", P(0, 0, 0), size=0.3, kind="ARROWS")

    # --- Body（ピボット = 腰）
    g = Geo()
    g.lathe([(0.18, 0.30), (0.235, 0.42), (0.235, 0.48), (0.215, 0.66), (0.17, 0.76)], 8,
            ["VAR_SUB", "NAVY", "VAR_MAIN", "VAR_MAIN"], T(*P(0, 0, 0)), phase=22.5,
            cap_colors=("NAVY", "VAR_MAIN"))
    # 胸の菱紋（クリーム地に発光ピンク）
    g.prism(0.075, 4, 0.03, {"front": "CREAM", "side": "RED"}, T(*P(0, 0.585, 0.205)), phase=90)
    g.prism(0.04, 4, 0.02, "GLOW_PINK", T(*P(0, 0.585, 0.228)), phase=90)
    body = rig.part("Body", g, P(0, 0.40, 0), root)

    # --- Key（背中のゼンマイ。z 軸まわりに回す）
    g = Geo()
    g.cyl(0.022, 0.0, 0.12, 4, "BRASS", T(*P(0, 0.56, -0.18)) @ Rx(-90), phase=45)
    bow = [(0.0, 0.02), (0.06, 0.075), (0.12, 0.05), (0.12, -0.05), (0.06, -0.075), (0.0, -0.02),
           (-0.06, -0.075), (-0.12, -0.05), (-0.12, 0.05), (-0.06, 0.075)]
    g.extrude(bow, 0.03, {"front": "GOLD", "side": "BRASS"}, T(*P(0, 0.56, -0.31)))
    rig.part("Key", g, P(0, 0.56, -0.21), body)

    # --- Head（ピボット = 首）
    g = Geo()
    g.lathe([(0.0, 0.75), (0.20, 0.78), (0.235, 0.92), (0.232, 1.02), (0.17, 1.12), (0.0, 1.15)], 8,
            ["NAVY", "NAVY", "RED", "NAVY", "NAVY"], T(*P(0, 0, 0)), phase=22.5)
    # はちまきの結び目（後ろ）
    g.box((0.10, 0.07, 0.06), "RED", T(*P(0, 0.975, -0.235)) @ Rz(20))
    # きつね面
    mask = [(0.0, 0.80), (0.09, 0.82), (0.16, 0.88), (0.19, 0.97), (0.185, 1.06), (0.18, 1.22),
            (0.09, 1.09), (0.0, 1.075), (-0.09, 1.09), (-0.18, 1.22), (-0.185, 1.06), (-0.19, 0.97),
            (-0.16, 0.88), (-0.09, 0.82)]
    g.extrude([(x + ox, y + oy) for x, y in mask], 0.05, {"front": "WHITE", "back": "WHITE", "side": "SILVER"},
              T(0, 0, oz), z0=0.195)
    # 鼻先（マズル）: 先端は黒
    g.hexa([P(-0.07, 0.83, 0.24), P(0.07, 0.83, 0.24), P(0.03, 0.845, 0.35), P(-0.03, 0.845, 0.35),
            P(-0.07, 0.94, 0.24), P(0.07, 0.94, 0.24), P(0.03, 0.885, 0.35), P(-0.03, 0.885, 0.35)],
           {"all": "WHITE", "front": "INK"})
    # 目（発光シアン、きつね目に吊り上げる）
    for sx in (1, -1):
        g.box((0.085, 0.024, 0.02), "GLOW_CYAN", T(*P(sx * 0.08, 0.975, 0.248)) @ Rz(sx * 18))
        # 隈取り（赤）
        g.box((0.09, 0.016, 0.014), "RED", T(*P(sx * 0.085, 1.025, 0.247)) @ Rz(sx * 28))
        # 耳の内側（ピンク）
        ear = [(sx * 0.095, 1.10), (sx * 0.165, 1.12), (sx * 0.17, 1.19)]
        if sx < 0:
            ear = list(reversed(ear))
        g.extrude([(x + ox, y + oy) for x, y in ear], 0.012, "PINK", T(0, 0, oz), z0=0.244)
    head = rig.part("Head", g, P(0, 0.76, 0), body)

    # --- Arms（ピボット = 肩）
    for sx, nm in ((1, "Arm_R"), (-1, "Arm_L")):
        g = Geo()
        sh = P(sx * 0.24, 0.68, 0.0)
        hand = P(sx * 0.30, 0.46, 0.06)
        rod(g, sh, hand, 0.055, 6, "VAR_MAIN", cap_colors=("VAR_MAIN", "WHITE"))
        g.sphere(0.065, 6, 3, "WHITE", T(*hand))
        arm = rig.part(nm, g, sh, body)
        if sx == 1:
            # 風車（かざぐるま）を持つ
            g = Geo()
            beam(g, P(0.30, 0.42, 0.07), P(0.30, 0.84, 0.10), 0.018, 0.018, "WOOD_LIGHT")
            hub = P(0.30, 0.86, 0.12)
            cols = ["PINK", "CYAN", "YELLOW", "LIME"]
            for k in range(4):
                blade = [(0.0, 0.0), (0.13, 0.0), (0.13, 0.13)]
                g.extrude(blade, 0.01, cols[k], T(*hub) @ Rz(90 * k + 10))
            rig.part("Pinwheel", g, hub, arm)

    # --- Legs（ピボット = 股関節）
    for sx, nm in ((1, "Leg_R"), (-1, "Leg_L")):
        g = Geo()
        hip = P(sx * 0.12, 0.36, 0.0)
        g.cyl(0.065, 0.10, 0.36, 6, "SLATE", T(*P(sx * 0.12, 0, 0)), phase=30)
        g.box((0.13, 0.08, 0.20), "WHITE", center=P(sx * 0.12, 0.075, 0.03))  # 足袋
        g.box((0.15, 0.035, 0.25), {"all": "WOOD_LIGHT", "top": "WOOD_LIGHT", "front": "RED"},
              center=P(sx * 0.12, 0.0175, 0.03))                                 # 下駄
        rig.part(nm, g, hip, body)
    return root


# ================================================================ ダッシュ
# 天狗面の一輪ロボ。前のめりで突っ込む。背中にロケット花火、はちまきの尾がなびく。

DASH_LEAN = 55.0


def build_dash(rig, origin=(0, 0, 0)):
    ox, oy, oz = origin

    def P(x, y, z):
        return (x + ox, y + oy, z + oz)

    def PV(v):
        return P(v.x, v.y, v.z)

    root = rig.empty("Enemy_Dash", P(0, 0, 0), size=0.3, kind="ARROWS")
    axle = P(0, 0.30, 0)

    # --- Wheel（ピボット = 車軸。x 軸まわりに回す）
    g = Geo()
    def tire_sector(seg, j):
        return "PINK" if seg in (1, 3) and j % 5 == 0 else None
    g.lathe([(0.30, -0.08), (0.30, 0.08), (0.17, 0.08), (0.17, -0.08)], 10,
            ["INK", "CHARCOAL", "SLATE", "CHARCOAL"], T(*axle) @ AXIS_X, closed_profile=True,
            sector_colors=tire_sector)
    g.cyl(0.17, -0.07, 0.07, 6, "CYAN", T(*axle) @ AXIS_X, cap_colors=("TEAL", "TEAL"))
    for sx in (1, -1):
        g.prism(0.07, 6, 0.02, "GLOW_CYAN", T(*axle) @ Ry(90 * sx), z0=0.065)
    rig.part("Wheel", g, axle, root)

    # --- Body（ピボット = 車軸。前傾した胴）
    g = Geo()
    # 泥よけ（車輪の上半分を覆う弧）
    outer = arc_pts(0, 0, 0.41, 30, 165, 7)
    inner = list(reversed(arc_pts(0, 0, 0.335, 30, 165, 7)))
    g.extrude(outer + inner, 0.25, {"front": "CYAN", "side": "TEAL"}, side(*axle))
    lean = math.radians(DASH_LEAN)
    a = Vector((0, math.cos(lean), math.sin(lean)))
    back_n = Vector((0, math.sin(lean), -math.cos(lean)))
    hip = Vector((0, 0.62, -0.12))
    g.lathe([(0.15, 0.0), (0.21, 0.16), (0.22, 0.36), (0.17, 0.56)], 8,
            ["INDIGO", "CYAN", "INDIGO"], T(*P(*hip)) @ look_along(a), phase=22.5)
    # 背中のロケット花火 x2
    mid = hip + a * 0.30 + back_n * 0.21
    for sx in (1, -1):
        c = mid + Vector((sx * 0.12, 0, 0))
        base = c - a * 0.24
        m = T(*PV(base)) @ look_along(a)
        g.lathe([(0.045, 0.0), (0.062, 0.05), (0.062, 0.36), (0.0, 0.50)], 6,
                ["CHARCOAL", "RED", "GOLD"], m, phase=30)
        g.lathe([(0.045, 0.0), (0.0, -0.22)], 6, "GLOW_PINK", m, phase=0)
        g.lathe([(0.03, 0.0), (0.0, -0.34)], 4, "GLOW_AMBER", m, phase=45)
        beam(g, PV(base + Vector((sx * 0.06, 0, 0))), PV(base + Vector((sx * 0.06, 0, 0)) - a * 0.55),
             0.018, 0.018, "WOOD_LIGHT")
    # 胸の梵天（ぼんてん。山伏の飾り）
    chest = hip + a * 0.40 - back_n * 0.21
    for sx, col in ((1, "PINK"), (-1, "CYAN")):
        g.sphere(0.06, 6, 3, col, T(*PV(chest + Vector((sx * 0.09, 0, 0)))))
    body = rig.part("Body", g, axle, root)

    # --- Head（ピボット = 首）
    neck = hip + a * 0.60
    hc = Vector((0, 1.06, 0.45))
    g = Geo()
    g.sphere(0.17, 8, 4, "RED", T(*PV(hc)), phase=22.5, squash=1.0)
    # 長い鼻（突撃の角）
    g.lathe([(0.058, 0.0), (0.042, 0.30), (0.0, 0.44)], 6, ["RED", "RED_DEEP"],
            T(*PV(hc + Vector((0, -0.01, 0.13)))) @ AXIS_Z, phase=30)
    for sx in (1, -1):
        # 怒り眉（白）と吊り目（発光アンバー）
        g.box((0.11, 0.035, 0.05), "WHITE", T(*PV(hc + Vector((sx * 0.075, 0.075, 0.135)))) @ Rz(sx * 20))
        g.box((0.07, 0.024, 0.03), "GLOW_AMBER", T(*PV(hc + Vector((sx * 0.07, 0.035, 0.15)))) @ Rz(sx * 16))
    # 頭襟（ときん）
    g.lathe([(0.05, 0.0), (0.05, 0.04), (0.0, 0.08)], 6, ["INK", "INK"],
            T(*PV(hc + Vector((0, 0.15, 0.05)))) @ Rx(25), phase=30)
    # 後ろ髪（白い房）
    for k, (yy, xx) in enumerate(((0.06, 0.0), (-0.02, 0.09), (-0.02, -0.09))):
        g.pyramid(0.06, 0.20, "WHITE", T(*PV(hc + Vector((xx, yy, -0.12)))) @ look_along((xx * 2, 0.15, -1)))
    # はちまきの尾（なびく）
    tail = [(0.0, 0.07), (-0.18, 0.11), (-0.36, 0.06), (-0.55, 0.10), (-0.55, 0.05), (-0.36, 0.01),
            (-0.18, 0.06), (0.0, 0.02)]
    for sx in (1, -1):
        g.extrude(tail, 0.025, "PINK", side(*PV(hc + Vector((sx * 0.05, 0.02, -0.12)))))
    head = rig.part("Head", g, PV(neck), body)

    # --- Arms（ピボット = 肩。後ろへ流した腕）
    sh_c = hip + a * 0.48
    for sx, nm in ((1, "Arm_R"), (-1, "Arm_L")):
        g = Geo()
        sh = sh_c + Vector((sx * 0.21, 0, 0))
        hand = Vector((sx * 0.31, 0.66, -0.12))
        rod(g, PV(sh), PV(hand), 0.05, 6, "INDIGO", cap_colors=("INDIGO", "WHITE"))
        g.sphere(0.065, 6, 3, "WHITE", T(*PV(hand)))
        rig.part(nm, g, PV(sh), body)
    return root


# ================================================================ デカブツ
# 長胴太鼓の胴体に、樽の頭と鬼の面。両手にばち。背中に爆発物の提灯。高さ 2.5 m。

def build_deka(rig, origin=(0, 0, 0)):
    ox, oy, oz = origin

    def P(x, y, z):
        return (x + ox, y + oy, z + oz)

    root = rig.empty("Enemy_Deka", P(0, 0, 0), size=0.5, kind="ARROWS")
    dc = P(0, 1.38, 0)   # 太鼓の中心

    # --- Body（ピボット = 腰）
    g = Geo()
    g.lathe([(0.62, -0.52), (0.70, -0.34), (0.74, 0.0), (0.70, 0.34), (0.62, 0.52)], 14,
            ["RED_DEEP", "RED", "RED", "RED_DEEP"], T(*dc) @ AXIS_Z, cap_colors=("WOOD_DARK", "WOOD_DARK"))
    # 鼓面（前はクリーム、後ろは紙色）
    g.prism(0.60, 14, 0.04, {"front": "CREAM", "side": "PAPER"}, T(*dc), z0=0.52, phase=0)
    g.prism(0.60, 14, 0.04, {"front": "PAPER", "back": "PAPER", "side": "PAPER"}, T(*dc), z0=-0.56, phase=0)
    # 三つ巴（発光。倒すと爆発する「芯」）
    for k in range(3):
        g.extrude(tomoe_pts(120 * k + 90, 1.12), 0.02, "GLOW_LANTERN", T(*dc), z0=0.555)
    # 鋲（びょう）: 前後の縁に金の小さな四角錐
    for zz, cnt in ((0.47, 14), (-0.47, 12)):
        for k in range(cnt):
            ang = 2 * math.pi * (k + 0.5) / cnt
            dirv = Vector((math.cos(ang), math.sin(ang), 0))
            pos = Vector(dc) + dirv * 0.66 + Vector((0, 0, zz))
            g.pyramid(0.04, 0.045, "GOLD", T(*pos) @ look_along(dirv))
    # しめ縄（胴の真ん中を一周。2 色でねじれて見せる）
    g.torus(0.765, 0.055, 14, 4, "STRAW", T(*dc) @ AXIS_Z,
            sector_colors=lambda i, j: "WOOD_LIGHT" if (i + j) % 2 else None)
    # 紙垂（左右）
    for sx in (1, -1):
        g.extrude(zigzag_paper(0.10, 0.42, 4), 0.012, "WHITE",
                  T(*P(sx * 0.80, 1.35, 0.0)) @ Ry(90))
    # 背中の爆薬提灯
    for sx in (1, -1):
        _lantern_v(g, P(sx * 0.30, 1.22, -0.64), 0.48, 0.19, "GLOW_LANTERN", n=6)
        beam(g, P(sx * 0.30, 1.70, -0.64), P(sx * 0.30, 1.86, -0.55), 0.03, 0.03, "INK")
    body = rig.part("Body", g, P(0, 0.80, 0), root)

    # --- Head（ピボット = 首。樽＋鬼の面＋導火線）
    g = Geo()
    hb = P(0, 2.02, 0)
    g.lathe([(0.30, 0.0), (0.32, 0.05), (0.34, 0.12), (0.35, 0.22), (0.34, 0.32), (0.32, 0.39), (0.30, 0.44)], 10,
            ["BAMBOO_DARK", "WOOD_LIGHT", "WOOD_LIGHT", "WOOD_LIGHT", "WOOD_LIGHT", "BAMBOO_DARK"],
            T(*hb), cap_colors=("WOOD", "WOOD_LIGHT"))
    face = [(0.0, -0.17), (0.12, -0.15), (0.21, -0.07), (0.23, 0.05), (0.19, 0.15), (0.0, 0.17),
            (-0.19, 0.15), (-0.23, 0.05), (-0.21, -0.07), (-0.12, -0.15)]
    fz = hb[2] + 0.30
    fc = (hb[0], hb[1] + 0.21)
    g.extrude([(x + fc[0], y + fc[1]) for x, y in face], 0.07, {"front": "CORAL", "side": "RED"}, T(0, 0, 0), z0=fz)
    for sx in (1, -1):
        # 角
        g.lathe([(0.055, 0.0), (0.0, 0.22)], 6, "CREAM",
                T(*P(sx * 0.17, 2.38, 0.24)) @ look_along((sx * 0.6, 1.0, 0.25)), cap_colors=("GOLD", "CREAM"))
        # 目と眉
        g.box((0.11, 0.045, 0.03), "GLOW_YELLOW", T(*P(sx * 0.085, 2.25, fz + 0.075)) @ Rz(sx * 15))
        g.box((0.14, 0.045, 0.05), "INK", T(*P(sx * 0.09, 2.315, fz + 0.075)) @ Rz(sx * 22))
        # 牙
        g.pyramid(0.025, 0.07, "WHITE", T(*P(sx * 0.07, 2.12, fz + 0.075)))
    g.box((0.20, 0.035, 0.03), "INK", center=P(0, 2.13, fz + 0.072))
    # 導火線と火花
    tube_pts = [P(0, 2.44, -0.02), P(0.03, 2.52, -0.05), P(0.09, 2.57, -0.09)]
    g.tube_path(tube_pts, 0.025, 4, "INK")
    g.octa(0.07, "GLOW_AMBER", T(*P(0.10, 2.59, -0.10)))
    g.octa(0.05, "GLOW_YELLOW", T(*P(0.10, 2.59, -0.10)) @ Ry(45) @ Rx(45))
    rig.part("Head", g, P(0, 2.04, 0), body)

    # --- Arms（ピボット = 肩。小さな締太鼓の肩、ばちを持つ腕）
    for sx, nm in ((1, "Arm_R"), (-1, "Arm_L")):
        g = Geo()
        sh = Vector(P(sx * 0.86, 1.62, 0.0))
        g.lathe([(0.17, -0.13), (0.21, 0.0), (0.17, 0.13)], 8, ["RED_DEEP", "RED_DEEP"],
                T(*sh) @ AXIS_X, phase=22.5, cap_colors=("CREAM", "CREAM"))
        elbow = Vector(P(sx * 1.00, 1.20, 0.14))
        hand = Vector(P(sx * 1.02, 0.98, 0.40))
        rod(g, sh, elbow, 0.11, 6, "CHARCOAL")
        g.sphere(0.13, 6, 3, "GOLD", T(*elbow))
        rod(g, elbow, hand, 0.12, 6, "CHARCOAL")
        g.sphere(0.17, 8, 4, "WHITE", T(*hand), phase=22.5)
        # ばち
        stick_a = hand + Vector((0, -0.12, -0.10))
        stick_b = hand + Vector((0, 0.62, 0.55))
        rod(g, stick_a, stick_b, 0.045, 6, "WOOD_LIGHT", r_end=0.055, cap_colors=("WOOD", "RED"))
        rig.part(nm, g, tuple(sh), body)

    # --- Legs（ピボット = 股関節。太い脚と大きな下駄）
    for sx, nm in ((1, "Leg_R"), (-1, "Leg_L")):
        g = Geo()
        x = sx * 0.40
        g.lathe([(0.21, 0.22), (0.18, 0.50), (0.20, 0.82)], 8, ["CHARCOAL", "SLATE"],
                T(*P(x, 0, 0)), phase=22.5)
        g.tbox((0.34, 0.48), (0.28, 0.36), 0.18, {"all": "WHITE"}, T(*P(x, 0.12, 0.06)))
        g.box((0.40, 0.06, 0.58), {"all": "WOOD", "top": "WOOD_LIGHT"}, center=P(x, 0.09, 0.06))
        for zz in (0.22, -0.12):
            g.box((0.36, 0.06, 0.08), "WOOD_DARK", center=P(x, 0.03, zz))
        g.box((0.08, 0.05, 0.20), "RED", center=P(x, 0.32, 0.22))   # 鼻緒
        rig.part(nm, g, P(x, 0.80, 0), body)
    return root


# ================================================================ ボス 山車ロボ
# 二層の山車（だし）に獅子頭。四輪の木の車輪、提灯の列、唐破風、房、のぼり、
# 両腕に大うちわと大木槌。高さ 8 m。

def _hip_roof(g, y0, y1, hx, hz, M, colors):
    """四隅が反った寄棟屋根（4 角の回転体を縦横に伸ばす）。"""
    k = 1.0 / math.cos(math.radians(45))
    prof = [(1.0, y0), (1.0, y0 + 0.12), (0.84, y0 + (y1 - y0) * 0.32), (0.66, y0 + (y1 - y0) * 0.55),
            (0.50, y0 + (y1 - y0) * 0.78), (0.40, y1)]
    g.lathe(prof, 4, colors, M, phase=45, radial_scale=(hx * k, hz * k),
            cap_colors=("WOOD_DARK", colors[-1]))


def _lantern_v(g, pos, h, r, body, n=8, cap="INK"):
    """一体型の提灯（上下の黒い枠まで 1 つの回転体）。"""
    x, y, z = pos
    ch = h * 0.12
    prof = [(0.0, 0.0), (r * 0.6, 0.0), (r * 0.6, ch), (r * 0.9, ch + (h - 2 * ch) * 0.2),
            (r, h * 0.5), (r * 0.9, h - ch - (h - 2 * ch) * 0.2), (r * 0.6, h - ch), (r * 0.6, h), (0.0, h)]
    cols = [cap, cap, body, body, body, body, cap, cap]
    g.lathe(prof, n, cols, T(x, y, z), phase=180.0 / n)


def build_boss(rig, origin=(0, 0, 0)):
    ox, oy, oz = origin

    def P(x, y, z):
        return (x + ox, y + oy, z + oz)

    def PV(v):
        return P(v[0], v[1], v[2])

    root = rig.empty("Enemy_Boss", P(0, 0, 0), size=1.5, kind="ARROWS")

    # ------------------------------------------------ Base（台車）
    g = Geo()
    g.box((4.0, 0.5, 5.6), {"all": "RED_DEEP", "top": "WOOD", "bottom": "INK"}, center=P(0, 1.30, 0))
    # 縁の金具と黒い梁
    for yy, col in ((1.56, "GOLD"), (1.05, "INK")):
        g.box((4.08, 0.08, 0.10), col, center=P(0, yy, 2.80))
        g.box((4.08, 0.08, 0.10), col, center=P(0, yy, -2.80))
        g.box((0.10, 0.08, 5.68), col, center=P(2.02, yy, 0))
        g.box((0.10, 0.08, 5.68), col, center=P(-2.02, yy, 0))
    # 金の飾り金具（前面）
    for xx in (-1.4, 0.0, 1.4):
        g.prism(0.16, 6, 0.05, {"front": "GOLD", "side": "BRASS"}, T(*P(xx, 1.30, 2.80)), phase=0)
    # 車軸
    for zz in (1.9, -1.9):
        g.box((4.6, 0.22, 0.22), "INK", center=P(0, 1.0, zz))
    # 前の梶棒（かじぼう）と房
    for sx in (1, -1):
        beam(g, P(sx * 0.9, 1.15, 2.6), P(sx * 0.9, 1.0, 4.3), 0.18, 0.18, "WOOD_DARK")
        _tassel(g, P(sx * 0.9, 0.95, 4.25), 0.45, "RED")
    beam(g, P(-1.05, 1.02, 4.1), P(1.05, 1.02, 4.1), 0.16, 0.16, "WOOD_DARK")
    # 綱（つな）の結び目
    g.torus(0.16, 0.05, 8, 4, "WHITE", T(*P(0, 1.02, 4.1)) @ AXIS_Z,
            sector_colors=lambda i, j: "RED" if (i + j) % 2 else None)
    base = rig.part("Base", g, P(0, 1.30, 0), root)

    # ------------------------------------------------ Wheels
    for sx, sz, nm in ((1, 1, "Wheel_FR"), (-1, 1, "Wheel_FL"), (1, -1, "Wheel_RR"), (-1, -1, "Wheel_RL")):
        g = Geo()
        c = P(sx * 2.28, 1.0, sz * 1.9)
        m = T(*c) @ AXIS_X
        def wood_sector(seg, j):
            return "WOOD_DARK" if seg in (1, 3) and j % 2 else None
        g.lathe([(1.0, -0.18), (1.0, 0.18), (0.78, 0.18), (0.78, -0.18)], 16,
                ["INK", "WOOD", "WOOD_DARK", "WOOD"], m, closed_profile=True, sector_colors=wood_sector)
        for k in range(8):
            ang = 360.0 / 8 * k + 22.5
            g.box((0.12, 0.66, 0.12), "WOOD_LIGHT", T(*c) @ Rx(ang), center=(0, 0.47, 0))
        g.lathe([(0.25, -0.22), (0.25, 0.22)], 8, "GOLD", m, phase=22.5)
        g.prism(0.15, 8, 0.03, "GLOW_LANTERN", T(*P(sx * (2.28 + 0.23), 1.0, sz * 1.9)) @ Ry(90 * sx), phase=22.5)
        rig.part(nm, g, c, base)

    # ------------------------------------------------ Body（山車の本体。ピボット = 台の上面中心）
    g = Geo()
    y0 = 1.55
    # 勾欄（こうらん：手すり）
    posts = [(-1.9, -2.7), (0, -2.7), (1.9, -2.7), (-1.9, 2.7), (0, 2.7), (1.9, 2.7),
             (-1.9, -0.9), (-1.9, 0.9), (1.9, -0.9), (1.9, 0.9)]
    for x, z in posts:
        g.box((0.12, 0.55, 0.12), "RED", center=P(x, y0 + 0.275, z))
    for x, z in [(-1.9, -2.7), (1.9, -2.7), (-1.9, 2.7), (1.9, 2.7)]:
        g.lathe([(0.0, 0.0), (0.09, 0.04), (0.11, 0.12), (0.0, 0.26)], 6, ["GOLD", "GOLD", "GOLD"],
                T(*P(x, y0 + 0.55, z)))
    g.box((3.92, 0.08, 0.10), "RED_DEEP", center=P(0, y0 + 0.50, 2.7))
    g.box((3.92, 0.08, 0.10), "RED_DEEP", center=P(0, y0 + 0.50, -2.7))
    g.box((0.10, 0.08, 5.5), "RED_DEEP", center=P(1.9, y0 + 0.50, 0))
    g.box((0.10, 0.08, 5.5), "RED_DEEP", center=P(-1.9, y0 + 0.50, 0))
    # 一層目：光る障子の箱 + 格子 + 柱
    g.box((2.8, 2.25, 4.0), "GLOW_AMBER", center=P(0, y0 + 1.125, 0))
    for x in (-1.45, 1.45):
        for z in (-2.05, 2.05):
            g.box((0.24, 2.5, 0.24), "RED_DEEP", center=P(x, y0 + 1.25, z))
    for z in (2.01, -2.01):
        for x in (-0.47, 0.47):
            g.box((0.07, 2.2, 0.05), "INK", center=P(x, y0 + 1.1, z))
        g.box((2.8, 0.07, 0.05), "INK", center=P(0, y0 + 0.95, z))
    for x in (1.41, -1.41):
        for z in (-0.67, 0.67):
            g.box((0.05, 2.2, 0.07), "INK", center=P(x, y0 + 1.1, z))
        g.box((0.05, 0.07, 4.0), "INK", center=P(x, y0 + 0.95, 0))
    # 水引幕（みずひきまく）：裾が波打つ紫の幕、縁は金
    def curtain(width, scallops):
        pts = [(-width / 2, 0.0), (width / 2, 0.0)]
        lower = []
        for i in range(scallops * 2 + 1):
            x = width / 2 - width * i / (scallops * 2)
            y = -0.55 if i % 2 == 0 else -0.78
            lower.append((x, y))
        return pts + lower
    yc = y0 + 2.45
    g.extrude(curtain(3.0, 3), 0.06, {"front": "PURPLE", "side": "GOLD"}, T(*P(0, yc, 2.12)))
    g.extrude(curtain(3.0, 3), 0.06, {"front": "PURPLE", "side": "GOLD"}, T(*P(0, yc, -2.12)) @ Ry(180))
    g.extrude(curtain(4.2, 4), 0.06, {"front": "PURPLE", "side": "GOLD"}, T(*P(1.52, yc, 0)) @ Ry(90))
    g.extrude(curtain(4.2, 4), 0.06, {"front": "PURPLE", "side": "GOLD"}, T(*P(-1.52, yc, 0)) @ Ry(-90))
    # 一層目の屋根（反りのある寄棟）と唐破風
    _hip_roof(g, 4.0, 4.75, 2.25, 2.95, T(*P(0, 0, 0)), ["GOLD", "CHARCOAL", "CHARCOAL", "CHARCOAL", "INK"])
    hafu = []
    n = 9
    for i in range(n):
        t = -1 + 2 * i / (n - 1)
        x = t * 1.6
        y = 0.38 * math.cos(t * math.pi / 2) + 0.10 * (abs(t) ** 6)
        hafu.append((x, y + 0.16))
    lower = [(x, y - 0.20) for x, y in reversed(hafu)]
    g.extrude(hafu + lower, 0.45, {"front": "GOLD", "side": "INK"}, T(*P(0, 4.12, 2.85)))
    g.prism(0.24, 10, 0.06, {"front": "GLOW_GOLD", "side": "GOLD"}, T(*P(0, 4.30, 3.08)))
    # 屋根の四隅の大房（ふさ）
    for sx in (1, -1):
        for sz in (1, -1):
            _tassel(g, P(sx * 2.1, 3.98, sz * 2.8), 0.95, "PURPLE")
    # 一層目の提灯（前後 3 個 x2、左右 5 個 x2）
    cols = ["GLOW_LANTERN", "GLOW_RED", "GLOW_LANTERN"]
    k = 0
    for z in (2.42, -2.42):
        for x in (-1.0, 0.0, 1.0):
            _lantern_v(g, P(x, 3.05, z), 0.62, 0.21, cols[k % 3])
            k += 1
    for x in (1.82, -1.82):
        for z in (-1.8, -0.9, 0.0):
            _lantern_v(g, P(x, 3.05, z), 0.62, 0.21, cols[k % 3])
            k += 1
    # 提灯を吊る綱
    for z in (2.42, -2.42):
        beam(g, P(-1.35, 3.72, z), P(1.35, 3.72, z), 0.04, 0.04, "INK")
    for x in (1.82, -1.82):
        beam(g, P(x, 3.72, -2.1), P(x, 3.72, 0.3), 0.04, 0.04, "INK")
    # 二層目：赤い楼閣
    y2 = 4.75
    g.box((2.1, 1.6, 2.7), {"all": "RED_DEEP", "top": "INK"}, center=P(0, y2 + 0.8, -0.1))
    g.box((1.7, 0.9, 0.06), "GLOW_PINK", center=P(0, y2 + 0.85, -1.47))
    for x in (-1.08, 1.08):
        for z in (-1.48, 1.28):
            g.box((0.16, 1.7, 0.16), "GOLD", center=P(x, y2 + 0.85, z))
    for x in (-1.2, 1.2):
        for z in (-0.95, 0.0, 0.95):
            _lantern_v(g, P(x, y2 + 0.9, z), 0.42, 0.15, "GLOW_CYAN" if z == 0.0 else "GLOW_PINK", n=6)
    _hip_roof(g, 6.35, 7.05, 1.55, 1.95, T(*P(0, 0, -0.1)), ["GOLD", "CHARCOAL", "CHARCOAL", "CHARCOAL", "INK"])
    # 頂上の宝珠と鉾
    g.lathe([(0.20, 7.05), (0.16, 7.2), (0.16, 7.32), (0.24, 7.45), (0.27, 7.6), (0.17, 7.8), (0.0, 7.98)], 8,
            ["GOLD", "GOLD", "GOLD", "GLOW_PINK", "GLOW_PINK", "GLOW_PINK"], T(*P(0, 0, -0.1)))
    # 頂上から四隅へ張った電球の綱（祭りの万国旗の代わり）
    bulb_cols = ["GLOW_PINK", "GLOW_CYAN", "GLOW_AMBER", "GLOW_LIME"]
    top_pt = Vector(P(0, 7.25, -0.1))
    bk = 0
    for sx in (1, -1):
        for sz in (1, -1):
            end = Vector(P(sx * 2.05, 4.05, sz * 2.75))
            prev = top_pt
            steps = 6
            for i in range(1, steps + 1):
                t = i / steps
                pt = top_pt.lerp(end, t) - Vector((0, math.sin(t * math.pi) * 0.45, 0))
                beam(g, prev, pt, 0.03, 0.03, "INK")
                if i < steps:
                    g.octa(0.11, bulb_cols[bk % 4], T(*pt) @ Ry(45))
                    bk += 1
                prev = pt
    # のぼり（後ろの 2 本）
    for sx, col in ((1, "PINK"), (-1, "CYAN")):
        x = sx * 1.75
        rod(g, P(x, y0, -2.55), P(x, 7.0, -2.55), 0.06, 6, "WOOD_DARK", cap_colors=("WOOD_DARK", "GOLD"))
        beam(g, P(x, 6.75, -2.55), P(x - sx * 0.95, 6.75, -2.55), 0.05, 0.05, "WOOD_DARK")
        g.box((0.9, 3.2, 0.04), {"all": col, "left": "WHITE", "right": "WHITE"},
              center=P(x - sx * 0.5, 5.12, -2.55))
        g.box((0.9, 0.3, 0.05), "WHITE", center=P(x - sx * 0.5, 6.55, -2.55))
    body = rig.part("Body", g, P(0, y0, 0), base)

    # ------------------------------------------------ Head（獅子頭。ピボット = 首）
    g = Geo()
    hc = Vector(P(0, 5.8, 2.1))
    HS = 1.18   # 獅子頭の拡大率（下の寸法は拡大前の値）
    g = Geo()
    g.sphere(0.78, 10, 6, "RED", T(*hc) @ S(1.05, 0.82, 0.95), phase=18)
    # 金の眉
    for sx in (1, -1):
        g.box((0.62, 0.17, 0.22), "GOLD", T(*(hc + Vector((sx * 0.33, 0.40, 0.60)))) @ Rz(sx * -14) @ Rx(-12))
        # 目（発光する金の玉と黒目）
        e = hc + Vector((sx * 0.33, 0.17, 0.68))
        g.sphere(0.2, 8, 4, "GLOW_GOLD", T(*e), phase=22.5)
        g.prism(0.09, 6, 0.06, "INK", T(*e), z0=0.17, phase=0)
        # 耳
        g.cone(0.16, 0.38, 6, "GOLD", T(*(hc + Vector((sx * 0.78, 0.35, -0.05)))) @ look_along((sx, 0.6, -0.3)),
               base_color="RED_DEEP")
    # 鼻
    g.sphere(0.24, 8, 4, "RED_DEEP", T(*(hc + Vector((0, -0.05, 0.86)))) @ S(1.25, 0.8, 0.9), phase=22.5)
    for sx in (1, -1):
        g.prism(0.06, 6, 0.04, "INK", T(*(hc + Vector((sx * 0.12, -0.10, 1.04)))))
    # 角
    g.lathe([(0.10, 0.0), (0.06, 0.26), (0.0, 0.42)], 6, ["GOLD", "GOLD"], T(*(hc + Vector((0, 0.58, 0.25)))) @ Rx(28))
    # 上あご・歯（白いギザギザ）
    g.box((1.10, 0.22, 0.55), "RED", center=tuple(hc + Vector((0, -0.38, 0.62))))
    zig = [(-0.48 + 0.96 * i / 10, 0.0 if i % 2 == 0 else -0.14) for i in range(11)]
    teeth = [(-0.5, 0.08), (0.5, 0.08)] + list(reversed(zig))
    g.extrude(teeth, 0.08, "WHITE", T(*(hc + Vector((0, -0.48, 0.88)))))
    # 口の中の光（顎が開くと見える）
    g.box((0.86, 0.3, 0.4), "GLOW_LANTERN", center=tuple(hc + Vector((0, -0.62, 0.52))))
    # たてがみ（後ろへ放射）
    for k in range(12):
        ang = math.radians(15 + k * (150 / 11))
        dirv = Vector((math.cos(ang), math.sin(ang) * 0.9, -0.55)).normalized()
        g.pyramid(0.18, 0.5, "WHITE" if k % 2 else "GOLD", T(*(hc + dirv * 0.55)) @ look_along(dirv))
    g.scale_about(hc, HS)
    head = rig.part("Head", g, tuple(hc + Vector((0, -0.45, -0.65)) * HS), body)

    # 下あご（ピボット = 蝶番。x 軸まわりに開く）
    g = Geo()
    hinge = hc + Vector((0, -0.62, 0.10))
    g.tbox((1.0, 0.82), (1.08, 0.86), 0.24, {"all": "RED", "bottom": "RED_DEEP"},
           T(*(hinge + Vector((0, -0.30, 0.45)))))
    lt = [(-0.46, 0.0)] + [(-0.46 + 0.92 * i / 10, 0.12 if i % 2 else 0.0) for i in range(11)][1:-1] + [(0.46, 0.0), (0.46, -0.08), (-0.46, -0.08)]
    g.extrude(lt, 0.08, "WHITE", T(*(hinge + Vector((0, -0.06, 0.84)))))
    g.box((0.5, 0.06, 0.4), "PINK", center=tuple(hinge + Vector((0, -0.04, 0.45))))
    # 金のあごひげ
    for sx in (-0.25, 0.0, 0.25):
        g.pyramid(0.08, 0.32, "GOLD", T(*(hinge + Vector((sx, -0.30, 0.78)))) @ Rx(160))
    g.scale_about(hc, HS)
    rig.part("Jaw", g, tuple(hc + (hinge - hc) * HS), head)

    # ------------------------------------------------ Arms（肩 → 肘で 2 段）
    for sx, nm in ((1, "R"), (-1, "L")):
        g = Geo()
        sh = Vector(P(sx * 2.15, 3.35, 1.3))
        g.lathe([(0.40, -0.30), (0.48, 0.0), (0.40, 0.30)], 10, ["RED", "RED"],
                T(*sh) @ AXIS_X, cap_colors=("CREAM", "CREAM"))
        g.prism(0.26, 10, 0.04, "GLOW_LANTERN", T(*(sh + Vector((sx * 0.31, 0, 0)))) @ Ry(90 * sx))
        elbow = Vector(P(sx * 2.85, 2.55, 2.2))
        m = T(*sh) @ look_along(elbow - sh)
        L = (elbow - sh).length
        g.lathe([(0.24, 0.0), (0.27, 0.12), (0.27, L - 0.12), (0.24, L)], 6, ["GOLD", "RED_DEEP", "GOLD"], m,
                phase=30)
        arm = rig.part("Arm_" + nm, g, tuple(sh), body)

        g = Geo()
        wrist = Vector(P(sx * 2.95, 3.20, 3.4))
        g.sphere(0.32, 8, 4, "GOLD", T(*elbow), phase=22.5)
        m = T(*elbow) @ look_along(wrist - elbow)
        L = (wrist - elbow).length
        g.lathe([(0.25, 0.0), (0.27, 0.12), (0.27, L - 0.12), (0.22, L)], 6, ["GOLD", "RED", "GOLD"], m, phase=30)
        g.box((0.46, 0.40, 0.40), "WHITE", T(*wrist))
        for k in (-0.13, 0.0, 0.13):
            g.box((0.10, 0.10, 0.22), "SILVER", center=tuple(wrist + Vector((-sx * 0.20, k, 0.08))))
        if sx < 0:
            # 大うちわ
            handle_top = wrist + Vector((0, 1.30, 0.25))
            rod(g, wrist + Vector((0, -0.35, -0.05)), handle_top, 0.06, 6, "WOOD_DARK")
            fc = handle_top + Vector((0, 0.75, 0.12))
            g.prism(0.95, 12, 0.06, {"front": "PAPER", "back": "PAPER", "side": "WOOD_DARK"}, T(*fc) @ Rx(-8))
            g.prism(0.62, 12, 0.02, "GLOW_PINK", T(*fc) @ Rx(-8), z0=0.03)
            g.prism(0.36, 12, 0.02, "WHITE", T(*fc) @ Rx(-8), z0=0.05)
            for kk in range(3):
                g.extrude(tomoe_pts(120 * kk + 90, 0.78), 0.02, "RED", T(*fc) @ Rx(-8), z0=0.07)
        else:
            # 大木槌
            top_h = wrist + Vector((0, 1.45, 0.30))
            rod(g, wrist + Vector((0, -0.30, -0.06)), top_h, 0.07, 6, "WOOD_LIGHT")
            mh = T(*(top_h + Vector((0, 0.32, 0)))) @ AXIS_Z
            g.lathe([(0.40, -0.62), (0.45, -0.52), (0.45, 0.52), (0.40, 0.62)], 10,
                    ["GOLD", "WOOD", "GOLD"], mh, cap_colors=("GLOW_GOLD", "GLOW_GOLD"))
            g.torus(0.46, 0.05, 10, 4, "RED", mh)
        rig.part("Forearm_" + nm, g, tuple(elbow), arm)
    return root


def _tassel(g, pos, h, color):
    """房（ふさ）。pos = 吊り元。"""
    x, y, z = pos
    g.lathe([(0.0, -h), (h * 0.20, -h * 0.85), (h * 0.15, -h * 0.30), (h * 0.08, -h * 0.18),
             (h * 0.10, -h * 0.08), (h * 0.06, 0.0)], 6,
            [color, color, "GOLD", "GOLD", "GOLD"], T(x, y, z), phase=30)


# ================================================================ 破片セット
# 爆発で飛び散る 3〜6 個の小片。各片のピボットは自身の中心。
# 配置は「元の体のおおよその場所」にしてあるので、敵の位置にそのまま置けば自然に散らせる。

def _gear(g, r, teeth, depth, color, M):
    g.extrude(gear_pts(r, r * 0.78, teeth), depth, {"front": color, "side": "BRASS"}, M)
    g.prism(r * 0.32, 6, depth * 1.4, "SLATE", M)


def build_debris(rig, kind, origin=(0, 0, 0)):
    ox, oy, oz = origin

    def P(x, y, z):
        return (x + ox, y + oy, z + oz)

    root = rig.empty("Debris_" + kind, P(0, 0, 0), size=0.2, kind="ARROWS")

    def piece(name, pos, fn):
        g = Geo()
        fn(g, T(*P(*pos)))
        rig.part(name, g, P(*pos), root)

    if kind == "Zako":
        piece("MaskShard", (0.0, 1.0, 0.2), lambda g, M: (
            g.extrude([(-0.09, -0.06), (0.08, -0.08), (0.11, 0.04), (0.02, 0.10), (-0.10, 0.05)], 0.04,
                      {"front": "WHITE", "back": "WHITE", "side": "RED"}, M),
            g.box((0.06, 0.018, 0.02), "GLOW_CYAN", M @ Rz(18), center=(0.01, 0.0, 0.025))))
        piece("Gear", (0.15, 0.6, 0.0), lambda g, M: _gear(g, 0.07, 6, 0.03, "GOLD", M))
        piece("Panel", (-0.18, 0.55, 0.05), lambda g, M: g.extrude(
            [(-0.08, -0.06), (0.09, -0.05), (0.07, 0.07), (-0.06, 0.08)], 0.03,
            {"front": "VAR_MAIN", "back": "NAVY", "side": "VAR_SUB"}, M))
        piece("Spring", (0.05, 0.45, -0.15), lambda g, M: g.tube_path(
            [(math.cos(i * 2.1) * 0.04, -0.06 + i * 0.02, math.sin(i * 2.1) * 0.04) for i in range(7)],
            0.01, 3, "SILVER", M))
        piece("Key", (0.0, 0.56, -0.3), lambda g, M: g.extrude(
            [(0.0, 0.02), (0.06, 0.07), (0.10, 0.0), (0.06, -0.07), (0.0, -0.02), (-0.06, -0.07), (-0.10, 0.0), (-0.06, 0.07)],
            0.025, {"front": "GOLD", "side": "BRASS"}, M))
    elif kind == "Dash":
        piece("NoseTip", (0.0, 1.05, 0.8), lambda g, M: g.lathe(
            [(0.05, -0.10), (0.04, 0.12), (0.0, 0.22)], 6, ["RED", "RED_DEEP"], M @ AXIS_Z))
        piece("TireChunk", (0.0, 0.3, -0.25), lambda g, M: g.extrude(
            arc_pts(0, -0.24, 0.30, 60, 120, 4) + list(reversed(arc_pts(0, -0.24, 0.17, 60, 120, 4))), 0.16,
            {"front": "CHARCOAL", "side": "INK"}, M @ Ry(90)))
        piece("Fender", (0.0, 0.62, -0.15), lambda g, M: g.extrude(
            [(-0.12, -0.05), (0.12, -0.04), (0.10, 0.05), (-0.11, 0.06)], 0.05,
            {"front": "CYAN", "back": "TEAL", "side": "INDIGO"}, M))
        piece("Rocket", (0.12, 0.95, -0.05), lambda g, M: (
            g.lathe([(0.045, -0.12), (0.06, -0.08), (0.06, 0.10), (0.0, 0.18)], 6, ["CHARCOAL", "RED", "GOLD"], M @ Rx(70))))
        piece("Gear", (-0.12, 0.8, 0.1), lambda g, M: _gear(g, 0.07, 6, 0.03, "SILVER", M))
    elif kind == "Deka":
        piece("Stave", (0.6, 1.5, 0.0), lambda g, M: g.extrude(
            arc_pts(-0.72, 0, 0.74, -16, 16, 4) + list(reversed(arc_pts(-0.72, 0, 0.66, -16, 16, 4))), 0.5,
            {"front": "RED", "back": "RED", "side": ["RED_DEEP", "WOOD_DARK", "RED_DEEP", "WOOD", "RED_DEEP", "WOOD_DARK", "RED_DEEP", "WOOD"]}, M))
        piece("DrumheadShard", (-0.15, 1.45, 0.55), lambda g, M: (
            g.extrude([(-0.25, -0.18), (0.22, -0.22), (0.28, 0.10), (0.02, 0.26), (-0.24, 0.12)], 0.04,
                      {"front": "CREAM", "back": "PAPER", "side": "PAPER"}, M),
            g.extrude([(-0.05, -0.12), (0.12, -0.02), (0.02, 0.14), (-0.10, 0.05)], 0.02, "GLOW_LANTERN", M, z0=0.02)))
        piece("Rope", (-0.75, 1.2, 0.0), lambda g, M: g.tube_path(
            [(0, 0.25, 0), (0.05, 0.08, 0.04), (0.0, -0.08, 0.0), (0.06, -0.25, -0.04)], 0.055, 4, "STRAW", M,
            colors=["STRAW", "WOOD_LIGHT", "STRAW"]))
        piece("Hoop", (0.0, 2.2, 0.1), lambda g, M: g.extrude(
            arc_pts(0, 0, 0.35, 0, 150, 6) + list(reversed(arc_pts(0, 0, 0.30, 0, 150, 6))), 0.05,
            "BAMBOO_DARK", M @ Rx(90)))
        piece("Bachi", (0.9, 1.2, 0.5), lambda g, M: g.lathe(
            [(0.045, -0.35), (0.055, 0.35)], 6, "WOOD_LIGHT", M @ Rx(60), cap_colors=("WOOD", "RED")))
        piece("Gear", (-0.4, 0.9, -0.2), lambda g, M: _gear(g, 0.16, 8, 0.06, "GOLD", M))
    elif kind == "Boss":
        piece("Beam", (1.5, 2.5, 1.5), lambda g, M: (
            g.box((0.24, 1.6, 0.24), "RED_DEEP", M @ Rz(30)),
            g.box((0.28, 0.16, 0.28), "GOLD", M @ Rz(30), center=(0, 0.8, 0))))
        piece("RoofTile", (-1.4, 4.2, 1.0), lambda g, M: g.extrude(
            [(-0.7, 0.0), (0.7, 0.0), (0.55, 0.25), (-0.5, 0.3)], 0.9,
            {"front": "CHARCOAL", "back": "INK", "side": ["GOLD", "CHARCOAL", "INK", "CHARCOAL"]}, M))
        piece("Lantern", (1.0, 3.2, -1.5), lambda g, M: _lantern_v(g, tuple(M.translation - Vector((0, 0.31, 0))), 0.62, 0.21, "GLOW_LANTERN"))
        piece("Spoke", (2.3, 1.2, -1.9), lambda g, M: (
            g.box((0.12, 0.9, 0.12), "WOOD_LIGHT", M @ Rx(40)),
            g.extrude(arc_pts(0, -0.7, 0.9, 70, 110, 3) + list(reversed(arc_pts(0, -0.7, 0.75, 70, 110, 3))),
                      0.3, {"front": "WOOD", "side": "INK"}, M @ Ry(90) @ Rz(40))))
        piece("Ornament", (0.0, 6.5, 0.5), lambda g, M: _gear(g, 0.35, 8, 0.1, "GOLD", M))
        piece("FanShard", (-2.8, 4.5, 2.8), lambda g, M: (
            g.extrude([(-0.5, -0.3), (0.45, -0.4), (0.55, 0.3), (-0.1, 0.55), (-0.55, 0.2)], 0.05,
                      {"front": "PAPER", "back": "PAPER", "side": "WOOD_DARK"}, M),
            g.extrude([(-0.25, -0.1), (0.25, -0.2), (0.2, 0.2), (-0.15, 0.25)], 0.02, "GLOW_PINK", M, z0=0.025)))
    else:
        raise ValueError(kind)
    return root


BUILDERS = {
    "Zako": build_zako,
    "Dash": build_dash,
    "Deka": build_deka,
    "Boss": build_boss,
}

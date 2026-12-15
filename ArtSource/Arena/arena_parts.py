"""Prop builders for the night-festival arena.

Each builder draws into an MB in local space: origin on the ground at the footprint centre,
front facing -Y. They are deterministic (randomness comes from an explicit seed).
"""
import math

from arena_lib import TAU, MB, sag_points, rng_for, _area2 as L_area2

# ============================================================================================
# Lanterns
# ============================================================================================
LANTERN_COLS = ["lantern_red", "lantern_orange", "lantern_red", "lantern_warm", "lantern_red", "lantern_pink"]


def lantern(mb, body="lantern_red", s=1.0, n=8, band=None):
    """Hanging paper lantern (chochin). Origin = hanging point at the top; body hangs below."""
    if band:
        prof = [(0.085, -0.52), (0.13, -0.47), (0.205, -0.33), (0.215, -0.24), (0.19, -0.13), (0.13, -0.05), (0.085, 0.0)]
        cols = ["black", body, band, body, body, "black"]
    else:
        prof = [(0.085, -0.52), (0.13, -0.47), (0.215, -0.27), (0.13, -0.05), (0.085, 0.0)]
        cols = ["black", body, body, "black"]
    mb.lathe([(r * s, z * s) for r, z in prof], n, cols)


def lantern_string(mb, a, b, sag, spacing=1.45, wire="charcoal", seed=0, colors=None, s=1.0, n=8, end_margin=0.6):
    """Wire between two points with lanterns hanging along it."""
    a = tuple(a)
    b = tuple(b)
    length = math.dist(a, b)
    segs = max(2, int(length / 1.6))
    pts = sag_points(a, b, sag, segs)
    for p, q in zip(pts, pts[1:]):
        mb.tube(p, q, 0.014, 3, wire)
    usable = length - 2 * end_margin
    if usable <= 0.3:
        return
    count = max(1, int(round(usable / spacing)) + 1)
    cols = colors or LANTERN_COLS
    for k in range(count):
        t = (end_margin + (usable * k / (count - 1) if count > 1 else usable / 2)) / length
        x = a[0] + (b[0] - a[0]) * t
        y = a[1] + (b[1] - a[1]) * t
        z = a[2] + (b[2] - a[2]) * t - sag * 4.0 * t * (1.0 - t)
        with mb.at((x, y, z - 0.02)):
            lantern(mb, cols[(k + seed) % len(cols)], s=s, n=n)


def lantern_pole(mb, h=5.2):
    mb.box(-0.06, -0.06, 0, 0.06, 0.06, h, "wood_dark", skip="b")
    mb.box(-0.09, -0.09, h, 0.09, 0.09, h + 0.06, "charcoal", skip="b")


def tall_pole(mb, h=9.6):
    mb.box(-0.09, -0.09, 0, 0.09, 0.09, h, "wood_dark", skip="b")
    mb.box(-0.6, -0.05, h - 0.5, 0.6, 0.05, h - 0.38, "wood_dark")
    mb.box(-0.13, -0.13, h, 0.13, 0.13, h + 0.08, "charcoal", skip="b")
    for x in (-0.5, 0.5):
        with mb.at((x, 0, h - 0.5)):
            lantern(mb, "lantern_warm", s=0.8)


def lantern_stand(mb, body="lantern_warm"):
    """Big lantern on a wooden post (flanks the torii)."""
    mb.box(-0.08, -0.08, 0, 0.08, 0.08, 2.0, "wood_dark", skip="b")
    mb.box(-0.4, -0.06, 2.0, 0.4, 0.06, 2.1, "wood_dark")
    mb.box(-0.22, -0.22, 0, 0.22, 0.22, 0.18, "stone_dark", skip="b")
    with mb.at((0, 0, 2.0)):
        lantern(mb, body, s=1.9, band="lantern_red")


def lantern_row(mb):
    """Prefab: 3 poles over 12 m with two lantern strings (the arena ring is built from this pattern)."""
    xs = [-6.0, 0.0, 6.0]
    for x in xs:
        with mb.at((x, 0, 0)):
            lantern_pole(mb)
    for i, (x0, x1) in enumerate(zip(xs, xs[1:])):
        lantern_string(mb, (x0, 0, 5.0), (x1, 0, 5.0), 0.4, seed=i * 2)


# ============================================================================================
# Stalls (yatai)  3.4 m wide, 2.2 m deep, ~3.3 m tall, counter towards -Y
# ============================================================================================
W, D = 3.4, 2.2
HW, HD = W / 2, D / 2
Y_EAVE, Z_EAVE = -HD - 0.35, 2.55
Y_RIDGE, Z_RIDGE = HD + 0.12, 2.95
Y_SIGN = -HD - 0.15
Z_SIGN0, Z_SIGN1 = 2.60, 3.30
Y_ICON = Y_SIGN - 0.04


def roof_z(y):
    return Z_EAVE + (y - Y_EAVE) / (Y_RIDGE - Y_EAVE) * (Z_RIDGE - Z_EAVE)


def stall_frame(mb, roof_a, roof_b, sign, trim, skirt, side, counter=True):
    # posts
    for x in (-HW + 0.06, HW - 0.06):
        mb.box(x - 0.05, -HD - 0.05, 0, x + 0.05, -HD + 0.05, roof_z(-HD) - 0.03, "wood_dark", skip="b")
        mb.box(x - 0.05, HD - 0.12, 0, x + 0.05, HD - 0.02, roof_z(HD) - 0.03, "wood_dark", skip="b")
    # back wall and side walls
    mb.box(-HW + 0.1, HD - 0.12, 0, HW - 0.1, HD - 0.04, roof_z(HD) - 0.05, {"side": "canvas", "back": side}, skip="b")
    for sx in (-1, 1):
        x = sx * (HW - 0.06)
        mb.box(x - 0.025, -HD + 0.55, 0, x + 0.025, HD - 0.12, 2.05, side, skip="b")
    # counter
    if counter:
        mb.box(-HW + 0.1, -HD, 0, HW - 0.1, -HD + 0.55, 0.85, {"side": "wood", "front": skirt}, skip="b")
        mb.box(-HW + 0.02, -HD - 0.1, 0.85, HW - 0.02, -HD + 0.62, 0.93, "wood_light")
        mb.box(-HW + 0.1, -HD - 0.005, 0.0, HW - 0.1, -HD + 0.2, 0.12, "white", skip="bk")  # skirt hem stripe
    # prep table at the back
    mb.box(-HW + 0.2, HD - 0.62, 0, HW - 0.2, HD - 0.14, 0.82, {"side": "wood", "top": "wood_light"}, skip="b")
    # striped roof
    n = 8
    x0, x1 = -HW - 0.15, HW + 0.15
    for i in range(n):
        xa = x0 + (x1 - x0) * i / n
        xb = x0 + (x1 - x0) * (i + 1) / n
        col = roof_a if i % 2 == 0 else roof_b
        mb.slab([(xa, Y_EAVE, Z_EAVE), (xb, Y_EAVE, Z_EAVE), (xb, Y_RIDGE, Z_RIDGE), (xa, Y_RIDGE, Z_RIDGE)], 0.05, col)
        # scalloped valance hanging from the eave
        xm = (xa + xb) / 2
        pts = [(xa, Z_EAVE - 0.3), (xm, Z_EAVE - 0.42), (xb, Z_EAVE - 0.3), (xb, Z_EAVE + 0.0), (xa, Z_EAVE + 0.0)]
        mb.extrude_xz(pts, Y_EAVE - 0.035, Y_EAVE - 0.005, col)
    # side valances (short flaps under the roof edge)
    for sx in (-1, 1):
        x = sx * (HW + 0.15)
        pts = [(Y_EAVE, Z_EAVE), (Y_RIDGE, Z_RIDGE), (Y_RIDGE, Z_RIDGE - 0.22), (Y_EAVE, Z_EAVE - 0.3)]
        with mb.at((x, 0, 0), rz=math.pi / 2 if sx > 0 else -math.pi / 2):
            # in this frame local x runs along world y (sign depends on side)
            mb.extrude_xz([(sx * p[0], p[1]) for p in pts], -0.015, 0.015, roof_a)
    # sign board with neon frame
    mb.box(-1.3, Y_SIGN, Z_SIGN0, 1.3, Y_SIGN + 0.1, Z_SIGN1, {"side": "wood_dark", "front": sign}, skip="b")
    yt0, yt1 = Y_SIGN - 0.035, Y_SIGN
    mb.box(-1.33, yt0, Z_SIGN1 - 0.05, 1.33, yt1, Z_SIGN1 + 0.02, trim, skip="k")
    mb.box(-1.33, yt0, Z_SIGN0 - 0.02, 1.33, yt1, Z_SIGN0 + 0.05, trim, skip="k")
    mb.box(-1.33, yt0, Z_SIGN0 + 0.05, -1.26, yt1, Z_SIGN1 - 0.05, trim, skip="k")
    mb.box(1.26, yt0, Z_SIGN0 + 0.05, 1.33, yt1, Z_SIGN1 - 0.05, trim, skip="k")
    # bulb string under the valance
    for k in range(9):
        x = -1.6 + 3.2 * k / 8
        mb.octa((x, Y_EAVE - 0.02, Z_EAVE - 0.52), 0.055, "bulb")
    mb.tube((-1.75, Y_EAVE - 0.02, Z_EAVE - 0.44), (1.75, Y_EAVE - 0.02, Z_EAVE - 0.44), 0.01, 3, "charcoal")
    # hanging work light inside
    mb.octa((0, 0.1, 2.2), 0.08, "bulb")
    # paper lanterns at the front corners
    for x in (-HW - 0.05, HW + 0.05):
        with mb.at((x, Y_EAVE + 0.05, Z_EAVE - 0.05)):
            lantern(mb, "lantern_red", s=0.75, n=6)


def icon_poly(mb, pts, col, layer=0):
    """Flat badge on the sign face (front side only, layered towards the viewer)."""
    if L_area2(pts) < 0:
        pts = pts[::-1]
    y = Y_ICON - 0.01 * layer
    mb.poly([(x, y, z) for x, z in pts], col)


def icon_disc(mb, cx, cz, rx, rz, col, n=12, layer=0):
    icon_poly(mb, [(cx + rx * math.cos(TAU * k / n), cz + rz * math.sin(TAU * k / n)) for k in range(n)], col, layer)


def stall_takoyaki(mb):
    stall_frame(mb, "red", "white", "sign_white", "neon_pink", "red", "red")
    # griddle with takoyaki
    mb.box(-1.1, -HD + 0.05, 0.93, 0.9, -HD + 0.5, 1.03, {"side": "black", "top": "charcoal"})
    for row in range(3):
        for col in range(6):
            x = -0.95 + col * 0.33
            y = -HD + 0.13 + row * 0.15
            with mb.at((x, y, 1.03)):
                mb.lathe([(0.065, 0.0), (0.0, 0.07)], 5, "takoyaki" if (row + col) % 3 else "sauce", cap_bot=False)
    # boat trays stacked
    for k in range(4):
        mb.box(1.05, -HD + 0.15, 0.93 + k * 0.035, 1.45, -HD + 0.42, 0.955 + k * 0.035, "wood_pale", skip="b")
    # back: pans & menu board
    mb.box(-1.2, HD - 0.135, 1.3, 1.2, HD - 0.12, 2.1, {"side": "cream", "front": "cream"}, skip="bk")
    for k in range(4):
        mb.box(-1.0 + k * 0.55, HD - 0.15, 1.5, -0.65 + k * 0.55, HD - 0.135, 1.58, "red", skip="bk")
    # sign icon: octopus
    icon_disc(mb, 0, 2.98, 0.25, 0.21, "e_red", n=14)
    for x in (-0.18, -0.06, 0.06, 0.18):
        icon_disc(mb, x, 2.76, 0.055, 0.1, "e_red", n=8)
    icon_poly(mb, [(-0.25, 3.07), (0.25, 3.07), (0.25, 3.13), (-0.25, 3.13)], "e_blue", layer=1)
    for x in (-0.09, 0.09):
        icon_disc(mb, x, 2.97, 0.06, 0.06, "e_white", n=10, layer=1)
        icon_disc(mb, x + 0.015, 2.96, 0.03, 0.03, "e_black", n=8, layer=2)
    for x in (-0.75, 0.75):
        icon_disc(mb, x, 2.95, 0.17, 0.17, "e_brown", n=12)
        icon_poly(mb, [(x - 0.12, 3.0), (x + 0.12, 3.0), (x + 0.1, 3.06), (x - 0.1, 3.06)], "e_black", layer=1)


def stall_kingyo(mb):
    stall_frame(mb, "blue_pop", "white", "sign_cyan", "neon_cyan", "blue_pop", "blue_pop", counter=False)
    # goldfish pool
    mb.box(-1.5, -HD - 0.05, 0, 1.5, -0.1, 0.5, {"side": "blue_pop", "top": "water"}, skip="b")
    for (xa, ya, xb, yb) in ((-1.55, -HD - 0.1, 1.55, -HD - 0.0), (-1.55, -0.15, 1.55, -0.05),
                             (-1.55, -HD - 0.0, -1.45, -0.15), (1.45, -HD - 0.0, 1.55, -0.15)):
        mb.box(xa, ya, 0.45, xb, yb, 0.56, "white", skip="b")
    rng = rng_for("kingyo")
    for k in range(14):
        x = rng.uniform(-1.3, 1.3)
        y = rng.uniform(-HD + 0.15, -0.3)
        a = rng.uniform(0, TAU)
        col = ["fish_orange", "fish_red", "fish_orange", "black"][k % 4]
        with mb.at((x, y, 0.505), rz=a):
            mb.poly([(-0.07, 0, 0), (0, -0.035, 0), (0.07, 0, 0), (0, 0.035, 0)], col)
            mb.poly([(-0.07, 0, 0), (-0.12, 0.035, 0), (-0.12, -0.035, 0)], col)
    # little stools
    for x in (-0.9, 0.9):
        mb.box(x - 0.18, -HD - 0.6, 0, x + 0.18, -HD - 0.3, 0.3, {"side": "red", "top": "red"}, skip="b")
    # bags of goldfish hanging on a rod at the back
    mb.tube((-1.5, HD - 0.3, 1.95), (1.5, HD - 0.3, 1.95), 0.02, 4, "wood_light")
    for k in range(7):
        x = -1.2 + k * 0.4
        mb.tube((x, HD - 0.3, 1.95), (x, HD - 0.3, 1.78), 0.008, 3, "white")
        mb.ico((x, HD - 0.3, 1.66), 0.12, "cyan_light", s=(1, 1, 1.1))
        mb.octa((x + 0.02, HD - 0.42, 1.64), 0.035, "fish_orange")
    # sign icon: goldfish + bubbles
    icon_disc(mb, 0.08, 2.96, 0.3, 0.17, "e_orange", n=14)
    icon_poly(mb, [(-0.2, 2.96), (-0.45, 3.13), (-0.38, 2.96), (-0.45, 2.79)], "e_orange")
    icon_disc(mb, 0.22, 3.0, 0.04, 0.04, "e_black", n=8, layer=1)
    icon_poly(mb, [(0.02, 3.1), (0.12, 3.2), (0.18, 3.1)], "e_red", layer=1)
    for (x, z, r) in ((0.55, 3.08, 0.05), (0.68, 3.18, 0.035), (-0.75, 2.86, 0.045), (0.8, 2.84, 0.06)):
        icon_disc(mb, x, z, r, r, "e_blue", n=8)


def stall_shateki(mb):
    stall_frame(mb, "yellow", "red", "sign_yellow", "neon_cyan", "red_dark", "red")
    # cork guns on the counter
    for x in (-0.9, 0.0, 0.9):
        with mb.at((x, -HD + 0.3, 0.95), rz=0.25):
            mb.box(-0.03, -0.35, 0, 0.03, 0.05, 0.05, "black")
            mb.box(-0.045, 0.05, -0.01, 0.045, 0.35, 0.07, "wood")
    # stepped prize shelf
    steps = [(HD - 0.95, 0.95), (HD - 0.7, 1.3), (HD - 0.45, 1.65)]
    for i, (y0, h) in enumerate(steps):
        mb.box(-1.5, y0, 0, 1.5, y0 + 0.25, h, {"side": "red", "top": "red_dark", "front": "red"}, skip="b")
        rng = rng_for("shateki", i)
        for k in range(6):
            x = -1.3 + k * 0.52
            kind = (k + i) % 3
            col = ["blue_pop", "yellow", "pink", "green_pop", "purple_pop", "box_teal", "orange"][(k * 3 + i) % 7]
            if kind == 0:
                sx, sz = rng.uniform(0.14, 0.22), rng.uniform(0.15, 0.3)
                mb.box(x - sx / 2, y0 + 0.05, h, x + sx / 2, y0 + 0.17, h + sz, {"side": col, "front": "white" if k % 2 else col}, skip="b")
            elif kind == 1:
                with mb.at((x, y0 + 0.12, h)):
                    mb.cyl(0.05, 0, 0.16, 6, "can_silver" if k % 2 else col)
            else:
                mb.ico((x, y0 + 0.12, h + 0.1), 0.1, "plush_brown" if k % 2 else col)
                mb.ico((x, y0 + 0.1, h + 0.24), 0.075, "plush_brown" if k % 2 else col)
    # sign icon: target
    for i, (r, col) in enumerate(((0.27, "e_red"), (0.2, "e_white"), (0.13, "e_red"), (0.06, "e_white"))):
        icon_disc(mb, 0, 2.95, r, r, col, n=16, layer=i)
    for x in (-0.75, 0.75):
        pts = []
        for k in range(10):
            a = math.pi / 2 + TAU * k / 10
            rr = 0.16 if k % 2 == 0 else 0.07
            pts.append((x + rr * math.cos(a), 2.95 + rr * math.sin(a)))
        icon_poly(mb, pts, "e_red")


def stall_kakigori(mb):
    stall_frame(mb, "cyan", "white", "sign_white", "neon_pink", "blue_pop", "cyan")
    # shaved-ice machine
    mb.box(-1.4, -HD + 0.1, 0.93, -0.95, -HD + 0.5, 1.05, "blue_light")
    mb.box(-1.22, -HD + 0.25, 1.05, -1.12, -HD + 0.35, 1.55, "blue_light")
    mb.box(-1.4, -HD + 0.1, 1.45, -0.95, -HD + 0.5, 1.6, "blue_light")
    with mb.at((-0.9, -HD + 0.3, 1.52), ry=math.pi / 2):
        mb.cyl(0.13, 0, 0.04, 8, "red", cap_bot=True)
    mb.box(-1.25, -HD + 0.2, 1.05, -1.1, -HD + 0.4, 1.15, "ice")
    # cups of shaved ice
    syrups = ["syrup_red", "syrup_blue", "syrup_green", "syrup_red", "yellow", "syrup_blue"]
    for k, syr in enumerate(syrups):
        x = -0.6 + k * 0.32
        with mb.at((x, -HD + 0.3, 0.93)):
            mb.lathe([(0.055, 0.0), (0.08, 0.11), (0.075, 0.14), (0.04, 0.19), (0.0, 0.21)], 7, ["white", "ice", syr, syr], cap_bot=False)
    # syrup bottles at the back
    for k, syr in enumerate(["syrup_red", "syrup_blue", "syrup_green", "yellow", "pink"]):
        with mb.at((-1.0 + k * 0.5, HD - 0.4, 0.82)):
            mb.cyl(0.06, 0, 0.28, 6, syr, r_top=0.05)
            mb.cyl(0.025, 0.28, 0.36, 5, "white")
    # ice flag hanging from the eave (white, red top, blue waves)
    with mb.at((HW - 0.35, Y_EAVE + 0.15, 0)):
        mb.box(-0.32, -0.01, 1.55, 0.32, 0.01, 2.22, "white")
        mb.box(-0.32, -0.02, 2.12, 0.32, 0.02, 2.22, "red")
        wave = [(-0.32, 1.55), (0.32, 1.55), (0.32, 1.68), (0.16, 1.76), (0.0, 1.68), (-0.16, 1.76), (-0.32, 1.68)]
        mb.extrude_xz(wave, -0.025, -0.015, "blue_pop", back=False)
        with mb.at((0, 0, 0), rz=math.pi):
            mb.extrude_xz(wave, -0.025, -0.015, "blue_pop", back=False)
        mb.box(-0.36, -0.015, 2.22, 0.36, 0.015, 2.25, "wood_light")
    # sign icon: shaved ice cup
    icon_poly(mb, [(-0.17, 2.7), (0.17, 2.7), (0.25, 2.92), (-0.25, 2.92)], "e_blue")
    pts = [(0.27 * math.cos(math.pi * k / 8), 2.92 + 0.27 * math.sin(math.pi * k / 8)) for k in range(9)]
    icon_poly(mb, pts, "e_red")
    icon_poly(mb, [(0.05, 3.1), (0.42, 3.24), (0.44, 3.2), (0.07, 3.06)], "e_gold", layer=1)
    for x, col in ((-0.75, "e_blue"), (0.75, "e_green")):
        pts = []
        for k in range(12):
            a = TAU * k / 12
            rr = 0.15 if k % 2 == 0 else 0.1
            pts.append((x + rr * math.cos(a), 2.95 + rr * math.sin(a)))
        icon_poly(mb, pts, col)


def stall_ringoame(mb):
    stall_frame(mb, "pink", "white", "sign_pink", "neon_cyan", "pink", "pink")
    # styrofoam blocks with candy apples on sticks
    for bx in (-0.75, 0.55):
        mb.box(bx - 0.5, -HD + 0.08, 0.93, bx + 0.5, -HD + 0.52, 1.05, "white")
        for row in range(2):
            for col in range(4):
                x = bx - 0.36 + col * 0.24
                y = -HD + 0.18 + row * 0.22
                mb.tube((x, y, 1.05), (x, y, 1.2), 0.009, 3, "wood_pale")
                small = (bx > 0 and row == 1)
                r = 0.05 if small else 0.075
                with mb.at((x, y, 1.2 + r * 0.9)):
                    mb.lathe([(0.0, -r), (r, -r * 0.1), (r * 0.6, r * 0.75), (0.0, r * 0.6)], 6,
                             "red" if small else "apple_red")
    # back display: apples in a crate
    mb.box(-1.0, HD - 0.55, 0.82, 1.0, HD - 0.2, 1.0, "wood", skip="b")
    for k in range(7):
        mb.octa((-0.75 + k * 0.25, HD - 0.37, 1.06), 0.1, "apple_red")
    # sign icon: candy apple
    icon_poly(mb, [(-0.025, 2.62), (0.025, 2.62), (0.025, 2.86), (-0.025, 2.86)], "e_brown")
    icon_disc(mb, 0, 2.97, 0.22, 0.2, "e_red", n=14, layer=1)
    icon_poly(mb, [(0.02, 3.15), (0.2, 3.26), (0.12, 3.15)], "e_green", layer=2)
    icon_disc(mb, -0.08, 3.04, 0.05, 0.03, "e_white", n=8, layer=2)
    for x in (-0.75, 0.75):
        heart = []
        for k in range(16):
            t = TAU * k / 16
            hx = 16 * math.sin(t) ** 3
            hz = 13 * math.cos(t) - 5 * math.cos(2 * t) - 2 * math.cos(3 * t) - math.cos(4 * t)
            heart.append((x + hx * 0.009, 2.95 + hz * 0.009))
        icon_poly(mb, heart, "e_red" if x < 0 else "e_purple")


def stall_omen(mb):
    stall_frame(mb, "purple_pop", "white", "navy", "neon_cyan", "purple_pop", "purple_pop")
    # masks on the back wall and a pegboard
    mb.box(-1.45, HD - 0.16, 0.95, 1.45, HD - 0.12, 2.35, "wood_dark", skip="bk")
    faces = [("mask_white", "red"), ("pink", "black"), ("yellow", "black"), ("cyan", "black"), ("mask_white", "black"),
             ("orange", "black"), ("green_pop", "black"), ("mask_white", "red"), ("blue_pop", "white"), ("pink_light", "red"),
             ("yellow", "red"), ("mask_white", "purple_pop")]
    k = 0
    for row in range(3):
        for col in range(4):
            fc, ec = faces[k % len(faces)]
            k += 1
            x = -1.08 + col * 0.72
            z = 1.18 + row * 0.42
            y0 = HD - 0.2
            mb.disc_xz(x, z, 0.16, 0.18, 8, y0, 0.04, fc)
            for ex in (-0.06, 0.06):
                mb.poly([(x + ex - 0.035, y0 - 0.005, z + 0.02), (x + ex + 0.035, y0 - 0.005, z + 0.02),
                         (x + ex + 0.02, y0 - 0.005, z + 0.05), (x + ex - 0.02, y0 - 0.005, z + 0.05)], ec)
            if fc == "mask_white":  # fox ears
                for ex in (-1, 1):
                    mb.extrude_xz([(x + ex * 0.06, z + 0.13), (x + ex * 0.15, z + 0.13), (x + ex * 0.13, z + 0.26)], y0, y0 + 0.04, fc, back=False)
    # pinwheels on the counter
    for x in (-1.2, -0.6, 0.6, 1.2):
        mb.box(x - 0.008, -HD + 0.3, 0.93, x + 0.008, -HD + 0.316, 1.45, "wood_pale", skip="b")
        with mb.at((x, -HD + 0.28, 1.45)):
            for b in range(4):
                a = TAU * b / 4
                c = ["pink", "yellow", "cyan", "green_pop"][(b + int(x * 10)) % 4]
                pts = [(0, 0), (0.12 * math.cos(a), 0.12 * math.sin(a)), (0.12 * math.cos(a + 0.9), 0.12 * math.sin(a + 0.9))]
                mb.extrude_xz(pts, -0.01, 0.0, c)
    # sign icon: fox mask
    icon_poly(mb, [(-0.26, 3.12), (0.26, 3.12), (0.0, 2.68)], "e_white")
    for ex in (-1, 1):
        icon_poly(mb, [(ex * 0.08, 3.12), (ex * 0.26, 3.12), (ex * 0.22, 3.28)], "e_white")
        icon_poly(mb, [(ex * 0.05, 3.0), (ex * 0.16, 3.04), (ex * 0.15, 3.0)], "e_red", layer=1)
    icon_disc(mb, 0, 2.74, 0.035, 0.03, "e_black", n=6, layer=1)
    for x, col in ((-0.75, "e_orange"), (0.75, "e_purple")):
        icon_disc(mb, x, 2.95, 0.15, 0.17, col, n=10)
        for ex in (-0.05, 0.05):
            icon_disc(mb, x + ex, 2.98, 0.025, 0.02, "e_black", n=6, layer=1)


STALLS = {
    "Takoyaki": stall_takoyaki,
    "Kingyo": stall_kingyo,
    "Shateki": stall_shateki,
    "Kakigori": stall_kakigori,
    "RingoAme": stall_ringoame,
    "Omen": stall_omen,
}

# ============================================================================================
# Yagura (festival tower)  6 x 6 m footprint (+ stairs to -Y), ~7.3 m tall
# ============================================================================================
YAGURA_DECK = 2.6
YAGURA_ROOF = 5.4


def yagura(mb):
    L = 2.6  # leg offset
    for x in (-L, L):
        for y in (-L, L):
            mb.box(x - 0.16, y - 0.16, 0, x + 0.16, y + 0.16, YAGURA_ROOF, "wood", skip="b")
    # cross braces on the upper level
    for side in range(4):
        with mb.at((0, 0, 0), rz=side * math.pi / 2):
            mb.box(-L, -L - 0.1, YAGURA_ROOF - 0.35, L, -L + 0.1, YAGURA_ROOF - 0.15, "wood_dark")
    # red & white curtain around the base
    n = 14
    for side in range(4):
        with mb.at((0, 0, 0), rz=side * math.pi / 2):
            for i in range(n):
                xa = -L + 2 * L * i / n
                xb = -L + 2 * L * (i + 1) / n
                col = "red" if i % 2 == 0 else "white"
                mb.box(xa, -L - 0.2, 0.15, xb, -L - 0.17, YAGURA_DECK - 0.12, col, skip="bk")
            mb.box(-L - 0.18, -L - 0.25, YAGURA_DECK - 0.2, L + 0.18, -L - 0.15, YAGURA_DECK - 0.05, "vermilion_dark", skip="k")
    # deck
    mb.box(-L - 0.45, -L - 0.45, YAGURA_DECK - 0.05, L + 0.45, L + 0.45, YAGURA_DECK + 0.15, {"side": "vermilion_dark", "top": "wood_light"})
    # railing
    z0 = YAGURA_DECK + 0.15
    for side in range(4):
        with mb.at((0, 0, 0), rz=side * math.pi / 2):
            y = -L - 0.35
            for x in (-L - 0.35, -L / 2, 0, L / 2):
                mb.box(x - 0.05, y - 0.05, z0, x + 0.05, y + 0.05, z0 + 0.95, "vermilion", skip="b")
            if side != 0:
                mb.box(-L - 0.4, y - 0.06, z0 + 0.88, L + 0.4, y + 0.06, z0 + 1.0, "vermilion")
                mb.box(-L - 0.35, y - 0.04, z0 + 0.45, L + 0.35, y + 0.04, z0 + 0.52, "vermilion")
            else:  # front rail with an opening for the stairs
                for xa, xb in ((-L - 0.4, -0.75), (0.75, L + 0.4)):
                    mb.box(xa, y - 0.06, z0 + 0.88, xb, y + 0.06, z0 + 1.0, "vermilion")
                    mb.box(xa, y - 0.04, z0 + 0.45, xb, y + 0.04, z0 + 0.52, "vermilion")
    # stairs to the front
    y_top, y_bot = -L - 0.45, -L - 2.6
    steps = 9
    for sx in (-0.7, 0.7):
        mb.hexa([(sx - 0.05, y_bot, 0), (sx + 0.05, y_bot, 0), (sx + 0.05, y_top, YAGURA_DECK - 0.2), (sx - 0.05, y_top, YAGURA_DECK - 0.2)],
                [(sx - 0.05, y_bot, 0.25), (sx + 0.05, y_bot, 0.25), (sx + 0.05, y_top, YAGURA_DECK + 0.1), (sx - 0.05, y_top, YAGURA_DECK + 0.1)],
                "wood_dark")
    for k in range(steps):
        t = (k + 0.5) / steps
        y = y_bot + (y_top - y_bot) * t
        z = YAGURA_DECK * t
        mb.box(-0.65, y - 0.13, z - 0.04, 0.65, y + 0.13, z + 0.03, "wood_light")
    # taiko drum on the deck
    with mb.at((0, 0.4, z0)):
        for x in (-0.5, 0.5):
            mb.box(x - 0.06, -0.3, 0, x + 0.06, 0.3, 0.75, "wood_dark", skip="b")
        mb.box(-0.56, -0.35, 0.65, 0.56, 0.35, 0.72, "wood_dark")
        with mb.at((0, 0, 1.15), rx=math.pi / 2):
            prof = [(0.4, -0.38), (0.48, -0.15), (0.5, 0.0), (0.48, 0.15), (0.4, 0.38)]
            mb.lathe(prof, 12, ["red_dark", "red_dark", "red_dark", "red_dark"], cap_bot=False, cap_top=False)
            mb.lathe([(0.4, -0.4), (0.4, -0.38)], 12, "black", cap_bot=True, cap_top=False)
            mb.lathe([(0.4, 0.38), (0.4, 0.4)], 12, "black", cap_bot=False, cap_top=True)
            mb.lathe([(0.0, -0.405), (0.37, -0.405)], 12, "cream", cap_bot=False, cap_top=False)
            mb.lathe([(0.37, 0.405), (0.0, 0.405)], 12, "cream", cap_bot=False, cap_top=False)
    # hip roof
    R = L + 0.9
    top = YAGURA_ROOF + 1.5
    mb.box(-R, -R, YAGURA_ROOF - 0.05, R, R, YAGURA_ROOF + 0.15, {"side": "vermilion", "top": "roof_tile"})
    corners = [(-R, -R), (R, -R), (R, R), (-R, R)]
    for i in range(4):
        a = corners[i]
        b = corners[(i + 1) % 4]
        col = "roof_tile" if i % 2 == 0 else "roof_tile_light"
        mb.poly([(a[0], a[1], YAGURA_ROOF + 0.15), (b[0], b[1], YAGURA_ROOF + 0.15), (0, 0, top)], col)
    with mb.at((0, 0, top - 0.1)):
        mb.cyl(0.06, 0, 0.6, 6, "gold")
        mb.ico((0, 0, 0.7), 0.14, "gold")
    # lanterns hanging around the upper level
    for side in range(4):
        with mb.at((0, 0, 0), rz=side * math.pi / 2):
            for k in range(5):
                x = -L + 0.2 + (2 * L - 0.4) * k / 4
                with mb.at((x, -R + 0.25, YAGURA_ROOF - 0.08)):
                    lantern(mb, ["lantern_red", "lantern_warm", "lantern_red", "lantern_warm", "lantern_red"][k], s=1.1)
    # front plaque under the deck rail
    with mb.at((0, -L - 0.42, z0 + 1.35)):
        mb.box(-0.9, -0.03, -0.25, 0.9, 0.03, 0.25, {"side": "wood_dark", "front": "sign_white"})
        mb.box(-0.95, -0.06, 0.2, 0.95, -0.03, 0.27, "neon_pink", skip="k")
        mb.box(-0.95, -0.06, -0.27, 0.95, -0.03, -0.2, "neon_pink", skip="k")
        for k, c in enumerate(["e_red", "e_orange", "e_red", "e_orange", "e_red"]):
            mb.disc_xz(-0.6 + k * 0.3, 0.0, 0.09, 0.12, 8, -0.06, 0.03, c)
        for x in (-0.95, 0.95):
            mb.box(x - 0.04, -0.04, -0.4, x + 0.04, 0.04, -0.27, "wood_dark")


# ============================================================================================
# Gates
# ============================================================================================
def torii(mb):
    X = 3.1
    for x in (-X, X):
        with mb.at((x, 0, 0)):
            mb.cyl(0.23, 0, 5.1, 10, "vermilion", cap_top=False, r_top=0.2)
            mb.cyl(0.27, 0, 0.55, 10, "black")
            mb.cyl(0.25, 0.55, 0.62, 10, "charcoal")
    # nuki
    mb.box(-X - 0.75, -0.13, 4.1, X + 0.75, 0.13, 4.42, "vermilion")
    # gakuzuka and plaque
    mb.box(-0.12, -0.12, 4.42, 0.12, 0.12, 4.95, "vermilion")
    mb.box(-0.42, -0.17, 4.38, 0.42, -0.12, 4.95, {"side": "black", "front": "black"})
    mb.box(-0.34, -0.2, 4.46, 0.34, -0.17, 4.87, "gold", skip="k")
    # shimaki
    mb.box(-X - 0.9, -0.2, 4.95, X + 0.9, 0.2, 5.25, "vermilion")
    # kasagi with upswept ends
    prof = [(-X - 1.45, 5.62), (-X - 1.05, 5.27), (-X, 5.24), (0, 5.23), (X, 5.24), (X + 1.05, 5.27), (X + 1.45, 5.62),
            (X + 1.0, 5.55), (X, 5.52), (0, 5.51), (-X, 5.52), (-X - 1.0, 5.55)]
    mb.extrude_xz(prof, -0.27, 0.27, "black")
    # rope with paper streamers (shide) along the nuki
    pts = sag_points((-X + 0.25, -0.2, 4.05), (X - 0.25, -0.2, 4.05), 0.35, 8)
    for p, q in zip(pts, pts[1:]):
        mb.tube(p, q, 0.06, 4, "rope")
    for k in (2, 4, 6):
        p = pts[k]
        mb.extrude_xz([(p.x - 0.07, p.z - 0.05), (p.x + 0.07, p.z - 0.05), (p.x + 0.02, p.z - 0.45), (p.x - 0.08, p.z - 0.4)],
                      p.y - 0.06, p.y - 0.05, "white")


def entrance_torii(mb):
    torii(mb)
    for x in (-4.4, 4.4):
        with mb.at((x, -0.6, 0)):
            lantern_stand(mb)


def entrance_arch(mb):
    X = 2.85
    for x in (-X, X):
        mb.box(x - 0.15, -0.15, 0, x + 0.15, 0.15, 4.65, "vermilion", skip="b")
        mb.box(x - 0.2, -0.2, 0, x + 0.2, 0.2, 0.45, "black", skip="b")
    mb.box(-X - 0.45, -0.18, 4.4, X + 0.45, 0.18, 4.65, "vermilion_dark")
    # little roof
    mb.slab([(-X - 0.7, -0.55, 4.75), (X + 0.7, -0.55, 4.75), (X + 0.7, 0.0, 5.05), (-X - 0.7, 0.0, 5.05)], 0.1, "roof_tile")
    mb.slab([(-X - 0.7, 0.0, 5.05), (X + 0.7, 0.0, 5.05), (X + 0.7, 0.55, 4.75), (-X - 0.7, 0.55, 4.75)], 0.1, "roof_tile_light")
    mb.box(-X - 0.45, -0.12, 4.65, X + 0.45, 0.12, 4.75, "wood_dark", skip="b")
    # sign panel
    z0, z1 = 3.5, 4.4
    mb.box(-2.35, -0.08, z0, 2.35, 0.08, z1, {"side": "navy", "front": "navy", "back": "navy"})
    for side_y, rz in ((-0.08, 0.0), (0.08, math.pi)):
        with mb.at((0, 0, 0), rz=rz):
            y0 = -0.08 - 0.03
            mb.box(-2.4, y0, z1 - 0.06, 2.4, -0.08, z1, "neon_pink", skip="k")
            mb.box(-2.4, y0, z0, 2.4, -0.08, z0 + 0.06, "neon_pink", skip="k")
            mb.box(-2.4, y0, z0 + 0.06, -2.34, -0.08, z1 - 0.06, "neon_pink", skip="k")
            mb.box(2.34, y0, z0 + 0.06, 2.4, -0.08, z1 - 0.06, "neon_pink", skip="k")
            mb.ring_xz(0, (z0 + z1) / 2, 0.22, 0.32, 14, y0, 0.03, "neon_cyan")
            mb.disc_xz(0, (z0 + z1) / 2, 0.12, 0.12, 10, y0, 0.03, "neon_yellow")
            for k, x in enumerate((-1.75, -1.15, 1.15, 1.75)):
                col = ["lantern_red", "lantern_orange", "lantern_orange", "lantern_red"][k]
                mb.disc_xz(x, (z0 + z1) / 2, 0.16, 0.24, 10, y0, 0.03, col)
                mb.box(x - 0.1, y0 - 0.005, (z0 + z1) / 2 + 0.2, x + 0.1, -0.08, (z0 + z1) / 2 + 0.26, "e_black", skip="k")
            for x in (-0.65, 0.65):
                mb.disc_xz(x, (z0 + z1) / 2, 0.06, 0.06, 6, y0, 0.03, "neon_cyan")
    # bulbs along the beam
    for k in range(11):
        x = -X + 2 * X * k / 10
        mb.octa((x, -0.22, 4.4), 0.06, "bulb")
        mb.octa((x, 0.22, 4.4), 0.06, "bulb")
    # lanterns hanging from the sign
    for k, x in enumerate((-1.6, 1.6)):
        with mb.at((x, 0, z0)):
            lantern(mb, "lantern_red", s=1.0)


# ============================================================================================
# Small set dressing
# ============================================================================================
NOBORI_COLS = [("pink", "white"), ("cyan", "white"), ("yellow", "red"), ("red", "white"), ("purple_pop", "white"), ("green_pop", "white")]


def nobori(mb, idx=0):
    main, edge = NOBORI_COLS[idx % len(NOBORI_COLS)]
    mb.box(-0.035, -0.035, 0, 0.035, 0.035, 4.3, "wood_dark", skip="b")
    mb.box(0.035, -0.02, 4.0, 0.75, 0.02, 4.05, "wood_dark")
    mb.box(0.05, -0.012, 1.35, 0.7, 0.012, 4.0, main)
    mb.box(0.05, -0.018, 3.75, 0.7, 0.018, 4.0, edge)
    mb.box(0.05, -0.018, 1.35, 0.7, 0.018, 1.5, edge)
    mb.box(0.62, -0.017, 1.5, 0.7, 0.017, 3.75, edge)
    # a lantern-shaped emblem on both sides
    for rz in (0.0, math.pi):
        with mb.at((0.375, 0, 0), rz=rz):
            mb.disc_xz(0, 2.8, 0.16, 0.22, 10, -0.03, 0.012, "lantern_red" if idx % 2 == 0 else "lantern_orange")


def fence_section(mb, length=2.4):
    """Low wooden fence: one post at local x=0 and rails running to +x (length)."""
    mb.box(-0.07, -0.07, 0, 0.07, 0.07, 1.15, {"side": "wood_dark", "top": "charcoal"}, skip="b")
    mb.box(0, -0.035, 0.42, length, 0.035, 0.52, "wood", skip="")
    mb.box(0, -0.035, 0.88, length, 0.035, 0.98, "wood", skip="")


def fence_prefab(mb):
    for k in range(3):
        with mb.at((-3.6 + k * 2.4, 0, 0)):
            fence_section(mb)
    with mb.at((3.6, 0, 0)):
        mb.box(-0.07, -0.07, 0, 0.07, 0.07, 1.15, {"side": "wood_dark", "top": "charcoal"}, skip="b")


def tree_round(mb, seed=0, scale=1.0):
    rng = rng_for("tree_round", seed)
    s = scale * rng.uniform(0.85, 1.15)
    h = 2.2 * s
    mb.cyl(0.2 * s, 0, h, 6, "bark", r_top=0.14 * s, phase=rng.uniform(0, 1))
    mb.ico((0, 0, h + 1.3 * s), 1.75 * s, lambda f: ["leaf", "leaf_dark", "leaf", "leaf_light"][f[0] % 4], sub=1, s=(1, 1, 0.85), rng=rng, jitter=0.12)
    for k in range(2):
        a = rng.uniform(0, TAU)
        r = 1.0 * s
        mb.ico((math.cos(a) * r, math.sin(a) * r, h + rng.uniform(0.3, 1.0) * s), rng.uniform(0.9, 1.2) * s,
               ["leaf_light", "leaf"][k], sub=0, rng=rng, jitter=0.1)


def tree_cedar(mb, seed=0, scale=1.0):
    rng = rng_for("tree_cedar", seed)
    s = scale * rng.uniform(0.85, 1.2)
    mb.cyl(0.18 * s, 0, 1.4 * s, 5, "bark", r_top=0.12 * s)
    tiers = [(1.0, 1.6, 4.0), (3.0, 1.25, 5.6), (4.8, 0.9, 7.2), (6.4, 0.55, 8.4)]
    for i, (z0, r, z1) in enumerate(tiers):
        mb.cone(r * s, z0 * s, z1 * s, 7, "cedar" if i % 2 == 0 else "cedar_light", phase=rng.uniform(0, 1))


def tree_bush(mb, seed=0):
    rng = rng_for("bush", seed)
    for k in range(2):
        mb.ico((rng.uniform(-0.4, 0.4), rng.uniform(-0.4, 0.4), 0.45), rng.uniform(0.6, 0.85), ["leaf_dark", "leaf"][k], sub=0,
               s=(1, 1, 0.7), rng=rng, jitter=0.1)


# ============================================================================================
# Backdrop (built in arena space)
# ============================================================================================
def house(mb, seed, lit_side=True):
    rng = rng_for("house", seed)
    w = rng.uniform(4, 7.5)
    d = rng.uniform(4, 6)
    h = rng.uniform(3, 6.5) * (2 if rng.random() < 0.15 else 1)
    wall = "house_wall_lit" if lit_side else "house_wall"
    mb.box(-w / 2, -d / 2, -1.0, w / 2, d / 2, h, {"side": "house_wall", "front": wall}, skip="b")
    rh = rng.uniform(1.2, 2.2)
    roof = [(-w / 2 - 0.4, h), (w / 2 + 0.4, h), (0.0, h + rh)] if rng.random() < 0.5 else None
    if roof:
        mb.extrude_xz([(x, z) for x, z in roof], -d / 2 - 0.3, d / 2 + 0.3, {"side": "house_roof_lit", "front": "house_roof", "back": "house_roof"})
    else:
        mb.slab([(-w / 2 - 0.3, -d / 2 - 0.4, h + rh * 0.6), (w / 2 + 0.3, -d / 2 - 0.4, h + rh * 0.6),
                 (w / 2 + 0.3, d / 2 + 0.3, h + 0.1), (-w / 2 - 0.3, d / 2 + 0.3, h + 0.1)], 0.25, {"side": "house_roof", "top": "house_roof_lit"})
    floors = max(1, int(h / 3.0))
    for fl in range(floors):
        n = max(1, int(w / 2.2))
        for i in range(n):
            if rng.random() < 0.65:
                x = -w / 2 + w * (i + 0.5) / n
                z = 1.2 + fl * 3.0
                col = rng.choice(["window_warm", "window_warm", "window_orange", "window_cool"])
                mb.poly([(x - 0.45, -d / 2 - 0.02, z), (x + 0.45, -d / 2 - 0.02, z), (x + 0.45, -d / 2 - 0.02, z + 0.9), (x - 0.45, -d / 2 - 0.02, z + 0.9)], col)


def pagoda(mb):
    tiers = 5
    z = 0.0
    base = 9.0
    mb.box(-base / 2 - 1, -base / 2 - 1, -2, base / 2 + 1, base / 2 + 1, 1.0, "stone_dark", skip="b")
    z = 1.0
    for i in range(tiers):
        w = base * (1 - i * 0.12)
        h = 3.6
        mb.box(-w / 2, -w / 2, z, w / 2, w / 2, z + h * 0.65, {"side": "vermilion_dark"})
        mb.box(-w / 2 + 0.6, -w / 2 - 0.05, z + 0.8, w / 2 - 0.6, -w / 2, z + 1.6, "window_warm", skip="k")
        R = w / 2 + 2.0
        zr = z + h * 0.65
        mb.box(-R, -R, zr, R, R, zr + 0.35, {"side": "roof_tile_light", "top": "roof_tile"})
        for k in range(4):
            a = [(-R, -R), (R, -R), (R, R), (-R, R)]
            p, q = a[k], a[(k + 1) % 4]
            mb.poly([(p[0], p[1], zr + 0.35), (q[0], q[1], zr + 0.35), (q[0] * 0.55, q[1] * 0.55, zr + 1.3), (p[0] * 0.55, p[1] * 0.55, zr + 1.3)],
                    "roof_tile" if k % 2 == 0 else "roof_tile_light")
        mb.extrude_xy([(-R * 0.55, -R * 0.55), (R * 0.55, -R * 0.55), (R * 0.55, R * 0.55), (-R * 0.55, R * 0.55)], zr + 1.3, zr + 1.31, "roof_tile")
        z = zr + 1.3
    mb.cyl(0.25, z, z + 7, 6, "gold")
    for k in range(5):
        with mb.at((0, 0, z + 1.5 + k * 1.0)):
            mb.cyl(0.6 - k * 0.07, 0, 0.18, 8, "gold")


def cooler_cart(mb):
    """Small drinks cart with an ice tub of ramune bottles (1.7 m wide)."""
    mb.box(-0.8, -0.45, 0.25, 0.8, 0.45, 0.85, {"side": "blue_pop", "top": "ice", "front": "cyan"})
    mb.box(-0.82, -0.47, 0.8, 0.82, 0.47, 0.88, "white", skip="t")
    for x in (-0.6, 0.6):
        with mb.at((x, -0.47, 0.22), ry=0.0):
            with mb.at((0, 0, 0), rx=math.pi / 2):
                mb.cyl(0.2, -0.06, 0.0, 8, "charcoal", cap_bot=True)
    mb.box(-0.75, 0.38, 0.0, -0.68, 0.45, 0.25, "charcoal", skip="b")
    mb.box(0.68, 0.38, 0.0, 0.75, 0.45, 0.25, "charcoal", skip="b")
    for k in range(10):
        x = -0.62 + (k % 5) * 0.31
        y = -0.18 + (k // 5) * 0.32
        with mb.at((x, y, 0.85)):
            mb.cyl(0.04, 0, 0.18, 5, "cyan_light" if k % 2 else "blue_light", cap_top=False, r_top=0.03)
            mb.cyl(0.02, 0.18, 0.24, 4, "blue_pop")
    # umbrella
    mb.box(-0.03, 0.3, 0.88, 0.03, 0.36, 2.3, "white", skip="b")
    with mb.at((0, 0.33, 2.25)):
        mb.lathe([(1.0, 0.0), (0.0, 0.35)], 8, lambda i, j: "red" if j % 2 == 0 else "white", cap_bot=False)
        mb.lathe([(0.0, -0.01), (1.0, 0.0)], 8, lambda i, j: "red" if j % 2 == 0 else "white", cap_bot=False, cap_top=False)
    mb.octa((0, -0.1, 2.05), 0.07, "bulb")


def stone_lantern(mb):
    """Toro: stone lantern with a lit fire box (1.6 m, ~60 tris)."""
    mb.box(-0.3, -0.3, 0, 0.3, 0.3, 0.16, "stone_dark", skip="b")
    mb.box(-0.11, -0.11, 0.16, 0.11, 0.11, 0.85, "stone", skip="bt")
    mb.box(-0.26, -0.26, 0.85, 0.26, 0.26, 0.97, "stone", skip="")
    mb.box(-0.17, -0.17, 0.97, 0.17, 0.17, 1.28, "lantern_warm", skip="bt")
    mb.lathe([(0.42, 1.28), (0.0, 1.58)], 4, ["stone_light"], phase=math.pi / 4)

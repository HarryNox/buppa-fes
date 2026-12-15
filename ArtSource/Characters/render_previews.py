"""プレビュー画像を描く（夜祭りの舞台・EEVEE・ブルーム）。

実行（プロジェクト直下で）:
  /Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup \
      -P ArtSource/Characters/render_previews.py -- [--only enemy_zako,weapon_laser] [--fast]

出力: docs/art-preview/enemy_*.png, weapon_*.png
"""
import math
import os
import sys

sys.dont_write_bytecode = True   # __pycache__ を残さない
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import bpy  # noqa: E402
import numpy as np  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

import common  # noqa: E402
import enemies  # noqa: E402
import palette  # noqa: E402
import weapons  # noqa: E402
from meshkit import G, Geo, Rig, T  # noqa: E402

FAST = False
VIEW = "Standard"
LIGHT = 1.0      # 照明全体の倍率
SMOKE = 0        # --smoke: 解像度 8% で全ジョブを通すだけ（コードの確認用）
GLOW = 7.0       # プレビュー時の発光の強さ（Unity 側は HDR の Emission で調整）

C = Matrix(((-1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))


def game_to_bl_matrix(m_game):
    return C @ m_game @ C.inverted()


def gdir(x, y, z):
    return G(x, y, z)


# ---------------------------------------------------------------- 舞台

def setup_render(w, h, samples=64):
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.resolution_x = w
    sc.render.resolution_y = h
    sc.render.resolution_percentage = SMOKE or (50 if FAST else 100)
    sc.eevee.taa_render_samples = (1 if SMOKE <= 10 else max(4, samples // 4)) if SMOKE else (16 if FAST else samples)
    try:
        sc.eevee.use_shadows = True
        sc.eevee.use_raytracing = True
        sc.eevee.ray_tracing_options.resolution_scale = "2"
        sc.eevee.use_fast_gi = True
    except Exception:
        pass
    sc.render.film_transparent = False
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_mode = "RGB"
    sc.view_settings.view_transform = VIEW
    if VIEW == "AgX":
        sc.view_settings.look = "AgX - Punchy"
    sc.view_settings.exposure = 0.0
    # 世界：深い藍
    world = bpy.data.worlds.new("Night")
    sc.world = world
    nt = world.node_tree
    bg = next(n for n in nt.nodes if n.type == "BACKGROUND")
    bg.inputs["Color"].default_value = (0.010, 0.008, 0.028, 1)
    bg.inputs["Strength"].default_value = 1.0
    _bloom(sc)
    return sc


def _bloom(sc):
    try:
        tree = bpy.data.node_groups.new("Bloom", "CompositorNodeTree")
        sc.compositing_node_group = tree
        rl = tree.nodes.new("CompositorNodeRLayers")
        gl = tree.nodes.new("CompositorNodeGlare")
        gl.inputs["Type"].default_value = "Bloom"
        gl.inputs["Quality"].default_value = "High"
        gl.inputs["Threshold"].default_value = 1.2
        gl.inputs["Strength"].default_value = 0.55
        gl.inputs["Size"].default_value = 0.6
        out = tree.nodes.new("NodeGroupOutput")
        tree.interface.new_socket("Image", in_out="OUTPUT", socket_type="NodeSocketColor")
        tree.links.new(rl.outputs["Image"], gl.inputs["Image"])
        tree.links.new(gl.outputs["Image"], out.inputs[0])
        sc.render.use_compositing = True
    except Exception as e:  # ブルームが無くても描画は続ける
        print("[preview] bloom unavailable:", e)


def ground(radius=80.0, color=(0.03, 0.02, 0.04)):
    mesh = bpy.data.meshes.new("Ground")
    n = 48
    verts = [(0, 0, 0)] + [(math.cos(2 * math.pi * i / n) * radius, math.sin(2 * math.pi * i / n) * radius, 0)
                           for i in range(n)]
    faces = [(0, i + 1, (i + 1) % n + 1) for i in range(n)]
    mesh.from_pydata(verts, [], faces)
    mat = bpy.data.materials.new("M_Ground")
    bsdf = next(nd for nd in mat.node_tree.nodes if nd.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*color, 1)
    bsdf.inputs["Roughness"].default_value = 0.72
    bsdf.inputs["Specular IOR Level"].default_value = 0.12
    mesh.materials.append(mat)
    obj = bpy.data.objects.new("Ground", mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def festival_backdrop(rig, s=1.0, z0=-5.0, cx=0.0, width=9.0, rows=2):
    """背景の提灯の列と電球（被写界深度でぼかす）。"""
    g = Geo()
    cols = ["GLOW_LANTERN", "GLOW_RED", "GLOW_LANTERN", "GLOW_AMBER"]
    for row in range(rows):
        z = (z0 - row * 3.5) * s
        y_top = (2.5 + row * 0.9) * s
        n = 9 + row * 2
        prev = None
        for i in range(n):
            t = i / (n - 1)
            x = cx + (-width + 2 * width * t) * s * (1 + row * 0.35)
            sag = math.sin(t * math.pi * 3) ** 2 * 0.35 * s
            y = y_top - sag
            pt = Vector((x, y, z))
            if prev is not None:
                enemies.beam(g, prev, pt, 0.03 * s, 0.03 * s, "INK")
            enemies._lantern_v(g, (x, y - 0.62 * s, z), 0.55 * s, 0.2 * s, cols[(i + row) % 4], n=8)
            prev = pt
        # 支柱
        for x in (cx - width * s * (1 + row * 0.35), cx + width * s * (1 + row * 0.35)):
            enemies.rod(g, (x, 0, z), (x, y_top + 0.3 * s, z), 0.08 * s, 6, "WOOD_DARK")
    # 色電球（遠景の玉ボケ）
    bulbs = ["GLOW_PINK", "GLOW_CYAN", "GLOW_AMBER", "GLOW_LIME", "GLOW_PURPLE"]
    rng = np.random.default_rng(7)
    for i in range(36):
        x = cx + rng.uniform(-14, 14) * s
        y = rng.uniform(1.2, 5.5) * s
        z = (z0 - rng.uniform(1.0, 12.0)) * s
        g.octa(0.08 * s, bulbs[i % len(bulbs)], T(x, y, z))
    rig.part("Backdrop", g, (0, 0, 0))


def area_light(name, pos_g, target_g, color, power, size):
    ld = bpy.data.lights.new(name, "AREA")
    ld.color = color
    ld.energy = power
    ld.size = size
    ld.shape = "DISK"
    ob = bpy.data.objects.new(name, ld)
    bpy.context.scene.collection.objects.link(ob)
    p = G(pos_g)
    ob.location = p
    ob.rotation_euler = (G(target_g) - p).to_track_quat("-Z", "Y").to_euler()
    return ob


def point_light(name, pos_g, color, power, radius=0.2):
    ld = bpy.data.lights.new(name, "POINT")
    ld.color = color
    ld.energy = power
    ld.shadow_soft_size = radius
    ob = bpy.data.objects.new(name, ld)
    bpy.context.scene.collection.objects.link(ob)
    ob.location = G(pos_g)
    return ob


def light_rig(center, H, key_side=-1.0, power=1.0):
    c = Vector(center)
    k = H * H * power
    area_light("Key", c + Vector((key_side * 1.4 * H, 1.5 * H, 1.8 * H)), c, (1.0, 0.8, 0.6), 75 * k * LIGHT, 1.0 * H)
    area_light("RimPink", c + Vector((1.7 * H, 0.9 * H, -1.5 * H)), c, (1.0, 0.25, 0.6), 190 * k * LIGHT, 0.8 * H)
    area_light("RimCyan", c + Vector((-1.7 * H, 0.8 * H, -1.4 * H)), c, (0.25, 0.85, 1.0), 170 * k * LIGHT, 0.8 * H)
    area_light("Fill", c + Vector((-key_side * 1.6 * H, 0.3 * H, 1.4 * H)), c, (0.45, 0.5, 1.0), 14 * k * LIGHT, 1.5 * H)
    # 足元の提灯の照り返し
    point_light("Warm", c + Vector((0.6 * H, 0.15 * H, 0.9 * H)), (1.0, 0.45, 0.2), 14 * k * LIGHT, 0.3 * H)


def camera(name, pos_g, target_g, lens=50.0, ortho=None, up_g=(0, 1, 0), dof_target=None, fstop=None,
           vfov=None):
    cd = bpy.data.cameras.new(name)
    cd.lens = lens
    cd.clip_start = 0.01
    cd.clip_end = 500
    if vfov is not None:
        cd.sensor_fit = "VERTICAL"
        cd.angle_y = math.radians(vfov)
    if ortho:
        cd.type = "ORTHO"
        cd.ortho_scale = ortho
    ob = bpy.data.objects.new(name, cd)
    bpy.context.scene.collection.objects.link(ob)
    p = G(pos_g)
    f = (G(target_g) - p).normalized()
    up = G(up_g).normalized()
    r = f.cross(up).normalized()
    u = r.cross(f)
    m = Matrix.Identity(4)
    for i in range(3):
        m[i][0], m[i][1], m[i][2] = r[i], u[i], -f[i]
    m.translation = p
    ob.matrix_world = m
    if dof_target is not None:
        cd.dof.use_dof = True
        cd.dof.focus_distance = (G(dof_target) - p).length
        cd.dof.aperture_fstop = fstop or 2.8
    bpy.context.scene.camera = ob
    return ob


def render(path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.context.scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print("[preview] wrote", os.path.relpath(path, common.PROJECT))


def bounds_game(objs):
    bpy.context.view_layer.update()
    lo = Vector((1e9, 1e9, 1e9))
    hi = Vector((-1e9, -1e9, -1e9))
    for o in objs:
        if o.type != "MESH":
            continue
        for v in o.data.vertices:
            w = o.matrix_world @ v.co
            g = Vector((-w.x, w.z, -w.y))
            lo = Vector(map(min, lo, g))
            hi = Vector(map(max, hi, g))
    return lo, hi


def place_root(root, pos_g, yaw_deg=0.0):
    """根（空）をゲーム座標で置き、y 軸まわりに回す。"""
    a = math.radians(yaw_deg)
    m = Matrix(((math.cos(a), 0, math.sin(a), 0), (0, 1, 0, 0), (-math.sin(a), 0, math.cos(a), 0), (0, 0, 0, 1)))
    m = Matrix.Translation(pos_g) @ m
    root.matrix_world = game_to_bl_matrix(m)


def new_scene(tex_dir, w, h, samples=64):
    common.reset_scene()
    setup_render(w, h, samples)
    mat = common.palette_material(tex_dir, emission_strength=GLOW)
    return Rig(bpy.context.scene.collection, mat)


def label(text, pos_g, cam, size=0.06, color=(1, 1, 1)):
    cu = bpy.data.curves.new("L_" + text, "FONT")
    cu.body = text
    cu.size = size
    cu.align_x = "LEFT"
    cu.align_y = "CENTER"
    ob = bpy.data.objects.new("L_" + text, cu)
    mat = bpy.data.materials.new("M_Label")
    bsdf = next(nd for nd in mat.node_tree.nodes if nd.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*color, 1)
    bsdf.inputs["Emission Color"].default_value = (*color, 1)
    bsdf.inputs["Emission Strength"].default_value = 2.0
    cu.materials.append(mat)
    bpy.context.scene.collection.objects.link(ob)
    m = cam.matrix_world.to_3x3().to_4x4()
    m.translation = G(pos_g)
    ob.matrix_world = m
    return ob


class LabelSpots:
    """同じ位置に重なるラベルを、下へずらして並べる。"""

    def __init__(self, step):
        self.step = step
        self.used = []

    def place(self, p):
        p = Vector(p)
        while any((p - q).length < self.step * 0.9 for q in self.used):
            p = p - Vector((0, self.step, 0))
        self.used.append(p)
        return p


def marker(pos_g, r, color):
    g = Geo()
    g.octa(r, color, T(*pos_g))
    return g


def montage(paths, out, bg=(0.06, 0.05, 0.09)):
    imgs = []
    for p in paths:
        im = bpy.data.images.load(p, check_existing=False)
        w, h = im.size
        a = np.array(im.pixels[:], dtype=np.float32).reshape(h, w, 4)
        imgs.append(a)
    H = max(a.shape[0] for a in imgs)
    cols = []
    for a in imgs:
        if a.shape[0] < H:
            pad = np.zeros((H - a.shape[0], a.shape[1], 4), np.float32)
            pad[..., :3] = bg
            pad[..., 3] = 1
            a = np.concatenate([pad, a], axis=0)
        cols.append(a)
    sep = np.zeros((H, 6, 4), np.float32)
    sep[..., :3] = (0.2, 0.15, 0.25)
    sep[..., 3] = 1
    parts = []
    for i, a in enumerate(cols):
        if i:
            parts.append(sep)
        parts.append(a)
    out_a = np.concatenate(parts, axis=1)
    hh, ww = out_a.shape[:2]
    im = bpy.data.images.new("montage", ww, hh, alpha=False)
    im.pixels.foreach_set(out_a.ravel())
    im.filepath_raw = out
    im.file_format = "PNG"
    im.save()
    for p in paths:
        os.remove(p)
    print("[preview] wrote", os.path.relpath(out, common.PROJECT))


# ---------------------------------------------------------------- 敵

ENEMY_CAM = {
    # 名前: (カメラ方向, 画角の余白)
    "Zako": ((0.55, 0.30, 1.0), 1.25),
    "Dash": ((0.95, 0.30, 0.85), 1.25),
    "Deka": ((0.55, 0.28, 1.0), 1.22),
    "Boss": ((0.6, 0.22, 1.0), 1.18),
}


def enemy_beauty(kind):
    rig = new_scene(os.path.join(common.ENEMY_DIR, "Textures"), 1600, 1200)
    root = enemies.BUILDERS[kind](rig)
    objs = list(rig.objects)
    lo, hi = bounds_game(objs)
    H = hi.y
    c = Vector((0, H * 0.48, 0))
    s = max(0.6, H / 1.7)
    ground()
    festival_backdrop(rig, s=s, z0=-4.5)
    light_rig(c, max(H, 1.4))
    d, margin = ENEMY_CAM[kind]
    R = max((hi - lo).length * 0.5, H * 0.55) * margin
    dist = R / math.sin(math.radians(14.5))
    dv = Vector(d).normalized()
    camera("Cam", c + dv * dist, c, lens=50, dof_target=c, fstop=2.0 * s)
    render(os.path.join(common.PREVIEW_DIR, "enemy_%s.png" % kind.lower()))


def enemy_tech(kind):
    """パーツとピボットの確認図（正面・側面の正投影。半透明の本体にピボットの印と名前）。"""
    paths = []
    for view in ("front", "side"):
        rig = new_scene(os.path.join(common.ENEMY_DIR, "Textures"), 900, 1000, samples=16)
        root = enemies.BUILDERS[kind](rig)
        mat = rig.mat
        mat.surface_render_method = "BLENDED"
        bsdf = next(nd for nd in mat.node_tree.nodes if nd.type == "BSDF_PRINCIPLED")
        bsdf.inputs["Alpha"].default_value = 0.35
        objs = list(rig.objects)
        lo, hi = bounds_game(objs)
        H = hi.y
        size = max(hi.y - lo.y, hi.x - lo.x, hi.z - lo.z) * 1.15
        c = Vector(((lo.x + hi.x) / 2, H / 2, (lo.z + hi.z) / 2))
        bpy.context.scene.world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.05, 0.045, 0.08, 1)
        area_light("Key", c + Vector((1, 2, 3)) * H, c, (1, 1, 1), 300 * H * H, H)
        if view == "front":
            cam = camera("Cam", c + Vector((0, 0, 10 * H)), c, ortho=size)
        else:
            cam = camera("Cam", c + Vector((10 * H, 0, 0)), c, ortho=size)
        mg = Geo()
        spots = LabelSpots(size * 0.032)
        for o in objs:
            p = rig.pivots[o]
            mg.octa(size * 0.012, "GLOW_YELLOW" if o.type == "MESH" else "GLOW_CYAN", T(*p))
            label(o.name, spots.place(p + Vector((size * 0.015, size * 0.006, 0))), cam, size=size * 0.026,
                  color=(1, 0.95, 0.5) if o.type == "MESH" else (0.5, 1, 1))
        mrig = Rig(bpy.context.scene.collection, common.palette_material(os.path.join(common.ENEMY_DIR, "Textures"), 8))
        mrig.part("Markers", mg, (0, 0, 0))
        # 前方向の矢印（+Z）
        ag = Geo()
        enemies.rod(ag, (0, 0.02, 0), (0, 0.02, H * 0.45), size * 0.006, 4, "GLOW_PINK")
        ag.cone(size * 0.02, size * 0.05, 6, "GLOW_PINK", T(0, 0.02, H * 0.45) @ Matrix.Rotation(math.radians(90), 4, "X"))
        mrig.part("FwdArrow", ag, (0, 0, 0))
        label("+Z (front)", Vector((size * 0.03, 0.06 * H, H * 0.45)), cam, size=size * 0.026, color=(1, 0.5, 0.8))
        p = os.path.join(common.PREVIEW_DIR, "_tmp_%s_%s.png" % (kind, view))
        render(p)
        paths.append(p)
    montage(paths, os.path.join(common.PREVIEW_DIR, "enemy_%s_parts.png" % kind.lower()))


def enemy_debris():
    """破片セット 4 つを、それぞれ枠に収めて横に並べる。
    プレビューでは片を円く並べ直して見やすくする（FBX 内の配置は体の位置のまま）。"""
    paths = []
    for kind in ("Zako", "Dash", "Deka", "Boss"):
        rig = new_scene(os.path.join(common.ENEMY_DIR, "Textures"), 800, 800)
        enemies.build_debris(rig, kind)
        pieces = [o for o in rig.objects if o.type == "MESH"]
        sizes = []
        for o in pieces:
            vs = [Vector((-v.co.x, v.co.z, -v.co.y)) for v in o.data.vertices]
            lo = Vector([min(v[i] for v in vs) for i in range(3)])
            hi = Vector([max(v[i] for v in vs) for i in range(3)])
            sizes.append((lo, hi))
        big = max((hi - lo).length for lo, hi in sizes)
        ring = big * 0.75
        n = len(pieces)
        for i, (o, (lo, hi)) in enumerate(zip(pieces, sizes)):
            a = 2 * math.pi * i / n + 0.4
            pos = Vector((math.cos(a) * ring, -lo.y + big * 0.08, math.sin(a) * ring))
            o.location = G(pos)
        bpy.context.view_layer.update()
        lo, hi = bounds_game(pieces)
        c = (lo + hi) / 2
        R = max((hi - lo).length * 0.5, 0.1)
        ground()
        g = Geo()
        g.lathe([(ring + big * 0.75, -0.02 * big), (ring + big * 0.75, 0.0)], 24, "DUSK", T(0, 0, 0))
        rig.part("Plate", g, (0, 0, 0))
        festival_backdrop(rig, s=R * 0.9, z0=-3.2)
        light_rig(c, R * 1.4, power=0.7)
        d = Vector((0.35, 0.55, 1.0)).normalized()
        cam = camera("Cam", c + d * R / math.sin(math.radians(15)), c, lens=50, dof_target=c, fstop=2.0 * R)
        label("%s debris (%d)" % (kind, n), c + Vector((R * 0.95, R * 0.62, 0.0)), cam, size=R * 0.13)
        p = os.path.join(common.PREVIEW_DIR, "_tmp_debris_%s.png" % kind)
        render(p)
        paths.append(p)
    montage(paths, os.path.join(common.PREVIEW_DIR, "enemy_debris.png"))


def zako_variant_materials():
    tex = os.path.join(common.ENEMY_DIR, "Textures")
    mats = [common.palette_material(tex, GLOW)]
    for v in palette.VARIANTS:
        mats.append(common.palette_material(tex, GLOW, albedo_name=palette.variant_name(v), name="M_Zako_" + v))
    return mats


def set_material(root, mat):
    for o in common.descendants(root):
        if o.type == "MESH":
            o.data.materials[0] = mat


def enemy_zako_variants():
    """ザコの色違い（パレットの VAR_MAIN / VAR_SUB を差し替えた 4 色）。"""
    rig = new_scene(os.path.join(common.ENEMY_DIR, "Textures"), 1800, 900)
    mats = zako_variant_materials()
    names = ["Default"] + list(palette.VARIANTS)
    for i, m in enumerate(mats):
        root = enemies.build_zako(rig)
        place_root(root, (1.35 - i * 0.9, 0, 0), 8 - i * 5)
        set_material(root, m)
    ground()
    festival_backdrop(rig, s=0.75, z0=-4.0)
    c = Vector((0, 0.62, 0))
    light_rig(c, 1.5, power=0.8)
    cam = camera("Cam", c + Vector((-0.2, 0.55, 5.4)), c, lens=50, dof_target=c, fstop=2.4)
    for i, n in enumerate(names):
        label(n, Vector((1.35 - i * 0.9 + 0.17, 0.06, 0.45)), cam, size=0.09)
    render(os.path.join(common.PREVIEW_DIR, "enemy_zako_variants.png"))


def enemy_lineup():
    rig = new_scene(os.path.join(common.ENEMY_DIR, "Textures"), 2400, 1200)
    placements = [("Zako", (-3.9, 0, 3.0), 18), ("Dash", (-2.1, 0, 3.6), 30), ("Deka", (0.2, 0, 2.6), 10),
                  ("Boss", (5.6, 0, -2.0), -15)]
    for kind, pos, yaw in placements:
        root = enemies.BUILDERS[kind](rig)
        place_root(root, pos, yaw)
    # 目の高さ 1.7 m の目安
    g = Geo()
    enemies.rod(g, (-5.3, 0, 3.4), (-5.3, 1.7, 3.4), 0.02, 6, "SILVER")
    g.torus(0.09, 0.015, 10, 4, "GLOW_CYAN", T(-5.3, 1.7, 3.4))
    rig.part("EyeRef", g, (0, 0, 0))
    ground()
    festival_backdrop(rig, s=2.2, z0=-6.0, width=10)
    light_rig(Vector((1.0, 2.2, 1.0)), 4.5)
    cam = camera("Cam", (-0.6, 4.2, 19.5), (1.3, 3.4, 0.5), lens=30, dof_target=(0, 1.5, 2.5), fstop=5.6)
    label("eye 1.7 m", Vector((-5.2, 1.82, 3.4)), cam, size=0.22, color=(0.6, 1, 1))
    render(os.path.join(common.PREVIEW_DIR, "enemy_lineup.png"))


# ---------------------------------------------------------------- 武器

def weapon_beauty(kind):
    rig = new_scene(os.path.join(common.WEAPON_DIR, "Textures"), 1600, 1000)
    root = weapons.BUILDERS[kind](rig)
    objs = list(rig.objects)
    place_root(root, (0, 1.1, 0), 0)
    bpy.context.view_layer.update()
    lo, hi = bounds_game(objs)
    c = (lo + hi) / 2
    L = (hi - lo).length
    ground()
    festival_backdrop(rig, s=0.7, z0=-3.2, width=7)
    bpy.data.objects["Backdrop"].matrix_world = game_to_bl_matrix(Matrix.Rotation(math.radians(-120), 4, "Y"))
    light_rig(c, 0.9, key_side=-1.0, power=0.45)
    d = Vector((-1.0, 0.42, 0.55)).normalized()
    dist = L * 0.5 * 1.25 / math.sin(math.radians(12.5))
    camera("Cam", c + d * dist, c, lens=60, dof_target=c, fstop=1.4)
    render(os.path.join(common.PREVIEW_DIR, "weapon_%s.png" % kind.lower()))


def weapon_tech(kind):
    paths = []
    for view in ("right", "top"):
        rig = new_scene(os.path.join(common.WEAPON_DIR, "Textures"), 1100, 700, samples=16)
        root = weapons.BUILDERS[kind](rig)
        mat = rig.mat
        mat.surface_render_method = "BLENDED"
        bsdf = next(nd for nd in mat.node_tree.nodes if nd.type == "BSDF_PRINCIPLED")
        bsdf.inputs["Alpha"].default_value = 0.45
        objs = list(rig.objects)
        lo, hi = bounds_game(objs)
        c = (lo + hi) / 2
        size = max(hi.z - lo.z, (hi.y - lo.y) * 1.6, (hi.x - lo.x) * 1.6) * 1.2
        bpy.context.scene.world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.05, 0.045, 0.08, 1)
        area_light("Key", c + Vector((1, 2, 1)), c, (1, 1, 1), 60, 1.0)
        if view == "right":
            cam = camera("Cam", c + Vector((5, 0, 0)), c, ortho=size)
        else:
            cam = camera("Cam", c + Vector((0, 5, 0)), c, ortho=size, up_g=(-1, 0, 0))
        mg = Geo()
        spots = LabelSpots(size * 0.036)
        for o in objs:
            p = rig.pivots[o]
            col = {"Muzzle": "GLOW_PINK", "Eject": "GLOW_LIME"}.get(o.name, "GLOW_YELLOW" if o.type == "MESH" else "GLOW_CYAN")
            mg.octa(size * 0.012, col, T(*p))
            lp = p + Vector((0, size * 0.025, 0)) if view == "right" else p + Vector((size * 0.02, 0, 0))
            if view == "right":
                lp = spots.place(lp)
            label(o.name, lp, cam, size=size * 0.03,
                  color={"Muzzle": (1, 0.45, 0.8), "Eject": (0.7, 1, 0.4)}.get(o.name, (1, 0.95, 0.5)))
        mrig = Rig(bpy.context.scene.collection, common.palette_material(os.path.join(common.WEAPON_DIR, "Textures"), 8))
        mrig.part("Markers", mg, (0, 0, 0))
        p = os.path.join(common.PREVIEW_DIR, "_tmp_%s_%s.png" % (kind, view))
        render(p)
        paths.append(p)
    montage(paths, os.path.join(common.PREVIEW_DIR, "weapon_%s_parts.png" % kind.lower()))


VIEWMODEL = {
    # 目からの相対位置（右, 下, 前）と、内側への向き（度）
    "MachineGun": ((0.21, -0.27, 0.52), -4.0),
    "Shotgun": ((0.21, -0.27, 0.55), -4.0),
    "Rocket": ((0.27, -0.31, 0.56), -3.0),
    "Laser": ((0.21, -0.26, 0.58), -5.0),
    "Hanabi": ((0.21, -0.29, 0.56), -4.0),
}


def weapon_fpv(kind):
    """一人称視点の見え方（目の高さ 1.7 m、垂直画角 60°、前方に敵の群れ）。"""
    rig = new_scene(os.path.join(common.WEAPON_DIR, "Textures"), 1920, 1080)
    eye = Vector((0, 1.7, 0))
    root = weapons.BUILDERS[kind](rig)
    off, yaw = VIEWMODEL[kind]
    place_root(root, eye + Vector(off), yaw)
    # 前方の敵（こちらを向く = 180° 回す）
    erig = Rig(bpy.context.scene.collection, common.palette_material(os.path.join(common.ENEMY_DIR, "Textures"), GLOW))
    vmats = zako_variant_materials()
    rng = np.random.default_rng(3)
    for i in range(9):
        x = rng.uniform(-4.5, 4.5)
        z = rng.uniform(6.0, 13.0)
        zr = enemies.build_zako(erig)
        place_root(zr, (x, 0, z), 180 + rng.uniform(-25, 25))
        set_material(zr, vmats[i % len(vmats)])
    place_root(enemies.build_dash(erig), (2.2, 0, 5.2), 200)
    place_root(enemies.build_deka(erig), (-2.6, 0, 9.5), 170)
    ground()
    festival_backdrop(rig, s=1.6, z0=-14.0, width=10)
    # 背景の提灯列を前方へ回す
    bd = bpy.data.objects["Backdrop"]
    bd.matrix_world = game_to_bl_matrix(Matrix.Rotation(math.radians(180), 4, "Y"))
    c = Vector((0, 1.0, 8.0))
    area_light("Key", (-3, 6, 2), c, (1.0, 0.8, 0.6), 1600, 4)
    area_light("RimPink", (6, 4, 16), c, (1.0, 0.25, 0.6), 2600, 4)
    area_light("RimCyan", (-6, 4, 16), c, (0.25, 0.85, 1.0), 2600, 4)
    area_light("GunKey", eye + Vector((-0.5, 0.6, 0.3)), eye + Vector(off) + Vector((0, 0, 0.2)), (1.0, 0.88, 0.75), 9, 0.6)
    area_light("GunRim", eye + Vector((0.6, 0.2, 1.0)), eye + Vector(off), (1.0, 0.35, 0.7), 6, 0.4)
    camera("Cam", eye, eye + Vector((0, -0.02, 1)), vfov=60, dof_target=eye + Vector((0, 0, 8)), fstop=8.0)
    render(os.path.join(common.PREVIEW_DIR, "weapon_%s_fpv.png" % kind.lower()))


def weapon_lineup():
    rig = new_scene(os.path.join(common.WEAPON_DIR, "Textures"), 2400, 1200)
    kinds = list(weapons.BUILDERS)
    for i, kind in enumerate(kinds):
        root = weapons.BUILDERS[kind](rig)
        place_root(root, (-0.05, 0.28 + (len(kinds) - 1 - i) * 0.36, 0), 90)
    ground()
    festival_backdrop(rig, s=0.8, z0=-4.0, width=8)
    c = Vector((0.0, 1.0, 0))
    light_rig(c, 1.2, key_side=1.0, power=0.5)
    camera("Cam", c + Vector((0.3, 0.4, 4.6)), c, lens=32, dof_target=c, fstop=4.0)
    render(os.path.join(common.PREVIEW_DIR, "weapon_lineup.png"))


JOBS = {}
for _k in enemies.BUILDERS:
    JOBS["enemy_" + _k.lower()] = (lambda k=_k: enemy_beauty(k))
    JOBS["enemy_%s_parts" % _k.lower()] = (lambda k=_k: enemy_tech(k))
JOBS["enemy_zako_variants"] = enemy_zako_variants
JOBS["enemy_debris"] = enemy_debris
JOBS["enemy_lineup"] = enemy_lineup
for _k in weapons.BUILDERS:
    JOBS["weapon_" + _k.lower()] = (lambda k=_k: weapon_beauty(k))
    JOBS["weapon_%s_parts" % _k.lower()] = (lambda k=_k: weapon_tech(k))
    JOBS["weapon_%s_fpv" % _k.lower()] = (lambda k=_k: weapon_fpv(k))
JOBS["weapon_lineup"] = weapon_lineup


def main():
    global FAST, SMOKE, VIEW, GLOW
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    FAST = "--fast" in argv
    SMOKE = 8 if "--smoke" in argv else 0
    if "--view" in argv:
        VIEW = argv[argv.index("--view") + 1]
    GLOW = 7.0 if VIEW == "AgX" else 3.0
    if "--pct" in argv:          # 下書き用：解像度 % を指定（サンプル数は 1/4）
        SMOKE = int(argv[argv.index("--pct") + 1])
    only = None
    if "--only" in argv:
        only = argv[argv.index("--only") + 1].split(",")
    for name, fn in JOBS.items():
        if only and not any(name == o or (o.endswith("*") and name.startswith(o[:-1])) for o in only):
            continue
        fn()


if __name__ == "__main__":
    main()

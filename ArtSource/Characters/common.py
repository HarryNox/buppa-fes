"""シーンの初期化・パレットマテリアル・FBX 書き出しの共通処理（Blender 用）。"""
import os

import bpy

import palette

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", ".."))
ENEMY_DIR = os.path.join(PROJECT, "Assets", "_Project", "Art", "Enemies")
WEAPON_DIR = os.path.join(PROJECT, "Assets", "_Project", "Art", "Weapons")
BLEND_DIR = os.path.join(HERE, "blend")
PREVIEW_DIR = os.path.join(PROJECT, "docs", "art-preview")
MATERIAL_NAME = "M_BuppaPalette"


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    return scene


def palette_material(tex_dir, emission_strength=1.0, albedo_name=None, name=MATERIAL_NAME):
    """パレット 1 枚で塗るマテリアル。Base Color = パレット、Emission = 発光マップ。"""
    albedo = os.path.join(tex_dir, albedo_name or palette.ALBEDO_NAME)
    emis = os.path.join(tex_dir, palette.EMISSION_NAME)
    mat = bpy.data.materials.new(name)
    if hasattr(mat, "use_nodes") and not mat.use_nodes:
        mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Roughness"].default_value = 0.55
    bsdf.inputs["Metallic"].default_value = 0.0
    t_a = nt.nodes.new("ShaderNodeTexImage")
    t_a.image = bpy.data.images.load(albedo, check_existing=True)
    t_a.interpolation = "Closest"
    t_a.location = (-500, 200)
    t_e = nt.nodes.new("ShaderNodeTexImage")
    t_e.image = bpy.data.images.load(emis, check_existing=True)
    t_e.interpolation = "Closest"
    t_e.location = (-500, -150)
    nt.links.new(t_a.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(t_e.outputs["Color"], bsdf.inputs["Emission Color"])
    bsdf.inputs["Emission Strength"].default_value = emission_strength
    mat["bsdf_name"] = bsdf.name
    return mat


def set_emission_strength(mat, value):
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Emission Strength"].default_value = value


def descendants(root):
    out = [root]
    for c in root.children:
        out.extend(descendants(c))
    return out


AXIS_FORWARD = "-Z"
AXIS_UP = "Y"


def _bake_axes_into_hierarchy(root):
    """FBX の軸（Y-up）をデータに焼き込み、根だけを逆回転させる。

    Blender 5.2 の FBX 出力の「Apply Transform」（bake_space_transform）は、2 段目以下の子
    （例：Body の子の Head）の行列を誤った親空間で計算し、90° の回転と位置ずれを残す。
    そこで同じ結果（全ノードの回転 0・スケール 1・+Z が正面）を次の方法で作る：
      - 根以外の全オブジェクトの位置とメッシュ頂点を、FBX の軸へ回しておく
      - 根（足元・グリップの空オブジェクト）に逆回転を付ける → 書き出し時の軸変換と打ち消し合う
    Blender 上の見た目（ワールド座標）は変わらない。
    """
    from bpy_extras.io_utils import axis_conversion
    from mathutils import Matrix

    W = axis_conversion(to_forward=AXIS_FORWARD, to_up=AXIS_UP).to_4x4()
    W3 = W.to_3x3()
    if root.matrix_world.translation.length > 1e-6:
        raise ValueError("export root must be at the origin")
    for o in descendants(root)[1:]:
        if any(abs(a) > 1e-9 for a in o.rotation_euler) or any(abs(c - 1) > 1e-9 for c in o.scale):
            raise ValueError("parts must have no rotation/scale: " + o.name)
        o.matrix_parent_inverse = Matrix.Identity(4)
        o.location = W3 @ o.location
        if o.type == "MESH":
            o.data.transform(W)
            o.data.update()
    root.matrix_world = W.inverted()
    bpy.context.view_layer.update()


def export_fbx(path, root):
    """Unity 向け：スケール 1（FBX_SCALE_ALL = 1 unit 1 m）、Forward -Z / Up Y、
    メッシュと空オブジェクトのみ（ライト・カメラは含めない）。
    「Apply Transform」と同じ結果（全ノードの回転 0、+Z 正面）を _bake_axes_into_hierarchy で作る。
    呼ぶとシーン内のデータを書き換えるので、.blend の保存は先に済ませること。"""
    objs = descendants(root)
    _bake_axes_into_hierarchy(root)
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = root
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=True,
        object_types={"EMPTY", "MESH"},
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=False,
        axis_forward=AXIS_FORWARD,
        axis_up=AXIS_UP,
        mesh_smooth_type="FACE",
        use_mesh_modifiers=True,
        use_triangles=True,
        use_tspace=False,
        use_custom_props=False,
        colors_type="NONE",
        add_leaf_bones=False,
        bake_anim=False,
        path_mode="RELATIVE",
        embed_textures=False,
        use_metadata=True,
    )
    for o in objs:
        o.select_set(False)
    return path


def save_blend(path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.context.preferences.filepaths.save_version = 0   # .blend1 の控えを作らない
    bpy.ops.wm.save_as_mainfile(filepath=path, check_existing=False, compress=True, relative_remap=True)

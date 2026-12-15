"""Preview renders of the arena (Eevee). Lights here are for the preview only; they are not exported.

Run:
    Blender -b --factory-startup -P ArtSource/Arena/render_previews.py -- [--blend PATH] [--out DIR] [--only a,b] [--pct 100]
"""
import json
import math
import os
import sys

import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, HERE)
from arena_lib import polar  # noqa: E402


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    out = {"blend": os.path.join(HERE, "arena.blend"), "out": os.path.join(REPO, "docs", "art-preview"), "only": None, "pct": 100,
           "samples": 64}
    i = 0
    while i < len(argv):
        k = argv[i].lstrip("-")
        v = argv[i + 1]
        out[k] = int(v) if k in ("pct", "samples") else (v.split(",") if k == "only" else os.path.abspath(v))
        i += 2
    return out


VIEW = os.environ.get("ARENA_PREVIEW_VIEW", "Standard")
LIGHT_COLS = {"warm": (1.0, 0.72, 0.42), "sign": (1.0, 0.85, 0.7), "lantern": (1.0, 0.45, 0.25)}


def eevee_engine():
    items = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    for cand in ("BLENDER_EEVEE", "BLENDER_EEVEE_NEXT"):
        if cand in items:
            return cand
    return items[0]


def setup_render(scene, pct, samples):
    scene.render.engine = eevee_engine()
    scene.render.resolution_x = 1600
    scene.render.resolution_y = 900
    scene.render.resolution_percentage = pct
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.film_transparent = False
    for attr in dir(scene.render):
        if attr.startswith("use_stamp"):
            try:
                setattr(scene.render, attr, False)
            except (AttributeError, TypeError):
                pass
    ee = scene.eevee
    for name, val in (("taa_render_samples", samples), ("use_gtao", True), ("use_shadows", True), ("use_raytracing", False)):
        if hasattr(ee, name):
            setattr(ee, name, val)
    vs = scene.view_settings
    vs.view_transform = VIEW
    if VIEW == "AgX":
        for look in ("AgX - Punchy", "Punchy"):
            try:
                vs.look = look
                break
            except TypeError:
                continue
    vs.exposure = 0.2 if VIEW == "AgX" else 0.0
    setup_bloom(scene)


def preview_materials(view):
    """Preview-only shading: emissive faces get most of their colour from emission so hues stay saturated."""
    m = bpy.data.materials.get("M_Arena_Emissive")
    if not m:
        return
    nt = m.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    tex = next(n for n in nt.nodes if n.type == "TEX_IMAGE")
    mul = nt.nodes.new("ShaderNodeMix")
    mul.data_type = "RGBA"
    mul.blend_type = "MULTIPLY"
    mul.inputs["Factor"].default_value = 1.0
    mul.inputs[7].default_value = (0.25, 0.25, 0.25, 1.0)
    nt.links.new(tex.outputs["Color"], mul.inputs[6])
    nt.links.new(mul.outputs[2], bsdf.inputs["Base Color"])
    bsdf.inputs["Emission Strength"].default_value = 1.6 if view == "AgX" else 1.15


def setup_bloom(scene):
    try:
        if hasattr(scene, "compositing_node_group"):
            ng = bpy.data.node_groups.new("PreviewBloom", "CompositorNodeTree")
            scene.compositing_node_group = ng
            rl = ng.nodes.new("CompositorNodeRLayers")
            gl = ng.nodes.new("CompositorNodeGlare")
            out = ng.nodes.new("NodeGroupOutput")
            ng.interface.new_socket("Image", in_out="OUTPUT", socket_type="NodeSocketColor")
            _glare_settings(gl)
            ng.links.new(rl.outputs["Image"], gl.inputs["Image"])
            ng.links.new(gl.outputs["Image"], out.inputs[0])
        else:
            scene.use_nodes = True
            nt = scene.node_tree
            nt.nodes.clear()
            rl = nt.nodes.new("CompositorNodeRLayers")
            gl = nt.nodes.new("CompositorNodeGlare")
            comp = nt.nodes.new("CompositorNodeComposite")
            _glare_settings(gl)
            nt.links.new(rl.outputs["Image"], gl.inputs["Image"])
            nt.links.new(gl.outputs["Image"], comp.inputs["Image"])
        scene.render.use_compositing = True
        print("bloom: on")
    except Exception as exc:  # preview nicety only
        print("bloom: skipped", exc)


def _glare_settings(gl):
    if hasattr(gl, "glare_type"):
        gl.glare_type = "BLOOM"
    elif "Type" in gl.inputs:
        gl.inputs["Type"].default_value = "Bloom"
    for name, val in (("Threshold", 1.0), ("Strength", 0.55), ("Size", 0.55), ("Quality", "High")):
        if name in gl.inputs:
            try:
                gl.inputs[name].default_value = val
            except (TypeError, ValueError):
                pass
    if hasattr(gl, "threshold"):
        gl.threshold = 1.0
    if hasattr(gl, "mix"):
        gl.mix = -0.4


def setup_world(scene, col=(0.03, 0.035, 0.09), strength=1.0):
    w = bpy.data.worlds.new("PreviewNight")
    w.use_nodes = True
    bg = w.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (*col, 1.0)
    bg.inputs["Strength"].default_value = strength
    scene.world = w


def add_light(scene, name, kind, loc, energy, color, radius=0.25, shadow=False, rot=None):
    ld = bpy.data.lights.new(name, kind)
    ld.energy = energy
    ld.color = color
    if hasattr(ld, "use_shadow"):
        ld.use_shadow = shadow
    if kind in ("POINT", "SPOT"):
        ld.shadow_soft_size = radius
    ob = bpy.data.objects.new(name, ld)
    ob.location = loc
    if rot:
        ob.rotation_euler = rot
    scene.collection.objects.link(ob)
    return ob


def setup_lights(scene, report):
    for i, (p, kind, watts) in enumerate(report.get("preview_lights", [])):
        add_light(scene, f"PL_{i:03d}", "POINT", p, watts, LIGHT_COLS[kind], radius=0.35)
    # moonlight and a soft cool fill from the sky
    add_light(scene, "Moon", "SUN", (0, 0, 50), 0.35, (0.62, 0.7, 1.0), rot=(math.radians(62), 0, math.radians(282 - 90 + 180)),
              shadow=True)
    # warm bounce over the plaza (stands in for the many lanterns' combined glow)
    add_light(scene, "PlazaGlow", "AREA", (0, 0, 16), 5200, (1.0, 0.6, 0.45))
    bpy.data.lights["PlazaGlow"].size = 46
    bpy.data.lights["PlazaGlow"].shape = "DISK"


def look_at(ob, target):
    d = Vector(target) - ob.location
    ob.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()


def camera(scene, name, loc, target, lens=24.0, ortho=None):
    cd = bpy.data.cameras.new(name)
    cd.lens = lens
    cd.clip_start = 0.1
    cd.clip_end = 2000
    if ortho:
        cd.type = "ORTHO"
        cd.ortho_scale = ortho
    ob = bpy.data.objects.new(name, cd)
    ob.location = loc
    scene.collection.objects.link(ob)
    look_at(ob, target)
    return ob


SHOTS = {
    # name: (location, target, lens, ortho)
    "arena_overview": (polar(62, 292, 44), (0, 6, 0), 26, None),
    "arena_player_view": ((0.0, 6.0, 1.7), polar(31, 258, 4.2), 18, None),
    "arena_stalls": (polar(22.5, 128, 1.7), polar(31, 118, 2.0), 24, None),
    "arena_gate": (polar(17, 8, 1.7), polar(31, 0, 3.4), 22, None),
    "arena_topdown": ((0, 0, 300), (0, 0, 0), 50, 96),
}


def render_shot(scene, name, out_dir):
    loc, target, lens, ortho = SHOTS[name]
    cam = camera(scene, "CAM_" + name, loc, target, lens, ortho)
    if ortho:
        cam.rotation_euler = (0, 0, 0)
    scene.camera = cam
    scene.render.filepath = os.path.join(out_dir, name + ".png")
    rx, ry = scene.render.resolution_x, scene.render.resolution_y
    if ortho:
        scene.render.resolution_x = scene.render.resolution_y = 1200
    bpy.ops.render.render(write_still=True)
    scene.render.resolution_x, scene.render.resolution_y = rx, ry
    print("RENDERED", scene.render.filepath)


def render_parts(blend_scene, out_dir, pct, samples):
    sc = bpy.data.scenes["PartsLineup"]
    # background mode renders the context scene; drop the others (this run never saves the file)
    for other in [x for x in bpy.data.scenes if x != sc]:
        bpy.data.scenes.remove(other)
    setup_render(sc, pct, samples)
    sc.render.resolution_y = 1000
    setup_world(sc, col=(0.16, 0.17, 0.3), strength=1.0)
    objs = [o for o in sc.objects if o.type == "MESH" and not o.name.startswith(("SM_Arena_",))]
    for o in sc.objects:
        if o.name.startswith("SM_Arena_"):
            o.hide_render = True
    # two rows: the first row holds stalls and gates, the second the rest
    row1 = [o for o in objs if o.name.startswith(("SM_Stall", "SM_Yagura", "SM_Entrance", "SM_Torii"))]
    row2 = [o for o in objs if o not in row1]
    for row, y in ((row1, 0.0), (row2, 22.0)):
        x = 0.0
        for o in row:
            w = o.dimensions.x
            o.location = (x + w / 2, y, 0)
            x += w + 0.8
    xmax = max(o.location.x + o.dimensions.x / 2 for o in objs)
    # ground plane
    me = bpy.data.meshes.new("LineupGround")
    me.from_pydata([(-0.5, -0.5, 0), (0.5, -0.5, 0), (0.5, 0.5, 0), (-0.5, 0.5, 0)], [], [(0, 1, 2, 3)])
    gp = bpy.data.objects.new("LineupGround", me)
    sc.collection.objects.link(gp)
    gp.scale = (xmax + 40, 80, 1)
    gp.location = (xmax / 2, 12, -0.01)
    m = bpy.data.materials.new("LineupGround")
    m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.08, 0.07, 0.1, 1)
    gp.data.materials.append(m)
    add_light(sc, "Key", "SUN", (0, 0, 30), 2.2, (1.0, 0.9, 0.8), rot=(math.radians(50), 0, math.radians(-30)), shadow=True)
    add_light(sc, "Fill", "SUN", (0, 0, 30), 0.6, (0.6, 0.7, 1.0), rot=(math.radians(60), 0, math.radians(150)))
    cam = camera(sc, "CAM_parts", (xmax / 2, -60, 42), (xmax / 2, 11, 2.0), 50, None)
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = xmax + 4
    sc.camera = cam
    sc.render.filepath = os.path.join(out_dir, "arena_parts.png")
    with bpy.context.temp_override(scene=sc):
        bpy.ops.render.render(write_still=True, scene=sc.name)
    print("RENDERED", sc.render.filepath)


def main():
    a = parse_args()
    bpy.ops.wm.open_mainfile(filepath=a["blend"])
    os.makedirs(a["out"], exist_ok=True)
    report_path = os.path.join(os.path.dirname(a["blend"]), "build_report.json")
    if not os.path.exists(report_path):
        report_path = os.path.join(HERE, "build_report.json")
    with open(report_path) as f:
        report = json.load(f)
    scene = bpy.data.scenes["Arena"]
    preview_materials(VIEW)
    if bpy.context.window:
        bpy.context.window.scene = scene
    setup_render(scene, a["pct"], a["samples"])
    setup_world(scene)
    setup_lights(scene, report)
    shots = a["only"] or list(SHOTS) + ["arena_parts"]
    for name in shots:
        if name == "arena_parts":
            render_parts(scene, a["out"], a["pct"], a["samples"])
        else:
            render_shot(scene, name, a["out"])


if __name__ == "__main__":
    main()

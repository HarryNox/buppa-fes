"""Re-imports the exported FBX files and measures / checks them.

Run:
    Blender -b --factory-startup -P ArtSource/Arena/measure_arena.py -- [--assets DIR] [--out DIR]
Writes measure_report.json and measure_report.md into --out (default ArtSource/Arena/reports).
Exit code 1 if a check fails.
"""
import glob
import json
import math
import os
import sys

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))

TRI_BUDGET = 100_000
MAT_BUDGET = 10
PLAZA_R = 28.0
STALL_H = (2.5, 3.5)


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    out = {"assets": os.path.join(REPO, "Assets", "_Project", "Art", "Arena"), "out": os.path.join(HERE, "reports")}
    for i in range(0, len(argv), 2):
        out[argv[i].lstrip("-")] = os.path.abspath(argv[i + 1])
    return out


def fbx_header(path):
    """GlobalSettings of an FBX file (axis + unit) read with Blender's own FBX parser."""
    from io_scene_fbx import parse_fbx
    root, version = parse_fbx.parse(path)
    props = {}
    for e in root.elems:
        if e.id == b"GlobalSettings":
            for sub in e.elems:
                if sub.id == b"Properties70":
                    for p in sub.elems:
                        key = p.props[0].decode()
                        if key in ("UpAxis", "UpAxisSign", "FrontAxis", "FrontAxisSign", "CoordAxis", "CoordAxisSign",
                                   "UnitScaleFactor", "OriginalUnitScaleFactor"):
                            props[key] = p.props[4]
    props["version"] = version
    return props


def fbx_models(path):
    """Local transforms of every Model node as stored in the file: {name: (type, translation, rotation_deg, scale)}."""
    from io_scene_fbx import parse_fbx
    root, _ = parse_fbx.parse(path)
    out = {}
    for e in root.elems:
        if e.id != b"Objects":
            continue
        for mdl in e.elems:
            if mdl.id != b"Model":
                continue
            name = mdl.props[1].split(b"\x00")[0].decode()
            kind = mdl.props[2].decode()
            t, r, s = (0.0, 0.0, 0.0), (0.0, 0.0, 0.0), (1.0, 1.0, 1.0)
            for sub in mdl.elems:
                if sub.id == b"Properties70":
                    for p in sub.elems:
                        key = p.props[0].decode()
                        if key == "Lcl Translation":
                            t = tuple(p.props[4:7])
                        elif key == "Lcl Rotation":
                            r = tuple(p.props[4:7])
                        elif key == "Lcl Scaling":
                            s = tuple(p.props[4:7])
            out[name] = (kind, t, r, s)
    return out


def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def import_fbx(path):
    clear()
    bpy.ops.import_scene.fbx(filepath=path)
    return list(bpy.context.scene.objects)


def mesh_stats(objs):
    tris = verts = 0
    mats = set()
    lo = Vector((1e9, 1e9, 1e9))
    hi = Vector((-1e9, -1e9, -1e9))
    for o in objs:
        if o.type != "MESH":
            continue
        me = o.data
        me.calc_loop_triangles()
        tris += len(me.loop_triangles)
        verts += len(me.vertices)
        for m in me.materials:
            if m:
                mats.add(m.name)
        mw = o.matrix_world
        for v in me.vertices:
            p = mw @ v.co
            lo = Vector(map(min, lo, p))
            hi = Vector(map(max, hi, p))
    return {"tris": tris, "verts": verts, "materials": sorted(mats), "min": [round(c, 3) for c in lo], "max": [round(c, 3) for c in hi],
            "size": [round(h - l, 3) for h, l in zip(hi, lo)]}


def emissive_centroid(objs):
    acc = Vector()
    n = 0
    for o in objs:
        if o.type != "MESH":
            continue
        me = o.data
        for poly in me.polygons:
            m = me.materials[poly.material_index] if me.materials else None
            if m and "Emissive" in m.name:
                acc += o.matrix_world @ poly.center
                n += 1
    return acc / n if n else None


def bvh_for(objs):
    verts, polys = [], []
    for o in objs:
        me = o.data
        mw = o.matrix_world
        base = len(verts)
        verts += [mw @ v.co for v in me.vertices]
        polys += [[base + i for i in p.vertices] for p in me.polygons]
    return BVHTree.FromPolygons(verts, polys) if polys else None


def main():
    a = parse_args()
    models = os.path.join(a["assets"], "Models")
    parts = sorted(glob.glob(os.path.join(models, "Parts", "*.fbx")))
    rep = {"parts": {}, "arena": {}, "collision": {}, "checks": []}
    ok = True

    def check(name, passed, detail):
        nonlocal ok
        rep["checks"].append({"check": name, "pass": bool(passed), "detail": detail})
        ok &= bool(passed)

    # ---- per-part files
    for path in parts:
        name = os.path.splitext(os.path.basename(path))[0]
        objs = import_fbx(path)
        st = mesh_stats(objs)
        st["objects"] = len(objs)
        st["rotation_deg"] = [round(math.degrees(c), 2) for c in objs[0].rotation_euler]
        st["scale"] = [round(c, 4) for c in objs[0].scale]
        st["header"] = {k: (round(v, 4) if isinstance(v, float) else v) for k, v in fbx_header(path).items()}
        ec = emissive_centroid(objs)
        st["emissive_centroid"] = [round(c, 3) for c in ec] if ec else None
        rep["parts"][name] = st
        if name.startswith("SM_Stall_"):
            h = st["size"][2]
            check(f"{name} height {STALL_H[0]}-{STALL_H[1]} m", STALL_H[0] <= h <= STALL_H[1], f"{h} m")
            check(f"{name} faces -Y in Blender (= +Z forward in Unity)", ec is not None and ec.y < -0.5, f"sign centroid y={ec.y:.2f}" if ec else "no emissive")
            check(f"{name} sits on the ground", abs(st["min"][2]) < 0.02, f"min z={st['min'][2]}")
        mods = fbx_models(path)
        kind, t, r, s = next(v for v in mods.values() if v[0] == "Mesh")
        st["fbx_local"] = {"translation": t, "rotation_deg": r, "scale": s}
        check(f"{name} stored with identity transform (Unity: rotation 0, scale 1)",
              max(map(abs, r)) < 1e-4 and max(abs(c - 1) for c in s) < 1e-5 and max(map(abs, t)) < 1e-4, f"rot={r} scale={s}")
        h = st["header"]
        check(f"{name} FBX axes Y-up / unit 1 m", h.get("UpAxis") == 1 and abs(h.get("UnitScaleFactor", 0) - 100.0) < 1e-3,
              f"UpAxis={h.get('UpAxis')} Front={h.get('FrontAxis')}{'+' if h.get('FrontAxisSign', 1) > 0 else '-'} UnitScale={h.get('UnitScaleFactor')}")

    # ---- full arena
    path = os.path.join(models, "SM_Arena_Full.fbx")
    objs = import_fbx(path)
    meshes = [o for o in objs if o.type == "MESH"]
    st = mesh_stats(meshes)
    st["objects"] = {o.name: o.type for o in objs}
    st["per_object"] = {}
    for o in meshes:
        s = mesh_stats([o])
        st["per_object"][o.name] = {"tris": s["tris"], "verts": s["verts"], "materials": s["materials"]}
    st["header"] = {k: (round(v, 4) if isinstance(v, float) else v) for k, v in fbx_header(path).items()}
    rep["arena"] = st
    mods = fbx_models(path)
    bad = [n for n, (k, t, r, s) in mods.items() if k == "Mesh" and (max(map(abs, r)) > 1e-4 or max(abs(c - 1) for c in s) > 1e-5)]
    check("arena meshes stored with rotation 0 / scale 1", not bad and "Arena" in mods, f"{sum(k == 'Mesh' for k, *_ in mods.values())} meshes, bad: {bad}")
    tilted = [n for n, (k, t, r, s) in mods.items() if n.startswith("Marker_") and (abs(r[0]) > 1e-3 or abs(r[2]) > 1e-3)]
    check("markers stored as pure yaw (Unity up = world up, forward = towards the centre)", not tilted, f"tilted: {tilted}")
    mk = {n: v for n, v in mods.items() if n.startswith("Marker_Spawn_00") or n.startswith("Marker_Gate_00")}
    rep["fbx_marker_samples"] = {n: {"translation": [round(c, 3) for c in v[1]], "rotation_deg": [round(c, 2) for c in v[2]]} for n, v in mk.items()}
    check("arena triangles <= 100k", st["tris"] <= TRI_BUDGET, f"{st['tris']} tris")
    check("arena materials <= 10", len(st["materials"]) <= MAT_BUDGET, f"{len(st['materials'])}: {', '.join(st['materials'])}")
    big = max(v["verts"] for v in st["per_object"].values())
    check("every mesh < 65k vertices (16-bit index buffers)", big < 65535, f"largest {big}")
    draw = sum(len(v["materials"]) for v in st["per_object"].values())
    st["draw_calls_upper_bound"] = draw
    check("mesh x material sub-meshes (draw-call upper bound before batching)", draw <= 30, str(draw))

    ground = next(o for o in meshes if o.name.startswith("Arena_Ground"))
    props = [o for o in meshes if o.name.startswith("Arena_Sector_")]
    over = [o for o in meshes if o.name.startswith("Arena_Overhead")]

    # ground is flat out to the spawn ring
    zs = [abs((ground.matrix_world @ v.co).z) for v in ground.data.vertices if (ground.matrix_world @ v.co).xy.length <= 62.0 + 1e-3]
    check("ground flat (|z| = 0) inside r <= 62 m", max(zs) < 1e-4, f"max |z| = {max(zs):.6f} over {len(zs)} vertices")

    # nothing standing in the plaza below the overhead lanterns
    inside = 0
    for o in props:
        mw = o.matrix_world
        for v in o.data.vertices:
            p = mw @ v.co
            if p.xy.length < PLAZA_R and p.z < 5.0:
                inside += 1
    check(f"no prop geometry inside r < {PLAZA_R} m below 5 m", inside == 0, f"{inside} vertices")
    low = min((o.matrix_world @ v.co).z for o in over for v in o.data.vertices if (o.matrix_world @ v.co).xy.length < PLAZA_R)
    check(f"overhead lanterns over the plaza (r < {PLAZA_R} m) stay >= 5 m up", low >= 5.0, f"lowest point {low:.2f} m")

    # entrances: rays from the centre at several heights; contiguous open angles are openings
    tree = bvh_for(props)
    step = 0.25
    free = []
    for i in range(int(360 / step)):
        ang = math.radians(i * step)
        d = Vector((math.cos(ang), math.sin(ang), 0))
        clear_all = True
        for zh in (0.47, 0.93, 1.7, 2.6):
            hit = tree.ray_cast(Vector((0, 0, zh)), d, 45.0)
            if hit[0] is not None:
                clear_all = False
                break
        free.append(clear_all)
    groups = []
    i = 0
    n = len(free)
    start = None
    # rotate so we start on a blocked ray
    k0 = free.index(False)
    seq = free[k0:] + free[:k0]
    for j, f in enumerate(seq + [False]):
        if f and start is None:
            start = j
        if not f and start is not None:
            a0 = (start + k0) * step
            width_deg = (j - start) * step
            groups.append({"center_deg": round((a0 + width_deg / 2 - step / 2) % 360, 2), "width_deg": width_deg,
                           "clear_width_at_31m": round(math.radians(width_deg) * 31.1, 2)})
            start = None
    rep["entrances"] = groups
    real = [g for g in groups if g["clear_width_at_31m"] >= 2.0]
    check("entrances (straight clear paths from the centre to r = 45 m, >= 2 m wide)", len(real) >= 4,
          f"{len(real)} openings: " + ", ".join(f"{g['center_deg']}° ({g['clear_width_at_31m']} m)" for g in real))
    leaks = [g for g in groups if g["clear_width_at_31m"] < 2.0]
    rep["narrow_gaps"] = leaks

    markers = sorted(o.name for o in objs if o.type == "EMPTY" and o.name.startswith("Marker_"))
    rep["markers"] = markers
    check("markers exported (player start, gates, spawns)", "Marker_PlayerStart" in markers and sum(m.startswith("Marker_Spawn") for m in markers) >= 4,
          f"{len(markers)} markers")
    ps = next(o for o in objs if o.name == "Marker_PlayerStart")
    check("player start at the origin", ps.matrix_world.translation.length < 1e-4, str(tuple(round(c, 3) for c in ps.matrix_world.translation)))

    # ---- collision file
    path = os.path.join(models, "SM_Arena_Collision.fbx")
    objs = import_fbx(path)
    rep["collision"] = {o.name: mesh_stats([o])["tris"] for o in objs if o.type == "MESH"}
    check("collision FBX has ground, props and boundary", all(any(o.name.startswith(n) for o in objs) for n in ("COL_Ground", "COL_Props", "COL_PlayerBoundary")),
          ", ".join(f"{k}={v}" for k, v in rep["collision"].items()))

    # ---- textures
    tex = sorted(os.path.basename(p) for p in glob.glob(os.path.join(a["assets"], "Textures", "*.png")))
    rep["textures"] = tex
    check("palette textures present", "T_Arena_Palette.png" in tex, ", ".join(tex))

    os.makedirs(a["out"], exist_ok=True)
    with open(os.path.join(a["out"], "measure_report.json"), "w") as f:
        json.dump(rep, f, indent=1, ensure_ascii=False)
    write_md(rep, os.path.join(a["out"], "measure_report.md"))
    print("MEASURE", "PASS" if ok else "FAIL", rep["arena"]["tris"], "tris", len(rep["arena"]["materials"]), "materials")
    for c in rep["checks"]:
        if not c["pass"] or "arena" in c["check"] or "entrances" in c["check"]:
            print(("  ok  " if c["pass"] else "  NG  ") + c["check"] + " :: " + c["detail"])
    sys.exit(0 if ok else 1)


def write_md(rep, path):
    ar = rep["arena"]
    lines = ["# Arena measurement report", "", "Generated by `measure_arena.py` from the exported FBX files (re-imported into Blender).", "",
             "## Checks", "", "| | Check | Result |", "|---|---|---|"]
    for c in rep["checks"]:
        lines.append(f"| {'OK' if c['pass'] else 'NG'} | {c['check']} | {c['detail']} |")
    lines += ["", "## SM_Arena_Full.fbx", "", f"- Triangles: **{ar['tris']}** (budget 100,000)",
              f"- Materials: **{len(ar['materials'])}** ({', '.join(ar['materials'])}) (budget 10)",
              f"- Mesh x material sub-meshes: {ar['draw_calls_upper_bound']}",
              f"- Bounds: {ar['size']} m (sky dome included)", "", "| Object | Triangles | Vertices | Materials |", "|---|---:|---:|---|"]
    for k, v in sorted(ar["per_object"].items()):
        lines.append(f"| {k} | {v['tris']} | {v['verts']} | {', '.join(v['materials'])} |")
    lines += ["", "## Entrances (clear straight lines from the centre, sampled every 0.25°)", "", "| Centre (Blender °) | Width ° | Clear width at r = 31 m |",
              "|---:|---:|---:|"]
    for g in rep["entrances"]:
        lines.append(f"| {g['center_deg']} | {g['width_deg']} | {g['clear_width_at_31m']} m |")
    lines += ["", "## Parts", "", "| File | Triangles | Size X x Y x Z (m) | Materials |", "|---|---:|---|---|"]
    for k, v in rep["parts"].items():
        lines.append(f"| {k}.fbx | {v['tris']} | {' x '.join(str(s) for s in v['size'])} | {', '.join(v['materials'])} |")
    lines += ["", "## Collision", ""] + [f"- {k}: {v} tris" for k, v in rep["collision"].items()]
    with open(path, "w") as f:
        f.write("\n".join(lines) + "\n")


if __name__ == "__main__":
    main()

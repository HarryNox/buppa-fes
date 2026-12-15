"""Builds the night-festival arena: palette texture, prop meshes, the assembled arena, FBX exports and arena.blend.

Run (from the repository root):
    /Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup -P ArtSource/Arena/build_arena.py
Optional arguments after `--`:
    --assets DIR   output folder for FBX / textures (default Assets/_Project/Art/Arena)
    --blend PATH   output .blend (default ArtSource/Arena/arena.blend)
"""
import json
import math
import os
import sys

import bpy
import bmesh
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import arena_lib as L  # noqa: E402
import arena_parts as P  # noqa: E402
from arena_lib import MB, polar, face_center_rz, rng_for, sag_points  # noqa: E402

REPO = os.path.abspath(os.path.join(HERE, "..", ".."))


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    out = {"assets": os.path.join(REPO, "Assets", "_Project", "Art", "Arena"), "blend": os.path.join(HERE, "arena.blend")}
    i = 0
    while i < len(argv):
        if argv[i] == "--assets":
            out["assets"] = os.path.abspath(argv[i + 1]); i += 2
        elif argv[i] == "--blend":
            out["blend"] = os.path.abspath(argv[i + 1]); i += 2
        else:
            raise SystemExit("unknown argument " + argv[i])
    return out


# ============================================================================================
# Layout constants (metres). Angles in degrees, counter-clockwise from +X (Blender).
# ============================================================================================
R_PLAZA = 28.0          # open, flat play area
R_RING = 29.2           # lantern ring poles
R_STALL = 31.1          # stall footprint centres (front at 30.0)
R_GATE = 31.1           # torii / arch line
R_TALL = 33.0           # tall poles carrying the overhead lantern star
R_FENCE = 34.6
R_YAGURA = 35.2
R_BOUNDARY = 33.2       # player-only boundary wall in the collision FBX
R_SPAWN = 46.0
R_PATH_END = 62.0
GATES = [(i * 45.0, "Main" if i % 2 == 0 else "Side") for i in range(8)]
HALF_GAP = {"Main": 5.2, "Side": 3.6}       # stall clearance either side of a gate (m, tangential)
FENCE_GAP = {"Main": 5.2, "Side": 4.2}
YAGURA_ANG = 247.5
STALL_ORDER = ["Takoyaki", "Kingyo", "Shateki", "Kakigori", "RingoAme", "Omen"]
GROUND_SEGS = 120
RINGS = [0, 2.4, 3.0, 6.0, 8.6, 9.2, 13, 17, 21, 24.5, 28.0, 29.0, 31.0, 33.5, 36, 40, 45, 50, 56, 62, 70, 80, 92, 106,
         122, 140, 160]


def terrain_h(r, ang_rad):
    if r <= R_PATH_END:
        return 0.0
    t = (r - R_PATH_END) / 98.0
    wob = 1.5 * math.sin(3 * ang_rad + 0.7) + 1.0 * math.sin(7 * ang_rad + 2.1) + 0.6 * math.sin(13 * ang_rad + 0.3)
    return 7.0 * t ** 1.6 + t * wob


def ang_diff(a, b):
    return (a - b + 180.0) % 360.0 - 180.0


def chunk_of(ang):
    return int(((ang + 22.5) % 360.0) // 45.0)


# ============================================================================================
# Blender object helpers
# ============================================================================================
PAL = L.Palette()


def make_palette_images(tex_dir):
    os.makedirs(tex_dir, exist_ok=True)
    imgs = {}
    for name, mask in (("T_Arena_Palette", False), ("T_Arena_Palette_Emission", True)):
        img = bpy.data.images.new(name, L.SIZE, L.SIZE, alpha=False)
        img.pixels.foreach_set(PAL.pixels(emission_mask=mask))
        path = os.path.join(tex_dir, name + ".png")
        img.filepath_raw = path
        img.file_format = "PNG"
        img.save()
        img.filepath = path
        imgs[name] = img
    return imgs


def make_materials(imgs):
    mats = []
    tex = imgs["T_Arena_Palette"]
    for slot, name in enumerate(L.MATERIAL_NAMES):
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        nt = m.node_tree
        bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
        img = nt.nodes.new("ShaderNodeTexImage")
        img.image = tex
        img.interpolation = "Closest"
        img.location = (-400, 200)
        nt.links.new(img.outputs["Color"], bsdf.inputs["Base Color"])
        bsdf.inputs["Roughness"].default_value = 0.85
        if "Specular IOR Level" in bsdf.inputs:
            bsdf.inputs["Specular IOR Level"].default_value = 0.2
        if slot in (1, 2):
            nt.links.new(img.outputs["Color"], bsdf.inputs["Emission Color"])
            bsdf.inputs["Emission Strength"].default_value = 1.3 if slot == 1 else 1.0
        m["unity_hint"] = ["Lit, Base Map = T_Arena_Palette", "Lit, Base Map + Emission Map = T_Arena_Palette (HDR intensity ~2)",
                           "Unlit, Base Map = T_Arena_Palette"][slot]
        mats.append(m)
    return mats


def mesh_object(name, mb, mats, collection, with_materials=True):
    me = bpy.data.meshes.new(name)
    me.from_pydata(mb.V, [], mb.F)
    if with_materials:
        used = sorted({PAL.slot(c) for c in mb.C})
        remap = {g: i for i, g in enumerate(used)}
        for g in used:
            me.materials.append(mats[g])
        me.polygons.foreach_set("material_index", [remap[PAL.slot(c)] for c in mb.C])
        uvl = me.uv_layers.new(name="UVMap")
        uvs = []
        for poly, c in zip(me.polygons, mb.C):
            if isinstance(c, tuple):
                ts = c[1]
                assert len(ts) == poly.loop_total
                for t in ts:
                    uvs.extend(PAL.grad_uv(t))
            else:
                uvs.extend(PAL.uv(c) * poly.loop_total)
        uvl.data.foreach_set("uv", uvs)
    me.validate(clean_customdata=False)
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method="BEAUTY", ngon_method="BEAUTY")
    bm.to_mesh(me)
    bm.free()
    if hasattr(me, "shade_flat"):
        me.shade_flat()
    else:
        for p in me.polygons:
            p.use_smooth = False
    me.update()
    ob = bpy.data.objects.new(name, me)
    collection.objects.link(ob)
    return ob


def empty(name, collection, loc=(0, 0, 0), rz=0.0, parent=None, size=0.5):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = "ARROWS"
    e.empty_display_size = size
    e.location = loc
    e.rotation_euler = (0, 0, rz)
    collection.objects.link(e)
    if parent:
        e.parent = parent
    return e


# ============================================================================================
# Arena assembly
# ============================================================================================
class Arena:
    def __init__(self):
        self.chunks = [MB() for _ in range(8)]
        self.overhead = MB()
        self.ground = MB()
        self.backdrop = MB()
        self.sky = MB()
        self.col = MB()           # collision boxes for props
        self.markers = []         # (name, loc, rz)
        self.stall_slots = []     # (type, angle)
        self.gate_info = []
        self.lights = []          # preview-only light hints: (pos, kind, watts)

    # ---- placement
    def place(self, fn, ang, r, *args, rz=None, chunk=None, z=0.0, colliders=(), **kw):
        loc = polar(r, ang, z)
        rot = face_center_rz(ang) if rz is None else rz
        mb = self.chunks[chunk_of(ang)] if chunk is None else chunk
        with mb.at(loc, rz=rot):
            fn(mb, *args, **kw)
        for c in colliders:
            with self.col.at(loc, rz=rot):
                self.col.box(*c, "grey")
        return loc, rot

    # ---- build steps
    def build(self):
        self.build_ground()
        self.build_gates()
        self.build_stalls_and_yagura()
        self.build_lantern_ring()
        self.build_overhead_star()
        self.build_fence()
        self.build_trees()
        self.build_backdrop()
        self.build_sky()
        self.markers.append(("Marker_PlayerStart", (0.0, 0.0, 0.0), 0.0))

    def build_ground(self):
        mb = self.ground
        n = GROUND_SEGS
        step = 360.0 / n
        rng = rng_for("ground")
        gate_seg = {int(round(g / step)) % n: kind for g, kind in GATES}

        def seg_gate_dist(k):
            return min(min(abs(k - gs), n - abs(k - gs)) for gs in gate_seg)

        def col(band, k):
            r0, r1 = RINGS[band], RINGS[band + 1]
            d = seg_gate_dist(k)
            if r1 <= 2.4:
                return "vermilion"
            if r1 <= 3.0:
                return "cream"
            if r1 <= 8.6:
                return "sand_dark" if d <= 1 else "sand"
            if r1 <= 9.2:
                return "cream"
            if r1 <= R_PLAZA:
                main_line = d == 0 and gate_seg[min(gate_seg, key=lambda gs: min(abs(k - gs), n - abs(k - gs)))] == "Main"
                if main_line and r0 >= 9.2:
                    return "sand_dark"
                return "sand_light" if band % 2 == 1 else "sand"
            if r1 <= 29.0:
                return "stone" if k % 2 == 0 else "stone_dark"
            if r0 < R_PATH_END and d <= 2:
                return "stone_dark" if band % 2 == 0 else "curb"
            if r0 < R_PATH_END + 8 and d <= 1:
                return "dirt"
            if r1 <= 33.5:
                return "dirt"
            x = rng.random()
            return "grass_dark" if x < 0.18 else "grass_light" if x < 0.33 else "grass"

        def pt(r, j):
            a = math.radians((j - 0.5) * step)
            return (r * math.cos(a), r * math.sin(a), terrain_h(r, a))

        for band in range(len(RINGS) - 1):
            r0, r1 = RINGS[band], RINGS[band + 1]
            for k in range(n):
                c = col(band, k)
                if r0 == 0:
                    mb.poly([(0.0, 0.0, 0.0), pt(r1, k), pt(r1, k + 1)], c)
                else:
                    mb.poly([pt(r0, k), pt(r1, k), pt(r1, k + 1), pt(r0, k + 1)], c)

    def build_gates(self):
        for i, (ang, kind) in enumerate(GATES):
            ch = chunk_of(ang)
            if kind == "Main":
                self.place(P.entrance_torii, ang, R_GATE, colliders=[
                    (-3.1 - 0.27, -0.27, 0, -3.1 + 0.27, 0.27, 5.6), (3.1 - 0.27, -0.27, 0, 3.1 + 0.27, 0.27, 5.6),
                    (-4.4 - 0.25, -0.85, 0, -4.4 + 0.25, -0.35, 2.6), (4.4 - 0.25, -0.85, 0, 4.4 + 0.25, -0.35, 2.6)])
            else:
                self.place(P.entrance_arch, ang, R_GATE, colliders=[
                    (-2.85 - 0.2, -0.2, 0, -2.85 + 0.2, 0.2, 4.7), (2.85 - 0.2, -0.2, 0, 2.85 + 0.2, 0.2, 4.7)])
            # nobori flags either side of the opening
            hg = HALF_GAP[kind] - 0.35
            for side in (-1, 1):
                a = ang + math.degrees(side * hg / 29.9)
                rz = face_center_rz(ang) + (0.0 if side > 0 else math.pi)
                self.place(P.nobori, a, 29.9, (i * 2 + (side > 0)) % 6, rz=rz, chunk=self.chunks[ch],
                           colliders=[(-0.07, -0.07, 0, 0.07, 0.07, 4.3)])
            # stone lanterns lining the approach outside the gate
            for r in (38.5, 46.0, 53.5):
                lat = 4.2 if kind == "Main" else 3.6
                for side in (-1, 1):
                    la = ang + math.degrees(side * (lat + (r - 38.5) * 0.06) / r)
                    self.place(P.stone_lantern, la, r, colliders=[(-0.33, -0.33, 0, 0.33, 0.33, 1.6)])
                self.lights.append((polar(r, ang, 1.4), "warm", 35))
            self.markers.append((f"Marker_Gate_{i:02d}_{kind}", polar(R_GATE, ang), face_center_rz(ang)))
            self.lights.append((polar(R_GATE - 1.5, ang, 3.4), "lantern" if kind == "Main" else "sign", 150))
            self.markers.append((f"Marker_Spawn_{i:02d}", polar(R_SPAWN, ang), face_center_rz(ang)))
            self.gate_info.append({"index": i, "angle_deg": ang, "kind": kind,
                                   "opening_m": round(2 * (3.1 - 0.27) if kind == "Main" else 2 * (2.85 - 0.2), 2)})

    def sector_span(self, s):
        a0, k0 = GATES[s]
        a1, k1 = GATES[(s + 1) % 8]
        a1 = a0 + 45.0
        lo = a0 + math.degrees(HALF_GAP[k0] / R_STALL)
        hi = a1 - math.degrees(HALF_GAP[k1] / R_STALL)
        return lo, hi

    def build_stalls_and_yagura(self):
        width, gap = P.W, 0.55
        order_i = 0
        for s in range(8):
            lo, hi = self.sector_span(s)
            if lo <= YAGURA_ANG <= hi:
                spans = [(lo, YAGURA_ANG - math.degrees(5.0 / R_STALL)), (YAGURA_ANG + math.degrees(5.0 / R_STALL), hi)]
                self.place(P.yagura, YAGURA_ANG, R_YAGURA, colliders=[(-2.85, -2.85, 0, 2.85, 2.85, 5.4), (-0.8, -5.25, 0, 0.8, -2.85, 2.7)])
                self.markers.append(("Marker_Yagura", polar(R_YAGURA, YAGURA_ANG), face_center_rz(YAGURA_ANG)))
                for dx in (-2.0, 2.0):
                    a = YAGURA_ANG + math.degrees(dx / (R_YAGURA - 4.5))
                    self.lights.append((polar(R_YAGURA - 4.5, a, 4.6), "lantern", 220))
                self.lights.append((polar(R_YAGURA - 1.0, YAGURA_ANG, 1.2), "warm", 120))
            else:
                spans = [(lo, hi)]
            for a_lo, a_hi in spans:
                arc = math.radians(a_hi - a_lo) * R_STALL
                n = int((arc + gap) // (width + gap))
                if n <= 0:
                    if arc >= 1.9:
                        self.place(P.cooler_cart, (a_lo + a_hi) / 2, R_STALL - 0.3, colliders=[(-0.85, -0.5, 0, 0.85, 0.5, 0.9)])
                        self.lights.append((polar(R_STALL - 1.6, (a_lo + a_hi) / 2, 2.2), "warm", 60))
                    continue
                used = n * width + (n - 1) * gap
                start = a_lo + math.degrees((arc - used) / 2 / R_STALL)
                for k in range(n):
                    a = start + math.degrees((width / 2 + k * (width + gap)) / R_STALL)
                    kind = STALL_ORDER[order_i % len(STALL_ORDER)]
                    order_i += 1
                    cols = [(-P.HW, -P.HD - 0.1, 0, P.HW, P.HD, 2.6)]
                    if kind == "Kingyo":
                        cols.append((-1.1, -P.HD - 0.62, 0, 1.1, -P.HD - 0.1, 0.3))
                    self.place(P.STALLS[kind], a, R_STALL, colliders=cols)
                    self.stall_slots.append((kind, round(a, 2)))
                    self.lights.append((polar(R_STALL - 0.4, a, 2.25), "warm", 130))
                    self.lights.append((polar(R_STALL - 2.2, a, 2.9), "sign", 60))

    def build_lantern_ring(self):
        seed = 0
        for s in range(8):
            a0, k0 = GATES[s]
            k1 = GATES[(s + 1) % 8][1]
            lo = a0 + math.degrees((HALF_GAP[k0] - 0.2) / R_RING)
            hi = a0 + 45.0 - math.degrees((HALF_GAP[k1] - 0.2) / R_RING)
            arc = math.radians(hi - lo) * R_RING
            n = max(1, math.ceil(arc / 6.2))
            angs = [lo + (hi - lo) * i / n for i in range(n + 1)]
            if lo <= YAGURA_ANG <= hi:
                # keep the yagura stairs clear: poles either side of it and no wire across its face
                skip = math.degrees(4.2 / R_RING)
                angs = [a for a in angs if abs(ang_diff(a, YAGURA_ANG)) > skip + 1.0]
                angs += [YAGURA_ANG - skip, YAGURA_ANG + skip]
                angs.sort()
            for a in angs:
                self.place(P.lantern_pole, a, R_RING, colliders=[(-0.08, -0.08, 0, 0.08, 0.08, 5.3)])
            for a, b in zip(angs, angs[1:]):
                if a < YAGURA_ANG < b:
                    continue
                pa, pb = polar(R_RING, a, 5.0), polar(R_RING, b, 5.0)
                mb = self.chunks[chunk_of((a + b) / 2)]
                P.lantern_string(mb, pa, pb, 0.38, spacing=1.45, seed=seed)
                self.lights.append((polar(R_RING - 0.2, (a + b) / 2, 4.2), "lantern", 90))
                seed += 3

    def build_overhead_star(self):
        pts = []
        for i in range(8):
            a = 22.5 + 45.0 * i
            if abs(ang_diff(a, YAGURA_ANG)) < 1e-6:
                # tie the wires to the yagura roof (front, near the ridge)
                pts.append(polar(R_YAGURA - 0.25, a, P.YAGURA_ROOF + 1.95))
                continue
            self.place(P.tall_pole, a, R_TALL, colliders=[(-0.12, -0.12, 0, 0.12, 0.12, 9.7)])
            pts.append(polar(R_TALL, a, 9.35))
        for i in range(8):
            a, b = pts[i], pts[(i + 3) % 8]
            for t in (0.2, 0.5, 0.8):
                p = sag_points(a, b, 2.4, 10)[int(t * 10)]
                self.lights.append(((p.x, p.y, p.z - 0.8), "lantern", 160))
            P.lantern_string(self.overhead, a, b, 2.4, spacing=3.1, seed=i, n=6, end_margin=2.5,
                             colors=["lantern_red", "lantern_warm", "lantern_orange", "lantern_red", "lantern_pink", "lantern_warm"])

    def build_fence(self):
        for s in range(8):
            a0, k0 = GATES[s]
            k1 = GATES[(s + 1) % 8][1]
            lo = a0 + math.degrees(FENCE_GAP[k0] / R_FENCE)
            hi = a0 + 45.0 - math.degrees(FENCE_GAP[k1] / R_FENCE)
            runs = [(lo, hi)]
            if lo <= YAGURA_ANG <= hi:
                cut = math.degrees(4.6 / R_FENCE)
                runs = [(lo, YAGURA_ANG - cut), (YAGURA_ANG + cut, hi)]
            for r_lo, r_hi in runs:
                arc = math.radians(r_hi - r_lo) * R_FENCE
                n = max(1, round(arc / 2.4))
                angs = [r_lo + (r_hi - r_lo) * i / n for i in range(n + 1)]
                for a, b in zip(angs, angs[1:]):
                    pa, pb = Vector(polar(R_FENCE, a)), Vector(polar(R_FENCE, b))
                    d = pb - pa
                    rz = math.atan2(d.y, d.x)
                    mb = self.chunks[chunk_of(a)]
                    with mb.at(tuple(pa), rz=rz):
                        P.fence_section(mb, d.length)
                    with self.col.at(tuple(pa), rz=rz):
                        self.col.box(-0.07, -0.07, 0, d.length, 0.07, 1.15, "grey")
                pe = polar(R_FENCE, angs[-1])
                mb = self.chunks[chunk_of(angs[-1])]
                with mb.at(pe):
                    mb.box(-0.07, -0.07, 0, 0.07, 0.07, 1.15, {"side": "wood_dark", "top": "charcoal"}, skip="b")

    def build_trees(self):
        rng = rng_for("trees")
        placed = []
        yag = Vector(polar(R_YAGURA, YAGURA_ANG))

        def ok(p, ang, min_d, path_margin):
            for g, kind in GATES:
                if abs(ang_diff(ang, g)) < path_margin:
                    return False
            if (Vector(p) - yag).length < 6.5:
                return False
            return all((Vector(p) - q).length >= min_d for q in placed)

        # inner ring between fence and spawn area: round trees and bushes
        tries = 0
        count = 0
        while count < 46 and tries < 4000:
            tries += 1
            r = rng.uniform(36.8, 58.0)
            ang = rng.uniform(0, 360)
            p = polar(r, ang)
            margin = math.degrees(7.5 / r) + 4.0
            if not ok(p, ang, 4.2, margin):
                continue
            placed.append(Vector(p))
            seed = count
            if rng.random() < 0.25 and r < 45:
                self.place(P.tree_bush, ang, r, seed, rz=rng.uniform(0, math.tau))
            elif rng.random() < 0.7:
                self.place(P.tree_round, ang, r, seed, rz=rng.uniform(0, math.tau),
                           colliders=[(-0.25, -0.25, 0, 0.25, 0.25, 2.5)])
            else:
                self.place(P.tree_cedar, ang, r, seed, rz=rng.uniform(0, math.tau), scale=1.0,
                           colliders=[(-0.22, -0.22, 0, 0.22, 0.22, 2.5)])
            count += 1
        # outer forest band (cedars mostly), leaves gaps where the town is
        tries = 0
        count = 0
        while count < 70 and tries < 6000:
            tries += 1
            r = rng.uniform(60.0, 96.0)
            ang = rng.uniform(0, 360)
            if in_town(ang) and r > 68:
                continue
            p = polar(r, ang, terrain_h(r, math.radians(ang)) - 0.2)
            margin = math.degrees(8.0 / r) + 2.0
            if not ok(p, ang, 5.0, margin if r < 66 else 0.0):
                continue
            placed.append(Vector((p[0], p[1], 0)))
            if rng.random() < 0.72:
                self.place(P.tree_cedar, ang, r, 100 + count, z=p[2], rz=rng.uniform(0, math.tau), scale=1.25)
            else:
                self.place(P.tree_round, ang, r, 100 + count, z=p[2], rz=rng.uniform(0, math.tau), scale=1.3)
            count += 1

    def build_backdrop(self):
        mb = self.backdrop
        # mountain ridges facing the arena
        for layer, (r, hmin, hmax, cols, steps, seedk) in enumerate((
                (240.0, 30.0, 62.0, ("mtn_far", "mtn_far_lit"), 72, 11),
                (180.0, 12.0, 34.0, ("mtn_near", "mtn_near_lit"), 96, 23))):
            rng = rng_for("mtn", seedk)
            phase = [rng.uniform(0, math.tau) for _ in range(4)]
            heights = []
            for j in range(steps):
                a = math.tau * j / steps
                n = (0.5 + 0.25 * math.sin(2 * a + phase[0]) + 0.15 * math.sin(5 * a + phase[1]) + 0.1 * math.sin(11 * a + phase[2]))
                n += rng.uniform(-0.12, 0.12)
                heights.append(hmin + (hmax - hmin) * max(0.0, min(1.0, n)))
            for j in range(steps):
                j2 = (j + 1) % steps
                a0, a1 = math.tau * j / steps, math.tau * (j + 1) / steps
                h0, h1 = heights[j], heights[j2]
                am = (a0 + a1) / 2

                def P3(rr, a, z):
                    return (rr * math.cos(a), rr * math.sin(a), z)
                base0, base1 = P3(r, a0, -8), P3(r, a1, -8)
                mid0, mid1 = P3(r - 6, a0, h0 * 0.55), P3(r - 6, a1, h1 * 0.55)
                top0, top1 = P3(r + 4, a0, h0), P3(r + 4, a1, h1)
                peak = P3(r - 2, am, max(h0, h1) * rng.uniform(0.95, 1.12))
                mb.poly_facing([base0, base1, mid1, mid0], cols[0], (0, 0, 2))
                mb.poly_facing([mid0, mid1, top1, top0], cols[(j % 2)], (0, 0, 2))
                mb.poly_facing([top0, top1, peak], cols[1 - (j % 2)], (0, 0, 2))
        # town lights
        rng = rng_for("town")
        houses = 0
        for lo, hi in TOWN_SECTORS:
            for k in range(int((hi - lo) * 0.75)):
                ang = rng.uniform(lo, hi)
                r = rng.uniform(74, 116)
                z = terrain_h(r, math.radians(ang))
                with mb.at(polar(r, ang, z), rz=face_center_rz(ang) + rng.uniform(-0.25, 0.25)):
                    P.house(mb, houses, lit_side=True)
                houses += 1
        ang = 292.0
        r = 128.0
        with mb.at(polar(r, ang, terrain_h(r, math.radians(ang))), rz=face_center_rz(ang)):
            P.pagoda(mb)

    def build_sky(self):
        mb = self.sky
        R = 420.0
        n = 32
        elevs = [-14, -2, 3, 8, 14, 22, 32, 45, 60, 75, 90]

        def tval(e):
            return max(0.0, e) / 90.0

        def p(e, j):
            a = math.tau * j / n
            ce, se = math.cos(math.radians(e)), math.sin(math.radians(e))
            return (R * ce * math.cos(a), R * ce * math.sin(a), R * se)

        for i in range(len(elevs) - 1):
            e0, e1 = elevs[i], elevs[i + 1]
            for j in range(n):
                if e1 >= 90:
                    pts = [p(e0, j), p(e0, j + 1), (0.0, 0.0, R)]
                    ts = [tval(e0), tval(e0), 1.0]
                else:
                    pts = [p(e0, j), p(e0, j + 1), p(e1, j + 1), p(e1, j)]
                    ts = [tval(e0), tval(e0), tval(e1), tval(e1)]
                mb.poly_facing(pts, ("grad", ts), (0, 0, 0))
        # stars
        rng = rng_for("stars")
        for k in range(520):
            az = rng.uniform(0, math.tau)
            el = math.radians(8 + 82 * (rng.random() ** 0.7))
            d = Vector((math.cos(el) * math.cos(az), math.cos(el) * math.sin(az), math.sin(el)))
            c = d * 405.0
            up = Vector((0, 0, 1))
            u = d.cross(up).normalized() if abs(d.z) < 0.99 else Vector((1, 0, 0))
            v = d.cross(u)
            s = rng.uniform(0.45, 1.3) * (2.2 if rng.random() < 0.05 else 1.0)
            pts = [tuple(c + (u * math.cos(t) + v * math.sin(t)) * s) for t in (0.3, 0.3 + math.tau / 3, 0.3 + 2 * math.tau / 3)]
            mb.poly_facing(pts, rng.choice(["star", "star", "star_warm", "star_blue"]), (0, 0, 0))
        # moon with halo
        az, el = math.radians(282.0), math.radians(25.0)
        d = Vector((math.cos(el) * math.cos(az), math.cos(el) * math.sin(az), math.sin(el)))
        u = d.cross(Vector((0, 0, 1))).normalized()
        v = d.cross(u)

        def disc(dist, r0, r1, col, segs=20):
            c = d * dist
            for k in range(segs):
                t0, t1 = math.tau * k / segs, math.tau * (k + 1) / segs
                o0 = c + (u * math.cos(t0) + v * math.sin(t0)) * r1
                o1 = c + (u * math.cos(t1) + v * math.sin(t1)) * r1
                if r0 <= 0:
                    mb.poly_facing([tuple(c), tuple(o0), tuple(o1)], col, (0, 0, 0))
                else:
                    i0 = c + (u * math.cos(t0) + v * math.sin(t0)) * r0
                    i1 = c + (u * math.cos(t1) + v * math.sin(t1)) * r0
                    mb.poly_facing([tuple(i0), tuple(o0), tuple(o1), tuple(i1)], col, (0, 0, 0))
        disc(398.0, 16.0, 26.0, "moon_halo2")
        disc(396.0, 10.0, 16.0, "moon_halo")
        disc(394.0, 0.0, 10.0, "moon")
        for (ox, oy, rr) in ((-3.0, 2.0, 2.2), (2.5, -3.0, 1.6), (3.5, 3.5, 1.2), (-1.0, -4.5, 1.0)):
            c = d * 392.0 + u * ox + v * oy
            for k in range(8):
                t0, t1 = math.tau * k / 8, math.tau * (k + 1) / 8
                mb.poly_facing([tuple(c), tuple(c + (u * math.cos(t0) + v * math.sin(t0)) * rr),
                                tuple(c + (u * math.cos(t1) + v * math.sin(t1)) * rr)], "moon_shade", (0, 0, 0))


TOWN_SECTORS = [(18.0, 68.0), (112.0, 160.0), (286.0, 338.0)]


def in_town(ang):
    a = ang % 360.0
    return any(lo - 4 <= a <= hi + 4 for lo, hi in TOWN_SECTORS)


# ============================================================================================
# Collision helpers
# ============================================================================================
def collision_ground():
    mb = MB()
    n = 48
    R = 66.0
    for k in range(n):
        a0, a1 = math.tau * k / n, math.tau * (k + 1) / n
        mb.poly([(0, 0, 0), (R * math.cos(a0), R * math.sin(a0), 0), (R * math.cos(a1), R * math.sin(a1), 0)], "grey")
    return mb


def collision_boundary():
    mb = MB()
    n = 64
    r0, r1, h = R_BOUNDARY, R_BOUNDARY + 0.4, 6.0
    mb.lathe([(r1, 0.0), (r1, h)], n, "grey", cap_bot=False, cap_top=False)
    mb.lathe([(r0, 0.0), (r0, h)], n, "grey", cap_bot=False, cap_top=False, inward=True)
    for k in range(n):
        a0, a1 = math.tau * k / n, math.tau * (k + 1) / n
        mb.poly([(r0 * math.cos(a0), r0 * math.sin(a0), h), (r1 * math.cos(a0), r1 * math.sin(a0), h),
                 (r1 * math.cos(a1), r1 * math.sin(a1), h), (r0 * math.cos(a1), r0 * math.sin(a1), h)], "grey")
    return mb


# ============================================================================================
# Individual prefab parts
# ============================================================================================
def part_builders():
    parts = {}
    for name, fn in P.STALLS.items():
        parts["SM_Stall_" + name] = fn
    parts["SM_Lantern"] = lambda mb: P.lantern(mb, "lantern_red")
    parts["SM_LanternRow_12m"] = P.lantern_row
    parts["SM_LanternPole"] = P.lantern_pole
    parts["SM_LanternPole_Tall"] = P.tall_pole
    parts["SM_LanternStand"] = P.lantern_stand
    parts["SM_StoneLantern"] = P.stone_lantern
    parts["SM_Yagura"] = P.yagura
    parts["SM_Torii"] = P.torii
    parts["SM_Entrance_Torii"] = P.entrance_torii
    parts["SM_Entrance_Arch"] = P.entrance_arch
    parts["SM_Nobori"] = P.nobori
    parts["SM_Fence_7m"] = P.fence_prefab
    parts["SM_Tree_Round"] = lambda mb: P.tree_round(mb, 0)
    parts["SM_Tree_Cedar"] = lambda mb: P.tree_cedar(mb, 0)
    parts["SM_Bush"] = lambda mb: P.tree_bush(mb, 0)
    return parts


# ============================================================================================
# Export
# ============================================================================================
def select_only(objs):
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]


def export_fbx(path, objs):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    select_only(objs)
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH", "EMPTY"},
        global_scale=1.0, apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True,
        use_mesh_modifiers=True, mesh_smooth_type="FACE", use_tspace=False, use_custom_props=False,
        add_leaf_bones=False, bake_anim=False, path_mode="STRIP", embed_textures=False, batch_mode="OFF",
    )


def hierarchy(ob):
    out = [ob]
    for c in ob.children:
        out += hierarchy(c)
    return out


def main():
    args = parse_args()
    assets = args["assets"]
    models = os.path.join(assets, "Models")
    parts_dir = os.path.join(models, "Parts")
    tex_dir = os.path.join(assets, "Textures")

    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.name = "Arena"
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0

    imgs = make_palette_images(tex_dir)
    mats = make_materials(imgs)
    with open(os.path.join(HERE, "palette_map.json"), "w") as f:
        json.dump(PAL.as_json(), f, indent=1, ensure_ascii=False)

    root_coll = scene.collection
    c_parts = bpy.data.collections.new("Parts")
    c_arena = bpy.data.collections.new("Arena")
    c_col = bpy.data.collections.new("Collision")
    for c in (c_parts, c_arena, c_col):
        root_coll.children.link(c)

    report = {"parts": {}, "arena": {}}

    # ---- individual parts (each at the origin while exporting)
    part_objs = []
    for name, fn in part_builders().items():
        mb = MB()
        fn(mb)
        ob = mesh_object(name, mb, mats, c_parts)
        export_fbx(os.path.join(parts_dir, name + ".fbx"), [ob])
        part_objs.append(ob)
        report["parts"][name] = {"tris": len(ob.data.polygons), "dims": [round(d, 3) for d in ob.dimensions]}

    # ---- arena
    arena = Arena()
    arena.build()
    root = empty("Arena", c_arena, size=2.0)
    objs = []
    objs.append(mesh_object("Arena_Ground", arena.ground, mats, c_arena))
    for i, ch in enumerate(arena.chunks):
        objs.append(mesh_object(f"Arena_Sector_{i:02d}", ch, mats, c_arena))
    objs.append(mesh_object("Arena_OverheadLanterns", arena.overhead, mats, c_arena))
    objs.append(mesh_object("Arena_Backdrop", arena.backdrop, mats, c_arena))
    sky = mesh_object("Arena_Sky", arena.sky, mats, c_arena)
    objs.append(sky)
    for o in objs:
        o.parent = root
    # markers sit directly under the root: the FBX exporter mis-rotates empties nested two levels deep
    for name, loc, rz in arena.markers:
        empty(name, c_arena, loc, rz, parent=root)
    export_fbx(os.path.join(models, "SM_Arena_Full.fbx"), hierarchy(root))

    # separate pieces for people who want to place ground / backdrop / sky themselves
    for ob, name in ((objs[0], "SM_Arena_Ground"), (objs[-2], "SM_Arena_Backdrop"), (sky, "SM_Arena_SkyDome")):
        ob.parent = None
        export_fbx(os.path.join(parts_dir, name + ".fbx"), [ob])
        ob.parent = root
        report["parts"][name] = {"tris": len(ob.data.polygons), "dims": [round(d, 3) for d in ob.dimensions]}

    # ---- collision
    col_root = empty("Arena_Collision", c_col, size=2.0)
    cg = mesh_object("COL_Ground", collision_ground(), mats, c_col, with_materials=False)
    cp = mesh_object("COL_Props", arena.col, mats, c_col, with_materials=False)
    cb = mesh_object("COL_PlayerBoundary", collision_boundary(), mats, c_col, with_materials=False)
    for o in (cg, cp, cb):
        o.parent = col_root
    export_fbx(os.path.join(models, "SM_Arena_Collision.fbx"), hierarchy(col_root))

    for o in objs:
        report["arena"][o.name] = {"tris": len(o.data.polygons), "verts": len(o.data.vertices), "materials": [m.name for m in o.data.materials]}
    report["arena_total_tris"] = sum(v["tris"] for v in report["arena"].values())
    report["stalls"] = arena.stall_slots
    report["gates"] = arena.gate_info
    report["markers"] = [m[0] for m in arena.markers]
    report["preview_lights"] = [[list(map(lambda v: round(v, 3), p)), k, w] for p, k, w in arena.lights]

    # ---- parts lineup scene for preview renders (objects are moved, FBX already written)
    lineup = bpy.data.scenes.new("PartsLineup")
    lineup.collection.children.link(c_parts)
    root_coll.children.unlink(c_parts)
    x = 0.0
    for ob in part_objs:
        w = ob.dimensions.x
        ob.location = (x + w / 2, 0, 0)
        x += w + 1.2
    c_col.hide_render = True
    c_col.hide_viewport = True

    os.makedirs(os.path.dirname(args["blend"]), exist_ok=True)
    for img in imgs.values():
        img.filepath = bpy.path.relpath(img.filepath, start=os.path.dirname(args["blend"])) if args["blend"].startswith(REPO) else img.filepath
    bpy.ops.wm.save_as_mainfile(filepath=args["blend"], compress=True)
    with open(os.path.join(HERE, "build_report.json"), "w") as f:
        json.dump(report, f, indent=1)
    print("BUILD_OK", json.dumps({"arena_tris": report["arena_total_tris"], "parts": len(report["parts"])}))


if __name__ == "__main__":
    main()

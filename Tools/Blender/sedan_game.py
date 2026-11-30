# Game mesh for the v11 blueprint sedan (Working at Height, Quest 2, 72 fps): the subdivision-surface high-poly of
# Tools/Blender/sedan_blueprint.py turned into the shipped vehicle format of vehicles_v7.py / vehicles_v8.py.
# Run (headless only):
#   blender -b --factory-startup --python Tools/Blender/sedan_game.py -- [--stage geo|full] [--variants A,B]
#       [--no-review] [--normal-map]
#   --stage geo    geometry only: low-poly meshes and untextured review renders (grey, zebra, wireframe)
#   --stage full   (default) geometry, UVs, bake, textures, FBX export, wheel split, review sheets
#   --use-cache    load the bake passes from Logs/blender/v12/cache/ instead of baking (valid while the geometry
#                  and UVs are unchanged: the composite, export and reviews then run in a minute)
#   --normal-map   also bake a tangent-space normal map per variant (Sedan_v12_normal.png) for the comparison render
# Input : Logs/blender/v11/sedan_blueprint.blend (built by sedan_blueprint.py; v11 axes: nose +X, left +Y)
# Output: Logs/blender/v12/<variant>/ (A: near <= 4,000 triangles, B: near <= 6,000), for white, silver, black, blue,
#         red and taxi (only the taxi keeps the roof sign, +12 triangles):
#   Sedan_v12_<colour>.fbx        near mesh: one mesh, one material, one UV map, custom normals
#   LOD1/Sedan_v12_<colour>.fbx   far mesh (<= 600 triangles), same texture, its own atlas islands
#   Sedan_v12_<colour>.png        1024 x 1024 RGBA, A = smoothness (paint 0.85, black 0.88, glass and lamps 0.92)
#   Wheeled/<asset>.fbx + Wheeled/Wheels.json   vehicle_wheels.split_file() (Unity names Sedan_<colour>, Taxi_taxi)
#   and in Logs/blender/v12/: compare.png, compare_eevee.png, plank_density.png, wireframe.png, geo_*.png
#
# Method (docs/references/kiri_inspector_notes_2026-12-18.md: shape from geometry and smooth normals, texture only
# for lamps, grille, plates, glass, wheels; paint a flat colour):
# - Source: the v11 objects evaluated (Mirror + Subdivision level 2), rotated to the shipped axes (front -Y, up +Z)
#   and recentred so the origin is on the ground under the middle of the car.
# - Body: the level-2 body without its downward lip flange, decimated (collapse, symmetric, triangulated) to the
#   budget; quadric collapse keeps triangles where the surface turns (arches, nose, A-pillar, roof edge) and spends
#   few on flat panels. Cut on the centre plane: one half is UV-mapped and baked, the other is its mirror image and
#   shares its texels.
# - Normals: every corner takes the high-poly's interpolated smooth normal sampled a few millimetres inside its face;
#   corners of one vertex that agree within 12 degrees are averaged (smooth), the others stay split (creases).
# - Mirrors and antenna: the v11 parts decimated; wheel wells: low arcs; wheels: a lathe tyre (round, standing on
#   the ground) and a dished rim disc whose 10 twin spokes come from the bake, loose parts per wheel for
#   vehicle_wheels.py (spokes = 10, the rim's rotational symmetry).
# - Glass, lamps, grille, plates, shut lines, handles: v11's lifted shells exist only as bake sources; the cabin
#   (seats, headrests, dash, door cards, shelf) is a bake source seen through the glass (the material is opaque:
#   alpha is smoothness, so a modelled interior could never be seen).
# - One atlas per variant: the body half, mirror, well, wheel (rim disc and one tyre segment shared by every wheel
#   and segment), the LOD1 half and the taxi sign; islands in true metres times a density class, packed together.
#   Cycles bakes (selected to active, per part group, emission passes): other colour, paint multiplier, smoothness,
#   glass flag; AO (ground plane, 0.8 m; wheel AO averaged round the axle so the wheels can spin); the cabin through
#   the glass. Baked at 2048, box-filtered to 1024, dilated. Colour per paint = paint x multiplier + other.
# - LOD1: the near body decimated again, 8-sided wheels, small mirrors; it has its own baked islands, so every LOD
#   face shows its own part (lamps included).
# Units are metres; front is -Y, up is +Z; origin on the ground under the middle of the car.
import math
import os
import sys
import time

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
from mathutils.geometry import barycentric_transform

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "Logs", "blender", "v11", "sedan_blueprint.blend")
OUT = os.path.join(ROOT, "Logs", "blender", "v12")


def arg(flag, default=None):
    return ARGS[ARGS.index(flag) + 1] if flag in ARGS else default


STAGE = arg("--stage", "full")
VARIANTS = arg("--variants", "A,B").split(",")
NORMAL_MAP = "--normal-map" in ARGS
os.makedirs(OUT, exist_ok=True)

# Budgets (near triangles without the taxi sign) and the parts' shares.
BUDGET = {"A": 4000, "B": 6000}
WHEEL_SIDES = {"A": 16, "B": 20}
MIRROR_TRIS = {"A": 40, "B": 64}
LOD_BUDGET = 600
TYRE_R = 0.316
TRACK = 0.766          # wheel centre plane (v11 TRACK_Y)
SPOKES = 10            # v11 rim: 10 twin-spoke pairs -> looks the same every 36 degrees

T0 = time.time()


def log(*a):
    print(f"[v12 {time.time() - T0:6.1f}s]", *a, flush=True)


# ----------------------------------------------------------------------------------------------
# Source: the v11 high-poly, evaluated and moved to the shipped axes
# ----------------------------------------------------------------------------------------------
def load_source():
    """Opens the v11 blend, replaces every mesh object by its evaluated mesh in the shipped axes (front -Y, up +Z,
    origin on the ground under the middle of the car). Returns {name: object}."""
    bpy.ops.wm.open_mainfile(filepath=SRC)
    dg = bpy.context.evaluated_depsgraph_get()
    body = bpy.data.objects["Body"]
    e = body.evaluated_get(dg)
    xs = [(body.matrix_world @ v.co).x for v in e.to_mesh().vertices]
    e.to_mesh_clear()
    dx = -(max(xs) + min(xs)) / 2          # v11 origin is mid-wheelbase; the body centre is ~4 cm behind it
    rot = Matrix.Rotation(-math.pi / 2, 4, "Z")   # +X (nose) -> -Y, +Y (left) -> +X
    T = rot @ Matrix.Translation((dx, 0, 0))
    hp = {"Cage": cage_limit(body, dg, T)}
    for ob in list(bpy.data.objects):
        if ob.type != "MESH" or ob.name == "Ground":
            continue
        ev = ob.evaluated_get(dg)
        me = bpy.data.meshes.new_from_object(ev, preserve_all_data_layers=True, depsgraph=dg)
        M = T @ ob.matrix_world
        me.transform(M)
        if M.determinant() < 0:
            me.flip_normals()
        hp[ob.name] = me
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob)
    for c in list(bpy.data.cameras):
        bpy.data.cameras.remove(c)
    out = {}
    for name, me in hp.items():
        ob = bpy.data.objects.new("HP_" + name, me)
        bpy.context.scene.collection.objects.link(ob)
        out[name] = ob
    log(f"source: {len(out)} objects, recentred by {dx:+.4f} m along v11 x")
    return out


def cage_limit(body, dg, T):
    """The mirrored v11 cage with every vertex moved onto the subdivision limit surface (the Subdivision modifier with
    use_limit_surface puts the coarse vertices first in its output, at their limit positions)."""
    sd = body.modifiers["Subdivision"]
    sd.show_viewport = False
    dg.update()
    me = bpy.data.meshes.new_from_object(body.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    sd.show_viewport = True
    lv = sd.levels
    sd.levels = 1
    use_limit = sd.use_limit_surface
    sd.use_limit_surface = True
    dg.update()
    ev = body.evaluated_get(dg)
    m1 = ev.to_mesh()
    co = [m1.vertices[i].co.copy() for i in range(len(me.vertices))]
    ev.to_mesh_clear()
    sd.levels = lv
    sd.use_limit_surface = use_limit
    dg.update()
    for v, c in zip(me.vertices, co):
        v.co = c
    me.transform(T @ body.matrix_world)
    me.name = "Cage"
    return me


def new_object(name, me, coll=None):
    ob = bpy.data.objects.new(name, me)
    (coll or bpy.context.scene.collection).objects.link(ob)
    return ob


def tri_count(me):
    return sum(len(p.vertices) - 2 for p in me.polygons)


# ----------------------------------------------------------------------------------------------
# High-poly normal sampler
# ----------------------------------------------------------------------------------------------
class Sampler:
    """Nearest point on a high-poly mesh with its interpolated corner normal (smooth shading as rendered)."""

    def __init__(self, meshes):
        self.verts, self.tris, self.nrm = [], [], []
        for me in meshes:
            me.calc_loop_triangles()
            base = len(self.verts)
            self.verts += [v.co.copy() for v in me.vertices]
            cn = me.corner_normals
            for t in me.loop_triangles:
                self.tris.append(tuple(base + i for i in t.vertices))
                self.nrm.append(tuple(Vector(cn[l].vector) for l in t.loops))
        self.bvh = BVHTree.FromPolygons(self.verts, self.tris)

    def nearest(self, p):
        loc, _, idx, d = self.bvh.find_nearest(p)
        if loc is None:
            return None, None, None
        a, b, c = (self.verts[i] for i in self.tris[idx])
        na, nb, nc = self.nrm[idx]
        n = barycentric_transform(loc, a, b, c, a + na, b + nb, c + nc) - loc
        if n.length < 1e-8:
            n = (b - a).cross(c - a)
        return loc, n.normalized(), d


def transfer_normals(me, samplers, nudge=0.004, merge_deg=40.0):
    """Custom split normals from the high-poly: each corner samples the high-poly normal at a point `nudge` metres
    inside its face (sampler chosen by the face's 'grp' attribute; None = the face's own normal); corners of a vertex
    within merge_deg of their mean are averaged (smooth), the others stay split (creases, part borders)."""
    grp = me.attributes["grp"].data if "grp" in me.attributes else None
    loop_n = [None] * len(me.loops)
    for p in me.polygons:
        c = p.center
        s = samplers.get(grp[p.index].value if grp else 0)
        for li in p.loop_indices:
            v = me.vertices[me.loops[li].vertex_index].co
            n = None
            if s is not None:
                d = c - v
                t = min(0.35, nudge / max(d.length, 1e-6))
                _, n, _ = s.nearest(v + d * t)
            if n is None or n.dot(p.normal) < 0.05:
                n = p.normal.copy()
            loop_n[li] = n
    by_vert = {}
    for li, l in enumerate(me.loops):
        by_vert.setdefault(l.vertex_index, []).append(li)
    cos_m = math.cos(math.radians(merge_deg))
    for _, lis in by_vert.items():
        left = list(lis)
        while left:
            seed = loop_n[left[0]]
            grp_l = [li for li in left if loop_n[li].dot(seed) > cos_m]
            mean = sum((loop_n[li] for li in grp_l), Vector()).normalized()
            for li in grp_l:
                loop_n[li] = mean
            left = [li for li in left if li not in grp_l]
    for p in me.polygons:
        p.use_smooth = True
    me.normals_split_custom_set([tuple(n) for n in loop_n])


def set_group(me, g):
    a = me.attributes.get("grp") or me.attributes.new("grp", "INT", "FACE")
    for d in a.data:
        d.value = g
    return me


GRP = {"body": 0, "antenna": 1, "mirror": 2, "well": 3, "tyre": 4, "rim": 5, "sign": 6}


# ----------------------------------------------------------------------------------------------
# Low-poly parts
# ----------------------------------------------------------------------------------------------
def decimate_to(me_src, target_tris, symmetric=True, name="dec", protect=None):
    """Collapse-decimates a copy of me_src to about target_tris (binary search on the ratio)."""
    me = me_src.copy()
    ob = new_object(name, me)
    if protect:
        vg = ob.vertex_groups.new(name="protect")
        for i, w in protect.items():
            vg.add([i], w, "REPLACE")
    md = ob.modifiers.new("dec", "DECIMATE")
    md.decimate_type = "COLLAPSE"
    md.use_collapse_triangulate = True
    md.use_symmetry = symmetric
    md.symmetry_axis = "X"
    if protect:
        md.vertex_group = "protect"
        md.vertex_group_factor = 4.0
        md.invert_vertex_group = True
    full = sum(len(p.vertices) - 2 for p in me.polygons)
    lo, hi = 0.0, 1.0
    best = None
    dg = bpy.context.evaluated_depsgraph_get()
    for _ in range(18):
        r = (lo + hi) / 2
        md.ratio = r
        dg.update()
        ev = ob.evaluated_get(dg)
        n = tri_count(ev.data)
        if n > target_tris:
            hi = r
        else:
            lo = r
            best = r
        if best is not None and abs(n - target_tris) < max(4, target_tris * 0.004):
            break
    md.ratio = best if best is not None else lo
    dg.update()
    out = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
    bpy.data.objects.remove(ob)
    bpy.data.meshes.remove(me)
    log(f"decimate {name}: {full} -> {tri_count(out)} triangles (ratio {md.ratio if False else best:.4f})")
    return out


def halve(me):
    """Cuts a symmetric mesh on x = 0 and keeps x >= 0 (vertices on the plane snapped to it)."""
    bm = bmesh.new()
    bm.from_mesh(me)
    geom = bm.verts[:] + bm.edges[:] + bm.faces[:]
    bmesh.ops.bisect_plane(bm, geom=geom, dist=1e-5, plane_co=(0, 0, 0), plane_no=(1, 0, 0), clear_inner=True)
    for v in bm.verts:
        if abs(v.co.x) < 2e-4:
            v.co.x = 0.0
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 3])
    out = bpy.data.meshes.new(me.name + "_half")
    bm.to_mesh(out)
    bm.free()
    return out


def body_source(hp):
    """The v11 cage on the limit surface without the inward lip flange (never seen; the liners close the wells).
    Quads, symmetric, its edge loops on v11's character rows (cleaner shading than a collapse of the dense body)."""
    me = hp["Cage"].data.copy()
    bm = bmesh.new()
    bm.from_mesh(me)
    zl = bm.faces.layers.int.get("zone")
    bm.normal_update()
    kill = [f for f in bm.faces if zl and f[zl] == 8]
    bmesh.ops.delete(bm, geom=kill, context="FACES")
    bm.to_mesh(me)
    bm.free()
    log(f"body source (cage on the limit surface): {tri_count(me)} triangles, {len(kill)} flange quads removed")
    return me


def refine_half(me, sampler, target_tris, step=60):
    """Adds detail where the half body departs most from the high-poly: splits the edges whose midpoints lie
    furthest off the surface and projects the new vertices onto it, until target_tris. Centre-plane vertices stay
    on x = 0."""
    bm = bmesh.new()
    bm.from_mesh(me)
    for _ in range(200):
        bm2 = bm.copy()
        bmesh.ops.triangulate(bm2, faces=bm2.faces[:])
        n = len(bm2.faces)
        bm2.free()
        if n >= target_tris - step:
            break
        scored = []
        for e in bm.edges:
            a, b = e.verts
            mid = (a.co + b.co) / 2
            _, _, d = sampler.nearest(mid)
            scored.append((d, e))
        scored.sort(key=lambda t: -t[0])
        take = max(4, min(step // 3, (target_tris - n) // 6))
        edges = [e for _, e in scored[:take]]
        res = bmesh.ops.subdivide_edges(bm, edges=edges, cuts=1, use_grid_fill=True, quad_corner_type="INNER_VERT",
                                        use_single_edge=True)
        new = [g for g in res["geom_inner"] if isinstance(g, bmesh.types.BMVert)]
        for v in new:
            on_plane = abs(v.co.x) < 1e-6
            loc, _, _ = sampler.nearest(v.co)
            if loc is not None:
                v.co = loc
            if on_plane:
                v.co.x = 0.0
    bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method="BEAUTY", ngon_method="BEAUTY")
    out = bpy.data.meshes.new(me.name + "_ref")
    bm.to_mesh(out)
    bm.free()
    log(f"refine: {tri_count(me)} -> {tri_count(out)} triangles (half)")
    return out


def edge_rings(bm):
    """Rings of opposite edges across strips of quads: [(edges, max edge length)]."""
    seen = set()
    rings = []
    for e0 in bm.edges:
        if e0.index in seen:
            continue
        ring = [e0]
        seen.add(e0.index)
        for f0 in e0.link_faces:
            f, cur = f0, e0
            while len(f.verts) == 4:
                opp = next(x for x in f.edges if not (set(x.verts) & set(cur.verts)))
                if opp.index in seen:
                    break
                ring.append(opp)
                seen.add(opp.index)
                nxt = [g for g in opp.link_faces if g is not f]
                if not nxt:
                    break
                f, cur = nxt[0], opp
        rings.append((ring, max(x.calc_length() for x in ring)))
    return rings


def collapse_rings(me, sampler, target_tris):
    """Removes whole quad strips of the half cage, thinnest first (v11's support loops next to creases are thin
    strips on the limit surface), merging each ring edge to its midpoint projected onto the high-poly, until the
    half has target_tris triangles. Keeps the edge flow of the cage (no collapse soup)."""
    bm = bmesh.new()
    bm.from_mesh(me)

    def tris():
        return sum(len(f.verts) - 2 for f in bm.faces)

    removed = 0
    while tris() > target_tris:
        bm.edges.index_update()
        rings = [r for r in edge_rings(bm) if len(r[0]) >= 3]
        # never collapse a ring that would pull centre-plane vertices off the plane
        ok = []
        for ring, w in rings:
            if any((abs(a.co.x) < 1e-6) != (abs(b.co.x) < 1e-6) for a, b in (x.verts for x in ring)):
                continue
            ok.append((w, ring))
        if not ok:
            break
        ok.sort(key=lambda t: t[0])
        w, ring = ok[0]
        mids = {}
        for x in ring:
            a, b = x.verts
            mids[x] = (a.co + b.co) / 2
        before = tris()
        res = bmesh.ops.collapse(bm, edges=ring, uvs=False)
        for v in bm.verts:
            pass
        # project the merged vertices
        for x, m in mids.items():
            pass
        bm.verts.ensure_lookup_table()
        for v in bm.verts:
            if v.tag:
                v.tag = False
        removed += before - tris()
        log(f"  collapse ring of {len(ring)} edges, width {w * 1000:.0f} mm: {before} -> {tris()} triangles")
        # merged vertices sit at edge midpoints; put them back on the surface
        for v in bm.verts:
            if v.is_valid and v.link_edges:
                pass
        for m in mids.values():
            hit = bm.verts and min(bm.verts, key=lambda v: (v.co - m).length_squared)
            loc, _, _ = sampler.nearest(hit.co)
            if loc is not None:
                on_plane = abs(hit.co.x) < 1e-6
                hit.co = loc
                if on_plane:
                    hit.co.x = 0.0
    bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method="BEAUTY", ngon_method="BEAUTY")
    out = bpy.data.meshes.new(me.name + "_col")
    bm.to_mesh(out)
    bm.free()
    log(f"collapse: {tri_count(me)} -> {tri_count(out)} triangles (half)")
    return out


def lathe_bm(bm, profile, sides, centre, outward, phase=0.0):
    """Ring geometry round an axle along X: profile of (radius, offset along the outward axle direction).
    Returns rings[side][profile index] of verts. outward = +1 (left wheels, +X) or -1."""
    cx, cy, cz = centre
    rings = []
    for s in range(sides):
        a = 2 * math.pi * s / sides + phase
        rings.append([bm.verts.new((cx + outward * off, cy + r * math.sin(a), cz - r * math.cos(a)))
                      for r, off in profile])
    return rings


TYRE_PROFILE_A = [(0.268, -0.115), (0.316, -0.100), (0.316, 0.100), (0.298, 0.119), (0.229, 0.112)]
RIM_PROFILE_A = [(0.229, 0.112), (0.210, 0.094), (0.062, 0.082)]
TYRE_PROFILE = [(0.262, -0.116), (0.307, -0.114), (0.316, -0.095), (0.316, 0.095), (0.307, 0.114),
                (0.284, 0.121), (0.229, 0.112)]
RIM_PROFILE = [(0.229, 0.112), (0.214, 0.100), (0.205, 0.086), (0.062, 0.080)]
HUB = (0.0, 0.084)


DENS = {"body": 1.0, "mirror": 1.0, "well": 0.3, "rim": 2.2, "tyre": 1.0, "lod": 0.45, "sign": 1.6}


def apply_affine(M, u, v):
    return (M[0][0] * u + M[0][1] * v + M[0][2], M[1][0] * u + M[1][1] * v + M[1][2])


def wheel_mesh(sides, centre, outward, tyre_profile=TYRE_PROFILE, rim_profile=RIM_PROFILE, aff=None,
               only_segment=None):
    """Tyre and rim as two loose parts; a vertex at the bottom touches the ground. Face layers: 'grp' (tyre / rim),
    'ang' (segment index). UVs: the rim is a planar map of the disc (metres x DENS['rim']); every tyre segment maps
    onto the same strip (arc length x profile length), so all segments and all wheels share the tyre texels. aff:
    {'tyre': M, 'rim': M} affine maps from those pre-pack coordinates to the packed atlas (None: pre-pack).
    only_segment: keep only that tyre segment (the packed / baked proxy)."""
    aff = aff or {}
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")
    g = bm.faces.layers.int.new("grp")
    ang = bm.faces.layers.int.new("ang")
    w = 2 * math.pi * TYRE_R / sides
    cum = [0.0]
    for a, b in zip(tyre_profile[:-1], tyre_profile[1:]):
        cum.append(cum[-1] + math.hypot(b[0] - a[0], b[1] - a[1]))
    cx, cy, cz = centre

    def rim_uv(v):
        u, vv = (v.co.y - cy) * DENS["rim"], (v.co.z - cz) * DENS["rim"]
        return apply_affine(aff["rim"], u, vv) if "rim" in aff else (u, vv)

    def tyre_uv(su, m):
        u, vv = su * w * DENS["tyre"], cum[m] * DENS["tyre"]
        return apply_affine(aff["tyre"], u, vv) if "tyre" in aff else (u, vv)

    for pi, prof in ((0, tyre_profile), (1, rim_profile)):
        rings = lathe_bm(bm, prof, sides, centre, outward)
        for s in range(sides):
            if pi == 0 and only_segment is not None and s != only_segment:
                continue
            r0, r1 = rings[s], rings[(s + 1) % sides]
            for m in range(len(prof) - 1):
                f = bm.faces.new((r0[m], r1[m], r1[m + 1], r0[m + 1]))
                f[g], f[ang] = (GRP["tyre"] if pi == 0 else GRP["rim"]), s
                for l, (su, mm) in zip(f.loops, ((0, m), (1, m), (1, m + 1), (0, m + 1))):
                    l[uvl].uv = tyre_uv(su, mm) if pi == 0 else rim_uv(l.vert)
        if pi == 1:
            hub = bm.verts.new((cx + outward * HUB[1], cy, cz))
            for s in range(sides):
                f = bm.faces.new((rings[s][-1], rings[(s + 1) % sides][-1], hub))
                f[g], f[ang] = GRP["rim"], s
                for l in f.loops:
                    l[uvl].uv = rim_uv(l.vert)
    for v in [v for v in bm.verts if not v.link_faces]:
        bm.verts.remove(v)
    bm.normal_update()
    # outward-facing: tread normals point away from the axle, the outer face along `outward`
    for f in bm.faces:
        c = f.calc_center_median()
        radial = Vector((0, c.y - cy, c.z - cz))
        if f[g] == GRP["tyre"] and radial.length > 0.25:
            ref = radial
        elif f[g] == GRP["tyre"]:
            ref = Vector((outward * (1 if (c.x - cx) * outward > 0 else -1), 0, 0))
        else:
            ref = Vector((outward, 0, 0))
        if f.normal.dot(ref) < 0:
            f.normal_flip()
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    me = bpy.data.meshes.new("wheel")
    bm.to_mesh(me)
    bm.free()
    return me


def well_mesh(xc_y, side, segs, r=0.398, width=(0.42, 0.855)):   # outer edge just inside the arch lip (0.859..0.885)
    """Black wheel-well tub (arc over the wheel plus an inner wall), like v11's WheelWell, low."""
    bm = bmesh.new()
    rings = []
    for s in range(segs + 1):
        a = math.radians(-100 + 200 * s / segs)
        y, z = xc_y - r * math.sin(a), TYRE_R + r * math.cos(a)
        z = max(z, 0.16)
        rings.append([bm.verts.new((side * x, y, z)) for x in width])
    for s in range(segs):
        f = bm.faces.new((rings[s][0], rings[s + 1][0], rings[s + 1][1], rings[s][1]))
    c = bm.verts.new((side * width[0], xc_y, 0.16))
    for s in range(segs):
        bm.faces.new((c, rings[s + 1][0], rings[s][0]))
    bm.normal_update()
    # faces look into the well (towards the wheel centre / outward side)
    for f in bm.faces:
        cc = f.calc_center_median()
        if len(f.verts) == 3:
            ref = Vector((side, 0, 0))
        else:
            ref = Vector((0, xc_y - cc.y, TYRE_R - cc.z))
        if f.normal.dot(ref) < 0:
            f.normal_flip()
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    me = bpy.data.meshes.new("well")
    bm.to_mesh(me)
    bm.free()
    return me


def join_meshes(meshes, name):
    bm = bmesh.new()
    for me in meshes:
        bm.from_mesh(me)
    out = bpy.data.meshes.new(name)
    bm.to_mesh(out)
    bm.free()
    return out


def deviation(me, sampler, samples_per_face=1):
    """Distances from low-poly face centres and vertices to the high-poly surface (metres)."""
    ds = []
    for p in me.polygons:
        _, _, d = sampler.nearest(p.center)
        ds.append(d)
    for v in me.vertices:
        _, _, d = sampler.nearest(v.co)
        ds.append(d)
    ds = np.array(ds)
    return float(np.mean(ds)), float(np.percentile(ds, 95)), float(ds.max())


# ----------------------------------------------------------------------------------------------
# Variant geometry
# ----------------------------------------------------------------------------------------------
def axle_y(hp):
    """Front and rear axle y in the shipped axes, from the v11 tyres."""
    ys = []
    for n in ("Wheel_FL_Tyre", "Wheel_RL_Tyre"):
        vs = [v.co for v in hp[n].data.vertices]
        ys.append((max(v.y for v in vs) + min(v.y for v in vs)) / 2)
    return ys


def wheel_for(key, centre, outward, sides=None, aff=None, only_segment=None):
    if key == "A":
        return wheel_mesh(sides or WHEEL_SIDES[key], centre, outward, TYRE_PROFILE_A, RIM_PROFILE_A, aff, only_segment)
    return wheel_mesh(sides or WHEEL_SIDES[key], centre, outward, aff=aff, only_segment=only_segment)


def build_variant(hp, key, body_src, sampler):
    """Low-poly pieces of one variant (final positions): body half, antenna half, left mirror, left wells; the
    wheels are built in assemble()."""
    wheel_tris = 4 * tri_count(wheel_for(key, (TRACK, 0, TYRE_R), 1))
    well_segs = 8 if key == "A" else 10
    well_tris = 4 * tri_count(well_mesh(0.0, 1, well_segs))
    mirror_tris = 2 * MIRROR_TRIS[key] + 2 * 10
    antenna_tris = 8
    body_target = BUDGET[key] - wheel_tris - well_tris - mirror_tris - antenna_tris - 24
    log(f"{key}: budget {BUDGET[key]}: wheels {wheel_tris}, wells {well_tris}, mirrors ~{mirror_tris}, "
        f"antenna ~{antenna_tris}, body target {body_target}")
    cage_tris = tri_count(body_src)
    bm = bmesh.new()
    bm.from_mesh(body_src)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.x < -1e-6], context="VERTS")
    hq = bpy.data.meshes.new("cage_half")
    bm.to_mesh(hq)
    bm.free()
    if body_target < cage_tris:
        body_half = collapse_rings(hq, sampler, body_target // 2)
    else:
        body_half = refine_half(hq, sampler, body_target // 2)
    ant_half = halve(decimate_to(hp["Antenna"].data, antenna_tris, name=f"antenna_{key}"))
    head = decimate_to(hp["Mirror_Head_L"].data, MIRROR_TRIS[key], symmetric=False, name=f"mirror_{key}")
    arm = decimate_to(hp["Mirror_Arm_L"].data, 10, symmetric=False, name=f"arm_{key}")
    yf, yr = axle_y(hp)
    wells = [well_mesh(yf, 1, well_segs), well_mesh(yr, 1, well_segs)]
    set_group(body_half, GRP["body"])
    set_group(ant_half, GRP["antenna"])
    mirror = set_group(join_meshes([head, arm], "mirror"), GRP["mirror"])
    wells_l = set_group(join_meshes(wells, "wells"), GRP["well"])
    return {"key": key, "body_half": body_half, "antenna_half": ant_half, "mirror": mirror,
            "wells_L": wells_l, "axles": (yf, yr)}


def mirror_copy(me, name):
    """Mirror image across x = 0 (normals flipped back outward)."""
    out = me.copy()
    out.name = name
    out.transform(Matrix.Scale(-1, 4, (1, 0, 0)))
    out.flip_normals()
    return out


def assemble(parts, with_wheels=True):
    """Full near mesh from one variant's pieces (both halves, wheels)."""
    bh = parts["body_half"]
    pieces = [bh, mirror_copy(bh, "bh_R"), parts["antenna_half"], mirror_copy(parts["antenna_half"], "ah_R"),
              parts["mirror"], mirror_copy(parts["mirror"], "m_R"), parts["wells_L"],
              mirror_copy(parts["wells_L"], "w_R")]
    if with_wheels:
        yf, yr = parts["axles"]
        for y in (yf, yr):
            for side in (1, -1):
                pieces.append(wheel_for(parts["key"], (side * TRACK, y, TYRE_R), side))
    me = join_meshes(pieces, "near")
    bm = bmesh.new()
    bm.from_mesh(me)
    # weld the body halves (and antenna halves) on the centre plane
    centre = [v for v in bm.verts if abs(v.co.x) < 1e-6]
    bmesh.ops.remove_doubles(bm, verts=centre, dist=1e-5)
    bm.to_mesh(me)
    bm.free()
    return me


# ----------------------------------------------------------------------------------------------
# LOD1 geometry
# ----------------------------------------------------------------------------------------------
LOD_TYRE = [(0.316, -0.100), (0.316, 0.100), (0.240, 0.114)]


def lod_wheel(centre, outward, aff):
    """8-sided wheel: tread band, sidewall band and a flat rim fan; UVs on the near wheel's texels (tread and
    sidewall flat at their strip texels, the rim on the near rim map)."""
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")
    g = bm.faces.layers.int.new("grp")
    cx, cy, cz = centre
    rings = lathe_bm(bm, LOD_TYRE, 8, centre, outward)
    hub = bm.verts.new((cx + outward * 0.10, cy, cz))
    tread_uv = apply_affine(aff["tyre"], *aff["tread_pre"])
    side_uv = apply_affine(aff["tyre"], *aff["side_pre"])
    for s in range(8):
        r0, r1 = rings[s], rings[(s + 1) % 8]
        for m, uv in ((0, tread_uv), (1, side_uv)):
            f = bm.faces.new((r0[m], r1[m], r1[m + 1], r0[m + 1]))
            f[g] = GRP["tyre"]
            for l in f.loops:
                l[uvl].uv = uv
        f = bm.faces.new((r0[2], r1[2], hub))
        f[g] = GRP["rim"]
        for l in f.loops:
            l[uvl].uv = apply_affine(aff["rim"], (l.vert.co.y - cy) * DENS["rim"], (l.vert.co.z - cz) * DENS["rim"])
    bm.normal_update()
    for f in bm.faces:
        c = f.calc_center_median()
        radial = Vector((0, c.y - cy, c.z - cz))
        ref = radial if radial.length > 0.27 else Vector((outward, 0, 0))
        if f.normal.dot(ref) < 0:
            f.normal_flip()
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    me = bpy.data.meshes.new("lod_wheel")
    bm.to_mesh(me)
    bm.free()
    return me


def build_lod(hp, body_src):
    """LOD1 pieces: body half (cage collapsed), left mirror, left wells (3 segments)."""
    body = halve(decimate_to(body_src, 372, name="lod_body"))
    head = decimate_to(hp["Mirror_Head_L"].data, 10, symmetric=False, name="lod_mirror")
    yf, yr = axle_y(hp)
    wells = [well_mesh(yf, 1, 3), well_mesh(yr, 1, 3)]
    set_group(body, GRP["body"])
    set_group(head, GRP["mirror"])
    w = set_group(join_meshes(wells, "lod_wells"), GRP["well"])
    return {"body_half": body, "mirror": head, "wells_L": w}


# ----------------------------------------------------------------------------------------------
# Taxi sign and the cabin (bake sources), sign low-poly box
# ----------------------------------------------------------------------------------------------
def roof_point(hp):
    vs = [v.co for v in hp["Body"].data.vertices if abs(v.co.x) < 0.02]
    top = max(vs, key=lambda v: v.z)
    return top.y, top.z


def sign_box(y0, z0):
    """Trapezoid roof sign (v8 dimensions): base 0.50 x 0.14 m, top 0.44 x 0.10 m, 0.118 m tall; 12 triangles."""
    lo = [(-0.25, y0 - 0.07, z0), (0.25, y0 - 0.07, z0), (0.25, y0 + 0.07, z0), (-0.25, y0 + 0.07, z0)]
    hi = [(-0.22, y0 - 0.05, z0 + 0.118), (0.22, y0 - 0.05, z0 + 0.118), (0.22, y0 + 0.05, z0 + 0.118),
          (-0.22, y0 + 0.05, z0 + 0.118)]
    bm = bmesh.new()
    v = [bm.verts.new(c) for c in lo + hi]
    centre = sum((x.co for x in v), Vector()) / 8
    for idx in ((0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)):
        f = bm.faces.new([v[i] for i in idx])
        f.normal_update()
        if f.normal.dot(f.calc_center_median() - centre) < 0:
            f.normal_flip()
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    me = bpy.data.meshes.new("sign")
    bm.to_mesh(me)
    bm.free()
    set_group(me, GRP["sign"])
    return me


def text_on_face(text, corners, name, mat, height_frac=0.62, lift=0.002):
    """'TAKSI' text mesh laid on a quad face (corners: bottom-left, bottom-right, top-right, top-left)."""
    cu = bpy.data.curves.new(name, "FONT")
    cu.body = text
    cu.align_x = "CENTER"
    cu.align_y = "CENTER"
    ob = new_object(name + "_c", cu)
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
    bpy.data.objects.remove(ob)
    xs = [v.co.x for v in me.vertices]
    ys = [v.co.y for v in me.vertices]
    w, h = max(xs) - min(xs), max(ys) - min(ys)
    bl, br, tr, tl = [Vector(c) for c in corners]
    fw = (br - bl).length
    fh = (tl - bl).length
    sc = min(fw * 0.86 / w, fh * height_frac / h)
    cxm, cym = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    n = (br - bl).cross(tl - bl).normalized()
    for v in me.vertices:
        s_ = 0.5 + (v.co.x - cxm) * sc / fw
        t_ = 0.5 + (v.co.y - cym) * sc / fh
        bot = bl.lerp(br, s_)
        top = tl.lerp(tr, s_)
        v.co = bot.lerp(top, t_) + n * lift
    me.materials.append(mat)
    for p in me.polygons:
        if p.normal.dot(n) < 0:
            p.flip()
    return new_object(name, me)


def box(bm, x0, x1, y0, y1, z0, z1, top_dy=0.0):
    vs = [bm.verts.new(c) for c in ((x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0),
                                     (x0, y0 + top_dy, z1), (x1, y0 + top_dy, z1), (x1, y1 + top_dy, z1),
                                     (x0, y1 + top_dy, z1))]
    c = sum((v.co for v in vs), Vector()) / 8
    for idx in ((0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)):
        f = bm.faces.new([vs[i] for i in idx])
        f.normal_update()
        if f.normal.dot(f.calc_center_median() - c) < 0:
            f.normal_flip()


def build_cabin(mats):
    """Seats, headrests, dash, steering wheel, door cards, floor, shelf: a bake source seen through the glass
    (front -Y; the driver sits on the left, +X)."""
    parts = {
        "cab_dark": [(-0.74, 0.74, -1.22, -0.80, 0.62, 0.92, 0.10), (-0.72, 0.72, -1.05, 1.55, 0.26, 0.31, 0.0),
                     (-0.70, 0.70, 1.18, 1.80, 0.97, 1.00, 0.0)],
        "cab_seat": [(0.12, 0.62, -0.45, 0.05, 0.30, 0.55, 0.0), (-0.62, -0.12, -0.45, 0.05, 0.30, 0.55, 0.0),
                     (0.14, 0.60, 0.00, 0.14, 0.55, 1.10, 0.10), (-0.60, -0.14, 0.00, 0.14, 0.55, 1.10, 0.10),
                     (-0.66, 0.66, 0.55, 1.05, 0.30, 0.55, 0.0), (-0.66, 0.66, 1.00, 1.18, 0.55, 1.02, 0.08)],
        "cab_head": [(0.24, 0.50, 0.08, 0.20, 1.12, 1.32, 0.03), (-0.50, -0.24, 0.08, 0.20, 1.12, 1.32, 0.03),
                     (0.30, 0.54, 1.06, 1.16, 1.03, 1.19, 0.02), (-0.54, -0.30, 1.06, 1.16, 1.03, 1.19, 0.02)],
        "cab_door": [(0.72, 0.76, -1.0, 1.25, 0.40, 0.97, 0.0), (-0.76, -0.72, -1.0, 1.25, 0.40, 0.97, 0.0)],
        "cab_liner": [(-0.62, 0.62, -0.62, 1.40, 1.36, 1.38, 0.0)],
    }
    obs = []
    for mname, boxes in parts.items():
        bm = bmesh.new()
        for b in boxes:
            box(bm, *b)
        if mname == "cab_dark":
            # steering wheel: a 12-sided ring of boxes in front of the driver, tilted back
            cx, cy, cz, r, t = 0.37, -0.74, 0.88, 0.18, 0.016
            ring = []
            tilt = Matrix.Rotation(math.radians(-62), 3, "X")
            for k in range(24):
                a0 = 2 * math.pi * k / 24
                c = Vector((r * math.cos(a0), r * math.sin(a0), 0))
                rad = c.normalized()
                ring.append([bm.verts.new(Vector((cx, cy, cz)) + tilt @ (c + t * (math.cos(b) * rad +
                                                                              math.sin(b) * Vector((0, 0, 1)))))
                             for b in (0, math.pi / 2, math.pi, 1.5 * math.pi)])
            for k in range(24):
                r0, r1 = ring[k], ring[(k + 1) % 24]
                for m in range(4):
                    bm.faces.new((r0[m], r1[m], r1[(m + 1) % 4], r0[(m + 1) % 4]))
        me = bpy.data.meshes.new(mname)
        bm.to_mesh(me)
        bm.free()
        me.materials.append(mats[mname])
        obs.append(new_object("SRC_" + mname, me))
    return obs


# ----------------------------------------------------------------------------------------------
# UV atlas
# ----------------------------------------------------------------------------------------------
def mesh_area(me):
    return sum(p.area for p in me.polygons)


def uv_area(me):
    uvl = me.uv_layers.active.data
    a = 0.0
    for p in me.polygons:
        pts = [uvl[li].uv for li in p.loop_indices]
        for i in range(1, len(pts) - 1):
            a += abs((pts[i] - pts[0]).cross(pts[i + 1] - pts[0])) / 2
    return a


def smart_uv(me, density):
    """Smart UV project, then scaled so 1 UV unit = 1 m x density (true texel density before packing)."""
    ob = new_object("uvtmp", me)
    if not me.uv_layers:
        me.uv_layers.new(name="UVMap")
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(50), island_margin=0.0, area_weight=0.0,
                             correct_aspect=True, scale_to_bounds=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    bpy.data.objects.remove(ob)
    k = math.sqrt(mesh_area(me) * density * density / max(uv_area(me), 1e-9))
    for d in me.uv_layers.active.data:
        d.uv = d.uv * k
    return me


def piece_tag(me, k):
    a = me.attributes.get("piece") or me.attributes.new("piece", "INT", "FACE")
    for d in a.data:
        d.value = k
    return me


def pack_atlas(pieces, margin=0.006):
    """pieces: list of (name, mesh with pre-pack UVs). Packs them together (true scale kept between pieces),
    writes the packed UVs back into each mesh. Returns {name: (pre, post)} loop UV arrays for affine fits."""
    pre = {}
    tagged = []
    for k, (name, me) in enumerate(pieces):
        pre[name] = np.array([tuple(d.uv) for d in me.uv_layers["UVMap"].data])
        tagged.append(piece_tag(me.copy(), k))
    allme = join_meshes(tagged, "atlas")
    ob = new_object("atlas", allme)
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.pack_islands(udim_source="CLOSEST_UDIM", rotate=True, rotate_method="ANY", scale=True,
                            margin_method="FRACTION",
                            margin=margin, shape_method="CONCAVE")
    bpy.ops.object.mode_set(mode="OBJECT")
    # loops of the joined mesh follow the pieces in order
    uvs = np.array([tuple(d.uv) for d in allme.uv_layers["UVMap"].data])
    out = {}
    o = 0
    for name, me in pieces:
        n = len(me.loops)
        post = uvs[o:o + n]
        for d, uv in zip(me.uv_layers["UVMap"].data, post):
            d.uv = uv
        out[name] = (pre[name], post)
        o += n
    bpy.data.objects.remove(ob)
    fill = uv_area(allme)
    log(f"atlas: {len(pieces)} pieces, fill {fill:.2f} of the square")
    return out


def fit_affine(pre, post):
    A = np.hstack([pre, np.ones((len(pre), 1))])
    M, res, _, _ = np.linalg.lstsq(A, post, rcond=None)
    err = np.abs(A @ M - post).max()
    return M.T.tolist(), float(err)


# ----------------------------------------------------------------------------------------------
# Bake
# ----------------------------------------------------------------------------------------------
BAKE = 2048
TEX = 1024
GLASS_TINT = (0.014, 0.017, 0.020)
# material name -> (other colour (linear), paint multiplier, paint fraction, smoothness of the non-paint part, glass)
SRC_VALUES = {
    "Paint_Red": ((0, 0, 0), 1.0, 1.0, 0.0, 0),
    "ShutLine_Dark": ((0.004, 0.004, 0.004), 0.30, 1.0, 0.0, 0),
    "Plastic_Black": ((0.024, 0.024, 0.026), 0, 0, 0.35, 0),
    "Gloss_Black": ((0.012, 0.012, 0.014), 0, 0, 0.80, 0),
    "Glass_Tinted": (GLASS_TINT, 0, 0, 0.92, 1),
    "Lamp_Housing": ((0.30, 0.31, 0.33), 0, 0, 0.92, 0),
    "Lamp_LED": ((0.92, 0.92, 0.88), 0, 0, 0.92, 0),
    "Lamp_Red": ((0.15, 0.007, 0.007), 0, 0, 0.92, 0),
    "Lamp_Red_Glow": ((0.72, 0.03, 0.025), 0, 0, 0.92, 0),
    "Lamp_Amber": ((0.80, 0.30, 0.02), 0, 0, 0.92, 0),
    "Plate_Blank": ((0.78, 0.78, 0.76), 0, 0, 0.40, 0),
    "Rubber": ((0.030, 0.030, 0.030), 0, 0, 0.20, 0),
    "Alloy": ((0.48, 0.49, 0.51), 0, 0, 0.70, 0),
    "Chrome": ((0.60, 0.60, 0.62), 0, 0, 0.90, 0),
    "Wheel_Inner": ((0.018, 0.018, 0.020), 0, 0, 0.30, 0),
    "cab_dark": ((0.022, 0.022, 0.024), 0, 0, 0.3, 0),
    "cab_seat": ((0.050, 0.050, 0.054), 0, 0, 0.3, 0),
    "cab_head": ((0.080, 0.080, 0.085), 0, 0, 0.3, 0),
    "cab_door": ((0.045, 0.045, 0.048), 0, 0, 0.3, 0),
    "cab_liner": ((0.30, 0.30, 0.29), 0, 0, 0.3, 0),
    "sign_body": (None, 0, 0, 0.60, 0),          # taxi yellow, set below
    "sign_text": ((0.012, 0.012, 0.012), 0, 0, 0.40, 0),
    "sign_top": ((0.78, 0.74, 0.52), 0, 0, 0.50, 0),
}
COLOURS = ["white", "silver", "black", "blue", "red", "taxi"]
PAINT_SRGB = {"white": (0.86, 0.87, 0.87), "silver": (0.55, 0.57, 0.59), "black": (0.10, 0.10, 0.11),
              "blue": (0.08, 0.16, 0.36), "red": (0.52, 0.06, 0.05), "taxi": (0.93, 0.68, 0.04)}
PAINT_SMOOTH = {"black": 0.88}


def srgb_to_linear(c):
    c = np.asarray(c, dtype=np.float64)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def linear_to_srgb(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1 / 2.4) - 0.055)


SRC_VALUES["sign_body"] = (tuple(float(x) for x in srgb_to_linear(PAINT_SRGB["taxi"])), 0, 0, 0.60, 0)


def emission_material(name):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    em = nt.nodes.new("ShaderNodeEmission")
    em.name = "EMIT"
    nt.links.new(em.outputs[0], out.inputs["Surface"])
    return m


def set_pass(kind):
    """Sets every source material's emission to the value of one linear pass."""
    for name, (rgb, mul, frac, osm, glass) in SRC_VALUES.items():
        m = bpy.data.materials.get(name)
        if not m or not m.node_tree or "EMIT" not in m.node_tree.nodes:
            continue
        val = {"other": rgb, "msg": (mul, (1 - frac) * osm, glass), "frac": (frac, frac, frac)}[kind]
        m.node_tree.nodes["EMIT"].inputs["Color"].default_value = (*val, 1)


def bake_target(name, me, img):
    ob = new_object(name, me)
    m = bpy.data.materials.new("bake_" + name)
    m.use_nodes = True
    tex = m.node_tree.nodes.new("ShaderNodeTexImage")
    tex.image = img
    m.node_tree.nodes.active = tex
    me.materials.clear()
    me.materials.append(m)
    for attr in ("visible_camera", "visible_diffuse", "visible_glossy", "visible_transmission", "visible_shadow",
                 "visible_volume_scatter"):
        setattr(ob, attr, False)
    return ob


def run_bake(target, sources, img, kind, extrusion, distance):
    for o in bpy.context.scene.objects:
        o.select_set(False)
    for o in sources:
        o.select_set(True)
    target.select_set(True)
    bpy.context.view_layer.objects.active = target
    target.data.materials[0].node_tree.nodes.active.image = img
    sc = bpy.context.scene
    sc.cycles.samples = 64 if kind == "AO" else 8
    bpy.ops.object.bake(type="AO" if kind == "AO" else "EMIT", use_selected_to_active=True,
                        cage_extrusion=extrusion, max_ray_distance=distance, margin=0, use_clear=False,
                        target="IMAGE_TEXTURES")


def new_image(name, fill=(0, 0, 0, 0)):
    img = bpy.data.images.new(name, BAKE, BAKE, alpha=True, float_buffer=True)
    img.colorspace_settings.name = "Non-Color"
    img.generated_color = fill
    return img


def img_array(img):
    return np.array(img.pixels[:], dtype=np.float32).reshape(img.size[1], img.size[0], 4)


def raster_uv(meshes, size):
    """Coverage (and piece id) map of the UV triangles of the given meshes at `size` px: id >= 0 where covered."""
    ids = -np.ones((size, size), np.int32)
    for k, me in enumerate(meshes):
        me.calc_loop_triangles()
        uvl = me.uv_layers["UVMap"].data
        for t in me.loop_triangles:
            p = np.array([tuple(uvl[l].uv) for l in t.loops]) * size - 0.5
            x0, y0 = np.floor(p.min(0)).astype(int)
            x1, y1 = np.ceil(p.max(0)).astype(int)
            x0, y0, x1, y1 = max(x0 - 1, 0), max(y0 - 1, 0), min(x1 + 1, size - 1), min(y1 + 1, size - 1)
            if x1 < x0 or y1 < y0:
                continue
            xs, ys = np.meshgrid(np.arange(x0, x1 + 1), np.arange(y0, y1 + 1))
            (ax, ay), (bx, by), (cx, cy) = p
            d = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
            if abs(d) < 1e-12:
                continue
            l1 = ((by - cy) * (xs - cx) + (cx - bx) * (ys - cy)) / d
            l2 = ((cy - ay) * (xs - cx) + (ax - cx) * (ys - cy)) / d
            l3 = 1 - l1 - l2
            # conservative: a texel counts if its centre is within ~0.7 px of the triangle
            e = 0.7 / max(np.hypot(bx - ax, by - ay), np.hypot(cx - bx, cy - by), np.hypot(ax - cx, ay - cy), 1.0)
            inside = (l1 >= -e * 2) & (l2 >= -e * 2) & (l3 >= -e * 2)
            ids[ys[inside], xs[inside]] = k
    return ids


def dilate(a, covered, iters=24):
    a = a.copy()
    cov = covered.copy()
    for _ in range(iters):
        acc = np.zeros_like(a)
        cnt = np.zeros(cov.shape, np.float32)
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0), (1, 1), (1, -1), (-1, 1), (-1, -1)):
            sh = np.roll(np.roll(a, dy, 0), dx, 1)
            sc_ = np.roll(np.roll(cov, dy, 0), dx, 1)
            acc += sh * sc_[..., None]
            cnt += sc_
        grow = (~cov) & (cnt > 0)
        a[grow] = acc[grow] / cnt[grow][:, None]
        cov = cov | grow
    return a


def box_down(a, f=2):
    h, w = a.shape[:2]
    return a.reshape(h // f, f, w // f, f, -1).mean(axis=(1, 3))


# ----------------------------------------------------------------------------------------------
# Per-variant pipeline: atlas, final meshes, bake, textures, export
# ----------------------------------------------------------------------------------------------
DETAIL_NAMES = ["Antenna", "DLO_Surround", "Glass_FrontDoor", "Glass_RearDoor", "Glass_Quarter", "Windshield",
                "Windshield_Surround", "RearGlass", "RearGlass_Surround", "Headlamp_Front", "Headlamp_Side",
                "LED_Front", "LED_Side", "Grille_UpperSlot", "Grille_Lower", "Intake_Corner", "Front_Lip",
                "Plate_Front", "TailLamp_Rear", "TailLamp_Side", "TailGlow_Rear", "TailGlow_Side", "Rear_Bar",
                "Plate_Rear_Recess", "Plate_Rear", "Diffuser", "Reflector", "ShutLine_0", "ShutLine_1", "ShutLine_2",
                "ShutLine_3", "ShutLine_4", "ShutLine_Rear0", "FuelDoor_0", "FuelDoor_1", "Handle_Front",
                "Handle_Rear"]


def tyre_bands(profile):
    cum = [0.0]
    for a, b in zip(profile[:-1], profile[1:]):
        cum.append(cum[-1] + math.hypot(b[0] - a[0], b[1] - a[1]))
    tread = next(m for m in range(len(profile) - 1) if profile[m][0] >= 0.3159 and profile[m + 1][0] >= 0.3159)
    return cum, tread


def split_by_group(me, groups):
    bm = bmesh.new()
    bm.from_mesh(me)
    g = bm.faces.layers.int.get("grp")
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f[g] not in groups], context="FACES")
    out = bpy.data.meshes.new(me.name + "_part")
    bm.to_mesh(out)
    bm.free()
    return out


class Variant:
    def __init__(self, hp, key, body_src, lod, sign_me, samplers):
        self.key = key
        self.hp = hp
        parts = build_variant(hp, key, body_src, samplers[GRP["body"]])
        self.axles = parts["axles"]
        yf = self.axles[0]
        sides = WHEEL_SIDES[key]
        self.sides = sides
        prof = TYRE_PROFILE_A if key == "A" else TYRE_PROFILE
        # unique pieces with pre-pack UVs
        self.body_u = smart_uv(join_meshes([parts["body_half"], parts["antenna_half"]], "body_u"), DENS["body"])
        self.mirror_u = smart_uv(parts["mirror"], DENS["mirror"])
        self.wells_u = smart_uv(join_meshes([parts["wells_L"], lod["wells_L"]], "wells_u"), DENS["well"])
        self.wheel_u = wheel_for(key, (TRACK, yf, TYRE_R), 1, only_segment=sides // 2)
        self.lod_u = smart_uv(join_meshes([lod["body_half"], lod["mirror"]], "lod_u"), DENS["lod"])
        self.sign_u = smart_uv(sign_me.copy(), DENS["sign"])
        pieces = [("body", self.body_u), ("mirror", self.mirror_u), ("wells", self.wells_u),
                  ("wheel", self.wheel_u), ("lod", self.lod_u), ("sign", self.sign_u)]
        packed = pack_atlas(pieces)
        # affine maps of the shared wheel texels (pre-pack -> atlas)
        pre, post = packed["wheel"]
        gl = self.wheel_u.attributes["grp"].data
        loop_grp = np.array([gl[p.index].value for p in self.wheel_u.polygons for _ in p.loop_indices])
        order = [li for p in self.wheel_u.polygons for li in p.loop_indices]
        pre_o, post_o = pre[order], post[order]
        self.aff = {}
        for name in ("tyre", "rim"):
            sel = loop_grp == GRP[name]
            self.aff[name], err = fit_affine(pre_o[sel], post_o[sel])
            log(f"{key}: {name} affine fit error {err:.2e}")
        cum, tread = tyre_bands(prof)
        w = 2 * math.pi * TYRE_R / sides
        self.aff["tread_pre"] = (0.5 * w * DENS["tyre"], 0.5 * (cum[tread] + cum[tread + 1]) * DENS["tyre"])
        self.aff["side_pre"] = (0.5 * w * DENS["tyre"], 0.5 * (cum[-2] + cum[-1]) * DENS["tyre"])
        self.aff["tyre_v"] = (cum[0] * DENS["tyre"], cum[-1] * DENS["tyre"])
        # UV-mapped wells: the near ones are the first faces of wells_u (join order)
        n_near_wells = len(parts["wells_L"].polygons)
        self.near_wells = self._sub(self.wells_u, range(n_near_wells))
        self.lod_wells = self._sub(self.wells_u, range(n_near_wells, len(self.wells_u.polygons)))
        self.samplers = samplers

    @staticmethod
    def _sub(me, face_range):
        keep = set(face_range)
        bm = bmesh.new()
        bm.from_mesh(me)
        bm.faces.ensure_lookup_table()
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.index not in keep], context="FACES")
        out = bpy.data.meshes.new(me.name + "_sub")
        bm.to_mesh(out)
        bm.free()
        return out

    def near_mesh(self, taxi):
        yf, yr = self.axles
        aff = {"tyre": self.aff["tyre"], "rim": self.aff["rim"]}
        pieces = [self.body_u, mirror_copy(self.body_u, "b_R"), self.mirror_u, mirror_copy(self.mirror_u, "m_R"),
                  self.near_wells, mirror_copy(self.near_wells, "w_R")]
        for y in (yf, yr):
            for side in (1, -1):
                pieces.append(wheel_for(self.key, (side * TRACK, y, TYRE_R), side, aff=aff))
        if taxi:
            pieces.append(self.sign_u)
        me = join_meshes(pieces, f"near_{self.key}")
        weld_centre(me)
        transfer_normals(me, self.samplers)
        return me

    def lod_mesh(self, taxi):
        yf, yr = self.axles
        aff = {"tyre": self.aff["tyre"], "rim": self.aff["rim"], "tread_v": None}
        pieces = [self.lod_u, mirror_copy(self.lod_u, "l_R"), self.lod_wells, mirror_copy(self.lod_wells, "lw_R")]
        for y in (yf, yr):
            for side in (1, -1):
                pieces.append(lod_wheel((side * TRACK, y, TYRE_R), side, self.aff))
        if taxi:
            pieces.append(self.sign_u)
        me = join_meshes(pieces, f"lod_{self.key}")
        weld_centre(me)
        lod_s = dict(self.samplers)
        lod_s[GRP["tyre"]] = None
        lod_s[GRP["rim"]] = None
        transfer_normals(me, lod_s, nudge=0.03, merge_deg=50.0)
        return me


def weld_centre(me):
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.remove_doubles(bm, verts=[v for v in bm.verts if abs(v.co.x) < 1e-6], dist=1e-5)
    bm.to_mesh(me)
    bm.free()


def setup_bake_scene():
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.render.bake.use_selected_to_active = True
    w = bpy.data.worlds.new("bakeworld")
    sc.world = w
    w.light_settings.distance = 0.8          # AO distance (Cycles AO bake)
    gme = bpy.data.meshes.new("Ground")
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=30)
    bm.to_mesh(gme)
    bm.free()
    new_object("BakeGround", gme)


def bake_variant(V, sources, cabin, sign_src):
    """All passes for one variant into 2048 float images. Returns dict of arrays."""
    imgs = {k: new_image(f"{V.key}_{k}") for k in ("other", "msg", "frac", "ao", "cabin")}
    tgt = {
        "body": (bake_target(f"T_body_{V.key}", V.body_u.copy(), imgs["other"]), sources["body"], 0.03, 0.07),
        "mirror": (bake_target(f"T_mirror_{V.key}", V.mirror_u.copy(), imgs["other"]), sources["mirror"], 0.02,
                   0.05),
        "wells": (bake_target(f"T_wells_{V.key}", V.wells_u.copy(), imgs["other"]), sources["wells"], 0.03, 0.08),
        "wheel": (bake_target(f"T_wheel_{V.key}", V.wheel_u.copy(), imgs["other"]), sources["wheel"], 0.015, 0.08),
        "lod": (bake_target(f"T_lod_{V.key}", V.lod_u.copy(), imgs["other"]), sources["body"] + sources["mirror"],
                0.06, 0.14),
        "sign": (bake_target(f"T_sign_{V.key}", V.sign_u.copy(), imgs["other"]), sign_src, 0.01, 0.03),
    }
    for kind in ("other", "msg", "frac"):
        set_pass(kind)
        for name, (t, src, ext, dist) in tgt.items():
            run_bake(t, src, imgs[kind], kind, ext, dist)
        log(f"{V.key}: baked {kind}")
    for name, (t, src, ext, dist) in tgt.items():
        for o in sign_src:                 # the roof sign shades the roof only on the taxi: left out of the AO
            o.hide_render = name != "sign"
        run_bake(t, src, imgs["ao"], "AO", ext, dist)
    for o in sign_src:
        o.hide_render = False
    log(f"{V.key}: baked AO")
    set_pass("other")
    for name in ("body", "lod"):
        t = tgt[name][0]
        run_bake(t, cabin, imgs["cabin"], "cabin", 0.005, 1.6)
    log(f"{V.key}: baked cabin")
    maps = {k: img_array(im) for k, im in imgs.items()}
    for t, *_ in tgt.values():
        bpy.data.objects.remove(t)
    return maps


def wheel_ao(V, ao, ids, rim_id, tyre_id):
    """Rotation-invariant wheel AO: the rim averaged in rings round the axle, the tyre along its strip."""
    size = ao.shape[0]
    out = ao.copy()
    for pid, name in ((rim_id, "rim"), (tyre_id, "tyre")):
        ys, xs = np.nonzero(ids == pid)
        if not len(xs):
            continue
        M = np.array(V.aff[name] + [[0, 0, 1]])
        Minv = np.linalg.inv(M)
        uv = np.stack([(xs + 0.5) / size, (ys + 0.5) / size, np.ones(len(xs))])
        pre = Minv @ uv
        key = np.hypot(pre[0], pre[1]) if name == "rim" else pre[1]
        bins = np.round(key / (0.004 * DENS[name])).astype(int)
        vals = ao[ys, xs]
        for b in np.unique(bins):
            sel = bins == b
            out[ys[sel], xs[sel]] = vals[sel].mean()
    return out


def composite(V, maps, ids, colour):
    covered = maps["other"][..., 3] > 0.5      # texels the bake wrote (alpha 1); the rest is dilated
    other, msg, frac = maps["other"][..., :3], maps["msg"][..., :3], maps["frac"][..., 0]
    ao = maps["ao"][..., 0]
    cabin = maps["cabin"][..., :3]
    paint = srgb_to_linear(PAINT_SRGB[colour]).astype(np.float32)
    ps = PAINT_SMOOTH.get(colour, 0.85)
    mul, osm, glass = msg[..., 0], msg[..., 1], msg[..., 2]
    col = paint[None, None, :] * mul[..., None] + other
    col = col + cabin * 0.55 * glass[..., None]
    col = col * (0.18 + 0.82 * maps["ao_w"])[..., None]
    smooth = np.clip(frac * ps + osm, 0, 1)
    a = np.concatenate([col, smooth[..., None]], -1)
    a = dilate(a, covered)
    a = box_down(a, BAKE // TEX)
    out = np.concatenate([linear_to_srgb(a[..., :3]), a[..., 3:4]], -1).astype(np.float32)
    return out


def save_texture(a, path):
    h, w = a.shape[:2]
    img = bpy.data.images.new(os.path.basename(path), w, h, alpha=True)
    img.alpha_mode = "CHANNEL_PACKED"
    img.pixels.foreach_set(a.ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    return img


def write_fbx(obj, path):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="FACE",
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)


def export_mesh(me, name, path, mat):
    out = me.copy()
    for a in [a.name for a in out.attributes if a.name in ("grp", "ang", "piece", "zone")]:
        out.attributes.remove(out.attributes[a])
    out.materials.clear()
    out.materials.append(mat)
    ob = new_object(name, out)
    write_fbx(ob, path)
    bpy.data.objects.remove(ob)
    return tri_count(out)


# ----------------------------------------------------------------------------------------------
# Review rendering (geometry stage)
# ----------------------------------------------------------------------------------------------
def set_engine(sc, name):
    try:
        sc.render.engine = name
    except TypeError:
        sc.render.engine = "BLENDER_EEVEE_NEXT"


def grey_world(sc, zebra=False, strength=1.0):
    w = bpy.data.worlds.new("w")
    sc.world = w
    w.use_nodes = True
    nt = w.node_tree
    bg = next(n for n in nt.nodes if n.type == "BACKGROUND")
    tc = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(tc.outputs["Generated"], sep.inputs[0])
    if zebra:
        m = nt.nodes.new("ShaderNodeMath")
        m.operation = "MULTIPLY"
        m.inputs[1].default_value = 40.0
        s = nt.nodes.new("ShaderNodeMath")
        s.operation = "SINE"
        g = nt.nodes.new("ShaderNodeMath")
        g.operation = "GREATER_THAN"
        g.inputs[1].default_value = 0.0
        nt.links.new(sep.outputs["Z"], m.inputs[0])
        nt.links.new(m.outputs[0], s.inputs[0])
        nt.links.new(s.outputs[0], g.inputs[0])
        nt.links.new(g.outputs[0], bg.inputs["Color"])
    else:
        mr = nt.nodes.new("ShaderNodeMapRange")
        mr.inputs["From Min"].default_value = -1.0
        ramp = nt.nodes.new("ShaderNodeValToRGB")
        ramp.color_ramp.elements[0].color = (0.10, 0.10, 0.10, 1)
        ramp.color_ramp.elements[1].color = (0.75, 0.78, 0.82, 1)
        ramp.color_ramp.elements[0].position = 0.42
        ramp.color_ramp.elements[1].position = 0.75
        nt.links.new(sep.outputs["Z"], mr.inputs["Value"])
        nt.links.new(mr.outputs["Result"], ramp.inputs["Fac"])
        nt.links.new(ramp.outputs["Color"], bg.inputs["Color"])
    bg.inputs["Strength"].default_value = strength


def simple_mat(name, colour, rough=0.4, metal=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = (*colour, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    return m


def cam_views(L=4.63):
    """(name, location, target, lens) in the shipped axes (front -Y)."""
    return {
        "front34": (Vector((-4.3, -5.6, 1.9)), Vector((0, -0.2, 0.6)), 40),
        "rear34": (Vector((4.4, 5.4, 2.1)), Vector((0, 0.2, 0.6)), 40),
        "side": (Vector((-9.5, 0, 0.75)), Vector((0, 0, 0.62)), 50),
        "plank": (Vector((-6.3, -6.3, 9.0)), Vector((0, 0, 0.5)), 50),      # ~11 m away, 55 deg down
        "top": (Vector((0, 0, 12)), Vector((0, 0, 0)), 50),
    }


def place_camera(sc, view, ortho_side=False):
    loc, tgt, lens = cam_views()[view]
    cam = sc.camera
    cam.location = loc
    cam.rotation_euler = (tgt - loc).to_track_quat("-Z", "Y").to_euler()
    if view == "top":
        cam.rotation_euler = (0, 0, math.radians(90))
    cam.data.type = "PERSP"
    cam.data.lens = lens


def render_to(sc, path, w, h):
    sc.render.resolution_x, sc.render.resolution_y = w, h
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)


def load_px(path):
    img = bpy.data.images.load(path)
    w, h = img.size
    a = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
    bpy.data.images.remove(img)
    return a


def save_px(a, path):
    h, w = a.shape[:2]
    img = bpy.data.images.new("out", w, h, alpha=True)
    img.pixels.foreach_set(a.astype(np.float32).ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def grid_sheet(tiles, cols, path, gap=6):
    """tiles: list of HxWx4 arrays (same size), Blender row order (bottom first) handled here: tile 0 top-left."""
    h, w = tiles[0].shape[:2]
    rows = (len(tiles) + cols - 1) // cols
    out = np.ones(((h + gap) * rows - gap, (w + gap) * cols - gap, 4), np.float32)
    H = out.shape[0]
    for k, t in enumerate(tiles):
        r, c = divmod(k, cols)
        y1 = H - r * (h + gap)
        out[y1 - h:y1, c * (w + gap):c * (w + gap) + w] = t
    save_px(out, path)


def label_tiles(tiles, labels):
    """Burns a small dark bar with no text (Blender has no text raster here); labels go to the side-car txt."""
    return tiles


def geo_review(hp, near, tag_names):
    """Grey (dim sky) and zebra renders of the v11 high-poly and each low-poly; wireframes."""
    sc = bpy.context.scene
    set_engine(sc, "BLENDER_EEVEE")
    sc.eevee.taa_render_samples = 16
    sc.view_settings.view_transform = "Standard"
    cam = new_object("Cam", bpy.data.cameras.new("Cam"))
    sc.camera = cam
    grey = simple_mat("grey", (0.55, 0.55, 0.56), rough=0.25)
    gloss = simple_mat("gloss", (0.02, 0.02, 0.02), rough=0.0)
    hp_objs = [o for n, o in hp.items() if n not in ("Underbody",)]
    lows = []
    for name, me in near:
        o = new_object("LP_" + name, me)
        lows.append(o)
    sets = [("v11", hp_objs)] + [(n, [o]) for (n, _), o in zip(near, lows)]
    tiles = {"grey": [], "zebra": []}
    tmp = os.path.join(OUT, "_tile.png")
    for mode in ("grey", "zebra"):
        grey_world(sc, zebra=(mode == "zebra"))
        mat = grey if mode == "grey" else gloss
        for view in ("front34", "rear34", "side", "plank"):
            place_camera(sc, view)
            for name, objs in sets:
                for _, oo in sets:
                    for o in oo:
                        o.hide_render = oo is not objs
                saved = {}
                for o in objs:
                    saved[o.name] = list(o.data.materials)
                    o.data.materials.clear()
                    o.data.materials.append(mat)
                render_to(sc, tmp, 640, 420)
                tiles[mode].append(load_px(tmp))
                for o in objs:
                    o.data.materials.clear()
                    for m in saved[o.name]:
                        o.data.materials.append(m)
    os.remove(tmp)
    n = len(sets)
    grid_sheet(tiles["grey"], n, os.path.join(OUT, "geo_grey.png"))
    grid_sheet(tiles["zebra"], n, os.path.join(OUT, "geo_zebra.png"))
    for o in lows:
        bpy.data.objects.remove(o)
    log("geo review written: geo_grey.png, geo_zebra.png (columns: " + ", ".join(s[0] for s in sets) + ")")


def wire_review(near, path):
    """Workbench wireframe overlay (shaded + wire) of each low-poly, front 3/4 and top."""
    sc = bpy.context.scene
    set_engine(sc, "BLENDER_WORKBENCH")
    sc.display.shading.light = "STUDIO"
    sc.display.shading.color_type = "SINGLE"
    sc.display.shading.single_color = (0.7, 0.7, 0.72)
    sc.view_settings.view_transform = "Standard"
    if not sc.camera:
        sc.camera = new_object("Cam", bpy.data.cameras.new("Cam"))
    tiles = []
    tmp = os.path.join(OUT, "_tile.png")
    for o in bpy.context.scene.objects:
        if o.type == "MESH":
            o.hide_render = True
    lows = []
    for name, me in near:
        o = new_object("W_" + name, me)
        wf = o.modifiers.new("wf", "WIREFRAME")
        wf.thickness = 0.006
        wf.use_replace = False
        wf.use_even_offset = False
        lows.append(o)
    for view in ("front34", "top"):
        place_camera(sc, view)
        for o in lows:
            for oo in lows:
                oo.hide_render = oo is not o
            render_to(sc, tmp, 900, 600)
            tiles.append(load_px(tmp))
    os.remove(tmp)
    grid_sheet(tiles, len(lows), path)
    for o in lows:
        bpy.data.objects.remove(o)


# ----------------------------------------------------------------------------------------------
# ----------------------------------------------------------------------------------------------
# Review: headset shading (copied from vehicle_review.py --headset) and Eevee with a dim overcast sky
# ----------------------------------------------------------------------------------------------
def _srgb_lin(c):
    return tuple(v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4 for v in c)


HEADSET_SKY = _srgb_lin((0.62, 0.65, 0.70))
HEADSET_EQUATOR = _srgb_lin((0.50, 0.52, 0.54))
HEADSET_GROUND = _srgb_lin((0.28, 0.28, 0.27))
HEADSET_LIGHT = tuple(c * 0.75 * 0.35 for c in _srgb_lin((0.90, 0.90, 0.92)))
HEADSET_SPEC = _srgb_lin((0.35, 0.35, 0.35))
_el, _az = math.radians(55), math.radians(-150)
HEADSET_L = (math.cos(_el) * math.sin(_az), math.cos(_el) * math.cos(_az), math.sin(_el))
GROUND_ALBEDO = 0.06


def headset_graph(t, albedo, alpha, shadow=None):
    """vehicle_review.headset_graph: UniversalFragmentBlinnPhong of Simple Lit Vertigo (Trilight ambient + main
    light x N.L + spec 0.35 x pow(N.H, exp2(10 alpha + 1))), no environment reflection."""
    def vmath(op, a, b=None, scale=None):
        n = t.nodes.new("ShaderNodeVectorMath")
        n.operation = op
        for i, s in enumerate((a, b)):
            if s is None:
                continue
            if isinstance(s, (tuple, list)):
                n.inputs[i].default_value = s
            else:
                t.links.new(s, n.inputs[i])
        if scale is not None:
            if isinstance(scale, (int, float)):
                n.inputs[3].default_value = scale
            else:
                t.links.new(scale, n.inputs[3])
        return n

    def math_(op, a, b=None):
        n = t.nodes.new("ShaderNodeMath")
        n.operation = op
        for i, s in enumerate((a, b)):
            if s is None:
                continue
            if isinstance(s, (int, float)):
                n.inputs[i].default_value = s
            else:
                t.links.new(s, n.inputs[i])
        return n.outputs[0]

    geo = t.nodes.new("ShaderNodeNewGeometry")
    N = geo.outputs["Normal"]
    sep = t.nodes.new("ShaderNodeSeparateXYZ")
    t.links.new(N, sep.inputs[0])
    nz = sep.outputs["Z"]
    up = math_("MAXIMUM", nz, 0.0)
    dn = math_("MAXIMUM", math_("MULTIPLY", nz, -1.0), 0.0)
    sky_d = tuple(s - e for s, e in zip(HEADSET_SKY, HEADSET_EQUATOR))
    gnd_d = tuple(g - e for g, e in zip(HEADSET_GROUND, HEADSET_EQUATOR))
    amb = vmath("ADD", vmath("SCALE", sky_d, scale=up).outputs["Vector"], HEADSET_EQUATOR)
    amb = vmath("ADD", vmath("SCALE", gnd_d, scale=dn).outputs["Vector"], amb.outputs["Vector"])
    ndl = math_("MAXIMUM", vmath("DOT_PRODUCT", N, HEADSET_L).outputs["Value"], 0.0)
    diffuse = vmath("ADD", vmath("SCALE", HEADSET_LIGHT, scale=ndl).outputs["Vector"], amb.outputs["Vector"])
    lit = vmath("MULTIPLY", albedo, diffuse.outputs["Vector"])
    H = vmath("NORMALIZE", vmath("ADD", geo.outputs["Incoming"], HEADSET_L).outputs["Vector"])
    ndh = math_("MAXIMUM", vmath("DOT_PRODUCT", N, H.outputs["Vector"]).outputs["Value"], 0.0)
    if isinstance(alpha, (int, float)):
        shin = 2.0 ** (10 * alpha + 1)
    else:
        shin = math_("POWER", 2.0, math_("ADD", math_("MULTIPLY", alpha, 10.0), 1.0))
    spec = math_("POWER", ndh, shin)
    specc = vmath("SCALE", tuple(l * s for l, s in zip(HEADSET_LIGHT, HEADSET_SPEC)), scale=spec)
    out = vmath("ADD", lit.outputs["Vector"], specc.outputs["Vector"])
    if shadow is not None:
        out = vmath("SCALE", out.outputs["Vector"], scale=shadow)
    em = t.nodes.new("ShaderNodeEmission")
    t.links.new(out.outputs["Vector"], em.inputs["Color"])
    return em.outputs[0]


def review_material(name, mode, img=None, colour=(0.5, 0.5, 0.5), smooth=0.0, shadow_attr=None):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    t = mat.node_tree
    for nd in list(t.nodes):
        t.nodes.remove(nd)
    out = t.nodes.new("ShaderNodeOutputMaterial")
    if img is not None:
        tex = t.nodes.new("ShaderNodeTexImage")
        tex.image = img
        img.alpha_mode = "CHANNEL_PACKED"
        tex.interpolation = "Linear"
        albedo, alpha = tex.outputs["Color"], tex.outputs["Alpha"]
    else:
        rgb = t.nodes.new("ShaderNodeRGB")
        rgb.outputs[0].default_value = (*colour, 1.0)
        albedo, alpha = rgb.outputs[0], smooth
    if mode == "headset":
        shadow = None
        if shadow_attr:
            at = t.nodes.new("ShaderNodeAttribute")
            at.attribute_name = shadow_attr
            shadow = at.outputs["Fac"]
        t.links.new(headset_graph(t, albedo, alpha, shadow), out.inputs["Surface"])
    else:
        b = t.nodes.new("ShaderNodeBsdfPrincipled")
        t.links.new(albedo, b.inputs["Base Color"])
        if isinstance(alpha, (int, float)):
            b.inputs["Roughness"].default_value = 1.0 - alpha
        else:
            inv = t.nodes.new("ShaderNodeMath")
            inv.operation = "SUBTRACT"
            inv.inputs[0].default_value = 1.0
            t.links.new(alpha, inv.inputs[1])
            t.links.new(inv.outputs[0], b.inputs["Roughness"])
        t.links.new(b.outputs[0], out.inputs["Surface"])
    return mat


def review_world(sc, mode):
    w = bpy.data.worlds.new("review_" + mode)
    sc.world = w
    w.use_nodes = True
    nt = w.node_tree
    bg = next(n for n in nt.nodes if n.type == "BACKGROUND")
    geo = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    half = nt.nodes.new("ShaderNodeMath")
    half.operation = "MULTIPLY_ADD"
    half.inputs[1].default_value = 0.5
    half.inputs[2].default_value = 0.5
    nt.links.new(geo.outputs["Generated"], sep.inputs[0])
    nt.links.new(sep.outputs["Z"], half.inputs[0])
    nt.links.new(half.outputs[0], ramp.inputs[0])
    ramp.color_ramp.elements[0].color = (0.10, 0.10, 0.105, 1)    # street below the horizon
    ramp.color_ramp.elements[1].color = (0.62, 0.66, 0.72, 1)     # dim overcast zenith
    mid = ramp.color_ramp.elements.new(0.5)
    mid.color = (0.40, 0.42, 0.45, 1)
    nt.links.new(ramp.outputs["Color"], bg.inputs["Color"])
    bg.inputs["Strength"].default_value = 1.0


def blob(lo, hi, mode):
    c = (lo + hi) / 2
    hx, hy = (hi.x - lo.x) / 2, (hi.y - lo.y) / 2
    rings = [(hx * 0.80, hy * 0.92, 0.40), (hx * 1.05, hy * 1.03, 0.62), (hx * 1.30, hy * 1.12, 1.0)]
    verts, faces, fac = [], [], []
    for rx, ry, f in rings:
        for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            verts.append((c.x + sx * rx, c.y + sy * ry, 0.004))
            fac.append(f)
    faces.append((0, 1, 2, 3))
    for k in range(2):
        a, b = 4 * k, 4 * (k + 1)
        for i in range(4):
            j = (i + 1) % 4
            faces.append((a + i, a + j, b + j, b + i))
    me = bpy.data.meshes.new("Blob")
    me.from_pydata(verts, [], faces)
    at = me.attributes.new("shade", "FLOAT", "POINT")
    for i, f in enumerate(fac):
        at.data[i].value = f
    me.materials.append(review_material("BlobMat", "headset", colour=(GROUND_ALBEDO,) * 3, shadow_attr="shade"))
    return new_object("Blob", me)


REVIEW_VIEWS = {
    "front34": (Vector((-4.6, -6.0, 1.9)), Vector((0, -0.15, 0.62)), 40),
    "rear34": (Vector((4.8, 5.8, 2.0)), Vector((0, 0.15, 0.62)), 40),
    "side": (Vector((-10.5, 0, 0.8)), Vector((0, 0, 0.62)), 50),
    "plank": (Vector((-4.47, -4.47, 9.0)), Vector((0, 0, 0.5)), 50),    # 11 m away, 55 deg down
}


def aim_cam(cam, loc, tgt, lens):
    cam.location = loc
    cam.rotation_euler = (tgt - loc).to_track_quat("-Z", "Y").to_euler()
    cam.data.type = "PERSP"
    cam.data.lens = lens


def hp_review_material(src_name, mode, paint_lin, cache):
    key = (src_name, mode, tuple(paint_lin))
    if key in cache:
        return cache[key]
    v = SRC_VALUES.get(src_name.split(".")[0], ((0.3, 0.3, 0.3), 0, 0, 0.3, 0))
    rgb, mul, frac, osm, glass = v
    col = tuple(float(paint_lin[i]) * mul + rgb[i] for i in range(3)) if rgb is not None else (0.5,) * 3
    sm = frac * 0.85 + (1 - frac) * osm
    m = review_material(f"R_{src_name}_{mode}", mode, colour=col, smooth=sm)
    cache[key] = m
    return m


def compare_sheets(hp, models, textures, path_headset, path_eevee, tw=480, th=320):
    """models: [(label, mesh or None for v11)], textures: {label: {colour: image path}}."""
    sc = bpy.context.scene
    set_engine(sc, "BLENDER_EEVEE")
    sc.eevee.taa_render_samples = 32
    sc.view_settings.view_transform = "Standard"
    sc.view_settings.look = "None"
    for o in list(sc.objects):
        o.hide_render = True
    cam = sc.camera or new_object("Cam", bpy.data.cameras.new("Cam"))
    sc.camera = cam
    hp_objs = [o for n, o in hp.items() if n not in ("Cage",)]
    gme = bpy.data.meshes.new("RevGround")
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=40)
    bm.to_mesh(gme)
    bm.free()
    ground = new_object("RevGround", gme)
    objs = {}
    for label, me in models:
        if me is not None:
            objs[label] = [new_object("REV_" + label, me.copy())]
        else:
            objs[label] = hp_objs
    tmp = os.path.join(OUT, "_tile.png")
    cache = {}
    for mode, path in (("headset", path_headset), ("eevee", path_eevee)):
        review_world(sc, mode)
        ground.data.materials.clear()
        ground.data.materials.append(review_material("G_" + mode, mode, colour=(GROUND_ALBEDO,) * 3, smooth=0.05)
                                     if mode == "headset" else
                                     review_material("G_" + mode, mode, colour=(0.05, 0.05, 0.052), smooth=0.3))
        ground.hide_render = False
        bl = blob(Vector((-0.89, -2.32, 0)), Vector((0.89, 2.32, 0)), mode) if mode == "headset" else None
        tiles = []
        for colour in ("red", "white"):
            paint = srgb_to_linear(PAINT_SRGB[colour])
            # materials per model for this colour
            saved = {}
            for label, ol in objs.items():
                for o in ol:
                    saved[o.name] = list(o.data.materials)
                    if label == "v11":
                        mats = [hp_review_material(m.name if m else "x", mode, paint, cache) for m in saved[o.name]]
                    else:
                        img = bpy.data.images.load(textures[label][colour], check_existing=True)
                        mats = [review_material(f"T_{label}_{colour}_{mode}", mode, img=img)]
                    o.data.materials.clear()
                    for m in mats:
                        o.data.materials.append(m)
            for view, (loc, tgt, lens) in REVIEW_VIEWS.items():
                aim_cam(cam, loc, tgt, lens)
                for label, ol in objs.items():
                    for l2, o2 in objs.items():
                        for o in o2:
                            o.hide_render = l2 != label
                    sc.render.resolution_x, sc.render.resolution_y = tw, th
                    sc.render.filepath = tmp
                    bpy.ops.render.render(write_still=True)
                    tiles.append(load_px(tmp))
            for label, ol in objs.items():
                for o in ol:
                    o.data.materials.clear()
                    for m in saved[o.name]:
                        o.data.materials.append(m)
        grid_sheet(tiles, len(objs), path)
        if bl:
            bpy.data.objects.remove(bl)
        log(f"wrote {path}")
    for label, ol in objs.items():
        if label != "v11":
            for o in ol:
                bpy.data.objects.remove(o)
        else:
            for o in ol:
                o.hide_render = True
    bpy.data.objects.remove(ground)
    if os.path.exists(tmp):
        os.remove(tmp)


def plank_density(models, textures, path):
    """Quest 2 density from the plank: eye 10.6 m up, 20 m away horizontally, 20 px per degree (72 mm lens on a
    560 px wide tile); each tile also shown cropped and enlarged 3x (nearest) below."""
    sc = bpy.context.scene
    set_engine(sc, "BLENDER_EEVEE")
    for o in list(sc.objects):
        o.hide_render = True
    review_world(sc, "headset")
    cam = sc.camera
    gme = bpy.data.meshes.new("RevGround")
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=60)
    bm.to_mesh(gme)
    bm.free()
    ground = new_object("RevGround", gme)
    ground.data.materials.append(review_material("Gp", "headset", colour=(GROUND_ALBEDO,) * 3, smooth=0.05))
    bl = blob(Vector((-0.89, -2.32, 0)), Vector((0.89, 2.32, 0)), "headset")
    tmp = os.path.join(OUT, "_tile.png")
    raw, big = [], []
    az = math.radians(-135)
    loc = Vector((20 * math.sin(az), 20 * math.cos(az), 10.6))
    for colour in ("red", "white"):
        for label, me in models:
            o = new_object("PD", me.copy())
            img = bpy.data.images.load(textures[label][colour], check_existing=True)
            o.data.materials.clear()
            o.data.materials.append(review_material(f"PD_{label}_{colour}", "headset", img=img))
            aim_cam(cam, loc, Vector((0, 0, 0.5)), 72)
            sc.render.resolution_x, sc.render.resolution_y = 560, 380
            sc.render.filepath = tmp
            bpy.ops.render.render(write_still=True)
            px = load_px(tmp)
            raw.append(px)
            c = px[190 - 70:190 + 70, 280 - 120:280 + 120]
            big.append(np.repeat(np.repeat(c, 3, 0), 3, 1))
            bpy.data.objects.remove(o)
    grid_sheet(big, len(models) * 2, path)
    grid_sheet(raw, len(models) * 2, os.path.splitext(path)[0] + "_raw.png")
    bpy.data.objects.remove(bl)
    bpy.data.objects.remove(ground)
    os.remove(tmp)
    log(f"wrote {path}")


def wireframe_sheet(models, path):
    sc = bpy.context.scene
    set_engine(sc, "BLENDER_WORKBENCH")
    sc.display.shading.light = "STUDIO"
    sc.display.shading.color_type = "OBJECT"
    sc.view_settings.view_transform = "Standard"
    for o in list(sc.objects):
        o.hide_render = True
    cam = sc.camera
    tmp = os.path.join(OUT, "_tile.png")
    tiles = []
    views = {"front34": (Vector((-4.0, -5.2, 2.2)), Vector((0, -0.1, 0.6)), 40),
             "top": (Vector((0, 0, 11)), Vector((0, 0, 0)), 50)}
    for view, (loc, tgt, lens) in views.items():
        for label, me in models:
            o = new_object("WB", me.copy())
            o.color = (0.72, 0.72, 0.74, 1)
            w = new_object("WW", me.copy())
            md = w.modifiers.new("wf", "WIREFRAME")
            md.thickness = 0.0035
            md.use_replace = True
            md.use_even_offset = False
            w.color = (0.05, 0.05, 0.06, 1)
            aim_cam(cam, loc, tgt, lens)
            if view == "top":
                cam.rotation_euler = (0, 0, math.radians(90))
            sc.render.resolution_x, sc.render.resolution_y = 1100, 720
            sc.render.filepath = tmp
            bpy.ops.render.render(write_still=True)
            tiles.append(load_px(tmp))
            bpy.data.objects.remove(o)
            bpy.data.objects.remove(w)
    grid_sheet(tiles, len(models), path)
    os.remove(tmp)
    log(f"wrote {path}")


def bake_normal_map(V, near_me, sources, vdir):
    """Optional tangent-space normal map of the body from the v11 body surface (no decals), baked onto the final near
    mesh so the tangent frame is that of its custom normals. Returns the PNG path."""
    sc = bpy.context.scene
    set_engine(sc, "CYCLES")
    img = new_image(f"{V.key}_normal", fill=(0.5, 0.5, 1.0, 0.0))
    t = bake_target(f"T_nrm_{V.key}", near_me.copy(), img)
    for o in bpy.context.scene.objects:
        o.select_set(False)
    for o in sources:
        o.select_set(True)
    t.select_set(True)
    bpy.context.view_layer.objects.active = t
    sc.cycles.samples = 8
    bpy.ops.object.bake(type="NORMAL", normal_space="TANGENT", use_selected_to_active=True, cage_extrusion=0.03,
                        max_ray_distance=0.07, margin=0, use_clear=False, target="IMAGE_TEXTURES")
    a = img_array(img)
    cov = a[..., 3] > 0.5
    a[~cov] = (0.5, 0.5, 1.0, 1.0)
    a = dilate(a, cov)
    a = box_down(a, BAKE // TEX)
    a[..., 3] = 1.0
    path = os.path.join(vdir, "Sedan_v12_normal.png")
    out = bpy.data.images.new("nrm_out", TEX, TEX, alpha=True)
    out.colorspace_settings.name = "Non-Color"
    out.pixels.foreach_set(a.astype(np.float32).ravel())
    out.filepath_raw = path
    out.file_format = "PNG"
    out.save()
    dev = np.abs(a[..., :3] - np.array([0.5, 0.5, 1.0])).max(-1)
    log(f"{V.key}: normal map {path}: texels off flat > 0.02: {float((dev > 0.02).mean()):.3f}, "
        f"> 0.05: {float((dev > 0.05).mean()):.3f}")
    bpy.data.objects.remove(t)
    return path


def normal_map_compare(r, path):
    """B red near in Eevee (dim overcast sky): without and with the normal map, front 3/4 and rear 3/4 close."""
    sc = bpy.context.scene
    set_engine(sc, "BLENDER_EEVEE")
    sc.view_settings.view_transform = "Standard"
    for o in list(sc.objects):
        o.hide_render = True
    review_world(sc, "eevee")
    if sc.camera is None:
        sc.camera = bpy.data.objects.new("NM_cam", bpy.data.cameras.new("NM_cam"))
        sc.collection.objects.link(sc.camera)
    cam = sc.camera
    tiles = []
    img = bpy.data.images.load(r["tex"]["red"], check_existing=True)
    nimg = bpy.data.images.load(r["normal"], check_existing=True)
    nimg.colorspace_settings.name = "Non-Color"
    tmp = os.path.join(OUT, "_tile.png")
    for use_n in (False, True):
        m = review_material(f"NM_{use_n}", "eevee", img=img)
        if use_n:
            t = m.node_tree
            tex = t.nodes.new("ShaderNodeTexImage")
            tex.image = nimg
            nm = t.nodes.new("ShaderNodeNormalMap")
            t.links.new(tex.outputs["Color"], nm.inputs["Color"])
            b = next(n for n in t.nodes if n.type == "BSDF_PRINCIPLED")
            t.links.new(nm.outputs["Normal"], b.inputs["Normal"])
        o = new_object("NM", r["near"].copy())
        o.data.materials.clear()
        o.data.materials.append(m)
        for loc, tgt in ((Vector((-2.6, -3.6, 1.3)), Vector((0, -1.3, 0.7))), (Vector((2.6, 3.4, 1.4)),
                                                                                Vector((0, 1.2, 0.7)))):
            aim_cam(cam, loc, tgt, 40)
            sc.render.resolution_x, sc.render.resolution_y = 800, 540
            sc.render.filepath = tmp
            bpy.ops.render.render(write_still=True)
            tiles.append(load_px(tmp))
        bpy.data.objects.remove(o)
    grid_sheet(tiles, 2, path)
    os.remove(tmp)
    log(f"wrote {path} (top row without, bottom row with the normal map)")


# ----------------------------------------------------------------------------------------------
def make_samplers(hp, axles, key):
    """Normal sources per face group: the v11 parts, and a 96-sided copy of the low-poly lathe for the wheels."""
    wheels = []
    for y in axles:
        for side in (1, -1):
            wheels.append(wheel_for(key, (side * TRACK, y, TYRE_R), side, sides=96))
    for me in wheels:
        for p in me.polygons:
            p.use_smooth = True
    sw = Sampler(wheels)
    return {GRP["body"]: Sampler([hp["Body"].data]), GRP["antenna"]: Sampler([hp["Antenna"].data]),
            GRP["mirror"]: Sampler([hp[n].data for n in ("Mirror_Head_L", "Mirror_Head_R", "Mirror_Arm_L",
                                                          "Mirror_Arm_R")]),
            GRP["well"]: None, GRP["tyre"]: sw, GRP["rim"]: sw, GRP["sign"]: None}


def main():
    hp = load_source()
    body_src = body_source(hp)
    if STAGE == "geo":
        near = []
        for key in VARIANTS:
            samplers = make_samplers(hp, axle_y(hp), key)
            parts = build_variant(hp, key, body_src, samplers[GRP["body"]])
            me = assemble(parts)
            transfer_normals(me, samplers)
            near.append((key, me))
        geo_review(hp, near, VARIANTS)
        wire_review(near, os.path.join(OUT, "geo_wire.png"))
        return
    # bake sources: emission materials on every source part
    for name in SRC_VALUES:
        emission_material(name)
    cabin = build_cabin({k: bpy.data.materials[k] for k in SRC_VALUES if k.startswith("cab_")})
    ry, rz = roof_point(hp)
    sign_lp = sign_box(ry, rz + 0.004)
    sign_src_me = sign_lp.copy()
    for m in ("sign_body", "sign_top"):
        sign_src_me.materials.append(bpy.data.materials[m])
    for p in sign_src_me.polygons:
        p.material_index = 1 if p.normal.z > 0.9 else 0
    sign_src = [new_object("SRC_sign", sign_src_me)]
    # text on the front (-Y) and back (+Y) faces
    y0, z0 = ry, rz + 0.004
    fr = [(-0.25, y0 - 0.07, z0), (0.25, y0 - 0.07, z0), (0.22, y0 - 0.05, z0 + 0.118), (-0.22, y0 - 0.05, z0 + 0.118)]
    bk = [(0.25, y0 + 0.07, z0), (-0.25, y0 + 0.07, z0), (-0.22, y0 + 0.05, z0 + 0.118), (0.22, y0 + 0.05, z0 + 0.118)]
    sign_src += [text_on_face("TAKSİ", fr, "SRC_text_f", bpy.data.materials["sign_text"]),
                 text_on_face("TAKSİ", bk, "SRC_text_b", bpy.data.materials["sign_text"])]
    sources = {"body": [hp["Body"]] + [hp[n] for n in DETAIL_NAMES if n in hp],
               "mirror": [hp[n] for n in ("Mirror_Head_L", "Mirror_Arm_L")],
               "wells": [o for n, o in hp.items() if n.startswith("WheelWell")],
               "wheel": [hp[n] for n in ("Wheel_FL_Tyre", "Wheel_FL_Rim", "Wheel_FL_Inner")]}
    hp["Cage"].hide_render = True
    hp["Cage"].hide_viewport = True
    lod = build_lod(hp, body_src)
    setup_bake_scene()
    results = {}
    for key in VARIANTS:
        samplers = make_samplers(hp, axle_y(hp), key)
        V = Variant(hp, key, body_src, lod, sign_lp, samplers)
        vdir = os.path.join(OUT, key)
        os.makedirs(os.path.join(vdir, "LOD1"), exist_ok=True)
        cache = os.path.join(OUT, "cache", f"maps_{key}.npz")
        if "--use-cache" in ARGS and os.path.exists(cache):
            maps = {k: v.astype(np.float32) for k, v in np.load(cache).items()}
            log(f"{key}: bake passes loaded from {cache}")
        else:
            maps = bake_variant(V, sources, cabin, sign_src)
            os.makedirs(os.path.dirname(cache), exist_ok=True)
            np.savez_compressed(cache, **{k: v.astype(np.float16) for k, v in maps.items()})
        rim_only = split_by_group(V.wheel_u, {GRP["rim"]})
        tyre_only = split_by_group(V.wheel_u, {GRP["tyre"]})
        ids = raster_uv([V.body_u, V.mirror_u, V.wells_u, rim_only, tyre_only, V.lod_u, V.sign_u], BAKE)
        maps["ao_w"] = wheel_ao(V, maps["ao"][..., 0], ids, 3, 4)
        near = {t: V.near_mesh(t) for t in (False, True)}
        lodm = {t: V.lod_mesh(t) for t in (False, True)}
        tex_paths = {}
        counts = {}
        for colour in COLOURS:
            taxi = colour == "taxi"
            a = composite(V, maps, ids, colour)
            png = os.path.join(vdir, f"Sedan_v12_{colour}.png")
            img = save_texture(a, png)
            tex_paths[colour] = png
            mat = bpy.data.materials.new(f"Sedan_v12_{colour}")
            fbx = os.path.join(vdir, f"Sedan_v12_{colour}.fbx")
            n = export_mesh(near[taxi], f"Sedan_v12_{colour}", fbx, mat)
            nl = export_mesh(lodm[taxi], f"Sedan_v12_{colour}_LOD1", os.path.join(vdir, "LOD1",
                                                                                   f"Sedan_v12_{colour}.fbx"), mat)
            counts[colour] = (n, nl)
            log(f"{key}: wrote {fbx} ({n} triangles), LOD1 {nl} triangles, {png}")
        results[key] = {"near": near[False], "lod": lodm[False], "tex": tex_paths, "counts": counts, "V": V}
        if NORMAL_MAP:
            results[key]["normal"] = bake_normal_map(V, near[False], [hp["Body"], hp["Antenna"]], vdir)
        dev = deviation(split_by_group(V.body_u, {GRP["body"]}), samplers[GRP["body"]])   # antenna excluded
        log(f"{key}: body deviation mean {dev[0]*1000:.1f} mm, p95 {dev[1]*1000:.1f} mm, max {dev[2]*1000:.1f} mm")
    # reviews
    if "--no-review" not in ARGS and set(VARIANTS) >= {"A", "B"}:
        models = [("v11", None), ("A", results["A"]["near"]), ("B", results["B"]["near"]),
                  ("A_LOD1", results["A"]["lod"])]
        tex = {"A": results["A"]["tex"], "B": results["B"]["tex"], "A_LOD1": results["A"]["tex"]}
        compare_sheets(hp, models, tex, os.path.join(OUT, "compare.png"), os.path.join(OUT, "compare_eevee.png"))
        plank_density([("A", results["A"]["near"]), ("B", results["B"]["near"])], tex,
                      os.path.join(OUT, "plank_density.png"))
        wireframe_sheet([("A", results["A"]["near"]), ("B", results["B"]["near"])], os.path.join(OUT, "wireframe.png"))
    if NORMAL_MAP and "B" in results:
        normal_map_compare(results["B"], os.path.join(OUT, "normal_map_compare.png"))
    # wheel split (vehicle_wheels.py) on every near FBX
    import vehicle_wheels
    for key in VARIANTS:
        vdir = os.path.join(OUT, key)
        wj = os.path.join(vdir, "Wheeled", "Wheels.json")
        if os.path.exists(wj):
            os.remove(wj)
        for colour in COLOURS:
            asset = "Taxi_taxi" if colour == "taxi" else f"Sedan_{colour}"
            rec = vehicle_wheels.split_file(os.path.join(vdir, f"Sedan_v12_{colour}.fbx"),
                                            os.path.join(vdir, "Wheeled"), asset, spokes=SPOKES)
            log(f"{key}: wheeled {asset}: {len(rec['axles']) if rec else 0} axles, "
                f"round-trip mismatch {rec.get('roundTripMismatch') if rec else 'n/a'}")
    for key, r in results.items():
        log(f"{key}: triangles near/LOD1 per colour: " + ", ".join(f"{c} {n}/{l}" for c, (n, l) in r["counts"].items()))


if __name__ == "__main__":
    main()

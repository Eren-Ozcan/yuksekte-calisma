# Builds light street trees for the Working at Height scene from Poly Haven scans (CC0) and exports them for Unity.
# Run: blender -b --factory-startup --python Tools/Blender/trees.py -- <project root> <poly haven folder>
# The Poly Haven folder holds tree_small_02/ and island_tree_02/ (glTF, 1k textures) from polyhaven.com.
#
# The scans have every leaf modelled (1-2 million triangles), far too heavy for Quest. Each tree becomes a
# "billboard cloud": the leaves are grouped into clusters (k-means on the leaf faces); every cluster is rendered three
# times, orthographically, from three upright directions 60 degrees apart, into tiles of one RGBA atlas. Tiles are
# rendered with Cycles under a uniform white sky, so each leaf keeps its albedo times its occlusion by the whole tree:
# the inside of the crown is darker, as in a real tree. A card at the cluster takes each tile; its normals point out
# of the crown (ellipsoid), so Unity lights the crown as one volume. The trunk is the scan's trunk, decimated, with
# the average bark colour. The poplar (not in Poly Haven) is grown from twigs cut out of the small tree, scattered
# through a narrow column on upward branches, and then turned into cards the same way.
#
# Output: Assets/Models/Trees/<name>.fbx and TreesAtlas.png (alpha = leaf coverage, for alpha clipping, cull off),
# plus Logs/blender/trees_preview.png. With --out <dir> the FBX, the atlas and the previews go to <dir> instead (staging
# for a preview before anything reaches Assets); the tiles stay in Logs/blender/tree_tiles.
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
STAGING = None
if "--out" in args:
    STAGING = args[args.index("--out") + 1]
    del args[args.index("--out"):args.index("--out") + 2]
ROOT = args[0] if args else os.getcwd()
SOURCE = args[1] if len(args) > 1 else os.path.expanduser("~/Tools/polyhaven")
OUT = STAGING or os.path.join(ROOT, "Assets", "Models", "Trees")
PREVIEW = STAGING or os.path.join(ROOT, "Logs", "blender")
TILES = os.path.join(ROOT, "Logs", "blender", "tree_tiles")
for d in (OUT, PREVIEW, TILES):
    os.makedirs(d, exist_ok=True)

ATLAS = 4096
TILE = 256
CLUSTERS = 28
POPLAR_CLUSTERS = 24
TWIGS = 240
YAWS = (0.0, 60.0, 120.0)   # three upright cards per cluster: one is always within 30 degrees of facing the eye
TRUNK_TRIS = 150   # mostly hidden under the crown and seen from 15-40 m; 260 until the 2026-12-23 model pass

# name, scan, target height (m)
SCANS = [
    ("StreetTree_A", "tree_small_02", 7.5),
    ("StreetTree_B", "island_tree_02", 6.5),
]


def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def import_scan(scan, height):
    path = os.path.join(SOURCE, scan, scan + ".gltf")
    bpy.ops.import_scene.gltf(filepath=path)
    ob = next(o for o in bpy.data.objects if o.type == "MESH")
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    zmax = max((ob.matrix_world @ Vector(c)).z for c in ob.bound_box)
    s = height / zmax
    ob.scale = (s, s, s)
    bpy.ops.object.transform_apply(scale=True)
    bpy.ops.mesh.separate(type="MATERIAL")
    parts = {}
    for o in bpy.context.selected_objects:
        m = o.data.materials[0].name.lower()
        kind = "leaves" if "leaves" in m else ("branches" if "branch" in m else "trunk")
        o.name = kind
        parts[kind] = o
    return parts


def face_centres(ob):
    me = ob.data
    n = len(me.polygons)
    c = np.empty(n * 3, np.float32)
    me.polygons.foreach_get("center", c)
    return c.reshape(n, 3)


def kmeans(points, k, iters=20, seed=1):
    rng = np.random.default_rng(seed)
    centres = points[rng.choice(len(points), k, replace=False)]
    for _ in range(iters):
        d = ((points[:, None, :] - centres[None, :, :]) ** 2).sum(-1)
        label = d.argmin(1)
        for j in range(k):
            sel = points[label == j]
            if len(sel):
                centres[j] = sel.mean(0)
    return centres, label


def setup_tiles():
    """Cycles under a uniform white sky: an open leaf renders at its albedo, leaves inside the crown darker
    (occlusion by the rest of the tree, which is in the scene even where the camera clips it away)."""
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.cycles.max_bounces = 3
    # Leaves are alpha-mapped quads: the default limit of 8 transparent layers turns deep crowns black.
    scene.cycles.transparent_max_bounces = 64
    scene.render.use_persistent_data = True
    scene.render.film_transparent = True
    scene.view_settings.view_transform = "Standard"
    scene.render.resolution_x = scene.render.resolution_y = TILE
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    world = bpy.data.worlds.new("Sky")
    scene.world = world
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (1, 1, 1, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 1.15
    cam_data = bpy.data.cameras.new("TileCam")
    cam_data.type = "ORTHO"
    cam = bpy.data.objects.new("TileCam", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam
    return cam


def render_tile(cam, centre, normal, up, size, t_near, t_far, path):
    """Orthographic, looking along -normal from in front of the cluster, keeping only the slab t_near..t_far."""
    dist = t_far + 1.0
    cam.location = centre + normal * dist
    z = normal.normalized()
    x = up.cross(z).normalized()
    y = z.cross(x)
    cam.matrix_world = Matrix((
        (x.x, y.x, z.x, cam.location.x),
        (x.y, y.y, z.y, cam.location.y),
        (x.z, y.z, z.z, cam.location.z),
        (0, 0, 0, 1)))
    cam.data.ortho_scale = size
    cam.data.clip_start = max(0.01, dist - t_far)
    cam.data.clip_end = dist - t_near
    bpy.context.scene.render.filepath = path
    # TREES_REUSE=1 keeps tiles from an earlier run (same seeds, same clusters) and only rebuilds atlas and meshes.
    if not (os.environ.get("TREES_REUSE") == "1" and os.path.exists(path)):
        bpy.ops.render.render(write_still=True)
    return x, y


def cards_for(name, points, tiles, clusters, instances=None):
    """Clusters the leaf points, renders three upright tiles per cluster and returns cards
    (corners, tile index) plus the crown centre and half extents (for the outward normals).
    instances: for a crown built from separate twig objects, (objects, location) pairs. Each tile then shows only
    its own cluster's twigs (the others stay in the scene, hidden from the camera, so they still shade it), which
    gives every card a natural ragged outline instead of a slab cut out of a dense crown."""
    rng = np.random.default_rng(7)
    sample = points[rng.choice(len(points), min(150000, len(points)), replace=False)]
    centres, label = kmeans(sample, clusters)
    owner = None
    if instances:
        locs = np.array([loc for _, loc in instances])
        owner = ((locs[:, None, :] - centres[None, :, :]) ** 2).sum(-1).argmin(1)
    cam = setup_tiles()
    cards = []
    up = Vector((0, 0, 1))
    for j in range(clusters):
        P = sample[label == j]
        if len(P) < 50:
            continue
        if owner is not None:
            for (objs, _), o in zip(instances, owner):
                for ob in objs:
                    ob.visible_camera = bool(o == j)
        c = P.mean(0)
        cov = np.cov((P - c).T)
        w, v = np.linalg.eigh(cov)
        n = Vector(v[:, 0])
        base = math.atan2(n.y, n.x) if abs(n.z) < 0.95 else math.atan2(c[1], c[0])
        cv = Vector(c)
        for k, yaw in enumerate(YAWS):
            a = base + math.radians(yaw)
            normal = Vector((math.cos(a), math.sin(a), 0))
            rel = P - c
            t = rel @ np.array(normal)
            zx = up.cross(normal).normalized()
            pu, pv = rel @ np.array(zx), rel @ np.array(up)
            size = float(max(np.percentile(np.abs(pu), 97), np.percentile(np.abs(pv), 97))) * 2.3
            size = max(size, 0.4)
            t_near, t_far = float(np.percentile(t, 1)) - 0.15, float(np.percentile(t, 99)) + 0.15
            if owner is not None:
                t_near, t_far = -20.0, 20.0
            idx = len(tiles)
            path = os.path.join(TILES, f"{name}_{j:02d}_{k}.png")
            x, y = render_tile(cam, cv, normal, up, size, t_near, t_far, path)
            tiles.append(path)
            h = size / 2
            corners = [cv - x * h - y * h, cv + x * h - y * h, cv + x * h + y * h, cv - x * h + y * h]
            cards.append((corners, idx))
    lo, hi = np.percentile(sample, 3, axis=0), np.percentile(sample, 97, axis=0)
    return cards, Vector((lo + hi) / 2), Vector(np.maximum((hi - lo) / 2, 0.3))


def bark_colour(trunk):
    for m in trunk.data.materials:
        for n in m.node_tree.nodes:
            if n.type == "TEX_IMAGE" and n.image is not None and "diff" in n.image.name.lower():
                w, h = n.image.size
                px = np.array(n.image.pixels[:], np.float32).reshape(h, w, 4)[..., :3]
                return tuple(float(x) for x in px.reshape(-1, 3).mean(0))
    return (0.3, 0.26, 0.22)


def decimated_trunk(trunk):
    bpy.ops.object.select_all(action="DESELECT")
    trunk.select_set(True)
    bpy.context.view_layer.objects.active = trunk
    tris = sum(len(p.vertices) - 2 for p in trunk.data.polygons)
    mod = trunk.modifiers.new("Decimate", "DECIMATE")
    mod.ratio = min(1.0, TRUNK_TRIS / max(1, tris))
    mod.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier=mod.name)
    bm = bmesh.new()
    bm.from_mesh(trunk.data)
    verts = [v.co.copy() for v in bm.verts]
    faces = [[v.index for v in f.verts] for f in bm.faces]
    bm.free()
    return verts, faces


def cut_twig(leaves, branches, centre, size):
    """A twig from the scan: the leaves and thin branches inside a cube around centre, moved to the origin."""
    out = []
    for src in (leaves, branches):
        if src is None:
            continue
        ob = src.copy()
        ob.data = src.data.copy()
        bpy.context.scene.collection.objects.link(ob)
        bm = bmesh.new()
        bm.from_mesh(ob.data)
        h = size / 2
        drop = [f for f in bm.faces if any(abs(f.calc_center_median()[i] - centre[i]) > h for i in range(3))]
        bmesh.ops.delete(bm, geom=drop, context="FACES")
        bmesh.ops.translate(bm, verts=bm.verts[:], vec=-centre)
        bm.to_mesh(ob.data)
        bm.free()
        ob.location = (0, 0, 0)
        out.append(ob)
    return out


def poplar_radius(z):
    """Lombardy poplar: a narrow column, widest low in the crown, pointed at the top (z in metres)."""
    if z < 2.2 or z > 13.2:
        return 0.0
    t = (z - 2.2) / 11.0
    return 1.25 * (math.sin(math.pi * min(1.0, t * 1.15)) ** 0.6) * (1.0 - 0.55 * t)


def build_poplar(parts):
    """Scatters twigs cut from the small tree through a poplar-shaped volume; returns the leaf points."""
    leaves, branches = parts["leaves"], parts.get("branches")
    pts = face_centres(leaves)
    r = np.hypot(pts[:, 0], pts[:, 1])
    pick = pts[(r > 1.2) & (pts[:, 2] > 4.0)]
    centre = Vector(pick[len(pick) // 2]) if len(pick) else Vector(pts[len(pts) // 2])
    twig = cut_twig(leaves, branches, centre, 1.1)
    twig_pts = face_centres(twig[0])
    for o in (leaves, branches, parts.get("trunk")):
        if o is not None:
            o.hide_render = True
            o.hide_viewport = True
    rng = np.random.default_rng(11)
    all_pts = []
    instances = []
    placed = 0
    while placed < TWIGS:
        z = 2.2 + rng.random() * 11.0
        rmax = poplar_radius(z)
        if rmax <= 0.05:
            continue
        rr = math.sqrt(rng.random()) * rmax * 0.85
        a = rng.random() * math.tau
        loc = Vector((math.cos(a) * rr, math.sin(a) * rr, z))
        rot = Matrix.Rotation(rng.random() * math.tau, 4, "Z") @ Matrix.Rotation((rng.random() - 0.5) * 0.6, 4, "X")
        s = 0.8 + rng.random() * 0.4
        M = Matrix.Translation(loc) @ rot @ Matrix.Diagonal((s, s, s, 1))
        objs = []
        for src in twig:
            inst = src.copy()          # linked duplicate: shares the mesh
            bpy.context.scene.collection.objects.link(inst)
            inst.matrix_world = M
            objs.append(inst)
        instances.append((objs, np.array(loc)))
        sub = twig_pts[rng.choice(len(twig_pts), min(400, len(twig_pts)), replace=False)]
        hom = np.c_[sub, np.ones(len(sub))] @ np.array(M).T
        all_pts.append(hom[:, :3])
        placed += 1
    for src in twig:
        src.hide_render = True
    # Upward branches from the trunk, so the column reads as a tree where leaves part.
    bark = bpy.data.materials.new("PoplarBranch")
    bark.use_nodes = True
    bark.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.09, 0.085, 0.07, 1)
    for i in range(26):
        z0 = 2.4 + rng.random() * 8.5
        a = rng.random() * math.tau
        length = 1.2 + rng.random() * 2.0
        tip = Vector((math.cos(a) * poplar_radius(z0 + length * 0.8) * 0.7,
                      math.sin(a) * poplar_radius(z0 + length * 0.8) * 0.7, z0 + length * 0.8))
        base = Vector((0, 0, z0))
        mid = (base + tip) / 2
        d = tip - base
        bpy.ops.mesh.primitive_cylinder_add(vertices=5, radius=0.035, depth=d.length, location=mid)
        cyl = bpy.context.active_object
        cyl.rotation_euler = d.to_track_quat("Z", "Y").to_euler()
        cyl.data.materials.append(bark)
        cyl.visible_camera = False     # shades the twigs; the cards show leaves only
    return np.concatenate(all_pts), instances


def poplar_trunk():
    verts, faces = [], []
    sides = 7
    rings = [(0.0, 0.2), (2.6, 0.15), (8.0, 0.09), (12.5, 0.03)]
    for z, r in rings:
        for i in range(sides):
            a = i / sides * math.tau
            verts.append(Vector((math.cos(a) * r, math.sin(a) * r, z)))
    for k in range(len(rings) - 1):
        for i in range(sides):
            j = (i + 1) % sides
            faces.append([k * sides + i, k * sides + j, (k + 1) * sides + j, (k + 1) * sides + i])
    return verts, faces


# ---------------------------------------------------------------- atlas and meshes

def build_atlas(tile_paths, bark_colours):
    n = len(tile_paths) + len(bark_colours)
    grid = math.ceil(math.sqrt(n))
    cell = ATLAS // grid
    out = np.zeros((ATLAS, ATLAS, 4), np.float32)
    rects = []
    pad = 2
    for i in range(n):
        gx, gy = i % grid, i // grid
        x0, y0 = gx * cell, gy * cell
        inner = cell - 2 * pad
        if i < len(tile_paths):
            img = bpy.data.images.load(tile_paths[i])
            w, h = img.size
            px = np.array(img.pixels[:], np.float32).reshape(h, w, 4)
            ys = ((np.arange(inner) + 0.5) / inner * h).astype(int)
            xs = ((np.arange(inner) + 0.5) / inner * w).astype(int)
            t = px[ys][:, xs]
            # Round, ragged edge: no square card outlines, even where a tile is dense to its border.
            yy, xx = np.mgrid[0:inner, 0:inner]
            r = np.hypot((xx + 0.5) / inner * 2 - 1, (yy + 0.5) / inner * 2 - 1)
            noise = np.random.default_rng(i).random((inner // 8 + 1, inner // 8 + 1))
            noise = np.kron(noise, np.ones((8, 8)))[:inner, :inner]
            if "Poplar" not in os.path.basename(tile_paths[i]):   # poplar tiles are cut out by their own twigs
                t[..., 3] *= (r < 0.84 + 0.14 * noise).astype(np.float32)
            a = t[..., 3]
            if (a > 0.5).any():
                mean = t[..., :3][a > 0.5].mean(0)
                t[..., :3] = np.where((a < 0.5)[..., None], mean, t[..., :3])
            bpy.data.images.remove(img)
        else:
            t = np.ones((inner, inner, 4), np.float32)
            t[..., :3] = bark_colours[i - len(tile_paths)]
        out[y0 + pad:y0 + pad + inner, x0 + pad:x0 + pad + inner] = t
        rects.append(((x0 + pad + 1) / ATLAS, (y0 + pad + 1) / ATLAS,
                      (x0 + pad + inner - 1) / ATLAS, (y0 + pad + inner - 1) / ATLAS))
    img = bpy.data.images.new("TreesAtlas", ATLAS, ATLAS, alpha=True)
    img.pixels.foreach_set(out.ravel())
    img.filepath_raw = os.path.join(OUT, "TreesAtlas.png")
    img.file_format = "PNG"
    img.save()
    print(f"[trees] atlas {n} cells, grid {grid}, cell {cell}px")
    return rects, img


def make_mesh(name, cards, trunk, bark_rect, rects, crown):
    """Cards get normals bent outwards from the crown centre (ellipsoid), so Unity lights the crown as a volume
    (bright on the sky side, darker underneath) instead of as flat planes; the trunk is smooth shaded (vertex
    normals), so the decimated scan reads as round bark instead of facets."""
    centre, half = crown
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    tag = bm.faces.layers.int.new("card")   # before any face: a new layer invalidates face references
    tv, tf = trunk
    tverts = [bm.verts.new(v) for v in tv]
    cu, cv = (bark_rect[0] + bark_rect[2]) / 2, (bark_rect[1] + bark_rect[3]) / 2
    trunk_faces = []
    for f in tf:
        try:
            face = bm.faces.new([tverts[i] for i in f])
        except ValueError:
            continue
        trunk_faces.append(face)
        for loop in face.loops:
            loop[uv].uv = (cu, cv)
    card_faces = []
    for corners, idx in cards:
        u0, v0, u1, v1 = rects[idx]
        vs = [bm.verts.new(c) for c in corners]
        face = bm.faces.new(vs)
        card_faces.append(face)
        for loop, (u, v) in zip(face.loops, ((u0, v0), (u1, v0), (u1, v1), (u0, v1))):
            loop[uv].uv = (u, v)
    bmesh.ops.recalc_face_normals(bm, faces=trunk_faces)
    for f in card_faces:
        f[tag] = 1
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bm.to_mesh(me)
    bm.free()
    attr = me.attributes["card"].data
    is_card = [a.value for a in attr]
    normals = []
    for poly in me.polygons:
        for li in poly.loop_indices:
            if is_card[poly.index]:
                p = me.vertices[me.loops[li].vertex_index].co
                d = Vector(((p.x - centre.x) / half.x, (p.y - centre.y) / half.y, (p.z - centre.z) / half.z))
                d = d.normalized() if d.length > 1e-4 else Vector((0, 0, 1))
                # A little more "up" than the pure radial direction: the crown top catches the sky.
                normals.append((d + Vector((0, 0, 0.35))).normalized())
            else:
                normals.append(me.vertices[me.loops[li].vertex_index].normal.copy())
    me.attributes.remove(me.attributes["card"])
    me.normals_split_custom_set(normals)
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def export(ob):
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    path = os.path.join(OUT, ob.name + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="OFF",
        add_leaf_bones=False, bake_anim=False)
    tris = len(ob.data.polygons)
    print(f"[trees] {ob.name}: {tris} triangles -> {path}")


def main():
    tile_paths = []
    trees = []      # (name, cards, trunk geometry, bark index, crown)
    barks = []
    for name, scan, height in SCANS:
        clear()
        parts = import_scan(scan, height)
        parts["trunk"].hide_render = True   # the trunk is real geometry; the cards show leaves and twigs only
        cards, centre, half = cards_for(name, face_centres(parts["leaves"]), tile_paths, CLUSTERS)
        barks.append(bark_colour(parts["trunk"]))
        trunk = decimated_trunk(parts["trunk"])
        trees.append((name, cards, trunk, len(barks) - 1, (centre, half)))
        print(f"[trees] {name}: {len(cards)} cards")
        if scan == "tree_small_02":
            clear()
            parts = import_scan(scan, height)
            points, instances = build_poplar(parts)
            cards, centre, half = cards_for("Poplar", points, tile_paths, POPLAR_CLUSTERS, instances)
            barks.append((0.33, 0.31, 0.27))  # poplar bark, grey
            trees.append(("Poplar", cards, poplar_trunk(), len(barks) - 1, (centre, half)))
            print(f"[trees] Poplar: {len(cards)} cards")

    clear()
    rects, atlas = build_atlas(tile_paths, barks)
    objs = []
    for name, cards, trunk, bark, crown in trees:
        ob = make_mesh(name, cards, trunk, rects[len(tile_paths) + bark], rects, crown)
        export(ob)
        objs.append(ob)
    preview(objs, atlas)


def preview(objs, atlas):
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 48
    scene.cycles.transparent_max_bounces = 64
    scene.render.film_transparent = False
    scene.render.resolution_x, scene.render.resolution_y = 1800, 900
    scene.view_settings.view_transform = "Standard"
    mat = bpy.data.materials.new("Trees")
    mat.use_nodes = True
    nt = mat.node_tree
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = atlas
    bsdf = nt.nodes["Principled BSDF"]
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
    world = bpy.data.worlds.new("W")
    scene.world = world
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.6, 0.63, 0.67, 1)
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 2.5
    sun.rotation_euler = (math.radians(40), 0, math.radians(30))
    scene.collection.objects.link(sun)
    for i, ob in enumerate(objs):
        ob.data.materials.append(mat)
        ob.location.x = i * 7.0
    bpy.ops.mesh.primitive_plane_add(size=80, location=(7, 0, 0))
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    for label, loc, target in (("side", (7, -27, 4), (7, 0, 4.5)), ("above", (7, -22, 10), (7, 0, 3.5))):
        cam.location = Vector(loc)
        cam.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(PREVIEW, f"trees_preview_{label}.png")
        bpy.ops.render.render(write_still=True)


main()

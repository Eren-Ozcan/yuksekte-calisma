# Builds light street trees for the Working at Height scene from Poly Haven scans (CC0) and exports them for Unity.
# Run: blender -b --factory-startup --python Tools/Blender/trees.py -- <project root> <poly haven folder>
# The Poly Haven folder holds tree_small_02/ and island_tree_02/ (glTF, 1k textures) from polyhaven.com.
#
# The scans have every leaf modelled (1-2 million triangles), far too heavy for Quest. Each tree becomes a
# "billboard cloud": the leaves are grouped into clusters (k-means on the leaf faces); every cluster is rendered
# twice, orthographically and unlit (Workbench, albedo only), once across its best-fit plane and once from above,
# into tiles of one RGBA atlas. A card (a quad) at the cluster takes each tile, so from any angle, and from the
# trainee's height, the crown shows the real leaves and twigs. The trunk is the scan's trunk, decimated, with the
# average bark colour. A poplar (not in Poly Haven) is built the same way from the leaf tiles of the small tree,
# arranged in a tall narrow column on a tapered trunk.
#
# Output: Assets/Models/Trees/<name>.fbx and TreesAtlas.png (alpha = leaf coverage, for alpha clipping, cull off),
# plus Logs/blender/trees_preview.png.
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ROOT = args[0] if args else os.getcwd()
SOURCE = args[1] if len(args) > 1 else os.path.expanduser("~/Tools/polyhaven")
OUT = os.path.join(ROOT, "Assets", "Models", "Trees")
PREVIEW = os.path.join(ROOT, "Logs", "blender")
TILES = os.path.join(PREVIEW, "tree_tiles")
for d in (OUT, PREVIEW, TILES):
    os.makedirs(d, exist_ok=True)

ATLAS = 2048
TILE = 256
CLUSTERS = 36
TRUNK_TRIS = 700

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


def setup_workbench():
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "FLAT"
    scene.display.shading.color_type = "TEXTURE"
    scene.display.render_aa = "8"
    scene.render.film_transparent = True
    scene.view_settings.view_transform = "Standard"
    scene.render.resolution_x = scene.render.resolution_y = TILE
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    # Workbench shows the active image node of each material: make it the colour texture.
    for m in bpy.data.materials:
        if not m.use_nodes:
            continue
        for n in m.node_tree.nodes:
            if n.type == "TEX_IMAGE" and n.image is not None and "diff" in n.image.name.lower():
                m.node_tree.nodes.active = n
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
    bpy.ops.render.render(write_still=True)
    return x, y


def cards_for(name, parts, tiles):
    """Clusters the leaves, renders two tiles per cluster and returns card quads (corners, tile index)."""
    leaves = parts["leaves"]
    pts = face_centres(leaves)
    rng = np.random.default_rng(7)
    sample = pts[rng.choice(len(pts), min(150000, len(pts)), replace=False)]
    centres, label = kmeans(sample, CLUSTERS)
    axis = Vector((0, 0, 0))
    cam = setup_workbench()
    trunk = parts.get("trunk")
    if trunk is not None:
        trunk.hide_render = True   # the trunk is real geometry; the cards show leaves and twigs only
    cards = []
    up_world = Vector((0, 0, 1))
    for j in range(CLUSTERS):
        P = sample[label == j]
        if len(P) < 50:
            continue
        c = P.mean(0)
        cov = np.cov((P - c).T)
        w, v = np.linalg.eigh(cov)
        n = Vector(v[:, 0])
        outward = Vector((c[0], c[1], 0)) - axis
        if outward.length < 0.2:
            outward = Vector((1, 0, 0))
        if n.dot(outward) < 0:
            n = -n
        # Keep cross cards fairly upright; the horizontal card covers the view from above.
        n.z *= 0.4
        n.normalize()
        cv = Vector(c)
        # The "top" card leans 25 degrees outwards, so it is never seen exactly edge-on from the street.
        lean = Vector((outward.x, outward.y, 0)).normalized() if outward.length > 0 else Vector((1, 0, 0))
        top = (up_world * math.cos(math.radians(25)) + lean * math.sin(math.radians(25))).normalized()
        for kind, normal in (("side", n), ("top", top)):
            up = up_world if kind == "side" else lean.cross(up_world).normalized()
            rel = P - c
            t = rel @ np.array(normal)
            zx = Vector(up).cross(normal).normalized()
            zy = normal.cross(zx)
            pu, pv = rel @ np.array(zx), rel @ np.array(zy)
            size = float(max(np.percentile(np.abs(pu), 97), np.percentile(np.abs(pv), 97))) * 2.3
            size = max(size, 0.4)
            t_near, t_far = float(np.percentile(t, 1)) - 0.15, float(np.percentile(t, 99)) + 0.15
            idx = len(tiles)
            path = os.path.join(TILES, f"{name}_{j:02d}_{kind}.png")
            x, y = render_tile(cam, cv, normal, up, size, t_near, t_far, path)
            tiles.append(path)
            h = size / 2
            corners = [cv - x * h - y * h, cv + x * h - y * h, cv + x * h + y * h, cv - x * h + y * h]
            cards.append((corners, idx))
    return cards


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


def poplar_cards(tiles_of_a, rng):
    """A poplar from the small tree's leaf tiles: a column 2.4-13 m, about 1.3 m in radius, tapering at the top."""
    cards = []
    for i in range(96):
        z = 2.4 + rng.random() * 10.4
        taper = 1.0 - max(0.0, (z - 9.0) / 4.6)
        r = (0.1 + rng.random() * 0.75) * taper
        a = rng.random() * math.tau
        c = Vector((math.cos(a) * r, math.sin(a) * r, z))
        idx = tiles_of_a[int(rng.integers(len(tiles_of_a)))]
        size = (1.7 + rng.random() * 0.8) * (0.55 + 0.45 * taper)
        if i % 3 == 2:
            normal = Vector((0, 0, 1))
            x, y = Vector((1, 0, 0)), Vector((0, 1, 0))
            rot = Matrix.Rotation(rng.random() * math.tau, 3, "Z")
            x, y = rot @ x, rot @ y
        else:
            b = a + (rng.random() - 0.5) * 1.2
            normal = Vector((math.cos(b), math.sin(b), 0))
            x = Vector((0, 0, 1)).cross(normal).normalized()
            y = Vector((0, 0, 1))
        h = size / 2
        # Poplar crowns are taller than wide: stretch the side cards upwards.
        yy = y * (1.5 if normal.z < 0.5 else 1.0)
        cards.append(([c - x * h - yy * h, c + x * h - yy * h, c + x * h + yy * h, c - x * h + yy * h], idx))
    return cards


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
            t[..., 3] *= (r < 0.78 + 0.2 * noise).astype(np.float32)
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


def make_mesh(name, cards, trunk, bark_rect, rects):
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    tv, tf = trunk
    tverts = [bm.verts.new(v) for v in tv]
    cu, cv = (bark_rect[0] + bark_rect[2]) / 2, (bark_rect[1] + bark_rect[3]) / 2
    for f in tf:
        try:
            face = bm.faces.new([tverts[i] for i in f])
        except ValueError:
            continue
        for loop in face.loops:
            loop[uv].uv = (cu, cv)
    for corners, idx in cards:
        u0, v0, u1, v1 = rects[idx]
        vs = [bm.verts.new(c) for c in corners]
        face = bm.faces.new(vs)
        for loop, (u, v) in zip(face.loops, ((u0, v0), (u1, v0), (u1, v1), (u0, v1))):
            loop[uv].uv = (u, v)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bm.to_mesh(me)
    bm.free()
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
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="FACE",
        add_leaf_bones=False, bake_anim=False)
    tris = len(ob.data.polygons)
    print(f"[trees] {ob.name}: {tris} triangles -> {path}")


def main():
    tile_paths = []
    trees = []      # (name, cards, trunk geometry, bark index)
    barks = []
    first_tiles = None
    for name, scan, height in SCANS:
        clear()
        parts = import_scan(scan, height)
        start = len(tile_paths)
        cards = cards_for(name, parts, tile_paths)
        if first_tiles is None:
            first_tiles = list(range(start, len(tile_paths)))
        barks.append(bark_colour(parts["trunk"]))
        trunk = decimated_trunk(parts["trunk"])
        trees.append((name, cards, trunk, len(barks) - 1))
        print(f"[trees] {name}: {len(cards)} cards")
    rng = np.random.default_rng(11)
    barks.append((0.33, 0.31, 0.27))  # poplar bark, grey
    trees.append(("Poplar", poplar_cards(first_tiles, rng), poplar_trunk(), len(barks) - 1))

    clear()
    rects, atlas = build_atlas(tile_paths, barks)
    objs = []
    for name, cards, trunk, bark in trees:
        ob = make_mesh(name, cards, trunk, rects[len(tile_paths) + bark], rects)
        export(ob)
        objs.append(ob)
    preview(objs, atlas)


def preview(objs, atlas):
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 48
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
    for label, loc, target in (("side", (7, -27, 4), (7, 0, 4.5)), ("above", (7, -24, 18), (7, 0, 3))):
        cam.location = Vector(loc)
        cam.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(PREVIEW, f"trees_preview_{label}.png")
        bpy.ops.render.render(write_still=True)


main()

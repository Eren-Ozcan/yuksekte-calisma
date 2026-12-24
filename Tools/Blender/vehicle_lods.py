# Rebuilds the far vehicle meshes (Assets/Models/Vehicles/LOD1) from the near ones. The first set was the near mesh
# collapsed to 600 triangles in one go: the body panels are separate sheets, so they shrank away from each other and
# left holes, and the wheels fell apart (seen from the slab on the main road, 2026-12-24). Here the
# panels are welded back into shells first, so neighbours share their edge and the outline stays closed.
# Triangles: 600 still tore the bumpers and wheel arches (user feedback 2026-12-24, "some cars are plainly broken");
# far cars have 1000 now (LOD1). Under 700 (LOD2, the cars 40 m and more away) nothing is collapsed: a closed shell is
# laid round the near mesh and each of its faces takes the colour seen there (loft), about 350 triangles.
# The near cars pay for it: with a negative count (-2700) this lightens the near mesh itself to that many triangles,
# wheels untouched (run vehicle_wheels.py on the result). Order: LOD1 and LOD2 first, from the full near mesh.
# UVs and the atlas are the near vehicle's own: near and far share one material per colour.
# Run (headless):
#   blender -b --factory-startup --python Tools/Blender/vehicle_lods.py -- <project> <out dir> <triangles> <picture prefix|-> [names]
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector
from mathutils.geometry import barycentric_transform
from mathutils.bvhtree import BVHTree

project, out, target, sheet = sys.argv[sys.argv.index("--") + 1:][:4]
names = sys.argv[sys.argv.index("--") + 5:]
near_mode = int(target) < 0
target = abs(int(target))
farthest = not near_mode and target < 700     # seen from 40 m and more: loft()
near_dir = os.path.join(project, "Assets/Models/Vehicles")
os.makedirs(out, exist_ok=True)


def tris(mesh):
    return sum(len(p.vertices) - 2 for p in mesh.polygons)


def load(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    ob = next(o for o in bpy.data.objects if o not in before and o.type == "MESH")
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    return ob


def report(label, ob):
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    open_edges = sum(1 for e in bm.edges if e.is_boundary)
    seen, parts = set(), 0
    for v in bm.verts:
        if v in seen:
            continue
        parts += 1
        stack = [v]
        while stack:
            w = stack.pop()
            if w in seen:
                continue
            seen.add(w)
            stack.extend(e.other_vert(w) for e in w.link_edges)
    bm.free()
    print(f"[LOD] {label}: {tris(ob.data)} triangles, {parts} loose parts, {open_edges} open edges, size {[round(d, 2) for d in ob.dimensions]}")


def drop_unseen(bm):
    """Deletes the faces nobody can see from outside at eye level or above: underside, inner panels, wheel backs."""
    bm.faces.ensure_lookup_table()
    tree = BVHTree.FromBMesh(bm)
    directions = []
    for elevation in (-4, 8, 22, 38, 55, 75):
        for step in range(16):
            a, e = math.radians(step * 22.5 + elevation), math.radians(elevation)
            directions.append(Vector((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e))))
    unseen = []
    for face in bm.faces:
        points = [face.calc_center_median()] + [face.calc_center_median().lerp(v.co, 0.8) for v in face.verts]
        if not any(d.dot(face.normal) > 0.03 and tree.ray_cast(p + face.normal * 0.002, d)[0] is None
                   for d in directions for p in points):
            unseen.append(face)
    bmesh.ops.delete(bm, geom=unseen, context="FACES")
    return len(unseen)


def loose_parts(bm):
    seen, parts = set(), []
    for v in bm.verts:
        if v in seen:
            continue
        part, stack = [], [v]
        while stack:
            w = stack.pop()
            if w in seen:
                continue
            seen.add(w)
            part.append(w)
            stack.extend(e.other_vert(w) for e in w.link_edges)
        parts.append(part)
    return parts


def extent(part, axis):
    values = [w.co[axis] for w in part]
    return min(values), max(values)


def collapse(ob, count, keep_face=False):
    """keep_face: the nose and the tail (lamps, grille, plate) are collapsed later than the plain sides and the roof."""
    if tris(ob.data) <= count:
        return
    bpy.context.view_layer.objects.active = ob
    modifier = ob.modifiers.new("collapse", "DECIMATE")
    if keep_face:
        ys = [v.co.y for v in ob.data.vertices]
        group = ob.vertex_groups.new(name="plain")
        # The taxi's roof sign: a small part of its own, wholly above the windows. Kept as it is.
        bm = bmesh.new()
        bm.from_mesh(ob.data)
        bm.verts.index_update()
        roof = max(v.co.z for v in bm.verts)
        sign = {v.index for part in loose_parts(bm) if extent(part, 2)[0] > roof - 0.25 and extent(part, 1)[1] - extent(part, 1)[0] < 0.4 for v in part}
        bm.free()
        for v in ob.data.vertices:
            group.add([v.index], 0.0 if v.index in sign else 0.3 if v.co.y < min(ys) + 0.45 or v.co.y > max(ys) - 0.3 else 1.0, "REPLACE")
        modifier.vertex_group = "plain"
        modifier.vertex_group_factor = 1.0
    modifier.ratio = count / tris(ob.data)
    bpy.ops.object.modifier_apply(modifier="collapse")


def add_core(ob, wheels):
    """A dark block inside the body and between the wheels: the gaps of the source model (wheel arches, the corner under
    the mirror) and slits left by the collapse show dark trim instead of the street behind the car. About 46 triangles."""
    uv = wheels.data.uv_layers.active.data
    low = min(wheels.data.vertices, key=lambda v: v.co.z).index              # a tyre texel: matt black rubber
    dark = next(uv[l.index].uv.copy() for l in wheels.data.loops if l.vertex_index == low)
    xs, ys = [v.co.x for v in ob.data.vertices], [v.co.y for v in ob.data.vertices]
    zs = [v.co.z for v in ob.data.vertices]
    inner = min(abs(v.co.x) for v in wheels.data.vertices)
    tree = BVHTree.FromObject(ob, bpy.context.evaluated_depsgraph_get())
    nose, tail, top = min(ys), max(ys), max(zs)

    def under(y, x):
        """Height of the outside at this spot (hood, screens, roof), a little lower."""
        hit = tree.ray_cast(Vector((x, y, top + 1)), Vector((0, 0, -1)))[0]
        return min((hit.z if hit else top * 0.5) - 0.07, 1.0 if top > 2 else top)     # a truck's load box is closed itself
    half = min(inner - 0.02, max(xs) * 0.72)
    stations = [nose + 0.22 + (tail - nose - 0.44) * i / 7 for i in range(8)]
    rings = []
    bm = bmesh.new()
    for y in stations:
        z = min(under(y + dy, side * half) for dy in (-0.2, 0, 0.2) for side in (-1, 1))
        rings.append([bm.verts.new((side * half, y, h)) for side, h in ((-1, 0.24), (-1, z), (1, z), (1, 0.24))])
    for a, b in zip(rings, rings[1:]):
        for i in range(3):
            bm.faces.new((a[i], a[i + 1], b[i + 1], b[i]))
    bm.faces.new(rings[0])
    bm.faces.new(reversed(rings[-1]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    layer = bm.loops.layers.uv.new(ob.data.uv_layers.active.name)
    for f in bm.faces:
        for l in f.loops:
            l[layer].uv = dark
    data = bpy.data.meshes.new("core")
    bm.to_mesh(data)
    bm.free()
    data.materials.append(ob.data.materials[0])
    core = bpy.data.objects.new("core", data)
    bpy.context.scene.collection.objects.link(core)
    return core


def loft(ob, wheels):
    """A closed shell round the body: cross-sections along the length, each from rays towards the car's middle line. A
    face has one texel, the one seen from outside at its centre: windows, lamps and paint stay where they are."""
    everything = bmesh.new()
    for source in (ob, wheels):
        everything.from_mesh(source.data)
    bmesh.ops.triangulate(everything, faces=everything.faces)
    everything.faces.ensure_lookup_table()
    tree, layer = BVHTree.FromBMesh(everything), everything.loops.layers.uv.active
    xs, ys = [v.co.x for v in ob.data.vertices], [v.co.y for v in ob.data.vertices]
    nose, tail, top = min(ys), max(ys), max(v.co.z for v in ob.data.vertices)
    axis = 0.62 if top < 2 else 1.2
    low = 0.24 if top < 2 else 0.4

    def hit(point, way):
        return tree.ray_cast(point - way * 6, way)

    def texel(centre, way):
        at, _, index, _ = hit(centre, way)
        if index is None:
            return None
        face = everything.faces[index]
        a, b, c = (l.vert.co for l in face.loops)
        return barycentric_transform(at, a, b, c, *(l[layer].uv.to_3d() for l in face.loops)).to_2d()
    angles = [0, 24, 53, 90, 127, 156, 180]
    count = 15
    shell = bmesh.new()
    rings = []
    for i in range(count):
        # Closer together at both ends, where the outline bends.
        t = i / (count - 1)
        t = t + 0.045 * math.sin(t * 2 * math.pi) * -1
        y = nose + 0.03 + (tail - nose - 0.06) * t
        ring = []
        for angle in angles:
            way = Vector((math.cos(math.radians(angle)), 0, math.sin(math.radians(angle))))
            # The middle one of several rays: one alone fell through a slit between panels or met a mirror.
            reaches = []
            for dy in (-0.08, -0.04, 0, 0.04, 0.08):
                for turn in (-3, 0, 3):
                    ray = Vector((math.cos(math.radians(angle + turn)), 0, math.sin(math.radians(angle + turn))))
                    start = Vector((0, min(max(y + dy, nose + 0.02), tail - 0.02), axis))
                    at = hit(start, -ray)[0]
                    if at:
                        reaches.append((at - start).dot(ray))
            reach = sorted(reaches)[len(reaches) // 2] if reaches else 0.3
            ring.append(Vector((0, y, axis)) + way * max(reach, 0.05))
        # The sill: straight down from the widest point, a little in.
        ring.insert(0, Vector((ring[0].x * 0.96, y, low)))
        ring.append(Vector((ring[-1].x * 0.96, y, low)))
        rings.append([shell.verts.new(p) for p in ring])
    uv = shell.loops.layers.uv.new(ob.data.uv_layers.active.name)
    paint = None
    for a, b in zip(rings, rings[1:]):
        for i in range(len(a) - 1):
            face = shell.faces.new((a[i], b[i], b[i + 1], a[i + 1]))
            face.normal_update()
            centre = face.calc_center_median()
            out = Vector((centre.x, 0, max(centre.z - axis, 0))).normalized()
            paint = texel(centre, -out) or paint
            for l in face.loops:
                l[uv].uv = paint
    for ring, way in ((rings[0], Vector((0, 1, 0))), (rings[-1], Vector((0, -1, 0)))):
        # Strips across the nose and the tail, left to right pairs of the ring.
        n = len(ring)
        for i in range(n // 2):
            corners = [ring[i], ring[i + 1], ring[n - 2 - i], ring[n - 1 - i]]
            corners = [v for k, v in enumerate(corners) if v not in corners[:k]]
            if len(corners) < 3:
                continue
            face = shell.faces.new(corners)
            paint = texel(face.calc_center_median(), way) or paint
            for l in face.loops:
                l[uv].uv = paint
    bmesh.ops.recalc_face_normals(shell, faces=shell.faces)
    # The taxi's roof sign as a box, in its own light grey.
    body = bmesh.new()
    body.from_mesh(ob.data)
    signs = [part for part in loose_parts(body) if extent(part, 2)[0] > top - 0.25 and extent(part, 1)[1] - extent(part, 1)[0] < 0.4
             and extent(part, 0)[1] - extent(part, 0)[0] > 0.2]
    if signs:
        part = max(signs, key=lambda p: extent(p, 0)[1] - extent(p, 0)[0])
        (x0, x1), (y0, y1), (z0, z1) = (extent(part, a) for a in range(3))
        middle = Vector(((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2))
        box = bmesh.ops.create_cube(shell, size=1)["verts"]
        for v in box:
            v.co = middle + Vector((v.co.x * (x1 - x0), v.co.y * (y1 - y0), v.co.z * (z1 - z0)))
        paint = texel(middle + Vector((x1 - x0, 0, 0)) * 0.3, Vector((0, 0, -1))) or paint
        for face in {f for v in box for f in v.link_faces}:
            for l in face.loops:
                l[uv].uv = paint
    body.free()
    bmesh.ops.triangulate(shell, faces=shell.faces)
    shell.to_mesh(ob.data)
    shell.free()
    everything.free()


def rebuild(name):
    """The near vehicle, its split panels welded back into shells, collapsed to the target. The wheels get a share of
    their own: collapsed with the body they came out as triangles."""
    ob = load(os.path.join(near_dir, name + ".fbx"))
    ob.name = name
    if ob.data.has_custom_normals:
        bpy.ops.mesh.customdata_custom_splitnormals_clear()
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.002)
    bmesh.ops.dissolve_degenerate(bm, dist=0.0005, edges=bm.edges)
    # Specks that cannot be seen from 15 m go first, so the outline keeps the triangles.
    specks = [v for part in loose_parts(bm) if max(extent(part, a)[1] - extent(part, a)[0] for a in range(3)) < 0.09 for v in part]
    if not near_mode:
        bmesh.ops.delete(bm, geom=specks, context="VERTS")
        drop_unseen(bm)
    # Wheels: everything inside the four round outlines that touch the ground.
    rounds = []
    for part in loose_parts(bm):
        (y0, y1), (z0, z1) = extent(part, 1), extent(part, 2)
        if z0 < 0.06 and 0.45 < z1 < 1.0 and abs((y1 - y0) - (z1 - z0)) < 0.12:
            rounds.append((y0 - 0.02, y1 + 0.02, z1 + 0.02))
    wheel_verts = set()
    for part in loose_parts(bm):
        (x0, x1), (y0, y1), (z0, z1) = extent(part, 0), extent(part, 1), extent(part, 2)
        if x1 - x0 < 0.6 and any(y0 > r[0] and y1 < r[1] and z1 < r[2] for r in rounds):
            wheel_verts.update(part)
    bm.verts.index_update()
    indices = {v.index for v in wheel_verts}
    bm.to_mesh(ob.data)
    bm.free()
    bpy.ops.object.mode_set(mode="OBJECT")
    # The import leaves everything selected; a face or edge left so would drag the body along.
    for item in (*ob.data.polygons, *ob.data.edges):
        item.select = False
    for v in ob.data.vertices:
        v.select = v.index in indices
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.context.tool_settings.mesh_select_mode = (True, False, False)
    bpy.ops.mesh.separate(type="SELECTED")
    bpy.ops.object.mode_set(mode="OBJECT")
    wheels = next((o for o in bpy.context.selected_objects if o != ob), None)
    if wheels is None or len(rounds) < 4:
        raise RuntimeError(f"{name}: wheels not found ({len(rounds)} outlines)")
    if not near_mode and not farthest:
        collapse(wheels, target * 28 // 100)
    if farthest:
        loft(ob, wheels)
        collapse(wheels, 112)
        core = wheels
    else:
        core = add_core(ob, wheels)
        collapse(ob, target - tris(wheels.data) - tris(core.data), keep_face=True)
    print(f"[LOD] {name}: {len(rounds)} wheel outlines, wheels {tris(wheels.data)}, body {tris(ob.data)}")
    bpy.ops.object.select_all(action="DESELECT")
    wheels.select_set(True)
    core.select_set(True)
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.join()
    ob.name = name
    ob.data.validate()          # the collapse can leave the same triangle twice; vehicle_wheels.py would drop one
    bpy.ops.object.shade_smooth_by_angle(angle=math.radians(40))
    return ob


def picture(objects, path, texture):
    """The meshes side by side as the trainee sees them: from above, 28 m away."""
    scene = bpy.context.scene
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    scene.render.engine = next((e for e in engines if "EEVEE" in e), engines[0])
    material = bpy.data.materials.new("near atlas")
    material.use_nodes = True
    shader = next(n for n in material.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    image = material.node_tree.nodes.new("ShaderNodeTexImage")
    image.image = bpy.data.images.load(texture)
    material.node_tree.links.new(image.outputs["Color"], shader.inputs["Base Color"])
    for i, ob in enumerate(objects):
        ob.data.materials.clear()
        ob.data.materials.append(material)
        ob.location.x += (i - (len(objects) - 1) / 2) * 4.6
        ob.rotation_euler.z = math.radians(50)
    world = bpy.data.worlds.new("sky")
    scene.world = world
    world.use_nodes = True
    next(n for n in world.node_tree.nodes if n.type == "BACKGROUND").inputs[0].default_value = (0.55, 0.57, 0.6, 1)
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy = 1.5
    sun.rotation_euler = (0.6, 0.2, 0.4)
    scene.collection.objects.link(sun)
    camera = bpy.data.objects.new("eye", bpy.data.cameras.new("eye"))
    scene.collection.objects.link(camera)
    camera.location = (0, -24, 14)
    camera.rotation_euler = (Vector((0, 0, 0.6)) - camera.location).to_track_quat("-Z", "Y").to_euler()
    camera.data.lens = 70
    scene.camera = camera
    scene.render.resolution_x, scene.render.resolution_y = 1500, 420
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


for name in names or sorted(f[:-4] for f in os.listdir(near_dir) if f.endswith(".fbx") and not f.startswith("Van")):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    new = rebuild(name)
    report(name + " new far", new)
    bpy.ops.object.select_all(action="DESELECT")
    new.select_set(True)
    bpy.context.view_layer.objects.active = new
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(out, name + ".fbx"), use_selection=True, object_types={"MESH"},
        apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", bake_space_transform=True,
        mesh_smooth_type="FACE", use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)
    if sheet != "-":
        near = load(os.path.join(near_dir, name + ".fbx"))
        old = load(os.path.join(near_dir, "LOD1", name + ".fbx"))
        picture([near, old, new], f"{sheet}_{name}.png", os.path.join(near_dir, name + ".png"))

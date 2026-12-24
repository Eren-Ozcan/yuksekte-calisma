# Rebuilds the far vehicle meshes (Assets/Models/Vehicles/LOD1) from the near ones. The first set was the near mesh
# collapsed to 600 triangles in one go: the body panels are separate sheets, so they shrank away from each other and
# left holes, and the wheels fell apart (seen from the slab on the main road, 2026-12-24). Here the
# panels are welded back into shells first, so neighbours share their edge and the outline stays closed.
# UVs and the atlas are the near vehicle's own: near and far share one material per colour.
# Run (headless):
#   blender -b --factory-startup --python Tools/Blender/vehicle_lods.py -- <project> <out dir> <triangles> <picture prefix|-> [names]
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

project, out, target, sheet = sys.argv[sys.argv.index("--") + 1:][:4]
names = sys.argv[sys.argv.index("--") + 5:]
target = int(target)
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


def collapse(ob, count):
    if tris(ob.data) <= count:
        return
    bpy.context.view_layer.objects.active = ob
    modifier = ob.modifiers.new("collapse", "DECIMATE")
    modifier.ratio = count / tris(ob.data)
    bpy.ops.object.modifier_apply(modifier="collapse")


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
    collapse(wheels, target * 28 // 100)
    collapse(ob, target - tris(wheels.data))
    print(f"[LOD] {name}: {len(rounds)} wheel outlines, wheels {tris(wheels.data)}, body {tris(ob.data)}")
    bpy.ops.object.select_all(action="DESELECT")
    wheels.select_set(True)
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.join()
    ob.name = name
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

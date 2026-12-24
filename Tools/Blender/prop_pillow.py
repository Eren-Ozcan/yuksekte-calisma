# Stands the trainee's pillow up against the headboard, behind his back, in Bed_Double_Partner.fbx (user feedback
# 2026-12-24 gave him a visible body on waking: with the pillow lying flat he sat in the middle of it).
# partner_mpfb.py writes that bed with the pillow flat: run this once after it. Nothing happens when it already stands.
# Run: blender -b --factory-startup --python Tools/Blender/prop_pillow.py -- <project root>
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

path = os.path.join(sys.argv[sys.argv.index("--") + 1], "Assets/Models/Bedroom/Bed_Double_Partner.fbx")
LEAN = 74.0                       # degrees up from lying flat
HEADBOARD, MATTRESS = 0.995, 0.545   # its front face (Blender y) and the bed's top (z), metres

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=path)
bed = next(o for o in bpy.data.objects if o.type == "MESH")
bpy.context.view_layer.objects.active = bed
bed.select_set(True)
bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
normals = [Vector(n.vector) for n in bed.data.corner_normals]

bm = bmesh.new()
bm.from_mesh(bed.data)
seen, pillow = set(), None
for v in bm.verts:
    part, stack = [], [v]
    while stack:
        w = stack.pop()
        if w not in seen:
            seen.add(w)
            part.append(w)
            stack.extend(e.other_vert(w) for e in w.link_edges)
    # His half is Unity +x, Blender -x; a pillow is a closed shell of a hundred or more vertices behind the duvet.
    if len(part) > 100 and all(w.co.x < 0 and w.co.y > 0.45 and w.co.z > 0.5 for w in part):
        pillow = part
if pillow is None:
    raise RuntimeError("no pillow on the trainee's side")
if max(w.co.z for w in pillow) > 0.85:
    print("[Pillow] already stands")
    sys.exit(0)
turn = Matrix.Rotation(math.radians(LEAN), 3, "X")
for w in pillow:
    w.co = turn @ w.co
move = Vector((0, HEADBOARD - max(w.co.y for w in pillow), MATTRESS - min(w.co.z for w in pillow)))
for w in pillow:
    w.co += move
bm.verts.index_update()
mine = {w.index for w in pillow}
bm.to_mesh(bed.data)
bm.free()
bed.data.normals_split_custom_set([turn @ n if bed.data.loops[i].vertex_index in mine else n for i, n in enumerate(normals)])
ys, zs = [bed.data.vertices[i].co.y for i in mine], [bed.data.vertices[i].co.z for i in mine]
print(f"[Pillow] y {min(ys):.2f}..{max(ys):.2f}, z {min(zs):.2f}..{max(zs):.2f}, {len(bed.data.polygons)} faces")
bpy.ops.export_scene.fbx(
    filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
    axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="FACE", colors_type="LINEAR",
    use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)

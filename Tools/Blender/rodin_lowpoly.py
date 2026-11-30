"""Rodin GLB -> closed low-poly shell (voxel remesh + collapse) with the high-poly colour baked onto a 1024 atlas.
Usage: blender -b --factory-startup -P rodin_lowpoly.py -- <rodin.glb> <outdir> <target_tris> <voxel_m>"""
import bpy, sys, os, math
from mathutils import Vector, Matrix

GLB, OUT, TARGET, VOX = sys.argv[sys.argv.index("--") + 1:]
TARGET, VOX = int(TARGET), float(VOX)
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene

bpy.ops.import_scene.gltf(filepath=GLB)
hp = next(o for o in bpy.context.selected_objects if o.type == "MESH")
bpy.ops.object.select_all(action="DESELECT")
hp.select_set(True); bpy.context.view_layer.objects.active = hp
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
cs = [Vector(c) for c in hp.bound_box]
lo = Vector((min(c.x for c in cs), min(c.y for c in cs), min(c.z for c in cs)))
hi = Vector((max(c.x for c in cs), max(c.y for c in cs), max(c.z for c in cs)))
s = 4.10 / (hi.y - lo.y)
hp.data.transform(Matrix.Scale(s, 4) @ Matrix.Translation(-Vector(((lo.x + hi.x) / 2, (lo.y + hi.y) / 2, lo.z))))
hp.name = "HP"


def tris(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


lp = hp.copy(); lp.data = hp.data.copy(); lp.name = "LP"
sc.collection.objects.link(lp)
lp.data.materials.clear()
bpy.ops.object.select_all(action="DESELECT"); lp.select_set(True); bpy.context.view_layer.objects.active = lp
m = lp.modifiers.new("v", "REMESH"); m.mode = "VOXEL"; m.voxel_size = VOX; m.use_smooth_shade = True
bpy.ops.object.modifier_apply(modifier="v")
print("VOXEL tris", tris(lp))
m = lp.modifiers.new("d", "DECIMATE"); m.decimate_type = "COLLAPSE"; m.ratio = TARGET / tris(lp)
m.use_symmetry = True; m.symmetry_axis = "X"
bpy.ops.object.modifier_apply(modifier="d")
print("LOW tris", tris(lp))
bpy.ops.object.shade_smooth_by_angle(angle=math.radians(50))

# UVs
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.004)
bpy.ops.object.mode_set(mode="OBJECT")

# bake target
img = bpy.data.images.new("bake", 1024, 1024, alpha=False)
mat = bpy.data.materials.new("LPmat"); mat.use_nodes = True
tn = mat.node_tree.nodes.new("ShaderNodeTexImage"); tn.image = img
mat.node_tree.nodes.active = tn
lp.data.materials.append(mat)

for eng in ("CYCLES",):
    sc.render.engine = eng
sc.cycles.samples = 4
try:
    sc.cycles.device = "GPU"
    prefs = bpy.context.preferences.addons["cycles"].preferences
    for t in ("OPTIX", "CUDA"):
        try:
            prefs.compute_device_type = t; prefs.get_devices()
            for d in prefs.devices: d.use = True
            break
        except Exception:
            pass
except Exception:
    pass
bpy.ops.object.select_all(action="DESELECT")
hp.select_set(True); lp.select_set(True); bpy.context.view_layer.objects.active = lp
sc.render.bake.use_selected_to_active = True
sc.render.bake.cage_extrusion = 0.04
sc.render.bake.max_ray_distance = 0.12
sc.render.bake.margin = 6
sc.render.bake.use_pass_direct = False
sc.render.bake.use_pass_indirect = False
sc.render.bake.use_pass_color = True
bpy.ops.object.bake(type="DIFFUSE")
img.filepath_raw = os.path.join(OUT, "lp_color.png"); img.file_format = "PNG"; img.save()

# swap lp material to principled with the baked colour, export
mat.node_tree.nodes.clear()
out = mat.node_tree.nodes.new("ShaderNodeOutputMaterial")
pb = mat.node_tree.nodes.new("ShaderNodeBsdfPrincipled"); pb.inputs["Roughness"].default_value = 0.35
tx = mat.node_tree.nodes.new("ShaderNodeTexImage"); tx.image = img
mat.node_tree.links.new(tx.outputs["Color"], pb.inputs["Base Color"])
mat.node_tree.links.new(pb.outputs[0], out.inputs["Surface"])
bpy.data.objects.remove(hp)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "lp.blend"))
print("DONE", tris(lp))

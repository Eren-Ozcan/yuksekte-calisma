# Fixed review renders for vehicle FBX files, so every version is judged from the same cameras and light.
# Run: blender -b --factory-startup --python Tools/Blender/vehicle_review.py -- <project root>
#          --fbx <a.fbx> [--fbx <b.fbx> ...] --palette <palette.png> [--palette <palette_b.png> ...] --out <file.png>
# One row per FBX (top to bottom in argument order), one column per view:
#   side (orthographic), front (orthographic), top (orthographic), front 3/4 close, rear 3/4 close,
#   plank (eye 10.6 m above the road, 20 m away horizontally, at about Quest 2 pixel density: 20 px per degree).
# A palette is given per FBX (the last one repeats). Alpha in the palette is smoothness, as in Unity.
# The orthographic views have a 0.5 m grid on the ground plane and the same scale for every row, so the rows can be
# compared directly. Measured dimensions (length, width, height, triangles) are printed per model and written in a
# side-car text file next to the output image.
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ROOT = ARGS[0]


def values(flag):
    return [ARGS[i + 1] for i, a in enumerate(ARGS) if a == flag]


FBX = values("--fbx")
PALETTES = values("--palette")
OUT = values("--out")[0]
TW, TH = 560, 380
ORTHO_SCALE = 6.2  # metres across a side or top tile: fits a 4.7 m car with room; trucks use their own scale

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
scene.eevee.taa_render_samples = 32
scene.render.resolution_x, scene.render.resolution_y = TW, TH
scene.view_settings.view_transform = "AgX" if "AgX" in [i.identifier for i in scene.view_settings.bl_rna.properties["view_transform"].enum_items] else "Filmic"

# Overcast morning with a little sun, like the scene: a sky gradient gives glass and paint something to reflect.
world = bpy.data.worlds.new("Review")
world.use_nodes = True
nt = world.node_tree
bg = next(n for n in nt.nodes if n.type == "BACKGROUND")
geo = nt.nodes.new("ShaderNodeTexCoord")
sep = nt.nodes.new("ShaderNodeSeparateXYZ")
ramp = nt.nodes.new("ShaderNodeValToRGB")
half = nt.nodes.new("ShaderNodeMath")  # view direction z in -1..1 mapped to 0..1
half.operation = "MULTIPLY_ADD"
half.inputs[1].default_value = 0.5
half.inputs[2].default_value = 0.5
nt.links.new(geo.outputs["Generated"], sep.inputs[0])
nt.links.new(sep.outputs["Z"], half.inputs[0])
nt.links.new(half.outputs[0], ramp.inputs[0])
ramp.color_ramp.elements[0].position = 0.0
ramp.color_ramp.elements[0].color = (0.30, 0.31, 0.32, 1)   # ground bounce below the horizon
ramp.color_ramp.elements[1].position = 1.0
ramp.color_ramp.elements[1].color = (0.80, 0.84, 0.90, 1)   # bright overcast zenith
mid = ramp.color_ramp.elements.new(0.5)
mid.color = (0.62, 0.65, 0.70, 1)
nt.links.new(ramp.outputs["Color"], bg.inputs["Color"])
bg.inputs["Strength"].default_value = 1.0
scene.world = world

sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
sun.data.energy = 1.6
sun.data.angle = math.radians(8)
sun.rotation_euler = (math.radians(45), 0, math.radians(35))
scene.collection.objects.link(sun)

# Ground with a 0.5 m grid (wet asphalt grey).
gm = bpy.data.materials.new("Ground")
gm.use_nodes = True
gn = gm.node_tree
gb = next(n for n in gn.nodes if n.type == "BSDF_PRINCIPLED")
tc = gn.nodes.new("ShaderNodeTexCoord")
mp = gn.nodes.new("ShaderNodeMapping")
mp.inputs["Scale"].default_value = (2, 2, 2)
chk = gn.nodes.new("ShaderNodeTexBrick")
chk.inputs["Color1"].default_value = (0.11, 0.11, 0.115, 1)
chk.inputs["Color2"].default_value = (0.11, 0.11, 0.115, 1)
chk.inputs["Mortar"].default_value = (0.2, 0.2, 0.21, 1)
chk.inputs["Mortar Size"].default_value = 0.01
chk.offset = 0.0
chk.inputs["Brick Width"].default_value = 1.0
chk.inputs["Row Height"].default_value = 1.0
gn.links.new(tc.outputs["Object"], mp.inputs[0])
gn.links.new(mp.outputs[0], chk.inputs["Vector"])
gn.links.new(chk.outputs["Color"], gb.inputs["Base Color"])
gb.inputs["Roughness"].default_value = 0.55
bm = bmesh.new()
bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=60)
gmesh = bpy.data.meshes.new("Ground")
bm.to_mesh(gmesh)
bm.free()
ground = bpy.data.objects.new("Ground", gmesh)
ground.data.materials.append(gm)
scene.collection.objects.link(ground)

cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
scene.collection.objects.link(cam)
scene.camera = cam


def palette_material(path):
    img = bpy.data.images.load(path, check_existing=True)
    mat = bpy.data.materials.new("Palette_" + os.path.basename(path))
    mat.use_nodes = True
    t = mat.node_tree
    b = next(n for n in t.nodes if n.type == "BSDF_PRINCIPLED")
    tex = t.nodes.new("ShaderNodeTexImage")
    tex.image = img
    # A small palette is sampled per cell; a baked texture (stage 4 and later) is filtered as in Unity.
    tex.interpolation = "Closest" if max(img.size) <= 128 else "Linear"
    t.links.new(tex.outputs["Color"], b.inputs["Base Color"])
    inv = t.nodes.new("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    t.links.new(tex.outputs["Alpha"], inv.inputs[1])
    t.links.new(inv.outputs[0], b.inputs["Roughness"])
    return mat


def import_model(path, mat):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    objs = [o for o in bpy.data.objects if o not in before and o.type == "MESH"]
    for o in objs:
        o.data.materials.clear()
        o.data.materials.append(mat)
    return objs


def bounds(objs):
    pts = [o.matrix_world @ v.co for o in objs for v in o.data.vertices]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return lo, hi


def tris(objs):
    return sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs)


def aim(at):
    cam.rotation_euler = (at - cam.location).to_track_quat("-Z", "Y").to_euler()


def render_tile(path):
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(path)
    import numpy as np
    px = np.array(img.pixels[:], dtype=np.float32).reshape(TH, TW, 4)
    bpy.data.images.remove(img)
    os.remove(path)
    return px


def views(lo, hi):
    """(name, setup) pairs; front is -Y as in vehicles.py."""
    c = (lo + hi) / 2
    length = hi.y - lo.y
    scale = max(ORTHO_SCALE, length * 1.3)

    def side():
        cam.data.type = "ORTHO"
        cam.data.ortho_scale = scale
        cam.location = Vector((c.x - 20, c.y, (hi.z) / 2 + 0.6))
        aim(Vector((c.x, c.y, hi.z / 2 + 0.6)))

    def front():
        cam.data.type = "ORTHO"
        cam.data.ortho_scale = scale * 0.62
        cam.location = Vector((c.x, lo.y - 20, hi.z / 2 + 0.4))
        aim(Vector((c.x, c.y, hi.z / 2 + 0.4)))

    def top():
        cam.data.type = "ORTHO"
        cam.data.ortho_scale = scale
        cam.location = Vector((c.x, c.y, 30))
        cam.rotation_euler = (0, 0, math.radians(90))

    def close(direction, dist):
        def f():
            cam.data.type = "PERSP"
            cam.data.lens = 35
            d = Vector(direction).normalized()
            cam.location = Vector((c.x, c.y, 0.75)) + d * dist * max(1.0, length / 4.6)
            aim(Vector((c.x, c.y, 0.6)))
        return f

    def plank():
        cam.data.type = "PERSP"
        # 72 mm on a 36 mm sensor is a 28 degree wide tile: 560 px / 28 deg = 20 px per degree, about the Quest 2's
        # pixel density, so the car is as many pixels across as the trainee sees it.
        cam.data.lens = 72
        az = math.radians(-135)
        cam.location = Vector((c.x + 20 * math.sin(az), c.y + 20 * math.cos(az), 10.6))
        aim(Vector((c.x, c.y, 0.5)))

    return [("side", side), ("front", front), ("top", top),
            ("front34", close((-0.75, -1.0, 0.45), 6.2)), ("rear34", close((0.8, 1.0, 0.5), 6.2)),
            ("plank", plank)]


def main():
    import numpy as np
    models = []
    for i, path in enumerate(FBX):
        pal = PALETTES[min(i, len(PALETTES) - 1)]
        objs = import_model(path, palette_material(pal))
        models.append((path, objs))
    rows = len(models)
    grid = np.zeros((TH * rows, TW * 6, 4), dtype=np.float32)
    report = []
    tmp = os.path.join(os.path.dirname(OUT), "_review_tile.png")
    for r, (path, objs) in enumerate(models):
        for _, other in models:
            for o in other:
                o.hide_render = other is not objs
        lo, hi = bounds(objs)
        line = (f"{os.path.basename(path)}: length {hi.y - lo.y:.3f} m, width {hi.x - lo.x:.3f} m, "
                f"height {hi.z - lo.z:.3f} m, ground {lo.z:.3f}, triangles {tris(objs)}")
        print("[Review]", line)
        report.append(line)
        for k, (name, setup) in enumerate(views(lo, hi)):
            setup()
            px = render_tile(tmp)
            y0 = (rows - 1 - r) * TH  # Blender pixels start at the bottom row
            grid[y0:y0 + TH, k * TW:(k + 1) * TW] = px
    out = bpy.data.images.new("review", TW * 6, TH * rows, alpha=True)
    out.pixels = grid.ravel().tolist()
    out.filepath_raw = OUT
    out.file_format = "PNG"
    out.save()
    with open(os.path.splitext(OUT)[0] + ".txt", "w", encoding="utf-8") as f:
        f.write("columns: side, front, top, front 3/4, rear 3/4, plank (10.6 m up, 20 m away)\n")
        f.write("\n".join(report) + "\n")
    print("[Review] Wrote", OUT)


main()

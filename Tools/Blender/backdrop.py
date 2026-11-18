# Renders the far backdrop of the Working at Height scene: a 360 degree strip of what lies beyond the modelled site
# (hills with apartment blocks and minarets behind the neighbourhood, more halls and bare hills behind the OSB), with
# Cycles, as an equirectangular image.
# Run: blender -b --factory-startup --python Tools/Blender/backdrop.py -- <project root>
# Output: Assets/Materials/Site/Generated/Backdrop.png (4096 x 256), Backdrop.json (how to wrap it), and
# Logs/blender/backdrop_preview.png.
#
# Unity wraps the strip on a cylinder of 300 m radius around the trainee (SiteDetails.Backdrop), inside the camera's far
# clip and the fog end, so it gets the same fog as the scene. It is 3D geometry with the site shader, so the vertigo
# stretch moves it with the ground (D-009: an image-only skybox would slide against the stretched ground).
#
# Axes: Unity +Z (towards the OSB) is Blender -Y; Unity +X is Blender +X; up is Blender +Z. The camera sits at the
# trainee's eye height. A short calibration render with two coloured posts finds where Unity +Z and +X land in the
# image, so the wrap direction is measured, not assumed.
import json
import math
import os
import random
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Vector

ROOT = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else os.getcwd()
OUT = os.path.join(ROOT, "Assets", "Materials", "Site", "Generated")
PREVIEW = os.path.join(ROOT, "Logs", "blender")
os.makedirs(OUT, exist_ok=True)
os.makedirs(PREVIEW, exist_ok=True)

EYE = 10.6            # eye above the street: 9 m slab + 1.6 m
LAT_MIN, LAT_MAX = -4.0, 14.0
RES_X, RES_Y = 4096, 256
FOG = (0.56, 0.59, 0.62)   # RenderSettings.fogColor in Unity


def lin(c):
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)


def mat(name, colour, rough=0.9, emit=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*lin(colour), 1)
    b.inputs["Roughness"].default_value = rough
    if emit:
        b.inputs["Emission Color"].default_value = (*lin(colour), 1)
        b.inputs["Emission Strength"].default_value = emit
    return m


def window_mat(name, wall):
    """Facade with dark window dots: a brick texture whose mortar is the wall and bricks are windows."""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes["Principled BSDF"]
    b.inputs["Roughness"].default_value = 0.9
    tc = nt.nodes.new("ShaderNodeTexCoord")
    brick = nt.nodes.new("ShaderNodeTexBrick")
    brick.offset = 0.0
    brick.inputs["Scale"].default_value = 1.0
    brick.inputs["Mortar Size"].default_value = 0.8
    brick.inputs["Brick Width"].default_value = 3.0
    brick.inputs["Row Height"].default_value = 3.0
    brick.inputs["Color1"].default_value = (0.03, 0.035, 0.04, 1)
    brick.inputs["Color2"].default_value = (0.05, 0.05, 0.05, 1)
    brick.inputs["Mortar"].default_value = (*lin(wall), 1)
    # Windows on every wall direction: u runs along x + y, v up z; one window per 3 m bay and storey.
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    add = nt.nodes.new("ShaderNodeMath")
    add.operation = "ADD"
    comb = nt.nodes.new("ShaderNodeCombineXYZ")
    nt.links.new(tc.outputs["Object"], sep.inputs[0])
    nt.links.new(sep.outputs["X"], add.inputs[0])
    nt.links.new(sep.outputs["Y"], add.inputs[1])
    nt.links.new(add.outputs[0], comb.inputs["X"])
    nt.links.new(sep.outputs["Z"], comb.inputs["Y"])
    nt.links.new(comb.outputs[0], brick.inputs["Vector"])
    nt.links.new(brick.outputs["Color"], b.inputs["Base Color"])
    return m


def add_obj(name, bm, material):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    o.data.materials.append(material)
    return o


def terrain(rng):
    """Polar grid from 340 m to 3 km; hills grow with distance; lower behind the OSB (an industrial plain)."""
    bm = bmesh.new()
    rings, segs = 40, 180
    radii = [340 * (3000 / 340) ** (i / (rings - 1)) for i in range(rings)]
    verts = []
    phases = [rng.uniform(0, 6.28) for _ in range(6)]
    for r in radii:
        row = []
        for j in range(segs):
            a = 2 * math.pi * j / segs
            x, y = r * math.cos(a), r * math.sin(a)
            # Unity +Z (OSB) is Blender -Y: the plain lies around a = -90 degrees.
            toward_osb = max(0.0, -math.sin(a))
            hill = sum(math.sin(a * k + phases[k]) * (0.5 / k) for k in range(1, 6)) * 0.5 + 0.6
            h = min(1.0, max(0.0, (r - 500) / 1500)) * (60 + 260 * hill) * (1.0 - 0.6 * toward_osb)
            row.append(bm.verts.new((x, y, h)))
        verts.append(row)
    for i in range(rings - 1):
        for j in range(segs):
            k = (j + 1) % segs
            bm.faces.new([verts[i][j], verts[i][k], verts[i + 1][k], verts[i + 1][j]])
    return add_obj("Terrain", bm, mat("Hills", (0.33, 0.36, 0.3)))


def height_at(terrain_obj, x, y):
    # Ray down onto the terrain.
    hit, loc, *_ = terrain_obj.ray_cast(Vector((x, y, 2000)), Vector((0, 0, -1)))
    return loc.z if hit else 0.0


def buildings(rng, terr):
    walls = [window_mat(f"Wall{i}", c) for i, c in enumerate(
        [(0.85, 0.82, 0.74), (0.8, 0.72, 0.6), (0.7, 0.72, 0.75), (0.88, 0.7, 0.62), (0.9, 0.9, 0.88)])]
    hall = mat("Hall", (0.78, 0.8, 0.82), 0.5)
    roof = mat("Roof", (0.6, 0.26, 0.18))
    bm_by_mat = {id(m): (m, bmesh.new()) for m in walls + [hall, roof]}

    def cube(bm, c, s, rot):
        ca, sa = math.cos(rot), math.sin(rot)
        vs = []
        for dx in (-1, 1):
            for dy in (-1, 1):
                for dz in (0, 1):
                    x, y = dx * s[0] / 2, dy * s[1] / 2
                    vs.append(bm.verts.new((c[0] + x * ca - y * sa, c[1] + x * sa + y * ca, c[2] + dz * s[2])))
        for f in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (1, 5, 7, 3), (0, 2, 6, 4)):
            bm.faces.new([vs[i] for i in f])

    count = 0
    for _ in range(1700):
        r = 620 + (rng.random() ** 1.2) * 1700
        a = rng.uniform(0, 2 * math.pi)
        x, y = r * math.cos(a), r * math.sin(a)
        toward_osb = -math.sin(a) > 0.5
        z = height_at(terr, x, y)
        rot = a + rng.uniform(-0.3, 0.3)
        if toward_osb and rng.random() < 0.7:
            w, d, h = rng.uniform(25, 70), rng.uniform(20, 40), rng.uniform(9, 16)
            cube(bm_by_mat[id(hall)][1], (x, y, z - 2), (w, d, h + 2), rot)
        else:
            if toward_osb:
                continue
            # Apartment blocks: 4-12 storeys, many in clusters; a red roof on the low ones.
            w, d = rng.uniform(12, 26), rng.uniform(10, 16)
            floors = rng.choice([4, 5, 5, 6, 7, 8, 10, 12])
            h = floors * 3.0
            m = rng.choice(walls)
            cube(bm_by_mat[id(m)][1], (x, y, z - 3), (w, d, h + 3), rot)
            if floors <= 6:
                cube(bm_by_mat[id(roof)][1], (x, y, z + h), (w + 0.6, d + 0.6, 1.6), rot)
        count += 1
    for m, bm in bm_by_mat.values():
        add_obj(m.name + "_Blocks", bm, m)
    # Minarets: a few on the hills behind the neighbourhood (Unity -Z, Blender +Y).
    white = mat("Minaret", (0.92, 0.91, 0.88))
    for k in range(5):
        a = math.radians(rng.uniform(40, 140))
        r = rng.uniform(500, 1400)
        x, y = r * math.cos(a), r * math.sin(a)
        z = height_at(terr, x, y)
        bpy.ops.mesh.primitive_cylinder_add(vertices=10, radius=2.0, depth=45, location=(x, y, z + 22.5))
        bpy.context.active_object.data.materials.append(white)
        bpy.ops.mesh.primitive_cone_add(vertices=10, radius1=2.3, depth=8, location=(x, y, z + 49))
        bpy.context.active_object.data.materials.append(mat("Lead", (0.4, 0.42, 0.45)))
        bpy.ops.mesh.primitive_uv_sphere_add(radius=12, location=(x + 18, y, z + 6))
        bpy.context.active_object.data.materials.append(mat("Dome", (0.45, 0.47, 0.5)))
    # Pylons and a radio mast on the ridge to the left of the OSB.
    for k in range(8):
        a = math.radians(-60 + k * 6)
        r = 900
        x, y = r * math.cos(a), r * math.sin(a)
        z = height_at(terr, x, y)
        bpy.ops.mesh.primitive_cone_add(vertices=4, radius1=6, radius2=1, depth=40, location=(x, y, z + 20))
        bpy.context.active_object.data.materials.append(mat("Pylon", (0.35, 0.36, 0.38), 0.5))
    print(f"[Backdrop] {count} distant buildings")


def setup(scene):
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.render.resolution_x, scene.render.resolution_y = RES_X, RES_Y
    scene.view_settings.view_transform = "Standard"
    cam_data = bpy.data.cameras.new("Pano")
    cam_data.type = "PANO"
    cam_data.panorama_type = "EQUIRECTANGULAR"
    cam_data.latitude_min = math.radians(LAT_MIN)
    cam_data.latitude_max = math.radians(LAT_MAX)
    cam_data.longitude_min = -math.pi
    cam_data.longitude_max = math.pi
    cam_data.clip_end = 10000
    cam = bpy.data.objects.new("Pano", cam_data)
    scene.collection.objects.link(cam)
    cam.location = (0, 0, EYE)
    # Panorama cameras look along their local -Z with +Y up; turn it to look level.
    cam.rotation_euler = (math.radians(90), 0, 0)
    scene.camera = cam
    return cam


def calibrate():
    """Two emissive posts, red at Unity +Z (Blender -Y) and green at Unity +X (Blender +X): where do they land?"""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    setup(scene)
    scene.cycles.samples = 4
    scene.render.resolution_x, scene.render.resolution_y = 1024, 64
    for name, pos, col in (("Red", (0, -500, 0), (1, 0, 0)), ("Green", (500, 0, 0), (0, 1, 0))):
        bpy.ops.mesh.primitive_cylinder_add(radius=20, depth=400, location=pos)
        bpy.context.active_object.data.materials.append(mat(name, col, emit=20))
    path = os.path.join(PREVIEW, "backdrop_calibration.png")
    scene.render.filepath = path
    scene.render.image_settings.file_format = "PNG"
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(path)
    px = np.array(img.pixels[:], dtype=np.float32).reshape(64, 1024, 4)
    row = px[32]
    u_red = float(np.argmax(row[:, 0] - row[:, 1]) + 0.5) / 1024
    u_green = float(np.argmax(row[:, 1] - row[:, 0]) + 0.5) / 1024
    # Turning from Unity +Z to +X is a quarter turn clockwise seen from above; sign is the image direction of that.
    d = (u_green - u_red + 0.5) % 1.0 - 0.5
    sign = 1.0 if d > 0 else -1.0
    print(f"[Backdrop] calibration: +Z at u={u_red:.3f}, +X at u={u_green:.3f}, sign {sign}")
    return u_red, sign


def render_strip():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    setup(scene)
    scene.cycles.samples = 48
    scene.cycles.use_denoising = True
    rng = random.Random(4)
    terr = terrain(rng)
    buildings(rng, terr)
    world = bpy.data.worlds.new("Sky")
    scene.world = world
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (*lin(FOG), 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 1.0
    sun = bpy.data.lights.new("Sun", "SUN")
    sun.energy = 1.2
    sun.angle = math.radians(12)  # soft, as the scene's baked light (12 degree shadow angle)
    so = bpy.data.objects.new("Sun", sun)
    # Same direction as the scene's OvercastLight, Euler(55, 30, 0) in Unity: from behind-left, 55 degrees up.
    # (50, 0, 40) lit the city from ahead-right, 170 degrees off (audit 2026-12-09).
    so.rotation_euler = (math.radians(35), 0, math.radians(-150))
    scene.collection.objects.link(so)
    scene.render.image_settings.file_format = "OPEN_EXR"
    scene.render.image_settings.color_depth = "32"
    combined = render_pixels(scene, "backdrop_combined.exr")[..., :3]
    # Second render: every surface shows its distance (haze amount), sky is full haze.
    haze_m = bpy.data.materials.new("Haze")
    haze_m.use_nodes = True
    nt = haze_m.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    cam_node = nt.nodes.new("ShaderNodeCameraData")
    rng_node = nt.nodes.new("ShaderNodeMapRange")
    rng_node.inputs["From Min"].default_value = 200
    rng_node.inputs["From Max"].default_value = 2800
    pw = nt.nodes.new("ShaderNodeMath")
    pw.operation = "POWER"
    pw.inputs[1].default_value = 0.7
    emit = nt.nodes.new("ShaderNodeEmission")
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    nt.links.new(cam_node.outputs["View Distance"], rng_node.inputs["Value"])
    nt.links.new(rng_node.outputs["Result"], pw.inputs[0])
    nt.links.new(pw.outputs[0], emit.inputs["Color"])
    nt.links.new(emit.outputs[0], out.inputs["Surface"])
    scene.view_layers[0].material_override = haze_m
    scene.world.node_tree.nodes["Background"].inputs["Color"].default_value = (1, 1, 1, 1)
    for o in list(scene.objects):
        if o.type == "LIGHT":
            o.hide_render = True
    scene.cycles.samples = 8
    scene.cycles.use_denoising = False
    haze = render_pixels(scene, "backdrop_haze.exr")[..., 0]

    fog = np.array(lin(FOG), np.float32)
    # Light haze only: Unity's own fog adds the rest at 300 m. The sky is cut out (alpha 0), so the skyline is the
    # edge and the camera's fog-coloured background shows above it.
    h = np.clip(haze, 0, 1)[..., None] * 0.25
    rgb = combined * (1 - h) + fog * h
    srgb = np.where(rgb <= 0.0031308, rgb * 12.92, 1.055 * np.power(np.clip(rgb, 0, 1), 1 / 2.4) - 0.055)
    alpha = (haze < 0.985).astype(np.float32)[..., None]
    outpx = np.concatenate([np.clip(srgb, 0, 1), alpha], axis=2)
    tile = bpy.data.images.new("Backdrop", RES_X, RES_Y, alpha=True, float_buffer=False)
    tile.pixels.foreach_set(outpx.ravel())
    path = os.path.join(OUT, "Backdrop.png")
    tile.filepath_raw = path
    tile.file_format = "PNG"
    tile.save()
    tile.filepath_raw = os.path.join(PREVIEW, "backdrop_preview.png")
    tile.save()
    print("[Backdrop] wrote", path)


def render_pixels(scene, name):
    path = os.path.join(PREVIEW, name)
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(path)
    return np.array(img.pixels[:], dtype=np.float32).reshape(RES_Y, RES_X, 4)


def main():
    u_forward, sign = calibrate()
    render_strip()
    with open(os.path.join(OUT, "Backdrop.json"), "w") as f:
        json.dump({"uForward": u_forward, "sign": sign, "latMin": LAT_MIN, "latMax": LAT_MAX, "eye": EYE}, f)


main()

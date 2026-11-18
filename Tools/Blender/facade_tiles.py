# Renders the 3 m x 3 m apartment facade tile of the Working at Height scene from a real 3D bay, with Cycles.
# Run: blender -b --factory-startup --python Tools/Blender/facade_tiles.py -- <project root>
# Output: Assets/Materials/Site/Generated/Facade3_<colour>.png (512 x 512, one bay: floor band at the bottom), and
# Logs/blender/facade_tiles_preview.png.
#
# Why a render and not geometry everywhere: the site's lightmaps are 8 texels/m near the trainee and about 2.4 texels/m
# in the surroundings, too coarse to shade a 12 cm window reveal or the shadow under a sill. So the shading (reveal
# shadows, ambient occlusion, the dark band under the shutter box, rain streaks) is rendered into the texture here, and
# the facade stays a flat box in Unity. The tile layout matches SiteLook.FacadeTexture (window 0.85-2.15 m across,
# 0.9-2.4 m up, shutter box above, slab band at the floor), so the box UVs and window positions stay the same.
#
# Lighting: an overcast sky (rain, scene.md) and a weak, high sun; no hard directional shadow, so the tile reads right on
# every face direction. Exposure is calibrated afterwards: the open wall is scaled to the plaster colour, so the tile's
# colour stays the colour Unity used before and only the 3D shading is added.
import math
import os
import sys

import bpy
import numpy as np

ROOT = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else os.getcwd()
OUT = os.path.join(ROOT, "Assets", "Materials", "Site", "Generated")
PREVIEW = os.path.join(ROOT, "Logs", "blender")
PLASTER = os.path.join(ROOT, "Assets", "ThirdParty", "PolyHaven", "grey_plaster_02", "grey_plaster_02_albedo_1k.jpg")
os.makedirs(OUT, exist_ok=True)
os.makedirs(PREVIEW, exist_ok=True)

BAY = 3.0
SIZE = 512
# Same colours as SiteLook.FacadeColours (sRGB).
COLOURS = {
    "beige": (0.8, 0.72, 0.6),
    "grey": (0.66, 0.7, 0.76),
    "pink": (0.88, 0.66, 0.58),
    "white": (0.9, 0.88, 0.8),
}
BAND = (0.93, 0.91, 0.86)
PVC = (0.86, 0.86, 0.84)
SILL = (0.78, 0.77, 0.74)

# Window opening in tile metres (x across, z up from the floor).
WX0, WX1, WZ0, WZ1 = 0.85, 2.15, 0.9, 2.4
REVEAL = 0.12      # depth of the window reveal
WALL = 0.25        # wall thickness drawn (only the front matters)


def srgb_to_linear(c):
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)


def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def box(name, x0, x1, y0, y1, z0, z1, mat):
    """Axis-aligned box from min/max corners. Facade front is -Y, depth into the wall is +Y."""
    bpy.ops.mesh.primitive_cube_add(size=1, location=((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2))
    o = bpy.context.active_object
    o.name = name
    o.scale = (x1 - x0, y1 - y0, z1 - z0)
    bpy.ops.object.transform_apply(scale=True)
    o.data.materials.append(mat)
    return o


def principled(name, colour, roughness=0.9, specular=0.3):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*srgb_to_linear(colour), 1)
    b.inputs["Roughness"].default_value = roughness
    if "Specular IOR Level" in b.inputs:
        b.inputs["Specular IOR Level"].default_value = specular
    return m


def plaster(name, colour, streaks=True):
    """Plaster photo (1.5 m per repeat) as brightness variation on the colour, plus rain streaks under each sill."""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    n, l = nt.nodes, nt.links
    bsdf = n["Principled BSDF"]
    bsdf.inputs["Roughness"].default_value = 0.95
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.2

    coord = n.new("ShaderNodeTexCoord")
    sep = n.new("ShaderNodeSeparateXYZ")
    l.new(coord.outputs["Object"], sep.inputs[0])
    # Photo mapped on x/z, 1.5 m per repeat.
    mapping = n.new("ShaderNodeMapping")
    mapping.inputs["Scale"].default_value = (1 / 1.5, 1 / 1.5, 1 / 1.5)
    combine = n.new("ShaderNodeCombineXYZ")
    l.new(sep.outputs["X"], combine.inputs["X"])
    l.new(sep.outputs["Z"], combine.inputs["Y"])
    l.new(combine.outputs[0], mapping.inputs["Vector"])
    img = n.new("ShaderNodeTexImage")
    img.image = bpy.data.images.load(PLASTER)
    l.new(mapping.outputs[0], img.inputs["Vector"])
    bw = n.new("ShaderNodeRGBToBW")
    l.new(img.outputs["Color"], bw.inputs[0])
    # shade = lerp(1, clamp(bw / 0.55 linear-ish mean, 0.75, 1.2), 0.45)
    div = n.new("ShaderNodeMath"); div.operation = "DIVIDE"; div.inputs[1].default_value = 0.28
    l.new(bw.outputs[0], div.inputs[0])
    clamp = n.new("ShaderNodeClamp"); clamp.inputs["Min"].default_value = 0.75; clamp.inputs["Max"].default_value = 1.2
    l.new(div.outputs[0], clamp.inputs["Value"])
    shade = n.new("ShaderNodeMapRange")
    shade.inputs["From Min"].default_value = 0; shade.inputs["From Max"].default_value = 1
    shade.inputs["To Min"].default_value = 0.55; shade.inputs["To Max"].default_value = 1.0
    # shade = 0.55 + 0.45 * clamp
    l.new(clamp.outputs[0], shade.inputs["Value"])

    base = n.new("ShaderNodeRGB")
    base.outputs[0].default_value = (*srgb_to_linear(colour), 1)
    mul = n.new("ShaderNodeMix"); mul.data_type = "RGBA"; mul.blend_type = "MULTIPLY"
    mul.inputs["Factor"].default_value = 1.0
    l.new(base.outputs[0], mul.inputs[6])
    shade_rgb = n.new("ShaderNodeCombineColor")
    for i in range(3):
        l.new(shade.outputs[0], shade_rgb.inputs[i])
    l.new(shade_rgb.outputs[0], mul.inputs[7])
    out = mul.outputs[2]

    if streaks:
        # Streak mask: under the sill (x inside the window span, z from 0.3 to the sill), fading downward, broken up by
        # noise stretched vertically, like rain washing dirt off the sill.
        x = n.new("ShaderNodeMath"); x.operation = "FLOORED_MODULO"; x.inputs[1].default_value = BAY
        l.new(sep.outputs["X"], x.inputs[0])
        z = n.new("ShaderNodeMath"); z.operation = "FLOORED_MODULO"; z.inputs[1].default_value = BAY
        l.new(sep.outputs["Z"], z.inputs[0])
        inx = n.new("ShaderNodeMapRange"); inx.interpolation_type = "SMOOTHSTEP"
        inx.inputs["From Min"].default_value = WX0 - 0.05; inx.inputs["From Max"].default_value = WX0 + 0.1
        l.new(x.outputs[0], inx.inputs["Value"])
        inx2 = n.new("ShaderNodeMapRange"); inx2.interpolation_type = "SMOOTHSTEP"
        inx2.inputs["From Min"].default_value = WX1 + 0.05; inx2.inputs["From Max"].default_value = WX1 - 0.1
        l.new(x.outputs[0], inx2.inputs["Value"])
        fz = n.new("ShaderNodeMapRange"); fz.interpolation_type = "SMOOTHSTEP"
        fz.inputs["From Min"].default_value = 0.0; fz.inputs["From Max"].default_value = WZ0 - 0.08
        l.new(z.outputs[0], fz.inputs["Value"])
        cut = n.new("ShaderNodeMath"); cut.operation = "LESS_THAN"; cut.inputs[1].default_value = WZ0 - 0.07
        l.new(z.outputs[0], cut.inputs[0])
        noise = n.new("ShaderNodeTexNoise")
        noise.inputs["Scale"].default_value = 1.0
        nm = n.new("ShaderNodeMapping"); nm.inputs["Scale"].default_value = (14.0, 1.0, 0.8)
        l.new(combine.outputs[0], nm.inputs["Vector"])
        l.new(nm.outputs[0], noise.inputs["Vector"])
        nr = n.new("ShaderNodeMapRange")
        nr.inputs["From Min"].default_value = 0.35; nr.inputs["From Max"].default_value = 0.7
        l.new(noise.outputs["Fac"], nr.inputs["Value"])
        m1 = n.new("ShaderNodeMath"); m1.operation = "MULTIPLY"
        l.new(inx.outputs[0], m1.inputs[0]); l.new(inx2.outputs[0], m1.inputs[1])
        m2 = n.new("ShaderNodeMath"); m2.operation = "MULTIPLY"
        l.new(m1.outputs[0], m2.inputs[0]); l.new(fz.outputs[0], m2.inputs[1])
        m3 = n.new("ShaderNodeMath"); m3.operation = "MULTIPLY"
        l.new(m2.outputs[0], m3.inputs[0]); l.new(cut.outputs[0], m3.inputs[1])
        m4 = n.new("ShaderNodeMath"); m4.operation = "MULTIPLY"
        l.new(m3.outputs[0], m4.inputs[0]); l.new(nr.outputs[0], m4.inputs[1])
        strength = n.new("ShaderNodeMath"); strength.operation = "MULTIPLY"; strength.inputs[1].default_value = 0.35
        l.new(m4.outputs[0], strength.inputs[0])
        dirt = n.new("ShaderNodeMix"); dirt.data_type = "RGBA"; dirt.blend_type = "MULTIPLY"
        l.new(strength.outputs[0], dirt.inputs["Factor"])
        l.new(out, dirt.inputs[6])
        dirt.inputs[7].default_value = (0.35, 0.33, 0.3, 1)
        out = dirt.outputs[2]

    l.new(out, bsdf.inputs["Base Color"])
    return m


def glass_material():
    """Dark window glass reflecting the overcast sky."""
    m = bpy.data.materials.new("Glass")
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    # Clear glass: the dim room and the net curtain show through, the sky reflects on top.
    b.inputs["Base Color"].default_value = (0.9, 0.95, 0.95, 1)
    b.inputs["Roughness"].default_value = 0.03
    b.inputs["Transmission Weight"].default_value = 1.0
    b.inputs["IOR"].default_value = 1.5
    if "Specular IOR Level" in b.inputs:
        b.inputs["Specular IOR Level"].default_value = 0.6
    return m


def build_bay(ox, oz, mats):
    """One bay with its lower-left corner at (ox, oz). The wall front is at y = 0."""
    wall, band, pvc, sill, glass, room, curtain = mats
    # Wall around the opening.
    box("WallL", ox, ox + WX0, 0, WALL, oz + 0.25, oz + BAY, wall)
    box("WallR", ox + WX1, ox + BAY, 0, WALL, oz + 0.25, oz + BAY, wall)
    box("WallB", ox + WX0, ox + WX1, 0, WALL, oz + 0.25, oz + WZ0, wall)
    box("WallT", ox + WX0, ox + WX1, 0, WALL, oz + WZ1 + 0.22, oz + BAY, wall)
    # Slab band at the floor, 2 cm proud of the wall, lighter paint.
    box("Band", ox, ox + BAY, -0.02, WALL, oz, oz + 0.25, band)
    # Shutter box above the window: white PVC, 3 cm proud, with the lowered shutter below it.
    box("ShutterBox", ox + WX0, ox + WX1, -0.03, WALL, oz + WZ1, oz + WZ1 + 0.22, pvc)
    for i in range(9):
        z = oz + WZ1 - 0.035 * (i + 1)
        box(f"Slat{i}", ox + WX0 + 0.02, ox + WX1 - 0.02, REVEAL - 0.04 + (i % 2) * 0.004, REVEAL - 0.02, z, z + 0.032, pvc)
    # Reveal: the opening's sides, plaster.
    box("RevealL", ox + WX0, ox + WX0 + 0.001, 0, REVEAL, oz + WZ0, oz + WZ1, wall)
    box("RevealR", ox + WX1 - 0.001, ox + WX1, 0, REVEAL, oz + WZ0, oz + WZ1, wall)
    # Frame (7 cm) and mullion, PVC, set back in the reveal.
    fy0, fy1 = REVEAL, REVEAL + 0.07
    f = 0.07
    # Pieces only touch, never overlap: overlapping boxes with shared faces render black spots in Cycles.
    box("FrameL", ox + WX0, ox + WX0 + f, fy0, fy1, oz + WZ0 + f, oz + WZ1 - f, pvc)
    box("FrameR", ox + WX1 - f, ox + WX1, fy0, fy1, oz + WZ0 + f, oz + WZ1 - f, pvc)
    box("FrameB", ox + WX0, ox + WX1, fy0, fy1, oz + WZ0, oz + WZ0 + f, pvc)
    box("FrameT", ox + WX0, ox + WX1, fy0, fy1, oz + WZ1 - f, oz + WZ1, pvc)
    box("Mullion", ox + 1.5 - 0.035, ox + 1.5 + 0.035, fy0, fy1, oz + WZ0 + f, oz + WZ1 - f, pvc)
    # Sash frames, slightly proud of the outer frame, so each pane has its own edge.
    for sx0, sx1 in ((WX0 + f, 1.5 - 0.035), (1.5 + 0.035, WX1 - f)):
        s = 0.045
        # Sashes sit 1.5 cm behind the frame face, in front of the glass.
        sy0, sy1 = fy0 + 0.015, fy0 + 0.035
        box("SashL", ox + sx0, ox + sx0 + s, sy0, sy1, oz + WZ0 + f + s, oz + WZ1 - f - s, pvc)
        box("SashR", ox + sx1 - s, ox + sx1, sy0, sy1, oz + WZ0 + f + s, oz + WZ1 - f - s, pvc)
        box("SashB", ox + sx0, ox + sx1, sy0, sy1, oz + WZ0 + f, oz + WZ0 + f + s, pvc)
        box("SashT", ox + sx0, ox + sx1, sy0, sy1, oz + WZ1 - f - s, oz + WZ1 - f, pvc)
    box("Glass", ox + WX0 + f, ox + WX1 - f, fy0 + 0.04, fy0 + 0.045, oz + WZ0 + f, oz + WZ1 - f, glass)
    # Room behind: dark, with a net curtain on one side, seen faintly through the glass.
    box("Room", ox + WX0 - 0.5, ox + WX1 + 0.5, fy1 + 2.5, fy1 + 2.6, oz + 0.3, oz + BAY - 0.1, room)
    box("Curtain", ox + WX0 + 0.05, ox + 1.3, fy1 + 0.08, fy1 + 0.1, oz + WZ0 + 0.1, oz + WZ1 - 0.1, curtain)
    # Sill: stone, sticks out 6 cm, wider than the opening.
    box("Sill", ox + WX0 - 0.07, ox + WX1 + 0.07, -0.06, REVEAL, oz + WZ0 - 0.08, oz + WZ0, sill)


def render_tile(colour_name, colour):
    clear()
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 96
    scene.cycles.use_denoising = True
    scene.render.resolution_x = SIZE
    scene.render.resolution_y = SIZE
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.render.image_settings.file_format = "OPEN_EXR"
    scene.render.image_settings.color_depth = "32"

    mats = (
        plaster("Wall_" + colour_name, colour),
        plaster("Band", BAND, streaks=False),
        principled("PVC", PVC, 0.45, 0.4),
        principled("Sill", SILL, 0.7),
        glass_material(),
        principled("Room", (0.05, 0.045, 0.04), 1.0),
        principled("Curtain", (0.75, 0.73, 0.68), 1.0),
    )
    # 3 x 3 bays so the centre bay gets the occlusion of its neighbours, and the tile repeats seamlessly.
    for ix in (-1, 0, 1):
        for iz in (-1, 0, 1):
            build_bay(ix * BAY, iz * BAY, mats)

    world = bpy.data.worlds.new("Overcast")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    # Overcast: brighter overhead than at the horizon; a sky gradient from the view's z.
    sky = world.node_tree.nodes.new("ShaderNodeTexGradient")
    sky.gradient_type = "LINEAR"
    tc = world.node_tree.nodes.new("ShaderNodeTexCoord")
    mp = world.node_tree.nodes.new("ShaderNodeMapping")
    mp.inputs["Rotation"].default_value = (0, math.pi / 2, 0)  # gradient along z (x after the turn)
    world.node_tree.links.new(tc.outputs["Generated"], mp.inputs["Vector"])
    world.node_tree.links.new(mp.outputs[0], sky.inputs["Vector"])
    ramp = world.node_tree.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].color = (0.25, 0.27, 0.3, 1)
    ramp.color_ramp.elements[1].color = (1.0, 1.02, 1.05, 1)
    world.node_tree.links.new(sky.outputs["Fac"], ramp.inputs["Fac"])
    world.node_tree.links.new(ramp.outputs["Color"], bg.inputs["Color"])
    bg.inputs["Strength"].default_value = 1.0

    sun_data = bpy.data.lights.new("Sun", "SUN")
    sun_data.energy = 0.8
    sun_data.angle = math.radians(25)
    sun = bpy.data.objects.new("Sun", sun_data)
    scene.collection.objects.link(sun)
    # High and from the front: sills and the shutter box cast a soft shadow straight down.
    sun.rotation_euler = (math.radians(30), 0, 0)

    cam_data = bpy.data.cameras.new("Cam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = BAY
    cam = bpy.data.objects.new("Cam", cam_data)
    scene.collection.objects.link(cam)
    cam.location = (BAY / 2, -10, BAY / 2)
    cam.rotation_euler = (math.radians(90), 0, 0)
    scene.camera = cam

    exr = os.path.join(PREVIEW, f"facade_{colour_name}.exr")
    scene.render.filepath = exr
    bpy.ops.render.render(write_still=True)

    img = bpy.data.images.load(exr)
    px = np.array(img.pixels[:], dtype=np.float32).reshape(SIZE, SIZE, 4)  # rows bottom to top
    # Calibrate: the open wall left of the window, 1.2-2.2 m up, should average the plaster's linear colour
    # times the photo's mean shade, like the old generated tile.
    x0, x1 = int(0.1 / BAY * SIZE), int(0.6 / BAY * SIZE)
    y0, y1 = int(1.2 / BAY * SIZE), int(2.2 / BAY * SIZE)
    measured = px[y0:y1, x0:x1, :3].mean(axis=(0, 1))
    target_lin = np.array(srgb_to_linear(colour)) * 0.97
    scale = float(target_lin.mean() / max(1e-4, measured.mean()))
    rgb = np.clip(px[..., :3] * scale, 0, 1)
    srgb = np.where(rgb <= 0.0031308, rgb * 12.92, 1.055 * np.power(rgb, 1 / 2.4) - 0.055)
    out = np.concatenate([srgb, np.ones((SIZE, SIZE, 1), np.float32)], axis=2)

    tile = bpy.data.images.new(f"Facade3_{colour_name}", SIZE, SIZE, alpha=True, float_buffer=False)
    tile.colorspace_settings.name = "sRGB"
    tile.pixels.foreach_set(out.ravel())
    path = os.path.join(OUT, f"Facade3_{colour_name}.png")
    tile.filepath_raw = path
    tile.file_format = "PNG"
    tile.save()
    print(f"[facade] {colour_name}: exposure scale {scale:.3f}, wrote {path}")
    return out


def main():
    tiles = [render_tile(name, c) for name, c in COLOURS.items()]
    # Preview: the four tiles side by side, each repeated 3 x 2 like a block face.
    rows = []
    for t in tiles:
        strip = np.concatenate([np.concatenate([t] * 3, axis=1)] * 2, axis=0)
        rows.append(strip)
    sheet = np.concatenate(rows, axis=1)
    h, w = sheet.shape[:2]
    prev = bpy.data.images.new("facade_preview", w, h, alpha=True, float_buffer=False)
    prev.pixels.foreach_set(sheet.ravel())
    prev.filepath_raw = os.path.join(PREVIEW, "facade_tiles_preview.png")
    prev.file_format = "PNG"
    prev.save()
    print("[facade] preview", prev.filepath_raw)


main()

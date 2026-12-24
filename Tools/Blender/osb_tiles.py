# Renders the OSB hall wall tile of the Working at Height scene from a real 3D wall, with Cycles.
# Run: blender -b --factory-startup --python Tools/Blender/osb_tiles.py -- <project root>
# Add --reuse to keep the last renders (Logs/blender/osb_*.exr) and only redo the weathering.
# Output: Assets/Materials/Site/Generated/Osb_<colour>.png (768 x 1152: a 12 m wide, 18 m tall wall section) and
# Logs/blender/osb_tiles_preview.png.
#
# The wall section, bottom up: a concrete plinth, trapezoidal steel cladding (ribs every 25 cm), a sectional loading
# door with rubber dock bumpers in the left bay, a steel personnel door and a downpipe in the right bay, and a ribbon of
# polycarbonate windows at 8-9.2 m. Halls are 11-18 m tall, so the ribbon is always on the wall and the top is cut by the
# hall's own height. As with the apartment tiles, shading is rendered into the texture (the OSB lightmap is far too
# coarse for ribs), and the exposure is calibrated so the open cladding keeps the colour Unity used before.
import math
import os
import sys

import bpy
import numpy as np

ROOT = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else os.getcwd()
OUT = os.path.join(ROOT, "Assets", "Materials", "Site", "Generated")
PREVIEW = os.path.join(ROOT, "Logs", "blender")
os.makedirs(OUT, exist_ok=True)
os.makedirs(PREVIEW, exist_ok=True)

TW, TH = 12.0, 18.0
RX, RY = 768, 1152
COLOURS = {"white": (0.82, 0.83, 0.84), "grey": (0.66, 0.68, 0.7), "bluegrey": (0.6, 0.66, 0.74)}


def lin(c):
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)


def mat(name, colour, rough=0.5, metallic=0.0, transmission=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*lin(colour), 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metallic
    if transmission:
        b.inputs["Transmission Weight"].default_value = transmission
    return m


def box(x0, x1, y0, y1, z0, z1, m):
    """Wall front is -Y; depth into the wall is +Y."""
    bpy.ops.mesh.primitive_cube_add(size=1, location=((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2))
    o = bpy.context.active_object
    o.scale = (x1 - x0, y1 - y0, z1 - z0)
    bpy.ops.object.transform_apply(scale=True)
    o.data.materials.append(m)
    return o


def cladding(x0, x1, z0, z1, m):
    """Trapezoidal sheet: a back plane and a raised rib every 25 cm (rib 9 cm wide, 3.5 cm deep)."""
    box(x0, x1, 0.0, 0.05, z0, z1, m)
    x = x0 + 0.125
    while x < x1 - 0.05:
        # Trapezoid approximated by a rib with bevelled sides: a narrow front and two slanted strips.
        box(x - 0.03, x + 0.03, -0.035, 0.0, z0, z1, m)
        for s in (-1, 1):
            bpy.ops.mesh.primitive_cube_add(size=1, location=(x + s * 0.042, -0.0175, (z0 + z1) / 2))
            o = bpy.context.active_object
            o.scale = (0.03, 0.004, z1 - z0)
            o.rotation_euler = (0, 0, s * math.radians(-50))
            bpy.ops.object.transform_apply(scale=True, rotation=True)
            o.data.materials.append(m)
        x += 0.25


def build(colour):
    clad = mat("Cladding", colour, 0.45, metallic=0.3)
    concrete = mat("Plinth", (0.62, 0.61, 0.58), 0.9)
    door = mat("Door", tuple(c * 0.97 for c in colour), 0.4, metallic=0.3)
    rubber = mat("Rubber", (0.05, 0.05, 0.05), 0.8)
    steel = mat("Steel", (0.45, 0.47, 0.5), 0.4, metallic=0.8)
    poly = mat("Poly", (0.75, 0.8, 0.82), 0.25, transmission=0.6)
    dark = mat("Inside", (0.03, 0.03, 0.035), 1.0)
    frame = mat("Frame", (0.3, 0.32, 0.35), 0.4, metallic=0.6)
    yellow = mat("Yellow", (0.9, 0.7, 0.1), 0.6)

    # Draw three tiles side by side and vertically twice the plinth-less part, so the centre has its neighbours'
    # occlusion; only the centre tile is rendered.
    for ox in (-TW, 0.0, TW):
        box(ox, ox + TW, -0.08, 0.1, 0, 0.6, concrete)
        # Cladding with openings: loading door (x 1.5-5.5, z 0.6-5.1) and ribbon window (z 8-9.2) left open.
        cladding(ox, ox + 1.5, 0.6, 8.0, clad)
        cladding(ox + 5.5, ox + 8.0, 0.6, 8.0, clad)
        cladding(ox + 9.0, ox + TW, 0.6, 8.0, clad)
        cladding(ox + 8.0, ox + 9.0, 2.7, 8.0, clad)
        cladding(ox + 1.5, ox + 5.5, 5.1, 8.0, clad)
        cladding(ox, ox + TW, 9.2, TH, clad)
        # Loading door: sectional panels, a dark gap above the dock, rubber bumpers and yellow-black guards.
        for i in range(6):
            z0 = 0.6 + i * 0.75
            box(ox + 1.5, ox + 5.5, 0.12, 0.16, z0 + 0.01, z0 + 0.74, door)
            box(ox + 1.5, ox + 5.5, 0.11, 0.12, z0 + 0.36, z0 + 0.39, door)
        box(ox + 1.4, ox + 1.5, -0.05, 0.16, 0.6, 5.2, frame)
        box(ox + 5.5, ox + 5.6, -0.05, 0.16, 0.6, 5.2, frame)
        box(ox + 1.4, ox + 5.6, -0.05, 0.16, 5.1, 5.25, frame)
        for x in (1.8, 5.2):
            box(ox + x - 0.13, ox + x + 0.13, -0.22, 0.0, 0.55, 0.95, rubber)
        for x in (1.25, 5.75):
            box(ox + x - 0.08, ox + x + 0.08, -0.25, -0.1, 0.0, 1.1, yellow)
            for k in range(4):
                box(ox + x - 0.081, ox + x + 0.081, -0.251, -0.099, 0.1 + k * 0.27, 0.22 + k * 0.27, rubber)
        # Personnel door in the right bay.
        box(ox + 8.0, ox + 9.0, 0.0, 0.05, 0.6, 2.7, mat("PDoor", (0.35, 0.42, 0.52), 0.4, metallic=0.4))
        box(ox + 8.85, ox + 8.95, -0.02, 0.06, 1.55, 1.6, frame)
        box(ox + 7.95, ox + 9.05, -0.04, 0.06, 2.7, 2.78, frame)
        # Small canopy over the personnel door.
        box(ox + 7.7, ox + 9.3, -0.9, 0.0, 2.95, 3.02, frame)
        # Ribbon window: frames every 1.5 m, polycarbonate panes, dark inside.
        box(ox, ox + TW, 0.3, 0.32, 8.0, 9.2, dark)
        box(ox, ox + TW, 0.02, 0.03, 8.05, 9.15, poly)
        for k in range(9):
            x = ox + k * 1.5
            box(x - 0.03, x + 0.03, -0.02, 0.05, 8.0, 9.2, frame)
        box(ox, ox + TW, -0.08, 0.05, 7.92, 8.0, frame)
        box(ox, ox + TW, -0.03, 0.05, 9.2, 9.26, frame)
        # Downpipe at the tile's right edge with brackets.
        box(ox + 11.85, ox + 11.97, -0.2, -0.08, 0.1, TH, steel)
        for z in (2.0, 5.0, 8.5, 12.0, 15.0):
            box(ox + 11.83, ox + 11.99, -0.2, 0.0, z, z + 0.04, steel)


def render(name, colour):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 64
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = RX, RY
    scene.view_settings.view_transform = "Standard"
    scene.render.image_settings.file_format = "OPEN_EXR"
    scene.render.image_settings.color_depth = "32"
    build(colour)

    world = bpy.data.worlds.new("Overcast")
    scene.world = world
    world.use_nodes = True
    nt = world.node_tree
    tc = nt.nodes.new("ShaderNodeTexCoord")
    mp = nt.nodes.new("ShaderNodeMapping")
    mp.inputs["Rotation"].default_value = (0, math.pi / 2, 0)
    grad = nt.nodes.new("ShaderNodeTexGradient")
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].color = (0.25, 0.27, 0.3, 1)
    ramp.color_ramp.elements[1].color = (1.0, 1.02, 1.05, 1)
    nt.links.new(tc.outputs["Generated"], mp.inputs["Vector"])
    nt.links.new(mp.outputs[0], grad.inputs["Vector"])
    nt.links.new(grad.outputs["Fac"], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], nt.nodes["Background"].inputs["Color"])
    sun_data = bpy.data.lights.new("Sun", "SUN")
    sun_data.energy = 0.8
    sun_data.angle = math.radians(25)
    sun = bpy.data.objects.new("Sun", sun_data)
    sun.rotation_euler = (math.radians(30), 0, math.radians(15))
    scene.collection.objects.link(sun)

    cam_data = bpy.data.cameras.new("Cam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = TH  # the taller side
    cam = bpy.data.objects.new("Cam", cam_data)
    scene.collection.objects.link(cam)
    cam.location = (TW / 2, -20, TH / 2)
    cam.rotation_euler = (math.radians(90), 0, 0)
    scene.camera = cam
    exr = os.path.join(PREVIEW, f"osb_{name}.exr")
    scene.render.filepath = exr
    if "--reuse" not in sys.argv or not os.path.exists(exr):
        bpy.ops.render.render(write_still=True)

    img = bpy.data.images.load(exr)
    px = np.array(img.pixels[:], dtype=np.float32).reshape(RY, RX, 4)
    # Calibrate on open cladding: x 6.5-7.5 m, z 3-7 m.
    x0, x1 = int(6.5 / TW * RX), int(7.5 / TW * RX)
    y0, y1 = int(3 / TH * RY), int(7 / TH * RY)
    scale = float(np.mean(lin(colour)) / max(1e-4, px[y0:y1, x0:x1, :3].mean()))
    rgb = np.clip(px[..., :3] * scale, 0, 1)
    srgb = np.where(rgb <= 0.0031308, rgb * 12.92, 1.055 * np.power(rgb, 1 / 2.4) - 0.055)
    srgb = weather(srgb, list(COLOURS).index(name) + 11)
    out = np.concatenate([srgb, np.ones((RY, RX, 1), np.float32)], axis=2)
    tile = bpy.data.images.new(f"Osb_{name}", RX, RY, alpha=True, float_buffer=False)
    tile.pixels.foreach_set(out.ravel())
    path = os.path.join(OUT, f"Osb_{name}.png")
    tile.filepath_raw = path
    tile.file_format = "PNG"
    tile.save()
    print(f"[osb] {name}: exposure {scale:.3f} -> {path}")
    return out


def weather(srgb, seed):
    """Years of rain on the clean render: splash dirt over the plinth, run-off streaks under the window ribbon and from
    the eaves, faint blotches. Multiplied in, so ribs and doors keep their shading; it wraps in x like the tile."""
    rng = np.random.default_rng(seed)
    x = np.arange(RX) / RX
    z = (np.arange(RY) + 0.5) / RY * TH

    def wave(terms, lowest, highest):
        out = np.zeros(RX)
        for _ in range(terms):
            out += np.sin(2 * math.pi * (rng.integers(lowest, highest) * x + rng.random()))
        return 0.5 + 0.5 * out / terms

    dirt = np.zeros((RY, RX))
    dirt += np.exp(-z / 1.1)[:, None] * (0.30 + 0.35 * wave(6, 2, 24))[None, :]
    for top, count, longest in ((8.0, 40, 6.5), (TH, 46, 9.9)):
        for _ in range(count):
            centre, width = rng.random(), rng.uniform(0.006, 0.030)
            length, strength = rng.uniform(0.35 * longest, longest), rng.uniform(0.08, 0.30)
            across = np.abs((x - centre + 0.5) % 1.0 - 0.5) / width
            down = (top - z) / length
            fade = np.where((down >= 0) & (down < 1), (1 - down) ** 1.3, 0.0)
            dirt += strength * fade[:, None] * np.exp(-across**2 * 2)[None, :]
    dirt += 0.12 * wave(5, 1, 5)[None, :] * (0.5 + 0.5 * np.sin(z * 0.9 + 1.0))[:, None]
    dirt = np.clip(dirt, 0, 0.65)[..., None]
    tint = np.array([0.40, 0.40, 0.36], np.float32)
    return (srgb * (1 - dirt) + srgb * tint * dirt).astype(np.float32)


def main():
    tiles = [render(n, c) for n, c in COLOURS.items()]
    sheet = np.concatenate(tiles, axis=1)
    h, w = sheet.shape[:2]
    prev = bpy.data.images.new("osb_preview", w, h, alpha=True, float_buffer=False)
    prev.pixels.foreach_set(sheet.ravel())
    prev.filepath_raw = os.path.join(PREVIEW, "osb_tiles_preview.png")
    prev.file_format = "PNG"
    prev.save()


main()

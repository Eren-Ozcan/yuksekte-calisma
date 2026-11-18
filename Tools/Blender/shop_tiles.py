# Renders shop windows for the ground floors of the apartment blocks, from real 3D shop interiors, with Cycles.
# Run: blender -b --factory-startup --python Tools/Blender/shop_tiles.py -- <project root>
# Output: Assets/Materials/Site/Generated/Shop_<kind>.png (1024 x 352: a 6 m x 2.2 m storefront) and
# Logs/blender/shop_tiles_preview.png.
#
# Each storefront: an aluminium frame with a glass door at one end, the lit interior behind the glass (shelves with
# goods, a counter, ceiling panel lights) and the overcast street reflected on the glass. In Unity the image goes on a
# quad in front of the shop's glass box (SiteDetails.Shopfront), with the same image as a soft emission, so the shops
# read as lit on a dark rainy evening. Kinds follow the street references: bakkal/market, eczane, kuafor, cafe/firin,
# emlak (an office with desks).
import math
import os
import random
import sys

import bpy
import numpy as np

ROOT = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else os.getcwd()
OUT = os.path.join(ROOT, "Assets", "Materials", "Site", "Generated")
PREVIEW = os.path.join(ROOT, "Logs", "blender")
os.makedirs(OUT, exist_ok=True)
os.makedirs(PREVIEW, exist_ok=True)

W, H = 6.0, 2.2          # storefront size, metres
RES_X, RES_Y = 1024, 352  # 6 : 2.2 is 1024 : 375; the image is cropped a little at the top (frame head)
DEPTH = 5.0              # shop depth


def lin(c):
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)


def mat(name, colour, rough=0.8, emit=0.0, metallic=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*lin(colour), 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metallic
    if emit > 0:
        b.inputs["Emission Color"].default_value = (*lin(colour), 1)
        b.inputs["Emission Strength"].default_value = emit
    return m


def box(x0, x1, y0, y1, z0, z1, m):
    """Front of the shop is -Y; the glass is at y = 0, the interior at y > 0."""
    bpy.ops.mesh.primitive_cube_add(size=1, location=((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2))
    o = bpy.context.active_object
    o.scale = (x1 - x0, y1 - y0, z1 - z0)
    bpy.ops.object.transform_apply(scale=True)
    o.data.materials.append(m)
    return o


def goods(rng, x0, x1, y0, z0, height, palette, depth=0.3):
    """A row of boxes and bottles on a shelf, colours from the palette."""
    x = x0
    while x < x1 - 0.05:
        w = rng.uniform(0.05, 0.16)
        h = rng.uniform(0.3, 1.0) * height
        c = rng.choice(palette)
        box(x, min(x + w, x1), y0, y0 + depth * rng.uniform(0.6, 1.0), z0, z0 + h, c)
        x += w + rng.uniform(0.0, 0.015)


def shelves(rng, x0, x1, y_back, levels, top, palette, shelf_m):
    box(x0, x1, y_back, y_back + 0.4, 0, top, shelf_m)  # back panel / unit
    for i in range(levels):
        z = 0.15 + i * (top - 0.2) / levels
        box(x0, x1, y_back - 0.42, y_back, z - 0.02, z, shelf_m)
        goods(rng, x0 + 0.02, x1 - 0.02, y_back - 0.4, z, (top - 0.2) / levels * 0.8, palette)


def build(kind, seed):
    rng = random.Random(seed)
    alu = mat("Alu", (0.62, 0.63, 0.65), 0.35, metallic=0.8)
    floor = mat("Floor", (0.72, 0.7, 0.66), 0.4)
    wall = mat("Wall", (0.9, 0.89, 0.86), 0.9)
    ceiling = mat("Ceiling", (0.92, 0.92, 0.9), 0.9)
    light = mat("Panel", (1.0, 0.97, 0.9), 0.5, emit=14.0)
    shelf_m = mat("Shelf", (0.85, 0.85, 0.83), 0.6)
    wood = mat("Wood", (0.55, 0.38, 0.24), 0.6)
    bright = [mat(f"G{i}", c, 0.5) for i, c in enumerate(
        [(0.85, 0.15, 0.12), (0.95, 0.75, 0.1), (0.15, 0.4, 0.8), (0.2, 0.6, 0.25), (0.95, 0.95, 0.92),
         (0.95, 0.5, 0.1), (0.5, 0.2, 0.55), (0.1, 0.1, 0.1), (0.75, 0.85, 0.9)])]
    pale = [mat(f"P{i}", c, 0.5) for i, c in enumerate(
        [(0.95, 0.95, 0.95), (0.85, 0.9, 0.95), (0.9, 0.95, 0.9), (0.95, 0.85, 0.85), (0.3, 0.6, 0.4)])]

    # Room.
    box(-1, W + 1, 0, DEPTH, -0.1, 0, floor)
    box(-1, W + 1, DEPTH, DEPTH + 0.1, 0, 3, wall)
    box(-0.1, 0, 0, DEPTH, 0, 3, wall)
    box(W, W + 0.1, 0, DEPTH, 0, 3, wall)
    box(-1, W + 1, 0, DEPTH, 2.8, 2.9, ceiling)
    for x in (1.0, 3.0, 5.0):
        for y in (1.2, 3.4):
            box(x - 0.3, x + 0.3, y - 0.3, y + 0.3, 2.78, 2.8, light)

    if kind == "market":
        shelves(rng, 0.1, W - 0.1, DEPTH - 0.4, 5, 2.1, bright, shelf_m)
        for x0 in (1.0, 3.4):
            for side in (0, 1):
                y = 2.0 + side * 0.5
                box(x0, x0 + 1.6, y, y + 0.05, 0, 1.5, shelf_m)
            shelves(rng, x0, x0 + 1.6, 2.0, 3, 1.5, bright, shelf_m)
        # Drinks fridge with a glowing front, counter by the door.
        box(4.9, 5.9, 0.6, 1.4, 0, 2.0, mat("Fridge", (0.75, 0.85, 0.9), 0.2, emit=0.6))
        box(0.2, 1.6, 0.5, 1.1, 0, 1.0, wood)
    elif kind == "eczane":
        shelves(rng, 0.1, W - 0.1, DEPTH - 0.4, 6, 2.3, pale, shelf_m)
        box(0.8, 5.2, 2.2, 2.8, 0, 1.0, mat("Counter", (0.95, 0.95, 0.95), 0.3))
        box(0.8, 5.2, 2.2, 2.8, 1.0, 1.04, mat("CounterTop", (0.3, 0.6, 0.4), 0.3))
    elif kind == "kuafor":
        mirror = mat("Mirror", (0.9, 0.9, 0.92), 0.02, metallic=1.0)
        chair = mat("Chair", (0.1, 0.1, 0.1), 0.4)
        for x in (1.0, 2.6, 4.2):
            box(x, x + 1.0, DEPTH - 0.15, DEPTH - 0.1, 0.9, 2.0, mirror)
            box(x, x + 1.0, DEPTH - 0.55, DEPTH - 0.15, 0.85, 0.9, wood)
            box(x + 0.25, x + 0.75, DEPTH - 1.4, DEPTH - 0.9, 0.0, 0.55, chair)
            box(x + 0.25, x + 0.75, DEPTH - 0.95, DEPTH - 0.85, 0.55, 1.2, chair)
        box(0.1, 0.9, 0.6, 1.4, 0, 1.0, wood)
    elif kind == "cafe":
        # Bakery / cafe: a long glass display counter of bread and pastries, tables in front.
        bread = [mat(f"B{i}", c, 0.7) for i, c in enumerate([(0.78, 0.55, 0.28), (0.85, 0.65, 0.35), (0.6, 0.38, 0.18)])]
        box(0.5, W - 0.5, 3.0, 3.6, 0, 0.9, wood)
        goods(rng, 0.6, W - 0.6, 3.05, 0.9, 0.25, bread, depth=0.5)
        shelves(rng, 0.2, W - 0.2, DEPTH - 0.4, 3, 2.0, bread, wood)
        table = mat("Table", (0.25, 0.2, 0.17), 0.5)
        for x in (1.2, 3.0, 4.8):
            box(x - 0.35, x + 0.35, 1.0, 1.7, 0.72, 0.75, table)
            box(x - 0.03, x + 0.03, 1.32, 1.38, 0, 0.72, table)
            for dx in (-0.45, 0.45):
                box(x + dx - 0.18, x + dx + 0.18, 1.18, 1.52, 0, 0.45, table)
    else:  # emlak: an office, desks with screens, posters of flats on the window
        desk = mat("Desk", (0.92, 0.92, 0.9), 0.4)
        screen = mat("Screen", (0.6, 0.75, 0.95), 0.2, emit=2.0)
        for x in (1.0, 3.6):
            box(x, x + 1.4, 2.2, 2.9, 0.72, 0.76, desk)
            box(x + 0.5, x + 1.0, 2.75, 2.8, 0.8, 1.15, screen)
            box(x + 0.4, x + 1.0, 3.2, 3.7, 0, 0.9, mat("OfficeChair", (0.15, 0.15, 0.18), 0.4))
        box(0.2, W - 0.2, DEPTH - 0.1, DEPTH - 0.05, 1.0, 2.2, mat("Board", (0.25, 0.35, 0.55), 0.6))
        poster_m = [mat(f"Poster{i}", c, 0.6) for i, c in enumerate([(0.95, 0.95, 0.95), (0.95, 0.9, 0.7)])]
        for i in range(6):
            x = 0.4 + i * 0.85
            box(x, x + 0.6, 0.02, 0.03, 1.1, 1.9, poster_m[i % 2])

    # Storefront: aluminium frame, mullions, a door at the left end with a push bar, glass.
    f = 0.06
    box(0, W, -0.06, 0.02, 0, 0.12, alu)        # sill
    box(0, W, -0.06, 0.02, H - f, H, alu)       # head
    box(0, f, -0.06, 0.02, 0, H, alu)
    box(W - f, W, -0.06, 0.02, 0, H, alu)
    door = 1.0
    for x in (door, door + 1.65, door + 3.35):
        box(x - f / 2, x + f / 2, -0.06, 0.02, 0, H, alu)
    box(f, door - f / 2, -0.07, -0.05, 0.98, 1.02, alu)  # push bar
    glass = bpy.data.materials.new("Glass")
    glass.use_nodes = True
    g = glass.node_tree.nodes["Principled BSDF"]
    g.inputs["Base Color"].default_value = (0.95, 0.97, 0.97, 1)
    g.inputs["Roughness"].default_value = 0.02
    g.inputs["Transmission Weight"].default_value = 1.0
    g.inputs["IOR"].default_value = 1.5
    box(0, W, -0.02, -0.01, 0.12, H - f, glass)


def render(kind, seed):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 64
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = RES_X, RES_Y
    scene.view_settings.view_transform = "Standard"
    scene.render.image_settings.file_format = "PNG"
    build(kind, seed)

    world = bpy.data.worlds.new("Street")
    scene.world = world
    world.use_nodes = True
    # A dim rainy evening outside: the glass reflects a grey street, the shop is lit from inside.
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.22, 0.23, 0.25, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.6

    cam_data = bpy.data.cameras.new("Cam")
    # Perspective from across the street, so the interior has depth; the glass plane fills the image exactly.
    dist = 7.0
    cam_data.sensor_fit = "HORIZONTAL"
    cam_data.angle = 2 * math.atan((W / 2) / dist)
    cam = bpy.data.objects.new("Cam", cam_data)
    scene.collection.objects.link(cam)
    cam.location = (W / 2, -dist, (W * RES_Y / RES_X) / 2)
    cam.rotation_euler = (math.radians(90), 0, 0)
    scene.camera = cam
    path = os.path.join(OUT, f"Shop_{kind}.png")
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print(f"[shop] {kind} -> {path}")
    return path


def main():
    kinds = ["market", "eczane", "kuafor", "cafe", "emlak"]
    paths = [render(k, i + 1) for i, k in enumerate(kinds)]
    sheet = []
    for p in paths:
        img = bpy.data.images.load(p)
        a = np.array(img.pixels[:], dtype=np.float32).reshape(RES_Y, RES_X, 4)
        sheet.append(a)
    full = np.concatenate(sheet[::-1], axis=0)  # first kind on top
    h, w = full.shape[:2]
    prev = bpy.data.images.new("shop_preview", w, h, alpha=True)
    prev.pixels.foreach_set(full.ravel())
    prev.filepath_raw = os.path.join(PREVIEW, "shop_tiles_preview.png")
    prev.file_format = "PNG"
    prev.save()
    print("[shop] preview", prev.filepath_raw)


main()

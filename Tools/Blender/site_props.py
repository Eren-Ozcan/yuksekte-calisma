# Builds the construction-site props of the Working at Height scene in Blender, from code, and exports them as FBX.
# Run: blender -b --factory-startup --python Tools/Blender/site_props.py -- <project root>
# Output: Assets/Models/SiteProps/<prop>.fbx, PropsPalette.png, and Logs/blender/site_props_preview.png.
#
# Same scheme as vehicles.py: one mesh per prop, one shared palette material; faces are coloured by pointing their UVs
# at the centre of an 8 px palette cell; palette alpha is smoothness. Units are metres, origin on the ground at the
# prop's centre, front is -Y in Blender (+Z in Unity).
#
# Props follow Turkish sites (turkey-street-references): horizontal-hole red clay bricks (19 x 19 x 13.5 cm) on a
# pallet, grey paper cement bags, a stack of film-faced plywood, adjustable steel props (blue outer tube, galvanised
# inner tube, pin and collar), a bundle of ribbed rebar on timber sleepers, a black rubber mortar tub.
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Vector

ROOT = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else os.getcwd()
OUT = os.path.join(ROOT, "Assets", "Models", "SiteProps")
PREVIEW = os.path.join(ROOT, "Logs", "blender")
os.makedirs(OUT, exist_ok=True)
os.makedirs(PREVIEW, exist_ok=True)

CELL = 8
COLS, ROWS = 8, 2
PALETTE = {
    "pallet": ((0.52, 0.4, 0.27), 0.15),
    "pallet_dark": ((0.33, 0.25, 0.17), 0.1),
    "brick": ((0.69, 0.36, 0.24), 0.12),
    "brick_hole": ((0.16, 0.08, 0.06), 0.05),
    "plywood_face": ((0.42, 0.25, 0.14), 0.45),   # film-faced, brown-red, a bit shiny when wet
    "plywood_edge": ((0.78, 0.64, 0.42), 0.15),
    "bag": ((0.74, 0.73, 0.7), 0.1),
    "bag_print": ((0.7, 0.16, 0.13), 0.1),
    "steel_blue": ((0.16, 0.3, 0.55), 0.45),
    "galvanised": ((0.62, 0.64, 0.66), 0.55),
    "orange": ((0.85, 0.42, 0.08), 0.4),
    "rust": ((0.36, 0.2, 0.12), 0.25),
    "timber": ((0.45, 0.36, 0.26), 0.12),
    "rubber": ((0.21, 0.21, 0.215), 0.35),   # worn and dusty; at 0.06 the tub was a black hole from the slab
    "mortar": ((0.55, 0.55, 0.53), 0.5),
    "strap": ((0.12, 0.32, 0.2), 0.3),
}
NAMES = list(PALETTE.keys())


def cell_uv(name):
    i = NAMES.index(name)
    cx, cy = i % COLS, i // COLS
    return ((cx + 0.5) / COLS, 1.0 - (cy + 0.5) / ROWS)


def write_palette():
    w, h = COLS * CELL, ROWS * CELL
    img = bpy.data.images.new("PropsPalette", w, h, alpha=True)
    px = [0.0] * (w * h * 4)
    for i, name in enumerate(NAMES):
        (r, g, b), a = PALETTE[name]
        cx, cy = i % COLS, i // COLS
        for y in range(CELL):
            for x in range(CELL):
                yy = (ROWS - 1 - cy) * CELL + y
                k = (yy * w + cx * CELL + x) * 4
                px[k:k + 4] = [r, g, b, a]
    img.pixels = px
    img.filepath_raw = os.path.join(OUT, "PropsPalette.png")
    img.file_format = "PNG"
    img.save()
    return img


class Builder:
    def __init__(self):
        self.bm = bmesh.new()
        self.part = self.bm.faces.layers.int.new("part")

    def _face(self, verts, part):
        f = self.bm.faces.new(verts)
        f[self.part] = NAMES.index(part)
        return f

    def box(self, center, size, part, sides=None, top=None, rot_z=0.0, bevel=0.0, segments=2):
        """Box; `sides` colours the four vertical faces, `top` the top and bottom (default: part)."""
        cx, cy, cz = center
        sx, sy, sz = (s / 2 for s in size)
        c, s = math.cos(rot_z), math.sin(rot_z)

        def p(x, y, z):
            return (cx + x * c - y * s, cy + x * s + y * c, cz + z)

        v = [self.bm.verts.new(p(x * sx, y * sy, z * sz)) for x in (-1, 1) for y in (-1, 1) for z in (-1, 1)]
        side, cap = sides or part, top or part
        faces = [
            self._face([v[0], v[2], v[6], v[4]], cap),   # bottom
            self._face([v[1], v[5], v[7], v[3]], cap),   # top
            self._face([v[0], v[4], v[5], v[1]], side),  # -y
            self._face([v[2], v[3], v[7], v[6]], side),  # +y
            self._face([v[0], v[1], v[3], v[2]], side),  # -x
            self._face([v[4], v[6], v[7], v[5]], side),  # +x
        ]
        if bevel > 0:
            edges = list({e for f in faces for e in f.edges})
            bmesh.ops.bevel(self.bm, geom=edges, offset=bevel, segments=segments, affect="EDGES", profile=0.6)
        return faces

    def quad(self, corners, part):
        return self._face([self.bm.verts.new(c) for c in corners], part)

    def cylinder(self, a, b, radius, part, sides=10, caps=True):
        """Cylinder from point a to point b."""
        a, b = Vector(a), Vector(b)
        axis = (b - a).normalized()
        ref = Vector((0, 0, 1)) if abs(axis.z) < 0.9 else Vector((1, 0, 0))
        u = axis.cross(ref).normalized()
        w = axis.cross(u)
        ra, rb = [], []
        for i in range(sides):
            ang = 2 * math.pi * i / sides
            d = u * math.cos(ang) * radius + w * math.sin(ang) * radius
            ra.append(self.bm.verts.new(a + d))
            rb.append(self.bm.verts.new(b + d))
        for i in range(sides):
            j = (i + 1) % sides
            self._face([ra[i], ra[j], rb[j], rb[i]], part)
        if caps:
            self._face(list(reversed(ra)), part)
            self._face(rb, part)

    def to_object(self, name):
        mesh = bpy.data.meshes.new(name)
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        uv = self.bm.loops.layers.uv.new("UVMap")
        for f in self.bm.faces:
            u, v = cell_uv(NAMES[f[self.part]])
            for loop in f.loops:
                loop[uv].uv = (u, v)
        bmesh.ops.triangulate(self.bm, faces=self.bm.faces)
        self.bm.to_mesh(mesh)
        self.bm.free()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        for p in mesh.polygons:
            p.use_smooth = True
        mesh.set_sharp_from_angle(angle=math.radians(35))
        return obj


# ---------------------------------------------------------------- props

def pallet(b, size=1.0, z0=0.0):
    """Euro-style pallet: three bottom boards, nine blocks, three stringers, five top boards. Top at z0 + 0.144."""
    h = size / 2
    for x in (-h + 0.05, 0, h - 0.05):
        b.box((x, 0, z0 + 0.011), (0.1, size, 0.022), "pallet_dark")
        for y in (-h + 0.05, 0, h - 0.05):
            b.box((x, y, z0 + 0.022 + 0.039), (0.1, 0.1, 0.078), "pallet_dark")
    for y in (-h + 0.05, 0, h - 0.05):
        b.box((0, y, z0 + 0.1 + 0.011), (size, 0.1, 0.022), "pallet")
    for x in [-h + 0.05 + i * (size - 0.1) / 4 for i in range(5)]:
        b.box((x, 0, z0 + 0.122 + 0.011), (0.1, size, 0.022), "pallet")
    return z0 + 0.144


def brick_pallet():
    """Horizontal-hole bricks, 5 x 5 x 6 on a pallet, holes along y (seen on the front and back), two straps."""
    b = Builder()
    rng = random.Random(3)
    top = pallet(b)
    bw, bh = 0.19, 0.135
    n = 5
    for layer in range(6):
        z = top + bh / 2 + layer * bh
        for ix in range(n):
            for iy in range(n):
                x = (ix - (n - 1) / 2) * bw
                y = (iy - (n - 1) / 2) * bw
                jitter = (rng.uniform(-0.004, 0.004), rng.uniform(-0.004, 0.004))
                if layer < 5 and 0 < ix < n - 1 and 0 < iy < n - 1:
                    continue  # hidden inside the stack (audit 2026-12-09)
                b.box((x + jitter[0], y + jitter[1], z), (bw - 0.006, bw - 0.006, bh - 0.004), "brick")
                # Holes on the outer front and back faces: 3 x 2 dark cells, 1 mm proud so they never z-fight.
                for face_y, sign in ((-(n - 1) / 2 * bw - bw / 2 + 0.003, -1), ((n - 1) / 2 * bw + bw / 2 - 0.003, 1)):
                    if (sign < 0 and iy != 0) or (sign > 0 and iy != n - 1):
                        continue
                    fy = face_y + jitter[1] + sign * 0.001
                    for hx in (-1, 0, 1):
                        for hz in (-0.5, 0.5):
                            cx, cz = x + jitter[0] + hx * 0.056, z + hz * 0.05
                            hw, hh = 0.02, 0.018
                            corners = [(cx - hw, fy, cz - hh), (cx + hw, fy, cz - hh), (cx + hw, fy, cz + hh), (cx - hw, fy, cz + hh)]
                            if sign > 0:  # unreversed corners face -Y, so only the +Y side turns round
                                corners.reverse()
                            b.quad(corners, "brick_hole")
    height = top + 6 * bh
    for x in (-0.25, 0.25):
        b.box((x, 0, top + 6 * bh / 2), (0.02, n * bw + 0.006, 6 * bh + 0.006), "strap")
        b.box((x, 0, height + 0.002), (0.02, n * bw + 0.006, 0.004), "strap")
    return b.to_object("BrickPallet")


def cement_bags():
    """Fifteen 50 kg bags in three interlocked layers on a pallet."""
    b = Builder()
    rng = random.Random(5)
    top = pallet(b, 1.0)
    bl, bwid, bh = 0.62, 0.42, 0.12
    for layer in range(3):
        z = top + bh / 2 + layer * (bh - 0.01)
        turn = layer % 2 == 1
        for i in range(2):
            for j in range(2):
                if turn:
                    c = ((i - 0.5) * bwid * 1.15, (j - 0.5) * bl * 0.78, z)
                    rot = math.pi / 2
                else:
                    c = ((i - 0.5) * bl * 0.78, (j - 0.5) * bwid * 1.15, z)
                    rot = 0.0
                rot += rng.uniform(-0.06, 0.06)
                b.box(c, (bl, bwid, bh), "bag", bevel=0.035, rot_z=rot, segments=1)
                # A printed band on the long side.
                off = bwid / 2 + 0.002
                for s in (-1, 1):
                    cc = (c[0] - math.sin(rot) * off * s, c[1] + math.cos(rot) * off * s, z)
                    b.box(cc, (bl * 0.5, 0.004, bh * 0.45), "bag_print", rot_z=rot)
    return b.to_object("CementBags")


def plywood_stack():
    """Fourteen film-faced sheets, 1.22 x 2.44 x 1.8 cm, on two timber sleepers, a little out of line."""
    b = Builder()
    rng = random.Random(7)
    for x in (-0.45, 0.45):
        b.box((x, 0, 0.04), (0.08, 2.3, 0.08), "timber")
    z = 0.08
    for i in range(14):
        z += 0.009
        b.box((rng.uniform(-0.02, 0.02), rng.uniform(-0.03, 0.03), z), (1.22, 2.44, 0.018), "plywood_face",
              sides="plywood_edge", rot_z=rng.uniform(-0.012, 0.012))
        z += 0.009
    return b.to_object("PlywoodStack")


def steel_prop(height=2.75):
    """Adjustable steel prop: base plate, blue outer tube, galvanised inner tube, collar, pin, top plate."""
    b = Builder()
    b.box((0, 0, 0.004), (0.15, 0.15, 0.008), "steel_blue")
    outer = height * 0.58
    b.cylinder((0, 0, 0.008), (0, 0, outer), 0.03, "steel_blue", sides=10)
    b.cylinder((0, 0, outer - 0.06), (0, 0, outer + 0.01), 0.042, "orange", sides=10)
    b.cylinder((0, 0, outer + 0.01), (0, 0, height - 0.008), 0.024, "galvanised", sides=8)
    b.cylinder((-0.09, 0, outer + 0.12), (0.09, 0, outer + 0.12), 0.007, "galvanised", sides=6)
    b.box((0, 0, height - 0.004), (0.15, 0.15, 0.008), "galvanised")
    return b.to_object("SteelProp")


def rebar_bundle():
    """Twenty-four 12 m ribbed bars, bundled, on two sleepers; seen from the slab as a dark rusty stripe."""
    b = Builder()
    rng = random.Random(11)
    length = 6.0
    for y in (-2.0, 2.0):
        b.box((0, y, 0.05), (0.6, 0.1, 0.1), "timber")
    for i in range(24):
        row, col = divmod(i, 8)
        x = (col - 3.5) * 0.035 + rng.uniform(-0.004, 0.004)
        z = 0.1 + 0.018 + row * 0.03
        dx = rng.uniform(-0.02, 0.02)
        b.cylinder((x - dx, -length / 2 + rng.uniform(-0.1, 0.1), z), (x + dx, length / 2 + rng.uniform(-0.1, 0.1), z),
                   0.008, "rust", sides=5)
    for y in (-1.2, 1.2):
        b.box((0, y, 0.165), (0.32, 0.02, 0.1), "rust")
    return b.to_object("RebarBundle")


def mortar_tub():
    """Black rubber mortar tub, tapered, with grey mortar inside."""
    b = Builder()
    sides = 14
    r0, r1, h = 0.26, 0.33, 0.26
    bottom, top, inner = [], [], []
    for i in range(sides):
        a = 2 * math.pi * i / sides
        bottom.append(b.bm.verts.new((r0 * math.cos(a), r0 * math.sin(a), 0)))
        top.append(b.bm.verts.new((r1 * math.cos(a), r1 * math.sin(a), h)))
        inner.append(b.bm.verts.new((r1 * 0.9 * math.cos(a), r1 * 0.9 * math.sin(a), h * 0.7)))
    for i in range(sides):
        j = (i + 1) % sides
        b._face([bottom[i], bottom[j], top[j], top[i]], "rubber")
        b._face([top[i], top[j], inner[j], inner[i]], "rubber")
    b._face(list(reversed(bottom)), "rubber")
    b._face(inner, "mortar")
    return b.to_object("MortarTub")


def export(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    path = os.path.join(OUT, obj.name + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="FACE",
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)
    tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    print(f"[Props] {obj.name}: {tris} triangles -> {path}")


def preview(objects, palette_img):
    scene = bpy.context.scene
    mat = bpy.data.materials.new("PropsPreview")
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = palette_img
    tex.interpolation = "Closest"
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    inv = nt.nodes.new("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    nt.links.new(tex.outputs["Alpha"], inv.inputs[1])
    nt.links.new(inv.outputs[0], bsdf.inputs["Roughness"])
    x = 0.0
    for o in objects:
        o.data.materials.append(mat)
        o.location = (x, 0, 0)
        o.rotation_euler = (0, 0, math.radians(-25))
        x += 2.6
    gb = bmesh.new()
    bmesh.ops.create_grid(gb, x_segments=1, y_segments=1, size=40)
    gm = bpy.data.meshes.new("Ground")
    gb.to_mesh(gm)
    gb.free()
    g = bpy.data.objects.new("Ground", gm)
    scene.collection.objects.link(g)
    cm = bpy.data.materials.new("Concrete")
    cm.use_nodes = True
    cm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.4, 0.4, 0.39, 1)
    g.data.materials.append(cm)
    sun = bpy.data.lights.new("Sun", "SUN")
    sun.energy = 2.0
    so = bpy.data.objects.new("Sun", sun)
    so.rotation_euler = (math.radians(50), 0, math.radians(30))
    scene.collection.objects.link(so)
    world = bpy.data.worlds.new("Overcast")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.55, 0.58, 0.62, 1)
    scene.world = world
    cam = bpy.data.cameras.new("Cam")
    cam.lens = 35
    co = bpy.data.objects.new("Cam", cam)
    centre = Vector(((x - 2.6) / 2, 0, 0.6))
    co.location = centre + Vector((0, -9, 3.5))
    co.rotation_euler = (centre - co.location).to_track_quat("-Z", "Y").to_euler()
    scene.collection.objects.link(co)
    scene.camera = co
    scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items] else "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x, scene.render.resolution_y = 1800, 700
    scene.render.filepath = os.path.join(PREVIEW, "site_props_preview.png")
    bpy.ops.render.render(write_still=True)
    print("[Props] Preview:", scene.render.filepath)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    palette = write_palette()
    made = [brick_pallet(), cement_bags(), plywood_stack(), steel_prop(), rebar_bundle(), mortar_tub()]
    for o in made:
        export(o)
    preview(made, palette)


main()

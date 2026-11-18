# Reads a binary FBX (as Blender writes it) and prints its node tree in Unity's terms: for each Model node its parent,
# its local position and the directions of its local x, y and z axes in the parent's space, after Unity's import
# conversion (the importer mirrors x: Unity = (-x, y, z) of FBX space, and converts the file's units to metres).
# It also prints each mesh's vertex bounds in Unity axes. Used by gloves.py to check the WatchMount empty after export,
# since an empty's transform cannot be checked by re-importing into Blender (the importer undoes the conversion).
# Run: python fbx_inspect.py <file.fbx> [...]   (plain Python 3, no dependencies; also importable from Blender)
import math
import struct
import sys
import zlib


def _read_nodes(data):
    version = struct.unpack_from("<I", data, 23)[0]
    wide = version >= 7500

    def node(pos):
        if wide:
            end, nprops, _ = struct.unpack_from("<QQQ", data, pos)
            pos += 24
        else:
            end, nprops, _ = struct.unpack_from("<III", data, pos)
            pos += 12
        nlen = data[pos]
        pos += 1
        if end == 0:
            return None, pos
        name = data[pos:pos + nlen].decode()
        pos += nlen
        props = []
        for _ in range(nprops):
            t = chr(data[pos])
            pos += 1
            if t == "Y":
                v = struct.unpack_from("<h", data, pos)[0]; pos += 2
            elif t == "C":
                v = bool(data[pos]); pos += 1
            elif t == "I":
                v = struct.unpack_from("<i", data, pos)[0]; pos += 4
            elif t == "F":
                v = struct.unpack_from("<f", data, pos)[0]; pos += 4
            elif t == "D":
                v = struct.unpack_from("<d", data, pos)[0]; pos += 8
            elif t == "L":
                v = struct.unpack_from("<q", data, pos)[0]; pos += 8
            elif t in "fdlib":
                n, enc, clen = struct.unpack_from("<III", data, pos)
                pos += 12
                raw = data[pos:pos + clen]
                pos += clen
                if enc:
                    raw = zlib.decompress(raw)
                fmt = {"f": "f", "d": "d", "l": "q", "i": "i", "b": "b"}[t]
                v = list(struct.unpack("<%d%s" % (n, fmt), raw))
            elif t in "SR":
                n = struct.unpack_from("<I", data, pos)[0]
                pos += 4
                v = data[pos:pos + n]
                pos += n
                if t == "S":
                    v = v.decode("utf-8", "replace")
            else:
                raise ValueError("unknown FBX property type %r" % t)
            props.append(v)
        children = []
        while pos < end:
            child, pos = node(pos)
            if child is None:
                break
            children.append(child)
        return (name, props, children), end

    pos = 27
    top = []
    while pos < len(data):
        n, pos = node(pos)
        if n is None:
            break
        top.append(n)
    return top


def _find(nodes, name):
    return [n for n in nodes if n[0] == name]


def _p70(node):
    out = {}
    for child in node[2]:
        if child[0] == "Properties70":
            for p in child[2]:
                out[p[1][0]] = p[1][4:]
    return out


def _rot_matrix(euler_deg):
    """FBX Euler XYZ (rotate about x, then y, then z): R = Rz Ry Rx, as a 3x3 row-major list."""
    x, y, z = (math.radians(a) for a in euler_deg)
    cx, sx, cy, sy, cz, sz = math.cos(x), math.sin(x), math.cos(y), math.sin(y), math.cos(z), math.sin(z)
    rx = [[1, 0, 0], [0, cx, -sx], [0, sx, cx]]
    ry = [[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]]
    rz = [[cz, -sz, 0], [sz, cz, 0], [0, 0, 1]]
    return _mul(rz, _mul(ry, rx))


def _mul(a, b):
    return [[sum(a[i][k] * b[k][j] for k in range(3)) for j in range(3)] for i in range(3)]


def inspect(path):
    """Returns {model name: dict(type, parent, position, x, y, z, scale, bounds)} in Unity axes and metres."""
    data = open(path, "rb").read()
    if not data.startswith(b"Kaydara FBX Binary"):
        raise ValueError(path + " is not a binary FBX")
    top = _read_nodes(data)
    settings = _p70(_find(top, "GlobalSettings")[0])
    unit = settings.get("UnitScaleFactor", [1.0])[0]   # centimetres per file unit
    to_m = unit / 100.0
    objects = _find(top, "Objects")[0][2]
    models, geoms = {}, {}
    for n in objects:
        if n[0] == "Model":
            models[n[1][0]] = (n[1][1].split("\x00")[0], n[1][2], _p70(n))
        elif n[0] == "Geometry":
            verts = next((c[1][0] for c in n[2] if c[0] == "Vertices"), [])
            geoms[n[1][0]] = verts
    parent, geom_of = {}, {}
    for c in _find(_find(top, "Connections")[0][2], "C"):
        if c[1][0] != "OO":
            continue
        child, par = c[1][1], c[1][2]
        if child in models:
            parent[child] = par
        elif child in geoms and par in models:
            geom_of[par] = child
    # Unity mirrors x: a vector v in FBX space is S v with S = diag(-1, 1, 1); a rotation R becomes S R S.
    out = {}
    for mid, (name, kind, p) in models.items():
        t = p.get("Lcl Translation", [0.0, 0.0, 0.0])
        r = p.get("Lcl Rotation", [0.0, 0.0, 0.0])
        s = p.get("Lcl Scaling", [1.0, 1.0, 1.0])
        pre = p.get("PreRotation", [0.0, 0.0, 0.0])
        rm = _mul(_rot_matrix(pre), _rot_matrix(r))
        sm = [[-1, 0, 0], [0, 1, 0], [0, 0, 1]]
        ru = _mul(sm, _mul(rm, sm))
        axes = [tuple(round(ru[i][j], 4) for i in range(3)) for j in range(3)]
        info = dict(type=kind, parent=models[parent[mid]][0] if parent.get(mid) in models else None,
                    position=tuple(round(v * to_m * f, 5) for v, f in zip(t, (-1, 1, 1))),
                    x=axes[0], y=axes[1], z=axes[2], scale=tuple(round(v, 4) for v in s))
        if mid in geom_of:
            v = geoms[geom_of[mid]]
            pts = [(-v[i] * to_m, v[i + 1] * to_m, v[i + 2] * to_m) for i in range(0, len(v), 3)]
            info["bounds"] = tuple((round(min(q[k] for q in pts), 4), round(max(q[k] for q in pts), 4)) for k in range(3))
            info["points"] = pts
        out[name] = info
    return out


def report(path):
    lines = [path]
    for name, i in inspect(path).items():
        lines.append(f"  {name} ({i['type']}) parent={i['parent']} pos={i['position']} x={i['x']} y={i['y']} "
                     f"z={i['z']} scale={i['scale']}")
        if "bounds" in i:
            b = i["bounds"]
            lines.append(f"    bounds x {b[0]} y {b[1]} z {b[2]}")
    return "\n".join(lines)


if __name__ == "__main__":
    for arg in sys.argv[1:]:
        print(report(arg))

# Runs one of the asset scripts in this folder and saves the scene it built as a .blend file, for opening and editing
# by hand in Blender. The asset script runs unchanged except that a snapshot is saved just before every
# read_factory_settings call (scripts that build several scenes in turn, such as the tile renderers, give one file
# per scene) and once at the end.
# Run: blender -b --factory-startup --python Tools/Blender/snapshot_runner.py -- <root> [script args...]
#   with the environment variables SNAP_SCRIPT (the asset script's path) and SNAP_OUT (folder for the .blend files).
# Point <root> at a sandbox copy of the project when the asset script writes into Assets/: its exports land there.
# Output: <SNAP_OUT>/<script>_<nn>.blend, images packed into the file.
import os
import sys

import bpy

SCRIPT = os.environ["SNAP_SCRIPT"]
OUT = os.environ["SNAP_OUT"]
BASE = os.path.splitext(os.path.basename(SCRIPT))[0]
os.makedirs(OUT, exist_ok=True)
_count = [0]


def _snap():
    if not any(o.type in {"MESH", "CURVE", "SURFACE", "FONT"} for o in bpy.data.objects):
        return
    if {o.name for o in bpy.data.objects} == {"Cube", "Light", "Camera"}:
        return  # Blender's start-up scene, before the asset script has built anything
    for im in bpy.data.images:
        if im.type != "IMAGE" or im.packed_file:
            continue
        on_disk = im.filepath and os.path.exists(bpy.path.abspath(im.filepath))
        if im.has_data or on_disk:
            try:
                im.pack()
            except Exception as e:  # noqa: BLE001 - a missing image must not stop the snapshot
                print(f"[Snapshot] could not pack {im.name}: {e}")
    _count[0] += 1
    path = os.path.join(OUT, f"{BASE}_{_count[0]:02d}.blend")
    bpy.ops.wm.save_as_mainfile(filepath=path, copy=True, compress=True)
    print(f"[Snapshot] {path} ({len(bpy.data.objects)} objects)")


source = open(SCRIPT, encoding="utf-8").read()
source = source.replace("bpy.ops.wm.read_factory_settings(", "_snap(); bpy.ops.wm.read_factory_settings(")
sys.path.insert(0, os.path.dirname(os.path.abspath(SCRIPT)))
namespace = {"__name__": "__main__", "__file__": SCRIPT, "_snap": _snap}
exec(compile(source, SCRIPT, "exec"), namespace)
_snap()
print(f"[Snapshot] done: {_count[0]} file(s)")

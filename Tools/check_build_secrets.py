"""Fails when the local Meta token or this computer's address is inside a player build. Values are never printed.

Run from the project folder: python -I Tools/check_build_secrets.py [file or folder ...]   (default: Builds)

Meta XR Core's DevAgentBuildProcessor writes both into every player; Assets/Editor/LocalSecretsGuard.cs blanks them.
A clean result only counts while the same scan still finds the token in a build made before the guard: compression
could hide it. The address changes with the network, so the settings asset inside the build is also searched for any
private address.
"""
import glob
import os
import re
import sys
import zipfile

ASSET = "Assets/Resources/DevAgentSettings.asset"
PRIVATE_ADDRESS = re.compile(rb"(?:192\.168|10\.\d{1,3}|172\.(?:1[6-9]|2\d|3[01]))\.\d{1,3}\.\d{1,3}")


def local_values():
    text = open(ASSET, encoding="utf-8").read()
    found = {}
    for key in ("accessToken", "serverAddress"):
        match = re.search(rf"^  {key}: ?(.*)$", text, re.M)
        found[key] = match.group(1).strip().strip("'\"") if match else ""
    return found


def contents(path):
    if path.endswith(".apk"):
        with zipfile.ZipFile(path) as archive:
            for name in archive.namelist():
                yield name, archive.read(name)
    else:
        with open(path, "rb") as handle:
            yield "", handle.read()


def main():
    values = local_values()
    if not values["accessToken"]:
        sys.exit("The local asset holds no token: nothing to compare with.")
    files = []
    for root in sys.argv[1:] or ["Builds"]:
        files += [root] if os.path.isfile(root) else [f for f in glob.glob(root + "/**/*", recursive=True) if os.path.isfile(f)]
    bad = 0
    for path in files:
        for inner, data in contents(path):
            for key, value in values.items():
                if value and (value.encode() in data or value.encode("utf-16-le") in data):
                    bad += 1
                    print("FOUND", key, "in", path + (":" + inner if inner else ""))
            at = data.find(b"DevAgentSettings\0")
            if at >= 0 and PRIVATE_ADDRESS.search(data, at, at + 400):
                bad += 1
                print("FOUND a private address in the settings in", path + (":" + inner if inner else ""))
    for key, value in values.items():
        print(key, f"compared, {len(value)} characters" if value else "not compared (empty in the project)")
    print(f"{len(files)} files checked, {bad} hits")
    return 1 if bad or not files else 0


if __name__ == "__main__":
    sys.exit(main())

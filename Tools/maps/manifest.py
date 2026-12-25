"""The official map list, Builds/Game/Data/StationTemplates/maps.json, and the release packaging that reads it.

maps.json names every official map with a class: `station` (playable, listed), `dev` (shipped, hidden until
Show dev maps is ticked) or `retired` (no file; the name was once official). Any other file in the folder is
not official, so it must not ship. The game reads the same file (SS3D.Data.Persistence.MapManifest).

    manifest.py check              print the manifest's problems; exit 1 when there are any
    manifest.py package <Data dir> copy the official templates into <Data dir>/Maps/Official/Templates, and the shipped maps into <Data dir>/Maps/Official with official.json: the
                                   manifest plus each map's sha256 and the sha256 of every revision git has of it

A release keeps official maps in Data/Maps/Official/, which the updater replaces whole, and leaves
Data/StationTemplates/ to the player's own maps (Official and user storage in the design). Packaging needs the
git history of the map folders for the revisions: a release checkout fetches it (fetch-depth: 0).

Run from anywhere; stdlib only. Design: Documents/architecture/2026-12_map-lifecycle.md (Map classes).
"""

import hashlib
import json
import os
import pathlib
import shutil
import subprocess
import sys

REPO = pathlib.Path(__file__).resolve().parents[2]
OFFICIAL = REPO / "Builds/Game/Data/StationTemplates"
MANIFEST = "maps.json"
# What a release ships: Data/Maps/Official/ with RELEASE_MANIFEST in place of maps.json (MapManifest.ReleaseFileName).
OFFICIAL_DIR = "Maps/Official"
RELEASE_MANIFEST = "official.json"
USER_DIR = "StationTemplates"
LEGACY_DIR = "Tilemaps"
# The map editor's official templates (rooms and shuttles), beside StationTemplates/; a release carries them in the
# official maps' folder, so an update replaces them too (PersistencePaths.OfficialTemplates).
TEMPLATES_DIR = "Templates"
CLASSES = ("station", "dev", "retired")
SHIPPED = ("station", "dev")
# Updaters already in players' hands (Update_SS3D.ps1, update_ss3d.py before Dec 2026) refuse a release that lacks
# StationTemplates/ministation.json, and the updater that runs is the installed one. Retiring ministation must not
# strand them, so every release ships this placeholder under the old name. The game lists no file holding the
# "ss3dPlaceholder" key (MapManifest.IsPlaceholder).
UPDATER_PLACEHOLDER = "ministation.json"
PLACEHOLDER_TEXT = json.dumps({"ss3dPlaceholder": "ministation is retired. This file is here only so that updaters "
                                                  "from before December 2026 accept the release. The game ignores it."})


def load(folder=OFFICIAL):
    return json.loads((folder / MANIFEST).read_text(encoding="utf8"))


def shipped(manifest):
    """The entries a release carries: stations and dev maps."""
    return [entry for entry in manifest.get("maps", []) if entry.get("class") in SHIPPED]


def map_files(folder):
    """The map files in folder that count: git's tracked ones in a checkout, where a developer's own saved maps sit
    untracked beside the official ones, else every .json file."""
    try:
        listed = subprocess.run(["git", "-C", str(folder), "ls-files", "-z", "--", "*.json"],
                                capture_output=True, check=True).stdout.decode("utf8")
        return sorted(pathlib.PurePath(name).name for name in listed.split("\0") if name and "/" not in name)
    except (OSError, subprocess.CalledProcessError):
        return sorted(path.name for path in folder.glob("*.json"))


def problems(folder=OFFICIAL):
    """What is wrong with the manifest or the folder beside it, one line each; empty when both agree."""
    try:
        manifest = load(folder)
    except (OSError, ValueError) as error:
        return [f"{MANIFEST} can't be read: {error}"]

    found = []
    ids, files = set(), set()
    for entry in manifest.get("maps", []):
        map_id = entry.get("id") or ""
        if not map_id or map_id != map_id.lower() or any(c.isspace() for c in map_id):
            found.append(f'id "{map_id}" must be lowercase with no spaces')
        if map_id in ids:
            found.append(f'id "{map_id}" is listed twice')
        ids.add(map_id)
        map_class = entry.get("class")
        if map_class not in CLASSES:
            found.append(f'{map_id}: class "{map_class}" is not station, dev or retired')
            continue
        if map_class == "retired":
            if entry.get("file"):
                found.append(f"{map_id}: a retired map has no file")
            continue
        name = entry.get("file") or ""
        if not name.endswith(".json"):
            found.append(f"{map_id}: needs a .json map file")
        elif name.lower() in files:
            found.append(f"{map_id}: file {name} is listed twice")
        elif name == MANIFEST:
            found.append(f"{map_id}: {name} is the manifest's own name")
        elif not (folder / name).is_file():
            found.append(f"{map_id}: {name} is not in {folder.name}/")
        files.add(name.lower())
        if not (entry.get("name") or "").strip():
            found.append(f"{map_id}: needs a display name")

    stations = {entry["id"] for entry in shipped(manifest) if entry.get("class") == "station"}
    if manifest.get("default") not in stations:
        found.append(f'default "{manifest.get("default")}" is not a station in the list')

    for name in map_files(folder):
        if name != MANIFEST and name.lower() not in files:
            found.append(f"{name} has no entry in {MANIFEST}: add it as dev (or station), or move it out")
    return found


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def git(folder, *args, stdin=None):
    return subprocess.run(["git", "-C", str(folder), *args], input=stdin, capture_output=True, check=True).stdout


def revisions(manifest, folder=OFFICIAL):
    """{id: sorted sha256 of every revision git has of that map}, retired maps and merge results included. A map's files are its
    manifest file, or <id>.json for a retired one, in StationTemplates/ or the legacy Tilemaps/ beside it, matched
    without regard to case. Empty without git."""
    stems = {}
    for entry in manifest.get("maps", []):
        for name in (entry.get("file") or "", entry["id"] + ".json"):
            if name:
                stems[pathlib.PurePath(name).stem.lower()] = entry["id"]
    try:
        top = pathlib.Path(git(folder, "rev-parse", "--show-toplevel").decode("utf8").strip())
        if git(folder, "rev-parse", "--is-shallow-repository").decode("utf8").strip() == "true":
            print("warning: shallow clone; official.json lists only the map revisions it has", file=sys.stderr)
        paths = [os.path.relpath(path, top) for path in (folder, folder.parent / LEGACY_DIR)]
        log = git(top, "log", "-m", "--format=", "--raw", "--no-abbrev", "--no-renames", "HEAD", "--", *paths)
    except (OSError, subprocess.CalledProcessError):
        return {}

    blobs = {}
    for line in log.decode("utf8").splitlines():
        if not line.startswith(":"):
            continue
        fields, path = line.split("\t", 1)
        blob = fields.split()[3]
        name = pathlib.PurePosixPath(path)
        if name.suffix == ".json" and name.parent.name in (folder.name, LEGACY_DIR) and set(blob) != {"0"}:
            map_id = stems.get(name.stem.lower())
            if map_id:
                blobs.setdefault(map_id, set()).add(blob)
    if not blobs:
        return {}

    order = sorted({blob for found in blobs.values() for blob in found})
    contents = git(top, "cat-file", "--batch", stdin="".join(blob + "\n" for blob in order).encode("utf8"))
    hashes, offset = {}, 0
    for blob in order:
        header_end = contents.index(b"\n", offset)
        size = int(contents[offset:header_end].split()[2])
        hashes[blob] = sha256(contents[header_end + 1:header_end + 1 + size])
        offset = header_end + 1 + size + 1
    return {map_id: sorted({hashes[blob] for blob in found}) for map_id, found in blobs.items()}


def package(data_dir, folder=OFFICIAL):
    """Copy every station and dev map into <data_dir>/Maps/Official with official.json, and the updater placeholder
    into <data_dir>/StationTemplates; return the written paths under <data_dir>."""
    found = problems(folder)
    if found:
        raise SystemExit("maps.json is not valid:\n  " + "\n  ".join(found))
    manifest = load(folder)
    names = [entry["file"] for entry in shipped(manifest)]
    if UPDATER_PLACEHOLDER.lower() in (name.lower() for name in names):
        raise SystemExit(f"{UPDATER_PLACEHOLDER} is the updater placeholder's name; no shipped map may use it")

    dest = pathlib.Path(data_dir) / OFFICIAL_DIR
    dest.mkdir(parents=True, exist_ok=True)
    history = revisions(manifest, folder)
    for entry in manifest["maps"]:
        if entry.get("class") in SHIPPED:
            shutil.copy2(folder / entry["file"], dest / entry["file"])
            entry["sha256"] = sha256((folder / entry["file"]).read_bytes())
        known = set(history.get(entry["id"], ()))
        if entry.get("sha256"):
            known.add(entry["sha256"])
        entry["revisions"] = sorted(known)
    (dest / RELEASE_MANIFEST).write_text(json.dumps(manifest, indent=1) + "\n", encoding="utf8")

    source = folder.parent / TEMPLATES_DIR
    templates = map_files(source) if source.is_dir() else []
    for name in templates:
        (dest / TEMPLATES_DIR).mkdir(exist_ok=True)
        shutil.copy2(source / name, dest / TEMPLATES_DIR / name)

    user = pathlib.Path(data_dir) / USER_DIR
    user.mkdir(parents=True, exist_ok=True)
    (user / UPDATER_PLACEHOLDER).write_text(PLACEHOLDER_TEXT, encoding="utf8")
    return [f"{OFFICIAL_DIR}/{name}" for name in names + [RELEASE_MANIFEST] + [f"{TEMPLATES_DIR}/{name}" for name in templates]] + [f"{USER_DIR}/{UPDATER_PLACEHOLDER}"]


def main(argv):
    if len(argv) == 2 and argv[1] == "check":
        found = problems()
        for line in found:
            print(line)
        return 1 if found else 0
    if len(argv) == 3 and argv[1] == "package":
        for name in package(argv[2]):
            print(f"shipped Data/{name}")
        return 0
    print(__doc__)
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv))

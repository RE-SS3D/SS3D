"""The official map list, Builds/Game/Data/StationTemplates/maps.json, and the release packaging that reads it.

maps.json names every official map with a class: `station` (playable, listed), `dev` (shipped, hidden until
Show dev maps is ticked) or `retired` (no file; the name was once official). Any other file in the folder is
not official, so it must not ship. The game reads the same file (SS3D.Data.Persistence.MapManifest).

    manifest.py check              print the manifest's problems; exit 1 when there are any
    manifest.py package <Data dir> copy the shipped maps and maps.json into <Data dir>/StationTemplates

Run from anywhere; stdlib only. Design: Documents/architecture/2026-12_map-lifecycle.md (Map classes).
"""

import json
import pathlib
import shutil
import subprocess
import sys

REPO = pathlib.Path(__file__).resolve().parents[2]
OFFICIAL = REPO / "Builds/Game/Data/StationTemplates"
MANIFEST = "maps.json"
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


def package(data_dir, folder=OFFICIAL):
    """Copy maps.json and every station and dev map into <data_dir>/StationTemplates, plus the updater placeholder;
    return the written names."""
    found = problems(folder)
    if found:
        raise SystemExit("maps.json is not valid:\n  " + "\n  ".join(found))
    dest = pathlib.Path(data_dir) / "StationTemplates"
    dest.mkdir(parents=True, exist_ok=True)
    names = [MANIFEST] + [entry["file"] for entry in shipped(load(folder))]
    if UPDATER_PLACEHOLDER.lower() in (name.lower() for name in names):
        raise SystemExit(f"{UPDATER_PLACEHOLDER} is the updater placeholder's name; no shipped map may use it")
    for name in names:
        shutil.copy2(folder / name, dest / name)
    (dest / UPDATER_PLACEHOLDER).write_text(PLACEHOLDER_TEXT, encoding="utf8")
    return names + [UPDATER_PLACEHOLDER]


def main(argv):
    if len(argv) == 2 and argv[1] == "check":
        found = problems()
        for line in found:
            print(line)
        return 1 if found else 0
    if len(argv) == 3 and argv[1] == "package":
        for name in package(argv[2]):
            print(f"shipped {name}")
        return 0
    print(__doc__)
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv))

#!/usr/bin/env python3
"""Export the human from SS3D-Art into the game in one command: HumanTemporary.blend -> Human.fbx, the outfit files
and the hair files -> Unity.

    python Tools/human/export_human_to_unity.py [--blend PATH] [--blender PATH] [--unity PATH]
                                                [--allow-removed] [--skip-unity | --unity-only]

Each step stops the run if it fails:
  1. Blender, headless, runs export_human.py on the blend as last saved (it never saves the blend) into a
     temporary folder: Human.fbx, plus the outfit files (the department sets in
     Assets/Art/Models/Items/Clothing/Jobs/ and the hardsuits, by mesh name) and one file per hair and beard style
     (Assets/Art/Models/Entities/Humanoids/Human/Hair/). That script holds the export's
     rules: one 49-bone list, fixed mesh frames from mesh_frames.json, starter shoes and gloves split per
     side, body weights on the dismemberment pieces.
  2. Each file's mesh names are compared with the file it replaces. Prefabs and importers find meshes by
     name, so a mesh that is gone (renamed or deleted in the blend) breaks them: the run stops unless
     --allow-removed.
  3. The exports replace the files in Assets.
  4. Unity runs SS3D.Systems.Health.Editor.HumanModelImport.Run: it reimports every file, checks the avatar,
     the bone lists and every reference into them, then rebuilds what is made from them: the gib parts, the
     jumpsuit's ankle meshes, and the outfit items (ClothingImportSetup, SyndicateHardsuitSetup).
       * Unity open on this project, with the `unity` command line: it runs there (not during Play mode).
       * Unity open without it: run SS3D > Entities > Import Human Model yourself.
       * Unity closed: it runs in batch mode, using --unity, UNITY_EDITOR_PATH, or Unity Hub's install of
         the project's version.
     If Unity stops on a check, every replaced file is put back as it was.

SS3D-Art has ExportHumanToUnity.bat next to the blend: it asks for this project's folder, remembers it, and runs this
with --blend set to that blend.

The blend comes from --blend, else SS3D_ART (an SS3D-Art checkout), else an SS3D-Art or SS3D-Art-main folder
next to this checkout or next to one of the three folders above it. Blender comes from --blender, BLENDER,
PATH, or its default install folders. Blender's full output goes to Logs/human_export_blender.log.

Before the first export from a blend that predates the one-file Human.fbx, run merge_old_fbx_into_blend.py
in that blend once and save it (see its docstring).
"""

import argparse
import glob
import json
import os
import shutil
import struct
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent
BLEND_IN_ART = Path("Assets/Models/Entities/Humanoids/Human/HumanTemporary.blend")
EXPORT_SCRIPT = HERE / "export_human.py"
BLENDER_LOG = REPO / "Logs" / "human_export_blender.log"
UNITY_LOG = REPO / "Logs" / "human_model_import.log"
RECIPE = "SS3D.Systems.Health.Editor.HumanModelImport"
STOPPED = "Stopped: "
MENU = "SS3D > Entities > Import Human Model"
WINDOWS = sys.platform == "win32"
# Meshes that left a file on purpose: each hair style has a file of its own, which its prefab reads, and the import
# bakes the two suits' preview meshes from the worn suit, as it does every other garment's.
MOVED_OUT = {
    "Assets/Art/Models/Entities/Humanoids/Human/Human.fbx": {"Hair - Mohawk", "Hair - Anime", "Hair - Beep"},
    "Assets/Art/Models/Items/Clothing/Jobs/Janitor.fbx": {"BiosuitJanitorPreview"},
    "Assets/Art/Models/Items/Clothing/Jobs/RadiationGear.fbx": {"RadiationSuitPreview"},
}


def parse_args():
    p = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    p.add_argument("--blend", help="the HumanTemporary.blend to export")
    p.add_argument("--blender", help="the Blender executable")
    p.add_argument("--unity", help="the Unity Editor executable, for batch mode")
    p.add_argument("--allow-removed", action="store_true", help="go on when meshes in Human.fbx are gone from the export")
    steps = p.add_mutually_exclusive_group()
    steps.add_argument("--skip-unity", action="store_true", help="stop after replacing the files")
    steps.add_argument("--unity-only", action="store_true", help="only run the Unity step, on the files already there")
    return p.parse_args()


def find_blend(arg):
    if arg:
        candidates = [Path(arg)]
    else:
        roots = [Path(os.environ["SS3D_ART"])] if os.environ.get("SS3D_ART") else []
        for folder in [REPO, *list(REPO.parents)[:3]]:
            roots += [folder.parent / "SS3D-Art", folder.parent / "SS3D-Art-main"]
        candidates = [root / BLEND_IN_ART for root in roots]
    for candidate in candidates:
        if candidate.is_file():
            return candidate
    sys.exit("No HumanTemporary.blend found; pass --blend or set SS3D_ART. Looked at:\n  " +
             "\n  ".join(str(c) for c in candidates))


def find_blender(arg):
    found = arg or os.environ.get("BLENDER") or shutil.which("blender")
    if not found:
        patterns = ["C:/Program Files/Blender Foundation/Blender */blender.exe",
                    "/Applications/Blender.app/Contents/MacOS/Blender"]
        installs = sorted((p for pattern in patterns for p in glob.glob(pattern)),
                          key=lambda p: [int(x) if x.isdigit() else 0 for x in Path(p).parent.name.split()[-1].split(".")])
        found = installs[-1] if installs else None
    if not found or not Path(found).exists():
        sys.exit("Blender not found; pass --blender or set BLENDER.")
    return found


def unity_editor(arg):
    if arg or os.environ.get("UNITY_EDITOR_PATH"):
        return Path(arg or os.environ["UNITY_EDITOR_PATH"])
    version = (REPO / "ProjectSettings" / "ProjectVersion.txt").read_text().split()[1]
    if WINDOWS:
        return Path(f"C:/Program Files/Unity/Hub/Editor/{version}/Editor/Unity.exe")
    if sys.platform == "darwin":
        return Path(f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity")
    return Path.home() / f"Unity/Hub/Editor/{version}/Editor/Unity"


def mesh_names(path):
    """The names of the Mesh models in a binary FBX (7.x)."""
    data = path.read_bytes()
    if not data.startswith(b"Kaydara FBX Binary  \x00"):
        sys.exit(f"{path} is not a binary FBX.")
    head = "<QQQ" if struct.unpack_from("<I", data, 23)[0] >= 7500 else "<III"
    size = struct.calcsize(head)

    def nodes(start, end):
        p = start
        while p < end:
            node_end, count, props_length = struct.unpack_from(head, data, p)
            if node_end == 0:
                return
            name_length = data[p + size]
            props = p + size + 1 + name_length
            yield data[p + size + 1:props], props, count, props + props_length, node_end
            p = node_end

    def strings(p, count):
        out = []
        for _ in range(count):
            kind = chr(data[p])
            p += 1
            if kind in "SR":
                length = struct.unpack_from("<I", data, p)[0]
                out.append(data[p + 4:p + 4 + length])
                p += 4 + length
            elif kind in "fdlibc":
                p += 12 + struct.unpack_from("<III", data, p)[2]
            else:
                p += {"Y": 2, "C": 1, "I": 4, "F": 4, "D": 8, "L": 8}[kind]
        return out

    names = set()
    for name, _, _, children, end in nodes(27, len(data)):
        if name != b"Objects":
            continue
        for kind, props, count, _, _ in nodes(children, end):
            if kind == b"Model":
                label, model_type = strings(props, count)[:2]
                if model_type == b"Mesh":
                    names.add(label.split(b"\x00\x01")[0].decode("utf-8"))
    return names


def export(blender, blend, root):
    """Writes every file under root at its project path; returns their project paths."""
    print(f"Exporting {blend}\n  with {blender} (the blend as last saved)")
    command = [blender, "-b", str(blend), "--factory-startup", "--python-exit-code", "1",
               "--python", str(EXPORT_SCRIPT), "--", "--root", str(root)]
    result = subprocess.run(command, capture_output=True, text=True, encoding="utf-8", errors="replace")
    BLENDER_LOG.parent.mkdir(exist_ok=True)
    BLENDER_LOG.write_text(result.stdout + result.stderr, encoding="utf-8")
    lines = result.stdout.splitlines()
    for line in lines:
        if line.startswith(("export: removed", "export: body weights", "export: filled", "export: wrote")):
            print("  " + line[len("export: "):])
    written = sorted(p.relative_to(root).as_posix() for p in root.rglob("*.fbx"))
    if result.returncode != 0 or not written:
        failure = [l for l in lines + result.stderr.splitlines() if l.startswith("export:") or "Error" in l]
        sys.exit("Blender export failed:\n  " + "\n  ".join(failure[-8:]) + f"\nFull output: {BLENDER_LOG}")
    return written


def check_names(rel, new_fbx, allow_removed):
    current = REPO / rel
    if not current.exists():
        print(f"New file: {rel}")
        return
    old, new = mesh_names(current), mesh_names(new_fbx)
    removed, added = sorted(old - new - MOVED_OUT.get(rel, set())), sorted(new - old)
    if added:
        print(f"New meshes in {rel}: {', '.join(added)}")
    if removed:
        message = (f"Meshes in {rel} that the export no longer has: {', '.join(removed)}.\n"
                   "Prefabs find meshes by name, so a renamed or deleted mesh breaks the ones using it.")
        if not allow_removed:
            sys.exit(message + "\nName them back in the blend, or rerun with --allow-removed if nothing uses them "
                               "(Unity's check then names any prefab that does).")
        print(message + " Going on (--allow-removed).")


def editor_open():
    lock = REPO / "Temp" / "UnityLockfile"
    if not lock.exists():
        return False
    if not WINDOWS:
        return True
    try:
        with open(lock, "a"):
            return False
    except PermissionError:
        return True


def unity_cli(code, timeout):
    """Runs C# in the open Editor through the `unity` command line; returns (ran, result or error)."""
    command = [shutil.which("unity"), "--json", "--no-banner", "command", "--timeout", str(timeout),
               "script", "eval", "--code", code]
    result = subprocess.run(command, capture_output=True, text=True, encoding="utf-8", errors="replace")
    try:
        reply = json.loads(result.stdout)
    except json.JSONDecodeError:
        return False, (result.stdout + result.stderr).strip()
    target = reply.get("data", {}).get("target", {}).get("projectPath")
    if target and Path(target).resolve() != REPO.resolve():
        return False, f"the unity command line is connected to {target}, not this project"
    if not reply.get("success"):
        return False, "\n".join(str(e.get("message", e)) if isinstance(e, dict) else str(e) for e in reply.get("errors", []))
    return True, str(reply["data"].get("result", ""))


def run_unity(unity_arg):
    """Returns the recipe's report, or None when the user has to run it."""
    if editor_open():
        if not shutil.which("unity"):
            print(f"Unity is open on this project. In Unity, run {MENU}.")
            return None
        print("Running the import in the open Unity Editor")
        ran, report = unity_cli(f"return {RECIPE}.Run();", 1800)
        if not ran:
            print(f"Unity couldn't run it: {report}\n"
                  f"If Unity hasn't compiled HumanModelImport yet, refresh it (Assets > Refresh) and run {MENU},\n"
                  "or rerun this with --unity-only.")
            return None
        return report
    unity = unity_editor(unity_arg)
    if not unity.exists():
        sys.exit(f"Unity not found at {unity}; pass --unity or set UNITY_EDITOR_PATH.")
    print(f"Running the import in Unity batch mode (log: {UNITY_LOG})")
    UNITY_LOG.parent.mkdir(exist_ok=True)
    subprocess.run([str(unity), "-batchmode", "-quit", "-projectPath", str(REPO),
                    "-executeMethod", f"{RECIPE}.RunBatch", "-logFile", str(UNITY_LOG)])
    prefix = "[HumanModelImport] "
    lines = [l[len(prefix):] for l in UNITY_LOG.read_text(encoding="utf-8", errors="replace").splitlines()
             if l.startswith(prefix)]
    if not lines:
        sys.exit(f"Unity didn't run the import; see {UNITY_LOG}.")
    return "\n".join(lines)


def restore(backups):
    for rel, backup in backups.items():
        shutil.copy2(backup, REPO / rel)
    if editor_open() and shutil.which("unity"):
        for rel in backups:
            unity_cli(f'UnityEditor.AssetDatabase.ImportAsset("{rel}", UnityEditor.ImportAssetOptions.ForceUpdate); return "";', 600)
        print("The replaced files are back as they were, and reimported.")
    else:
        print("The replaced files are back as they were; Unity reimports them when it next opens or refreshes.")


def main():
    args = parse_args()
    with tempfile.TemporaryDirectory(prefix="human_export_") as work:
        work = Path(work)
        exported, previous = work / "export", work / "previous"
        backups = {}
        if not args.unity_only:
            written = export(find_blender(args.blender), find_blend(args.blend), exported)
            for rel in written:
                check_names(rel, exported / rel, args.allow_removed)
            for rel in written:
                if (REPO / rel).exists():
                    backups[rel] = previous / rel
                    backups[rel].parent.mkdir(parents=True, exist_ok=True)
                    shutil.copy2(REPO / rel, backups[rel])
                (REPO / rel).parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(exported / rel, REPO / rel)
            print("Replaced " + ", ".join(written))
            if args.skip_unity:
                print(f"Next, in Unity: {MENU}.")
                return
        report = run_unity(args.unity)
        if report is None:
            return
        print(report)
        if report.startswith(STOPPED):
            if backups:
                restore(backups)
            sys.exit(1)


if __name__ == "__main__":
    main()

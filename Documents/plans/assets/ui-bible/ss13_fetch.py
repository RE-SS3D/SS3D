"""Download what the UI bible's "next to SS13" screens are built from, and build them.

    python Documents/plans/assets/ui-bible/ss13_fetch.py            download, then build if ss13-render is there
    python Documents/plans/assets/ui-bible/ss13_fetch.py --status   what is there now, as JSON

serve.py runs the same steps from the page's "Download required SS13 assets" button.

Everything lands in two folders beside this file that git ignores, because it holds /tg/station's AGPL code and
CC BY-SA art: ss13-source/ (their repositories at the revisions pinned below) and ss13-live/ (the screens built from
them). Nothing here copies any of it into the repo.

    ss13-source/tgstation/     downloaded
    ss13-source/tgui-core/     downloaded
    ss13-source/ss13-render/   the build tool, which is not in this repo and not downloaded: it is copied here

The tool has to sit there because its mocks reach the two clones as ../../tgstation and ../../tgui-core. It is
copied (never moved) from SS13_RENDER, or from an ss13-render folder in any folder above this one, so the original
is left alone. Put a copy at ss13-source/ss13-render yourself if it lives somewhere else.
"""
import json
import os
import pathlib
import shutil
import stat
import subprocess
import sys

HERE = pathlib.Path(__file__).resolve().parent
SOURCE = HERE / "ss13-source"
LIVE = HERE / "ss13-live"
TOOL = SOURCE / "ss13-render"

# The two repositories the screens are built from. `sha` is what must end up checked out; `fetch` is what to ask for
# (a tag may move, so it is checked against the sha). `only` limits tgstation to the folders the build reads: their
# React windows (tgui), the .dmi sprite sheets (icons), fonts (interface) and the old browser styles (html). That is
# about 55 MB instead of a 270 MB checkout. Change `only` or `sha` and the next download starts over.
SOURCES = {
    "tgstation": {
        "url": "https://github.com/tgstation/tgstation",
        "fetch": "c5578cb57cf811dd7ff98d21b6f5c5fd79faabbf",
        "sha": "c5578cb57cf811dd7ff98d21b6f5c5fd79faabbf",
        "label": "c5578cb5 (2026-11-30)",
        "only": ["tgui", "icons", "interface", "html"],
    },
    "tgui-core": {
        "url": "https://github.com/tgstation/tgui-core",
        "fetch": "refs/tags/v6.1.1",
        "sha": "518a798b5c1524f71918222b8144d3d737a4dd7c",
        "label": "v6.1.1",
        "only": None,
    },
}


def _token(name):
    """What ready.json holds for a finished download: the revision and the folders taken."""
    return " ".join([SOURCES[name]["sha"], *(SOURCES[name]["only"] or [])])


def _marks():
    try:
        return json.loads((SOURCE / "ready.json").read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return {}


def _tool_origin():
    """An ss13-render folder to copy the tool from: SS13_RENDER, or one in any folder above this one."""
    for candidate in (os.environ.get("SS13_RENDER"), *(parent / "ss13-render" for parent in HERE.parents)):
        if candidate and (pathlib.Path(candidate) / "publish.mjs").is_file():
            return pathlib.Path(candidate).resolve()
    return None


def status():
    """What is on disk now. It needs no network and no git."""
    have = {name: _marks().get(name) == _token(name) for name in SOURCES}
    origin = _tool_origin()
    return {
        "pins": {name: {"url": s["url"], "label": s["label"]} for name, s in SOURCES.items()},
        "downloaded": all(have.values()),
        "have": have,
        "built": (LIVE / "manifest.js").is_file(),
        # "here": in ss13-source already; "copy": found elsewhere and copied in by the next run; None: not found.
        "tool": "here" if (TOOL / "publish.mjs").is_file() else "copy" if origin else None,
        "toolFrom": str(origin) if origin else None,
    }


def _forget(func, path, _info):
    # git marks its object files read-only, which makes rmtree fail on Windows.
    os.chmod(path, stat.S_IWRITE)
    func(path)


def _run(cmd, cwd, log, env=None):
    log("$ " + " ".join(str(c) for c in cmd))
    process = subprocess.Popen(cmd, cwd=cwd, env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True,
                               encoding="utf-8", errors="replace")
    for line in process.stdout:
        line = line.rstrip()
        if line:
            log(line)
    if process.wait() != 0:
        raise RuntimeError(f"{pathlib.Path(str(cmd[0])).stem} failed (exit {process.returncode}): see the lines above")


def _download(name, log):
    spec = SOURCES[name]
    if _marks().get(name) == _token(name):
        log(f"{name}: already downloaded ({spec['label']})")
        return
    target = SOURCE / name
    if target.exists():
        shutil.rmtree(target, onerror=_forget)  # what an earlier attempt or pin left behind
    only = spec["only"]
    log(f"{name}: downloading {spec['label']} from {spec['url']}" + (f" ({', '.join(only)} only)" if only else ""))
    target.mkdir(parents=True)
    git = lambda *args: _run(["git", *args], target, log)
    git("init", "-q")
    git("config", "core.longpaths", "true")  # tgstation's paths are long, and a deep checkout passes Windows' 260
    git("remote", "add", "origin", spec["url"])
    if only:
        # Partial clone: fetch only the files of the folders named, not the whole tree.
        git("config", "remote.origin.promisor", "true")
        git("config", "remote.origin.partialclonefilter", "blob:none")
        git("sparse-checkout", "set", "--cone", *only)
    git("fetch", "-q", "--depth", "1", *(["--filter=blob:none"] if only else []), "origin", spec["fetch"])
    git("checkout", "-q", "--detach", "FETCH_HEAD")
    head = subprocess.run(["git", "rev-parse", "HEAD"], cwd=target, capture_output=True, text=True).stdout.strip()
    if head != spec["sha"]:
        raise RuntimeError(f"{name}: got {head}, expected {spec['sha']}")
    marks = _marks()
    marks[name] = _token(name)
    (SOURCE / "ready.json").write_text(json.dumps(marks, indent=1), encoding="utf-8")
    log(f"{name}: done")


def _install_tool(log):
    """Puts the build tool at ss13-source/ss13-render, copying it from where it was found. False when it isn't anywhere."""
    if (TOOL / "publish.mjs").is_file():
        return True
    origin = _tool_origin()
    if origin is None:
        return False
    log(f"Copying the ss13-render tool from {origin} (without its packages, builds or screenshots)")
    if TOOL.exists():
        shutil.rmtree(TOOL, onerror=_forget)
    shutil.copytree(origin, TOOL, ignore=shutil.ignore_patterns("node_modules", "dist", "shots", ".git"))
    return True


def run(log=print):
    """Downloads what is missing, then builds the screens when the tool is there. Returns a result dict."""
    SOURCE.mkdir(exist_ok=True)
    for name in SOURCES:
        _download(name, log)
    if not _install_tool(log):
        log("Downloaded. Building needs the ss13-render tool, which is not in this repo and was not found: put a copy at ss13-source/ss13-render.")
        return {"ok": True, "built": False, "message": "downloaded; ss13-render not found"}
    node, npm = shutil.which("node"), shutil.which("npm")
    if not node or not npm:
        raise RuntimeError("Building needs Node.js (node and npm on the PATH)")
    env = dict(os.environ, SS3D_BIBLE=str(HERE), SS13_TGSTATION=str(SOURCE / "tgstation"),
               SS13_TGUI_CORE=str(SOURCE / "tgui-core"))
    if not (TOOL / "node_modules").is_dir():
        log("Installing ss13-render's packages (install scripts off)")
        _run([npm, "ci", "--ignore-scripts", "--no-audit", "--no-fund"], TOOL, log, env)
    log("Building the screens")
    _run([node, "build.mjs"], TOOL, log, env)
    log("Rendering each screen once to check it, then copying them in (a few minutes)")
    _run([node, "publish.mjs"], TOOL, log, env)
    if not (LIVE / "manifest.js").is_file():
        raise RuntimeError("The build finished but wrote no ss13-live/manifest.js")
    log("Built.")
    return {"ok": True, "built": True, "message": "built"}


if __name__ == "__main__":
    if "--status" in sys.argv:
        print(json.dumps(status(), indent=1))
    else:
        try:
            run()
        except RuntimeError as error:
            print(f"error: {error}", file=sys.stderr)
            sys.exit(1)

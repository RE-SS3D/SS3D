#!/usr/bin/env python3
"""A round's worth of things on a dedicated server and a drawing client, one at a time, and what each does to the frames
of both: for finding stutters, which an average over a quiet station hides.

    python Testing/performance/busy_round.py build --release
    python Testing/performance/busy_round.py run --release
    python Testing/performance/busy_round.py report <results folder> [<results folder> to compare with]

See Testing/performance/README.md, Busy round.
"""
import argparse
import json
import os
import shutil
import socket
import subprocess
import sys
import time
from datetime import datetime
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import procedural_perf as shared  # noqa: E402  (the build and the player's path)

MAPS = shared.REPO / "Builds" / "Game" / "Data" / "StationTemplates"
LATE_MS = 33.4      # over this a frame is seen as a stutter
HITCH_MS = 100.0    # over this the game logs it as a hitch
PARTS = ("walk", "ui", "build", "bodies", "fight", "crowd", "bombs", "fire", "again")
QUIET = "-"         # frames between two things, left out of the tables
CLIENT, SERVER = "client", "server"
MAIN = "busyMain"   # the watched client's ckey


def scenario(folder, args):
    """The client's script. A label's /1 and /2 are the same thing twice: slow only the first time is loading or setup."""
    def quiet(seconds):
        return [f"busy_mark {QUIET}", f"wait_seconds {seconds}"]

    def console(label, seconds, line):
        return [f"busy_console {label} {seconds} {line}", *quiet(1)]

    def ask(label, seconds, request):
        return [f"busy_ask {label} {seconds} {request}", *quiet(1)]

    def round_start(turn):
        # The station appears in the warmup (5 s); the bodies and the HUD as it ends.
        return ["ready", f"busy_mark round-start/{turn}", "start_round", "wait_round WarmingUp", "wait_seconds 4",
                f"busy_mark round-begins/{turn}", "wait_round Ongoing", "wait_seconds 2",
                f"busy_mark embark/{turn}", "embark", "assert_embarked", "wait_seconds 5"]

    def round_end(turn):
        return [f"busy_console round-end/{turn} 1 round end", "wait_round Stopped", "wait_seconds 5"]

    walk = 5 if args.short else args.walk
    parts = {name: [] for name in PARTS}
    parts["walk"] = [f"busy_walk walk/1 {walk}", *quiet(2), f"busy_walk walk/2 {walk}", *quiet(2)]
    for turn in (1, 2):
        parts["ui"] += [f"busy_ask lockers-open/{turn} 3 lockers open", f"busy_ask lockers-shut/{turn} 2 lockers close", *quiet(1),
                        f"busy_storage bags-open/{turn} 2 open", f"busy_storage bags-shut/{turn} 1 close", *quiet(1),
                        f"busy_ask machine-panel/{turn} 3 panel", f"busy_key machine-panel-shut/{turn} 1 Escape", *quiet(1),
                        f"busy_key menu/{turn} 2 Escape", f"busy_key menu-shut/{turn} 1 Escape", *quiet(1),
                        f"busy_key map-editor/{turn} 3 B", f"busy_key map-editor-shut/{turn} 1 B", *quiet(1)]
        parts["build"] += [*ask(f"walls-up/{turn}", 1, "build"), *ask(f"walls-down/{turn}", 1, "unbuild")]
        parts["bodies"] += [*console(f"person-appears/{turn}", 3, "spawndummy"), *console(f"gib/{turn}", 4, "gib nearest"),
                            *console(f"creatures/{turn}", 4, "spawnnpc carp 3"), *console("-", 1, "clearnpcs"),
                            *console(f"spill/{turn}", 4, "spill water 10")]
        parts["bombs"] += [*console(f"bomb/{turn}", 10, f"blast {args.blast} 30"), "busy_ask - 0 away", *quiet(4)]
    parts["fight"] = ["busy_ask - 2 arm", f"busy_shoot gunfire/1 {args.fight}", *quiet(3), f"busy_shoot gunfire/2 {args.fight}", *quiet(3),
                      "busy_ask - 1 disarm"]
    parts["crowd"] = ["busy_order wander", *quiet(3), "busy_mark crowd-walks", f"wait_seconds {args.crowd}",
                      f"busy_walk walk-in-crowd {walk}", *quiet(1),
                      "busy_ask - 1 arm", "busy_ask - 1 fight-here", "busy_order fight", "busy_mark gunfight/arming", "wait_seconds 4",
                      f"busy_shoot gunfight/1 {args.crowd}", f"busy_shoot gunfight/2 {args.crowd}",
                      "busy_order stand", *quiet(4), "busy_ask - 1 disarm"]
    parts["fire"] = ["busy_console - 1 atmos gas plasma 200", *console("fire", 10, "atmos heat 1500")]
    # A second round. Its bomb goes off where bomb/1 did, in a process that has seen two: still slow means the place is.
    parts["again"] = [*round_end(1), *round_start(2), *quiet(2), "busy_console - 0.5 invulnerable on",
                      *console("bomb/3", 10, f"blast {args.blast} 30"), *round_end(2)]

    lines = ["wait_timeout 240", f"busy_record {folder.as_posix()} {MAIN}", "busy_mark join/1", "wait_connected",
             "wait_seconds 5", *round_start(1), *quiet(2),
             "busy_console - 0.5 invulnerable on", "busy_console - 0.5 accesspreset me captain",
             "busy_mark standing", "wait_seconds 8"]
    if "bombs" in args.parts and "walk" not in args.parts:
        lines += ["busy_walk - 1", *quiet(1)]  # the bombs' "away" is along the last walk
    for name in PARTS:
        lines += parts[name] if name in args.parts else []
    lines.append("busy_save")
    for label in args.capture:
        at = next((i for i, line in enumerate(lines) if label in line.split()[1:2]), None)
        if at is None:
            sys.exit(f"--capture {label}: this run has no such step")
        end = next(i for i in range(at + 1, len(lines)) if lines[i].startswith("busy_mark"))
        lines[at:end] = [f"busy_capture {label.replace('/', '-')}", *lines[at:end], "busy_capture off"]
    return "\n".join(lines) + "\n"


def stage(build, target):
    """A player of its own: its settings and saves are copies, the rest hard links to the build."""
    def link(source, destination):
        try:
            os.link(source, destination)
        except OSError:
            shutil.copy2(source, destination)

    own = ("Data", "Config", "Logs")
    shutil.copytree(build, target, copy_function=link, ignore=lambda folder, _: own if Path(folder) == build else ())
    for name in own[:2]:
        if (build / name).exists():
            # Without what a server run from the build itself saved: its permissions would win over the run's own.
            shutil.copytree(build / name, target / name, ignore=shutil.ignore_patterns("ServerMeta"))


def free_port():
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as probe:
        probe.bind(("127.0.0.1", 0))
        return probe.getsockname()[1]


def read(log):
    return log.read_text(errors="replace") if log.exists() else ""  # none until its player is up


def wait_for(log, signal, process, seconds, others=()):
    """Until the log has the signal; ends the run if this player's script or one of the others' (logs) failed."""
    deadline = time.time() + seconds
    while time.time() < deadline:
        text = read(log)
        for name, found in ((log, text), *((other, read(other)) for other in others)):
            if "ScriptFailed" in found:
                sys.exit(f"The script failed: {found[found.index('ScriptFailed'):][:300]}\nLog: {name}")
        if signal in text:
            return
        if process.poll() is not None:
            sys.exit(f"The player ended before {signal}; see {log}")
        time.sleep(1)
    sys.exit(f"No {signal} in {seconds} s; see {log}")


def settings(folder, args):
    """Linux: a settings file of the run's own, so the picture is the same on every run."""
    path = folder / "unity3d" / "CentCom Softworks" / "SS3D Performance" / "Settings"
    path.mkdir(parents=True)
    (path / "settings.json").write_text(json.dumps({"Version": 1, "Audio": {"Master": 0.5}, "Display": {
        "ResolutionWidth": args.width, "ResolutionHeight": args.height, "WindowMode": 1, "VSync": False, "FrameCap": 0,
        "Quality": args.quality, "RenderScale": 1.0, "Upscaler": 0, "AntiAliasing": 2, "UiScale": 1.0, "ShowFps": False},
        "Controls": {}}))


def run(args):
    exe = Path(args.exe).resolve() if args.exe else shared.player_path(args.release)
    if not exe.exists():
        sys.exit(f"No player at {exe}; run the build step first")
    out = Path(args.out).resolve() if args.out else shared.REPO / "Logs" / "perf" / "busy" / datetime.now().strftime("%Y-%m-%d_%H%M%S")
    if out.exists() and any(out.iterdir()):
        sys.exit(f"{out} is not empty")
    out.mkdir(parents=True, exist_ok=True)
    players = out / "players"
    names = [MAIN, *[f"busyExtra{i}" for i in range(args.extra)]]
    processes = []

    def start(folder, script, name, *extra, environment=None, wrapper=()):
        path, log = out / f"{name}.txt", out / f"{name}.log"
        path.write_text(script)
        command = [*wrapper, str(folder / exe.name), "-skipintro", f"-testscript={path.as_posix()}", "-logFile", str(log), *extra]
        with open(out / f"{name}.out", "wb") as output:
            process = subprocess.Popen(command, cwd=folder, env=environment, stdout=output, stderr=output)
        processes.append(process)
        return process, log

    try:
        port = free_port()
        stage(exe.parent, players / SERVER)
        shutil.copytree(MAPS, players / SERVER / "Data" / "Maps" / "Official", dirs_exist_ok=True)
        config = players / SERVER / "Config"
        config.mkdir(exist_ok=True)
        (config / "permissions.txt").write_text("".join(f"{name} Administrator\n" for name in names))
        (config / "admin-tokens.txt").write_text("".join(f"{name} token-{name}\n" for name in names))
        server, server_log = start(players / SERVER, f"wait_timeout 300\nbusy_record {out.as_posix()} {SERVER}\nwait_connected\nbusy_serve\n",
                                   SERVER, "-batchmode", "-nographics", "-serveronly", f"-port={port}", f"-map={args.map}")
        wait_for(server_log, "ServerReady", server, 120)

        environment, wrapper = dict(os.environ), []
        if not shared.WINDOWS:
            settings(out / "config", args)
            environment["XDG_CONFIG_HOME"] = str(out / "config")
        if args.offscreen:
            environment["ENABLE_GAMESCOPE_WSI"] = "0"
            environment.pop("SDL_VIDEODRIVER", None)
            size = (str(args.width), str(args.height))
            wrapper = ["gamescope", "--backend", "headless", "-W", size[0], "-H", size[1], "-w", size[0], "-h", size[1], "-r", "1000", "--"]
        join = ["-ip=127.0.0.1", f"-port={port}"]
        stage(exe.parent, players / CLIENT)
        client, client_log = start(players / CLIENT, scenario(out, args), CLIENT, *join, f"-ckey={names[0]}", f"-token=token-{names[0]}",
                                   environment=environment, wrapper=wrapper)
        wait_for(client_log, "EmbarkVerified", client, 240, [server_log])
        for name in names[1:]:
            stage(exe.parent, players / name)
            start(players / name, f"wait_timeout 240\nwait_connected\nembark\nassert_embarked\nbusy_crowd {out.as_posix()} {name} 30\n", name, *join,
                  f"-ckey={name}", f"-token=token-{name}", "-batchmode", "-nographics")
        crowd_logs = [out / f"{name}.log" for name in names[1:]]
        wait_for(client_log, "ScriptComplete", client, 1200, [server_log, *crowd_logs])
        wait_for(server_log, "ScriptComplete", server, 60)
    finally:
        for process in processes:
            if process.poll() is None:
                process.kill()
        # A wrapper leaves its player behind; every player of this run was started from its folder.
        if not shared.WINDOWS:
            subprocess.run(["pkill", "-KILL", "-f", f"^{players.as_posix()}/"])
        time.sleep(1)
        shutil.rmtree(players, ignore_errors=True)
    write_report(out)


def rows(path):
    return [line.split("\t") for line in path.read_text(encoding="utf-8").splitlines()[1:]]


def load(folder):
    """Each label's frames on both sides, in the order they came, and what the marks noted."""
    marks = [(float(at), label) for at, label in rows(folder / f"{CLIENT}.marks.tsv")]
    steps = [(at, label) for at, label in marks if not label.startswith("#")]
    notes = {}
    for at, label in marks:
        if label.startswith("#"):
            owner = next((step for start, step in reversed(steps) if start <= at), QUIET)
            notes.setdefault(owner, []).append(label[1:])
    data = {label: {CLIENT: [], SERVER: []} for _, label in steps}
    for side in (CLIENT, SERVER):
        frames = [(float(at), float(ms), float(tick), float(heap), int(gc), detail)
                  for at, ms, tick, heap, gc, detail in rows(folder / f"{side}.frames.tsv")]
        step = -1
        for frame in frames:
            while step + 1 < len(steps) and steps[step + 1][0] <= frame[0]:
                step += 1
            if step >= 0:
                data[steps[step][1]][side].append(frame)
    return data, notes


def where(frame, parts=3):
    """What a long frame went to: its longest phases, then the simulation inside them."""
    named = [part.rsplit("=", 1) for part in frame[5].split("|") if part]
    phases = sorted(((float(ms), name) for name, ms in named if not name.startswith("tick:")), reverse=True)[:parts]
    channels = sorted(((float(ms), name[5:]) for name, ms in named if name.startswith("tick:")), reverse=True)[:parts]
    text = ", ".join(f"{name} {ms:.0f}" for ms, name in phases) or "not known (before the probe)"
    text += f"; network tick {frame[2]:.0f}" if frame[2] >= 1 else ""
    text += f" ({', '.join(f'{name} {ms:.0f}' for ms, name in channels)})" if channels else ""
    return text + (f"; {frame[4]} GC" if frame[4] else "")


def summary(frames):
    if not frames:
        return None
    return {"worst": max(frame[1] for frame in frames), "late": sum(frame[1] > LATE_MS for frame in frames),
            "hitches": sum(frame[1] >= HITCH_MS for frame in frames), "gc": sum(frame[4] for frame in frames)}


def cells(side, late):
    return f"{side['worst']:.0f} | {side['late'] if late else side['hitches']} | {side['gc']}" if side else "- | - | -"


def write_report(folder, other=None):
    data, notes = load(folder)
    before = load(other)[0] if other else {}
    lines = [f"# Busy round, {folder.name}", "",
             f"Frame times in ms. Late: client frames over {LATE_MS:.0f} ms. The server ticks at 30 Hz, so only its frames of "
             f"{HITCH_MS:.0f} ms and more count. /1 and /2 are the same thing twice.", "",
             "| What | Client worst | Late | GC | Server worst | Hitches | GC |" + (" Client worst before | Server worst before |" if other else ""),
             "|" + "---|" * (9 if other else 7)]
    for label, sides in data.items():
        if label == QUIET:
            continue
        client, server = summary(sides[CLIENT]), summary(sides[SERVER])
        line = f"| {label} | {cells(client, True)} | {cells(server, False)} |"
        if other:
            old = [summary(before.get(label, {}).get(side)) for side in (CLIENT, SERVER)]
            line += "".join(f" {side['worst']:.0f} |" if side else " - |" for side in old)
        lines.append(line)
    lines += ["", "## The longest frames", ""]
    for label, sides in data.items():
        if label == QUIET:
            continue
        for side in (CLIENT, SERVER):
            longest = sorted((f for f in sides[side] if f[1] >= 40.0), key=lambda f: -f[1])[:3]
            lines += [f"- **{label}**, {side}, {frame[1]:.0f} ms: {where(frame)}" for frame in longest]
    lines += ["", "## Answers and notes", ""]
    lines += [f"- {label}: {'; '.join(dict.fromkeys(found))}" for label, found in notes.items()]
    path = folder / "report.md"
    path.write_text("\n".join(lines) + "\n", encoding="utf-8")
    print("\n".join(lines[: 6 + len(data)]))
    print(f"\nReport: {path}")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    builder = commands.add_parser("build", help="build the player in a copy of the project (procedural_perf.py's)")
    builder.add_argument("--release", action="store_true", help="a release player, as testers get it")
    builder.add_argument("--fresh-library", action="store_true", help="copy the import cache again")
    runner = commands.add_parser("run", help="play the round and write the report")
    runner.add_argument("--release", action="store_true")
    runner.add_argument("--exe", help="a player to run instead of the one the build step made")
    runner.add_argument("--out", help="results folder (default Logs/perf/busy/<time>)")
    runner.add_argument("--map", default="firststation")
    runner.add_argument("--extra", type=int, default=8, help="more clients, without a picture: they walk about and fight when told to (~1 GB each)")
    runner.add_argument("--walk", type=float, default=40, help="the longest a walk may take (seconds)")
    runner.add_argument("--fight", type=float, default=8, help="how long one shoots alone, each time (seconds)")
    runner.add_argument("--crowd", type=float, default=15, help="how long the crowd is watched walking, and each half of the gunfight (seconds)")
    runner.add_argument("--blast", type=float, default=600, help="the bomb's yield")
    runner.add_argument("--parts", type=lambda text: text.split(","), default=list(PARTS), help=f"only these, comma-separated: {','.join(PARTS)}")
    runner.add_argument("--capture", type=lambda text: text.split(","), default=[],
                        help="a Profiler capture of each of these steps, comma-separated (development player; skews its frames)")
    runner.add_argument("--short", action="store_true", help="walk 5 s at a time")
    runner.add_argument("--offscreen", action="store_true", help="draw into a headless gamescope instead of a window (Linux)")
    runner.add_argument("--width", type=int, default=1920)
    runner.add_argument("--height", type=int, default=1080)
    runner.add_argument("--quality", type=int, default=2, help="0 Low to 3 Ultra (Linux; elsewhere the player's own settings)")
    reporter = commands.add_parser("report", help="write the report again")
    reporter.add_argument("folder")
    reporter.add_argument("other", nargs="?", help="an earlier run, for its worst frames beside these")
    args = parser.parse_args()

    if args.command == "build":
        shared.build(args)
    elif args.command == "run":
        run(args)
    else:
        write_report(Path(args.folder).resolve(), Path(args.other).resolve() if args.other else None)


if __name__ == "__main__":
    main()

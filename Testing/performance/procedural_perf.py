#!/usr/bin/env python3
"""Performance and stability run of the procedural humanoid animation in a player build.

    python Testing/performance/procedural_perf.py build
    python Testing/performance/procedural_perf.py run
    python Testing/performance/procedural_perf.py report <results folder>

See Testing/performance/README.md.
"""
import argparse
import json
import os
import platform
import shutil
import statistics
import subprocess
import sys
import time
from datetime import datetime
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
BUILD_PROJECT = REPO.parent / (REPO.name + "-perfbuild")
WINDOWS = platform.system() == "Windows"
EXE_NAME = "SS3D.exe" if WINDOWS else "SS3D.x86_64"

# The procedural animation review's targets (2026-11_procedural-humanoid-animation.md, Cost), at this many bodies.
BUDGET_BODIES = 60
CLIENT_BUDGET_MS = 3.0  # all procedural scripts, main thread, per frame
SERVER_BUDGET_MS = 2.0  # per 30 Hz tick
TICKS_PER_SECOND = 30.0
# On the server, whose frames are the same length either way, the most the procedural body may add to a frame's
# allocations at the budget's body count: counter noise, well under a byte a body a frame.
SERVER_ALLOCATION_NOISE_BYTES = 64
# The churn run's limit on managed memory growth: the slope after the first cycles, which fill caches and pools.
CHURN_WARMUP_CYCLES = 4
MEMORY_GROWTH_MB_PER_CYCLE = 0.25


def player_path(release):
    return BUILD_PROJECT / "Builds" / ("Release" if release else "Development") / EXE_NAME


def unity_editor():
    if os.environ.get("UNITY_EDITOR_PATH"):
        return Path(os.environ["UNITY_EDITOR_PATH"])
    version = (REPO / "ProjectSettings" / "ProjectVersion.txt").read_text().split()[1]
    if WINDOWS:
        return Path(f"C:/Program Files/Unity/Hub/Editor/{version}/Editor/Unity.exe")
    return Path.home() / f"Unity/Hub/Editor/{version}/Editor/Unity"


def mirror(source, target, excluded_dirs=(), excluded_files=()):
    if WINDOWS:
        command = ["robocopy", str(source), str(target), "/MIR", "/MT:16", "/NFL", "/NDL", "/NJH", "/NJS", "/NP"]
        if excluded_dirs:
            command += ["/XD", *[str(source / name) for name in excluded_dirs]]
        if excluded_files:
            command += ["/XF", *excluded_files]
        code = subprocess.run(command).returncode
        if code >= 8:
            sys.exit(f"robocopy failed with {code} copying {source}")
    else:
        command = ["rsync", "-a", "--delete"]
        command += [f"--exclude={name}" for name in (*excluded_dirs, *excluded_files)]
        subprocess.run([*command, f"{source}/", f"{target}/"], check=True)


def build(args):
    """Copies the project beside itself and builds there, so an Editor open on this checkout is left alone."""
    print(f"Copying the project to {BUILD_PROJECT}")
    BUILD_PROJECT.mkdir(exist_ok=True)
    for folder in ("Assets", "Packages", "ProjectSettings"):
        mirror(REPO / folder, BUILD_PROJECT / folder)
    # The import cache saves a full reimport; compiled output and the open Editor's lock files stay behind.
    if not (BUILD_PROJECT / "Library").exists() or args.fresh_library:
        mirror(REPO / "Library", BUILD_PROJECT / "Library", ("Bee",), ("EditorInstance.json", "*-lock", "*.lock"))
    shutil.copy2(REPO / ".editorconfig", BUILD_PROJECT / ".editorconfig")

    # Its own name, so its saves and player preferences are not the game's.
    settings = BUILD_PROJECT / "ProjectSettings" / "ProjectSettings.asset"
    text = settings.read_text(encoding="utf-8")
    settings.write_text(text.replace("productName: SS3D\n", "productName: SS3D Performance\n"), encoding="utf-8")

    target = player_path(args.release)
    log = BUILD_PROJECT / "build.log"
    command = [str(unity_editor()), "-batchmode", "-quit", "-projectPath", str(BUILD_PROJECT),
               "-executeMethod", "SS3D.Editor.ClientBuildScript.BuildPerformancePlayer",
               "-customBuildPath", str(target), "-logFile", str(log)]
    if args.release:
        command.append("-releaseBuild")
    print(f"Building {target} (log: {log})")
    started = time.time()
    code = subprocess.run(command).returncode
    if code != 0 or not target.exists():
        sys.exit(f"Build failed with exit code {code}; see {log}")

    # The maps and default settings a player reads from beside itself.
    tracked = subprocess.run(["git", "-C", str(REPO), "ls-files", "Builds/Game/Config", "Builds/Game/Data"],
                             capture_output=True, text=True, check=True).stdout.splitlines()
    for name in tracked:
        destination = target.parent / Path(name).relative_to("Builds/Game")
        destination.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(REPO / name, destination)
    shutil.copy2(target.parent / "Config" / "permissions.default.txt", target.parent / "Config" / "permissions.txt")
    print(f"Built in {(time.time() - started) / 60:.1f} min: {target}")


def scenario(role, result, args):
    lines = ["wait_timeout 300", "wait_connected"]
    if role == "host":
        lines += ["wait_seconds 5", "ready", "start_round", "wait_round Ongoing", "embark", "wait_seconds 15"]
    else:
        lines += ["wait_seconds 15"]
    lines.append(f"perf_output {result.as_posix()}")
    lines.append(f"perf_bodies {args.warmup} {args.seconds} {args.repeats} {' '.join(map(str, args.counts))}")
    if args.churn > 0:
        lines.append(f"perf_churn {args.churn} {args.churn_bodies}")
    return "\n".join(lines) + "\n"


def wait(process, role, log, timeout):
    """Until the player exits. One that reports its script over but stays open (seen on Windows) is closed."""
    endings = (b'Test signal "ScriptComplete"', b'Test signal "ScriptFailed"')
    deadline = time.time() + timeout
    offset = 0
    tail = b""
    ended = None
    while process.poll() is None:
        if ended is None and log.exists():
            with open(log, "rb") as stream:
                stream.seek(offset)
                chunk = tail + stream.read()
                offset = stream.tell()
            if any(ending in chunk for ending in endings):
                ended = time.time()
            tail = chunk[-100:]
        if (ended is not None and time.time() - ended > 15) or time.time() > deadline:
            if ended is None:
                print(f"  the {role} did not finish in time and was stopped")
            process.kill()
            process.wait()
            return
        time.sleep(2)


def run_role(role, exe, out, args):
    result = out / f"{role}.json"
    script = out / f"{role}.txt"
    log = out / f"{role}.log"
    script.write_text(scenario(role, result, args), encoding="utf-8")
    command = [str(exe), f"-testscript={script.as_posix()}", "-skipintro", "-logFile", str(log)]
    if role == "host":
        command += ["-host", "-port=1177", "-ckey=hostingUser", "-screen-width", "1920", "-screen-height", "1080",
                    "-screen-fullscreen", "0"]
    else:
        command += ["-batchmode", "-nographics", "-serveronly", "-port=1178", "-ckey=perfServer"]

    per_sample = args.warmup + args.seconds + 2
    expected = len(args.counts) * (args.repeats * 2 * per_sample + 5) + args.churn * 12 + 90
    print(f"Running the {role} (about {expected / 60:.0f} min); log: {log}")
    log.unlink(missing_ok=True)
    result.unlink(missing_ok=True)
    wait(subprocess.Popen(command, cwd=exe.parent), role, log, expected * 2 + 300)

    data = load(result)
    complete = data is not None and (args.churn == 0 or len(data.get("churn", [])) == args.churn + 1)
    if not complete:
        print(f"  the {role} run is incomplete; see {log}")
    return complete


def run(args):
    exe = Path(args.exe) if args.exe else player_path(args.release)
    if not exe.exists():
        sys.exit(f"No player at {exe}; run the build step first")
    out = Path(args.out).resolve() if args.out else REPO / "Logs" / "perf" / "procedural" / datetime.now().strftime("%Y-%m-%d_%H%M%S")
    out.mkdir(parents=True, exist_ok=True)
    complete = [run_role(role, exe, out, args) for role in args.roles]
    passed = write_report(out)
    sys.exit(0 if all(complete) and passed else 1)


def load(path):
    try:
        return json.loads(Path(path).read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return None


def mean(rows, *keys):
    values = []
    for row in rows:
        value = row
        for key in keys:
            value = value[key]
        values.append(value)
    return statistics.fmean(values) if values else float("nan")


def marker_mean(rows, name):
    return statistics.fmean(
        next((m["ms"]["mean"] for m in row["markers"] if m["name"] == name), 0.0) for row in rows) if rows else float("nan")


def role_report(role, data):
    lines = [f"## {'Host (client and server in one, rendering)' if role == 'host' else 'Headless server'}", ""]
    lines.append(f"{'Development' if data['development'] else 'Release'} player, Unity {data['unity']}. "
                 f"{data['cpu']}, {data['gpu']}, {data['screen']}.")
    lines.append("")
    checks = []
    counts = sorted({s["bodies"] for s in data["samples"]})
    server = role == "server"

    lines.append("### Frame time, procedural body on against the Animator alone")
    lines.append("")
    lines.append("| Bodies | Frame mean on / off (ms) | Frame p95 on / off | Frame p99 on / off | Main thread on / off | Frames over 33 ms on / off |")
    lines.append("|---|---|---|---|---|---|")
    for count in counts:
        on = [s for s in data["samples"] if s["bodies"] == count and s["procedural"]]
        off = [s for s in data["samples"] if s["bodies"] == count and not s["procedural"]]
        lines.append(
            f"| {count} | {mean(on, 'frameMs', 'mean'):.2f} / {mean(off, 'frameMs', 'mean'):.2f} "
            f"| {mean(on, 'frameMs', 'p95'):.2f} / {mean(off, 'frameMs', 'p95'):.2f} "
            f"| {mean(on, 'frameMs', 'p99'):.2f} / {mean(off, 'frameMs', 'p99'):.2f} "
            f"| {mean(on, 'mainThreadMs', 'mean'):.2f} / {mean(off, 'mainThreadMs', 'mean'):.2f} "
            f"| {sum(s['framesOver33'] for s in on)} / {sum(s['framesOver33'] for s in off)} |")

    if data["development"]:
        per = "per 30 Hz tick" if server else "per frame"
        lines += ["", f"### Procedural scripts, main thread, {per} (procedural body on)", ""]
        lines.append("| Bodies | All (ms) | p95 frame (ms) | Per body (µs) | Pose | Bridge | Hold poses | Overlays | Posed every frame | Frames per second |")
        lines.append("|---|---|---|---|---|---|---|---|---|---|")
        names = ["SS3D.Procedural.Pose", "SS3D.Procedural.Bridge", "SS3D.Procedural.HoldPoses", "SS3D.Procedural.Overlays"]
        for count in counts:
            on = [s for s in data["samples"] if s["bodies"] == count and s["procedural"]]
            if not on:
                continue
            fps = sum(s["frames"] for s in on) / sum(s["seconds"] for s in on)
            scale = fps / TICKS_PER_SECOND if server else 1.0
            total = mean(on, "scriptsMs", "mean") * scale
            parts = " | ".join(f"{marker_mean(on, name) * scale:.2f}" for name in names)
            lines.append(f"| {count} | {total:.2f} | {mean(on, 'scriptsMs', 'p95'):.2f} | {total * 1000 / count:.0f} | {parts} "
                         f"| {mean(on, 'posedEveryFrame'):.0f} of {mean(on, 'proceduralBodies'):.0f} | {fps:.0f} |")
            if count == BUDGET_BODIES:
                budget = SERVER_BUDGET_MS if server else CLIENT_BUDGET_MS
                checks.append((total <= budget, f"{role}: procedural scripts at {count} bodies take {total:.2f} ms {per} (budget {budget} ms)"))

        lines += ["", "### Managed allocations, whole game (median frame)", ""]
        if server:
            lines.append("The server's frames are capped, so they are as long with the procedural body on as off, and the difference "
                         "is the procedural body's.")
        else:
            lines.append("Code that runs per physics step allocates more in a longer frame, so on the uncapped host the difference "
                         "between on and off is not all the procedural body's. The server's table is the one to judge.")
        lines += ["", "| Bodies | Bytes a frame, on | off | Difference | Collections on / off |", "|---|---|---|---|---|"]
        for count in counts:
            on = [s for s in data["samples"] if s["bodies"] == count and s["procedural"]]
            off = [s for s in data["samples"] if s["bodies"] == count and not s["procedural"]]
            a, b = mean(on, "allocatedBytes", "p50"), mean(off, "allocatedBytes", "p50")
            lines.append(f"| {count} | {a:.0f} | {b:.0f} | {a - b:+.0f} "
                         f"| {sum(s['collections'] for s in on)} / {sum(s['collections'] for s in off)} |")
            if server and count == BUDGET_BODIES:
                checks.append((a - b <= SERVER_ALLOCATION_NOISE_BYTES,
                               f"server: the procedural body adds {a - b:+.0f} bytes of allocations a frame at {count} bodies"))

    short = sorted({(s["requested"], s["bodies"]) for s in data["samples"] if s.get("requested", s["bodies"]) != s["bodies"]})
    if short:
        checks.append((False, f"{role}: wrong crowd size measured (asked, got): {short}"))

    errors_on = sum(s["errors"] for s in data["samples"] if s["procedural"])
    errors_off = sum(s["errors"] for s in data["samples"] if not s["procedural"])
    checks.append((errors_on <= errors_off, f"{role}: {errors_on} errors logged while measuring with the procedural body on, {errors_off} with it off"))
    messages = sorted({m.splitlines()[0] for s in data["samples"] for m in s["errorSamples"] or []})

    churn = data.get("churn") or []
    if len(churn) > CHURN_WARMUP_CYCLES + 3:
        first, last = churn[1], churn[-1]
        lines += ["", f"### Spawning and removing {len(churn) - 1} crowds", ""]
        lines.append("| After cycle | Crowd drawn by | Total memory (MB) | Managed (MB) | GameObjects | Items | Bodies | Procedural animators |")
        lines.append("|---|---|---|---|---|---|---|---|")
        for point in churn:
            drawn = "start" if point["cycle"] == 0 else "procedural body" if point.get("procedural") else "Animator"
            lines.append(f"| {point['cycle']} | {drawn} | {point['totalMemoryMb']:.0f} | {point['managedMb']:.1f} | {point['gameObjects']} "
                         f"| {point['items']} | {point['bodies']} | {point['proceduralAnimators']} |")
        settled = churn[CHURN_WARMUP_CYCLES:]
        slope = statistics.linear_regression([p["cycle"] for p in settled], [p["managedMb"] for p in settled]).slope
        grown = {True: [], False: []}
        for before, after in zip(settled, settled[1:]):
            grown[bool(after.get("procedural"))].append(after["managedMb"] - before["managedMb"])
        split = ", ".join(f"{statistics.fmean(values):+.2f} MB over a cycle of {'procedural bodies' if kind else 'the Animator alone'}"
                          for kind, values in grown.items() if values)
        objects = (last["gameObjects"] - first["gameObjects"]) / (last["cycle"] - first["cycle"])
        checks.append((slope <= MEMORY_GROWTH_MB_PER_CYCLE,
                       f"{role}: managed memory grows {slope:+.2f} MB a cycle (limit {MEMORY_GROWTH_MB_PER_CYCLE}): {split}"))
        checks.append((last["gameObjects"] <= first["gameObjects"], f"{role}: GameObjects left behind grow {objects:+.1f} a cycle"))
        checks.append((last["proceduralAnimators"] <= first["proceduralAnimators"], f"{role}: procedural animators left: {last['proceduralAnimators']} (after cycle 1: {first['proceduralAnimators']})"))
        checks.append((data.get("churnErrors", 0) == 0, f"{role}: {data.get('churnErrors', 0)} errors logged while churning"))
        messages += sorted({m.splitlines()[0] for m in data.get("churnErrorSamples") or []})

    if messages:
        lines += ["", "### Errors seen (first line each; the full text is in the JSON)", ""]
        lines += [f"- {message}" for message in dict.fromkeys(messages)]
    return lines, checks


def write_report(out):
    body, checks = [], []
    for role in ("host", "server"):
        data = load(out / f"{role}.json")
        if data is None:
            continue
        lines, role_checks = role_report(role, data)
        body += lines + [""]
        checks += role_checks
    head = [f"# Procedural humanoid performance, {out.name}", "", "## Checks", ""]
    head += [f"- {'PASS' if ok else 'FAIL'}: {text}" for ok, text in checks] or ["- no results"]
    report = out / "report.md"
    report.write_text("\n".join(head + [""] + body), encoding="utf-8")
    print("\n".join(head))
    print(f"\nReport: {report}")
    return bool(checks) and all(ok for ok, _ in checks)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    builder = commands.add_parser("build", help="build the player in a copy of the project")
    builder.add_argument("--release", action="store_true", help="a release player: frame times only")
    builder.add_argument("--fresh-library", action="store_true", help="copy the import cache again")
    runner = commands.add_parser("run", help="run the player and write the report")
    runner.add_argument("--release", action="store_true")
    runner.add_argument("--exe", help="a player to run instead of the one the build step made")
    runner.add_argument("--out", help="results folder (default Logs/perf/procedural/<time>)")
    runner.add_argument("--roles", nargs="+", choices=("host", "server"), default=["host", "server"])
    runner.add_argument("--counts", nargs="+", type=int, default=[20, 40, 60, 100])
    runner.add_argument("--warmup", type=float, default=3)
    runner.add_argument("--seconds", type=float, default=10)
    runner.add_argument("--repeats", type=int, default=2)
    runner.add_argument("--churn", type=int, default=30, help="spawn-and-remove cycles (0: none; at least 8 to be judged)")
    runner.add_argument("--churn-bodies", type=int, default=40)
    reporter = commands.add_parser("report", help="write the report again from a results folder")
    reporter.add_argument("folder")
    args = parser.parse_args()

    if args.command == "build":
        build(args)
    elif args.command == "run":
        run(args)
    else:
        sys.exit(0 if write_report(Path(args.folder).resolve()) else 1)


if __name__ == "__main__":
    main()

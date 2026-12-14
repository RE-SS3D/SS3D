#!/usr/bin/env python3
"""Performance run of a supermatter delamination in a player build: the engine running hot, the blast's frame, the
demolition after it and the station once it is over.

    python Testing/performance/delam_perf.py build
    python Testing/performance/delam_perf.py run
    python Testing/performance/delam_perf.py report <results folder>

The player is the one procedural_perf.py builds. See Testing/performance/README.md, Delamination.
"""
import argparse
import statistics
import subprocess
import sys
from datetime import datetime
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import procedural_perf as shared  # noqa: E402  (the build, the player's path and waiting on it)

STATION = "Firstation-supermatter"
# Budgets. A delamination is rare, so its blast frame may cost more than a steady one; the demolition after it must
# not stutter, and must be over soon.
BLAST_FRAME_BUDGET_MS = 150.0   # the frame the blast is resolved in
AFTER_HITCH_BUDGET_MS = 50.0    # the worst frame after it while the demolition drains, over the frames before the blast
DRAIN_BUDGET_S = 3.0            # from the blast until nothing is queued for demolition
ARCS_BUDGET_MS = 1.0            # the arcs a frame, the engine running hot
WINDOW_MARKERS = ["SS3D.Supermatter.Arcs", "SS3D.Atmos.Sim", "SS3D.Electricity.Tick"]
SERIES_FRAMES = 30              # frames from the blast listed one by one


def scenario(result, args):
    lines = ["wait_timeout 300", "wait_connected", "wait_seconds 5", f"use_station {STATION} Extended", "ready",
             "start_round", "wait_round Ongoing", "embark", "wait_seconds 15", f"delam_output {result.as_posix()}",
             f"delam_run {args.distance} {args.hot} {args.seconds} {args.after} {1 if args.capture else 0}"]
    return "\n".join(lines) + "\n"


def run(args):
    exe = Path(args.exe) if args.exe else shared.player_path(args.release)
    if not exe.exists():
        sys.exit(f"No player at {exe}; run the build step first")
    out = Path(args.out).resolve() if args.out else shared.REPO / "Logs" / "perf" / "delam" / datetime.now().strftime("%Y-%m-%d_%H%M%S")
    out.mkdir(parents=True, exist_ok=True)
    result, script, log = out / "host.json", out / "host.txt", out / "host.log"
    script.write_text(scenario(result, args), encoding="utf-8")
    command = [str(exe), f"-testscript={script.as_posix()}", "-skipintro", "-logFile", str(log), "-host", "-port=1179",
               "-ckey=hostingUser", "-screen-width", "1920", "-screen-height", "1080", "-screen-fullscreen", "0"]

    # Settle, quiet, settle, hot, the 15 s countdown, the drain, settle, aftermath; and the round's start.
    expected = 3 + args.seconds + 3 + args.seconds + 20 + 5 + 3 + args.after + 120
    print(f"Running the host (about {expected / 60:.0f} min); log: {log}")
    log.unlink(missing_ok=True)
    result.unlink(missing_ok=True)
    shared.wait(subprocess.Popen(command, cwd=exe.parent), "host", log, expected * 2 + 300)
    passed = write_report(out)
    sys.exit(0 if passed else 1)


def marker(window, name):
    found = next((m for m in window["markers"] if m["name"] == name), None)
    return found["ms"]["mean"] if found else 0.0


def series(data, name):
    found = next((m for m in data["markers"] if m["name"] == name), None)
    return found["ms"] if found else []


def report(data):
    development = data["development"]
    lines = [f"{'Development' if development else 'Release'} player{' (Editor)' if data['editor'] else ''}, Unity {data['unity']}. "
             f"{data['cpu']}, {data['gpu']}, {data['screen']}. The host is a client and the server in one, standing "
             f"{data['hostTilesFromCrystal']:.0f} tiles from the crystal on {STATION}, {data['spawnedObjects']} objects spawned.", ""]
    checks = []

    names = WINDOW_MARKERS if development else []
    lines += ["## The engine", "", "Quiet as the map left it, then held at the hot power (it arcs every step), then once the "
              "blast and its demolition are over. Marker times are the mean a frame.", "",
              "| Window | Frames | Frame mean (ms) | p95 | p99 | Worst | Main thread | "
              + " | ".join(name.split(".")[-1] for name in names) + " | Allocated a frame (B, p50) | Collections |",
              "|" + "---|" * (9 + len(names))]
    for key, title in (("quiet", "Quiet"), ("hot", "Hot"), ("aftermath", "After")):
        w = data.get(key)
        if not w or not w.get("frames"):
            continue
        parts = " | ".join(f"{marker(w, name):.2f}" for name in names)
        lines.append(f"| {title} | {w['frames']} | {w['frameMs']['mean']:.2f} | {w['frameMs']['p95']:.2f} | {w['frameMs']['p99']:.2f} "
                     f"| {w['frameMs']['max']:.1f} | {w['mainThreadMs']['mean']:.2f} | {parts} | {w['allocatedBytes']['p50']:.0f} "
                     f"| {w['collections']} |")
    if development and data.get("hot", {}).get("frames"):
        arcs = marker(data["hot"], "SS3D.Supermatter.Arcs")
        checks.append((arcs <= ARCS_BUDGET_MS, f"running hot, the arcs take {arcs:.2f} ms a frame (budget {ARCS_BUDGET_MS} ms)"))

    blast = data.get("blastIndex", -1)
    frames = data.get("frameMs") or []
    checks.append((0 <= blast < len(frames), "the crystal delaminated"))
    if 0 <= blast < len(frames):
        before = frames[:blast] or [0.0]
        queued = data["queued"]
        drained = next((i for i in range(blast, len(queued)) if queued[i] == 0), len(queued))
        after = frames[blast + 1:drained + 1] or [0.0]
        base = statistics.fmean(before)
        excess = sum(value - base for value in after)
        lines += ["", "## The blast and its demolition", "",
                  f"Blast yield {data['blastYield']:.0f} (the gas the map's engine runs on sets it). The demolition queue "
                  f"drained {data['drainSeconds']:.2f} s after the blast; until then {sum(v > 33.4 for v in after)} frames "
                  f"took over 33 ms and {sum(v > 50 for v in after)} over 50 ms, {excess:.0f} ms over the frames before the "
                  f"blast in all.", "",
                  "| | Frames | Frame (ms) | Worst |", "|---|---|---|---|",
                  f"| Before the blast | {len(before)} | {base:.1f} | {max(before):.1f} |",
                  f"| The blast | 1 | {frames[blast]:.1f} | |",
                  f"| Demolition | {len(after)} | {statistics.fmean(after):.1f} | {max(after):.1f} |"]
        if development:
            lines += ["", "Markers in the blast frame (ms; Atmos.Sim holds the crystal's tick, so the blast is inside it):", ""]
            lines += [f"- {m['name']}: {m['ms'][blast]:.1f}" for m in data["markers"] if m["ms"][blast] >= 0.05]
        lines += ["", f"The frames from the blast, one by one (ms, then the pieces still queued for demolition after it):", "",
                  "| Frame | " + " | ".join(str(i) for i in range(SERIES_FRAMES)) + " |", "|" + "---|" * (SERIES_FRAMES + 1),
                  "| ms | " + " | ".join(f"{v:.0f}" for v in frames[blast:blast + SERIES_FRAMES]) + " |",
                  "| queued | " + " | ".join(str(v) for v in queued[blast:blast + SERIES_FRAMES]) + " |"]
        if development:
            demolition = series(data, "SS3D.Blast.Demolition")[blast:blast + SERIES_FRAMES]
            lines.append("| demolition | " + " | ".join(f"{v:.0f}" for v in demolition) + " |")
        checks.append((frames[blast] <= BLAST_FRAME_BUDGET_MS, f"the blast frame takes {frames[blast]:.0f} ms (budget {BLAST_FRAME_BUDGET_MS:.0f} ms)"))
        hitch = max(after) - base
        checks.append((hitch <= AFTER_HITCH_BUDGET_MS,
                       f"while the demolition drains, the worst frame is {hitch:.0f} ms over the frames before the blast (budget {AFTER_HITCH_BUDGET_MS:.0f} ms)"))
        drain = data["drainSeconds"]
        checks.append((0 <= drain <= DRAIN_BUDGET_S, f"the demolition drains in {drain:.2f} s (budget {DRAIN_BUDGET_S} s)"))
        if data.get("captured"):
            lines += ["", "A Profiler capture was written (`delam.raw`, beside the JSON), so these frames include its cost."]

    errors = data.get("errors", 0)
    checks.append((errors == 0, f"{errors} errors logged"))
    if data.get("errorSamples"):
        lines += ["", "## Errors seen (first line each; the full text is in the JSON)", ""]
        lines += [f"- {m.splitlines()[0]}" for m in dict.fromkeys(data["errorSamples"])]
    return lines, checks


def write_report(out, name="host.json"):
    data = shared.load(out / name)
    body, checks = report(data) if data else ([], [])
    head = [f"# Delamination performance, {out.name}", "", "## Checks", ""]
    head += [f"- {'PASS' if ok else 'FAIL'}: {text}" for ok, text in checks] or ["- no results"]
    path = out / "report.md"
    path.write_text("\n".join(head + [""] + body), encoding="utf-8")
    print("\n".join(head))
    print(f"\nReport: {path}")
    return bool(checks) and all(ok for ok, _ in checks)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    builder = commands.add_parser("build", help="build the player in a copy of the project (procedural_perf.py's)")
    builder.add_argument("--release", action="store_true", help="a release player: frame times only")
    builder.add_argument("--fresh-library", action="store_true", help="copy the import cache again")
    runner = commands.add_parser("run", help="run the player as a host and write the report")
    runner.add_argument("--release", action="store_true")
    runner.add_argument("--exe", help="a player to run instead of the one the build step made")
    runner.add_argument("--out", help="results folder (default Logs/perf/delam/<time>)")
    runner.add_argument("--distance", type=float, default=24, help="tiles from the crystal the host stands (the blast reaches ~20)")
    runner.add_argument("--hot", type=float, default=6000, help="internal energy (MeV) the engine is held at while hot and counting down")
    runner.add_argument("--seconds", type=float, default=6, help="seconds measured quiet and hot")
    runner.add_argument("--after", type=float, default=6, help="seconds measured once the demolition is over")
    runner.add_argument("--capture", action="store_true", help="write a Profiler capture of the blast (development player; skews its frames)")
    reporter = commands.add_parser("report", help="write the report again from a results folder")
    reporter.add_argument("folder")
    reporter.add_argument("--json", default="host.json", help="the results file in it (mppm:delam-perf writes mppm.json)")
    args = parser.parse_args()

    if args.command == "build":
        shared.build(args)
    elif args.command == "run":
        run(args)
    else:
        sys.exit(0 if write_report(Path(args.folder).resolve(), args.json) else 1)


if __name__ == "__main__":
    main()

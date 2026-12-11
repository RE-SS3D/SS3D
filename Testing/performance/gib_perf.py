#!/usr/bin/env python3
"""Performance and stability run of gibbing in a player build: the hitch of one gib, the cost of the remains lying
about, what many gibs leave behind, and explode against the hull.

    python Testing/performance/gib_perf.py build
    python Testing/performance/gib_perf.py run
    python Testing/performance/gib_perf.py report <results folder>

The player is the one procedural_perf.py builds. See Testing/performance/README.md, Gibbing.
"""
import argparse
import statistics
import subprocess
import sys
from datetime import datetime
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import procedural_perf as shared  # noqa: E402  (the build, the player's path and waiting on it)

# Budgets. A gib is a one-off event, so its frame may cost more than a steady one, but not a visible stall.
GIB_SCRIPTS_BUDGET_MS = 8.0     # server gib and client burst (spatter included) of one warm gib, all its frames
GIB_HITCH_BUDGET_MS = 50.0      # the worst frame after a warm gib, over the frames before it
STEADY_SCRIPTS_BUDGET_MS = 1.0  # splats, chunks, ropes, soot and liquid each frame, at the most gibs measured
STEADY_GROWTH_BUDGET_MS = 2.0   # what the most gibs' remains add to the mean frame
CHURN_WARMUP_CYCLES = 3
MEMORY_GROWTH_MB_PER_CYCLE = 0.25
# Reported, summed, as the gib's own work each frame.
STEADY_MARKERS = ["SS3D.Gib.Splats", "SS3D.Gib.Chunks", "SS3D.Gib.Ropes", "SS3D.Soot.Draw", "SS3D.Liquid.Frame"]
SPIKE_MARKERS = ["SS3D.Gib.ServerGib", "SS3D.Gib.Burst", "SS3D.Gib.Spatter"]
BREAKDOWN_MARKERS = 45          # how many markers the breakdown lists
BLAST_MARKERS = ["SS3D.Blast.Spread", "SS3D.Blast.Crew", "SS3D.Blast.Demolition"]


def scenario(result, args):
    lines = ["wait_timeout 300", "wait_connected", "wait_seconds 5", "ready", "start_round", "wait_round Ongoing",
             "embark", "wait_seconds 15", f"gib_output {result.as_posix()}"]
    if args.spikes > 0:
        lines.append(f"gib_spike {args.spikes} {args.bystanders} {args.after}")
    if args.steady:
        lines.append(f"gib_steady {args.warmup} {args.seconds} {args.bystanders} {' '.join(map(str, args.steady))}")
    if args.churn > 0:
        lines.append(f"gib_churn {args.churn} {args.churn_bodies}")
    # Last: it breaks the hull and lets the room out.
    if args.explodes > 0:
        lines.append(f"gib_explode {args.explodes} {args.after}")
    return "\n".join(lines) + "\n"


def run(args):
    exe = Path(args.exe) if args.exe else shared.player_path(args.release)
    if not exe.exists():
        sys.exit(f"No player at {exe}; run the build step first")
    out = Path(args.out).resolve() if args.out else shared.REPO / "Logs" / "perf" / "gib" / datetime.now().strftime("%Y-%m-%d_%H%M%S")
    out.mkdir(parents=True, exist_ok=True)
    result, script, log = out / "host.json", out / "host.txt", out / "host.log"
    script.write_text(scenario(result, args), encoding="utf-8")
    command = [str(exe), f"-testscript={script.as_posix()}", "-skipintro", "-logFile", str(log), "-host", "-port=1179",
               "-ckey=hostingUser", "-screen-width", "1920", "-screen-height", "1080", "-screen-fullscreen", "0"]

    window = 1.5 + 1.5 + args.after + 3
    expected = (args.spikes * window + max(args.steady or [0]) * 0.6 + len(args.steady or []) * (args.warmup + args.seconds)
                + args.churn * (8 + args.churn_bodies * 0.1) + args.explodes * window + 120)
    print(f"Running the host (about {expected / 60:.0f} min); log: {log}")
    log.unlink(missing_ok=True)
    result.unlink(missing_ok=True)
    shared.wait(subprocess.Popen(command, cwd=exe.parent), "host", log, expected * 2 + 300)
    passed = write_report(out)
    sys.exit(0 if passed else 1)


def marker(window, name, key="totalMs"):
    found = next((m for m in window["markers"] if m["name"] == name), None)
    if found is None:
        return 0.0
    return found["totalMs"] if key == "totalMs" else found["ms"][key]


def excess(sample):
    """Frame time over the frames before, summed over the window: what the event cost in all."""
    after, before = sample["after"], sample["baseline"]
    return after["frameMs"]["mean"] * after["frames"] - before["frameMs"]["mean"] * after["frames"]


def spike_rows(samples, markers):
    rows = ["| Repeat | Bystanders bloodied | Frame before (ms) | First frames after | Worst after | Over 33 / 50 ms "
            "| Extra in all (ms) | " + " | ".join(name.split(".")[-1] for name in markers) + " | Allocated (KB) | Errors |",
            "|" + "---|" * (9 + len(markers))]
    for s in samples:
        first = ", ".join(f"{value:.0f}" for value in s["after"]["seriesMs"][:4])
        parts = " | ".join(f"{marker(s['after'], name):.2f}" for name in markers)
        rows.append(f"| {s['repeat']} | {s['bloodied']} of {s['bystanders']} | {s['baseline']['frameMs']['mean']:.1f} | {first} "
                    f"| {s['after']['frameMs']['max']:.1f} | {s['after']['framesOver33']} / {s['after']['framesOver50']} "
                    f"| {excess(s):.0f} | {parts} | {s['after']['allocatedTotalKb']:.0f} | {s['errors']} |")
    return rows


def breakdown_rows(base, most):
    """What grew between two steady points: the markers (inclusive, so a parent holds its children), then the counters."""
    rows = []
    for time, limit, least in ((True, BREAKDOWN_MARKERS, 0.03), (False, 20, 1)):
        before = {(m["category"], m["name"]): m["mean"] for m in base["breakdown"] if m["time"] == time}
        after = {(m["category"], m["name"]): m["mean"] for m in most["breakdown"] if m["time"] == time}
        grown = sorted(((after[key] - before.get(key, 0.0), key) for key in after), reverse=True)
        form = "{:.3f}" if time else "{:.0f}"
        for growth, key in [g for g in grown if g[0] >= least][:limit]:
            rows.append(f"| {key[0]} | {key[1]} | {form.format(before.get(key, 0.0))} | {form.format(after[key])} | +{form.format(growth)} |")
    return rows


def report(data):
    lines = [f"{'Development' if data['development'] else 'Release'} player, Unity {data['unity']}. "
             f"{data['cpu']}, {data['gpu']}, {data['screen']}. The host is a client and the server in one.", ""]
    checks = []
    messages = []
    development = data["development"]

    spikes = data.get("spikes") or []
    if spikes:
        lines += ["## One gib, people standing by", "",
                  "Times in ms. The first gib of a run warms caches and pools, so the checks judge the rest. Marker "
                  "times are summed over the window; Spatter is part of Burst.", ""]
        lines += spike_rows(spikes, SPIKE_MARKERS if development else [])
        warm = spikes[1:] or spikes
        hitch = statistics.fmean(s["after"]["frameMs"]["max"] - s["baseline"]["frameMs"]["mean"] for s in warm)
        checks.append((hitch <= GIB_HITCH_BUDGET_MS,
                       f"a warm gib's worst frame is {hitch:.1f} ms over the frames before it (budget {GIB_HITCH_BUDGET_MS} ms)"))
        if development:
            scripts = statistics.fmean(marker(s["after"], "SS3D.Gib.ServerGib") + marker(s["after"], "SS3D.Gib.Burst") for s in warm)
            checks.append((scripts <= GIB_SCRIPTS_BUDGET_MS,
                           f"a warm gib's server gib and burst take {scripts:.2f} ms (budget {GIB_SCRIPTS_BUDGET_MS} ms)"))
            worst = statistics.fmean(marker(s["after"], "SS3D.Gib.ServerGib", "max") for s in warm)
            lines += ["", f"The server gib is spread over a few frames; its worst frame takes {worst:.2f} ms, the mean of the warm gibs."]
        bloodied = min(s["bloodied"] for s in spikes)
        checks.append((bloodied > 0, f"the spray reached the bystanders: at least {bloodied} bloodied each time"))
        errors = sum(s["errors"] for s in spikes)
        checks.append((errors == 0, f"{errors} errors logged round single gibs"))
        messages += [m.splitlines()[0] for s in spikes for m in s.get("errorSamples") or []]

    steady = data.get("steady") or []
    if steady:
        lines += ["", "## Remains lying about", "",
                  "Bystanders stand round the host while bodies are gibbed a little further out. Each row is measured once the "
                  "remains have settled. Marker times are the mean a frame.", ""]
        names = STEADY_MARKERS + ["SS3D.Liquid.Step"] if development else []
        lines.append("| Gibs | Bloodied | Ropes | Wet tiles | Frame mean (ms) | p95 | p99 | Main thread | "
                     + " | ".join(name.replace("SS3D.", "") for name in names) + " | Allocated a frame (B, p50) | Collections | Errors |")
        lines.append("|" + "---|" * (11 + len(names)))
        for point in steady:
            w = point["window"]
            parts = " | ".join(f"{marker(w, name, 'mean'):.3f}" for name in names)
            lines.append(f"| {point['gibs']} | {point['bloodied']} | {point['ropes']} | {point['wetTiles']} | {w['frameMs']['mean']:.2f} "
                         f"| {w['frameMs']['p95']:.2f} | {w['frameMs']['p99']:.2f} | {w['mainThreadMs']['mean']:.2f} | {parts} "
                         f"| {w['allocatedBytes']['p50']:.0f} | {w['collections']} | {point['errors']} |")
        base, most = steady[0], steady[-1]
        if base["gibs"] == 0 and most["gibs"] > 0:
            growth = most["window"]["frameMs"]["mean"] - base["window"]["frameMs"]["mean"]
            checks.append((growth <= STEADY_GROWTH_BUDGET_MS,
                           f"{most['gibs']} gibs' remains add {growth:+.2f} ms to the mean frame (budget {STEADY_GROWTH_BUDGET_MS} ms)"))
        if development:
            scripts = sum(marker(most["window"], name, "mean") for name in STEADY_MARKERS)
            checks.append((scripts <= STEADY_SCRIPTS_BUDGET_MS,
                           f"with {most['gibs']} gibs, splats, chunks, ropes, soot and liquid take {scripts:.3f} ms a frame "
                           f"(budget {STEADY_SCRIPTS_BUDGET_MS} ms)"))
        if len(steady) > 1 and base.get("breakdown") and most.get("breakdown"):
            lines += ["", f"### What {most['gibs']} gibs add to the main thread", "",
                      "Every Profiler marker, in a window of its own after the one above: ms a frame, children included, then "
                      "the render and physics counters. Recording them all slows the frame, so compare the rows, not the totals.", "",
                      f"| Category | Marker | {base['gibs']} gibs | {most['gibs']} gibs | Growth |", "|---|---|---|---|---|"]
            lines += breakdown_rows(base, most)
        errors = sum(p["errors"] for p in steady)
        checks.append((errors == 0, f"{errors} errors logged with remains lying about"))
        messages += [m.splitlines()[0] for p in steady for m in p.get("errorSamples") or []]

    churn = data.get("churn") or []
    if churn:
        lines += ["", f"## Gibbing and clearing {len(churn) - 1} crowds", "",
                  "After each cycle the remains are cleared as a round's end does, and what is left is counted. The in-game "
                  "console's log list is emptied first: it keeps every line it is sent, whatever logs it.", ""]
        lines.append("| After cycle | Total memory (MB) | Managed (MB) | GameObjects | Meshes | Items | Ropes | Remains | Wet tiles | Liquid meshes |")
        lines.append("|---|---|---|---|---|---|---|---|---|---|")
        for p in churn:
            lines.append(f"| {p['cycle']} | {p['totalMemoryMb']:.0f} | {p['managedMb']:.1f} | {p['gameObjects']} | {p['meshes']} | {p['items']} "
                         f"| {p['ropes']} | {p['remains']} | {p['wetTiles']} | {p['liquidMeshes']} |")
        if len(churn) > CHURN_WARMUP_CYCLES + 2:
            # Against the first cycle, not the start: the first gib makes the shared pools and emitters.
            first, last = churn[1], churn[-1]
            for key, what in (("gameObjects", "GameObjects"), ("meshes", "meshes"), ("ropes", "gut ropes"),
                              ("remains", "gib remains"), ("wetTiles", "wet tiles"), ("liquidMeshes", "liquid meshes")):
                checks.append((last[key] <= first[key], f"{what} left after cycle {last['cycle']}: {last[key]} (after cycle 1: {first[key]})"))
            settled = churn[CHURN_WARMUP_CYCLES:]
            slope = statistics.linear_regression([p["cycle"] for p in settled], [p["managedMb"] for p in settled]).slope
            checks.append((slope <= MEMORY_GROWTH_MB_PER_CYCLE,
                           f"managed memory grows {slope:+.2f} MB a cycle (limit {MEMORY_GROWTH_MB_PER_CYCLE})"))
        else:
            lines += ["", f"Too few cycles to judge leaks (at least {CHURN_WARMUP_CYCLES + 3})."]
        errors = data.get("churnErrors", 0)
        checks.append((errors == 0, f"{errors} errors logged while gibbing and clearing"))
        messages += [m.splitlines()[0] for m in data.get("churnErrorSamples") or []]

    explodes = data.get("explodes") or []
    if explodes:
        lines += ["", "## Explode against the hull", "",
                  "Gib, blast, the wall broken and the room let out to space. Reported, not judged.", ""]
        lines += spike_rows([dict(s, bystanders=0) for s in explodes],
                            (SPIKE_MARKERS + BLAST_MARKERS) if development else [])
        errors = sum(s["errors"] for s in explodes)
        checks.append((errors == 0, f"{errors} errors logged round explodes"))
        messages += [m.splitlines()[0] for s in explodes for m in s.get("errorSamples") or []]

    if messages:
        lines += ["", "## Errors seen (first line each; the full text is in the JSON)", ""]
        lines += [f"- {message}" for message in dict.fromkeys(messages)]
    return lines, checks


def write_report(out):
    data = shared.load(out / "host.json")
    body, checks = report(data) if data else ([], [])
    head = [f"# Gib performance, {out.name}", "", "## Checks", ""]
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
    runner.add_argument("--out", help="results folder (default Logs/perf/gib/<time>)")
    runner.add_argument("--spikes", type=int, default=6, help="single gibs measured (0: none)")
    runner.add_argument("--bystanders", type=int, default=6, help="people standing by each gib")
    runner.add_argument("--after", type=float, default=3, help="seconds measured after each gib or explode")
    runner.add_argument("--steady", nargs="*", type=int, default=[0, 4, 8, 16], help="gibs lying about at each measurement")
    runner.add_argument("--warmup", type=float, default=6, help="seconds the remains settle before a steady measurement")
    runner.add_argument("--seconds", type=float, default=8, help="seconds of each steady measurement")
    runner.add_argument("--churn", type=int, default=12, help="gib-and-clear cycles (0: none; at least 6 to be judged)")
    runner.add_argument("--churn-bodies", type=int, default=8)
    runner.add_argument("--explodes", type=int, default=2, help="explodes against the hull, last (0: none)")
    reporter = commands.add_parser("report", help="write the report again from a results folder")
    reporter.add_argument("folder")
    args = parser.parse_args()

    if args.command == "build":
        shared.build(args)
    elif args.command == "run":
        run(args)
    else:
        sys.exit(0 if write_report(Path(args.folder).resolve()) else 1)


if __name__ == "__main__":
    main()

#!/usr/bin/env python3
"""Performance and stability run of the floor liquids in a player build: the floor flooded more and more, one big spill
spreading, people walking through deep water, every kind of liquid mixed on the same tiles, and flooding and clearing over
and over. And their look sheet: each liquid as a splash, a pool, half dried and dried, from two camera turns 90° apart.

    python Testing/performance/liquid_perf.py build
    python Testing/performance/liquid_perf.py run
    python Testing/performance/liquid_perf.py report <results folder>
    python Testing/performance/liquid_perf.py looks [reagent ...]

The player is the one procedural_perf.py builds. See Testing/performance/README.md, Floor liquids.
"""
import argparse
import statistics
import subprocess
import sys
from datetime import datetime
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import procedural_perf as shared  # noqa: E402  (the build, the player's path and waiting on it)

# Budgets: first ones, not targets from a design. A flood of hundreds of tiles is rare; a few pools are not.
STEADY_SCRIPTS_BUDGET_MS = 2.0   # the liquid's own scripts a frame, client and server, at the most tiles flooded
STEADY_GROWTH_BUDGET_MS = 4.0    # what the most tiles flooded add to the mean frame
FLOOD_HITCH_BUDGET_MS = 50.0     # a spill's worst frame while it spreads, over the frames before it
FLOOD_SCRIPTS_BUDGET_MS = 3.0    # the liquid's own scripts a frame while a spill spreads
WADE_SCRIPTS_BUDGET_MS = 1.5     # the liquid's own scripts a frame with the most people wading
MIX_SCRIPTS_BUDGET_MS = 2.0      # the liquid's own scripts a frame, settled, with the most kinds on every tile
MIX_SPREADING_BUDGET_MS = 3.0    # the same while they spread and mix
MIX_OVERHEAD_BUDGET_MS = 0.5     # what the most kinds add to the liquid's scripts over one kind, settled
MIX_POUR_BUDGET_MS = 50.0        # pouring every kind on every tile, in one frame
FLIP_HITCH_BUDGET_MS = 50.0      # gravity switching over the flooded floor: the worst frame after, over the frames before
FLIP_SCRIPTS_BUDGET_MS = 3.0     # the liquid's own scripts a frame while it lifts or drops
CHURN_WARMUP_CYCLES = 3
MEMORY_GROWTH_MB_PER_CYCLE = 0.25
# The liquid's own scripts: the client's frame (view, stirring, drawing) and the server's step.
SCRIPT_MARKERS = ["SS3D.Liquid.Frame", "SS3D.Liquid.Step"]

# The floor liquids the look sheet shows by default, a row each.
LOOK_LIQUIDS = ["water", "vomit", "blood", "oil", "welding_fuel", "lube", "urine", "feces", "space_cola"]
# Shown beside them: parts of the client's frame.
VIEW_MARKERS = ["FloorLiquidView.Sample", "FloorLiquidView.BuildMeshes", "FloorLiquidFloat.Draw"]
BREAKDOWN_MARKERS = 45           # how many markers the breakdown lists
SNAPSHOT_BYTES = 32              # a wet tile's snapshot on the wire, about (FloorLiquidTileSnapshot's fields)


def scenario(result, args):
    lines = ["wait_timeout 300", "wait_connected", "wait_seconds 5", "ready", "start_round", "wait_round Ongoing",
             "embark", "wait_seconds 15", f"liquid_output {result.as_posix()}"]
    if args.gravity == "off":
        # The gravity command answers later, on the server: give the liquid time to lift before anything is measured.
        lines += ["console gravity off", "wait_seconds 3"]
    if args.steady:
        lines.append(f"liquid_steady {args.warmup} {args.seconds} {args.litres} {' '.join(map(str, args.steady))}")
    if args.floods > 0:
        lines.append(f"liquid_flood {args.floods} {args.flood_litres} {args.after}")
    if args.wade:
        lines.append(f"liquid_wade {args.wade_warmup} {args.seconds} {args.wade_litres} {' '.join(map(str, args.wade))}")
    if args.mix:
        lines.append(f"liquid_mix {args.warmup} {args.seconds} {args.mix_litres} {args.mix_tiles} {' '.join(map(str, args.mix))}")
    if args.flips > 0:
        lines.append(f"liquid_flip {args.warmup} {args.flip_seconds} {args.litres} {args.flip_tiles} {args.flips}")
    if args.churn > 0:
        lines.append(f"liquid_churn {args.churn} {args.churn_tiles} {args.litres}")
    return "\n".join(lines) + "\n"


def run(args):
    exe = Path(args.exe) if args.exe else shared.player_path(args.release)
    if not exe.exists():
        sys.exit(f"No player at {exe}; run the build step first")
    out = Path(args.out).resolve() if args.out else shared.REPO / "Logs" / "perf" / "liquid" / datetime.now().strftime("%Y-%m-%d_%H%M%S")
    out.mkdir(parents=True, exist_ok=True)
    result, script, log = out / "host.json", out / "host.txt", out / "host.log"
    script.write_text(scenario(result, args), encoding="utf-8")
    command = [str(exe), f"-testscript={script.as_posix()}", "-skipintro", "-logFile", str(log), "-host", "-port=1179",
               "-ckey=hostingUser", "-screen-width", "1920", "-screen-height", "1080", "-screen-fullscreen", "0"]

    expected = (len(args.steady or []) * (1 + args.warmup + args.seconds + 6) + args.floods * (3 + args.after) + 6
                + len(args.wade or []) * (1.5 + args.wade_warmup + args.seconds) + 4
                + len(args.mix or []) * (2 + args.warmup + 2 * args.seconds) + args.churn * 6 + 120
                + (args.warmup + args.flips * (3 + args.flip_seconds) + 6 if args.flips > 0 else 0))
    print(f"Running the host (about {expected / 60:.0f} min); log: {log}")
    log.unlink(missing_ok=True)
    result.unlink(missing_ok=True)
    shared.wait(subprocess.Popen(command, cwd=exe.parent), "host", log, expected * 2 + 300)
    passed = write_report(out)
    sys.exit(0 if passed else 1)


def looks(args):
    """The look sheet (LiquidLookAutomation): looks.png, a row a liquid, and looks_<reagent>.png, each row on its own."""
    exe = Path(args.exe) if args.exe else shared.player_path(args.release)
    if not exe.exists():
        sys.exit(f"No player at {exe}; run the build step first")
    out = Path(args.out).resolve() if args.out else shared.REPO / "Logs" / "perf" / "liquid" / datetime.now().strftime("looks_%Y-%m-%d_%H%M%S")
    out.mkdir(parents=True, exist_ok=True)
    sheet, script, log = out / "looks.png", out / "host.txt", out / "host.log"
    liquids = args.reagents or LOOK_LIQUIDS
    lines = ["wait_timeout 300", "wait_connected", "wait_seconds 5", "ready", "start_round", "wait_round Ongoing",
             "embark", "wait_seconds 12"] + (["console gravity off", "wait_seconds 3"] if args.gravity == "off" else []) + [
             f"liquid_deep {sheet.as_posix()} {args.deep}" if args.deep else f"liquid_looks {sheet.as_posix()} {' '.join(liquids)}"]
    script.write_text("\n".join(lines) + "\n", encoding="utf-8")
    command = [str(exe), f"-testscript={script.as_posix()}", "-skipintro", "-logFile", str(log), "-host", "-port=1179",
               "-ckey=hostingUser", "-screen-width", "1920", "-screen-height", "1080", "-screen-fullscreen", "0"]
    print(f"Shooting {len(liquids)} liquids (about {len(liquids) * 25 / 60 + 2:.0f} min); log: {log}")
    log.unlink(missing_ok=True)
    sheet.unlink(missing_ok=True)
    shared.wait(subprocess.Popen(command, cwd=exe.parent), "host", log, len(liquids) * 60 + 400)
    if not sheet.exists():
        sys.exit(f"No sheet written; see {log}")
    print(f"Sheet: {sheet}")


def marker(window, name, key="totalMs"):
    found = next((m for m in window["markers"] if m["name"] == name), None)
    if found is None:
        return 0.0
    return found["totalMs"] if key == "totalMs" else found["ms"][key]


def scripts(window):
    """The liquid's own scripts, ms a frame."""
    return sum(marker(window, name, "mean") for name in SCRIPT_MARKERS)


def window_cells(window, development):
    cells = [f"{window['frameMs']['mean']:.2f}", f"{window['frameMs']['p95']:.2f}", f"{window['frameMs']['max']:.1f}",
             f"{window['mainThreadMs']['mean']:.2f}"]
    if development:
        cells += [f"{marker(window, name, 'mean'):.3f}" for name in SCRIPT_MARKERS + VIEW_MARKERS]
        cells += [f"{marker(window, name, 'max'):.2f}" for name in SCRIPT_MARKERS]
    cells += [f"{window['allocatedBytes']['p50']:.0f}", str(window["collections"])]
    return cells


def window_heads(development):
    heads = ["Frame mean (ms)", "p95", "Worst", "Main thread"]
    if development:
        heads += [name.replace("SS3D.Liquid.", "").replace("FloorLiquidView.", "").replace("FloorLiquidFloat.Draw", "Hover")
                  for name in SCRIPT_MARKERS + VIEW_MARKERS]
        heads += ["Frame worst", "Step worst"]
    return heads + ["Allocated a frame (B, p50)", "Collections"]


def table(heads, rows):
    return ["| " + " | ".join(heads) + " |", "|" + "---|" * len(heads)] + ["| " + " | ".join(row) + " |" for row in rows]


def breakdown_rows(base, most):
    """What grew between two points: the markers (inclusive, so a parent holds its children), then the counters."""
    rows = []
    for time, limit, least in ((True, BREAKDOWN_MARKERS, 0.03), (False, 20, 1)):
        before = {(m["category"], m["name"]): m["mean"] for m in base["breakdown"] if m["time"] == time}
        after = {(m["category"], m["name"]): m["mean"] for m in most["breakdown"] if m["time"] == time}
        grown = sorted(((after[k] - before.get(k, 0.0), k) for k in after), reverse=True)
        form = "{:.3f}" if time else "{:.0f}"
        for growth, k in [g for g in grown if g[0] >= least][:limit]:
            rows.append(f"| {k[0]} | {k[1]} | {form.format(before.get(k, 0.0))} | {form.format(after[k])} | +{form.format(growth)} |")
    return rows


def report(data):
    development = data["development"]
    lines = [f"{'Development' if development else 'Release'} player, Unity {data['unity']}. "
             f"{data['cpu']}, {data['gpu']}, {data['screen']}. The host is a client and the server in one.", "",
             "Marker times are the mean a frame, Step averaged over every frame (the server steps 5 times a second). "
             "Frame is the client's: the view, stirring and drawing; Sample and BuildMeshes are parts of it. Sent a second is "
             f"wet tiles sent to each client, about {SNAPSHOT_BYTES} bytes each. Hover is the part of Frame that draws a "
             "weightless pool's shadow and underside, and its drops.", ""]
    if not data.get("gravity", True):
        lines += ["**Gravity was off for the whole run:** every pool hovers (liquids-zero-g.md).", ""]
    checks = []
    messages = []

    steady = data.get("steady") or []
    if steady:
        lines += ["## The floor flooded", "",
                  f"The nearest floor tiles round the host are flooded, {steady[0]['litres']:.0f} L each (one in four blood, the "
                  "rest water), left to spread, then measured. Wet tiles is how many tiles the liquid reached.", ""]
        heads = ["Tiles flooded", "Wet tiles", "Liquid meshes", "Sent a second"] + window_heads(development) + ["Errors"]
        rows = [[str(p["tiles"]), str(p["wetTiles"]), str(p["liquidMeshes"]), f"{p['sentTilesASecond']:.0f}"]
                + window_cells(p["window"], development) + [str(p["errors"])] for p in steady]
        lines += table(heads, rows)
        base, most = steady[0], steady[-1]
        if base["tiles"] == 0 and most["tiles"] > 0:
            growth = most["window"]["frameMs"]["mean"] - base["window"]["frameMs"]["mean"]
            checks.append((growth <= STEADY_GROWTH_BUDGET_MS,
                           f"{most['tiles']} tiles flooded add {growth:+.2f} ms to the mean frame (budget {STEADY_GROWTH_BUDGET_MS} ms)"))
        if development:
            cost = scripts(most["window"])
            checks.append((cost <= STEADY_SCRIPTS_BUDGET_MS,
                           f"with {most['tiles']} tiles flooded the liquid takes {cost:.3f} ms a frame (budget {STEADY_SCRIPTS_BUDGET_MS} ms)"))
        if len(steady) > 1 and base.get("breakdown") and most.get("breakdown"):
            lines += ["", f"### What {most['tiles']} tiles flooded add to the main thread", "",
                      "Every Profiler marker, in a window of its own after the one above: ms a frame, children included, then "
                      "the render and physics counters. Recording them all slows the frame, so compare the rows, not the totals.", "",
                      f"| Category | Marker | {base['tiles']} tiles | {most['tiles']} tiles | Growth |", "|---|---|---|---|---|"]
            lines += breakdown_rows(base, most)
        errors = sum(p["errors"] for p in steady)
        checks.append((errors == 0, f"{errors} errors logged with the floor flooded"))
        messages += [m.splitlines()[0] for p in steady for m in p.get("errorSamples") or []]

    floods = data.get("floods") or []
    if floods:
        lines += ["", "## One big spill spreading", "",
                  f"{floods[0]['litres']:.0f} L of water spilled on one tile, measured while it spreads. Worst over before is the "
                  "worst frame after the spill over the mean frame before it.", ""]
        heads = ["Repeat", "Wet tiles at the end", "Sent a second", "Frame before (ms)", "Worst over before"] \
            + window_heads(development) + ["Errors"]
        rows = [[str(s["repeat"]), str(s["wetTiles"]), f"{s['sentTilesASecond']:.0f}", f"{s['baseline']['frameMs']['mean']:.2f}",
                 f"{s['after']['frameMs']['max'] - s['baseline']['frameMs']['mean']:.1f}"]
                + window_cells(s["after"], development) + [str(s["errors"])] for s in floods]
        lines += table(heads, rows)
        hitch = statistics.fmean(s["after"]["frameMs"]["max"] - s["baseline"]["frameMs"]["mean"] for s in floods)
        checks.append((hitch <= FLOOD_HITCH_BUDGET_MS,
                       f"a spreading spill's worst frame is {hitch:.1f} ms over the frames before it (budget {FLOOD_HITCH_BUDGET_MS} ms)"))
        if development:
            cost = statistics.fmean(scripts(s["after"]) for s in floods)
            checks.append((cost <= FLOOD_SCRIPTS_BUDGET_MS,
                           f"while a spill spreads the liquid takes {cost:.3f} ms a frame (budget {FLOOD_SCRIPTS_BUDGET_MS} ms)"))
        errors = sum(s["errors"] for s in floods)
        checks.append((errors == 0, f"{errors} errors logged round spills"))
        messages += [m.splitlines()[0] for s in floods for m in s.get("errorSamples") or []]

    wade = data.get("wade") or []
    if wade:
        lines += ["", "## People walking through deep water", "",
                  "The floor round the host is flooded deep, and more and more people walk round circles in it. Wading is how "
                  "many stood in liquid at the end.", ""]
        heads = ["Bodies", "Wading", "Wet tiles", "Sent a second"] + window_heads(development) + ["Errors"]
        rows = [[str(p["bodies"]), str(p["wading"]), str(p["wetTiles"]), f"{p['sentTilesASecond']:.0f}"]
                + window_cells(p["window"], development) + [str(p["errors"])] for p in wade]
        lines += table(heads, rows)
        most = wade[-1]
        checks.append((most["wading"] >= most["bodies"] * 0.75,
                       f"{most['wading']} of {most['bodies']} bodies stood in the water"))
        if development:
            cost = scripts(most["window"])
            checks.append((cost <= WADE_SCRIPTS_BUDGET_MS,
                           f"with {most['bodies']} people wading the liquid takes {cost:.3f} ms a frame (budget {WADE_SCRIPTS_BUDGET_MS} ms)"))
        errors = wade[-1]["errors"]
        checks.append((errors == 0, f"{errors} errors logged with people wading"))
        messages += [m.splitlines()[0] for m in wade[-1].get("errorSamples") or []]

    mix = data.get("mix") or []
    if mix:
        lines += ["", "## Many liquids mixing", "",
                  f"The nearest {mix[0]['tiles']} floor tiles each take {mix[0]['litres']:.0f} L split over that many different "
                  "liquids, in one frame, each tile starting at its own place in the list, so the tiles beside hold other mixes "
                  "and mix again as they run together. Measured while they spread (from the pour, its frame included) and once "
                  "settled. Pour is the time the pours took.", ""]
        heads = ["Kinds a tile", "When", "Wet tiles", "Pour (ms)", "Sent a second"] + window_heads(development) + ["Errors"]
        rows = []
        for p in mix:
            rows.append([str(p["kinds"]), "spreading", "", f"{p['pourMs']:.1f}", f"{p['spreadingSentASecond']:.0f}"]
                        + window_cells(p["spreading"], development) + [""])
            rows.append([str(p["kinds"]), "settled", str(p["wetTiles"]), "", f"{p['settledSentASecond']:.0f}"]
                        + window_cells(p["settled"], development) + [str(p["errors"])])
        lines += table(heads, rows)
        one, most = mix[0], mix[-1]
        checks.append((most["pourMs"] <= MIX_POUR_BUDGET_MS,
                       f"pouring {most['kinds']} kinds on {most['tiles']} tiles takes {most['pourMs']:.1f} ms (budget {MIX_POUR_BUDGET_MS} ms)"))
        if development:
            cost = scripts(most["settled"])
            checks.append((cost <= MIX_SCRIPTS_BUDGET_MS,
                           f"with {most['kinds']} kinds on every tile, settled, the liquid takes {cost:.3f} ms a frame (budget {MIX_SCRIPTS_BUDGET_MS} ms)"))
            cost = scripts(most["spreading"])
            checks.append((cost <= MIX_SPREADING_BUDGET_MS,
                           f"while {most['kinds']} kinds spread and mix the liquid takes {cost:.3f} ms a frame (budget {MIX_SPREADING_BUDGET_MS} ms)"))
            if len(mix) > 1:
                overhead = scripts(most["settled"]) - scripts(one["settled"])
                checks.append((overhead <= MIX_OVERHEAD_BUDGET_MS,
                               f"{most['kinds']} kinds a tile add {overhead:+.3f} ms a frame over {one['kinds']} (budget {MIX_OVERHEAD_BUDGET_MS} ms)"))
        errors = sum(p["errors"] for p in mix)
        checks.append((errors == 0, f"{errors} errors logged with liquids mixing"))
        messages += [m.splitlines()[0] for p in mix for m in p.get("errorSamples") or []]

    flips = data.get("flips") or []
    if flips:
        lines += ["", "## Gravity switching over a flooded floor", "",
                  f"The nearest {flips[0]['tiles']} floor tiles are flooded, then gravity is switched again and again: off, the "
                  "liquid lifts and hovers; on, it drops back. Worst over before is the worst frame after a switch over the mean "
                  "frame before it; what is loaded is counted after each.", ""]
        heads = ["Switch", "Gravity", "Wet tiles", "Frame before (ms)", "Worst over before"] + window_heads(development) \
            + ["GameObjects", "Meshes", "Materials", "Errors"]
        rows = [[str(s["flip"]), "on" if s["gravity"] else "off", str(s["wetTiles"]), f"{s['before']['frameMs']['mean']:.2f}",
                 f"{s['after']['frameMs']['max'] - s['before']['frameMs']['mean']:.1f}"] + window_cells(s["after"], development)
                + [str(s["gameObjects"]), str(s["meshes"]), str(s["materials"]), str(s["errors"])] for s in flips]
        lines += table(heads, rows)
        for direction in (False, True):
            these = [s for s in flips if s["gravity"] == direction]
            if not these:
                continue
            word = "on" if direction else "off"
            hitch = max(s["after"]["frameMs"]["max"] - s["before"]["frameMs"]["mean"] for s in these)
            checks.append((hitch <= FLIP_HITCH_BUDGET_MS,
                           f"gravity going {word} over {these[0]['tiles']} flooded tiles: worst frame {hitch:.1f} ms over the frames before (budget {FLIP_HITCH_BUDGET_MS} ms)"))
            if development:
                cost = max(scripts(s["after"]) for s in these)
                checks.append((cost <= FLIP_SCRIPTS_BUDGET_MS,
                               f"while the liquid {'drops' if direction else 'lifts'} it takes {cost:.3f} ms a frame (budget {FLIP_SCRIPTS_BUDGET_MS} ms)"))
            if len(these) > 1:
                first, last = these[0], these[-1]
                for key, what in (("gameObjects", "GameObjects"), ("meshes", "meshes"), ("materials", "materials")):
                    checks.append((last[key] <= first[key],
                                   f"{what} after the last switch {word}: {last[key]} (after the first: {first[key]})"))
        errors = flips[-1]["errors"]
        checks.append((errors == 0, f"{errors} errors logged while gravity switched"))
        messages += [m.splitlines()[0] for m in flips[-1].get("errorSamples") or []]

    churn = data.get("churn") or []
    if churn:
        lines += ["", f"## Flooding and clearing {len(churn) - 1} times", "",
                  "After each cycle the floor is cleared and what is left is counted.", ""]
        heads = ["After cycle", "Total memory (MB)", "Managed (MB)", "GameObjects", "Meshes", "Wet tiles", "Liquid meshes"]
        rows = [[str(p["cycle"]), f"{p['totalMemoryMb']:.0f}", f"{p['managedMb']:.1f}", str(p["gameObjects"]), str(p["meshes"]),
                 str(p["wetTiles"]), str(p["liquidMeshes"])] for p in churn]
        lines += table(heads, rows)
        last = churn[-1]
        checks.append((last["wetTiles"] == 0, f"wet tiles left after the last clear: {last['wetTiles']}"))
        if len(churn) > CHURN_WARMUP_CYCLES + 2:
            # Against the first cycle, not the start: the first flood makes the shared buffers and meshes.
            first = churn[1]
            for key, what in (("gameObjects", "GameObjects"), ("meshes", "meshes"), ("liquidMeshes", "liquid meshes")):
                checks.append((last[key] <= first[key], f"{what} left after cycle {last['cycle']}: {last[key]} (after cycle 1: {first[key]})"))
            settled = churn[CHURN_WARMUP_CYCLES:]
            slope = statistics.linear_regression([p["cycle"] for p in settled], [p["managedMb"] for p in settled]).slope
            checks.append((slope <= MEMORY_GROWTH_MB_PER_CYCLE,
                           f"managed memory grows {slope:+.2f} MB a cycle (limit {MEMORY_GROWTH_MB_PER_CYCLE})"))
        else:
            lines += ["", f"Too few cycles to judge leaks (at least {CHURN_WARMUP_CYCLES + 3})."]
        errors = data.get("churnErrors", 0)
        checks.append((errors == 0, f"{errors} errors logged while flooding and clearing"))
        messages += [m.splitlines()[0] for m in data.get("churnErrorSamples") or []]

    if messages:
        lines += ["", "## Errors seen (first line each; the full text is in the JSON)", ""]
        lines += [f"- {message}" for message in dict.fromkeys(messages)]
    return lines, checks


def write_report(out):
    data = shared.load(out / "host.json")
    body, checks = report(data) if data else ([], [])
    head = [f"# Floor liquid performance, {out.name}", "", "## Checks", ""]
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
    runner.add_argument("--out", help="results folder (default Logs/perf/liquid/<time>)")
    runner.add_argument("--steady", nargs="*", type=int, default=[0, 100, 300, 800], help="floor tiles flooded at each measurement")
    runner.add_argument("--litres", type=float, default=30, help="litres poured on each tile flooded")
    runner.add_argument("--warmup", type=float, default=8, help="seconds the flood spreads before a steady measurement")
    runner.add_argument("--seconds", type=float, default=6, help="seconds of each steady and wading measurement")
    runner.add_argument("--floods", type=int, default=3, help="big spills measured (0: none)")
    runner.add_argument("--flood-litres", type=float, default=600, help="litres in each big spill")
    runner.add_argument("--after", type=float, default=6, help="seconds measured after each big spill")
    runner.add_argument("--wade", nargs="*", type=int, default=[0, 10, 20], help="people walking through deep water at each measurement")
    runner.add_argument("--wade-litres", type=float, default=40, help="litres poured on each tile round the host for wading")
    runner.add_argument("--wade-warmup", type=float, default=3, help="seconds people walk before each wading measurement")
    runner.add_argument("--mix", nargs="*", type=int, default=[1, 3, 6, 9], help="kinds of liquid on every tile at each mixing measurement")
    runner.add_argument("--mix-tiles", type=int, default=300, help="floor tiles the mixed liquids are poured on")
    runner.add_argument("--mix-litres", type=float, default=30, help="litres poured on each of them, split over the kinds")
    runner.add_argument("--gravity", choices=["on", "off"], default="on", help="gravity for the whole run (off: every pool hovers)")
    runner.add_argument("--flips", type=int, default=4, help="gravity switches over a flooded floor (0: none)")
    runner.add_argument("--flip-tiles", type=int, default=800, help="floor tiles flooded for the gravity switches")
    runner.add_argument("--flip-seconds", type=float, default=4, help="seconds measured after each gravity switch")
    runner.add_argument("--churn", type=int, default=10, help="flood-and-clear cycles (0: none; at least 6 to be judged)")
    runner.add_argument("--churn-tiles", type=int, default=200)
    reporter = commands.add_parser("report", help="write the report again from a results folder")
    reporter.add_argument("folder")
    shooter = commands.add_parser("looks", help="shoot the floor liquids' look sheet")
    shooter.add_argument("reagents", nargs="*", help=f"reagent ids, a row each (default: {' '.join(LOOK_LIQUIDS)})")
    shooter.add_argument("--release", action="store_true")
    shooter.add_argument("--gravity", choices=["on", "off"], default="on", help="off: every pool hovers")
    shooter.add_argument("--exe", help="a player to run instead of the one the build step made")
    shooter.add_argument("--out", help="folder for the sheet (default Logs/perf/liquid/looks_<time>)")
    shooter.add_argument("--deep", type=float, help="instead, a deep flood of this many litres, still and stirred")
    args = parser.parse_args()

    if args.command == "build":
        shared.build(args)
    elif args.command == "run":
        run(args)
    elif args.command == "looks":
        looks(args)
    else:
        sys.exit(0 if write_report(Path(args.folder).resolve()) else 1)


if __name__ == "__main__":
    main()

#!/usr/bin/env python3
"""The matter model's server budget in a player build (Documents/architecture/2026-12_matter-model.md, Decision 18): what the
atmos and floor liquid ticks cost and allocate in a normal round, with a 5,000-tile flood in a room laid in space beside the
station, and with that room's wall breached.

    python Testing/performance/matter_perf.py build
    python Testing/performance/matter_perf.py run
    python Testing/performance/matter_perf.py report <results folder>

The player is the one procedural_perf.py builds. See Testing/performance/README.md, Matter budget.
"""
import argparse
import os
import signal
import subprocess
import sys
import time
from datetime import datetime
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import procedural_perf as shared  # noqa: E402  (the build, the player's path and waiting on it)

# Decision 18 caps liquid + exchange + reactions a server tick at 1 ms in a normal round and 2 ms with a 5,000-tile flood
# and a breach, allocating nothing. Decision 58 gives the floor liquid's step (all that runs until phases 5 and 6) 1.0 ms of
# the flood's 2, and 0.5 ms on a station's own flood (Firststation's 1,558 tiles).
NORMAL_BUDGET_MS = 1.0
ROOM_FLOOD_BUDGET_MS = 1.0
STATION_FLOOD_BUDGET_MS = 0.5
ALLOCATION_BUDGET_BYTES = 0


def scenario(result, args):
    lines = ["wait_timeout 300", "wait_connected", "wait_seconds 5", f"use_station {args.station} Extended",
             *([f"wait_clients {args.clients}", "wait_seconds 5"] if args.clients else []),
             "ready", "start_round", "wait_round Ongoing", "embark",
             *([f"wait_players {args.clients + 1}"] if args.clients else []),
             "wait_seconds 15", f"matter_output {result.as_posix()}",
             f"matter_audit {'on' if args.audit else 'off'}",
             f"matter_sample normal {args.seconds}",
             *([f"matter_room {args.room}"] if args.room > 0 else []),
             f"matter_flood {args.tiles} {args.litres}", f"wait_seconds {args.warmup}",
             f"matter_sample flood {args.seconds}",
             "matter_breach", "wait_seconds 2",
             f"matter_sample breach {args.seconds}"]
    return "\n".join(lines) + "\n"


def start_clients(exe, out, count):
    """Headless players that join the host and stand in the round, so the server's ticks include what they send."""
    script = out / "client.txt"
    script.write_text("\n".join(["wait_timeout 600", "wait_connected", "ready", "wait_round Ongoing", "embark",
                                 "assert_embarked", "wait_seconds 3600"]) + "\n", encoding="utf-8")
    return [subprocess.Popen([str(exe), "-batchmode", "-nographics", f"-testscript={script.as_posix()}", "-skipintro",
                              "-logFile", str(out / f"client{i}.log"), "-ip=127.0.0.1", "-port=1179", f"-ckey=perfClient{i}"],
                             cwd=exe.parent, start_new_session=True) for i in range(count)]


def run(args):
    exe = Path(args.exe) if args.exe else shared.player_path(args.release)
    if not exe.exists():
        sys.exit(f"No player at {exe}; run the build step first")
    out = Path(args.out).resolve() if args.out else shared.REPO / "Logs" / "perf" / "matter" / datetime.now().strftime("%Y-%m-%d_%H%M%S")
    out.mkdir(parents=True, exist_ok=True)
    result, script, log = out / "host.json", out / "host.txt", out / "host.log"
    script.write_text(scenario(result, args), encoding="utf-8")
    command = [str(exe), f"-testscript={script.as_posix()}", "-skipintro", "-logFile", str(log), "-host", "-port=1179",
               "-ckey=hostingUser", "-screen-width", "1920", "-screen-height", "1080", "-screen-fullscreen", "0"]
    if args.gamescope:
        # Linux: no window on the desktop. The budget is the server's ticks, which the GPU doesn't change.
        command = ["gamescope", "--backend", "headless", "-W", "1920", "-H", "1080", "--", *command]
    expected = 3 * (args.seconds + 2) + args.warmup + 120 + (60 if args.room > 0 else 0)
    print(f"Running the host (about {expected / 60:.0f} min); log: {log}")
    log.unlink(missing_ok=True)
    result.unlink(missing_ok=True)
    # Its own process group, so stopping it also stops gamescope's reaper and the player under it.
    process = subprocess.Popen(command, cwd=exe.parent, start_new_session=True)
    clients = []
    try:
        if args.clients:
            # The host has to be listening before they ask to join.
            time.sleep(30)
            clients = start_clients(exe, out, args.clients)
        shared.wait(process, "host", log, expected * 2 + 300)
    finally:
        for client in clients:
            client.kill()
        if hasattr(os, "killpg"):
            try:
                os.killpg(process.pid, signal.SIGKILL)
            except ProcessLookupError:
                pass
    write_report(out)


def report(data):
    rows = ["| Sample | Atmos ms/tick p50 / p95 / max | Liquid ms/tick p50 / p95 / max | Exchange ms/tick p50 / p95 / max | "
            "Reactions ms/tick p50 / p95 / max | Tick frames over quiet, bytes | Active cells | Wet tiles | Errors |",
            "|---|---|---|---|---|---|---|---|---|"]
    notes = []
    for sample in data.get("samples", []):
        atmos, liquids = sample["atmos"], sample["liquids"]
        # The exchange stage (phase 5); a run from before it has none.
        exchange = sample.get("exchange") or {"p50": 0.0, "p95": 0.0, "max": 0.0}
        # The reactions stage (phase 6), likewise.
        reactions = sample.get("reactions") or {"p50": 0.0, "p95": 0.0, "max": 0.0}
        extra = max(0.0, sample["tickFrameBytes"] - sample["quietFrameBytes"])
        rows.append(f"| {sample['label']} | {atmos['p50']:.2f} / {atmos['p95']:.2f} / {atmos['max']:.2f} "
                    f"| {liquids['p50']:.2f} / {liquids['p95']:.2f} / {liquids['max']:.2f} "
                    f"| {exchange['p50']:.2f} / {exchange['p95']:.2f} / {exchange['max']:.2f} "
                    f"| {reactions['p50']:.2f} / {reactions['p95']:.2f} / {reactions['max']:.2f} | {extra:.0f} "
                    f"| {sample['peakActiveCells']} | {sample['peakWetTiles']} | {sample['errors']} |")
        flood_budget = ROOM_FLOOD_BUDGET_MS if data.get("roomTiles") else STATION_FLOOD_BUDGET_MS
        budget = NORMAL_BUDGET_MS if sample["label"] == "normal" else flood_budget
        if liquids["p95"] > budget:
            notes.append(f"- over budget: {sample['label']} liquid p95 {liquids['p95']:.2f} ms > {budget} ms")
        if data.get("development") and extra > ALLOCATION_BUDGET_BYTES:
            notes.append(f"- allocates: {sample['label']} tick frames allocate {extra:.0f} B more than quiet ones")
    where = (f"in a {data['roomTiles']}-tile room laid beside the station (air settled in {data.get('roomSettleSeconds', 0):.1f} s); "
             f"its far wall breached {data.get('breachMetres', 0):.1f} m from its centre"
             if data.get("roomTiles") else f"round the host; breach {data.get('breachMetres', 0):.1f} m from the host")
    head = [f"Flooded {data.get('floodedTiles', 0)} tiles {where}. "
            f"{'Development' if data.get('development') else 'Release'} player, {data.get('cpu', '?')}.", ""]
    if not data.get("development"):
        head += ["A release player has no allocation counter: the bytes column reads 0.", ""]
    return head + rows + [""] + (["## Over Decision 58", ""] + notes if notes else ["Within Decision 18."])


def write_report(out):
    data = shared.load(out / "host.json")
    body = report(data) if data else ["No results."]
    path = out / "report.md"
    path.write_text("\n".join([f"# Matter budget, {out.name}", ""] + body) + "\n", encoding="utf-8")
    print("\n".join(body))
    print(f"\nReport: {path}")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    builder = commands.add_parser("build", help="build the player in a copy of the project (procedural_perf.py's)")
    builder.add_argument("--release", action="store_true", help="a release player: no allocation counter")
    builder.add_argument("--fresh-library", action="store_true", help="copy the import cache again")
    runner = commands.add_parser("run", help="run the player as a host and write the report")
    runner.add_argument("--release", action="store_true")
    runner.add_argument("--exe", help="a player to run instead of the one the build step made")
    runner.add_argument("--out", help="results folder (default Logs/perf/matter/<time>)")
    runner.add_argument("--gamescope", action="store_true", help="Linux: run the player in a headless gamescope")
    runner.add_argument("--audit", action="store_true", help="keep the development-only matter audit on, its census in the tick times")
    runner.add_argument("--station", default="Firststation", help="the map the round loads")
    runner.add_argument("--room", type=int, default=71,
                        help="side of the walled floor laid in space beside the station and flooded (71: 5,041 tiles); "
                             "0 floods the station round the host instead")
    runner.add_argument("--clients", type=int, default=0, help="headless clients that join the host, for what sending costs the server")
    runner.add_argument("--tiles", type=int, default=5000, help="floor tiles flooded round the host")
    runner.add_argument("--litres", type=float, default=30, help="litres poured on each")
    runner.add_argument("--warmup", type=float, default=8, help="seconds the flood spreads before it is sampled")
    runner.add_argument("--seconds", type=float, default=20, help="seconds of each sample")
    reporter = commands.add_parser("report", help="write the report again from a results folder")
    reporter.add_argument("folder")
    args = parser.parse_args()

    if args.command == "build":
        shared.build(args)
    elif args.command == "run":
        run(args)
    else:
        write_report(Path(args.folder).resolve())


if __name__ == "__main__":
    main()

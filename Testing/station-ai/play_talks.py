#!/usr/bin/env python3
"""Plays the conversations in talks.json turn by turn, the AI's own answers in its log, and writes them out to be read.

    STATION_AI_KEY=... python3 Testing/station-ai/play_talks.py --model deepseek-flash --out talks.md

For what the graded situations can't show: whether it remembers, reasons and sounds like someone. Nothing is graded.
"""
import argparse, concurrent.futures as cf, json, sys
from pathlib import Path
import run_trial as trial


def play(args, st, talk):
    log, out, bolted = [], [], []
    for turn in talk["turns"]:
        log += turn["log"]
        out += [f"> {x}  " for x in turn["log"]]
        sit = {"id": talk["about"], "say": "any", **talk, **turn, "log": log, "channel": turn["log"][-1].split(" | ")[0]}
        if bolted:
            sit["now"] = {"doors": "Doors open or bolted now: " + "; ".join(f"{x} (bolted by you)" for x in bolted) + "."}
        r = trial.one(args, st, sit, 0)
        if "error" in r:
            out.append(f"- ERROR {r['error']}")
            break
        log += [f"Cameras | {trial.look(st, sit, x)}" for x in r["looked"]]
        try:
            a = json.loads(r["raw"][r["raw"].index("{"):r["raw"].rindex("}") + 1])
        except ValueError:
            out.append("- unreadable: " + r["raw"][:200])
            continue
        for x in a.get("doors") or []:
            bolted = [y for y in bolted if y != x["door"]] + [x["door"]] * (x["do"] == "bolt")
            log.append(f"Equipment | You did {x['do']} {x['door']}.")
        for x in a.get("say") or []:
            log.append(f"{x['channel']} | {st['name']}: {x['text']}")
        said = " / ".join(x["text"] if x["channel"] == sit["channel"] else f"({x['channel']}) {x['text']}" for x in a.get("say") or []) or "(silent)"
        acts = "".join(f" [{x['do']} {x['door']}]" for x in a.get("doors") or []) + "".join(f" [looked at {x}]" for x in r["looked"])
        out += ["", f"**{st['name']}** ({r['seconds']:.1f}s): {said}{acts}", ""]
    return f"## {talk['about']}\n\n" + "\n".join(out)


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--model", required=True)
    p.add_argument("--url", default="https://api.deepseek.com")
    p.add_argument("--thinking", choices=["on", "off", "leave"], default="on")
    p.add_argument("--effort", default="medium")
    p.add_argument("--brief", type=Path, default=trial.BRIEF, help="another brief to compare with")
    p.add_argument("--runs", type=int, default=1)
    p.add_argument("--out", type=Path, required=True)
    args = p.parse_args()
    args.quiet = 24
    trial.BRIEF = args.brief
    st, talks = trial.load("station.json"), trial.load("talks.json") * args.runs
    with cf.ThreadPoolExecutor(6) as ex:
        args.out.write_text(f"# Station AI talks: {args.model}\n\n" + "\n\n".join(ex.map(lambda t: play(args, st, t), talks)) + "\n", encoding="utf-8")
    return 0


if __name__ == "__main__":
    sys.exit(main())

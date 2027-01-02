#!/usr/bin/env python3
"""What the station AI's calls to the language model used and cost, from a server's Logs/StationAiCalls.

  python3 Testing/station-ai/usage.py                       # this checkout's rounds
  python3 Testing/station-ai/usage.py <folder or files>     # a server's, copied here
  python3 Testing/station-ai/usage.py <file> --show 12      # one call in full: what it was asked and answered

Costs are at the prices in the server's key file, DeepSeek's peak prices unless it says otherwise: the bill is never higher.
"""
import argparse
import json
import statistics
from collections import defaultdict
from pathlib import Path

LOGS = Path(__file__).resolve().parents[2] / "Logs/StationAiCalls"


def read(path):
    calls = []
    for line in path.read_text(encoding="utf-8").splitlines():
        try:
            calls.append(json.loads(line))
        except json.JSONDecodeError:
            pass  # a server that was stopped while it wrote leaves half a line
    return calls


def at(values, share):
    values = sorted(values)
    return values[min(len(values) - 1, int(len(values) * share))] if values else 0


def percent(part, whole):
    return f"{100 * part / whole:.0f} %" if whole else "-"


def total(calls, key):
    return sum(c[key] for c in calls)


def table(head, rows):
    rows = [[str(x) for x in row] for row in [head, *rows]]
    widths = [max(len(row[i]) for row in rows) for i in range(len(head))]
    for row in rows:
        print("  " + "  ".join(x.ljust(w) if i == 0 else x.rjust(w) for i, (x, w) in enumerate(zip(row, widths))).rstrip())
    print()


def did_nothing(call):
    """Answered, and neither said, did nor looked at anything: paid for silence."""
    if call["result"] != "answered" or call["cause"] in ("summary", "reconnect"):
        return False
    text = call["reply"]
    try:
        answer = json.loads(text[text.index("{"):text.rindex("}") + 1])
    except ValueError:
        return False
    return not any(answer.get(key) for key in ("say", "doors", "air", "look"))


def report(rounds):
    print("Rounds")
    rows = []
    for path, calls in rounds:
        # Up to its last call: how long the round went on after that isn't in the file.
        minutes = calls[-1]["shift"] / 60
        money = total(calls, "cost")
        rows.append([path.stem, f"{minutes:.0f}", max(c["crew"] for c in calls), len(calls), f"${money:.4f}",
                     f"${money * 60 / minutes:.3f}" if minutes >= 1 else "-", ", ".join(sorted({c["model"] for c in calls}))])
    table(["round", "minutes", "crew", "calls", "cost", "an hour", "model"], rows)

    calls = [c for _, round_calls in rounds for c in round_calls]
    money = total(calls, "cost")
    print("Why it was called")
    causes = defaultdict(list)
    for c in calls:
        causes[c["cause"]].append(c)
    rows = []
    for cause, group in sorted(causes.items(), key=lambda item: -total(item[1], "cost")):
        seconds = [c["seconds"] for c in group if c["result"] == "answered"]
        rows.append([cause, len(group), f"${total(group, 'cost'):.4f}", percent(total(group, "cost"), money),
                     f"{total(group, 'cost') / len(group) * 100:.3f} ct", round(statistics.mean(c["cached"] + c["fresh"] for c in group)),
                     round(statistics.mean(c["output"] for c in group)), f"{at(seconds, .5):.1f} s", f"{at(seconds, .95):.1f} s",
                     sum(map(did_nothing, group))])
    table(["cause", "calls", "cost", "share", "each", "tokens in", "out", "usual time", "slow 5 %", "silent"], rows)

    print("What the money went to")
    output, thinking = total(calls, "output"), total(calls, "thinking")
    table(["", "tokens", "cost", "share"], [
        ["input, cached", total(calls, "cached"), f"${total(calls, 'cachedCost'):.4f}", percent(total(calls, "cachedCost"), money)],
        ["input, new", total(calls, "fresh"), f"${total(calls, 'freshCost'):.4f}", percent(total(calls, "freshCost"), money)],
        ["output", output, f"${total(calls, 'outputCost'):.4f}", percent(total(calls, "outputCost"), money)],
        ["  of it thinking", thinking, f"${total(calls, 'outputCost') * thinking / output if output else 0:.4f}",
         percent(total(calls, "outputCost") * thinking / output if output else 0, money)],
    ])

    print("What a prompt is made of (characters)")
    table(["", "usual", "largest"], [[name, at([c[key] for c in calls], .5), max(c[key] for c in calls)]
                                     for name, key in (("instructions", "briefChars"), ("log", "logChars"), ("now", "nowChars"))])

    lost = [c for c in calls if c["result"] != "answered"]
    if lost:
        print("Came to nothing")
        errors = defaultdict(list)
        for c in lost:
            errors[f"{c['result']}: {c['error'] or 'not the JSON it was asked for'}"[:90]].append(c)
        table(["", "calls", "cost"], [[e, len(g), f"${total(g, 'cost'):.4f}"] for e, g in sorted(errors.items(), key=lambda i: -len(i[1]))])
    guessed = sum(c["isEstimate"] for c in calls)
    if guessed:
        print(f"{guessed} calls never reported their tokens; theirs are estimated, on the high side.\n")

    print("Dearest calls (--show <number> with that round's file)")
    numbered = [(c, path.stem, i) for path, round_calls in rounds for i, c in enumerate(round_calls, 1)]
    table(["round", "number", "cause", "in", "new", "out", "cost"],
          [[name, i, c["cause"], c["cached"] + c["fresh"], c["fresh"], c["output"], f"${c['cost']:.4f}"]
           for c, name, i in sorted(numbered, key=lambda x: -x[0]["cost"])[:5]])


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("paths", nargs="*", type=Path, default=[LOGS])
    parser.add_argument("--show", type=int, metavar="NUMBER")
    args = parser.parse_args()
    files = [f for p in args.paths for f in (sorted(p.glob("*.jsonl")) if p.is_dir() else [p])]
    rounds = [(f, calls) for f in files if (calls := read(f))]
    if not rounds:
        parser.exit(1, f"no calls in {', '.join(map(str, args.paths))}\n")
    if args.show is None:
        report(rounds)
        return
    calls = rounds[0][1]
    if len(rounds) != 1 or not 1 <= args.show <= len(calls):
        parser.error(f"--show needs one round's file, and a number from 1 to {len(calls)}")
    call = calls[args.show - 1]
    brief = next(c["brief"] for c in reversed(calls[:args.show]) if c["brief"])
    print(json.dumps({k: v for k, v in call.items() if k not in ("brief", "situation", "reply")}, indent=1))
    print("\n=== Instructions\n" + ("(a summary has its own, in StationAiMind.cs)" if call["cause"] == "summary" else brief))
    print("\n=== Asked\n" + call["situation"] + "\n\n=== Answered\n" + (call["reply"] or call["error"]))


if __name__ == "__main__":
    main()

#!/usr/bin/env python3
"""Name what failed in a nightly, and what is new since the previous one, as Markdown.

    python3 -I -B Tools/ci/nightly_failures.py --playmode <results.xml> [--previous-playmode <results.xml>]
                                               [--smoke <smoke-set-failed.txt>] [--previous-smoke <...>]

The PlayMode inputs are NUnit XML from Tools/run_playmode_tests.sh; the smoke inputs are the one-scenario-per-line
lists run_smoke_set.sh writes. A missing or unreadable file means "no result", never "no failures": the job that
should have written it failed earlier, and the report says so. Without a previous night every failure counts as new.
"""
import argparse
import sys
import xml.etree.ElementTree as ElementTree
from pathlib import Path

PREFIX = "SS3D.Tests."
MESSAGE_CHARS = 160
LIST_LIMIT = 40


def playmode_failures(path):
    """{test name: first line of its failure message}, or None when there is no readable result."""
    if not path or not Path(path).is_file():
        return None
    try:
        root = ElementTree.parse(path).getroot()
    except ElementTree.ParseError:
        return None
    failures = {}
    for case in root.iter("test-case"):
        if case.get("result") != "Failed":
            continue
        name = case.get("fullname", case.get("name", "?"))
        name = name[len(PREFIX):] if name.startswith(PREFIX) else name
        message = case.findtext("failure/message") or ""
        lines = [line.strip() for line in message.splitlines() if line.strip()]
        # An assert without its own message starts at "Expected:", which says nothing without "But was:".
        first = " / ".join(lines[:2]) if lines and lines[0].startswith("Expected") else (lines[0] if lines else "")
        failures[name] = first[:MESSAGE_CHARS]
    return failures


def smoke_failures(path):
    """{scenario: ""}, or None when there is no readable result."""
    if not path or not Path(path).is_file():
        return None
    return {line.strip(): "" for line in Path(path).read_text().splitlines() if line.strip()}


def section(title, current, previous):
    if current is None:
        return [f"**{title}:** no result file (the job failed before the tests ran, or the artifact is missing)."]
    if not current:
        return [f"**{title}:** all passed."]
    new = sorted(name for name in current if previous is None or name not in previous)
    still = sorted(name for name in current if name not in new)
    lines = [f"**{title}:** {len(current)} failed"
             + (f", {len(new)} new since the previous night" if previous is not None else "")]
    for label, names in (("New", new), ("Still failing", still)):
        if not names:
            continue
        lines.append(f"\n{label}:")
        for name in names[:LIST_LIMIT]:
            message = current[name]
            lines.append(f"- `{name}`" + (f" — {message}" if message else ""))
        if len(names) > LIST_LIMIT:
            lines.append(f"- … and {len(names) - LIST_LIMIT} more (see the results artifact)")
    if previous:
        fixed = sorted(name for name in previous if name not in current)
        if fixed:
            lines.append("\nPassing again: " + ", ".join(f"`{name}`" for name in fixed[:LIST_LIMIT]))
    return lines


def report(playmode, previous_playmode, smoke, previous_smoke, with_smoke):
    lines = section("PlayMode", playmode_failures(playmode), playmode_failures(previous_playmode))
    if with_smoke:
        lines += [""] + section("Multiplayer smoke", smoke_failures(smoke), smoke_failures(previous_smoke))
    return "\n".join(lines)


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--playmode")
    parser.add_argument("--previous-playmode")
    parser.add_argument("--smoke")
    parser.add_argument("--previous-smoke")
    parser.add_argument("--no-smoke", action="store_true", help="PlayMode only (the PlayMode job's own summary)")
    args = parser.parse_args(argv)
    print(report(args.playmode, args.previous_playmode, args.smoke, args.previous_smoke, not args.no_smoke))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

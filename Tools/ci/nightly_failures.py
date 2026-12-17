#!/usr/bin/env python3
"""Name what failed in a nightly, and what is new since the previous one, as Markdown.

    python3 -I -B Tools/ci/nightly_failures.py --playmode <results.xml> [--previous-playmode <results.xml>]
                                               [--smoke <smoke-set-failed.txt>] [--previous-smoke <...>]
    python3 -I -B Tools/ci/nightly_failures.py --no-smoke --playmode <pr.xml> --previous-playmode <nightly.xml>
                                               --previous-label "develop's last nightly" --fail-on-new
    python3 -I -B Tools/ci/nightly_failures.py --no-smoke --title EditMode --playmode <editmode-results.xml>

The PlayMode inputs are NUnit XML from Tools/run_playmode_tests.sh; the smoke inputs are the one-scenario-per-line
lists run_smoke_set.sh writes; EditMode results are the same NUnit XML, passed as --playmode with --title EditMode.
A missing or unreadable file means "no result", never "no failures": the job that should have written it failed
earlier, and the report says so. Without a previous night every failure counts as new.

A PR's PlayMode run uses --fail-on-new against develop's last nightly: it exits 1 only for a failure develop didn't
already have (or no result), so one test broken on develop doesn't turn every open PR red.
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


def new_failures(current, previous):
    return sorted(name for name in current if previous is None or name not in previous)


def section(title, current, previous, previous_label="the previous night"):
    if current is None:
        return [f"**{title}:** no result file (the job failed before the tests ran, or the artifact is missing)."]
    if not current:
        return [f"**{title}:** all passed."]
    new = new_failures(current, previous)
    still = sorted(name for name in current if name not in new)
    lines = [f"**{title}:** {len(current)} failed"
             + (f", {len(new)} new since {previous_label}" if previous is not None else "")]
    # Without a previous run there is nothing to be new against, so the list is just the failures.
    still_label = f"Also failing in {previous_label}" if previous_label != "the previous night" else "Still failing"
    for label, names in (("New" if previous is not None else "Failed", new), (still_label, still)):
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


def report(playmode, previous_playmode, smoke, previous_smoke, with_smoke, previous_label="the previous night",
           title="PlayMode"):
    lines = section(title, playmode_failures(playmode), playmode_failures(previous_playmode), previous_label)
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
    parser.add_argument("--title", default="PlayMode", help="the suite's name in the report (EditMode reads the same)")
    parser.add_argument("--previous-label", default="the previous night", help="what --previous-playmode is, in the report")
    parser.add_argument("--fail-on-new", action="store_true",
                        help="exit 1 when PlayMode has no result or a failure --previous-playmode doesn't have")
    args = parser.parse_args(argv)
    print(report(args.playmode, args.previous_playmode, args.smoke, args.previous_smoke, not args.no_smoke,
                 args.previous_label, args.title))
    if args.fail_on_new:
        current = playmode_failures(args.playmode)
        if current is None or new_failures(current, playmode_failures(args.previous_playmode)):
            return 1
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

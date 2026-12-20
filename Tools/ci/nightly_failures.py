#!/usr/bin/env python3
"""Name what failed in a nightly, and what is new since the previous one, as Markdown.

    python3 -I -B Tools/ci/nightly_failures.py --playmode <results.xml> [--previous-playmode <results.xml>]
                                               [--smoke <smoke-set-failed.txt>] [--previous-smoke <...>]
    python3 -I -B Tools/ci/nightly_failures.py --no-smoke --playmode <pr.xml> --previous-playmode <nightly.xml>
                                               --previous-label "develop's last nightly" --fail-on-new
    python3 -I -B Tools/ci/nightly_failures.py --no-smoke --title EditMode --playmode <editmode-results.xml>
                                               [--log <editmode.log>]
    python3 -I -B Tools/ci/nightly_failures.py --count-compile-errors <editmode.log>

The PlayMode inputs are NUnit XML from Tools/run_playmode_tests.sh; the smoke inputs are the one-scenario-per-line
lists run_smoke_set.sh writes; EditMode results are the same NUnit XML, passed as --playmode with --title EditMode.
A missing or unreadable file means "no result", never "no failures": the job that should have written it failed
earlier, and the report says so. With --log, the report then lists the compiler and analyzer errors in that Unity log:
the usual reason there is no result is that the scripts didn't compile, and the job log buries them among 10,000 lines.
Without a previous night every failure counts as new.

A PR's PlayMode run uses --fail-on-new against develop's last nightly: it exits 1 only for a failure develop didn't
already have (or no result), so one test broken on develop doesn't turn every open PR red. The nightly uses
--fail-on-any. Neither counts a test listed in flaky-playmode.txt (--quarantine): its failure is reported apart.
"""
import argparse
import re
import sys
import xml.etree.ElementTree as ElementTree
from pathlib import Path

PREFIX = "SS3D.Tests."
MESSAGE_CHARS = 160
LIST_LIMIT = 40
QUARANTINE = Path(__file__).resolve().parent / "flaky-playmode.txt"
# Unity's "Assets/X.cs(25,32): error SS3D0013: message": compiler (CS) and analyzer (SS3D, RCS, UNT, ...) errors alike.
COMPILE_ERROR = re.compile(r"(?:^|(?<=\s))(?P<where>\S[^:\t]*?\.cs\(\d+,\d+\)): error (?P<code>[A-Z][A-Z0-9]*): (?P<message>.*)")


def quarantine(path):
    """The quarantined `Fixture.Test` names, without comments; empty when the file is missing."""
    if not path or not Path(path).is_file():
        return set()
    names = (line.split("#", 1)[0].strip() for line in Path(path).read_text().splitlines())
    return {name for name in names if name}


def quarantined(name, names):
    """Whether a result name is quarantined: exactly, or as a case of a parameterized test (`Test(False,0.88f)`)."""
    return name in names or name.split("(", 1)[0] in names


def counted(failures, names):
    """The failures that count, or None when there is no result."""
    if failures is None:
        return None
    return {name: message for name, message in failures.items() if not quarantined(name, names)}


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


def compile_errors(path):
    """[(file(line,col), code, message)] in a Unity log, each once and in log order; [] when there is no log.

    Unity prints each error once per assembly it retries, so the same line appears several times."""
    if not path or not Path(path).is_file():
        return []
    seen = {}
    for line in Path(path).read_text(errors="replace").splitlines():
        match = COMPILE_ERROR.search(line)
        if match:
            error = (match["where"], match["code"], match["message"].strip())
            seen.setdefault(error, None)
    return list(seen)


def compile_section(title, errors):
    lines = [f"**{title}:** did not run: the scripts have {len(errors)} compiler error{'s' if len(errors) != 1 else ''}."]
    for where, code, message in errors[:LIST_LIMIT]:
        lines.append(f"- `{where}` {code}: {message[:MESSAGE_CHARS]}")
    if len(errors) > LIST_LIMIT:
        lines.append(f"- … and {len(errors) - LIST_LIMIT} more (see the log in the results artifact)")
    return lines


def new_failures(current, previous):
    return sorted(name for name in current if previous is None or name not in previous)


def section(title, current, previous, previous_label="the previous night", names=frozenset(), log=None):
    if current is None and compile_errors(log):
        return compile_section(title, compile_errors(log))
    if current is None:
        return [f"**{title}:** no result file (the job failed before the tests ran, or the artifact is missing)."]
    flaky = sorted(name for name in current if quarantined(name, names))
    current, previous = counted(current, names), counted(previous, names)
    tail = [f"\nQuarantined, not counted ({Path(QUARANTINE).name}): " + ", ".join(f"`{name}`" for name in flaky)] if flaky else []
    if not current:
        return [f"**{title}:** all passed" + (" but quarantined tests." if flaky else ".")] + tail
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
    return lines + tail


def report(playmode, previous_playmode, smoke, previous_smoke, with_smoke, previous_label="the previous night",
           title="PlayMode", names=frozenset(), log=None):
    lines = section(title, playmode_failures(playmode), playmode_failures(previous_playmode), previous_label, names, log)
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
    parser.add_argument("--fail-on-any", action="store_true", help="exit 1 when PlayMode has no result or any failure")
    parser.add_argument("--log", help="the suite's Unity log: named compiler errors when there is no result")
    parser.add_argument("--count-compile-errors", metavar="LOG",
                        help="print only how many distinct compiler errors LOG has, for a commit status")
    parser.add_argument("--quarantine", default=str(QUARANTINE),
                        help="tests whose failures never count (default: flaky-playmode.txt beside this script)")
    args = parser.parse_args(argv)
    if args.count_compile_errors:
        print(len(compile_errors(args.count_compile_errors)))
        return 0
    names = quarantine(args.quarantine)
    print(report(args.playmode, args.previous_playmode, args.smoke, args.previous_smoke, not args.no_smoke,
                 args.previous_label, args.title, names, args.log))
    current = counted(playmode_failures(args.playmode), names)
    if args.fail_on_any and (current is None or current):
        return 1
    if args.fail_on_new:
        if current is None or new_failures(current, playmode_failures(args.previous_playmode)):
            return 1
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

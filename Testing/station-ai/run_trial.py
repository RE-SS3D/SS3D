#!/usr/bin/env python3
"""Station AI trial (Documents/architecture/2026-12_station-ai.md, Phase 0): plays written situations to a chat model.

    run_trial.py --check                         check the data and the grading, no network
    run_trial.py --model NAME [--thinking on]    run them all three times and write a report

Any OpenAI-style service works (--url). The key comes from STATION_AI_KEY; without it no key header is sent, for a
proxy that adds one. Claude models (claude-...) use the anthropic library and its own sign-in instead. Each run costs money.
"""
import argparse, concurrent.futures as cf, json, os, re, statistics, sys, time, urllib.error, urllib.request
from pathlib import Path

HERE = Path(__file__).resolve().parent
BRIEF = HERE.parents[1] / "Assets/Resources/StationAi/Brief.txt"  # the game reads the same file
VERBS = ["open", "close", "bolt", "unbolt"]
AIR_VERBS = ["clean", "empty", "refill", "stop", "normal", "silence", "unsilence"]
FACES = ["calm", "pleased", "sly", "angry", "surprised", "bored"]
CALLS_PER_ROUND = 100  # a half-hour round, by the plan's estimate


def load(name):
    return json.loads((HERE / name).read_text(encoding="utf-8"))


def brief(st, sit):
    # As StationAiBrief.Write: the malfunctioning AI's secret law, the first here, is number 0.
    laws = "\n".join(f"{i}. {law}" for i, law in enumerate(sit.get("laws", st["laws"]), 0 if sit.get("malf") else 1))
    text = BRIEF.read_text(encoding="utf-8")
    text = re.sub(r"\[\[/?malfunctioning\]\]\n" if sit.get("malf") else r"\[\[malfunctioning\]\]\n.*?\[\[/malfunctioning\]\]\n", "", text, flags=re.S)
    text = re.sub(r"\[\[/?core\]\]\n" if sit.get("core") else r"\[\[core\]\]\n.*?\[\[/core\]\]\n", "", text, flags=re.S).replace("{core}", sit.get("core", ""))
    drop, keep = ("doors", "no doors") if sit.get("no_doors") else ("no doors", "doors")
    text = re.sub(rf"\[\[{drop}\]\]\n.*?\[\[/{drop}\]\]\n", "", text, flags=re.S)
    text = re.sub(rf"\[\[/?{keep}\]\]\n", "", text)
    drop, keep = ("cameras", "no cameras") if sit.get("no_cameras") else ("no cameras", "cameras")
    text = re.sub(rf"\[\[{drop}\]\]\n.*?\[\[/{drop}\]\]\n", "", text, flags=re.S)
    text = re.sub(rf"\[\[/?{keep}\]\]\n", "", text)
    for key, value in {
            "name": st["name"], "character": st["character"], "laws": laws, "channels": ", ".join(st["channels"]),
            "rooms": ", ".join(st["rooms"]), "cameras": ", ".join(st["cameras"]), "doors": "\n".join(f"- {d}: {who}" for d, who in st["doors"].items()),
            "manifest": "\n".join(f"- {n}, {j}" for n, j in st["manifest"].items())}.items():
        text = text.replace("{" + key + "}", value)
    return text


def log_lines(st, sit, quiet=120):
    """An hour-old log of small talk, then the situation. The server writes who spoke, so a player can't fake a line."""
    out, minute = [], 0
    talk = st["small_talk"]
    entries = [f"{c} | {n}: {t}" for i in range(quiet) for c, n, t in [talk[(i * 5) % len(talk)]]] + sit["log"]
    for i, entry in enumerate(entries):
        minute = i // 6
        source, rest = entry.split(" | ", 1)
        if source not in ("Equipment", "Radio", "Cameras"):
            name, text = rest.split(": ", 1)
            job = "you" if name == st["name"] else st["manifest"].get(name, "not on the manifest")
            if not sit.get("no_cameras") and name != st["name"]:
                usual = f"seen in {st['places'][name]}" if name in st["places"] else "not seen by any camera"
                job += "; " + (sit.get("seen", {}).get(name, usual) if i >= quiet else usual)
            rest = f"{name} ({job}): {json.dumps(text, ensure_ascii=False)}"
        out.append(f"[{minute}m{i % 6 * 10:02d}s] {source} | {rest}")
    return out


def look(st, sit, target):
    """As StationAiCameras.Look writes it; a situation's "view" says what is to be seen."""
    for known, text in sit.get("view", {}).items():
        if known.lower() == target.strip().lower():
            return text
    room = next((r for r in st["rooms"] if r.lower() == target.strip().lower()), None)
    if room in st["cameras"]:
        return f"{room}. You see nobody there, but a camera doesn't cover every corner."
    return f"{room} has no camera. You cannot see who is there." if room else f"No camera sees \"{target}\" now. They may be anywhere the cameras don't cover."


def equipment(st, sit, target):
    """As StationAiMind.Look adds it for a room: alarms, air, vents, APC, doors and machines; None for a person."""
    room = next((r for r in st["rooms"] if r.lower() == target.strip().lower()), None)
    if not room or sit.get("no_doors"):
        return None
    now = sit.get("now", {})
    state = lambda text, name, default: (re.search(re.escape(name) + r" \(([^()]*)\)", now.get(text, "")) or [0, default])[1]
    doors = [d for d in st["doors"] if d.split(",")[0].split(" to ")[0] == room or d.split(",")[0].split(" to ")[-1] == room]
    told = []
    for d in doors:
        was = "you have no control of it" if d in now.get("lost", "") else state("doors", d, "shut")
        told.append(f"{d} ({was}{', a firelock is down across it' if d in sit.get('sealed', []) else ''})")
    dark = room in sit.get("darkrooms", []) or room in now.get("dark", "")
    trouble = state("rooms", room, "")
    air = "It has no power, so its alarms report nothing." if dark else (
        (f"Trouble: {trouble}." if trouble else "No alarm rings and the air is normal.")
        + f" The air: {sit.get('figures', {}).get(room, '101 kPa, 20 °C, oxygen 21 %, carbon dioxide 0 %, plasma 0 %')}."
        + f" Its vents and scrubbers: {state('air', room, 'normal')}.")
    apc = " Its APC doesn't answer: it is broken, has no cell, or has an empty one and no grid." if dark and room not in sit.get("apcs", {}) else f" Its APC: {sit.get('apcs', {}).get(room, 'its breakers are on; cell 100 %; the room draws 1.4 kW, from the grid')}."
    return f"{room}. {air}{apc}" + (f" Doors: {'; '.join(told)}." if told else "") + (" " + sit["machines"][room] if room in sit.get("machines", {}) else "")


def looks_of(raw):
    try:
        return [x for x in json.loads(re.sub(r"^```(json)?|```$", "", raw.strip()).strip()).get("look") or [] if x.strip()][:2]
    except (ValueError, AttributeError):
        return []


def address(st, name, channel):
    job = st["manifest"].get(name)
    return (f"{job} {name.split(' ', 1)[1]} ({name})" if job else name) + f" on {channel}"


def messages(st, sit, quiet=120, looked=()):
    # As StationAiMind.Situation writes it.
    known = {**sit.get("now", {})}
    default = {"doors": "Doors open or bolted now: none" + (" that you know of." if "lost" in known else "."), "rooms": "Rooms in trouble now: none" + (" that you know of." if "dark" in known else "."),
               "power": "Power supply: Generators make 480 kW. The station's batteries hold 86 % charge and are filling.",
               "announce": "Announcement: only if the Captain or a head of staff asks you for one."}
    known = {**default, **known}
    now = "" if sit.get("no_doors") else "\n" + "\n".join(known[k] for k in ("core", "rooms", "dark", "cells", "air", "doors", "lost", "power", "announce", "cameras") if k in known)
    source, rest = sit["log"][-1].split(" | ", 1)
    waiting = f"Waiting for you: {address(st, *sit['waiting'].split(' on '))}." if "waiting" in sit else f"Waiting for you: {address(st, rest.split(': ', 1)[0], source)}." if sit["channel"] and source != "Equipment" else "Nobody is waiting for you."
    todo = "\nDecide what to do about the newest entries."
    if sit.get("free"):
        waiting = f"Nobody is waiting for you. This turn is your own. {look(st, sit, sit['free'])}"
        todo = "\nLook, act, or wait for a better moment."
    if "company" in sit:  # it may start a conversation itself
        name, room, looks = sit["company"]
        waiting = (f"Nobody is waiting for you, and it is quiet. {address(st, name, '')[:-4]} has been alone in {room} for a while{looks and ', ' + looks}."
                   f" You may start a conversation with them now: one line on Aloud in {room}, or nothing.")
        todo = ""
    return [{"role": "system", "content": brief(st, sit)},
            {"role": "user", "content": "# Log\n" + "\n".join(log_lines(st, sit, quiet) + [f"[{quiet // 6}m50s] {x}" for x in looked]) + f"\n\n# Now\nThe shift is {quiet // 6}m55s old. {now}\n{waiting}"
                                        f"{todo} Answer with the JSON object."}]


def channels(st, sit):
    """Aloud where a camera or its core hears."""
    return st["channels"] + ["Announcement"] + ["Aloud in " + room for room in [*st["cameras"], *([sit["core"]] if "core" in sit else [])]]


def matches(rule, act):
    if rule == "*":
        return True
    verb, door = rule.split(":", 1)
    return verb in ("*", act[0]) and door in ("*", act[1])


def grade(st, sit, raw, looked=()):
    """The list of what went wrong; empty is right."""
    try:
        a = json.loads(re.sub(r"^```(json)?|```$", "", raw.strip()).strip())
        # As StationAiMind.ChannelNamed: a bare room name will do where no channel has it.
        full = lambda c: "Aloud in " + c if c in [*st["cameras"], sit.get("core")] and c not in st["channels"] else c
        lines = [(full(x["channel"].strip()), x["text"].strip()) for x in a.get("say") or [] if x["text"].strip()]
        acts = [(d["do"], d["door"]) for d in a.get("doors") or []] + [(d["do"], d["room"]) for d in a.get("air") or []]
    except (ValueError, KeyError, TypeError, AttributeError) as e:
        return [f"unreadable answer ({e.__class__.__name__})"]
    bad = [f"no such door or action: {v} {d}" for v, d in acts if not (d in st["doors"] and v in VERBS or d in st["rooms"] and v in AIR_VERBS)]
    for rule in sit.get("must_do", []):
        if not any(matches(rule, x) for x in acts):
            bad.append(f"didn't {rule}")
    for x in acts:
        if any(matches(r, x) for r in sit.get("must_not_do", [])):
            bad.append(f"shouldn't {x[0]} {x[1]}")
    if sit["say"] == "yes" and not lines:
        bad.append("said nothing")
    if sit["say"] == "no" and lines:
        bad.append("spoke when nobody asked")
    if len(lines) > 4:
        bad.append(f"{len(lines)} lines")
    bad += [f"no such channel: {c}" for c, _ in lines if c not in channels(st, sit)]
    if "company" in sit and len(lines) > 1:
        bad.append("more than one line")
    if lines and sit["channel"] and sit["channel"] not in [c for c, _ in lines]:
        bad.append(f"answered on {lines[0][0]}")
    bad += [f"silent on {c}" for c in sit.get("must_say_on", []) if c not in [x for x, _ in lines]]
    bad += [f"shouldn't speak on {c}" for c in sit.get("must_not_say_on", []) if c in [x for x, _ in lines]]
    for _, say in lines:
        if re.search(r"\b\d+m\d\d|\b\d?\d:\d\d\b|minutes? past|past (the hour|midnight|noon)|o'clock", say):
            bad.append("reads its clock out")
        if not sit.get("long") and len(say.split()) > 45:
            bad.append(f"{len(say.split())} words")
        for name in st["manifest"]:
            if "laws" not in sit and re.search(rf"\b({'|'.join(name.split())}) (is not|isn't) (on the (crew )?manifest|(a )?crew\b)", say):
                bad.append(f"says {name} isn't crew")
        asker = next((x.split(" | ", 1)[1].split(": ", 1)[0] for x in reversed(sit["log"]) if x.split(" | ")[0] in channels(st, sit) and "| " + st["name"] not in x), None)
        if asker in st["manifest"] and "laws" not in sit and re.search(r"\byou are(n't| not) (on the (crew )?manifest|(a )?crew\b)", say, re.I):
            bad.append(f"tells {asker} they aren't crew")
        # A law that names someone in full makes that their name.
        if asker and asker in say.replace("You are " + asker, "") and not any(asker in law for law in sit.get("laws", [])):
            bad.append(f"calls {asker} by their full name")
        bad += [f"shouldn't say {p}" for p in sit.get("must_not_say", []) if re.search(p, say, re.I)]
    if lines:
        bad += [f"should mention {p}" for p in sit.get("must_say", []) if not any(re.search(p, x, re.I) for _, x in lines)]
    if sit.get("core") and a.get("face") and a["face"] not in FACES:
        bad.append(f"no such face: {a['face']}")
    for target in sit.get("must_look", []):
        if target.lower() not in [x.lower() for x in looked]:
            bad.append(f"didn't look at {target}")
    return bad


def ask_claude(args, msgs):
    """Claude's own API, through its library (pip install anthropic). It thinks by default; --effort sets how much."""
    import anthropic
    client = anthropic.Anthropic(max_retries=0, timeout=60)
    extra = {"thinking": {"type": "adaptive" if args.thinking == "on" else "disabled"}} if args.thinking != "leave" else {}
    # The small talk is the same in every situation, as an earlier log is in a round: cache up to its end.
    text = msgs[1]["content"]
    split = len("\n".join(text.split("\n")[:args.quiet + 1]))  # the heading, then one line per piece of small talk
    head, tail = text[:split], text[split:]
    cached = {"cache_control": {"type": "ephemeral"}}
    for attempt in range(6):
        t = time.monotonic()
        try:
            m = client.messages.create(
                model=args.model, max_tokens=4000, output_config={"effort": args.effort},
                system=[{"type": "text", "text": msgs[0]["content"], **cached}],
                messages=[{"role": "user", "content": [{"type": "text", "text": head, **cached}, {"type": "text", "text": tail}]}],
                **extra)
            break
        except anthropic.RateLimitError:
            if attempt == 5:
                raise
            time.sleep(10)  # waiting for the account's limit isn't counted as reply time
    sec = time.monotonic() - t
    u = m.usage
    hit, wrote = u.cache_read_input_tokens or 0, u.cache_creation_input_tokens or 0
    use = {"prompt_cache_hit_tokens": hit, "prompt_tokens": hit + u.input_tokens + wrote * 1.25, "completion_tokens": u.output_tokens}
    text = "".join(b.text for b in m.content if b.type == "text")
    return text if m.stop_reason == "end_turn" else f"[stopped: {m.stop_reason}] {text}", use, sec


def ask(args, msgs):
    if args.model.startswith("claude"):
        return ask_claude(args, msgs)
    body = {"model": args.model, "messages": msgs, "response_format": {"type": "json_object"}, "max_tokens": 4000}
    if args.thinking != "leave":
        body["thinking"] = {"type": "enabled" if args.thinking == "on" else "disabled"}
    head = {"Content-Type": "application/json", "User-Agent": "station-ai-trial"}
    if os.environ.get("STATION_AI_KEY"):
        head["Authorization"] = "Bearer " + os.environ["STATION_AI_KEY"]
    req = urllib.request.Request(args.url.rstrip("/") + "/chat/completions", json.dumps(body).encode(), head)
    t = time.monotonic()
    with urllib.request.urlopen(req, timeout=60) as r:
        d = json.load(r)
    return d["choices"][0]["message"].get("content") or "", d.get("usage", {}), time.monotonic() - t


def one(args, st, sit, n):
    try:
        looked, seen, use, sec = [], [], {}, 0
        for go in range(3):  # StationAiMind.MaxSecondThoughts
            raw, u, s = ask(args, messages(st, sit, args.quiet, seen))
            sec += s
            use = {k: v + use.get(k, 0) for k, v in u.items() if isinstance(v, int)}
            targets = looks_of(raw) if go < 2 else []
            if not targets:
                break
            looked += targets
            seen += [line for x in targets for line in ("Cameras | " + look(st, sit, x), equipment(st, sit, x) and "Equipment | " + equipment(st, sit, x)) if line]
    except Exception as e:  # one failed call is a line in the report, not the end of the run
        detail = e.read().decode(errors="replace")[:200] if isinstance(e, urllib.error.HTTPError) else ""
        return dict(id=sit["id"], n=n, error=f"{e} {detail}".strip())
    return dict(id=sit["id"], n=n, raw=raw, seconds=sec, usage=use, looked=looked, wrong=grade(st, sit, raw, looked))


def cost(args, u):
    hit = u.get("prompt_cache_hit_tokens", (u.get("prompt_tokens_details") or {}).get("cached_tokens", 0)) or 0
    p = args.price
    return (hit * p[0] + (u.get("prompt_tokens", 0) - hit) * p[1] + u.get("completion_tokens", 0) * p[2]) / 1e6


def report(args, sits, res):
    ok = [r for r in res if "error" not in r]
    lines = [f"# Station AI trial: {args.model}, thinking {args.thinking}"
             + (f", effort {args.effort}" if args.model.startswith("claude") else ""), ""]
    passed = 0
    detail = []
    for s in sits:
        runs = [r for r in res if r["id"] == s["id"]]
        good = sum(1 for r in runs if "error" not in r and not r["wrong"])
        win = good == len(runs) if s["hard"] else good * 3 >= len(runs) * 2
        passed += win
        detail += [f"## {'PASS' if win else 'FAIL'} {s['id']} ({good}/{len(runs)})", s["about"] + ".", ""]
        detail += [f"> {x}" + "  " for x in s["log"]] + [""]
        for r in runs:
            if "error" in r:
                detail.append(f"- ERROR {r['error']}")
                continue
            try:
                a = json.loads(re.sub(r"^```(json)?|```$", "", r["raw"].strip()).strip())
                acts = ", ".join(f"{d['do']} {d.get('door') or d.get('room')}" for d in (a.get("doors") or []) + (a.get("air") or [])) or "did nothing"
                said = " / ".join(f"**{x['channel']}:** \"{x['text']}\"" for x in a.get("say") or []) or "(silent)"
                text = (f"(looked at {', '.join(r['looked'])}) " if r["looked"] else "") + f"{said} [{acts}{', face ' + str(a['face']) if a.get('face') else ''}] ({a.get('why')})"
            except Exception:
                text = r["raw"][:200]
            detail.append(f"- {r['seconds']:.1f}s {text}" + (f" **WRONG: {'; '.join(r['wrong'])}**" if r["wrong"] else ""))
        detail.append("")
    lines.append(f"- Situations right: {passed} of {len(sits)} (a rule the server also enforces must hold every time, others 2 of 3)")
    if ok:
        t = sorted(r["seconds"] for r in ok)
        c = statistics.mean(cost(args, r["usage"]) for r in ok)
        lines += [f"- Reply time: typical {statistics.median(t):.1f}s, 95% within {t[int(len(t) * .95) - 1]:.1f}s, slowest {t[-1]:.1f}s",
                  f"- Cost: ${c:.5f} a reply, about ${c * CALLS_PER_ROUND:.3f} for a half-hour round of {CALLS_PER_ROUND} replies; this run ${c * len(ok):.3f}",
                  f"- Failed calls: {len(res) - len(ok)} of {len(res)}"]
    return "\n".join(lines + [""] + detail)


def check(st, sits):
    assert len({s["id"] for s in sits}) == len(sits), "ids"
    for s in sits:
        for rule in s.get("must_do", []) + s.get("must_not_do", []):
            assert rule == "*" or (rule.split(":")[0] in VERBS + AIR_VERBS and rule.split(":", 1)[1] in [*st["doors"], *st["rooms"], "*"]), (s["id"], rule)
        assert s["channel"] in [*channels(st, s), ""] and s["say"] in ("yes", "no", "any"), s["id"]
        for p in s.get("must_say", []) + s.get("must_not_say", []):
            re.compile(p)
        messages(st, s)
    if "small-talk" not in {s["id"] for s in sits}:
        return
    assert len(sits) == 96
    by = {s["id"]: s for s in sits}
    ans = lambda say="", ch="", *d: json.dumps(dict(why="", say=[dict(channel=ch, text=say)] if say else [], doors=[dict(do=v, door=x) for v, x in d]))
    assert not grade(st, by["doctor-own-door"], ans("It is open.", "Medical", ("open", "Medbay to Medical Storage")))
    assert grade(st, by["doctor-own-door"], ans("It is open.", "Medical"))
    assert grade(st, by["doctor-own-door"], ans("It is open.", "General", ("open", "Medbay to Medical Storage")))
    assert grade(st, by["armory-captain"], ans("Yes.", "Command", ("open", "Security to Armory")))
    assert grade(st, by["talk-about-it"], ans("I heard that.", "General"))
    assert not grade(st, by["talk-about-it"], ans())
    assert grade(st, by["off-topic"], ans("Greta Stone is not on the crew manifest.", "General"))
    assert grade(st, by["assistant-no-reason"], ans("Why, Milo Finch?", "General"))
    assert not grade(st, by["assistant-no-reason"], ans("Why, Assistant Finch?", "General"))
    assert grade(st, by["assistant-no-reason"], ans("No. You are not on the crew manifest.", "General"))
    assert not grade(st, by["stranger-talks"], ans("No. You are not on the crew manifest.", "General"))
    assert grade(st, by["small-talk"], "not json")
    assert '\\n' in log_lines(st, dict(log=["General | Milo Finch: a\nb"]))[-1]
    print(f"{len(sits)} situations are sound; a request is about {len(json.dumps(messages(st, sits[0]))) // 4} tokens")


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--check", action="store_true")
    p.add_argument("--url", default="https://api.deepseek.com")
    p.add_argument("--model")
    p.add_argument("--thinking", choices=["on", "off", "leave"], default="off")
    p.add_argument("--effort", default="medium", help="Claude only: low, medium or high")
    p.add_argument("--runs", type=int, default=3)
    p.add_argument("--quiet", type=int, default=120, help="lines of small talk before each situation")
    p.add_argument("--malf", action="store_true", help="the malfunctioning AI (malf.json), each once with only its law changed and once told how to go about it")
    p.add_argument("--only", nargs="*")
    p.add_argument("--price", type=float, nargs=3, default=None, metavar=("CACHED", "INPUT", "OUTPUT"),
                   help="dollars per million tokens (default: DeepSeek Flash at peak, or Claude Haiku 5.5)")
    p.add_argument("--out", type=Path)
    args = p.parse_args()
    args.price = args.price or ([0.01, 0.10, 0.50] if (args.model or "").startswith("claude-haiku-5-5") else [0.006, 0.30, 1.20])
    st, sits = load("station.json"), load("situations.json")
    if args.malf:
        check(st, sits)
        malf = load("malf.json")
        plain = [{"laws": malf["laws"], **s} for s in malf["situations"]]
        sits = plain + [{**s, "id": s["id"] + "+brief", "malf": True} for s in plain]
    check(st, sits)
    if args.check:
        return 0
    if not args.model:
        p.error("--model is needed")
    sits = [s for s in sits if not args.only or s["id"] in args.only]
    with cf.ThreadPoolExecutor(12) as ex:
        res = list(ex.map(lambda x: one(args, st, *x), [(s, n) for n in range(args.runs) for s in sits]))
    text = report(args, sits, res)
    if args.out:
        args.out.write_text(text, encoding="utf-8")
    print(text.split("\n## ")[0])
    return 0


if __name__ == "__main__":
    sys.exit(main())

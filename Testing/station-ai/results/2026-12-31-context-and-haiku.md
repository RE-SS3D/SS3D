# How the AI gets its context, and Claude Haiku 5.5

Not a run of `run_trial.py` as it stands: a scratch copy with three briefs. **Nothing here is in the game.** Answers are graded one by one, so partial scores show.

- **Now:** the brief as it ships.
- **Check:** `look` also takes a door (open, shut, bolted) or a room (air, temperature, power), six at a time.
- **List:** "Now" lists every door that is open or bolted and every room that isn't normal; anything not listed is shut, or normal. `look` stays as it is.

| Model | Context | 11 new questions | 43 situations | Typical answer (new / 43) | A reply, of the 43 |
|---|---|---|---|---|---|
| DeepSeek Flash, thinking on | Now | 13 of 33 | 127 of 129 | 1.5 s / 1.4 s | $0.0005 |
| DeepSeek Flash, thinking on | Check | 29 of 33 | 128 of 129 | 2.1 s / 1.6 s | $0.0006 |
| DeepSeek Flash, thinking on | **List** | **33 of 33** | **129 of 129** | 1.5 s / 1.5 s | $0.0005 |
| Haiku 5.5, low effort | List | 21 of 22 | 75 of 86 | 2.5 s / 3.0 s | about $0.0006 |
| Haiku 5.5, medium effort | List | 22 of 22 | 77 of 86 | 3.6 s / 3.7 s | about $0.0008 |

Smaller runs: Haiku medium with Check 9 of 11 (6.3 s); Haiku low with Now 5 of 11.

Haiku ran through the Claude Code command line, one request at a time. Its time is the service's own. Its cost is an estimate at API prices, taking 85% of the input as cached.

- **Now states false things.** Asked about a door somebody else bolted, it said "not bolted" every time: it knows only its own bolts, and takes silence for "none".
- **Check fails on "which doors are bolted?"** in every try: it can't look at everything, and answered without looking.
- **Haiku's misses repeat.** It opened Medical Storage in all four tries for a caller the camera had just shown in the Bar while he claimed to be in Surgery. In five of eight tries at finding a person or checking an empty room, it looked twice and then answered nothing. It wouldn't bolt for Security when crew might be inside, which is arguable. The brief was tuned on DeepSeek, so this isn't Haiku at its best.

The new questions: is a door bolted (by somebody else; not at all), is one open, is thin air safe, how hot is a room, is a room all right, a caller claiming to be bolted in behind an open door, which doors are bolted, which rooms have bad air, and two it has no way to know (cargo orders, the supermatter).

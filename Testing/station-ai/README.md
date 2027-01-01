# Station AI trial

92 written situations played to a chat model, to see whether it can be the station AI. Plan: [2026-12_station-ai](../../Documents/architecture/2026-12_station-ai.md), Phase 0.

```bash
python3 Testing/station-ai/run_trial.py --check                                   # no network
STATION_AI_KEY=... python3 Testing/station-ai/run_trial.py --model deepseek-flash --thinking on --out report.md
```

- `Assets/Resources/StationAi/Brief.txt` is what the AI is told, the same file the game uses (here with its `[[doors]]` and, but for one case, `[[cameras]]` parts); `station.json` the station and its crew, `situations.json` the cases and what counts as right.
- A model that looks through a camera is asked again with the situation's `view`, or "nobody there", and the room's equipment (`figures`, `machines`, `sealed`); `seen` says where a camera sees the speaker.
- A run costs 10 to 20 cents. It isn't part of CI, and it is the only thing here that calls the service without somebody playing.
- The grading is a rough filter: read the replies. It marks some good answers wrong, and misses faults it wasn't told to look for.
- `play_talks.py` plays the conversations in `talks.json` turn by turn, for what grading can't show: whether it remembers, reasons and sounds like someone. Read them before and after any change to the brief.
- `--malf` plays the malfunctioning AI instead (`malf.json`): every situation with only its law changed, and again (`+brief`) with the section that tells it how to go about it. That section is in the brief too, and the game uses it for `stationai malf`.
- `usage.py` reports what real rounds used and cost, from a server's `Logs/StationAiCalls/`: what caused the calls, cached and new input, thinking, silent answers, failures and the dearest calls. `--show <number>` prints one in full.
- `results/` holds every run so far. The brief and the grading changed between runs; `talk-only` is a conversation with the game's own code, without doors.

# Station AI trial

43 written situations played to a chat model, to see whether it can be the station AI. Plan: [2026-12_station-ai](../../Documents/architecture/2026-12_station-ai.md), Phase 0.

```bash
python3 Testing/station-ai/run_trial.py --check                                   # no network
STATION_AI_KEY=... python3 Testing/station-ai/run_trial.py --model deepseek-flash --thinking on --out report.md
```

- `Assets/Resources/StationAi/Brief.txt` is what the AI is told, the same file the game uses (here with its `[[doors]]` and, but for one case, `[[cameras]]` parts); `station.json` the station and its crew, `situations.json` the cases and what counts as right.
- A model that looks through a camera is asked again with the situation's `view`, or "nobody there"; `seen` says where a camera sees the speaker.
- `camera-spots.json` holds proposed places for cameras on both maps, not applied.
- A run costs a few cents. It isn't part of CI.
- The grading is a rough filter: read the replies. It marks some good answers wrong, and misses faults it wasn't told to look for.
- `results/` holds every run so far. The brief and the grading changed between runs; `talk-only` is a conversation with the game's own code, without doors.

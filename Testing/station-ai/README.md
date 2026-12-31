# Station AI trial

30 written situations played to a chat model, to see whether it can be the station AI. Plan: [2026-12_station-ai](../../Documents/architecture/2026-12_station-ai.md), Phase 0.

```bash
python3 Testing/station-ai/run_trial.py --check                                   # no network
STATION_AI_KEY=... python3 Testing/station-ai/run_trial.py --model deepseek-flash --thinking on --out report.md
```

- `Assets/Resources/StationAi/Brief.txt` is what the AI is told, the same file the game uses (here with its `[[doors]]` parts); `station.json` the station and its crew, `situations.json` the cases and what counts as right.
- A run costs a few cents. It isn't part of CI.
- The grading is a rough filter: read the replies. It marks some good answers wrong, and misses faults it wasn't told to look for.
- `results/` holds the first trial's reports. The brief and the grading changed a little between run 1 and run 2.

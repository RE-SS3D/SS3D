> Code paths: Assets/Scripts/SS3D/Systems/StationAi/, Assets/Resources/StationAi/, Testing/station-ai/
> Entry points: StationAiSubSystem, StationAiMind, IStationAiModel (ChatApiModel), StationAiCommand
> Status: partial
> Verified: 8bdeb05a3 — 2026-12-31

# Station AI

## Overview

A language model plays the station AI for a round ([ai-cyborgs](../../design/ai-cyborgs.md), effort [station-ai](../2026-12_station-ai.md)). Today it **talks**: it hears the radio and announcements and answers on the radio. It has no doors, alarms, lookups, core or voice yet, and its brief tells it so.

**A turn, all on the server:**
1. `CommsSubSystem.BroadcastCommsMessage` raises `CommsLineSent` for every radio line and announcement. `StationAiSubSystem` passes on General, Command and the departments' channels, and announcements. OOC, LOOC, dead chat, admin help, Syndicate and CentCom never reach it.
2. `StationAiMind.Hear` writes the line to `StationAiLog`. `StationAiAttention` decides whether it wakes the AI: "AI" or its name, or the same person on the same channel within 20 s of its reply. It waits 1 s for others, then one call runs at a time.
3. The request is the brief (`Resources/StationAi/Brief.txt`, stable, so the service's cache covers it), the log, and what is happening now. Past 24,000 characters the log's oldest half is summarised by a second call.
4. The JSON answer is checked line by line (`StationAiMind.RefusalOf`): a channel it hears, where it was asked or one warning beside the answer, not too long, no blocked word. A refusal goes into the log, so the AI knows.

**Failure:** no answer in 10 s drops the reply; three failures in a row announce it offline and it retries every minute; the spending cap ends it for the round. Costs come from the tokens each reply reports (`StationAiPrices`).

**Turning it on:** Server Settings → Station AI (off by default, kept across restarts; model and cap beside it), and a key in `Config/station-ai.txt` on the server:

```
key=…
# optional: address=https://…  service=Name shown to players  price-cached=0.006  price-input=0.30  price-output=1.20
```

`SS3D_STATION_AI_KEY`, `_ADDRESS` and `_SERVICE` win over the file. It is read again whenever the round returns to the lobby. The lobby's sidebar tells players that a model plays the AI and which service gets their chat (`ServerSettingsService.ChatService`), so an AI only joins when a round starts.

**Record:** `Logs/StationAi.txt` on the server holds the brief, everything heard and said, refusals, reasons, times and costs. **Console:** `stationai status | off | mute | unmute | laws | addlaw | removelaw | resetlaws`.

## Start here

- `StationAiSubSystem.cs` — the game's side: round start and end, channels, manifest, notice. The only file here that knows Unity, FishNet and other systems, besides `ChatApiModel` and `StationAiConfig`.
- `StationAiMind.cs` — every rule about when it asks, speaks, fails and stops. Plain C#, driven by `Tick(seconds)`.
- `ChatApiModel.cs` — the OpenAI-style request.
- `Tests/EditMode/StationAi/` — a scripted model and a recorded body.

## Extension points

- **Another service or model:** set the address and the model name. A different API: a new `IStationAiModel`.
- **Something new it should know:** call `StationAiMind`'s notes from the subsystem, as `HearAnnouncement` does. Senses as one file each come with Phase 2.
- **What it is told:** edit `Brief.txt`, then run the trial in `Testing/station-ai/`, which reads the same file. `[[doors]]` parts are for an AI that works doors, `[[no doors]]` for today's.
- **Blocked words:** `Resources/StationAi/BlockedWords.txt`; a server owner's own go in `Config/station-ai-blocked-words.txt`.

## Pitfalls

- **Nothing outside this folder but the bootstrap and the console may refer to `StationAi`** (`SystemsFolderCycleTests` is at its cap). Give another system a neutral event or setter instead, like `CommsLineSent` and `ServerSetChatService`.
- **Account names must not reach the model.** A nameless character's display name is its account name, so every name goes through `StationAiText.PublicName`: character names have two words, and anything with one becomes "Someone unnamed".
- **It says what it can't know** when the brief leaves room: told that its equipment reports to it, it answered "no report of fire" without having alarms. Whatever isn't connected has to be named in the brief.
- **Its own lines come back** as `CommsLineSent`; `_isSpeaking` skips them. A new way for it to speak has to go through `Speak`.

## Depends on / Used by

- Depends on [chat-audio-screens](chat-audio-screens.md) (the radio), [rounds-lobby](rounds-lobby.md) (settings, round state), [gamemodes-roles-traits](gamemodes-roles-traits.md) (the crew manifest).
- Used by nothing yet but the [console](ingame-console.md).

## Related docs

- Effort: [2026-12_station-ai](../2026-12_station-ai.md). Trial: `Testing/station-ai/README.md`.

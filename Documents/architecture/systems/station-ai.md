> Code paths: Assets/Scripts/SS3D/Systems/StationAi/, Assets/Resources/StationAi/, Testing/station-ai/
> Entry points: StationAiSubSystem, StationAiMind, IStationAiModel (ChatApiModel), StationAiCommand
> Status: partial
> Verified: 731e5db1a — 2027-01-02

# Station AI

## Overview

A language model plays the station AI for a round ([ai-cyborgs](../../design/ai-cyborgs.md), effort [station-ai](../2026-12_station-ai.md)). It hears the radio, announcements and what is said to it in front of a camera, answers where it was asked, works the station's doors, hears its air, fire and power alarms, and sees through security cameras. It lives in a core that the crew can cut off. Played against the real service by a scripted player and by the owner alone, not yet in a round with several people: [what to try](../2026-12_station-ai.md#handover-the-first-run-in-unity).

**A turn, all on the server:**
1. `CommsSubSystem.BroadcastCommsMessage` raises `CommsLineSent` for every radio line and announcement. `StationAiSubSystem` passes on General, Command and the departments' channels, and announcements. OOC, LOOC, dead chat, admin help, Syndicate and CentCom never reach it.
2. `StationAiMind.Hear` writes the line to `StationAiLog`. `StationAiAttention` decides whether it wakes the AI: "AI" or its name, or the same person on the same channel within 20 s of its reply. It waits 1 s for others (0.3 s in a room), then one call runs at a time.
3. The request is the brief (`Resources/StationAi/Brief.txt`, stable, so the service's cache covers it), the log, and what is happening now. Past 24,000 characters the log's oldest half is summarised by a second call.
4. The JSON answer is checked line by line (`StationAiMind.RefusalOf`): a channel it hears, where it was asked or one warning beside the answer, not too long, no blocked word. A refusal goes into the log, so the AI knows.
5. Doors come before words (`WorkDoors`): each order runs through `StationAiDoors.Do`, which checks the door as it is at that moment. If one fails, nothing is said; the model is asked again (twice at most) with the outcome in the log.

**What it knows of the station:** `StationAiSurvey` reads the map once as the round starts: rooms, doors named by the rooms they join (`StationAiDoorNames`), whose jobs open them. A door or room added later, and the evacuation shuttle, are unknown to it. **The room mark** (`AreaRecord.AiAccess`, map editor → Rooms → Station AI) makes a room normal, off limits (known, its doors can't be worked) or hidden (left out with its doors and alarms). A door takes the stricter mark of its two rooms. **A new enemy base on a map must be marked hidden.**

**Who it may hear:** `StationAiConsent` (server) holds each account's answer; no answer is a no, and another service clears them all. `StationAiConsentLink` sends it from the player's settings (`PlayerSettings.AnswerTo`) when they join and when it changes; the lobby asks (`LobbyAiNotice`), and the settings' Audio tab has the same switch. `HandleCommsLineSent` and `HandleLocalLineSent` drop the rest before `StationAiMind` sees it, so anything new that carries a player's words must check it too. An answer names its service, and the server ignores one for another service. A no calls `StationAiMind.Forget`: log entries are kept with their account for this, and a summary that covers one goes whole. Everything the AI wrote since their first line goes too (`isOwn`), since it may repeat them, so **a new log note that holds the model's own words must be marked `isOwn`**. An answer being written is dropped, and asked for again without them if anyone else waits. Hand labels are a player's words: the cameras give an item's `PlainName`. In the manifest they are marked "(no voice link)", and `CanTalk` is false.

**Talking in a room:** `CommsSubSystem` raises `LocalLineSent` for local speech; `StationAiEyes.RoomHearing` gives the room if a working camera sees the speaker and it isn't a whisper; `StationAiMind.HearAloud` keeps only what is meant for it. An answer to "Aloud in <room>" goes through `IStationAiBody.SayAloud` to the cameras nearest the people it answers (`Mouths`) and on as `DeviceSpeechChannel.Send`, 15 m around each. The client's `DeviceSpeech` shows the chip at the camera and queues the voice ([chat-audio-screens](chat-audio-screens.md)). Radio lines have no voice.

**"Now", and a look:** the model gets two levels. Every sense's `Standing` lines go into every question, so they hold **only what isn't normal**, in words, and `StationAiText.Some` cuts a long list to ten ("and 14 more"). Everything else waits in `IStationSense.About(room)`: when the model puts a room in `look`, `StationAiMind.Look` logs what the cameras see and then every sense's `About`, and asks again. **A new machine goes into `About`**; give it a `Standing` line only for what is wrong. A calm Firststation is three lines. The brief says that anything unlisted is shut or normal, so **what can't be read must be listed as unknown**: a door with its AI wire cut or without power, a room without power or without a measuring air alarm.

**Air:** `StationAiAir` turns five orders (clean, empty, refill, stop, normal) into air alarm modes, and "silence"/"unsilence" into the alarm's own warnings switch (only the malfunctioning brief mentions those; the panel shows it, so the crew can find and undo it), for all alarms of a room. "Normal" is the mode as the round began. A refill of its own ends at 95 kPa, since the alarm's Refill aims for three atmospheres. What it changed is put back when it leaves, unless someone else changed it since, and also when the alarm has lost its power meanwhile: only its orders need power. That nobody is suffocated rests on the brief, not on the server.

**Doors:** power, bolts, welds and a cut AI control wire stop it. A firelock doesn't: `Firelock.ServerLiftAround` raises it for 6 s as the door opens. It is in the door's access log under its name. It keeps track of the bolts it dropped and lifts them when it goes offline, runs out of budget, is switched off, is muted or the round ends.

**Conversations it starts:** `StationAiCompany` chooses someone awake who has been alone in a camera's view for 20 s: from 4 minutes into the round, once in 5 minutes, the same person once in 15, after a minute in which nobody needed the AI, and never during a danger. The mind then asks the model for one line to them, or none; doors, looks and other channels in that answer are ignored. A question or an alarm drops it, and so does someone else walking in.

**Announcements:** `StationAiAnnouncements` decides when the model's line on "Announcement" goes out: three rooms burning or without air (not counting those that were so as the round began), a supermatter in emergency, or a caller whose job starts with Command access. One in 3 minutes for each reason. A line longer than a radio message goes out as several announcements. It goes through `CommsSubSystem.SendAnnouncement` with the AI as the sender.

**Alarms:** `StationAiAlarms` compares every room's air alarms, fire alarms and power twice a second. A fire alarm is news the moment it rings, since it latches until reset. Any other change must last 3 s, and a room is news once in 20 s. A worse reading wakes the AI at once, without the second it gives people to join in, at most 6 times a minute; a cleared one waits in the log. A dark room reports nothing.

**Holopads:** `StationAiEyes.Mouths` prefers a working `HoloPad` in the person's room within 6 m to a camera. The server sends only the line, with where it comes from and where the person stands (`DeviceSpeechSource`); each client's `DeviceSpeech` finds the `IDeviceMouth` at that point and tells it when the line begins and ends. So the figure, like the voice, is client-side and adds no network state.

**APCs:** `StationAiApcs` names the rooms that run on their cell, those that go dark first leading, and gives a look the breakers, cell and load. `StationAiAlarms` puts its `Fault` beside a dark room, in "Now" and in the news. A dead panel "doesn't answer". The survey reads an APC through `IApcPanel`, because `ApcController` is in the UI assembly.

**The core:** `AiCore` (`Furniture/`, built by `AiCoreSetup.Run()`) runs on its room's APC, and without that for 180 s on a battery that refills as slowly. `StationAiCore` is the plain-C# sense: power lost, battery low, casing being broken. With the battery empty or the casing smashed the mind `IsDark`: calls dropped, nothing heard or said, no announcement, and its bolts, air orders and silenced alarms let go. Power brings it back; a smashed core stays dead for the round. In its room it hears and answers without a camera, and that room is off limits to its doors and air. Its voice slows and deepens as the battery drains (`DeviceSpeechMessage.Tempo`). The model picks the face on the screens (`"face"`, the brief's `[[core]]` part). A map without a core has an AI as before, which nobody can cut off; the core is found as the round starts, so one placed later doesn't count.

**Power supply:** `StationAiPower` puts what the main grid generates and its SMES charge in "Now", with the time left while it drains (`ElectricitySubSystem.TryReadMainGrid`, the circuit with the most rooms). Below 10 % it is news that wakes the AI.

**Cameras:** `SecurityCamera` (`Furniture/Security/`) is the machine. `StationAiEyes` works out who a working one sees: within 7 tiles, with a clear line at eye height, named as examine names them, and which door they stand by (within 2 tiles). `StationAiCameras` turns that into words: where the speaker is seen, on their own log line; what a `look` finds; and a camera lost or back, which wakes nothing. An answer with `look` in it is not said or done: the sight goes into the log and the model is asked again.

**Failure:** no answer in 10 s drops the reply; three failures in a row announce it offline and it retries every minute; the spending cap ends it for the round. Costs come from the tokens each reply reports (`StationAiPrices`).

**Turning it on:** Server Settings → Station AI (off by default, kept across restarts), and a key in `Config/station-ai.txt` on the server:

```
key=…
# optional: address=https://…  model=deepseek-flash  service=Name shown to players  price-cached=0.006  price-input=0.30  price-output=1.20  cap-cents=50  cap-cents-day=200
```

**Automated rounds never call the service:** they run on the developer's own settings and key, and did spend money until 2027-01-01. `AutomatedRun.IsActive` (`SS3D.Application`) is true while a test script plays (smoke, load and performance runs, multiplayer clones) or `SS3D_AUTOMATED_RUN` is set, which the PlayMode assembly (`MarkAutomatedRun`) and the editor pilots (`AutomatedPlay.Mark`) do; a new way to start an unattended round has to do the same. `StationAiConfig.Load` then refuses, and announcements make no sound: no chime, recording or spoken voice. `SS3D_STATION_AI=on` allows the service on purpose, and "off" forbids it in any run; `record.py` sets "off", since a film wants the sound but not the bill.

`SS3D_STATION_AI_KEY`, `_ADDRESS`, `_MODEL` and `_SERVICE` win over the file. Without `service`, the lobby's pop-up names DeepSeek for the usual address, and the host for another one. **The spending caps are only in the file**, never in the lobby: whoever owns the key pays, and an admin mustn't be able to raise them. `cap-cents` is US cents a round (50 when it isn't there), `cap-cents-day` a day in UTC over every round (200), so that starting round after round doesn't add up. `StationAiDaySpending` saves the day's total after every call (`ServerMeta/station-ai-spending`); once it is reached no AI joins a round until the next day. Each install counts for itself: two servers, or a build and the Editor, on one key can each spend it. The model isn't a lobby setting either: another one goes with another address and other prices, and only DeepSeek Flash passed the trial. It is read again whenever the round returns to the lobby and when the setting is switched on, so a key added while it is on needs the setting off and on again. `LobbyAiNotice` covers the lobby until a player agrees that a model plays the AI and which service gets their chat (`ServerSettingsService.ChatService`), so an AI only joins when a round starts. A round that starts meanwhile leaves it up, as the Escape menu. Each player's `PlayerSettings.AiServices` remembers the services they agreed to, so another server with the same one doesn't ask; `LobbyUiSubSystem.RefreshAiNotice` holds the rule. Agreeing also starts the voice's download, which the notice mentions when there is one to do; the lobby's sidebar follows it, and says so when it fails (`LobbyVoiceDownload`). A player who starts straight into a round (Quickplay) sees it when they open the Escape menu.

**Record:** `Logs/StationAi.txt` on the server holds the brief, everything heard and said, refusals, lines left unanswered, reasons, times and costs, and each round's totals. **Every call to the model** is a line of JSON in `Logs/StationAiCalls/<time>-R<round>.jsonl` (`StationAiCallRecord`, newest 20 rounds): its cause, result, prompt sizes, tokens (cached, new, output, thinking), time, cost, and the whole question and answer, so it can be replayed against another model or brief. `StationAiMeter` adds them up. `python3 Testing/station-ai/usage.py <folder>` reports what caused the calls and what the money went to. **A new reason to call the model needs its own `StationAiCause`.** **Console:** `stationai status | usage | off | mute | unmute | laws | addlaw | removelaw | resetlaws | malf`.

**Hands and events reach it through its core.** `AiCore.Resident` (`IAiCoreResident`, in `Furniture/`) is null until `StartMind` puts a `StationAiResident` there, which passes on to the mind. `AiCoreResetInteraction` (15 s, no tool needed, so whatever is in hand doesn't matter) calls `NoticeReset` and `ResetLaws`. The director's AI events call `GiveOddLaw` (a line of `Resources/StationAi/OddLaws.txt`, put second), `Malfunction` and `CutOff`. Cut off, the mind is `Unreachable` as after three failures, but asks nothing until the time is up. A map without a core has no AI events.

**A malfunctioning AI** (the `ai-malfunction` event, or an admin's `stationai malf [name]`; `StationAiMalfunction`) gets a first law, which its brief numbers 0, to kill someone on the manifest who is alive and connected (`StationAiCrewMember.IsAround`) and the brief's `[[malfunctioning]]` part, which lifts the habits that stand in its way. It lasts as long as that law: a reset at the core, `resetlaws` or `removelaw 1` cures it. Every 30 s while a camera sees the target, else every 90 s, it gets a turn of its own (`StationAiCause.OwnTurn`): 25 s to think, free to speak unasked, and its reason stays in its log as "Your plan". Anyone who speaks to it takes the turn over, and a turn that fails doesn't count as the service failing.

## Start here

- `StationAiSubSystem.cs` — the game's side: round start and end, channels, manifest, notice. Only this, the survey, the airlock, `ChatApiModel` and `StationAiConfig` know Unity and other systems.
- `StationAiMind.cs` — every rule about when it asks, speaks, fails and stops. Plain C#, driven by `Tick(seconds)`.
- `StationAiSurvey.cs`, `StationAiAirlock.cs` — the map and the airlocks, for the plain classes that use them.
- `StationAiDoors.cs`, `StationAiAlarms.cs`, `StationAiAnnouncements.cs`, `StationAiCompany.cs` — what it can do and what it senses, plain C#.
- `StationAiConsent.cs`, `StationAiConsentLink.cs` — whose words may be sent, and how the answer gets to the server.
- `StationAiEyes.cs` — what the cameras see, from the game; `StationAiCameras.cs` — the same in words, plain C#.
- `ChatApiModel.cs` — the OpenAI-style request.
- `Tests/EditMode/StationAi/` — a scripted model, fake doors and a recorded body; `StationAiDoorScenarios` and `StationAiCameraScenarios` (PlayMode) — a real airlock, a real camera and a real core; `StationAiConsentScenarios` (PlayMode) — a chat line to a stand-in service on this computer; `SecurityCameraPrefabTests`, `AiCorePrefabTests` — the prefabs' links.

## Extension points

- **Another service or model:** set the address, the model and its prices in `station-ai.txt`, and run the trial on it (`Testing/station-ai/`). A different API: a new `IStationAiModel`.
- **Something new it should know:** a new `IStationSense` in its own file, added in `StationAiSubSystem.StartMind`: news as it happens, and a line on how things stand.
- **What it is told:** edit `Brief.txt`, then run the trial in `Testing/station-ai/`, which reads the same file. `[[no doors]]` and `[[no cameras]]` parts are for a map without them, `[[core]]` for one with a core.
- **Odd laws of an ion storm:** `Resources/StationAi/OddLaws.txt`, one a line, `{crew}` and `{room}` filled in. Never redefine who is crew.
- **Blocked words:** `Resources/StationAi/BlockedWords.txt`; a server owner's own go in `Config/station-ai-blocked-words.txt`.

## Pitfalls

- **Nothing outside this folder but the bootstrap and the console may refer to `StationAi`** (`SystemsFolderCycleTests` is at its cap). Give another system a neutral event or setter instead, like `CommsLineSent`, `ServerSetChatService` and `IAiCoreResident`.
- **Account names must not reach the model.** A nameless character's display name is its account name, so every name goes through `StationAiText.PublicName`: character names have two words, and anything with one becomes "Someone unnamed".
- **The brief decides whether it feels like someone.** Rules such as "a few words are enough" made it answer like a form. Read `play_talks.py`'s conversations before and after a change; the graded trial doesn't notice.
- **An air alarm with its warning switched off raises no alarm but still measures.** The room list judges the reading itself (`AirHazard.Evaluate`), so the two can differ.
- **Alarms must stay in step with the brief.** It is told that no alarm means none is ringing, so a sense that stops reporting has to say so, as a dark room does.
- **It says what it can't know** when the brief leaves room: told that its equipment reports to it, it answered "no report of fire" without having alarms. Whatever isn't connected has to be named in the brief.
- **Unseen is not absent.** Every sight has to say what the cameras can't show, or the model reports an empty room.
- **Its own lines come back** as `CommsLineSent`; `_isSpeaking` skips them. A new way for it to speak has to go through `Speak`.

## Depends on / Used by

- Depends on [chat-audio-screens](chat-audio-screens.md) (the radio), [rounds-lobby](rounds-lobby.md) (settings, round state), [gamemodes-roles-traits](gamemodes-roles-traits.md) (the crew manifest, jobs' access), [area](area.md) (rooms, marks, power), `AirLockOpener` and `MachineWiring` (doors), `AirAlarmController` and `FireAlarmController`, [examine](examine.md) (names and looks), [fov](fov.md) (`VisionLineOfSight`).
- Used by nothing but the [console](ingame-console.md); the [event director](director.md) reaches it through `AiCore`.

## Related docs

- Effort: [2026-12_station-ai](../2026-12_station-ai.md). Trial: `Testing/station-ai/README.md`.

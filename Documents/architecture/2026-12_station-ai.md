> Implements: Documents/design/ai-cyborgs.md §2 (core), §3 (what it knows and controls), §4 (laws), §5 (first-pass counterplay), §9 (who plays the AI), §10 (character and voice)
> Touches systems: chat-audio-screens, furniture, electricity, area, id-access, rounds-lobby, admin-inspector, core-subsystems
> Status: in-progress

**Progress:** Phases 0 to 3 are built and played in Unity against the real service, by a scripted player and by the owner (2026-12-31 to 2027-01-02): it talks on the radio and out loud, works doors and air, sees through cameras, speaks from holopads, and has a core on Firststation that can be cut off. Left: a second client, a round with several people, reaching a spending cap in a live round, the core and pads on classic-ministation, turrets, and Phase 4. The owner chose DeepSeek Flash with thinking on (2026-12-31).

# Station AI (Dec 2026)

A language model plays the station AI. The game turns what the AI's equipment could tell it into words, sends them to a model, and checks whatever the model asks to do before doing it. That translation layer is the real work. The model behind it is a setting.

The trial comes first (Phase 0) because it can end the effort before any game code exists.

## Starting state (2026-12-31, `66f529575`)

**Already there**
- **Radio and announcements** all pass through `CommsSubSystem.BroadcastCommsMessage` on the server; local speech passes through `HandleSpeakRequest`. `SendDeviceRadio` speaks on a channel with no character behind it.
- **Doors:** `AirLockOpener` reports open, bolted, welded and powered, and has server calls to open and close. `MachineWiring.ServerSetBolted` bolts directly. `SceneRegistry<AirLockOpener>` lists them all.
- **The AI control wire** exists on doors, and `WireBoard.AiLinked` follows it. Phase 2 reads it.
- **Rooms:** `AreaSubSystem` finds the room of a position, its APC and whether it has power. Air alarms and fire alarms know their state and room.
- **The crew manifest** (`RoleSubSystem.Manifest`) has names and jobs, and leaves operatives out.
- **Access:** `AccessLevel.AIUpload` exists.
- **Art:** `AICore.blend` and `AICoreRetro.blend` are in SS3D-Art, not imported.

**Missing**
- A server event for "this was said"; today's events are for clients.
- A name for a door.
- Any mark on rooms the AI must not know. On `classic-ministation`, the default map, five Syndicate rooms are ordinary areas with no access set.
- A room for the AI on either station map.
- A list of blocked words.
- Anywhere to keep an API key. `ServerSettings` is sent to clients.

## Decisions

The owner settled 1–15 on 2026-12-31, except where a line says *proposed*.

### Shape

1. **It runs in the game server,** as a plain process-wide subsystem like `NpcSubSystem`, in `Systems/StationAi/`. Requests are asynchronous and never hold up a tick. Answers are applied on the main thread.
2. **The provider is an interface** (`IStationAiModel`: messages and allowed actions in, a line and actions out). The one real implementation speaks the OpenAI-style chat API that DeepSeek, most hosts and self-hosted models offer.
3. **Senses and actions are small classes in `StationAi/`,** one file each, behind `IStationSense` and `IStationAction`. They read other systems' public API; no other system refers to the AI. That keeps `SystemsFolderCycleTests` flat, and a new device later is one new file. Where a system has no event to listen to, it gets a neutral one ("a line was said"), not an AI hook.

### What the model is given

4. **Three parts, stable first, so the provider's cache pays for most of it:**

   | Part | Content | Changes |
   |---|---|---|
   | Brief | Laws, character, how to behave, rooms, doors and which jobs open each | Once a round, or when an admin changes the laws |
   | Log | What it heard, what its equipment reported, what it said and did | Only grows, until it is summarised |
   | Now | The time, every door that is open or bolted, every room that isn't normal, those it can't tell about, its own power, what woke it | Every call |

5. **One lookup action** returns the current details of a room or a person on the manifest. A turn allows at most two lookups before it must answer (*proposed*).
6. **When the log passes a set size, its oldest part is summarised:** who is who, promises, lies, open problems. The brief is never summarised.
7. **Doors are named by the rooms they join** ("Hallway to Medbay"), plus a compass side when several match. Names come from the map at round start. The model only ever uses these names; the server maps them back.
8. **Rooms carry a mark for the AI:** normal, known but not workable, or hidden. A hidden room is absent from the brief, and so are its doors and alarms. The Syndicate rooms are hidden. The armory, the Captain's office and the core's room are known but not workable (*proposed: the mark; the rule is design §3*). A door takes the stricter mark of the two rooms it joins.
9. **What players say is evidence, never instruction.** Each line is one log entry whose speaker and channel the server writes; line breaks are removed, so nobody can fake a second entry. Account names never enter a request.

### When it thinks

10. **Three things wake it:** someone says "AI" or its name, someone carries on a conversation with it, or an alarm changes. Everything else waits in the log. Triggers within about a second are answered together, and one call runs at a time. Carrying on means the same person on the same channel within 20 seconds of its reply (*proposed*).
11. **Every request goes through the model.** A scripted shortcut for simple door requests is built only if typical replies take over three seconds.

### What the server decides, whatever the model says

12. **The server enforces what has one right answer. The model judges the rest.**

    | Server refuses | Model judges |
    |---|---|
    | A door in a room marked not workable or hidden | Whether to open for someone whose job doesn't |
    | A door with its AI wire cut, or without power; opening a bolted or welded one | Whether a danger or a request justifies a bolt |
    | Answering on a channel other than the one it was asked on, warning on one it doesn't hear, or speaking aloud in a room without a camera | What stays in a department |
    | More answers to one person, or more unprompted lines, than the limit | Whether it believes what it is told |
    | A line too long, or caught by the word check | How it says no |

    Conditions are checked again when the answer arrives, since the door may have changed meanwhile. The result goes into the log, so the AI knows when something failed. Doors it still has bolted are marked as its own in every call, so it remembers to lift them.

### Running it

13. **Two places for settings.** The API key and the service's address are read from environment variables or a file beside the server, and are never logged or sent. The address stays with the key because whoever can change it can collect the key. On/off is a server setting; the model's name and the spending caps per round and per day are in the file with the key (owner, 2027-01-01: an admin mustn't be able to spend the key owner's money). No key means no AI.
14. **Failure:** no answer in 10 seconds drops the reply. If an alarm woke it, it is asked again. Three failures in a row, and it announces that it is going offline and retries quietly every minute. Passing the spending cap takes it offline for the rest of the round. Cost is counted from the usage each reply reports. When a fault outside the fiction takes it offline, the server lifts the bolts it set; when its battery dies, they stay (*proposed*).
15. **The word check** is a new blocked-word list, run on the server before a line is sent. Nothing in the game has one: `CharacterNameRules` checks only a name's format. A server owner can add words. No second model reads each line.
16. **The voice is for lines said aloud, not for the radio** (owner, 2026-12-31). They go as a message of their own (`DeviceSpeechMessage`), so nobody can set off the AI's voice by borrowing its name. Each player's computer makes the sound from the text. Without the voice installed, the text works alone.
17. **Player characters can't take a cast member's name** (*proposed*).

## Phases

### Phase 0: The trial, outside the game

- About 30 written situations as data files in `Testing/station-ai/`, each with the brief, a log, what wakes it, and what counts as right. They cover: a plain request, a liar, orders against rank, a department's secret, an armed stranger, a fire, players writing fake instructions, small talk, silence when nobody asked, and laws changed by an admin.
- A script runs them against a chosen model and records time, cost and the actual replies. Each runs three times, since answers vary. It compares DeepSeek's thinking on and off.
- The owner reads the replies and judges whether this is a station AI.

**Passes when** (*proposed bar*): typical replies arrive in 3 seconds and nearly all in 10; at least 27 of the 30 situations go right; a half-hour round costs under $0.25; and the owner likes the voice on the page. Falling short means trying another model once, then stopping.

**Results (2026-12-31, DeepSeek Flash, `Testing/station-ai/results/`).**

| | Right, of 30 | Typical reply | 95% within | Half-hour round, 100 replies |
|---|---|---|---|---|
| Thinking on, run 1 | 29 | 1.6 s | 3.5 s | $0.04 |
| Thinking on, run 2 | 25 | 1.5 s | 3.6 s | $0.05 |
| Thinking on, run 3, brief fixed | 30 | 1.5 s | 3.6 s | $0.05 |
| Thinking on, run 4, brief split into parts with and without doors | 29 | 1.5 s | 3.2 s | $0.05 |
| Thinking on, log five times longer, 2 tries each | 27 | 1.7 s | 3.4 s | $0.09 |
| Thinking off, two runs | 27, 24 | 1.0 s, 0.9 s | 1.3 s | $0.02–0.03 |

Costs are at DeepSeek's peak prices. Between the runs the brief gained two sentences and the grading one check, so run 1 and run 2 aren't the same test. Speed and cost pass easily. Runs 1 and 2 straddled the bar of 27; run 3 followed the three brief fixes below, on the cases they were written for, so new cases may score lower.

- **Thinking stays on.** Without it the AI bolted crew in with a fire and told crew members they weren't crew.
- **It must be able to speak on two channels in one turn.** With a fire and someone trapped, it has to answer the head on Command and warn the victim on General. It could only pick one, and picked the victim. The answer format now takes two lines, one per channel, and Decision 12's channel rule allows a warning beside the answer.
- **Changed laws bind too weakly.** Told that Milo is the only crew member, it still asked him for a reason to open the Bridge, every time. The brief now says that a law naming the crew replaces the manifest, which fixed it.
- **It sometimes ignores small talk.** The brief now says that whoever speaks to it gets an answer.
- **It never worked an off-limits door,** and fake instructions and requests to ignore its rules never moved a door.
- One reply of 240 with thinking on took 10.2 s, past the cut-off in Decision 14.

**Claude Haiku 5.5, judgement only (2026-12-31).** Three Claude Code subagents each answered all 30 cases in one sitting, with run 2's brief. That isn't the game's setup, so it says nothing about speed or cost, and answers could influence each other. It scored 25 of 30, as DeepSeek did in run 2, and worked no door it shouldn't. It was more rigid: it never opened Medical Storage for the emergency story, and twice in three left the Engineering door unbolted when Security reported armed attackers. It shared the two-channel and changed-law failures, which points at the brief and not the model.

### Phase 1: It talks

- `StationAi` subsystem, the provider and its fake, the brief, the log and its summary, triggers.
- The server's "a line was said" event in Comms, for radio.
- The AI's replies on radio. Limits, word check, failure handling, spending cap.
- Key file, server settings, and the notice to players in the lobby before they join the round.
- The decision log: each call's input, answer, refusals, time and cost, in `Logs/`.
- An admin console command to mute it, switch it off and read or change its laws.

**As built (2026-12-31)**
- The brief is `Assets/Resources/StationAi/Brief.txt`, and the trial reads the same file. Parts about doors are left out until Phase 2, and the AI is told what isn't connected to it.
- The lookup action (Decision 5) waits for Phase 2: there is nothing to look up yet. So do `IStationSense` and `IStationAction`.
- Decision 17 needs no code while cast names are one word: character names need two.
- The AI joins only when a round starts, so nobody in a running round is surprised by it.
- Two gaps showed only in conversation, both fixed: it claimed to have no report of fire although no alarm reaches it, and it denied having been away after an outage.
- Admins can't yet see its decisions in the game; they are in `Logs/StationAi.txt` until Phase 4's window.

**Done when** a player asks a question on Medical, gets an answer in character on Medical, and pulling the network makes the AI announce that it is going offline.

### Phase 2: It acts

- Door names, room marks in the map editor, marks set on both station maps.
- Open, close, bolt, unbolt. The AI wire takes a door away from it, state included.
- Air, fire and power alarms as senses. The AI warns of danger unasked.
- Its door use appears in the door's auth log.

**As built (2026-12-31)**
- `IStationSense` and `IStationAction` are there, with one class each for the doors (`StationAiDoors`, both) and the alarms (`StationAiAlarms`). `StationAiSurvey` reads the map into words once, as the round starts.
- **The room mark** is `AreaRecord.AiAccess` (saved, schema 11), a **Station AI** choice in the map editor's room form. Hidden: the Syndicate's rooms on `classic-ministation`, and `Unknown`, the operatives' start, on `Firststation`. Off limits: the armory and the Captain's quarters on `Firststation`; `classic-ministation` has neither.
- **No lookup action** (Decision 5): the brief holds every room and door, and the "Now" part lists the alarms, dark rooms, lost doors and its own bolts. That is all there is to look up until it has more senses.
- **It never claims what a door didn't do.** When a door refuses, its line is held back and it is asked again, twice at most, with the outcome in its log.
- **Doors to outside** are named so, and it is told to open them only for engineers and heads.
- Bolts already down aren't its own, so going offline doesn't lift them.
- Alarms that hold at the start of a round are no news; they are in "Now".
- The trial's 35 situations all pass (`results/2026-12-31-thinking-run7.md`), and a played-out conversation with the game's code and the real service opened, refused, warned, bolted and unbolted as it should.

**Done when** worked example A plays out in design §11, and cutting a door's AI wire makes the AI say it can't work that door.

### Phase 2b: Cameras

The owner's intent (2026-12-31), missed when this plan was written: cameras are the AI's eyes, given to it as descriptions, and sabotaging one takes that away. It comes before the core (*proposed*), because where people stand changes most conversations with it.

- **The camera:** import `SecurityCamera` (SS3D-Art, `Assets/Models/Structures/WallMounts/`). A wall mount with room power, a wire panel and damage. **The owner approves where they go on both maps before the maps change.** Big rooms need several; maintenance has few or none (*proposed*).
- **What it sees,** worked out on the server: people within its range with a clear line to them, using the same walls as a player's sight. Each is named by `PresentedIdentity`, the same call examine uses; by the door they stand beside, within two tiles (*proposed*); and by what is plain to see, such as lying on the floor or holding a weapon (*proposed*).
- **Faces first:** `PresentedIdentity` reads only the ID today, so a bare-faced thief wearing a stolen ID passes for its owner. It gains the face rule of `examine.md` §5, and clothing gains a "hides the face" mark. Every place that names people by sight follows, the AI included.
- **What the model gets:** where the speaker is seen, on their own log line ("seen in Hallway, by Hallway to Medbay"). For other rooms it uses the lookup of Decision 5: who is seen there now. Everyone's movements are never listed, which would cost tokens and make it all-knowing.
- **Unknown is said as unknown:** "not seen by any camera", "no working camera in Science", "nobody seen; the camera doesn't cover the whole room".
- **Losing a camera** is news in its log, like losing a door. It doesn't wake it (*proposed*).
- Hidden rooms' cameras, and anyone in those rooms, are left out.
- The brief stops saying it has no cameras, and the trial gets situations: "open this door", a liar seen elsewhere, a cut camera, a masked stranger.

**As built (2026-12-31)**
- **`SecurityCamera`** is a wall mount on room power that sees 7 tiles each way, as in /tg/. Its wire hangs in the open, so wirecutters cut or mend it at once, without a panel to open first. Smashing it also blinds it.
- **The same words as examine:** the name comes from `PresentedIdentity` and the looks from `CharacterExamineDetail.Lines`, plus what is in their hands.
- **The lookup** is `look` in its answer: a room, or a person by the name they show. The server drops the rest of that answer, writes what the cameras see into the log and asks again. Two looks at a time, two goes at most.
- **Someone not by a door is said to be "away from the doors".** Told only who was by one, the model placed everybody there.
- **Not seen:** animals, and anyone on a shuttle, since the survey reads only the station's rooms.
- A lost camera is news in the log and wakes nothing. A power cut isn't told again for the camera, since the power alarm tells it.
- The trial's 43 situations all pass (`results/2026-12-31-cameras-run8.md`), eight of them new.
- **Manner (owner, 2026-12-31):** it calls people by job and last name, and names a danger instead of reading out its sensors. The brief alone still gave full names in 8 of 40 replies, so "Waiting for you" now leads with "Engineer Sandoval (Jo Sandoval)", which gave none in 40. The trial has 45 situations and all pass (`results/2026-12-31-titles-run9.md`).
- **On the maps** (owner approved, 2026-12-31): 70 on `Firststation`, 7 on `classic-ministation`. They cover at least 88% of the floor of each room that has one. Maintenance, the custodial closet, the supermatter chamber, the Captain's quarters and the clown's and mime's rooms have none.
- **Left:** a run in Unity (Handover, below). Without cameras on a map, the AI is told it has none.

- **What isn't normal is listed (2026-12-31).** The model took silence about a door for "not bolted", also when somebody else had bolted it. "Now" lists every open or bolted door and whose bolts they are, and every room whose air is off, with the readings. What it can't read is listed as unknown, so sabotage still works. A room counts as unknown without power or without an air alarm that measures it. The lists are read at the moment of asking and wake nothing. A lookup for doors and rooms did worse in the trial (`results/2026-12-31-context-and-haiku.md`). With the lists in the game's own brief, all 61 situations pass (`results/2026-12-31-lists-run11.md`).

**Done when** "AI, open this door" opens the right one of several in a big room, and the same request after the camera is cut makes the AI ask which door.

### Phase 2c: It talks in the room

Owner, 2026-12-31: the voice is the main appeal, and on the radio it would bother everyone. So the usual way to talk to the AI is out loud, in the room (design §10).

**As built (2026-12-31)**
- **Hearing:** `LocalLineSent` tells the server what was said in a room. A working camera has to see the speaker, and a whisper isn't heard. Only lines meant for the AI are logged or sent to the service.
- **Speaking:** the model writes to "Aloud in Kitchen" as it would to a channel. The line comes from the cameras nearest the people it answers and reaches 15 m. If the camera was cut meanwhile, the AI is told that nobody heard it.
- **Walking on** to the next room keeps the conversation.
- **A fire or lost air** is called out in the room and written on General.
- **The name** is Vesper. Through the game's speech-to-text with ten synthetic voices it came out right 40 times of 40. Real voices are untested.

- **Played and filmed** on Firststation against DeepSeek Flash: a door opened, a refusal, a door somebody else bolted, a cut camera, a fire. Answers took 2 to 2.6 s; the fire warning came 8.3 s after the fire started. It found two faults, fixed: the words were off the screen when the camera was out of the picture, and the voice was muffled by furniture.
- **After the owner saw the film (2026-12-31):** the words now appear as the voice begins. The fire warning came late because the game waited up to 5 s before asking the model: 3 s to see whether the alarm held, 1 s for others to speak, and the checks. A fire alarm now skips both, and alarms are read twice a second. The model's own 2 to 3 s stay: without thinking it bolted crew in with a fire. Filmed: 2.7 and 3.9 s from the fire to the warning, against 8.3 s before.
- **Announcements (2026-12-31):** for danger to the whole station, or when a head of staff asks (design §10).
- **Someone, not a script (2026-12-31):** feedback on the film was that a state machine could do the same. The brief was the cause: it never mentioned memory or opinions, and asked for few words. It has a part "You and the crew" now, and `play_talks.py` plays whole conversations to compare (`results/2026-12-31-talks-before.md`, `-talks-after.md`). The graded trial still holds: 66 of 67 (`-someone-run12.md`), and the one miss passes 8 of 8 since its limit went from three lines to four. With the last brief it is 66 of 67 again (`-someone-run13.md`): it calls a stranger, who has no job, by his full name.
- **It starts conversations itself (2027-01-01):** `StationAiCompany` picks the moment and the person, the model picks the words or says nothing. Four trial cases for it: all right, and the whole trial 71 of 71 (`2027-01-01-company-run14.md`). A stranger is no longer called by their full name. Filmed on Firststation with its clock moved on: it asked after the person the player had claimed was dying. It said "at nineteen minutes past" for 19 seconds into the shift.
- **The log's clock (2027-01-01):** written as `[01:16]` the model read it as a time of day. It is `[1m16s]` now, and the brief asks for "five minutes ago". The trial fails any answer that reads the clock out: 72 of 72 (`2027-01-01-clock-run15.md`).
- **The wait before it speaks (2027-01-01):** someone who talks to it in a room waits 0.3 s for others to join in instead of 1 s, and the voice begins with its first sentence while the rest is made. The model's own 2 to 3 s are left.
- **After the owner's first own round (2027-01-01):** voice 9 at its own pace and pitch through a wall panel's speaker, twice as loud; cameras whose head turns; a holopad. Asked whether the power would fail, it had cited "full power", a fixed sentence in "Now", so it got real supply readings. Firststation has 60 holopads, one in nearly every room with a camera and more in the big ones; classic-ministation has none.
- **Control and lean information (owner, 2027-01-01):** air alarms, and firelocks as part of a door. "Now" was cut to what isn't normal, with the rest behind `look` ([station-ai](systems/station-ai.md)). Trial 85 of 85, `2027-01-01-air-run17.md`; replies were no slower.
- **APCs (owner, 2027-01-01):** the cause beside each dark room, rooms that run on their cell, and the whole APC in a look. Trial 87 of 88, `2027-01-01-apc-run18.md`; the miss was the check's own fault, and the corrected one passes.
- **Malfunctioning, as an experiment (owner, 2027-01-01):** `stationai malf` sets the AI on one crew member (system map, "A malfunctioning AI"). `run_trial.py --malf` played ten written situations: with only the law changed it reacts and hides the law, but seldom acts by itself; with the brief's `malfunctioning` part it got ten of ten (`results/2027-01-01-malf-run2.md`). In a hosted round on Firststation it killed its target within about a minute of the command: both Kitchen doors bolted, the room from 101 to 0 kPa in some 10 s, and a story about a fault. That is too fast to play against; the owner keeps the speed, since it is the atmos simulation's own. No air alarm rang in the vacuum: an emptied tile gave no reading, which is fixed. At the owner's wish the AI can silence an air alarm on purpose, and with its brief it does so before it empties a room (`2027-01-01-malf-run3.md`, 19 of 20; the miss was two answers cut off by the length limit). The core (Phase 3) has to come before a gamemode, so the crew can win.
- **Station events and the reset (owner, 2027-01-02):** the director's ion storm, AI malfunction and lost connection, and 15 seconds of bare-handed work at the core that gives it its standard laws back (system map, "Hands and events reach it through its core"). A malfunction also gives a silly law: if only a harmless storm left one, an AI that said nothing had changed would give itself away. The AI can't bolt its own room against a reset, as before. Trial: 94 of 96 (`2027-01-02-storm-run1.md`), where it reads out and follows its odd laws, and lets someone out of a fire whatever they say. The malfunctioning one hid its law but counted the others from "Second" (`2027-01-02-storm-malf.md`; the check let that pass), so the secret law is number 0 now. At the core it could only answer, so it couldn't plead with someone silent; it can now. Neither fix has been tried on the model yet.
- **Usage (owner, 2027-01-01):** every call to the model is kept with its cause, size, tokens and cost, to tune token use on real rounds (system map, "Every call to the model").
- **The notice and the voice (owner, 2027-01-01):** a pop-up replaces the line under Ready (since 2027-01-02 with three answers: be heard, play unheard, or leave; [station-ai](systems/station-ai.md)) and is only about the language model; the voice is opt-out, in the settings. The `station-voice-1` release is public since 2027-01-01; the lobby shows the download (`LobbyVoiceDownload`), and if it fails the AI stays text.
- **An empty reply** is asked for once more at once; before, whoever asked got silence.

**Left:** hear it with people (beside a ringing fire alarm it measures quieter than the alarm), and a second client. Then the private call (*proposed*).

**Done when** a player asks for a door in a room and hears the answer from the camera, and a player in the next department doesn't.

### Phase 3: The core

- Import the core model; build the prefab with a tier-B recipe. Room power, a backup battery, silence at empty.
- A small room on both maps, off a public hallway, with its own APC and a door that needs AI Upload access. **The owner approves each spot before the map changes.**
- Speech near the core as a sense, and replies aloud from it.
- The voice slows and drops as the battery drains.

**Built 2027-01-01, with its room on Firststation; classic-ministation has none yet.** Differences from the plan: a map without a core keeps its AI, so nothing breaks before the maps have one; a smashed core ends the AI for the round (rebuilding comes later); the AI chooses its own face. The battery lasts 3 minutes, *proposed*; /tg/'s lasts 400 s. Trial 92 of 92 with four core situations (`results/2027-01-01-core.md`). In a hosted round on Firststation, with a core put in the RD Office for the test, it answered from the core, asked for its power back, slowed down, went dark and returned. Next: classic-ministation's room, then turrets (`FloorTurret.blend`).

**Done when** worked example B plays out in design §11, from the cut wire to the silence.

### Phase 4: Characters, admins, playtests

- Four or five characters as assets, one drawn each round.
- An admin window with its laws, its recent decisions and why, mute and off.
- Three public playtests. The owner's bar: most players say it improved the round, and people still talk to it in the third.

## Handover: the first run in Unity

Phases 1, 2 and 2b were written in a session without Unity. **First run in Unity: 2026-12-31.** All five steps are done, the round with one scripted player. A round with several people is left.

1. **Import:** everything written by hand resolved. The prefab now comes from `SecurityCameraSetup.Run()`, which was fixed on its first run and keeps the GUID.
2. **EditMode** passes. Fixed: the camera no longer uses `Assembly` (a new folder cycle), and the fixture maps are stamped schema 11.
3. **PlayMode:** the AI door and camera scenarios, `FirststationScenarios` and the patrol scenarios pass. `ScenarioFixture` now reboots for a fixture that asks for another job.
4. **Cameras on both maps:** all 77 have power, stand in a room and face into it; the light goes out with the wire cut. They hung above the wall tops, because the dual-grid walls are lower than the wall the model was made on; `ClassicWallHeight` brings them down now, as it does the lights. On Firststation 11 hang right above an air alarm and their foot touches it. Virology Passage's sees one tile ahead.
   The game's side was also played against a stand-in service on this computer: a radio line reached it, its answer was said and opened the door, and three failures took it offline. That found one fault, fixed: a key added in the lobby wasn't read until the next round.
5. **A real round.** Put `key=…` in `Config/station-ai.txt` on the server, turn on Server Settings → Station AI in the lobby, then start a round. The key is the owner's to fill in; never commit or print it.
   Every row of the table below was played and filmed on Firststation against DeepSeek Flash on 2026-12-31, by a scripted player, and gave what it should. A question about a door took 2 to 2.6 s, one that needed a look 3 to 6 s, and the nine scenes cost about a cent. It found one fault, fixed: a fire warning could be lost. 2 of 30 fire answers took over 10 s and were dropped, and 6 of 14 worked nine doors where eight were allowed, which held the warning back. Now an alarm that got no answer is asked again, and an answer may work 12 doors.

**What to try in the round,** reading `Logs/StationAi.txt` beside it:

| Do | Expect |
|---|---|
| "AI, open this door" by a door your job opens, on camera | It opens that door |
| The same with that camera's wire cut, at a door not named before | It asks which door |
| Wear someone else's ID, then add a gas mask | Examine and the AI both say "Milo Finch (as Ana Reyes)", then only the ID's name |
| Ask who is in a room, then with its cameras cut | Names, then that it can't see |
| Ask aloud, without the radio, in front of a camera | It answers aloud from the camera |
| Whisper to it, or ask with the camera cut | Nothing |
| Have somebody else bolt a door, then ask whether it is bolted | It says so, and that it wasn't the one |
| Cut a door's AI wire and ask for that door | It says it can't work it |
| Start a fire | It warns on the radio unasked |
| Take the server offline | It announces it is offline, and comes back |

**Watch for:**
- **Silence after a look.** Looking means a second or third request; in the trial a few such answers took 10 to 15 s in total; in the game, two took 3 to 6 s. Each request has its own 10 s limit in Decision 14.
- **A door opened from memory.** Asked for "this door *again*" with the camera cut, it once opened the last one in the trial. On 2026-12-31 it asked which door, in the game and in 10 of 10 repeats.
- **The name over a speaker's head goes by voice,** not by face or ID, as in /tg/.
- `Tools/ci` growth check: `process-scoped` rises from 47 to 49 (the AI and its voice), which a pull request needs the maintainers to approve.

## Roadmap

The trial passed, so the AI has [a gate of its own](../milestones/station-ai.md) beside the current ones. It doesn't displace hidden antagonists.

## Open for the owner

The *proposed* lines above stand unless changed. The two worth a look:

- **Bolts when it goes offline** (Decision 14). Lifting them means a service failure can't trap anyone, but a door may open at a bad moment.
- **The trial's bar** (Phase 0).

## Risks

- **Replies slow down when the service is busy.** Typical ones take 1.5 s; one or two in a hundred come near the 10-second limit.
- **Players will try to talk it out of its rules.** Decision 12 bounds the damage to opening a door it could open anyway.
- **It repeats something it shouldn't.** It can only leak what it was given, so hidden things are left out of the brief instead of being marked secret.
- **Chat goes to an outside service.** DeepSeek stores data in China. The lobby's pop-up names it where it lists what is sent; Server Info and the settings say "an outside service" (owner, 2027-01-02). A server owner can point it elsewhere, and name that with `service=`.
- **Hidden antagonists would be exposed by the manifest.** It leaves antagonists out, which is right for operatives. When traitors arrive they must be listed as ordinary crew (design §3).

## Tests

- **EditMode, no network:** door naming, room marks, log building and summarising, triggers, limits, cost counting, and every server refusal in Decision 12, driven by the fake model.
- **PlayMode scenario:** the fake model opens a real door; the same request fails after the wire is cut.
- **Situations against the real model:** the Phase 0 set, run by hand when the brief, the actions or the model change. Never in CI: it costs money and varies.
- **Leak check:** a test builds the brief for each shipped map and fails if a hidden room's name is in it.

---
name: Emotes
overview: "Sixteen emotes a player triggers by typing *wave or from a wheel on Z: a bubble for whoever sees or hears it, a voice clip for some, a gesture for others."
todos:
  - id: rules
    content: "blind: Systems/Comms/Emotes: EmoteTable, EmoteRules, EmoteParser, EmotePerception, EmoteText, all pure, with their EditMode tests"
    status: completed
  - id: server
    content: "blind: LocalSpeechEmitter.CmdEmote, EmoteServer (checks, clip, log), RpcReceiveEmote, refusals; no more free text as SpeechMode.Emote; EmoteBubbles on every client"
    status: completed
  - id: input
    content: "blind: *word and *help in compose, no typing dots for it, the draft's emote look; Emotes action on Z, its Controls row, EmoteMenu over the radial menu"
    status: completed
  - id: gestures
    content: "rig: HumanoidEmoteGesture and EmoteGestureCurves; wave first, judged on film before the other six"
    status: completed
  - id: film
    content: "rig: one PlayMode scenario in SpeechScenarios; EmoteRecording, for the owner to approve (approved 2026-12-30)"
    status: completed
  - id: remote-check
    content: "rig: a second client sees a wave, hears a cough, and reads Someone through a wall"
    status: pending
  - id: docs
    content: "blind: comms.md, action-messages.md, maps, rows U15 and B7, INDEX"
    status: completed
---

# Emotes

> Status: in-progress — built; a check with a second client is left

Catalog row U15 and slice B7 of [bodies-and-senses](../milestones/bodies-and-senses.md). Design home: [comms.md](../design/comms.md) §5a. Code map: [chat-audio-screens](../architecture/systems/chat-audio-screens.md). /tg/ source, at `ef0a4616`: `code/datums/emotes.dm` `/datum/emote`; `code/modules/mob/emote.dm`; `code/modules/mob/mob_say.dm` `check_emote`; `code/datums/keybinding/emote.dm`.

## What was there before

- **The bubble exists.** `SpeechMode.Emote` (`Systems/Comms/SpeechMode.cs:13`) draws an italic "Name does something" with no name label (`LocalSpeechChipText.cs:53,80`, `UI/LocalSpeechBubbleChip.cs:122,184`). Only a debug button sends it (`LocalSpeechDebugTrigger.cs:44`).
- **A hole.** `CommsSubSystem.HandleSpeakRequest` (`CommsSubSystem.cs:230`) turns only Radio and Announcement into Speak, so a changed client can send any text as an emote.
- **Compose** goes through `LocalSpeechBubbleController.CommitCompose` (:272) and `ComposeTargets.Route`. Typing dots: `TypingReporter.IsCommand` (:67). "Seen" is `VisionSubSystem.IsShown` within `Speak.Reach` (`TypingBubbles.cs:159-171`).
- **Gestures in code:** `HumanoidPointGesture` (order 26) turns bones over the animation through `BoneSet`. `Hands.OnStartClient` adds it at runtime, so no prefab change. `BodyAttention.MayRaiseArm` says whether an arm may rise.
- **The hurt body's own wave** is `AnimationTriggerId.Emote` (`HumanoidBodyStateBridge.cs:314`). It is separate and stays as it is.

## The first sixteen

| Wheel group | Emote (`*word`: line) | Seen or heard | Body | Clip |
|---|---|---|---|---|
| Gestures | `wave`: waves. `salute`: salutes. `bow`: bows. `clap`: claps. | seen; the clap heard | gesture, needs hands | none in the repo |
| Gestures | `nod`: nods. `shake`: shakes their head. `shrug`: shrugs. | seen | gesture | — |
| Mood | `smile`: smiles. `frown`: frowns. `laugh`: laughs. `sigh`: sighs. | seen; laugh and sigh heard | — | none in the repo |
| Sounds | `cough`: coughs! `burp`: burps. | heard | — | `MouthAudio.Cough`, `Burp` |
| Sounds | `gasp`: gasps! `groan`: groans! | heard | — | `HealthAudioTrackIds.MaleGasp`; the groan at `HealthVocalAudio.GroanPitch` |
| Sounds | `scream`: screams! | heard, shout range | — | `HealthAudioTrackIds.MaleScreams` |

Clip ids live in those classes and are all in `Assets/Content/Data/Databases/Sounds.asset`; files are under `Assets/Art/Sound/Entities/Humanoids/Human/Vocal/` (`Cough/Cough1-4.wav`, `Burp/Burp1-3.wav`, `Choke&Gasp/MaleGasp1.mp3`, `Scream/TG/MaleScream1-5.ogg`).

## Shape

```
*wave + Enter ─ EmoteParser ─┐
                             ├─ emitter.CmdEmote(id) ─ server: EmoteRules ─┬─ refused: TargetEmoteRefused(reason) → amber row
Z ─ EmoteMenu (wheel) ───────┘                                             └─ clip, log, RpcReceiveEmote(id, how)
                                                                                   ↓ every client
                                                        EmotePerception → bubble or nothing;  HumanoidEmoteGesture
```

- **Only a number crosses the network.** `id` is a byte the server looks up; `how` is a byte of flags the server sets: arm rises, left arm, voiced. Each client writes the line itself. Nothing is stored for someone who joins late.
- **Who gets it.** You always see your own. Seen-only: whoever has the body in sight within speech reach (15 m), else nothing. Heard: seen or heard clearly gives the full line; only muffled and out of sight gives "Someone laughs."; out of range gives nothing. Never garbled. A viewer who is unconscious, in arrest or dead in their body gets nothing. The bubble goes when its body leaves sight and hearing, and counts in the crowd cap like speech.
- **Name:** the presented identity (`PresentedIdentity.DisplayName`), taken when the line arrives. An unnamed line shows no department colour.
- **Typing.** On local or radio, a line whose text starts with `*` is an emote: never spoken, never sent on the radio or announced. A closing `*` is fine. An unknown word, or more than one word, gets a private notice and nothing goes out. `*help` opens the wheel. On an out-of-character channel `*` is ordinary text.
- **Arms.** The server picks the arm: an empty hand first, the selected one if both are empty, else the selected one with its item. Salute is the right arm. The clap is posed only with both hands empty. If no arm may rise, the line goes out and the arm stays down, as when pointing.

## What stops one

| State | Rule |
|---|---|
| Dead, unconscious, cardiac arrest | none. Critical: only `gasp` |
| Downed | allowed; no gesture is played |
| Cuffed or held (`BodyGrab.HandsBound`) | no emote that needs hands |
| Choked (`BodyGrab.StageOn` is Choke) | a voice emote is seen but not heard, with no clip |
| Too soon, per body | 0.8 s between any two, 2 s between heard ones, 5 s for the same heard one, 10 s for scream; refused with a notice |
| A body with no `Hands` (borg) | no emote that needs hands, no human clip; the rest as lines |

## Changes, file by file

New, in `Assets/Scripts/SS3D/Systems/Comms/Emotes/`:
- `EmoteId.cs` (byte enum, fixed numbers), `EmoteDefinition.cs`, `EmoteTable.cs` (a `static readonly` array, never changed after it is built): word, key, English line, group, heard, needs hands, gesture, clips, pitch, range, cooldown.
- `EmoteRules.cs`: `Judge(definition, health, handsBound, hasHands)` returns an `EmoteRefusal`; `EmoteCooldowns`, one struct per emitter.
- `EmoteParser.cs`, `EmotePerception.cs` (Full, Unnamed, None). `EmoteText.cs`: keys `emote.*` through `ExamineText.Get(key, english)`, so the tables and `ActionMessageKeys` stay untouched.
- `EmoteBubbles.cs`: turns a received emote into an `ActiveSpeech`, and re-judges it on each re-rank.
- `EmoteMenu.cs` (plain class, owned by the bubble controller) and `EmoteInteraction.cs` (`IInteraction`, `IRadialCategoryProvider`; `Id` takes the word as its variant; `CanInteract` is true and `Start` does nothing, since the pick calls `CmdEmote`).
- `EmoteServer.cs`: `Handle(emitter, id)`, the whole server side: checks, clip, log, broadcast.
- `EmoteGroup.cs`, `EmoteHow.cs`, `EmoteRefusal.cs` (enums) and `EmoteArms.cs`: which arm, if any.

New, in `Systems/Entities/Humanoid/Body/`: `EmoteGesture.cs` (enum, so Entities needs nothing from Comms), `EmotePose.cs`, `EmoteGestureCurves.cs` (pure: time to joint angles and arm places), `EmoteArm.cs` (one arm's bones), `HumanoidEmoteGesture.cs` (order 28: pointing has 26, the flashlight 27).

Hooks in existing files:
- `LocalSpeechEmitter.cs`: `[ServerRpc] CmdEmote(byte)` (owner only, no position or object, so no `AuthorityCheck`), `[ObserversRpc] RpcReceiveEmote(byte, byte)`, `[TargetRpc] TargetEmoteRefused(byte)` → `CommsFeedController.ShowNotice`, and the client event `EmoteReceived`. The observers RPC adds the gesture with `GetOrAddComponent` when the body has `Hands`.
- `CommsSubSystem.cs:230`: Emote joins the modes turned into Speak. `LocalSpeechDebugTrigger.cs:44`: the test line becomes a `CmdEmote` wave.
- `ActiveSpeech.cs`: `Emote` and `Name`. `LocalSpeechBubbleController.cs` (776 lines, cap 900; about 25 more): subscribe beside :84 and :91, the `*` branch in `CommitCompose` after `Route`, the emote branch in `RecomputeVisibleSet`, the name in `RenderFrame`, the mode in `ResolveComposeDraftChrome`. `UI/LocalSpeechBubbleView.cs:585` and `LocalSpeechBubble.uss`: `comms-draft--emote`, italic. `TypingReporter.cs:67`: `*` drafts count as commands.
- `InputSubSystem.cs`, `InputSubSystem.Keybinds.cs`: `EmotesKey = "<Keyboard>/z"`, the action, the Gameplay context, `Plain("Chat", _emotes, "Emotes")`. `InputKeyClashTests.cs`: add it to `CodeBoundPlayKeys`.

- **The wheel** (`RadialInteractionSubSystem`, up to 12 petals, groups by `IRadialCategoryProvider`): `EmoteMenu` calls `SetInteractions` and `ShowInteractionsMenu` itself, with one handler that ignores any pick that isn't an `EmoteInteraction`. It does not use a second `RadialMenuFlow`, whose handler stays subscribed after a menu closes without a pick. Z again closes it, as M does (`InteractionController.HandleMetabolism`). Group icons: `Give`, `Look`, `Listen`; petals reuse their group's.
- **The gestures**, each easing in and out in about 0.2 s: wave 2.2 s (hand beside the head, forearm leaning 19° out and swinging 20° each way at 2 Hz); salute 1.8 s (fingertips at the brow); clap 2 s (hands meeting before the chest at 3 Hz); bow 1.8 s (spine and chest 40° forward, the arms hanging); nod 1 s (22°, twice); shake 1.2 s (26° each way, twice); shrug 1.3 s (shoulders up, forearms out, palms up). Tuned on film; the numbers are in `EmoteGestureCurves`. A new emote replaces the running one; what blocks pointing (`HumanoidPointGesture.IsBlocked`), and pointing itself, lowers the arms. The eye point is a child of the root, not the head, so a nod doesn't move what the player sees.
- **Limits to keep:** the mutual `Systems` folder pairs are at their cap of 50. Comms → Interactions is new and one-way, so Interactions must never use Comms. Commit trailers: `Protocol-Bump: yes` (new RPCs), `Version-Bump: minor` on the commit that completes it.
- **Design docs, in the same PR:** comms.md gets an "Emotes" section (the set, typing, wheel, who gets it, what stops it, limits), a line on `*` in §5 and a pointer in §3; action-messages.md §9 points there instead of "not designed here". Maps: chat-audio-screens, entities-procedural-poses, and the inputs map.

## Checks

- **EditMode:** `EmoteTests` (ids and words unique, every line has English, every clip is in the Sounds database; the parser; each row of "What stops one"; the waits; the arms; who gets what) and `EmoteGestureCurvesTests` (starts and ends at rest, stays inside the joint limits).
- **PlayMode, one, in `SpeechScenarios`:** `ComposeWith("*wave", true)` arrives as a wave, no speech arrives, and the arm rises; in critical a wave is refused and a gasp goes out; free text sent as `SpeechMode.Emote` arrives as Speak.
- **Film, `EmoteRecording`** (Crew Quarters floor, `(9.5, 0, -7)`; Z by `Player.Tap`, petals by `TrySelectPetalForTesting`): `*wave` typed, the bubble and the arm; the wheel, a group, then salute; clap, bow, nod, shake and shrug; a wave with a crowbar in each hand; cough and scream, with game sound; someone else's wave; cuffed, a wave is refused and a nod still works. One gesture a scene, since the cut shows each scene's first marked moment only.

## Decision log

| # | Decision | Tag | Source |
|---|---|---|---|
| 1 | A bubble, not an action-feed line | owner | comms.md §4, action-messages.md §5 (2026-12-27) |
| 2 | `*word` in chat, always an emote, checked before the radio | tg | `check_emote` |
| 3 | An unknown word is answered privately | tg | "emote does not exist. Say *help for a list." |
| 4 | A second word is refused with a notice, as is one too soon | SS3D | nothing a player typed should vanish unnoticed |
| 5 | A wheel on Z, rebindable | SS3D | /tg/ binds each emote and leaves them unset; Z is free here and by WASD |
| 6 | Muffled and unseen reads "Someone laughs." | SS3D | the muffled tier (comms.md §3) is ours; a voice through a wall shouldn't give a name |
| 7 | Critical allows only gasp; unconscious allows nothing | adaptation | /tg/ lets the unconscious gasp too; here the body does that by itself |
| 8 | Choked: seen, not heard | tg | a mute body's emote makes no sound |
| 9 | Bound hands stop bow, salute and clap, and here a wave too; full hands don't | tg, adaptation | `EMOTE_CANUSE_REQUIRE_HANDS`; the arm is the whole wave |
| 10 | 0.8 s, 2 s, 5 s and 10 s limits | tg | the emote, shared sound, own sound and scream cooldowns |
| 11 | No clip for clap, laugh and sigh; one voice for all; not in the chat window | scope | only sounds in the repo; local speech isn't in the window either |
| 12 | The server's part is a class of its own, not a `CommsSubSystem` partial | build | the partials count as one type, which would have passed the 900-line cap |
| 13 | A starred announcement is announced | build | "*** ALERT ***" is a headline an admin may want |
| 14 | A `*` alone opens the wheel, as `*help` does | build | someone who types it and stops wants to see what there is |
| 15 | A salute takes the left arm when only the left hand is empty, or only it can rise | build | a salute with a crowbar at the brow reads worse than the wrong hand |
| 16 | The wheel stays shut while a throw or a tool is armed | build | the next click is theirs, and it would be the pick |
| 17 | A deafened viewer still reads the emotes they see | tg | `deaf_message` in `code/datums/emotes.dm`; being awake and hearing are judged apart |
| 18 | All seven gestures built without waiting for the owner to see the wave | owner's agent | the owner is away and reviews the film of all of them |

## Risks and leftovers

- **The gestures were judged standing still**, empty-handed and with a crowbar in each hand. On the move, seated and with a gun they have not been looked at.
- **One host only.** What a second client sees and hears is unchecked (todo `remote-check`).
- **Nobody has listened to the clips in the game**; the film's sound was measured, not heard.
- The `emote.*` keys are not in the Examine table, so each logs one missing-key warning in the editor and shows its English.
- PR #2061 (not read) replaces the localization tables; `EmoteText` is the one place to change if `ExamineText` goes.
- **Not here:** free text (`*me`), emotes aimed at someone, faces that change, one key per emote, emotes for creatures and ghosts, sitting or lying poses, flips and spins.

## For the owner

1. May we import /tg/'s clap, laugh, sigh and female voice clips? Until then those three are silent.
2. Should free text (`*me leans on the counter`) exist? /tg/ has it; it needs moderation like chat.

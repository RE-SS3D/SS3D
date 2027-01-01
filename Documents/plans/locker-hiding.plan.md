---
name: Locker hiding
overview: "People inside lockers: stand in an open one and have the door shut on you, put or shove someone in, hide unseen, and break out of a locked one with the resist key."
todos:
  - id: rules
    content: "blind: pure LockerHideRules (room, front side, what bars the door, times, what a shove does, hearing tier) and ResistInput.WayOut with a third way; EditMode LockerHideRulesTests, GrabRulesTests updated"
    status: completed
  - id: hold
    content: "blind: occupants synced on Locker, LockerOccupants and LockerStow on every peer, one exit finder shared with DisposalUnit, everyone out when the door opens or the locker goes"
    status: completed
  - id: ways-in-and-out
    content: "blind: whoever is in the tile goes in when the door shuts, LockerPutInInteraction, the shove (IShoveReceiver); moving opens an unbarred door, LockerBreakOutInteraction on the resist key, shaking, bangs, the broken lock; narration lines"
    status: completed
  - id: hidden
    content: "blind: nothing gives a hider away (typing dots, airlocks that open by themselves, creatures); the view inside"
    status: completed
  - id: hearing
    content: "blind: world sounds dulled inside; speech through a locker door. Last on purpose: it can be dropped if the owner says no"
    status: completed
  - id: checks
    content: "rig: one LockerScenarios case; LockerHidingRecording, six scenes for the owner to approve (approved 2026-12-30); left: a second client hides, is dragged about, is locked in, and joins late with someone inside"
    status: in_progress
  - id: docs
    content: "blind: design docs below, furniture, dragging, audio and comms maps, catalog row, INDEX; archive this plan"
    status: completed
---

# Locker hiding

> Status: in-progress. Left: the check with a second client.

Design: [inventory-storage.md](../design/inventory-storage.md) §8 "People in lockers"; catalog row U47. Closest relative: riding the pipes, [disposal.md](../design/disposal.md) §8. Code maps: [furniture](../architecture/systems/furniture.md), [disposal](../architecture/systems/disposal.md), [dragging](../architecture/systems/dragging.md).

/tg/ source, at `550b7163c8`: `code/game/objects/structures/crates_lockers/closets.dm` (`take_contents`, `mouse_drop_receive`, `locker_living`, `relaymove`, `container_resist_act`, `can_open`), `code/modules/mob/living/living.dm` `execute_resist`, `code/modules/recycling/sortingmachinery.dm` (wrapped closets).

## What is there today

Paths are under `Assets/Scripts/SS3D/Systems/`.

- **A locker** (`Furniture/Locker.cs`) syncs `IsLocked`, `IsOpen`, `Lockable` (:32-40). Every hand and body moves the door through `ServerSetOpen` (:182); only `RestoreSetup` (:122) writes `IsOpen` itself. All 51 prefabs that use it are the same full-height cabinet. Wall cabinets and crates are other classes.
- **The locker is one solid box,** 0.61 × 1.65 × 0.58 m, open or shut, and the room behind the door is 0.47 × 1.2 × 0.375 m (`LockerContents.cs:33`). A body is half a metre wide, so it fits between the box's sides if only those are solid.
- **A holder for hidden bodies exists.** `IBodyStow` and `StowRegistry` (`Entities/Humanoid/Body/`) hide a body, switch off its colliders, block its hands and put it out of reach. Each peer's own movement step then keeps it at `IBodyStow.Position` (`StowedStep.cs`, `UnownedStep.cs:19`). The disposal unit and the stasis bed use it.
- **The disposal unit already takes people**: `Furniture/Disposal/DisposalStuffInteraction.cs` (climb in, put in), `DisposalUnit.cs` `ServerTryTakeIn` :542, `IShoveReceiver` :587, `LetOut` :646, `FindExit` :668. `DisposalSubSystem.cs` syncs who is inside by ObjectId, resolved every frame (:781), and draws the dark rim (:820).
- **A shove against something** asks it first: `Entities/Shoving/BodyShove.cs:70` finds an `IShoveReceiver`.
- **The resist key** is `Inventory/Restraints/ResistInput.cs`: `WayOut(cuffed, held)` picks one way, and `Request<T>()` runs the interaction the body offers itself.
- **A wrapped locker** (`Furniture/Disposal/FurnitureParcel.cs`) hides its own interactions, so it can't offer a way out itself. Nothing in the game welds one shut.

## Shape

```
Put in (dragging) ─┐                                   ┌─ door opened by anyone: one stands in it, the rest and the fallen before it
Shove from front ──┼─→ door shuts: LockerOccupants     ┤
Door shut by anyone┘   .ServerTakeIn, all in the tile   └─ OnStopServer: the same, where it stood
               Locker._occupants (SyncList<int>, ObjectIds)
                          ↓ every peer, each LateUpdate
               LockerStow : IBodyStow, IResistStow → StowRegistry
                          ↓ owner
   moving ─→ Locker.CmdTryOut ─→ not barred: open │ barred: "It won't budge!"
   C ─→ ResistInput ─→ not barred: the same │ barred: LockerBreakOutInteraction ─→ lock broken, door open
```

**Where synced state lives:** on the existing `Locker` NetworkBehaviour, so no prefab changes. Two fields: `_occupants` (`SyncList<int>`) and `_forced` (`SyncVar<bool>`, someone is breaking out, which shakes the door on every peer). Ids and not object references, so a late joiner whose copy of a body arrives after the locker still finds it, and hides it. Old clients break: `Protocol-Bump: yes`. Saves don't change.

## Rules

| What | SS3D | /tg/ |
|---|---|---|
| Get in | Walk into an open locker; you stand there in sight. Whoever is in its tile when the door shuts is shut in, whoever shuts it | Same |
| Put in | Click an open locker while dragging or holding someone. 4 s, moving calls it off. They go down for 4 s and the door shuts | Same: 4 s, then paralysed 4 s |
| Shove | From the front into an open one: in, down for 2 s, door shut. Into a shut, unlocked one: it flies open and they fall beside it. From the side, or locked: today's knockdown | Same, but nobody falls when shoved in |
| Room | 3 people; a fourth is put before it. Items don't count against it | 3 people, 30 things in all |
| Out | Moving, holding run or C opens the door | Moving or Resist |
| Can't get out | Knocked down, unconscious, dead, or cuffed (cuffs first) | Same |
| Locked | "It won't budge!", at most every 5 s. C for 2 minutes breaks out; the lock is broken for the round | Same |
| Wrapped, or in a pipe | Wrapped: C for 5 s tears the paper and opens it. In a chute or pipe: no way out until it lands | Same for wrapped; pipes not checked |
| Air | The tile's | Same, unless sealed |
| Opened by someone else, or destroyed | The first on their feet stands in it, in sight. The others, and a body that can't stand, come out in front, first free spot. A blast on its tile still hurts them | Same; the blast not checked |
| Dragged, shoved, on a shuttle | They go along | Same |
| They die or disconnect | They stay in until it opens, so a body can be hidden | Same for the dead; disconnecting not checked |

## Design changes

- **`inventory-storage.md`**: new subsection "People in lockers" after §8, with the rules above. §6 says closing a door picks nothing up from the floor: add that this goes for people too.
- **`main-hud.md`** §7 (:117): drop the shove into an open locker from what is left out. Add lockers to what C gets you out of.
- **`comms.md`** §3 (:34): lockers still never block a line passing by them; one with the speaker or the listener shut inside does. **`audio.md`** §3: world sounds are dulled in there.
- **`expected-content.md`**: new `expected` row with the next free U number; take "no shoving into a locker" out of U33's gap and add lockers to U35.

## Changes, file by file

**New files**, in `Furniture/LockerHiding/` unless a path is given
- `LockerHideRules.cs`: static and pure. `Room = 3`; `IsInFront(local)`; `Bar(locked, wrapped, inPipe)` → `None/Locked/Wrapped/Pipe`, with room for a welded one later; `BreakOutSeconds(bar)`; `Shoved(open, locked, inFront, full)`; `Hear(distance, range)`.
- `LockerOccupants.cs`: plain MonoBehaviour and `IShoveReceiver`, added in `Locker.OnAwake`, switched off while empty. On every peer: turns ids into bodies each LateUpdate, sets and clears `StowRegistry`, carries lying bodies along, draws the rim for the local player. On the server: take in (refuse if stowed or full, then leave the seat, end the drag, stow), let out, drop bodies that despawned. Every server method starts with `RefuseOnClient()` through `Locker`.
- `LockerStow.cs`: `InTheOpen` false, `UnderCover` true, `Stasis` false, `InPipe` = `FurnitureParcel.Stowed`, `Position` = the locker's root. `OwnerInput` asks to leave at most every 0.5 s, read once a frame.
- `Furniture/LockerWalls.cs`: open, the locker's box gives way to its back, sides and top.
- `LockerPutInInteraction.cs` (priority 35, above shutting the door at 26), `LockerBreakOutInteraction.cs` (hands-free, menu-only, any intent; neither damage nor being moved stops it, going down does; checks the bar again at the end).
- `Entities/Humanoid/Body/IResistStow.cs`: a stow that can be barred and hands out its break-out interaction, plus an `IBreakOutInteraction` marker. It keeps Inventory from depending on Furniture.
- `Entities/Humanoid/Body/BodyExit.cs`: `DisposalUnit.FindExit` and the placing half of `LetOut`, moved out so both use it. `DisposalUnit` shrinks.

**Hooks in existing files**
- `Furniture/Locker.cs`: the two synced fields; add `LockerOccupants` in `OnAwake`; let all out in `ServerSetOpen(true)`, `RestoreSetup` when open, and a new `OnStopServer`; the two ways in from `CreateTargetInteractions` (:249); `ServerBreakLock` (`IsLocked` and `Lockable` false); `CmdTryOut(NetworkObject body, NetworkConnection sender = null)`, any sender, which checks for a null body first, then that the sender owns it, that it is in `_occupants`, conscious, not down, not cuffed, and at most twice a second.
- `Inventory/Restraints/ResistInput.cs`: `ResistWay.ShutIn`, `WayOut(cuffed, held, shutIn)`, one more switch arm. Fire gets the next arm when its task comes.
- `Inventory/Restraints/BodyRestraint.cs` `AddInteractions` (:89): offers the stow's break-out on the body itself, so it works in a wrapped locker.
- `Assembly/FurnitureAssembly.cs:77`: someone inside means the locker isn't empty, so it can't be taken apart under them. It refuses as it does for items.
- `Comms/TypingBubbles.cs`, `Furniture/AirLockProximityService.cs`, `Furniture/AirlockDoorway.cs:202`, `Npc/NpcPerception.cs` `IsValidTarget(health)`: skip a body that is hidden: a new `StowRegistry.IsHidden`, stowed and not `InTheOpen`. People in a disposal unit gain the same; a stasis patient, who is in sight, changes nothing.
- `Audio/AmbienceSubSystem.cs:192`: a lower `ListenerAir` while your own body is shut in. Your breathing keeps the real air.
- `Comms/LocalSpeechListener.cs` and its two callers in `LocalSpeechBubbleController.cs` (:428, :573): across a locker door, clear to the grace distance (5 m for speech), garbled to the clear distance (10 m), then nothing. Two people in one locker hear each other as usual.
- `ActionMessages/ActionMessageKeys.cs`: keys with English fallbacks for climbing in, putting in, shoved in, shaking, bursting open, "won't budge", full. **The localization assets stay untouched.**
- Sounds are the door's own and `DisposalAudioTrackIds.Clang` for the bangs; the shake is `LockerDoor.Rock`, once a second.

## Verification

- **EditMode** `LockerHideRulesTests`: room for 3 and not 4; front, side and back; each bar and its time; every shove outcome; hearing tiers at their edges; `WayOut` order. `GrabRulesTests.cs:110-113` takes the third argument.
- **PlayMode**, one case in `LockerScenarios`: solid but for its open front; shut from before it, it takes in nobody; stand in it, in sight; shut, hidden and out of reach; drag the locker, the body goes along; lock it, moving doesn't open it; break out with the time shortened; still standing in it, lock broken.
- **Film** `LockerHidingRecording` (like `BodyInertiaRecording`, Crew Quarters floor, three angles each): 1 walk in, shut it, walk out; shut someone else in and find them; get shut in; 2 drag someone in; 3 shove someone into an open locker; 4 open one and a body falls out; 5 locked in: shaking, bangs, bursts open (break-out time shortened through an internal setter); 6 the view from inside while the locker is dragged.

## Decision log

Choices that follow /tg/ stand in the Rules table with their precedent. These depart from it or needed a call:

| # | Decision | Source |
|---|---|---|
| 1 | ~~One verb, "Climb in", instead of standing in it and shutting it~~ | Overturned by the owner, 2026-12-30: see 17 |
| 2 | ~~Shutting a locker never takes anybody in~~ | Overturned by the owner, 2026-12-30: it takes in the tile, see 17 |
| 3 | ~~People inside are never drawn~~ | Overturned by the owner, 2026-12-30: in an open locker they are seen, see 17 |
| 4 | Someone shoved in is down for 2 s | The disposal unit does it; /tg/ doesn't |
| 5 | C works at cuffs, then a hold, then the locker | `execute_resist` puts the container before cuffs; `can_open` needs free hands, so cuffs first gets you out |
| 6 | Hands are no use inside, not even with the right ID | As under any cover here; /tg/ not checked |
| 7 | Sounds are dulled and speech garbled through the door | None found in /tg/; the task asks for it |
| 8 | Only the shaking and your voice give you away; the shaking line names the locker, not you | "begins to shake violently" |

Settled while building:

| # | Decision | Why |
|---|---|---|
| 9 | One person at a time forces the door (`ForcedBy`, an id instead of a flag) | A second struggler would end the first one's shaking |
| 10 | "It won't budge" names the resist key | Nothing else tells someone locked in what to do |
| 11 | A wrapped locker that is also locked: the first go tears the paper, the second breaks the lock | Each bar has its own time |
| 12 | Riders in a disposal pipe are also hidden from creatures and self-opening doors | Same check (`StowRegistry.IsHidden`) |
| 13 | Through the door a voice sounds twice as far off: 5 m in full, 7.5 m garbled (the plan had 10 m) | One rule in `LocalSpeechListener.TryMeasure`; speech, lines on screen and emotes all pass through it, so no caller changes |
| 14 | Typing dots and silent emotes are hidden in `VisionSubSystem.IsShown` | Both already ask it |
| 15 | The dulled sound multiplies the listener's air in `AmbienceSubSystem`, not `LocalHearing` | `LocalHearing` is the player's own ears; a door is what lies between, as air is |
| 16 | `TextGarbler` fixed on the way | Two garbled lines in five read in full, on the whole station; a voice from a locker gave its words away |
| 17 | As in SS13: you stand in an open locker in sight, and are trapped when anyone shuts it on you | Owner, 2026-12-30, after the first film. The box gives way to walls while it is open (`LockerWalls`), so there is no verb: the door does it |
| 18 | One person stands in it when it opens; the others come out before it | There is room for one body between its sides |
| 19 | Loose items in it are stored as it shuts | The open front lets them in, and the box comes back solid where they lie; /tg/ takes them too |
| 20 | Whoever is in one draws their empty arms in, door open or shut (`LockerArms`) | A body is half a metre wide, its arms are not: they stuck out through the sides in the film, and again for a moment as the door opened |
| 21 | Shutting the door you stand behind plays no reach (`LockerDoorInteraction.ChooseClip`), and the door hides you from 30° off its frame | The reach bends the whole body to the door: head and hand went through the sides. A backpack showed through the last bit of the swing |
| 22 | Everyone taken in is seen to go in, up to a second, while the door waits (`LockerWayIn`, `LockerHoist`) | Owner, 2026-12-30, after the second film: "not instantly disappear". The server takes them at once, so nothing can be dodged; the knockdown comes once the door has shut, as a ragdoll doesn't fit in what is drawn |

## Risks

- **The owner's own position while the locker moves.** Server and owner each read their own copy of the locker, and the owner's is late, so a dragged hider may jitter or snap on getting out. Neither a disposal unit nor a stasis bed can be dragged, so this is new. **Open:** only the host was tested. On a client the body is put where that client draws the locker, each step, so it can lag the server's copy while the locker moves; getting out is a teleport from the server, which settles it.
- **Getting out against a wall.** With the front blocked, someone may land beside or behind the locker. `BodyExit` must never pick the far side of a wall.
- Another session had uncommitted edits in `ActionMessageKeys.cs`, `INDEX.md` and `expected-content.md`: add, never rewrite.

## Not in this plan

Welding a locker shut, body bags and crates, airtight lockers, rolling out a fire, and a peephole view.

## Owner questions

1. May a locker door muffle speech for whoever is shut inside? Your 2026-12-21 rule says lockers never block. Default: yes, only for them.
2. Is /tg/'s 2 minutes to break out right for our round length? Default: yes.
3. Which milestone does the new catalog row belong to? Default: beside U33 and U35.

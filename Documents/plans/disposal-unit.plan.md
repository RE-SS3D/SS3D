---
name: Disposal unit
overview: Turn the placeholder bin into /tg/'s disposal unit. It holds what goes in, fills with air, flushes by handle or by itself, has a window with eject and a pump switch, shows its state on three lamps, and takes riders through the pipes.
todos:
  - id: unit-rules
    content: "blind: DisposalUnitRules and DisposalAir (plain C#, Systems/Furniture/Disposal), taking elapsed seconds: /tg/'s charging, full and handle state; 2 s charge steps that take 10% of the pressure gap from the tile until 5.07 kPa in 2500 L; auto-flush check every 60 s; 1.5 s flush, sound at 1 s; EditMode DisposalUnitRulesTests"
    status: completed
  - id: unit-behaviour
    content: "blind: DisposalUnit NetworkBehaviour, contents in an AttachedContainer (hidden, no UI, Huge, grid too large to fill, saved), one SyncVar flags byte and one pressure byte, air moved through the atmos ledger (MatterAccount.Disposal), insert and eject (floor beside the presser, spread), access gate on both; a public ServerAdvance(seconds); DisposalDropInInteraction is viable with any held item, keeps it in hand on refusal and says why in a private line; an IItemDropReceiver so a HUD drag released on the unit inserts too; power draw 0.05 kW idle, 0.1 kW charging"
    status: completed
  - id: batch-flush
    content: "blind: DisposalSubSystem sends one capsule per thing, each to its own tag, the flush's air on the first, one flush sound; a pipe with no reachable outlet carries to the nearest open end and throws out there, a unit with no pipe throws back into the room; a cut spills what is in that segment and ends the route of what is behind it at the break; DisposalOutlet buzzes, hisses and tosses forward inside its 2.5 m claim radius; EditMode in DisposalPipeTests"
    status: completed
  - id: riding
    content: "blind: IBodyStow and StowRegistry in Entities (like ISeat and SeatRegistry): a stowed body is hidden and untouchable, has no hands, is moved by the server along the route and takes no harm from outside the pipe; DisposalSubSystem replicates riders; Climb in (2 s), Put in for a dragged body, shove-in, leaving by holding run or moving, the clang"
    status: completed
  - id: thrown-and-bag
    content: "blind: a catch over the unit's mouth for thrown items (3 in 4 drop in, else bounce off); a Trash Bag item whose contents empty into the unit when used on it"
    status: completed
  - id: panel
    content: "blind: machine screen (ids, snapshot and serializer, view model, mapper, binder, UXML/USS, optimistic handler) and DisposalUnitInterfaceController offering only Open at priority 30 (OpenMachineInterfaceInteraction takes a priority), ScreenPowered always true; controls recheck reach, Hand.CanUseHand and, for eject, access; the window closes when its viewer fails reach or CanUseHand; EditMode mapper and serializer round trip"
    status: completed
  - id: feedback
    content: "blind: narration for insert, handle, eject, pump, climbing in and putting in and the refusal lines; examine lines (state, contents, handle); lamp view reading the flags byte, with an AtmosRunningGlow.Create overload for a position and size on top of the unit; lid clip on insert, eject and flush"
    status: completed
  - id: recipe
    content: "blind: tier-B recipe DisposalUnitPrefabSetup adding container, unit, controller, power draw (a MachinePowerConsumer subclass that adds nothing to examine) and lamp view to DisposalBin.prefab, and making the Trash Bag item"
    status: completed
  - id: map-docs
    content: "blind: disposal system map (and the panel in the machine-interface map): unit lifecycle, pitfalls found during the build"
    status: completed
  - id: wire-prefab
    content: "rig: run the recipe, add the narration and examine keys to the Examine table, SS3D → Data → Rebuild All UI Catalogs, commit the assets (Protocol-Bump: yes)"
    status: completed
  - id: playmode
    content: "rig: PlayMode DisposalUnitScenarios (category Disposal): insert, verbs and window, eject, tagged routing, auto flush, air taken and released, no-pipe and open-end toss, refusals, HUD drag-in, destroy with contents, climb in, ride and come out, cut under a rider, thrown in, bag emptied"
    status: completed
  - id: mppm
    content: "rig: mppm:disposal-unit (mppm/disposal-unit-host.txt and -client.txt, own step class): a remote client inserts, sees the line, lamps and examine, works the window and ejects, climbs in, rides and comes out; a late joiner sees the same state"
    status: pending
  - id: visual
    content: "rig: lamps lit and dark, and the window, on screen; set the lamp offsets"
    status: pending
---

# Disposal unit

## 1. Implements

- Milestone: linked from the **Janitor** slice ([mvp2-full-shift.md](../milestones/mvp2-full-shift.md) JAN), whose trash bag (JAN4) empties into this unit. The unit has no catalog row or slice of its own; no status or gate changes.
- Design: [disposal.md](../design/disposal.md) §2 to §9; [cleaning.md](../design/cleaning.md) §5; [electricity.md](../design/electricity.md) §4; [inventory-storage.md](../design/inventory-storage.md) §4, §8; [action-messages.md](../design/action-messages.md) §2 to §4; [main-hud.md](../design/main-hud.md) §4, §7; [vision.md](../design/vision.md) §3.
- Deviations from design: none.

## 2. Starting state

- `Systems/Furniture/DisposalBin.cs` sends a held item into the pipes at once (`DisposalSubSystem.TryEnterNetwork`, one `DisposalCapsule` per item) and cycles a department tag. No container, state, window or power.
- `DisposalBin.prefab` carries the bin, animator and lid meshes; authored maps and DMM imports all place this one prefab.
- Pipes, routing by tag, cut-spill and the outlet's grace and eject work and are kept.
- `UI/MachineInterface` supplies the window: controller, snapshot, binder, catalog.
- `Systems/Entities/Humanoid/Body` has seats (`ISeat`, `SeatRegistry`, `BodySeating`), the model for getting into the unit.

## 3. Owner questions

All answered by the owner on 2026-12-16.

| # | Question | Answer | Todos |
|---|---|---|---|
| Q1 | Should the unit move real air, as /tg/'s does? | Yes. | unit-rules, batch-flush |
| Q2 | What does a flush do when the pipe reaches no outlet? | What /tg/ does: carry it to the pipe's open end. | batch-flush |
| Q3 | How does the status lamp show "pressurizing" without relying on colour? | The planner's call: blinks amber while pressurizing, steady green when ready. | feedback, visual |
| Q4 | Are bodies, throwing items in and emptying a trash bag part of this? | Yes: getting in works like the seats do, with sounds and everything as in /tg/, and things really travel the tubes. | riding, thrown-and-bag |

## 4. Design changes

| Change | Source | Where |
|---|---|---|
| Revised: the unit holds its contents and flushes under pressure, replacing "flushes away at once, no pressure cycle". No owner decision was recorded for the old line. | /tg/ `code/modules/recycling/disposal/bin.dm` (`process`, `flush`) | `disposal.md` §2 |
| Added: riding the pipes, replacing the deferred player travel | Owner, 2026-12-16; `bin.dm` (`stuff_mob_in`), `holder.dm`, `outlet.dm` | `disposal.md` §8, §12, `atmospherics.md` |
| Added: eject, window, three lamps, lid movement, air and power, thrown in, open ends, what the ID lock covers | `bin.dm` (`ui_act`, `update_overlays`, `trunk_check`), `holder.dm` (`start`), `tgui/packages/tgui/interfaces/DisposalUnit.tsx` | `disposal.md` §2, §7, §9, §10, §11 |
| A disposal unit draws power and works without it | `bin.dm` (`use_power`, `process`) | `electricity.md` §4 |
| A bag empties into the unit, not down the pipe | follows from the first row | `cleaning.md` §5 |

## 5. Decision log

`bin.dm`, `holder.dm`, `outlet.dm` and `eject.dm` are in /tg/'s `code/modules/recycling/disposal/`.

| # | Decision | Tag | Source |
|---|---|---|---|
| 1 | Scope is the unit, riding, throwing in and the trash bag, plus what a batch needs of the outlet; not the tagging fix, pipe sorting, building it with tools, or an authored locked variant | SS3D | owner, 2026-12-16 |
| 2 | Contents are held and flushed under pressure | tg | `bin.dm` `process` |
| 3 | Any item up to Huge goes in, full bags and armed explosives included | tg | `bin.dm` `item_interaction` |
| 4 | No capacity limit in play; the container grid is sized never to fill | tg | `bin.dm` `place_item_in_disposal` |
| 5 | Items go in by using them on the unit or by dragging one onto it from the HUD | SS3D | `disposal.md` §2 |
| 6 | Bags go in whole; harm intent swings instead | tg | `bin.dm` `place_item_in_disposal`, `item_interaction` |
| 7 | A click with a held item always inserts or says why not (too big, can't let go, no access); an empty hand opens | SS3D | `action-messages.md` §3 |
| 8 | Eject is the only way back short of destroying the unit; anyone in reach | tg | `bin.dm` `ui_act` |
| 9 | Ejected items are set on the floor on the presser's side, not thrown; a solid 3D unit can't share their tile | adaptation | `bin.dm` `eject`, `eject.dm` `pipe_eject` |
| 10 | Window: state, pressure, handle, eject, pump; no contents list, no ID step | tg | `tgui/packages/tgui/interfaces/DisposalUnit.tsx` |
| 11 | The window closes when its viewer can't reach or use their hand: /tg/ only disables it, but here a machine screen replaces the HUD | adaptation | `code/modules/tgui/states.dm` `shared_ui_interaction`; `main-hud.md` §4 |
| 12 | Controls recheck reach and hands; handle and pump send a wanted state, not a toggle | SS3D | `systems/machine-interface.md`, as the vending machine does |
| 13 | States are Ready, Pressurizing and Off from one charging flag; a flush always sets it again; pump On does nothing on a Ready unit; a unit with no pipe starts Off | tg | `bin.dm` `process`, `flush`, `trunk_check` |
| 14 | The handle stays engaged until ready, can be disengaged, and flushes an empty unit | tg | `bin.dm` `ui_act`, `process` |
| 15 | Auto-flush check every 60 s when loaded and ready; a flush takes 1.5 s; late items go along | tg | `bin.dm` `flush_every_ticks`, `flush`; `code/controllers/subsystem/machines.dm` |
| 16 | 88 s from empty to ready; mapped units start ready | tg | `bin.dm` `process`, `post_machine_initialize` |
| 17 | The unit takes real air from its tile and the flush releases it where it ends | tg | `bin.dm` `process`, `holder.dm` `vent_gas`; owner, 2026-12-16 |
| 18 | Draws 0.05 kW idle and 0.1 kW charging (what happens without power: 44) | tg | `bin.dm` `use_power`, `process` |
| 19 | Three lamps: status (amber, green, dark), contents, handle | tg | `bin.dm` `update_overlays` |
| 20 | The status lamp blinks while pressurizing (Q4) | taste | `vision.md` §3 |
| 21 | Lamps sit on top of the unit, status lamp largest, so every camera side reads them | adaptation | `vision.md` §3; `bin.dm` `update_overlays` |
| 22 | The lids play for a flush only; putting something in or out is a rustle | taste | owner, 2026-12-16 |
| 23 | With no pipe, a flush tosses the contents in random directions | tg | `holder.dm` `start`; `bin.dm` `expel`; `eject.dm` `pipe_eject` |
| 24 | With a pipe but no reachable outlet, contents go to the nearest open end and are thrown out there; pipes here have no direction, so \"nearest\" stands for /tg/'s \"follow the pipe\" | adaptation | `pipe.dm` `expel`; owner, 2026-12-16 |
| 25 | One capsule per item, each to its own tag; one flush sound | SS3D | `disposal.md` §4, §5 |
| 26 | The outlet tosses arrivals a short way forward | tg | `outlet.dm` `expel_holder` |
| 27 | A little jitter per item, because solid 3D items can't stack on one point as /tg/'s do | adaptation | `outlet.dm` `expel_holder`; `eject.dm` `pipe_eject` |
| 28 | The access gate covers putting in and taking out, as a locker's does; not handle or pump | SS3D | `disposal.md` §2, `inventory-storage.md` §8 |
| 29 | Destroying the unit drops the contents; a Map Editor delete removes them with it | SS3D | `ReleaseForDestruction`, `PlacedTileObject` teardown |
| 30 | Contents are saved; charging, handle and pressure are not (loads ready). Old saves load an empty unit, so no schema bump | SS3D | `AttachedContainer` `_saveContents` |
| 31 | New `DisposalUnit` behaviour; `DisposalBin` keeps offering Dispose and Tag; the panel controller offers only Open | SS3D | [agent-first composition](../architecture/2026-07_agent-first-composition.md) |
| 32 | Wired by a tier-B recipe; every placed unit changes, delivery chutes mapped onto it included | SS3D | agent-first composition |
| 33 | Insert, handle, eject and pump are narrated to onlookers | SS3D | `action-messages.md` §2, §4 |
| 34 | A rider is held like a sitter is: a registry every peer reads, the server moving the body, leaving by holding run; moving also leaves | SS3D | owner, 2026-12-16; `ISeat` |
| 35 | Climb in takes 2 s; a dragged body is put in the same way; a shove that would knock down against a unit puts them in | tg | `bin.dm` `stuff_mob_in`, `trash_living` |
| 36 | Riders cannot leave during a flush or in the pipes; trying in the pipes clangs, at most once a second | tg | `holder.dm` `relaymove` |
| 37 | Nothing outside the pipe harms a rider, and they breathe nothing from the tiles they cross | adaptation | `disposal.md` §8 |
| 38 | Riders carry no tag and go to the main outlet, or the open end | tg | `holder.dm` |
| 39 | A thrown item drops in 3 times in 4, else bounces off | tg | `bin.dm` `hitby` |
| 40 | No struggling free of a pipe: nothing stops in one here | adaptation | `holder.dm` `container_resist_act` |
| 41 | The outlet's buzz and hiss and the pipe clang are /tg/'s own sounds | tg | `outlet.dm`, `holder.dm`; owner, 2026-12-16 |
| 42 | A pulled handle flushes 3.5 s after the unit is ready, and can be lifted in that time | SS3D | owner, 2026-12-16; /tg/ takes up to one machine tick |
| 43 | Loads and riders travel about 20 tiles a second | tg | `holder.dm`; owner, 2026-12-16 |
| 44 | Without power the pump stops, the window and status lamps go dark; a pulled handle and the self-flush still work. The window's handle and Eject do nothing, as /tg/'s bin has no `INTERACT_MACHINE_OFFLINE` | tg | `bin.dm` `process`, `update_overlays`; review of RE-SS3D/SS3D#1863 and #1864 |
| 45 | A stow is a reason the movement step reads; nothing outside the step writes a stowed body's root or walking controller | SS3D | `body-network.md`, TECH_DEBT §1.40; same review |
| 46 | An outlet removed with a load waiting throws it out at once | SS3D | as a unit does with its riders; same review |

## 6. Phases

**Blind** (no Unity), in order: unit-rules → unit-behaviour → batch-flush → panel → feedback → riding → thrown-and-bag → recipe → map-docs.

**Rig** (one Unity visit): wire-prefab → playmode → mppm → visual.

Trailers: `Protocol-Bump: yes` on the commit that adds the network behaviours; `Version-Bump: minor` and the disposal map's `Verified` stamp on the last commit, once the rig checks pass.

## 7. Done when

| Check | Lane, tier | Todos |
|---|---|---|
| A held item goes in and stays, by click or HUD drag; onlookers get a line | rig, PlayMode and MPPM | unit-behaviour, feedback, playmode, mppm |
| Pressure, handle, auto-flush, pump-off and no-air timings match /tg/ | blind, EditMode | unit-rules |
| Handle flush sends each item to its tagged or main outlet; a loaded ready unit flushes within 60 s | rig, PlayMode | batch-flush, playmode |
| Eject returns everything, apart and on the floor, also during a flush | rig, PlayMode | unit-behaviour, playmode |
| Charging takes air from the tile and the exit tile gets it; none builds in vacuum | blind and rig | unit-rules, batch-flush, playmode |
| A flush with no pipe or no outlet throws the contents out, at the unit or the open end | rig, PlayMode | batch-flush, playmode |
| A rider climbs in, is hidden and helpless, travels, comes out of the outlet unharmed; a cut releases them | rig, PlayMode and MPPM | riding, playmode, mppm |
| A thrown item can drop in; a trash bag empties into the unit | rig, PlayMode | thrown-and-bag, playmode |
| Radial lists Dispose, Tag and Open once each with a held item; a refused insert says why | rig, PlayMode | unit-behaviour, panel, playmode |
| Walking off or being knocked down closes the window | rig, PlayMode | panel, playmode |
| Destroyed unit drops contents; save and load keeps them | rig, PlayMode | unit-behaviour, playmode |
| A remote client and a late joiner see lamps, examine and window state | rig, MPPM | unit-behaviour, panel, mppm |
| Lamps read in a lit and a dark room | rig, visual | feedback, visual |

## 8. Risks

| Risk | Early sign |
|---|---|
| Contents on a tile object don't restore or reach late joiners | Save round trip and late-join checks, run first in the rig visit |
| Tossed items pass through walls or land outside the outlet's claim radius | PlayMode flush of 20 items at an outlet against a wall |
| The new power consumer upsets APC load or asset audits | EditMode and AssetAudit runs right after wiring |
| The unit and the panel controller offer verbs twice | The radial check above |
| Crew expect the old instant flush and think the unit is broken | A playtest where people walk off puzzled; lamps and narration are the answer |
| A rider is left hidden, frozen or falling through the floor after an odd exit (death, cut, destroyed unit, despawn) | PlayMode releases by every path; a visible, walking body after each |
| Moving a rider along the route fights owner movement prediction | The MPPM remote client rides first |

## Implementation notes (2026-12-16)

- **`mppm:disposal-unit` passed** (2026-12-16, before the handle countdown and pipe speed changed): the remote client inserts, ejects through the window, climbs in and rides to the far end. Still unchecked: a late joiner (no step), the line, lamps and examine as the client sees them, and the lamps in a dark room.
- **PlayMode covers less than the todo listed:** tagged routing stays with the EditMode pipe tests, and the refusal lines have no case that current content reaches (no locked unit, nothing too big).
- **A thrown item enters on the frame after it reaches the mouth:** a container can't take an item inside a physics callback.
- **The Trash Bag is the art's model**, showing its empty shape; the model's fuller shapes are not used yet. The outlet's buzz and hiss and the pipe clang are /tg/'s own, credited in `Assets/Art/Sound/ATTRIBUTIONS.md`.

---
name: Disposal unit
overview: Turn the placeholder bin into /tg/'s disposal unit. It holds what goes in, builds pressure, flushes by handle or by itself, has a window with eject and a pump switch, and shows its state on three lamps.
todos:
  - id: unit-rules
    content: "blind: DisposalUnitRules (plain C#, Systems/Furniture/Disposal), taking elapsed seconds: /tg/'s charging, full and handle state; pressure curve (the gap shrinks by a tenth every 2 s, ready 88 s from empty), only where the tile has 5 kPa; auto-flush check every 60 s; 1.5 s flush; a large step passes through full, auto-flush check and flush in order; EditMode DisposalUnitRulesTests"
    status: pending
  - id: unit-behaviour
    content: "blind: DisposalUnit NetworkBehaviour ticked by DisposalSubSystem, contents in an AttachedContainer (hidden, no UI, Huge, grid too large to fill, saved), one SyncVar flags byte (charging, full, handle, occupied), insert and eject (floor beside the presser, spread), access gate on both; a public ServerAdvance(seconds) as the tick entry point; DisposalDropInInteraction is viable with any held item, keeps it in hand on refusal and says why in a private line; an IItemDropReceiver in Systems/Inventory so a HUD drag released on the unit inserts too (keeping the container, reach and line-of-sight checks, skipping only the floor-angle test); power draw 0.05 kW idle, 0.1 kW charging, with no power line on examine"
    status: pending
  - id: batch-flush
    content: "blind: DisposalSubSystem sends a unit's contents as one capsule per item, each to its own tag, with one flush sound; no pipe or no reachable outlet tosses them out at the unit (Item.ServerLaunch), released clear of its collider; DisposalOutlet's spit becomes a short forward toss with a little jitter, landing inside its 2.5 m claim radius; EditMode in DisposalPipeTests"
    status: pending
  - id: panel
    content: "blind: machine screen (ids, snapshot and serializer, view model, mapper, binder, UXML/USS, optimistic handler) and DisposalUnitInterfaceController offering only Open at priority 30 (OpenMachineInterfaceInteraction takes a priority), ScreenPowered always true; controls recheck reach, Hand.CanUseHand and, for eject, access; the window closes when its viewer fails reach or CanUseHand; EditMode mapper and serializer round trip"
    status: pending
  - id: feedback
    content: "blind: narration for insert, handle, eject and pump and the refusal lines; examine lines (state, contents, handle); lamp view reading the flags byte, with an AtmosRunningGlow.Create overload for a position and size on top of the unit; lid clip on insert, eject and flush"
    status: pending
  - id: recipe
    content: "blind: tier-B recipe DisposalUnitPrefabSetup adding container, unit, controller, power draw (a MachinePowerConsumer subclass that adds nothing to examine) and lamp view to DisposalBin.prefab"
    status: pending
  - id: map-docs
    content: "blind: disposal system map (and the panel in the machine-interface map): unit lifecycle, pitfalls found during the build"
    status: pending
  - id: wire-prefab
    content: "rig: run the recipe, add the narration and examine keys to the Examine table, SS3D → Data → Rebuild All UI Catalogs, commit the assets (Protocol-Bump: yes)"
    status: pending
  - id: playmode
    content: "rig: PlayMode DisposalUnitScenarios (category Disposal): insert, verbs and window, eject, tagged routing, auto flush, vacuum, no-pipe toss, refusals, HUD drag-in, destroy with contents, save round trip"
    status: pending
  - id: mppm
    content: "rig: mppm:disposal-unit (mppm/disposal-unit-host.txt and -client.txt, own step class): a remote client inserts, sees the line, lamps and examine, works the window and ejects; a late joiner sees the same state"
    status: pending
  - id: visual
    content: "rig: lamps lit and dark, and the window, on screen; set the lamp offsets"
    status: pending
---

# Disposal unit

## 1. Implements

- Milestone: linked from the **Janitor** slice ([mvp2-full-shift.md](../milestones/mvp2-full-shift.md) JAN), whose trash bag empties into this unit. The unit has no catalog row or slice of its own; no status or gate changes.
- Design: [disposal.md](../design/disposal.md) §2, §4, §5, §7, §9; [electricity.md](../design/electricity.md) §4; [inventory-storage.md](../design/inventory-storage.md) §4, §8; [action-messages.md](../design/action-messages.md) §2 to §4; [main-hud.md](../design/main-hud.md) §4; [vision.md](../design/vision.md) §3.
- Deviations from design: none. Emptying a trash bag into the unit (§2, catalog JAN4) stays unbuilt.

## 2. Starting state

- `Systems/Furniture/DisposalBin.cs` sends a held item into the pipes at once (`DisposalSubSystem.TryEnterNetwork`, one `DisposalCapsule` per item) and cycles a department tag. No container, state, window or power.
- `DisposalBin.prefab` carries the bin, animator and lid meshes; authored maps and DMM imports all place this one prefab.
- Pipes, routing by tag, cut-spill and the outlet's grace and eject work and are kept.
- `UI/MachineInterface` supplies the window: controller, snapshot, binder, catalog.

## 3. Owner questions

None blocks the build.

| # | Question | The build follows | Todos |
|---|---|---|---|
| Q1 | Should the unit move real air, as /tg/'s does? | No. It only needs air around it to build pressure. Players see no difference. Real gas means every flush, cut pipe and destroyed unit carries a gas mix. | unit-rules, batch-flush |
| Q2 | Are bodies, throwing items in and emptying a trash bag part of this? | No. Bodies need stuffing and escape verbs (`disposal.md` §8), the bag is JAN4, throwing in needs an impact hook we don't have. | unit-behaviour |
| Q3 | What does a flush do when the pipe reaches no outlet? /tg/ carries it to the pipe's open end. | It tosses the contents out at the unit, as a unit with no pipe does. Carrying to an open end needs directional pipes. | batch-flush |
| Q4 | How does the status lamp show "pressurizing" without relying on colour? | It blinks amber while pressurizing and is steady green when ready. | feedback, visual |

## 4. Design changes

| Change | Source | Where |
|---|---|---|
| Revised: the unit holds its contents and flushes under pressure, replacing "flushes away at once, no pressure cycle". No owner decision was recorded for the old line. | /tg/ `code/modules/recycling/disposal/bin.dm` (`process`, `flush`) | `disposal.md` §2 |
| Added: eject, window, three lamps, lid movement, air and power, tossing out with nowhere to go, what the ID lock covers | `bin.dm` (`ui_act`, `update_overlays`, `trunk_check`), `holder.dm` (`start`), `tgui/packages/tgui/interfaces/DisposalUnit.tsx` | `disposal.md` §2, §7, §9, §10, §11 |
| A disposal unit draws power and works without it | `bin.dm` (`use_power`, `process`) | `electricity.md` §4 |
| A bag empties into the unit, not down the pipe | follows from the first row | `cleaning.md` §5 |

## 5. Decision log

`bin.dm`, `holder.dm`, `outlet.dm` and `eject.dm` are in /tg/'s `code/modules/recycling/disposal/`.

| # | Decision | Tag | Source |
|---|---|---|---|
| 1 | Scope is the unit, plus the outlet toss a batch needs; not the tagging fix, pipe sorting, player transit, building it with tools, or an authored locked variant (Q2) | taste | the request |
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
| 17 | Air must be present, none is moved (Q1); `disposal.md` §2 states why | taste | against `bin.dm` `process` |
| 18 | Draws 0.05 kW idle and 0.1 kW charging, never gated, window stays lit, never reads unpowered | tg | `bin.dm` `use_power`, `process`; `code/modules/power/power.dm` `powered` |
| 19 | Three lamps: status (amber, green, dark), contents, handle | tg | `bin.dm` `update_overlays` |
| 20 | The status lamp blinks while pressurizing (Q4) | taste | `vision.md` §3 |
| 21 | Lamps sit on top of the unit, status lamp largest, so every camera side reads them | adaptation | `vision.md` §3; `bin.dm` `update_overlays` |
| 22 | The lids play on insert, eject and flush | tg | `bin.dm` `flushAnimation` |
| 23 | With no pipe, a flush tosses the contents in random directions | tg | `holder.dm` `start`; `bin.dm` `expel`; `eject.dm` `pipe_eject` |
| 24 | With a pipe but no reachable outlet, the same toss (Q3) | taste | `holder.dm` |
| 25 | One capsule per item, each to its own tag; one flush sound | SS3D | `disposal.md` §4, §5 |
| 26 | The outlet tosses arrivals a short way forward | tg | `outlet.dm` `expel_holder` |
| 27 | A little jitter per item, because solid 3D items can't stack on one point as /tg/'s do | adaptation | `outlet.dm` `expel_holder`; `eject.dm` `pipe_eject` |
| 28 | The access gate covers putting in and taking out, as a locker's does; not handle or pump | SS3D | `disposal.md` §2, `inventory-storage.md` §8 |
| 29 | Destroying the unit drops the contents; a Map Editor delete removes them with it | SS3D | `ReleaseForDestruction`, `PlacedTileObject` teardown |
| 30 | Contents are saved; charging, handle and pressure are not (loads ready). Old saves load an empty unit, so no schema bump | SS3D | `AttachedContainer` `_saveContents` |
| 31 | New `DisposalUnit` behaviour; `DisposalBin` keeps offering Dispose and Tag; the panel controller offers only Open | SS3D | [agent-first composition](../architecture/2026-07_agent-first-composition.md) |
| 32 | Wired by a tier-B recipe; every placed unit changes, delivery chutes mapped onto it included | SS3D | agent-first composition |
| 33 | Insert, handle, eject and pump are narrated to onlookers | SS3D | `action-messages.md` §2, §4 |

## 6. Phases

**Blind** (no Unity), in order: unit-rules → unit-behaviour → batch-flush → panel → feedback → recipe → map-docs.

**Rig** (one Unity visit): wire-prefab → playmode → mppm → visual.

Trailers: `Protocol-Bump: yes` on the wiring commit; `Version-Bump: minor` and the disposal map's `Verified` stamp on the last commit, once the rig checks pass.

## 7. Done when

| Check | Lane, tier | Todos |
|---|---|---|
| A held item goes in and stays, by click or HUD drag; onlookers get a line | rig, PlayMode and MPPM | unit-behaviour, feedback, playmode, mppm |
| Pressure, handle, auto-flush, pump-off and no-air timings match /tg/ | blind, EditMode | unit-rules |
| Handle flush sends each item to its tagged or main outlet; a loaded ready unit flushes within 60 s | rig, PlayMode | batch-flush, playmode |
| Eject returns everything, apart and on the floor, also during a flush | rig, PlayMode | unit-behaviour, playmode |
| No charge in vacuum; a flush with no outlet tosses the contents out | rig, PlayMode | unit-rules, batch-flush, playmode |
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

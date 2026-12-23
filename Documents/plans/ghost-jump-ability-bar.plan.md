---
name: Ghost jump and the ability bar
overview: A reusable ability bar on the HUD (one row of key-bound slots, hidden when empty) and its first ability, a ghost's jump to a player from a server-sent list; drawn in the UI bible first, ported after the owner approves the card
todos:
  - id: bible-cards
    content: "blind — UI bible: PENDING card + GAMEPLAY_SURFACES entries `ability-bar` and `ghost-jump` (fresh, status drawn) in gameplay/new.js + new.css over tokens.css: bar with 1 slot (available, active), on a ghost frame and above the living hands strip; picker panel (groups, rows, search, empty line, 'Jumped to X' / 'X is no longer there' lines); ss13.js comparison entry from /tg/ action buttons + orbit menu"
    status: completed
  - id: ability-core
    content: "blind — Systems/Abilities/: AbilityDefinition ScriptableObject (id, name, description, icon), IAbilitySource, AbilitySubSystem (client: gathers sources on the local controlled entity, raises AbilitiesChanged, follows local entity changes and round end); slot model (fixed grant order, slots 1–9, hidden when empty, active flag); no UI reference"
    status: completed
  - id: jump-rules
    content: "blind — Systems/Entities/Observing/GhostJumpRules (static): CanUse(caller owns ghost && ObserveRules.StationLoaded), BuildRoster(alive incl. Downed/crit, _corpses skipping null/despawned, ghosts; dedupe by ObjectId, live state wins; antag group only while !RespawnEnabled), IsValidTarget, landing = root + GhostHoverHeight; GhostJumpLimiter: 4 requests/s per NetworkConnection over roster + jump, cleared on disconnect; GhostJumpCommand calls the same rules"
    status: completed
  - id: jump-network
    content: "blind — GhostJumpAbility : NetworkBehaviour + IAbilitySource: owner-only ServerRpc RequestRoster → TargetRpc roster (GhostRosterEntry struct: ObjectId, name, job, group, department) to the caller only; owner-only ServerRpc Jump(int objectId) → re-check rules, limiter, ServerTeleport; result line via TargetRpc; client GhostRosterClient.ReceivedCount for tests. Commit trailer Protocol-Bump: yes"
    status: completed
  - id: ability-input
    content: "blind — Controls.inputactions: new Abilities map, Ability 1–9 bound to digits 1–9; routed through InputSubSystem/InputArbiter, listed in keybind settings, off under InputTextEntryScope and while MapEditorSubSystem.IsActive"
    status: completed
  - id: editmode-tests
    content: "blind — EditMode: GhostJumpRulesTests (CanUse incl. warmup + living caller, groups/order, antag gate on RespawnEnabled, destroyed corpse skipped and refused, self refused, dedupe) , GhostJumpLimiterTests (5th in a second dropped, allowed after 1 s, disconnect clears), AbilitySlotModelTests (order, hidden when empty, key labels, active)"
    status: completed
  - id: docs-blind
    content: "blind — new system map abilities.md (sources, IAbilitySource seam for server-granted role abilities = not built, the respawn-gated antag rule (observer.md §3)); entities map + ui-shell map rows; architecture INDEX row"
    status: completed
  - id: prefab-recipe
    content: "rig — tier-B recipe (static Wire on the entities Run All aggregator): GhostJumpAbility + its AbilityDefinition (lorc/teleport.svg) on Ghost.prefab; no YAML edits"
    status: completed
  - id: ui-port
    content: "rig, after the owner looks at the bible card — AbilityBar.uss on ui-tokens.uss (as built: both views build their tree in C#, AbilityBarView and GhostJumpPickerView; no UXML) via UiCatalogBuilderKit; AbilityBarView (UiLayer.Hud) hides on MachineInterfaceSubSystem.InterfaceOpened, MapEditorSubSystem.EditorOpened, InputContext.Menu; picker non-modal, search field opens InputTextEntryScope on focus, no autofocus, Escape blurs then closes, square input; RespawnPrompt bottom offset moved clear of the bar (as built: its 120 px already clears the bar, so it did not move; the open picker covers it until it closes)"
    status: completed
  - id: scenario
    content: "rig — scenarios:GhostJump beside RespawnScenarios: kill → ghost → roster has target → jump lands within 1.5 m; ghostjump from a living body errors; stale (despawned) id refused; warmup observer gets the empty roster"
    status: completed
  - id: mppm
    content: "rig — mppm:ghost-jump: remote client dies, requests roster ×3, jumps to the host's body, position holds 2 s on owner and server; living client's GhostRosterClient.ReceivedCount == 0; log hitch telemetry of the jump. The blocker, RE-SS3D/SS3D#1669, was closed 2026-12-14; the step needs a rerun"
    status: in_progress
  - id: visual-and-docs
    content: "rig — validate.sh visual for the bar + picker; bible card status → built, PENDING card removed; update-system-docs (U37 SS3D column, maps Verified)"
    status: completed
isProject: false
---

# Ghost jump and the ability bar

## Implements

- Catalog row **U37** ([expected-content.md](../milestones/expected-content.md)), added by this plan and built on the owner's word (2026-12-07). Slice: [round-story.md](../milestones/round-story.md) R8.
- [observer.md](../design/observer.md) §3: the new **Jump to a player** bullet and the ability bar in the ghost's permanent chrome.
- [main-hud.md](../design/main-hud.md) §8a **Ability bar** (new) and its §4 row; §13 no longer rules the bar out.
- Owner, 2026-12-07: "Let's work on a new feature: ghost teleport to player … any kind of ability requires some kind of re-usable ability bar and be inline with the UI bible."
- Deviates from nothing. Follow-lock (observer.md §3, deferred by §9) stays deferred: this is /tg/'s one-shot `jumptomob`, not `ManualFollow`.

## Starting state

- Ghosts exist through death or the lobby's Observe, including during warmup (`EntitySubSystem.Observer.cs`, `ObserveRules.StationLoaded`). They're invisible to the living (`GhostObserverCondition`).
- The only jump is the `ghostjump [target]` console command (`IngameConsoleSystem/Commands/GhostJumpCommand.cs`) → `HumanoidGhostController.ServerTeleport` (server write + TargetRpc to the owner). It's never been checked from a remote client.
- No ability or action bar exists. The only ghost HUD element is `RespawnPrompt` (inline-styled, `UiLayer.Hud`). `MainHudSubSystem` (1,780 lines) hides the whole main HUD for a ghost.
- Every client observes every `Human` (no grid condition on `Human.prefab`). Digits 1–9 are unbound in `Controls.inputactions`; the map editor uses 1–5 inside its own view.
- The UI bible has a drawn-only `ghost` card (dead chat and nearby count) and no ability bar.

## Owner questions

Answered by the owner on 2026-12-07:

1. **Gate for U37:** "doesn't matter, we'll build it now". The work starts now.
2. **Bar placement:** agreed. One row, bottom-centre, directly above the hands + gear strip; a ghost sees it at the strip's height. The bible card still gets the owner's look before `ui-port`, as the bible's pending flow requires.
3. **Antagonists marked for ghosts only while respawn is off:** yes. Now in observer.md §3.
4. **Internals and Magboots onto the bar:** later, in their own PR.
5. **Respawn as a bar ability:** no. It stays a prompt and moves up out of the bar's way.
6. **Smaller calls**, followed unless overridden:
   - mindless dummies and points of interest are left off the list (`jump-rules`);
   - the search field has no autofocus (`ui-port`);
   - the rate limit is 4 requests per second (`jump-rules`);
   - slot order is fixed (`ability-core`);
   - only the available and active states ship (`ability-core`).

## Design changes

| Rule | Source | Doc and section |
|---|---|---|
| Ghosts see antagonists marked only while respawn is off | Owner 2026-12-07; /tg/ `orbit.dm` `get_antag_data` | observer.md §3 |
| Every ability goes on one reusable bar, hidden when empty, with per-slot keys Ability 1–9 | Owner 2026-12-07; /tg/ `code/datums/actions/action.dm`, `code/_onclick/hud/ghost.dm`; SS14 `Resources/keybinds.yml` `Hotbar1`–`9` | main-hud.md §8a (new), §4 row; §13 line removed |
| A ghost jumps to a player from a list: the living, player corpses, other ghosts | Owner 2026-12-07; /tg/ `code/modules/mob/dead/observer/observer.dm` `jumptomob`, `orbit.dm` `ui_static_data` | observer.md §3 |
| The ability bar is part of the ghost's permanent chrome | Owner 2026-12-07 | observer.md §3 |

## Decision log

| # | Decision | Tag | Source |
|---|---|---|---|
| 1 | U37 gate: build now | SS3D | owner 2026-12-07 |
| 2 | One-shot jump; follow-lock stays a later pass | tg | `observer.dm` `jumptomob` vs `ManualFollow` |
| 3 | The ability bar overrides main-hud §13 and is added to observer §3 chrome | SS3D | owner 2026-12-07; /tg/ `action.dm`, `hud/ghost.dm` |
| 4 | Ability = a verb granted by what you control or carry; this pass ships only the ghost jump | tg + taste | /tg/ `code/datums/actions/item_action.dm` |
| 5 | Bar placement: bottom-centre above the strip, the same for ghost and living | SS3D | owner 2026-12-07 |
| 6 | Bar hidden when empty | SS3D | main-hud.md §1 rule 3 |
| 7 | States: available and active only; no unavailable, cooldown or charges yet | taste | /tg/ `cooldown_action.dm` (deferred) |
| 8 | Fixed slot order, no drag | taste | /tg/ `action_group.dm` (deferred) |
| 9 | Per-slot keys Ability 1–9, rebindable, off under text entry and the map editor | SS14 | `Resources/keybinds.yml` `Hotbar0`–`9` |
| 10 | Picker: a non-modal list on the Hud layer; the ghost keeps flying; closes on pick, Escape or the key | tg | `orbit.dm` (non-modal tgui window) |
| 11 | Groups: Alive (incl. Downed and critical), Dead (player corpses), Ghosts; no npcs or points of interest. A dead player is one row, their body; their ghost only once the body is gone (owner 2026-12-07, after the hand test: /tg/ lists both and the list doubled) | tg + taste + owner | `orbit.dm` `ui_static_data` |
| 12 | Antagonist group and Operative tag only while `RespawnEnabled` is false | SS3D + tg | owner 2026-12-07; `orbit.dm` `get_antag_data`; `NukeOpsProfile.cs:95` |
| 13 | Rows show character name, job, status tag and department colour; an observer shows by account; groups alphabetical, with search | tg | `Orbit/OrbitSearchBar.tsx`; observer.md §4 naming |
| 14 | Only players are listed; the station spawn stays on `ghostjump` | taste | — |
| 15 | Snapshot on open, refreshed on reopen; the server re-checks on pick | tg | `orbit.dm` `refresh`; `jumptomob` `is_valid_poi` |
| 16 | Land at the target's root + `GhostHoverHeight` (the server aligns the root to the hips while ragdolled) | tg + SS3D | `abstract_move(get_turf())`; `Ragdoll.cs:505–513`; `GhostJumpCommand` |
| 17 | Instant cut plus a momentary "Jumped to X" line | tg + taste | `abstract_move` |
| 18 | Usable by a ghost's owner while `ObserveRules.StationLoaded` (warmup included); the empty list says "Nobody to jump to yet" | SS3D | `EntitySubSystem.Observer.cs:22` |
| 19 | RespawnPrompt stays separate; `ghostjump` shares `GhostJumpRules` | taste | observer.md §5a |
| 20 | Abilities come from components (`IAbilitySource`) on the client; the server validates each use; role-granted abilities are a named, unbuilt seam | adaptation | /tg/ `innate_action.dm` grants server-side |
| 21 | `AbilityDefinition` SO + component, added to Ghost.prefab by a tier-B recipe | SS3D | agent-first composition; editor tooling tiers |
| 22 | Owner-only ServerRpc on `GhostJumpAbility` with the target ObjectId; server checks ghost ownership, StationLoaded, target validity, not self, limiter | SS3D | AGENTS.md networking rules |
| 23 | Roster built on the server, sent by TargetRpc to the requesting ghost only | SS3D | observer.md §1; entities Pitfalls |
| 24 | Whether `ServerTeleport` holds for a remote client is unproven; MPPM proves it | low-confidence | `HumanoidGhostController.ServerTeleport` |
| 25 | The bar follows the local entity; hides on machine UI, map editor and Menu context via their public events; MainHud untouched | SS3D + taste | `MainHudSubSystem.cs` 958–1058 |
| 26 | New Abilities input map through InputSubSystem, listed in keybinds | SS3D | `InputSubSystem.Keybinds` |
| 27 | Drawn in the bible first; the port waits for owner approval; the branch is pushed, not merged | SS3D | ui-bible README (pending flow, fresh screens) |
| 28 | Test tiers as in **Done when** | SS3D | testing philosophy |
| 29 | Admin tools reuse nothing pre-built; the roster entry is a struct | taste | admin-tools.md §4 |
| 30 | `Protocol-Bump: yes` on the RPC commit | SS3D | 2026-10_game-versioning.md |
| 31 | The Dead group = `_corpses`, skipping null or despawned entries; dedupe by ObjectId with live state winning; a respawned player may show twice | SS3D + tg | `EntitySubSystem.Respawn.cs:71,133,198`; observer.md §6 |
| 32 | A target who died since the snapshot is still jumped to (same body object); "no longer there" means despawned | tg | `is_valid_poi` |
| 33 | Search field: `InputTextEntryScope` on focus, no autofocus, first Escape blurs, square input | taste + SS3D | ui-shell Pitfalls |
| 34 | Negative tests: rules in EditMode, the `ghostjump` living path in the scenario, a roster receive counter in MPPM | SS3D | testing philosophy |
| 35 | Hide signals: `InterfaceOpened`/`Closed`, `EditorOpened`/`Closed`, `InputArbiter.ContextsChanged` + `IsPushed(Menu)` | SS3D | — |
| 36 | Icons: `lorc/teleport.svg` for the slot; the bible's heart, skull and ghost glyphs for status | SS3D | icon-index.json |
| 37 | Rate limit: one bucket per connection over roster + jump, 4/s, cleared on disconnect | SS3D + taste | AGENTS.md bounds rule |

## Built notes

- Blind lane done 2026-12-07. One change from the todos: sources register themselves with `AbilitySubSystem` while their client owns them, instead of the subsystem gathering them from the local entity, so `Systems/Abilities` doesn't depend on `Systems/Entities` (G4). The bar still follows death, respawn and round end. Player corpses are found through `CorpseOwner` (added at death) because `EntitySubSystem` is over the class-size cap. See [abilities](../architecture/systems/abilities.md).
- Rig lane 2026-12-07: recipe run, bar and picker ported (owner approved the cards), `scenarios:GhostJump` 3/3 with screenshots. `mppm:ghost-jump`'s own checks pass, but the step fails on two `MissingReferenceException`s a remote client logs when it dies (FishNet reconcile on the destroyed `HumanoidLivingController`, `Human.RpcDestroyComponents`), a pre-existing death bug no other scenario hit, filed as RE-SS3D/SS3D#1669 (owner chose not to fix it on this branch). The `visual` step's pilots don't show the bar, so the scenario's screenshots stand in for it.
- The bible card's open questions (slot size, the respawn prompt under an open picker, an operative's job while respawn is on, body and ghost as two rows) are on `#pending/ability-bar`.

- Since then: the bar sits at the top left (owner, 2026-12-16), which replaces decision 5's placement. Ghost follow shipped in RE-SS3D/SS3D#1931, so decision 2's later pass is done. Internals and magboots are ability slots (owner question 4).
- #1669 was closed 2026-12-14, so `mppm:ghost-jump` is unblocked and needs a rerun.

## Phases

**Blind** (no running game; buildable in a cloud session):

1. `bible-cards`: the owner can review it while the rest is built.
2. `ability-core`, `jump-rules`, `ability-input`.
3. `jump-network`, then `editmode-tests`, then `docs-blind`. Validate with `Testing/ui/validate.sh --steps compile,editmode`.

**Rig** (one visit to the owner's editor):

4. `prefab-recipe`.
5. `ui-port`, after the owner has looked at the bible card.
6. `scenario`, `mppm`, `visual-and-docs`. Validate with `--steps compile,editmode,scenarios:GhostJump,mppm:ghost-jump,visual`.

## Done when

| Check | Lane | Tier | Todos |
|---|---|---|---|
| A ghost with one ability sees one slot keyed "1"; a living player with none sees no bar | rig | visual + EditMode (`AbilitySlotModelTests`) | `ability-core`, `ui-port`, `visual-and-docs` |
| Pressing 1 or clicking the slot opens the picker grouped Alive / Dead / Ghosts, and Antagonists while respawn is off | blind + rig | EditMode (`GhostJumpRulesTests`) + scenario | `jump-rules`, `jump-network`, `scenario` |
| Picking a living player moves the ghost to within 1.5 m of them and the line says "Jumped to X" | rig | scenario `scenarios:GhostJump` | `jump-network`, `scenario` |
| A remote client's jump holds for 2 s on the owner and the server | rig | MPPM `mppm:ghost-jump` | `mppm` |
| A living client never receives a roster | rig | MPPM `mppm:ghost-jump` | `jump-network`, `mppm` |
| A despawned target, a self target and a living caller are refused; a 5th request in a second is dropped | blind | EditMode | `jump-rules`, `editmode-tests` |
| Typing in chat, the console or the picker's search never fires a slot; the map editor keeps 1–5 | rig | scenario (input) | `ability-input`, `ui-port`, `scenario` |
| The bar hides under a machine screen, the map editor and the Escape menu | rig | visual | `ui-port`, `visual-and-docs` |

## Risks

1. **The owner's in-flight position update snaps a remote ghost back after the jump.** `mppm:ghost-jump`'s 2 s hold shows it at once. The fix is to drop owner updates for one RTT after a teleport.
2. **A long jump triggers tile AOI churn and a hitch.** The MPPM run logs hitch telemetry; compare it with a respawn's.
3. **The bible card waits on the owner and the port stalls.** The blind lane ships all logic first, so only `ui-port` and `visual-and-docs` wait.
4. **`InputTextEntryScope` misses the picker's search field and typing flies the ghost.** The scenario's input check types into the field.
5. **A component-only ability model doesn't fit the first role-granted power.** The `IAbilitySource` seam is named in `abilities.md`, so the second source is an addition, not a rewrite.

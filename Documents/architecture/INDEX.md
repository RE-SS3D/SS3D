# Architecture index

Navigation hub for agents. Read this before broad code search, then open the relevant [system map](systems/) for entry points, key files and Pitfalls.

- Authoring conventions: [Documents/SKILL.md](../SKILL.md). Agent rules: [AGENTS.md](../../AGENTS.md).
- What to build next: [milestones/INDEX.md](../milestones/INDEX.md). Structural risk: [TECH_DEBT.md](TECH_DEBT.md).
- Shipped efforts and completed plans: [Documents/archive/](../archive/). The root `.ignore` hides that folder from searches.

Statuses below are one word. Phase-level detail lives in the linked effort or plan, never here. Update this file as part of `update-system-docs`.

## Coverage table

One row per gameplay domain that has, or should eventually have, a design doc. A design with no architecture entry is designed but unbuilt. A domain with no design entry hasn't been designed. Gaps within a designed system stay in that design doc's `§Out of scope for this pass`.

| Domain | Design | Architecture | System map |
|---|---|---|---|
| action-messages | [action-messages](../design/action-messages.md) | [examine-and-action-feedback](2026-11_examine-and-action-feedback.md) — in-progress | [action-messages](systems/action-messages.md) — partial |
| admin-tools | [admin-tools](../design/admin-tools.md) | [admin-inspector](2026-12_admin-inspector.md) — in-progress; [server-moderation plan](../plans/server-moderation.plan.md) — in-progress | [admin-inspector](systems/admin-inspector.md) — partial, [ingame-console](systems/ingame-console.md) — partial |
| ai-cyborgs | [ai-cyborgs](../design/ai-cyborgs.md) | [station-ai](2026-12_station-ai.md) — in-progress | [station-ai](systems/station-ai.md) — partial |
| antagonist-content | [antagonist-content](../design/antagonist-content.md) | [round-end-loop](../archive/architecture/2026-11_round-end-loop.md) — shipped | [gamemodes-roles-traits](systems/gamemodes-roles-traits.md) — partial |
| area | [area](../design/area.md) | [area-foundation](../archive/architecture/2026-07_area-foundation.md) — shipped | [area](systems/area.md) — partial |
| armor | [armor](../design/armor.md) | [combat plan](../plans/combat_implementation_plan.md) Phase 5 — in-progress; [EVA gear plan](../archive/plans/eva-gear.plan.md) — shipped; [drag-and-zero-g](../archive/plans/drag-and-zero-g.plan.md) (zero-g movement, §8 deviation) — shipped | [combat](systems/combat.md) — partial; [entities](systems/entities.md) (zero-g movement) — partial |
| atmospherics | [atmospherics](../design/atmospherics.md) | [atmos-ecs-foundation](../archive/architecture/2026-07_atmos-ecs-foundation.md) — shipped; [atmos-client-visualization-sync](2026-07_atmos-client-visualization-sync.md) — in-progress; [atmos-edge-flow](2026-11_atmos-edge-flow.md) — in-progress; [matter-model](2026-12_matter-model.md) — in-progress; [pipe-wrenching](../plans/pipe-wrenching.plan.md) — in-progress; [firelocks](../archive/plans/firelocks.plan.md), [atmos-machinery](../archive/plans/atmos-machinery.plan.md), [gas-canisters](../archive/plans/gas-canisters.plan.md), [overpressure](../archive/plans/overpressure.plan.md), [plasma-ignition](../archive/plans/plasma-ignition.plan.md), [fire-extinguisher](../archive/plans/fire-extinguisher.plan.md) — shipped; [metastation-scale-perf](../archive/architecture/2026-07_metastation-scale-perf.md) — shipped | [atmospherics](systems/atmospherics.md) — partial |
| audio | [audio](../design/audio.md) | [audio-foundation](2026-07_audio-foundation.md) — in-progress; [ambience-and-impact-audio](../archive/architecture/2026-11_ambience-and-impact-audio.md) — shipped | [audio](systems/audio.md) — partial |
| botany | [botany](../design/botany.md) | [botany plan](../archive/plans/botany.plan.md) — shipped | [botany](systems/botany.md) — partial |
| bots | [bots](../design/bots.md) | [cleanbot plan](../plans/cleanbot.plan.md) — in-progress | [bots](systems/bots.md) — partial |
| cargo | [cargo](../design/cargo.md) | [cargo-first-pass](2026-11_cargo-first-pass.md) — in-progress | [cargo](systems/cargo.md) — partial |
| chemistry | [chemistry](../design/chemistry.md) | [substances-foundation](../archive/architecture/2026-07_substances-foundation.md) — shipped; [liquid-transfer-foundation](../archive/plans/liquid-transfer-foundation.plan.md) — shipped; [matter-model](2026-12_matter-model.md) — in-progress; [chemist-medicines](../plans/chemist-medicines.plan.md) — planned | [substances](systems/substances.md) — partial; [chemistry](systems/chemistry.md) — partial |
| paper | [paper](../design/paper.md) | [paper plan](../plans/paper.plan.md) — in-progress | [paper](systems/paper.md) — partial |
| cleaning | [cleaning](../design/cleaning.md) | [floor-liquid-looks plan](../plans/floor-liquid-looks.plan.md) — in-progress; [janicart plan](../plans/janicart.plan.md) — in-progress | [cleaning](systems/cleaning.md) — partial; [vehicles](systems/vehicles.md) — partial |
| combat | [combat](../design/combat.md) | [combat plan](../plans/combat_implementation_plan.md) — in-progress; [grab plan](../plans/grab.plan.md) — in-progress; [thrown-hits plan](../plans/thrown-hits.plan.md) — in-progress; [flashbang-senses plan](../plans/flashbang-senses.plan.md) — in-progress; [player-body-animation](../archive/architecture/2026-07_player-body-animation.md), [animation-polish](../archive/architecture/2026-07_animation-polish.md) — shipped; [humanoid-animation-pass](2026-11_humanoid-animation-pass.md) — shipped (reference); [procedural-humanoid-animation](2026-11_procedural-humanoid-animation.md) — in-progress | [combat](systems/combat.md) — partial |
| comms | [comms](../design/comms.md) | [comms-non-diegetic-feed](../archive/architecture/2026-07_comms-non-diegetic-feed.md) — shipped; [OOC column plan](../archive/plans/ooc-column.plan.md) — shipped; [emotes plan](../plans/emotes.plan.md) — in-progress | [chat-audio-screens](systems/chat-audio-screens.md) — partial |
| construction | [construction](../design/construction.md) | [construction-mvp1](2026-11_construction-mvp1.md) — in-progress; [assembly-crafting plan](../plans/assembly-crafting.plan.md) — shipped (reference); [poster-hanging](../archive/plans/poster-hanging.plan.md) — shipped | [construction](systems/construction.md) — partial; [assembly](systems/assembly.md) — partial |
| crafting | [crafting](../design/crafting.md) | [assembly-crafting plan](../plans/assembly-crafting.plan.md) — shipped (reference) | [crafting](systems/crafting.md) — stub; [assembly](systems/assembly.md) — partial |
| creative-mode | [creative-mode](../design/creative-mode.md) | [map-editor-replacement](../archive/architecture/2026-07_map-editor-replacement.md), [spawn-point-authoring](../archive/architecture/2026-07_spawn-point-authoring.md), [ss13-map-import](../archive/architecture/2026-07_ss13-map-import.md), [ss13-map-import-infrastructure](../archive/architecture/2026-07_ss13-map-import-infrastructure.md) — shipped; [map-editor-palette-layout](../archive/architecture/2026-11_map-editor-palette-layout.md) — shipped; [map-editor-systems-views](../archive/architecture/2026-11_map-editor-systems-views.md) — shipped; [map-lifecycle](2026-12_map-lifecycle.md) — in-progress | [tile](systems/tile.md) — partial; [map-editor-creative-hooks](systems/map-editor-creative-hooks.md) — partial; [map-editor-systems-views](systems/map-editor-systems-views.md) — shipped; [map-editor-substances](systems/map-editor-substances.md) — partial |
| cryogenics | [cryogenics](../design/cryogenics.md) | none yet | none yet |
| death-cloning-respawn | [death-cloning-respawn](../design/death-cloning-respawn.md) | none yet | none yet |
| disposal | [disposal](../design/disposal.md) | [disposal-item-network](../archive/architecture/2026-07_disposal-item-network.md) — shipped; [disposal-unit](../plans/disposal-unit.plan.md), [disposal-parity](../plans/disposal-parity.plan.md) — in-progress | [disposal](systems/disposal.md) — partial |
| economy | [economy](../design/economy.md) | none yet | [economy](systems/economy.md) — partial |
| electricity | [electricity](../design/electricity.md) | [solar-generation](../archive/architecture/2026-07_solar-generation.md), [mi-area-electricity-debt](../archive/architecture/2026-07_mi-area-electricity-debt.md) — shipped; [engineering-tools](../plans/engineering-tools.plan.md), [power-cells](../plans/power-cells.plan.md), [meson-vision](../plans/meson-vision.plan.md) — in-progress; [power-tg-parity](../plans/power-tg-parity.plan.md) — planned; [supermatter engine plan](../archive/plans/supermatter-engine.plan.md) — shipped | [electricity](systems/electricity.md) — partial; [supermatter](systems/supermatter.md) — shipped |
| event-director | [event-director](../design/event-director.md) | [event-director](2026-12_event-director.md) — in-progress | [director](systems/director.md) — partial |
| examine | [examine](../design/examine.md) | [examine-and-action-feedback](2026-11_examine-and-action-feedback.md) — in-progress | [examine](systems/examine.md) — partial |
| explosives-destruction | [explosives-destruction](../design/explosives-destruction.md) | [structural-destruction](2026-07_structural-destruction.md) — in-progress | [structural-destruction](systems/structural-destruction.md) — partial |
| fov | [fov](../design/fov.md) | [fov-rework](../archive/architecture/2026-11_fov-rework.md) — shipped | [fov](systems/fov.md) — partial |
| gravity | [gravity](../design/gravity.md) | [zero-g-liquid](../plans/zero-g-liquid.plan.md) — in-progress; the rest built without an effort | [gravity](systems/gravity.md) — partial |
| hacking-interface | [hacking-interface](../design/hacking-interface.md) | `Systems/Engineering/` (wire panel, first pass); [engineering-tools](../plans/engineering-tools.plan.md) — in-progress | [machine-interface](systems/machine-interface.md) — partial |
| health | [health](../design/health.md) | [health plan](../plans/health_implementation_plan.md) — in-progress; [matter-model](2026-12_matter-model.md) — in-progress; [shock-and-downed](../plans/shock-and-downed.plan.md) — shipped (reference); [health-gitbook-parity](../archive/plans/health-gitbook-parity.plan.md) — shipped; [body-presentation-authority](../archive/architecture/2026-07_body-presentation-authority.md), [health-env-feel](../archive/architecture/2026-07_health-env-feel.md), [drag-and-zero-g](../archive/plans/drag-and-zero-g.plan.md) (dragging) — shipped | [health](systems/health.md) — partial; [health-gib](systems/health-gib.md) — partial; [liquids](systems/liquids.md) — partial; [dragging](systems/dragging.md) — partial |
| hunger | [hunger](../design/hunger.md) | [hunger plan](../plans/hunger.plan.md) — in progress: remote-client check and hand test left | [hunger](systems/hunger.md) |
| id-access | [id-access](../design/id-access.md) | none yet | [id-access](systems/id-access.md) — partial |
| inventory-storage | [inventory-storage](../design/inventory-storage.md) | [inventory-storage-redesign](../archive/architecture/2026-07_inventory-storage-redesign.md) — shipped; [locker-hiding plan](../plans/locker-hiding.plan.md) — in-progress | [inventory](systems/inventory.md) — partial |
| lobby | [lobby](../design/lobby.md) | [lobby-restyle](../plans/lobby-restyle.plan.md) — in-progress; [lobby-character-window](../archive/architecture/2026-11_lobby-character-window.md) — shipped; [lobby-uitk-redesign](../archive/architecture/2026-08_lobby-uitk-redesign.md) — shipped | [rounds-lobby](systems/rounds-lobby.md) — partial |
| main-menu | [main-menu](../design/main-menu.md) | [main-menu-restyle](../plans/main-menu-restyle.plan.md) — in-progress | [ui-shell-main-menu](systems/ui-shell-main-menu.md) — partial |
| main-hud | [main-hud](../design/main-hud.md) | [machine-interface phase 1](../archive/architecture/2026-07_machine-interface-phase1-foundation.md), [2](../archive/architecture/2026-07_machine-interface-phase2-apc-networking.md), [3](../archive/architecture/2026-07_machine-interface-phase3-smes-generalization.md), [diegetic-screen-ui-framework](../archive/architecture/2026-07_diegetic-screen-ui-framework.md), [mi-path-catalog](../archive/architecture/2026-07_mi-path-catalog.md), [screen-space-effects](../archive/architecture/2026-07_screen-space-effects.md) — shipped; [ui-shell-consolidation](2026-07_ui-shell-consolidation.md) — shipped (reference); [gameplay-ui-restyle](../plans/gameplay-ui-restyle.plan.md) — in-progress | [inventory](systems/inventory.md), [machine-interface](systems/machine-interface.md), [screen-effects](systems/screen-effects.md), [ui-shell](systems/ui-shell.md), [abilities](systems/abilities.md) |
| networking | [networking](../design/networking.md) | [headless-dedicated-server](../archive/architecture/2026-07_headless-dedicated-server.md), [session-world-lifecycle](../archive/architecture/2026-07_session-world-lifecycle.md), [multiplayer-test-harness](../archive/architecture/2026-07_multiplayer-test-harness.md), [ci-develop-release-pipeline](2026-07_ci-develop-release-pipeline.md), [game-versioning](2026-10_game-versioning.md), [test-harness-rework](../archive/architecture/2026-11_test-harness-rework.md) — shipped; [multiplayer-testing-self-hosted-ci](2026-07_multiplayer-testing-self-hosted-ci.md) — in-progress; [body-network-state](../archive/architecture/2026-12_body-network-state.md) — shipped | [networking-session](systems/networking-session.md) — partial |
| npcs | [npcs](../design/npcs.md) | [npc-ian-rats plan](../plans/npc-ian-rats.plan.md) — in-progress; [npc-foundation-carp plan](../archive/plans/npc-foundation-carp.plan.md) — shipped | [npcs](systems/npcs.md) — partial |
| objectives | [objectives](../design/objectives.md) | none yet | none yet |
| observer | [observer](../design/observer.md) | [entity-control plan](../archive/plans/entity-control.plan.md) — shipped; [ghost-jump-ability-bar](../plans/ghost-jump-ability-bar.plan.md) — in-progress | [entities](systems/entities.md) — partial (lobby Observe → ghost; jump, follow, darkness, Hide ghosts, pointing and Admin Interact on the [abilities](systems/abilities.md) bar; view-only machine screens in [machine-interface](systems/machine-interface.md); any living body can hold a player, but only an admin puts one in it), [npcs](systems/npcs.md) (a player in a creature) |
| onboarding-tutorial | none yet | none yet | none yet |
| pda | [pda](../design/pda.md) | [pda-and-apps](2026-12_pda-and-apps.md) — in-progress | [computers](systems/computers.md) — partial |
| persistence-save | [persistence-save](../design/persistence-save.md) | [persistence plan](../plans/persistence_architecture_design_2fe61864.plan.md) — in-progress; [object-setup-persistence](2026-11_object-setup-persistence.md) — shipped | [persistence](systems/persistence.md) — partial |
| player-accounts | [player-accounts](../design/player-accounts.md) | none yet | none yet |
| rd-material-economy | none yet | none yet | none yet |
| rendering-lighting | [rendering-lighting](../design/rendering-lighting.md) | [srp-batcher-gpu-instancing](2026-07_srp-batcher-gpu-instancing.md) — shipped; [urp-lighting-look-polish](2026-07_urp-lighting-look-polish.md) — in-progress | [rendering](systems/rendering.md) — partial |
| round-config | [round-config](../design/round-config.md) | [lobby-uitk-redesign](../archive/architecture/2026-08_lobby-uitk-redesign.md) — shipped; [server-moderation plan](../plans/server-moderation.plan.md) (player votes) — in-progress | [rounds-lobby](systems/rounds-lobby.md) — partial |
| round-end | [round-end](../design/round-end.md) | [round-end-loop](../archive/architecture/2026-11_round-end-loop.md) — shipped | [rounds-lobby](systems/rounds-lobby.md) — partial; [evacuation](systems/evacuation.md) — shipped |
| sandbox-server | [sandbox-server](../design/sandbox-server.md) | [sandbox-server](2026-11_sandbox-server.md) — in-progress | [rounds-lobby](systems/rounds-lobby.md), [map-editor-creative-hooks](systems/map-editor-creative-hooks.md), [entities](systems/entities.md) — partial |
| shuttles | [shuttles](../design/shuttles.md) | [shuttle-grids plan](../plans/shuttle-grids.plan.md) — shipped; [shuttle-templates plan](../plans/shuttle-templates.plan.md) (hull art and templates) — planned; [evacuation-shuttle plan](../archive/plans/evacuation-shuttle.plan.md) — shipped | [shuttles](systems/shuttles.md) — partial; [evacuation](systems/evacuation.md) — shipped |
| smoking | [smoking](../design/smoking.md) | [smoking effects plan](../plans/smoking-effects.plan.md) — in progress; the rest was built without one | [smoking](systems/smoking.md) — partial |
| stamina | [stamina](../design/stamina.md) | [inventory-storage-redesign](../archive/architecture/2026-07_inventory-storage-redesign.md) — shipped; [health-gitbook-parity](../archive/plans/health-gitbook-parity.plan.md) slice 4b (posture) — shipped | [stamina](systems/stamina.md) — partial |
| surgery | [surgery](../design/surgery.md) — draft | none yet | none yet |
| virology | [virology](../design/virology.md) | [health plan](../plans/health_implementation_plan.md) Phase 9 — pending (live scan built early) | [machine-interface](systems/machine-interface.md) (health scanner only) |

Every design doc is `Status: active` unless its own header says otherwise. Deferred (the design stands, no slice needs it whole yet): cryogenics, pda, player-accounts, virology. Surgery is a draft. The 2026-10 design review is recorded in [REVIEW_2026-10](../design/REVIEW_2026-10.md).

## System maps

Infrastructure and gameplay maps, including the ones with no design doc (interactions, selection, entities, inputs and others).

| Map | Status | Covers |
|---|---|---|
| [analyzer-gate](systems/analyzer-gate.md) | shipped | SS3D Roslyn rules as compile errors, suppression ratchet, G1 `[AuthorityCheck]` |
| [application](systems/application.md) | partial | `ApplicationInitializerSubSystem`; Boot as launch pad |
| [area](systems/area.md) | partial | APC default areas, authored painting ([area-authoring](systems/area-authoring.md)), lighting snapshot |
| [assembly](systems/assembly.md) | partial | Tile-independent assembly graph and hosts: machine frames (cell charger, microwave), machine teardown, item-on-item hand recipes (makeshift spear) |
| [asset-organization](systems/asset-organization.md) | partial | Art/Content/Data folder taxonomy, icon placement |
| [atmospherics](systems/atmospherics.md) | partial | ECS turf gas sim, pressure-driven wind/knockdown, loose items in wind, client VFX sync, host AOI |
| [botany](systems/botany.md) | partial | Hydroponics trays, crops and their genes, produce, seed extractor, biogenerator, plant analyzer |
| [bots](systems/bots.md) | partial | The MULEbot and its deliveries; the Cleanbot: finding and mopping mess, patrol beacons and the Patrol view, its controls and welder repair, doors for bots, building one |
| [audio](systems/audio.md) | partial | SFX pool, occlusion, room tone, wind and sound needs air, personal audio cues, footfalls by floor and footwear; child map [audio-content](systems/audio-content.md) for clips |
| [chemistry](systems/chemistry.md) | partial | Reagent dispensers (chem, drinks), the chemical heater and the ChemMaster: one vessel slot each, on the room's power |
| [cleaning](systems/cleaning.md) | partial | Mop, bucket and sink, galoshes, dirty soles and footprints, slipping on wet floors, slippery items (banana peel), the feet-first slip launch, the push broom, light replacer, space cleaner spray and cleaner grenade, the janicart's bag hook, floor buffer and vacuum |
| [chat-audio-screens](systems/chat-audio-screens.md) | partial | Comms hub: local speech, radio/announce feed, compose |
| [combat](systems/combat.md) | partial | Melee, ranged hitscan, armor absorption, combat feel, ion/laser/taser content; flamethrower fan and persistent napalm ([napalm](systems/combat-napalm.md)) |
| [computers](systems/computers.md) | partial | Devices that run apps, PDAs and station computers: slots, power, screens, data disks; how to add an app |
| [construction](systems/construction.md) | partial | Crew repair and rebuild: rule table, Construct X interactions, hull-hole ghost, floor tile kinds |
| [core-subsystems](systems/core-subsystems.md) | partial | `SubSystems.Get<T>()`, bootstrap, world-readiness graph |
| [crafting](systems/crafting.md) | stub | No system of its own; hand recipes live in [assembly](systems/assembly.md) |
| [data-codegen](systems/data-codegen.md) | partial | Asset databases, generated refs, Addressables |
| [cargo](systems/cargo.md) | partial | Supply ordering console, Cargo budget ledger, approval gating, supply crates, the cargo shuttle, exports, bounties |
| [director](systems/director.md) | partial | The event director: reads the station once a second, paces waves by tension and starts station events (meteors, electrical storm, grid check, gravity, carp, rats, and rarely a tripped breaker or an old pipe) |
| [disposal](systems/disposal.md) | partial | Disposal units, delivery chutes, pipes and their building, outlets, parcels, and the trash room (conveyors, recycler, stacker, mass driver) |
| [economy](systems/economy.md) | partial | Accounts, department budgets, salaries, vendor prices |
| [dragging](systems/dragging.md) | partial | Dragging anyone or furniture on a rope, breaking free, reserved hand, the grip on a dragged body, holding, choking, throwing and slamming someone on a table; furniture has no drag pose |
| [electricity](systems/electricity.md) | partial | kWh grid, APCs, SMES, solar |
| [gravity](systems/gravity.md) | partial | Station gravity: the gravity generator's charge cycle, power and panel, floating with gravity off, magboots, the heavy field |
| [supermatter](systems/supermatter.md) | shipped | The engine crystal: /tg/ model, tile gas intake and waste, emitters, arcs and coils, monitor, warnings and delamination blast, radiation pulse, touch-dust, prefabs and scenarios |
| [entities](systems/entities.md) | partial | Humanoids, minds, spawning, body animation; [Entity prefab recipes](systems/entities-prefab-recipes.md); child map [body network](systems/body-network.md) (timeline, predicted walking, server ragdolls); child map [procedural body poses](systems/entities-procedural-poses.md) (pose sources, tuning) |
| [abilities](systems/abilities.md) | partial | Ability bar slots and keys (Ability 1–9), sources that register themselves, the ghost's jump to a player (rules, roster, rate limit), the living's gear switches, the bar and picker on the Hud layer |
| [admin-inspector](systems/admin-inspector.md) | partial | Ctrl+Shift+click panel to see and edit any character, container, door, tile, item or other spawned thing: server-described snapshots, All fields by reflection, the round's admin log with undo; also the `inspect` command |
| [action-messages](systems/action-messages.md) | partial | Narrated action lines: server recipient split, top-centre feed and chat window, examine cue |
| [examine](systems/examine.md) | partial | Hover/detailed examine, Search paperdoll |
| [furniture](systems/furniture.md) | partial | Airlocks, lockers, seats, climbable tables, vendors, jukebox; material-specific table, locker, machine and airlock damage |
| [gamemodes-roles-traits](systems/gamemodes-roles-traits.md) | partial | Gamemodes, objectives, jobs, traits |
| [health](systems/health.md) | partial | Body parts, damage, vitals, collapse; child maps [health-anatomy-map](systems/health-anatomy-map.md) and [health-gib](systems/health-gib.md) (gibbing: organ and limb items, server blood pools, client splats and rope guts) |
| [hunger](systems/hunger.md) | partial | Hunger on the health tick, the slower walk, food eaten in bites with crumbs and sounds, the HUD alert |
| [id-access](systems/id-access.md) | partial | Crew records, credentials, access gates |
| [ingame-console](systems/ingame-console.md) | partial | Dev/admin console commands |
| [inputs](systems/inputs.md) | partial | Input arbitration, default scheme, pointer authority |
| [interactions-framework](systems/interactions-framework.md) | shipped | `IInteraction` contracts, Discover, pipeline |
| [interactions-runtime](systems/interactions-runtime.md) | shipped | `InteractionController`, radial/armed menus, outlines |
| [inventory](systems/inventory.md) | partial | Items, containers, hands, Main HUD, StoragePanel, garment body coverage, Syndicate hardsuit content |
| [liquids](systems/liquids.md) | partial | Floor liquid: server per-tile mix of reagents spreading through atmos edges, driven by wind and drying, synced to every client; Burst-drawn merged pools (gib blood, poured-out containers, the map editor's floating balls); footprints, drips and mopped tiles; child map [liquids-zero-g](systems/liquids-zero-g.md) (pools hover and wobble while the station has no gravity) |
| [localization](systems/localization.md) | partial | `LocalizedTextService`, Fluent `.ftl` bundles |
| [logging](systems/logging.md) | shipped | Serilog structured logging |
| [machine-interface](systems/machine-interface.md) | shipped | Diegetic APC/SMES/atmos/vending/disposal UI, handheld health scanner |
| [map-editor-creative-hooks](systems/map-editor-creative-hooks.md) | partial | Map editor extension points for creative mode |
| [map-editor-systems-views](systems/map-editor-systems-views.md) | shipped | Map Editor Atmos, Power and Patrol views: network colours, tracing, problem markers shared with Map Check, admin pause and step, Room air |
| [map-editor-substances](systems/map-editor-substances.md) | partial | Map Editor Substances tab: balls of liquid and clouds of gas that float until the round runs, saved with the map |
| [networking-session](systems/networking-session.md) | partial | Session FSM, protocol gate, headless server, Windows/Linux client stable-release updaters; [Multiplayer testing](systems/networking-session-testing.md) |
| [station-ai](systems/station-ai.md) | partial | The station AI played by a language model: hears and answers the radio, works doors, hears alarms, sees through cameras, room marks, spending cap, key file, lobby notice, trial |
| [npcs](systems/npcs.md) | partial | Server-run creatures (space carp, Ian and the corgi): brain with hostile and pet temperaments, tile-grid A* navigation, flying and walking mover, walker footprints, petting, bad-air damage, creature health, bite, fleeing and healing, breaking through doors and windows, a player in one (`CreatureBody`), gib and dust (`CreatureGibbing`), the engineering borg, `spawnnpc`, map markers |
| [paper](systems/paper.md) | partial | Two-sided writable paper on a networked canvas (edits, not pixels), handwriting by role, pens with Palette05 ink, page window; server rate and size limits, client draw budget |
| [permissions](systems/permissions.md) | partial | Admin permission checks, the ban list |
| [persistence](systems/persistence.md) | partial | Station templates, server meta |
| [player-control](systems/player-control.md) | partial | Connect/authorize/disconnect, reconnect-to-body |
| [fov](systems/fov.md) | partial | Client fog of war: tile shadowcasting with rooms shown behind open doors, walls cut down the middle, rounded fading edge, whole-or-nothing people, items and wall mounts, `HasSight`; the occluder raycast view is kept as `fovmode sight` |
| [rendering](systems/rendering.md) | partial | URP features, selection pick, hover silhouettes, decals, world-only health blackout (FOV: [fov](systems/fov.md)); [quality tiers](systems/rendering-quality-tiers.md) (AO and fixture-shadow cost per tier); [space sky](systems/rendering-space-sky.md) (the round's procedural sky, starlight on what is open to space) |
| [rounds-lobby](systems/rounds-lobby.md) | partial | Round state machine, UITK lobby, character window and Join picker, Server Settings, pre-countdown map validation |
| [scene-management](systems/scene-management.md) | partial | `SceneSubSystem`, scene transitions |
| [screen-effects](systems/screen-effects.md) | partial | URP Volume overlays driven by health/atmos |
| [selection](systems/selection.md) | shipped | Shader-ID mesh picking, pick-grid index |
| [evacuation](systems/evacuation.md) | shipped | The called shuttle: countdowns, automatic call, its flight and hatch, who escaped, the communications console |
| [shuttles](systems/shuttles.md) | partial | Moving grids: one networked root per shuttle, its own tile map, what rides on it, docking; no helm or collisions yet |
| [smoking](systems/smoking.md) | partial | Cigars and cigarettes that shrink as they burn, held or between the lips, what is in them and reaches the blood, the Zippo, the packs, and smoke that bodies, walls and wind move |
| [stamina](systems/stamina.md) | partial | Regen, encumbrance, sprint, exertion |
| [structural-destruction](systems/structural-destruction.md) | partial | Turf/table/opt-in furniture integrity, wall/table/airlock damage visuals, steel wall/table breakup and wreckage, structural force, blast floor/plenum damage, C4/X4 and syndicate minibomb ([explosive items](systems/structural-destruction-explosives.md), [floors](systems/structural-destruction-floors.md)) |
| [substances](systems/substances.md) | partial | Networked containers, reactions, heat |
| [tile](systems/tile.md) | partial | Tilemap, adjacency, Map Editor with persistent Map Check, SS13 DMM import |
| [ui-shell](systems/ui-shell.md) | partial | UITK composition root, shared catalog/binder, HUD settings (element scales, overlap push incl. storage panels, Preview HUD window), bug report dialog (F8) on the Modal layer; [main menu](systems/ui-shell-main-menu.md) (join/host/status/update); F1 debug host still separate |
| [vehicles](systems/vehicles.md) | partial | Riding and driving: the janicart, its key, steering, airlocks and stopping at people |

## Active efforts and plans

Only work that is in flight, planned, or kept as standing reference. Everything else is in [the archive](../archive/).

| Doc | Status |
|---|---|
| [2026-07_addressables-expansion-migration](2026-07_addressables-expansion-migration.md) | in-progress |
| [2026-07_agent-first-composition](2026-07_agent-first-composition.md) | shipped (standing policy) |
| [2026-07_asset-file-structure-taxonomy](2026-07_asset-file-structure-taxonomy.md) | in-progress |
| [2026-07_atmos-client-visualization-sync](2026-07_atmos-client-visualization-sync.md) | in-progress |
| [2026-07_audio-foundation](2026-07_audio-foundation.md) | in-progress |
| [2026-07_camera-ownership](2026-07_camera-ownership.md) | planned |
| [2026-07_ci-develop-release-pipeline](2026-07_ci-develop-release-pipeline.md) | shipped (reference) |
| [2026-07_editor-tooling-tiers](2026-07_editor-tooling-tiers.md) | shipped (standing policy) |
| [2026-07_multiplayer-testing-self-hosted-ci](2026-07_multiplayer-testing-self-hosted-ci.md) | in-progress |
| [2026-07_srp-batcher-gpu-instancing](2026-07_srp-batcher-gpu-instancing.md) | shipped (reference) |
| [2026-07_structural-destruction](2026-07_structural-destruction.md) | in-progress |
| [2026-07_ui-shell-consolidation](2026-07_ui-shell-consolidation.md) | shipped (reference) |
| [2026-07_unity-framedebug-ai-tooling](2026-07_unity-framedebug-ai-tooling.md) | shipped (reference) |
| [2026-07_unity-perf-ai-tooling](2026-07_unity-perf-ai-tooling.md) | shipped (reference) |
| [2026-07_urp-lighting-look-polish](2026-07_urp-lighting-look-polish.md) | in-progress |
| [2026-10_game-versioning](2026-10_game-versioning.md) | shipped (reference) |
| [2026-10_player-settings](2026-10_player-settings.md) | in-progress |
| [2026-11_cargo-first-pass](2026-11_cargo-first-pass.md) | in-progress |
| [2026-11_sandbox-server](2026-11_sandbox-server.md) | in-progress |
| [2026-11_atmos-edge-flow](2026-11_atmos-edge-flow.md) | in-progress |
| [2026-11_humanoid-animation-pass](2026-11_humanoid-animation-pass.md) | shipped (reference) |
| [2026-11_procedural-humanoid-animation](2026-11_procedural-humanoid-animation.md) | in-progress |
| [2026-11_construction-mvp1](2026-11_construction-mvp1.md) | in-progress |
| [2026-11_examine-and-action-feedback](2026-11_examine-and-action-feedback.md) | in-progress |
| [2026-11_testing-philosophy](2026-11_testing-philosophy.md) | shipped (standing policy) |
| [2026-11_object-setup-persistence](2026-11_object-setup-persistence.md) | shipped (reference) |
| [2026-11_tech-debt-paydown](2026-11_tech-debt-paydown.md) | in-progress |
| [2026-12_contributor-scale-debt](2026-12_contributor-scale-debt.md) | in-progress |
| [2026-12_admin-inspector](2026-12_admin-inspector.md) | in-progress |
| [2026-12_matter-model](2026-12_matter-model.md) | in-progress |
| [2026-12_map-lifecycle](2026-12_map-lifecycle.md) | in-progress |
| [2026-12_pda-and-apps](2026-12_pda-and-apps.md) | in-progress |
| [2026-12_station-ai](2026-12_station-ai.md) | in-progress |
| [2026-12_event-director](2026-12_event-director.md) | in-progress |
| [2026-11_project-infrastructure](2026-11_project-infrastructure.md) | shipped (reference) |
| [2026-11_autonomous-dev-loop](2026-11_autonomous-dev-loop.md) | in-progress |
| [2026-11_independent-review](2026-11_independent-review.md) | in-progress |
| [agent_validation_loop.plan](../plans/agent_validation_loop.plan.md) | shipped (reference) |
| [assembly-crafting.plan](../plans/assembly-crafting.plan.md) | shipped (reference) |
| [cleanbot.plan](../plans/cleanbot.plan.md) | in-progress |
| [janicart.plan](../plans/janicart.plan.md) | in-progress |
| [examine-feedback-visual-brief](../plans/examine-feedback-visual-brief.md) | Claude Design brief |
| [combat_implementation_plan](../plans/combat_implementation_plan.md) | in-progress |
| [grab.plan](../plans/grab.plan.md) | in-progress |
| [thrown-hits.plan](../plans/thrown-hits.plan.md) | in-progress |
| [health_implementation_plan](../plans/health_implementation_plan.md) | in-progress |
| [persistence_architecture_design_2fe61864.plan](../plans/persistence_architecture_design_2fe61864.plan.md) | in-progress |
| [server-moderation.plan](../plans/server-moderation.plan.md) | in-progress |
| [shock-and-downed.plan](../plans/shock-and-downed.plan.md) | shipped (reference) |
| [engineering-tools.plan](../plans/engineering-tools.plan.md) | in-progress |
| [shuttle-grids.plan](../plans/shuttle-grids.plan.md) | shipped (reference) |
| [shuttle-templates.plan](../plans/shuttle-templates.plan.md) | planned |
| [station_structural_damage.plan](../plans/station_structural_damage.plan.md) | in-progress |
| [urp_lighting_look_plan_d42c32f5.plan](../plans/urp_lighting_look_plan_d42c32f5.plan.md) | in-progress |
| [action-clip-editor.plan](../plans/action-clip-editor.plan.md) | in-progress |
| [disposal-parity.plan](../plans/disposal-parity.plan.md) | in-progress |
| [disposal-unit.plan](../plans/disposal-unit.plan.md) | in-progress |
| [emotes.plan](../plans/emotes.plan.md) | in-progress |
| [flashbang-senses.plan](../plans/flashbang-senses.plan.md) | in-progress |
| [locker-hiding.plan](../plans/locker-hiding.plan.md) | in-progress |
| [floor-liquid-looks.plan](../plans/floor-liquid-looks.plan.md) | in-progress |
| [gameplay-ui-restyle.plan](../plans/gameplay-ui-restyle.plan.md) | in-progress |
| [ghost-jump-ability-bar.plan](../plans/ghost-jump-ability-bar.plan.md) | in-progress |
| [hunger.plan](../plans/hunger.plan.md) | in progress |
| [lobby-restyle.plan](../plans/lobby-restyle.plan.md) | in-progress |
| [main-menu-restyle.plan](../plans/main-menu-restyle.plan.md) | in-progress |
| [meson-vision.plan](../plans/meson-vision.plan.md) | in-progress |
| [npc-ian-rats.plan](../plans/npc-ian-rats.plan.md) | in-progress |
| [paper.plan](../plans/paper.plan.md) | in-progress |
| [pipe-wrenching.plan](../plans/pipe-wrenching.plan.md) | in-progress |
| [power-cells.plan](../plans/power-cells.plan.md) | in-progress |
| [sitting.plan](../plans/sitting.plan.md) | in-progress |
| [smoking-effects.plan](../plans/smoking-effects.plan.md) | in-progress |
| [power-tg-parity.plan](../plans/power-tg-parity.plan.md) | planned |
| [item-size-weight-balance.plan](../plans/item-size-weight-balance.plan.md) | shipped (reference) |

## Player settings and developer tools

- [Player settings](2026-10_player-settings.md) — in-progress; code under `Assets/Scripts/SS3D/Systems/Settings/`, controls in [inputs](systems/inputs.md), settings UI in [rounds-lobby](systems/rounds-lobby.md).
- [Debug tools](systems/ui-shell.md#extension-points) — F1 named-tool registry; remaining host debt is [TECH_DEBT.md §1.13](TECH_DEBT.md#113-debug-tools-centralized-ui-host-consolidation-remains).
- [Multiplayer testing](systems/networking-session-testing.md#tests) — local smoke and load/soak entry points, with coverage limits.

## Reference

| Resource | Use when |
|---|---|
| [milestones/INDEX.md](../milestones/INDEX.md) | Deciding what to work on next |
| [TECH_DEBT.md](TECH_DEBT.md) | Prioritizing structural cleanup |
| [art-asset-index.md](../art-asset-index.md), [art-available-for-import.json](../art-available-for-import.json) | Finding or importing art from SS3D-Art |
| [icon-index.md](../icon-index.md) | UI icon index |

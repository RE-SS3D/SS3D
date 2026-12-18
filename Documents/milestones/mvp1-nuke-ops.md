> Goal: Playtest 1 — eight players play Nuclear Operatives rounds on the 24/7 server: ops spawn geared and breach for the disk, a five-job crew fights back, keeps the hull and power up and patches the wounded, and every round ends with a summary and restarts
> Status: in-progress
> Depends on: —
> Current focus: the short list in [Left for Playtest 1](#left-for-playtest-1) — an engineering closet, the stun baton hand test, physical magazines, an M4 armory, the in-round OOC column and the fog-of-war cost on a big map, plus test-server T3
> Roadmap: Nuclear Operatives round — Play a full Nuke Ops round from spawn to end screen
> Pillars: 2, 4, 6 (1 thin) — [vision.md](../design/vision.md) §2
> Catalog: expected-content.md, by gate

# MVP1 — Nuclear Operatives round

## Playable definition

**Done when Playtest 1 passes.** Playtest 1 is a session announced on Discord about a week ahead: **8 players** (the squad draw gives 2 operatives and 6 crew) play **about 3 rounds** in one evening on the 24/7 Nuke Ops server ([test-server.md](test-server.md) T8). It passes when:

- every round resolves and loops into the next with **no admin rescue**
- **no blocker-severity bug** is filed from the session
- players who have never played can **tell ops from crew, see who is shooting them, find their way in the dark using the lights, and read the nuke's state** without asking in chat ([vision.md](../design/vision.md) §3)

Both win outcomes (operatives and crew) are proven reachable in the test harness before the session; they don't have to happen on the night.

Why Nuke Ops first: it builds the round spine (pillar 4) and puts the simulation under pressure (pillar 2) with a win condition a playtest can judge. The crew side does SS13 jobs (pillar 1, thin), so it is a station under attack rather than a deathmatch with a bomb. Hidden antagonists (pillar 3) come with MVP2's Traitor.

What a round needs:

- **Crew jobs**: Captain (vault access), Security (armed first response, stun baton), Engineer (defuse tools; patches hull holes, repairs and rebuilds walls, restores power), Doctor (bandage, stop bleeding, defibrillate), Assistant. Ops spawn with survival gear, tools and a sidearm, and buy their rifles, explosives and the squad's one Syndicate bomb on a telecrystal uplink. The disk stays in the vault.
- **Identity** readable at a glance from outfit and examine ([combat.md](../design/combat.md) §6): ops wear a suit look the crew doesn't.
- **Movement** that responds quickly but has weight: the owner's inertia (2026-11-29) replaces the earlier 0.1 s ramp, a run reaching 90% in about 0.36 s and a stop settling in about 0.25 s, animations blending at that pace ([entities](../architecture/systems/entities.md)).
- **Fights that end**: trauma puts a body down before it bleeds out — about half an M4 magazine downs an unarmored crew member, who can crawl, call for help and be patched up and helped back to their feet ([health.md](../design/health.md) §4).
- **Combat core**: a small ballistic arsenal, physical magazines ([combat.md](../design/combat.md) §3), C4 breaching, the stun baton ([combat.md](../design/combat.md) §5), weapon sounds, no debug chrome in normal play. Shots visibly leave the muzzle and land where the reticle is.
- **Nuke loop**: breach to the vault, load the disk, arm or defuse, a station-wide arm announcement, state on examine ([antagonist-content.md](../design/antagonist-content.md) §6).
- **Breaches that matter**: blasts break floors through to space and wreck furniture ([explosives-destruction.md](../design/explosives-destruction.md) §3); vacuum kills; suits and internals protect; an engineer lays plating to seal the hull and the room refills; walls and windows can be repaired, rebuilt, barricaded and taken down ([construction.md](../design/construction.md)); APC-driven lights make power loss felt.
- **Objectives and win/lose** resolve, and the round ends with an **end screen** ghosts can see, then **restarts**.

Crew wins by killing every operative in Playtest 1; handcuffs come with the station round ([main-hud.md](../design/main-hud.md) §7).

## Left for Playtest 1

What still stands between today and Playtest 1, in plain words. The code in brackets is the slice in the [Slices](#slices) table.

1. **Engineering closet** on the test station with sheets, glass and floor tiles, so engineers can rebuild more than one wall (M0 test station)
2. **Stun baton hand test**: it's in the Security kit and knocks down through armor, but the owner hasn't checked it in game (M1c weapons)
3. **Physical magazines**: spare magazines you carry, swap and that keep their leftover rounds (M1c weapons)
4. **An armory with the M4** for Security; officers' cards open it until Playtest 1 is done ([id-access.md](../design/id-access.md) §5) (M1c weapons)
5. **OOC chat during a round** without opening the Escape screen; built, in review ([#1585](https://github.com/RE-SS3D/SS3D/pull/1585)) (M12 playtest readiness)
6. **Fog of war on a big map**: play the tile view in a round, and bring the cost of a tile step on the Metastation under 0.5 ms (M13 fog of war)
7. **Multiplayer smoke test green** and 8 clients through a breach (test-server T3, a separate gate)

## Dependency tree

Edges mean “needs.” Leaves cite design / effort / plan — not full HOW.

```mermaid
flowchart TB
  mvp1[Playtest_1]
  map[Test_station_in_house]
  roles[Five_crew_jobs_loadouts]
  access[Vault_ID_access]
  identity[Ops_suit_identity]
  move[Responsive_movement]
  combatcore[Combat_core]
  arsenal[Four_guns_mags_sounds]
  baton[Stun_baton]
  shock[Shock_downed_flinch]
  c4[C4_breaching]
  struct[Structural_blast_API]
  floors[Floor_furniture_damage]
  nuke[Nuke_disk_arm_defuse]
  announce[Arm_announce]
  mode[Objectives_winlose]
  roundend[End_screen_restart]
  vacuum[Vacuum_kills_suits_protect]
  patch[Engineer_patches_hull]
  build[Repair_rebuild_walls]
  power[APC_lights_matter]
  server[Always_on_server_T8]
  lobby[Lobby_character_window]
  ready[OOC_column_pry_airlocks]
  dragmove[Drag_bodies_zero_g_movement]
  fov[Fog_of_war_matches_walls]
  pinpointer[Disk_pinpointer]

  mvp1 --> map
  mvp1 --> roles
  mvp1 --> move
  mvp1 --> combatcore
  mvp1 --> nuke
  mvp1 --> mode
  mvp1 --> roundend
  mvp1 --> lobby
  mvp1 --> ready
  ready --> power
  mvp1 --> vacuum
  mvp1 --> power
  mvp1 --> server
  mvp1 --> fov
  map --> access
  roles --> access
  roles --> identity
  combatcore --> arsenal
  combatcore --> baton
  combatcore --> c4
  combatcore --> shock
  c4 --> struct
  c4 --> floors
  nuke --> access
  nuke --> announce
  nuke --> c4
  nuke --> pinpointer
  mode --> roundend
  vacuum --> floors
  vacuum --> patch
  mvp1 --> build
  build --> floors
  vacuum --> identity
  power --> map
```

**Shipped foundations** (not focus — do not re-open as blockers):

- **Combat + thin armor absorption** — [combat](../architecture/systems/combat.md); plan Phase 3 + 5. Combat feel already shipped: muzzle flash, bullet-hole decals, SS14 gun and surface audio, fire/reload upper-body animations, two-handed M4, `rangedmarkers` off by default, centered reticle hit-flash.
- **Round end, squad and win/lose (M4, M5)** — summary, restart, operative draw and kit, team objective, §6 win/lose table and the `-nukeops` profile ([round-end loop](../archive/architecture/2026-11_round-end-loop.md); [rounds-lobby](../architecture/systems/rounds-lobby.md); [gamemodes-roles-traits](../architecture/systems/gamemodes-roles-traits.md)). M5 is **shared with [test-server.md](test-server.md) T4.**
- **Health feel** — crit ragdoll, screen-effect compositing, personal/hit SFX ([health-env-feel](../archive/architecture/2026-07_health-env-feel.md)).
- **Structural damage + blast resolve API** — [structural-destruction](../architecture/systems/structural-destruction.md) Phase 1–4.
- **Env→health exposure** — turf exposure and equal-pressure turf mixing ([atmospherics](../architecture/systems/atmospherics.md)).
- **Death → spectator** — ghost detach wired ([entities](../architecture/systems/entities.md)). The lobby's Observe button enters a round as a ghost with no respawn ([observer.md](../design/observer.md) §2 first pass). Follow-lock, dead chat and possession stay deferred.
- **Client atmos VFX (Phase 1)** — dirty-chunk sync shipped ([2026-07_atmos-client-visualization-sync.md](../architecture/2026-07_atmos-client-visualization-sync.md)). Do **not** re-list “wire client atmos VFX” as work.

**On the test-server track (not duplicated as MVP1 slices):** doors for remote clients, admin force-end and teleport disk, nightly happy-path smoke, 8-client performance, the 24/7 server. See [test-server.md](test-server.md) **T3 / T8**.

## Slices

| Id | Name | Status | Links | Player view |
|----|------|--------|-------|-------------|
| M0 | **Test station and five jobs**: Captain, Security, Engineer, Doctor and Assistant spawn on the test station with their kit and ID; the vault needs the right access; ops look different from crew. Done when every job spawns with its kit and a new player can tell ops from crew | partial — left: an engineering closet with sheets, glass and floor tiles | [creative-mode.md](../design/creative-mode.md) §2, §8; [id-access](../architecture/systems/id-access.md); [gamemodes-roles-traits](../architecture/systems/gamemodes-roles-traits.md) | A test station where every job spawns with the right gear and ID, and ops and crew are easy to tell apart (job picking works) |
| M1 | **Guns and armor**: Ranged combat with thin armor absorption | shipped | [combat.md](../design/combat.md); [combat_implementation_plan.md](../plans/combat_implementation_plan.md) Phase 3 + 5 | Guns shoot and hit; armor absorbs damage |
| M1m | **Responsive movement**: Done when a run reaches 90% of its speed in about 0.36 s and a stop settles in about 0.25 s, the feet planting rather than sliding; animations blend at that pace; strafing walk/run has no pops. The owner retimed it on 2026-11-29 for movement inertia ([procedural animation effort](../architecture/2026-11_procedural-humanoid-animation.md), Phase 5); #138 met the earlier target of about 0.1 s each way | shipped in [#138](https://github.com/henkhooft/SS3D/pull/138); retimed in [#1586](https://github.com/RE-SS3D/SS3D/pull/1586) | [entities](../architecture/systems/entities.md); [stamina](../architecture/systems/stamina.md) | Walking and running respond quickly, with weight in starts, stops and turns |
| M1c | **Weapons**: C20R, Stechkin, security pistol, M4; physical magazines; C4; stun baton; weapon sounds; no debug chrome. Done when each job's weapon fires, reloads and sounds right, and shots leave the muzzle and land at the reticle | partial — guns, C4/X4, minibomb and Syndicate bomb owner-tested 2026-11-16; left: stun baton hand test, physical magazines, the M4 in an armory | [combat.md](../design/combat.md) §3, §5; [explosives-destruction.md](../design/explosives-destruction.md) §6; [combat](../architecture/systems/combat.md); [audio](../architecture/systems/audio.md); [ambience-and-impact-audio](../archive/architecture/2026-11_ambience-and-impact-audio.md) | Ops and Security each have their own guns, magazines, C4 and a stun baton (all four guns fire, reload and sound right; C4/X4 attach to walls with a visible timer and wirecutter defuse; the minibomb can be thrown) |
| M1s | **Getting shot down**: Hits build shock: Downed before Critical, help up, flinch that doesn't cancel, sprint trip. Done when an unarmored body goes down after about half an M4 magazine, crawls, can be bandaged and helped up, a hardsuit takes about twice as much, and a remote client sees the crawl | shipped in [#272](https://github.com/henkhooft/SS3D/pull/272), owner-tested 2026-11-16 | [health.md](../design/health.md) §4–§7; [combat.md](../design/combat.md) §5; [stamina.md](../design/stamina.md) §2; [shock-and-downed plan](../plans/shock-and-downed.plan.md); [health](../architecture/systems/health.md) | Getting shot puts you on the floor: you crawl, call a medic, and a bandage and a hand get you back up |
| M2 | **Walls that break**: Structural damage and the blast resolve API | shipped | [structural-destruction](../architecture/systems/structural-destruction.md); plan Phase 1–4 | Walls take damage and explosions tear through the station |
| M3 | **The nuke**: Breach the vault, load the disk, arm with a station-wide announcement, defuse, read the state on examine; blasts break floors to space and wreck furniture | shipped in [#260](https://github.com/henkhooft/SS3D/pull/260) and [#202](https://github.com/henkhooft/SS3D/pull/202), owner-tested 2026-11-16 | [antagonist-content.md](../design/antagonist-content.md) §6; [explosives-destruction.md](../design/explosives-destruction.md) §3, §6–§7 | The nuke itself: breach the vault, arm or defuse, a station-wide warning, and blasts that tear up the floor |
| M4 | **Win and lose**: An operative squad is drawn and briefed; the Nuke Ops win/lose rules resolve every round | shipped in [#131](https://github.com/henkhooft/SS3D/pull/131)–[#137](https://github.com/henkhooft/SS3D/pull/137) | [antagonist-content.md](../design/antagonist-content.md) §2, §6; [gamemodes-roles-traits](../architecture/systems/gamemodes-roles-traits.md) | An operative squad is drawn and briefed, and every round has a winner |
| M5 | **End screen and restart**: An end screen everyone, ghosts included, sees; then the round restarts. Shared with test-server T4 | shipped in [#131](https://github.com/henkhooft/SS3D/pull/131) | [round-end.md](../design/round-end.md) §4–§6; [entities](../architecture/systems/entities.md) | An end-of-round screen everyone sees, then the round restarts |
| M8 | **Space and hull breaches**: Vacuum kills; suit seal and internals protect; an engineer seals a hull hole with plating and the room refills | shipped | [armor.md](../design/armor.md) §3; [construction.md](../design/construction.md) §3; [health](../architecture/systems/health.md); [atmospherics](../architecture/systems/atmospherics.md); [ambience-and-impact-audio](../archive/architecture/2026-11_ambience-and-impact-audio.md) | Space kills you, suits and internals protect you, and engineers can patch the hull |
| M9 | **Power and lights**: Test-map APCs drive the lights. Done when, seen by a remote client, an APC with no cell or a broken one darkens its room at once, and a cut cable leaves the room on the APC's cell until it runs low, when the APC cuts Equipment below 30% and Lighting below 15%, as in /tg/ | shipped in [#202](https://github.com/henkhooft/SS3D/pull/202), owner-checked 2026-11-16; reworded to /tg/'s cell behaviour 2026-12-12 by the owner ([#1765](https://github.com/RE-SS3D/SS3D/pull/1765)) | [electricity.md](../design/electricity.md) §4–§5; [rendering-lighting.md](../design/rendering-lighting.md) §4; [electricity](../architecture/systems/electricity.md); [area](../architecture/systems/area.md) | Station power and lights matter: lose power and the room goes dark |
| M10 | **Repair and rebuild**: Re-lay floors; weld walls, windows and plating back; rebuild a wall or window from a girder; barricade; deconstruct; salvage wreckage. Done when a crew member rebuilds a blown wall and the room refills | shipped in [#254](https://github.com/henkhooft/SS3D/pull/254), owner-checked 2026-11-16 | [construction.md](../design/construction.md) §2–§11; [construction](../architecture/systems/construction.md); [structural-destruction](../architecture/systems/structural-destruction.md); [tile](../architecture/systems/tile.md) | Engineers repair and rebuild what the ops blow up, and the crew can barricade |
| M11 | **Lobby and characters**: Done when a new player connects to a random character, sets job priorities and antag opt-ins, readies up on the countdown and spawns in their job; Observe and joining late work | shipped in [#282](https://github.com/henkhooft/SS3D/pull/282), owner-tested 2026-11-16 | [lobby.md](../design/lobby.md) §2–§8; [lobby-character-window](../archive/architecture/2026-11_lobby-character-window.md); [visual brief](../archive/plans/lobby-character-window-visual-brief.md); [rounds-lobby](../architecture/systems/rounds-lobby.md) | Make your character once and keep it: name, look, the jobs you want and whether you'll play an antagonist, then ready up or join a round already running |
| M12 | **Playtest readiness**: In-round OOC column; pry open an unpowered airlock. Done when a player reads and writes OOC during a round without the Escape screen, and a crowbar gets a crew member through an airlock whose APC is dead | partial — prying shipped ([#1561](https://github.com/RE-SS3D/SS3D/pull/1561)); left: the OOC column, built and in review ([#1585](https://github.com/RE-SS3D/SS3D/pull/1585)) | [ooc-column plan](../plans/ooc-column.plan.md); [comms.md](../design/comms.md) §7; [main-hud.md](../design/main-hud.md) §4; [furniture](../architecture/systems/furniture.md) (airlocks); [electricity](../architecture/systems/electricity.md) | Chat out of character during a round without leaving the game, and pry your way out when the power dies (prying works) |
| M13 | **Fog of war**: Sight worked out tile by tile, the room behind an open door shown whole, walls seen from their near side, rounded fading edges, people shown or hidden whole. Done when the playtester's corner at 30°, 45° and 80° camera tilt shows black starting down the middle of the walls, an open airlock shows the room behind it and a shut one hides it, a person is shown whole or not at all, and `Vision.Rooms` stays under 0.5 ms a frame on the Metastation, tile steps included | partial — tile view built and owner-tuned; left: play it in a round, and bring a tile step on the Metastation under 0.5 ms (1–2 ms now, standing still is within it) | [fov.md](../design/fov.md) §2–§6; [fov-rework](../archive/architecture/2026-11_fov-rework.md); [fov](../architecture/systems/fov.md) | What you can't see is solid black that follows the walls, opening a door shows the whole room behind it, and nobody is drawn cut in half at a doorway (all working; still to be made cheaper on big maps) |
| M14 | **Disk pinpointer**: An arrow and a distance band to the disk, nothing more. Done when every operative and the Captain spawn with a pinpointer, and holding it switched on (E) in either hand shows a chip above the hands with an arrow and a band (Close, Medium, Far, or Reached within 1.5 m or when the holder carries the disk), pointing at the disk wherever it is (pocket, nested bag, locker, loaded in the nuke) and turning with the camera; a remote client holding it sees the same | shipped, owner-tested 2026-11-30 | [disk-pinpointer plan](../archive/plans/disk-pinpointer.plan.md); [antagonist-content.md](../design/antagonist-content.md) §6; [expected-content](expected-content.md) N3, C2; [gamemodes-roles-traits](../architecture/systems/gamemodes-roles-traits.md); [inventory](../architecture/systems/inventory.md) | Operatives and the Captain carry a pinpointer that shows which way the disk is and how close |
| M15 | **Drag and zero-g**: Drag bodies and loose objects; move in zero-g without magboots. Done when a crew member drags a body (Downed, Critical, dead or SSD) down a corridor and through an airlock, a conscious player being dragged breaks free by walking away, a locker or crate drags too; a player knocked off the floor in zero-g without magboots can push off a wall or grab a structure, reach the floor again, and can throw an item to change direction; a remote client sees both | shipped (mechanics), owner-tested 2026-11-30; drag animations deferred | [drag-and-zero-g plan](../archive/plans/drag-and-zero-g.plan.md); [expected-content](expected-content.md) U7, U31; [health.md](../design/health.md) §4; [armor.md](../design/armor.md) §3; [atmospherics.md](../design/atmospherics.md) §2; [networking.md](../design/networking.md) §2; [dragging](../architecture/systems/dragging.md); [entities](../architecture/systems/entities.md); [furniture](../architecture/systems/furniture.md) | Drag a wounded friend to safety, and push yourself back to the floor when you float off into space |
| M6 | Playtest 1 | pending | depends M0–M5, M1m, M1c, M1s, M8, M9, M10, M11, M12, M14, M15; [test-server.md](test-server.md) T3, T8 | Finish line: eight players play Nuke Ops rounds together on the always-on server |

## Explicitly deferred

**Feel pass, after Playtest 1** — ordered by what testers report, not decided up front:

- Aim IK at close range and when aiming at the floor
- Blood, knockdown and stagger clarity
- Drag animations: the procedural body gives the dragger a grip on the dragged body, which reaches back or is lifted by a limb ([dragging](../architecture/systems/dragging.md)); pulling heavy furniture with its own gait is still open. Clips and earlier drag gaps are listed in [humanoid-animation-pass](../architecture/2026-11_humanoid-animation-pass.md#notes-for-the-drag-pass)
- Air alarms that alarm, fire response (extinguishers)
- Frag grenades; energy weapons and ranged stuns ([combat.md](../design/combat.md) §11)
- Wall damage readable at range on authored prefabs
- Groan clips for Downed bodies (from M1s)
- Job-specific headsets and PDAs for Captain, Engineer, Doctor and Assistant (generic ones today; waits for art)
- An on-model countdown readout on the nuke, and blast damage for the furniture that doesn't take it yet (from M3)

Off the critical path — do not treat as MVP1 blockers:

- **Handcuffs and arrest** — with the station round ([mvp2-station-round.md](mvp2-station-round.md)).
- **Area-id merge on breach** — passable hole ≠ department merger.
- **Client atmos VFX Phase 2** (late-join bootstrap / AOI).
- **Round-end follow-ons** (parked by the [round-end loop](../archive/architecture/2026-11_round-end-loop.md)): cause of death on the summary, the objectives Notes panel, the gamemode-identity leak to clients, gamemode-specific round lengths, and the evacuation trigger and escape roster (MVP2).
- **Disk pinpointing beyond thin**, **full observer/ghost**, **cloning/respawn**, **evac shuttle**, shuttle as ops gate, the PDA and Traitor (the operative uplink shipped in [#1550](https://github.com/RE-SS3D/SS3D/pull/1550)), full radio stack, door rebuilding, machine fabrication, new deck into space and reinforced building ([construction.md](../design/construction.md) §14), chemistry, sec camera HUD, Malf-AI / Revolution.

## Maintenance

When child work ships, run `update-system-docs`: bump slice status, [Left for Playtest 1](#left-for-playtest-1) and the header `Current focus`, keeping each status to one line (what shipped where, or what's left; history belongs in the PR and its effort doc); refresh [INDEX.md](INDEX.md). Keep M5 ↔ test-server T4 in sync. Keep session softlocks, doors-under-MP, admin wedge tools, happy-path smoke and the 24/7 server on test-server T3/T8. After Playtest 1, turn its reports into GitHub Issues and order the feel pass from them. Disk-pinpoint and arm-announce HOW stay thin until commissioned — do not invent parallel design docs from this milestone.

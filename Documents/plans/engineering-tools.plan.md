---
name: Engineering tools
overview: Make the six basic engineering tools do what an SS13 engineer expects, ordered by what the station needs, from a survey of /tg/'s tool interactions
todos:
  - id: wire-panel
    content: "PR 1: finish the wire panel on feature/engineering (airlock and vendor wires, maintenance panels, bolts, airlock weld, forced-open sound) and close its open items"
    status: in_progress
  - id: tool-kinds
    content: "PR 2: one ToolKind on every tool item (screwdriver, wrench, crowbar, wirecutters, welder, multitool), a tool use sound each (welder fuel and lit state are done, in the welder flame PR)"
    status: pending
  - id: cable
    content: "PR 3: lay cable from a coil, cut it with wirecutters (shock when live), the multitool reads power off a cable or machine"
    status: pending
  - id: apc
    content: "PR 4: APC maintenance panel, wires, breaker reset, and the rule that the cover and the wire panel are never open together (the cover and cell swap are in power-cells.plan.md)"
    status: pending
  - id: wrench
    content: "PR 5: wrench to anchor and unanchor machines and lockers (done); connect canisters to ports (pending)"
    status: in_progress
  - id: weld-repair
    content: "PR 6 (design gate): welder repairs doors and machines; welds vents, scrubbers, lockers and firelocks shut"
    status: pending
  - id: later
    content: "Later (design gate): machine deconstruction, multitool linking, more wire sets"
    status: pending
isProject: false
---

# Engineering tools

Builds out the basic engineering tools: screwdriver, wrench, crowbar, wirecutters, welder and multitool. It follows `Documents/design/electricity.md` §3, §4, §6 and §7, `Documents/design/construction.md` §2 and §9, and `Documents/design/hacking-interface.md` (first pass: the wire panel). It serves the Engineer's "restores power" in [mvp1-nuke-ops](../milestones/mvp1-nuke-ops.md) and power in MVP2 S2. None of it is on the *Left for Playtest 1* list, so the owner decides which phases go in before Playtest 1.

The order comes from a survey of /tg/ (below). The tool work that matters most there is panels, wires, cable and anchoring. Everything else is a long tail of one-off objects.

## Where SS3D stands

| Tool | SS3D today |
|---|---|
| Screwdriver | Opens and closes airlock and vendor maintenance panels (`MaintenancePanel`, on this branch), the nuke and the Syndicate bomb |
| Wrench | Bolts machines and lockers to the floor and frees them (`FloorBolts`); the Syndicate bomb's bolts |
| Crowbar | Pries an unpowered airlock (instant, /tg/'s forced sound); construction steps; crates; wall panels |
| Wirecutters | Cuts and mends airlock and vendor wires (wire panel); the nuke; the Syndicate bomb |
| Multitool | Pulses airlock and vendor wires |
| Welder | Construction (seal, cut, repair walls, windows and plating); welds airlocks shut (this branch). Works only while lit, burns fuel and refills at a welding fuel tank (`WeldingTool`) |

Cable exists as map-authored tile objects on `TileLayer.Wire` (`ElectricCableConnectivity`), but no player can lay or cut it. The `Cables` and `ElectricalCable` items exist but nothing uses them.

## Design gates

Some phases go beyond the current design docs. Each gated phase updates its design doc in its own PR, citing /tg/ (AGENTS.md), and the owner can say no in review:

- **Wrench (PR 5):** passed for anchoring: the owner asked for it on 2026-12-10, and `construction.md` §2 now says so.
- **Welder repair beyond structures (PR 6):** `construction.md` §14 rules out machine repair. Welding vents and lockers shut isn't designed anywhere.
- **Machine deconstruction, multitool linking:** `construction.md` §14 (machine fabrication) and `hacking-interface.md` (deferred) rule them out.

PRs 2–4 are covered by the design. PR 1 went past it in two places, both the owner's calls, now written into the design docs:

- **Wires you can trace:** `hacking-interface.md` (the note at the top; 2026-12-01).
- **A full shock:** `electricity.md` §7, /tg/'s 8 s knockdown, 20 s of shaking, 4 s stutter and heart restart (2026-12-04).

## Decisions

**Tool identity (PR 2).** Today a tool is recognised in two ways: by item id (`MaintenancePanel.IsHolding(e, Items.Wirecutters)`) or by `ConstructionTool.Kind`, which only covers Welder and Crowbar. Replace both with one `ToolKind` on a plain `ToolItem` MonoBehaviour: Screwdriver, Wrench, Crowbar, Wirecutters, Welder, Multitool. It has no network state, like `ConstructionTool`, so adding it doesn't change any prefab's NetworkBehaviour cache. `ConstructionTool` keeps its interactions and reads the kind from `ToolItem`. A new tool variant, such as an operative's multitool or a power drill later, only needs the component. This is /tg/'s `tool_behaviour`. /tg/'s `toolspeed` stays out until there are faster tools.

**Tool sounds (PR 2).** Each kind gets one use sound, played by whatever starts a tool interaction. /tg/'s are `Screwdriver.ogg`, `Ratchet.ogg`, `Crowbar.ogg`, `wirecutter.ogg` and `welder.ogg` (CC-BY-SA 3.0). Downloading them needs the owner's OK, and they go in `ATTRIBUTIONS.md`.

**Welder fuel and lit state: built** ahead of PR 2, in [the welder flame PR](https://github.com/RE-SS3D/SS3D/pull/1957) (owner, 2026-12-22); the rules are in `Documents/design/construction.md` §2. It differs from what was planned here: an unlit or empty welder still offers its work and says why it won't start, and fuel goes by time lit and by hits, not by finished step, as in /tg/. Eye damage from welding is out for now; health has no eye damage.

**Cable (PR 3).** `electricity.md` §3, §6 and §7.
- **Laying:** a cable coil uses the construction placement ghost on a floor tile whose floor tile is up (plating). It places a cable on `TileLayer.Wire`, joins its neighbours, uses one length from the stack, and rebuilds the electric graph.
- **Cutting:** wirecutters on a cable tile take it off and drop one length.
- **Shock:** cutting a cable that carries power shocks you through `Electrocution.ServerShock` unless you wear insulated gloves. That's already built for the wire panel.
- **Multitool reading:** the multitool on a cable or grid machine reports what's on that run: supply, demand and stored charge. It's a short examine-style line, not a screen (`electricity.md` §8).
- Floor tiles have to come up to reach cable. `construction.md` §4 already pries floor tiles with a crowbar.

**APC (PR 4).** `electricity.md` §4.
- The screwdriver opens the APC's panel with the same `MaintenancePanel`.
- Behind it is an APC wire set in the existing wire panel: main power, backup power, AI control and ID scan. This is /tg/'s APC wire set, without the duds.
- A tripped breaker is reset by hand from the panel.
- The crowbar cover and the cell swap are planned in [power-cells.plan.md](power-cells.plan.md). This PR adds the rule that the wire panel and the cover are never open together (/tg/ `apc_tool_act.dm` `crowbar_act` refuses while the panel is open).
- Engineers know the APC wiring, as they do airlock wiring (/tg/ `TRAIT_KNOW_ENGI_WIRES`).

**Wrench (PR 5).** The anchoring half is built (owner, 2026-12-10; `construction.md` §2, Securing furniture). Canisters are the rest: in /tg/ a wrench connects them to a port, and they are not anchored otherwise.
- Anchor and unanchor the portable generator, canisters and vending machines: a timed step with a ratchet sound.
- An unanchored machine can be dragged and doesn't connect to the cable or pipe network. Generators only work when anchored; a canister vents wherever it stands.
- In /tg/, nearly all wrench use (139 of 256) is anchoring, so this is the wrench's real job.
- Connecting a canister to a port uses the same step on a port tile.

**Welder repair and weld-shut (PR 6, design gate).**
- The welder repairs a damaged airlock or machine to full, using the construction work cue.
- Weld-shut (already built for airlocks) extends to vents, scrubbers, lockers and firelocks. That's /tg/'s full weld-shut list, minus the ones SS3D doesn't have.

**Later (design gates).**
- **Machine deconstruction:** screwdriver opens the panel, crowbar pulls the board, and the frame drops. It needs boards and a machine-frame recipe, which is the start of machine fabrication.
- **Multitool linking:** /tg/'s buffer (56 of 141 multitool uses) links pads to consoles, turrets to controls and sensors to monitors. SS3D has few linked devices yet.
- **More wire sets:** air alarm, emitter, autolathe and so on. /tg/ has 30. Each is a `WireSets.For` entry plus the machine's `IWiredMachine` effects, so they're cheap once a machine needs one.

## Open items carried from PR 1

From the wire panel work on `feature/engineering`, not checked in game yet:
- The weld mesh's position on the door.
- The arc shows only after the server confirms.

Done on the branch: door lights follow wire power; shocks spark (/tg/ sparks1–4); examine lines for an open hatch, dropped bolts and welds; the external airlock is now the owner's emergency airlock (`Tools/export_newairlocks.py`), with a blend-shape hatch and weld beads; the secure and secure maintenance airlocks were added.

## Verification

Each PR is held until the owner has looked in game (standing rule). After that:
- EditMode tests for the pure parts (wire effects, cable graph after lay and cut, fuel use).
- One PlayMode scenario per PR: cut a powered cable without gloves and get shocked, splice it and the room's lights come back (`electricity.md` §10 example B); open an APC, cut main power, and the area goes to Emergency.
- Each PR runs update-system-docs for `systems/electricity.md`, `systems/construction.md` and `systems/machine-interface.md`.

## Appendix: the /tg/ survey

tgstation master at commit `b2348f08`, 7,511 `.dm` files. The survey counts every `<tool>_act` / `<tool>_act_secondary` proc definition, plus about 314 older inline `tool_behaviour ==` checks outside those procs. Each definition is sorted by a keyword match on its body, so the behaviour rows are close but not exact. "Other" is what the keywords missed.

| Tool | Definitions | Main behaviours (count) |
|---|---|---|
| Screwdriver | 270 | open/close maintenance panel 124 · other 57 · disassemble 19 · remove a part 17 · construction step 11 · settings 11 |
| Wrench | 256 | anchor/unanchor 139 · disassemble 52 · other 31 · rotate 8 · settings 7 |
| Crowbar | 200 | pry out board / deconstruct machine 87 · pry or force open (doors, tiles, lids) 44 · other 17 · disassemble 15 · remove a part 9 |
| Multitool | 141 | buffer linking 56 · settings · read power and status · pulse wires |
| Welder | 109 | repair 35 · cut apart 20 · weld shut 13 · construction steps |
| Wirecutters | 67 | cut cable, grilles and wire 28 · disassemble; wire hacking covers 30 machine wire sets through one shared system |
| Analyzer | 8 | gas scan |

Total: 1,049 definitions. Grouped by what the player does, that comes to about 30 distinct interactions. Most of the count is the same interaction repeated on another object.

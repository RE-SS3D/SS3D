---
name: Overpressured canisters and pipes
overview: Canisters and pipes strain audibly when their gas gets too hot or too dense, then burst if nobody brings the pressure down (design/atmospherics.md §6 and §8)
todos:
  - id: canister-limits
    content: "PR 1: canister pressure limit, fire damage to the casing, and gas that warms up with the room, all through the existing casing damage, leak and burst"
    status: completed
  - id: canister-warning
    content: "PR 1: creaking sound, examine line and panel limit while a canister is over its limit"
    status: completed
  - id: canister-checks
    content: "PR 1: EditMode tests, one PlayMode scenario, design and system-map sync, admin inspector rows to heat and pressurise a canister, owner hand test (straining, bursting, plasma against CO2)"
    status: completed
  - id: pipe-strain
    content: "PR 2: pipe rating, strain per line, weighted pick of the segment that will fail, recovery when the pressure drops"
    status: completed
  - id: pipe-rupture
    content: "PR 2: the ruptured segment stays in the line as an open end that vents into its tile through the matter ledger"
    status: completed
  - id: pipe-floor
    content: "PR 2: a rupture under the floor destroys the floor tile above it; the plating stays"
    status: completed
  - id: pipe-look
    content: "PR 2: creak and hiss at the straining segment, gas jet and broken-pipe models after the rupture, meter and examine lines"
    status: completed
  - id: pipe-repair
    content: "PR 2: a welder repairs a ruptured segment in place"
    status: completed
  - id: pipe-checks
    content: "PR 2: EditMode tests, PlayMode scenario, mppm late-join check, design and system-map sync, owner hand test"
    status: completed
isProject: false
---

# Overpressured canisters and pipes

Today nothing in the atmospherics network can fail from pressure. A canister holds any pressure, a fire doesn't hurt it, and a pipe can't break at all. This plan gives both a limit, a warning you can hear, and a failure you can prevent. It builds `design/atmospherics.md` §8 (pipe failure) and adds to §6 (canisters), under the rule in its principles: telegraphed catastrophe over instant catastrophe.

Two PRs to `develop`. PR 1 changes the same canister code as RE-SS3D/SS3D#1790, which merged first. PR 1 (canisters) and PR 2 (pipes) don't depend on each other's code; canisters go first because most of what they need exists.

## What a player gets

- A canister that is too hot or too full creaks. Its panel and examine text say it is over its limit. Left alone it starts to leak, then bursts and dumps its gas. Opening the valve or cooling it in time saves it, but the wear stays.
- A canister standing in a hot fire wears out and bursts the same way.
- A line pushed past its rating creaks and hisses at one spot. Bring the pressure down and it recovers. Leave it and that pipe ruptures: the whole line empties into the room there.
- If the pipe ran under the floor, the rupture tears up the floor tile, so you see the broken pipe and can reach it.
- A welder closes the rupture.

## Owner decisions (2026-12-16)

1. **Canister limit** about 10,000 kPa, not /tg/'s 500,000 kPa, which play never reaches.
2. **Pipe rating** 9,000 kPa, so heat is the danger and normal pumping is safe.
3. **Which pipe fails:** random, with heat-exchange pipes more likely.
4. **Under the floor:** the gas reaches the room above, and the floor tile is destroyed.
5. **Art:** use the broken-pipe models the art repo has.
6. **Damage lowers the limit:** a canister's worn casing holds less pressure. It falls to half at the breaking point (5,000 kPa; 23,000 for a large tank), so a full canister at room temperature (4,560 kPa) still holds and the twelfth rifle round still bursts it. The half is ours to tune (`CanisterStress.WornLimitShare`).
7. **Warning before damage:** from 80% of the limit a canister groans, with no wear (`CanisterStress.WarningShare`). Over the limit it pops, wears and leaks. /tg/ warns only once the damage runs.
8. **Lamps:** green is low and red is full, the reverse of /tg/, and red blinks from the warning on.

## References

| | /tg/ | SS14 | SS3D after this plan |
|---|---|---|---|
| Canister limit | 500,000 kPa or 10,000 K (`portable_atmospherics.dm`) | None found | 10,000 kPa, no separate heat limit |
| Wear over the limit | 5–50 damage per atmos tick; in practice 5, so 18 s from new to burst | – | Same 18 s, scaled to our casing |
| Fire on the casing | 5 damage per tick above 1,273 K (`canister.dm` `atmos_expose`) | – | Same |
| Gas inside warms with the room | No | – | Yes, slowly (our addition) |
| Large tank limit | 46,000 kPa, with creaking sounds (`components/tank.dm`) | – | 46,000 kPa |
| Burst | All gas to the tile, no explosion | – | Already built, unchanged |
| Pipes | No limit or bursting found | None found | Our design (§8) |

Pressures a limit has to clear:

| Case | Pressure |
|---|---|
| Line fill at round start | 300 kPa |
| Highest pump or mixer target (`MaxTargetPressureKpa`) | 4,500 kPa |
| Full canister at 20 °C | 4,560 kPa |
| 4,500 kPa line heated by a heater at its 573 K maximum | about 8,800 kPa |
| Full canister at 573 K | about 8,900 kPa |
| **Pipe rating** | **9,000 kPa** |
| **Canister limit** (a full canister at about 640 K) | **10,000 kPa** |
| Large tank as it spawns | 23,000 kPa |

So no pump or heater bursts a line starting from 20 °C, even used together. It takes fire, the supermatter loop, or heating gas that was pumped in cold. A pump driving into a closed valve is harmless at this rating; §8 names that case, so its text changes (see Docs).

## PR 1: canisters

- **Rules** go in a pure `CanisterStress` next to `CanisterRelease`, EditMode-tested: wear per second from pressure over the limit, and from air temperature above 1,273 K. Each canister prefab carries its limit: 10,000 kPa, large tanks 46,000 kPa.
- **Wear rate:** new to burst takes 18 s at the limit, as a share of the integrity band between full and burst, so canisters and large tanks share one rule. (/tg/'s large tank wears far slower, 0.1 a tick. One rule is simpler to learn.) Higher overpressure wears faster, up to /tg/'s 10×.
- **Warming:** each tick the canister trades heat with its tile's air through `MatterLedger.HeatNow`, as the handheld tank does, at 0.0002 of the gap per second. It was 0.02, which let a 300 °C canister set off the room's air alarm within seconds, because a full one holds the heat of some 36 tiles of air (owner, 2026-12-16). Measured now: 308 s in a sealed 5×5 room, 613 s in a 7×7 one. A fire bursts a full canister in 18 s through the casing. No air, no exchange. A burst canister, or one fastened to a port (its gas belongs to the line), doesn't exchange.
- **Damage path:** `GasCanister` raises a server stress event and `CanisterDamageLink` applies it to the `BreakableDevice` as thermal damage, the way `GasTankDamageLink` does. Atmospherics must not reference StructuralDamage (`SystemsFolderCycleTests`). Leak and burst then follow from the casing as they do now.
- **Fastened canisters** share the line's pressure. The pipe rating is lower, so the line gives way first, unless the canister is worn. A canister that bursts comes off its port, as /tg/'s does; before, it stayed on and took the line's gas.
- **Warning:** a creak that repeats faster as the casing wears, an examine line ("The casing is groaning under the pressure."), and the limit on the panel next to the tank pressure.

## PR 2: pipes

**Strain.** Each pipe tick compares every line's pressure with the rating, one comparison per line. A line over it gets a strained segment and a strain value from 0 to 1. At the rating it fills in 20 s, and faster above it, up to four times. Below the rating it drains in 40 s, and then the segment is forgotten. At 1 the segment ruptures.

- **The pick:** random among the line's plain and heat-exchange pipes, with a heat-exchange pipe ten times as likely. Devices (pumps, valves, meters, ports, manifolds) don't rupture. Neither does a pipe with no air cell on its tile, such as one under a wall, because it has no room to vent into.
- **Keyed by segment, not by line.** A rebuild gives lines new ids, so strain stored on the line would reset whenever someone edits a pipe.

**Rupture.** The segment stays placed and stays in its line, marked ruptured. Each tick the line vents from it into that tile's cell through the ledger until both pressures match. Removing the segment instead would release only its own share of the gas and leave two sealed halves, so the line wouldn't empty. Keeping it also avoids a network rebuild (about 15 ms on Firststation's distribution loop). The flow reuses `CanisterRelease.ReleaseMoles`; tune it so a typical line empties over 10–30 s.

- There is no blast. Gas, wind and any fire do the harm, through the systems that already exist.
- It is an open end in both directions: in a line below room pressure, room air gets in.

**Floor.** Atmospherics raises a rupture event and StructuralDamage handles it: a floor tile (`IsBlastFloor`) on the turf layer is destroyed through the same removal a blast uses, with its debris and sound. The plating stays, so a rupture never opens the hull. Surface pipes lie on top of the floor and leave it alone.

**State for clients.** One synced list of strained and ruptured segments on the atmos subsystem, not a network component on every pipe: a station has thousands of pipes and only a handful are ever in trouble. It covers late joiners. Ruptures aren't saved with the map.

**Look and sound.**

- Our imported `AtmosphericPipes.fbx` already holds the broken models: `PipesLayer1Broken1/2`, `PipesLayer2Broken`, `PipesLayer3Broken1/2` and `PipesLayer4Broken`. Each is a 24 cm torn stub at one end of the tile. A ruptured pipe hides its normal mesh and draws one stub for each side it connects to, in the pipe's own colour, so straight pipes, corners and junctions all work. Nothing needs importing.
- Heat-exchange pipes have no broken model. Until one is made they use the surface pipe's stub (`PipesLayer4Broken`, to confirm on the prefab), and the gap goes on the art wishlist through the catalog.
- Straining: creak plus a thin hiss at the segment, audible through the floor. Ruptured: the canister's gas jet (`CanisterLeakVfx`), tinted by gas, and its hiss loop.
- Meter: its scale ends at 4,500 kPa today. Extend it past the rating, mark the rating, and show "Over pressure" while the line strains.
- Examine on a pipe: "It creaks under the pressure." or "It has burst open."

**Repair.** §8 says to cut the segment out and weld in a new one, but players can't lay pipes yet (catalog ATM5, missing). Until they can, a lit welder closes a ruptured segment in place: a 4 s timed step like the airlock weld, on the exposed pipe. Welding while gas still pours out is allowed, and with plasma in the line that is the welder's problem: the flame can light it.

## Existing code to build on

| Need | Where |
|---|---|
| Casing wear, leak, burst | `Atmospherics/Canisters/GasCanister.cs`, `CanisterRelease.cs`, `StructuralDamage/CanisterDamageLink.cs` |
| Stress and warming pattern | `Canisters/HandheldTankRules.cs`, `StructuralDamage/GasTankDamageLink.cs`, `Health/GasTankItemExtension.cs` |
| Pipe tick, gas transfer to a cell | `Pipes/AtmosPipeSimulation.cs` (`Tick`, `TryTransferMoles`) |
| Destroying a floor tile | `StructuralDamage/StructuralDamageService.Floors.cs` (`RemoveDestroyedFloor`) |
| Showing pipes once the floor is gone | `Tile/TileUnderfloorVisibility.cs` |
| Welder step | `Furniture/AirLockWeldInteraction.cs` |

## Risks

- **The supermatter loop.** A healthy engine must never strain its loop. `SupermatterBalanceTests` gets an assertion that the 1,500 MeV reference engine stays under the rating, and that a loop left without cooling passes it. If the second doesn't happen, the rating or the loop's fill is wrong and it comes back to the owner. **It didn't happen (measured 2026-12-16, owner to decide):** without cooling the loop peaks at about 2,300 kPa when the crystal delaminates after 18 minutes, because the return vent keeps its gas at 1,500 mol. With the return blocked as well it passes 9,000 kPa after 2 minutes, long before the crystal goes. The tests hold both.
- **Matter ledger.** All gas and heat moves through `TransferNow`/`HeatNow`. The new tests also check that nothing is lost across a rupture (`MatterAudit`).
- **Plasma is worse when it bursts, not sooner.** At 400 °C in a sealed 7×7 room plasma and CO2 canisters both burst after 13.2 s. The plasma then ignites: its tile reaches about 1,900 K and 1,400 kPa two seconds later, against 410 K and 200 kPa for CO2 (EditMode measurement).
- **Chain reactions.** A fire in a canister store now bursts canisters one after another. That is intended. Measured with ten plasma canisters in a burning 9×9 room (EditMode): they all burst within 18 s, the air tick stays at 0.3 ms, the worst tick of the canisters is 4 ms, and idle ones cost nothing.

## Verification

- **EditMode:** wear and strain timing, recovery, the weighted pick and its exclusions, strain surviving a rebuild, gas conserved, a rupture destroying the floor but not the plating, the heater and pump cases in the table staying safe.
- **PlayMode, one scenario per PR:** a full canister in a hot room bursts; an overheated line ruptures under a floor, empties into the room, and holds again after welding.
- **Networked, PR 2:** a client joining after the rupture sees the broken pipe and the missing tile.
- **Owner hand test before each PR opens:** the sounds give enough warning to act, and the failing pipe can be found by ear.

## Docs

- `design/atmospherics.md` §6: canister limit, fire and warming. §8: the rating, heat instead of a closed valve as the main cause, the random pick, the destroyed floor tile, and the welder repair until pipes can be laid.
- `architecture/systems/atmospherics.md` and the structural-destruction map. The "pipe rupture" item in [atmos-machinery](atmos-machinery.plan.md) points here.
- Catalog: the missing heat-exchange stub goes in the Art cell of the pipe row (ATM5), then regenerate the wishlist.

## Out of scope

Laying and cutting pipes (ATM5), damaging pipes with weapons or blasts, pressure ratings per pipe type, insulation for plain pipes (they stay fully insulated, as in /tg/), explosive canisters, and /tg/'s powered canister shielding.

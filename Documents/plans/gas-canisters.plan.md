---
name: Gas canisters
overview: Portable gas canisters and large gas tanks you can place, open by hand and shoot full of holes, which then hiss their gas into the room (catalog ATM4, first half)
todos:
  - id: art
    content: "Export Canisters.blend (Air, Oxygen, Nitrogen, CO2, Plasma, Generic) and LargeCanisters.blend (Air, Oxygen, Plasma) to FBX"
    status: completed
  - id: runtime
    content: "GasCanister: server-owned contents, release valve into the tile, /tg/ gas_leaker leak, holes at hit points, burst at /tg/'s 40% integrity"
    status: completed
  - id: damage
    content: "BreakableDevice reports each landed hit; blasts reach a floor-standing BreakableDevice as they reach wall mounts"
    status: completed
  - id: feedback
    content: "Jet VFX at each hole and the open valve, tinted by gas; hiss loop while gas escapes; spray sound on burst"
    status: completed
  - id: panel
    content: "Canister panel (tank pressure, contents, release pressure, valve) and examine lines (pressure, leaking, burst)"
    status: completed
  - id: content
    content: "Prefabs + tile assets through a tier-B recipe, Map Editor Machines palette, tests, docs sync"
    status: completed
isProject: false
---

# Gas canisters

Adds the portable gas canister and the large gas tank: catalog row **ATM4**, `design/atmospherics.md` §6. This first delivery stops short of connector ports. Wrench anchoring and plugging a canister into a port stay in [engineering-tools](engineering-tools.plan.md) PR 5, which already plans them.

## What a player gets

- Mappers place canisters (Air, Oxygen, Nitrogen, CO₂, Plasma, empty) and large tanks (Air, Oxygen, Plasma) from the Map Editor's Machines palette. Each spawns full.
- Anyone can open a canister's panel. It shows the tank pressure and contents and has a release pressure dial and a valve. With the valve open, gas pours into the room until the room reaches the release pressure.
- Shooting or hitting a canister dents it. A round that gets through leaves a hole that jets gas into the room with a hiss. More damage means a faster leak. At /tg/'s 40% integrity the canister bursts with a spray sound and dumps everything left. A plasma canister shot near a fire is a bomb.

## /tg/ reference

`code/modules/atmospherics/machinery/portable/canister.dm` and `code/datums/components/gas_leaker.dm`:

| | /tg/ | SS3D |
|---|---|---|
| Volume | 2000 L (tank 2500 L) | 2.0 (2.5 = one tile, so the same 0.8 tile ratio); large tank 2.5 |
| Fill | `maximum_pressure` 90 atm × `filled`: 0.5 for air, O₂, N₂, CO₂ and plasma; 1 only for exotic gases SS3D doesn't simulate (helium, freon and the like). SS14's air canister holds about the same (2769 mol in 1500 L at 20 °C, about 44 atm) | 45 atm at 20 °C (half full) for canisters, tank 46 MPa × 0.5 safety margin |
| Integrity | 300, breaks at `integrity_failure` 0.4; tank 800, 0.2 | `BreakableDevice` 38.6 (the 12th M4 round, /tg/), tank 137; broken = burst |
| Leak | `gas_leaker`: below 90% integrity, `release_gas_to(turf, pressure, (1 − integrity) × 0.01)` every 0.5 s atmos tick; tank 0.05 | Same formula per 0.2 s tick, scaled to the shorter tick, with integrity mapped onto /tg/'s 0.4–1 band |
| Burst | `canister_break()`: all gas to the turf, `spray.ogg`, density off, sprite rotated | All gas to the tile, spray sound, lights off, stays as a broken canister that still blocks its tile (a departure: the 3D casing is still standing there) |
| Valve | `release_gas_to(turf, release_pressure)`, release pressure 0.1–25 atm, default 1 atm, 10 kPa friction | Same |

**3D addition, not a departure:** in /tg/ the leak comes from the sprite as a whole. Here each hit that lands on the casing leaves a hole at the point it struck (up to four), and a damaged canister leaks from the first hole, not only once it passes 90% integrity. That way the first shot is visible and audible, as the owner asked (2026-12-08). The overall leak rate follows /tg/'s formula, with a floor of one fifth of the leak rate once the casing has any hole. The floor doesn't grow with more holes: /tg/'s curve overtakes it around the fourth rifle round and keeps speeding the leak up until the burst.

## Design

- **Entity:** a `FurnitureBase` tile object like the vending machines. Canisters can be dragged (2026-12-10: /tg/ canisters start unanchored) and vent where they stand; the large tanks are fixed. Wrench anchoring comes with engineering-tools PR 5. Its `TileObjectSo` is `indestructible`, so the furniture-integrity path never removes it: all damage goes through its `BreakableDevice`.
- **`GasCanister`** (`Systems/Atmospherics/Canisters/`): server-owned moles for the four simulated gases plus a temperature. It registers as an `IAtmosTurfDevice` (`AtmosSubSystem.RegisterTurfDevice`), a tick list for devices with no pipe, so it ticks after turf diffusion and the pipe devices. `AtmosPortRegistry` consumers assume a pipe, so a pipeless canister stays out of it. Each tick it releases through the valve, then through the leak, into its own tile with `TryAddMolesAtTemperature`. Clients see a synced pressure, a leak level and the hole positions; they never see moles.
- **`CanisterRelease`** (pure, EditMode-tested): `release_gas_to` and the leak rate as functions of pressures, volumes and integrity.
- **Damage:** `BreakableDevice` raises a server event per landed hit (point, normal, force, kind). Ranged and melee already find devices through `BreakableDeviceResolver`. Blasts currently reach only wall mounts (`DamageMountedDevices`), so the `FurnitureBase` occupant is added there too.
- **Feedback:** a code-built particle jet (`CanisterLeakVfx`) at each hole and at the valve nozzle when open, pointing out along the hit normal, coloured from the gas's `GasVisualProfile` in the gas registry (its glow colour if it glows, else its fog colour, else a pale vapour: white for air, oxygen and nitrogen, dark for CO₂, purple for plasma), and sized by leak level. The gas itself shows in the existing atmos fog once it reaches the tile. The hiss is SS14's `Ambience/Objects/gas_hiss.ogg` (CC-BY-4.0) through the ambient machine loop (`IAmbientLoopState`); the burst plays SS14's `Effects/spray.ogg`.
- **Panel:** a machine-interface panel cloned from the pump's: tank pressure, a gas breakdown built from the gas registry (`GasPanelReadings.BuildRows()`), a release pressure stepper (0.1–25 atm), and the valve toggle. Saved setup: valve and release pressure (`IPersistentSetup`). Contents aren't saved: a loaded map spawns canisters full.

## Owner questions

1. **Large tanks without pipes:** /tg/'s large tank is a stationary pipe-connected store with no valve of its own. Until ports land, this plan gives it the canister's valve and panel so it does something. The alternative is a tank with no valve that only leaks when shot. Decided 2026-12-08: keep the valve and panel until connector ports land (engineering-tools PR 5), then revisit.
2. **Shots to burst:** decided 2026-12-08: match /tg/, the twelfth rifle round bursts a canister. Integrity is derived from the M4 round after steel resistance (`GasCanisterPrefabSetup.CanisterIntegrity`, 38.6); a large tank takes /tg/'s 640/180 of that (about 41 rounds).

## Out of scope

Connector ports and filling from a pipe line, wrench anchoring, holding a gas tank in the canister, the gas analyzer item, gases SS3D doesn't simulate (N₂O, BZ, tritium and the rest stay un-imported), and canister labelling.

## Implementation notes

- **The damage side is a separate component.** `CanisterDamageLink` (in `StructuralDamage/`) turns `BreakableDevice` hits into holes, the casing's wear into the leak rate and the break into a burst. `GasCanister` takes only plain server calls. If the canister referenced `BreakableDevice` directly, Atmospherics and StructuralDamage would depend on each other, and `SystemsFolderCycleTests` (ratchet 50) would fail. This also mirrors /tg/, where `gas_leaker` is an element attached to the canister.
- **The release stepper moves 50 kPa a click** (`CanisterRelease.ReleaseStepKpa`) across /tg/'s 10–2533 kPa range.
- **The panel refreshes on the machine-interface tick (5 Hz) while it is open,** so the canister raises no state event. It reads the room pressure the canister sampled on its last atmos tick.
- **Not yet checked in game:** placing a canister, shooting it, the jets, the hiss and the burst all need the owner's hand test.

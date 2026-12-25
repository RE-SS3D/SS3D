---
name: Power and charging, /tg/ parity follow-ups
overview: What /tg/station's power cells and charging do that SS3D doesn't yet. Cables, electrocution and grid events are not covered.
todos:
  - id: apc-wires
    content: "APC wire panel: the wires electricity.md §4 describes"
    status: pending
  - id: apc-repair
    content: "Repair, rebuild and take apart an APC (ENG6)"
    status: pending
  - id: generator-fuel
    content: "Generators burn fuel, have four power levels and can overheat (ENG2)"
    status: completed
---

# Power and charging: what /tg/ does that we don't

Compared on 2026-12-12 with tgstation `code/modules/power/`. Already matching: cells and megacells, the APC's cell and its cover, low-cell cuts, staged refilling, the cell charger, Off / On / Auto channels with a main breaker and a charge switch, the 90% start, light and airlock draws, ten-minute fixture batteries, and SMES capacity and rates. Since then: building an SMES, taking it apart and swapping its cells (#1879), the supermatter engine (#1790), and generators that burn plasma sheets, with four power levels and a fifth that overheats (ENG2).

The sparse /tg/ copy used had no APC wire datum, random events or energy guns, so read those before building them.

## Next

| /tg/ has | SS3D now | /tg/ source |
|---|---|---|
| APC wires to cut and pulse | None, though [electricity.md](../design/electricity.md) §4 describes them | `code/datums/wires/apc.dm` |
| Repair, rebuild and take apart an APC | A broken APC stays broken (ENG6) | `code/modules/power/apc/apc_tool_act.dm` |

## Later: each needs another system first

| /tg/ has | SS3D now | /tg/ source |
|---|---|---|
| Power alarm below 30%, cleared above 75% | None; wants a power console | `code/modules/power/apc/` |
| Lights dim below 30% to save power | None | `code/modules/power/lighting/` |
| EMP, emag, AI takeover and a remote control console | None | `code/modules/power/apc/` |
| Some bulbs broken at round start, hot bulbs burn hands, night shift, red on fire alarm | None | `code/modules/power/lighting/` |
| A solar tracking console, and arrays on every map | A tracker beacon, no console, no array on `classic-ministation` (ENG3) | `code/modules/power/solar.dm` |
| Other engines (singularity, tesla, thermoelectric) | None; the supermatter is the main engine | `code/modules/power/singularity/` |

## Owner's call

| /tg/ has | SS3D now | Why it waits |
|---|---|---|
| An SMES charges through its own input terminal, so generators feed the SMES and the SMES feeds the station (`code/modules/power/terminal.dm`) | One shared cable ([electricity.md](../design/electricity.md) §3) | Every map's wiring would be redone |

## Kept out

| /tg/ has | Why |
|---|---|
| Weapon recharger, swappable cells in gear, cyborg dock, rigged cells that explode | [electricity.md](../design/electricity.md) §11 leaves handheld power out |

## Differences kept on purpose

- A cut channel comes back 5% past its threshold, so it doesn't flicker.
- The APC cover is not ID-locked, and prying it takes 2 seconds.
- The cell charger takes a cell while it has no power.
- A plasma sheet lasts 180 seconds at a generator's first level. /tg/'s `time_per_sheet` is 180 too, but counts two-second machine ticks, so there it is six minutes.
- A multitool behind the open hatch takes a generator's limiter out, since there is no emag. `FuelPowerGenerator` already takes one (`IEmaggable`) for when there is.
- Uranium fuel (the SUPERPACMAN) and upgrading a generator with better parts aren't built.
- An SMES starts full, at /tg/'s 50 MJ, unless the map sets its charge (`SmesController.Setup.cs` `chargePercent`; Firststation sets its own). On the small `classic-ministation` that is about two hours without a generator (estimated from prefab ratings); larger maps draw more. Starting it partly charged ([ENG1](../milestones/expected-content-station.md), decision 8) stays with that slice.

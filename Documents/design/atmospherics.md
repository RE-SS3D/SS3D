# Atmospherics — design document

> Status: active

Gives a real spec to a system every other doc leans on: chemistry's gas release (`chemistry.md` §6), armor's suit breach (`armor.md` §3), health's environmental damage (`health.md` §2), explosives' breach into atmosphere (`explosives-destruction.md` §4) and shuttles' hull breach (`shuttles.md` §6) all point at "the atmosphere" as the thing that reacts. This doc defines what that atmosphere is, how gas moves through open rooms and through pipes, how the station keeps it breathable, and how it burns.

## 1. Design philosophy

The recurring test: is this a real simulation, or a shortcut wearing a science coat? Per-tile pressure equalization and heat exchange driven by each gas's real specific heat pass that test, and they're the core of this doc.

- **Real properties, not authored flags.** A gas has a real molar mass and specific heat, and the simulation reads them. A player could in principle predict what a gas will do from what it is.
- **A curated set of gases.** The station's atmosphere is made of a small, deliberate list of gases, each one there because it does something a player cares about — something to breathe, something to suffocate in, something that burns. A gas can be **linked to a reagent** where that link is meaningful (plasma gas and liquid plasma are the same substance to chemistry and to atmosphere), but not every reagent can become a gas.
- **Air moves as air.** A pressure difference pushes bulk flow through open rooms and through pipes alike, so a breach pulls a room empty rather than letting it slowly seep. Pipes stay a separate model because a sealed, pump-driven run behaves like one shared, well-mixed volume; open rooms keep tile-by-tile flow, because where the air is matters there.
- **Telegraphed catastrophe over instant catastrophe.** Same standard explosives' structural stages run — a fire spreads, a pipe strains before it bursts, and someone has time to notice.

## 2. Open-tile simulation

Every tile carries a gas mixture: an amount of each gas present, and one temperature.

- **Pressure equalizes** between adjacent open tiles per the ideal gas law. Walls and closed doors block it; an open door, a breach or a vent lets it through.
- **Moving air is wind.** Flow between tiles has speed and direction. It pushes people and loose items toward low pressure: a tug across the room, and close to a breach a gale that carries off anyone not leaning into it, unless they wear active magboots (`armor.md` §3). It carries the gas with it, so a burning or poisoned mixture travels with the draught.
- **Wind has counterplay away from the hole.** Players must be able to fight their way out of a breach or in through a door onto one (playtest 2026-12-06). Standing feet grip: you can walk against the tug and run against stronger wind. Only a gale knocks you down, and only if it keeps blowing for a moment, so a door's first gust staggers you instead. Once you're back on your feet you get a few seconds to move before the wind can floor you again. Walking into the wind braces you (owner, 2026-12-14): however hard it blows, you keep a quarter of your speed against it and it doesn't knock you down, so you can fight your way in through a door opened from a vacuum. A sudden hull breach still takes whoever stands, turns away or goes with it: decompression catches the unready, not the ones already leaning in. Lying down, you're held only near the hole and slide slower than loose items do. /tg/station's space wind pulls any mob toward the breach once the pressure difference beats its resistance. The grip, the sustained-gust knockdown and the get-up grace are a departure from that, so that a 3D body walking on its own feet keeps counterplay.
- **Gases mix by their own share of the pressure.** Two neighbouring tiles at the same total pressure still exchange gases if their mixtures differ — a pocket of breathable air in a room full of nitrogen doesn't sit there forever just because the pressures match. It thins out.
- **Heat equalizes** per each gas's own specific heat, so a hot, thin mixture cools quickly and a dense one holds its heat.
- **Space is a sink.** A tile open to space loses its gas outward until it's vacuum, and its heat with it; that's what makes a hull breach dangerous.

The rest of this doc builds on this layer.

## 3. The gas set

The baseline gases: **oxygen** and **nitrogen** (breathable air), **carbon dioxide** (what you breathe out, and what makes a sealed room slowly go bad), **plasma** (toxic and flammable), and **water vapour** (what a hot spill or a boiling pot gives off; it condenses back into water on a cold floor and leaves it wet, as /tg/'s `water_vapor` does), and **tobacco smoke** (harmless, but a room full of smokers turns hazy and makes people cough: `smoking.md` §6a). Each has a real molar mass and a specific heat tuned for play, in joules, as /tg/'s are (`gas_types.dm`): fires are tuned on them. Below 30 °C the station's walls slowly take up water vapour, as /tg/'s condensation consumes it, so a drying spill doesn't fog a room; a boiling pot outpaces them and steams, and only dense steam or a cold room condenses back into water. A gas is the gas form of a chemistry reagent (`chemistry.md` §2), so the same substance can be a puddle on the floor or vapour in the air.

New gases join the set only when they bring something a player can do or must survive. A gas linked to a reagent (§1) is how chemistry's gas release lands in the room (`chemistry.md` §6): a reaction that releases a linked substance as gas adds that gas to the tile's mixture.

Breathing reads this mixture directly (`health.md` §2): too little oxygen and oxy debt rises; low pressure damages the lungs; plasma adds toxin.

## 4. Vents, scrubbers and air alarms

The station keeps its own air breathable, room by room.

- **Vents** pump air from the distribution pipe network into a room. Each has /tg/'s two pressure checks, switched separately (`vent_pump.dm`): the **room** check stops it once the room is at its target, and the **pipe** check stops it once its line is down to a minimum. A room's vents check the room. An engine chamber's vents check the pipe instead, so cold gas keeps coming however hot and dense the chamber gets; a vent that waits for an overheated chamber's pressure to fall never opens again (owner, 2026-12-17). Both pressures run up to 5,066 kPa, 50 atmospheres. They step by 10 kPa, and clicking the number lets you type one. A vent can be **overclocked** on its panel, as in /tg/ (`vent_pump.dm`): it then pushes past the 50 atmospheres, but its fan wears out while it runs and breaks after a minute and forty seconds. That helps only with the room check off: with it on, the vent still stops at its target and wears its fan for nothing, and its panel says so. A broken vent does nothing until someone repairs its fan with a screwdriver, ten seconds for a broken one and less for a worn one. Breaking ends the overclock, so a repaired vent comes back at its normal speed; one repaired before it breaks is still overclocked, as in /tg/. Examining the vent tells how worn the fan is.
- **Scrubbers** pull the gases they are set to out of a room into a waste network. The default is carbon dioxide only, as in /tg/ (owner, 2026-12-23), so a plasma leak stays in the room until someone switches the toxins filter on, at the scrubber or with the alarm's Contaminated mode. Tobacco smoke goes with the carbon dioxide, but slowly (`smoking.md` §6a). Gas in a room keeps mixing toward them, so scrubbers clear a whole room, not just their own tile: with toxins on, three scrubbers on normal flow take a heavy plasma leak in a ten-by-ten room under the alarm's limit in a few minutes. A scrubber can also **siphon**, taking every gas whatever its filters say, and run **wide**, pulling from the open tiles around it as well as its own, each at its full rate. Walls and shut doors bound its reach. /tg/ charges more power for running wide; here it costs the same.
- **Their lights tell what they're doing**, from Paradise's sprites with /tg/'s two extra vent states (owner, 2026-12-27). Both sit in the floor, so they need a laid one: neither can be placed on grass or dirt, nor those laid under one (owner, 2026-12-27).
  - A **vent** that is on has a blue light running round its frame, leaving a fading trail behind it like the phosphor of an old screen. Overclocked, the light runs about twice as fast and an orange light blinks on either side. Broken, only a red light blinks on either side.
  - A **scrubber** on its filters has lights running round its outer ring with the same trail, over dark glass. Running wide lights its inner ring as well. Siphoning, every light on it pulls in toward the middle: green, or red when it siphons wide. The disc the pull sweeps across is drawn only then.
  - Without power, or switched off, both are dark, except that a broken vent with power blinks red even when switched off. A vent's fan turns fast while gas moves and slowly while it waits; the light doesn't change with it.
- **Air alarms** are the room's brain. Each one watches the air in **its area** (`area.md` §4) and drives that area's vents and scrubbers. An engineer picks its **mode** on its screen, from /tg/'s (`air_alarm_modes.dm`; Flood and Vent Siphon, which take an emag there, are left for later):

| Mode | Vents | Scrubbers |
|---|---|---|
| **Filtering** (normal) | fill to 1 atmosphere | take carbon dioxide |
| **Contaminated** | fill to 1 atmosphere | take carbon dioxide and anything toxic, wide and fast |
| **Draught** | fill to 2 atmospheres | siphon |
| **Refill** | fill to 3 atmospheres | take carbon dioxide |
| **Cycle** | off | siphon, wide and fast; once the room is under 5% of an atmosphere the alarm goes back to Filtering |
| **Siphon** | off | siphon |
| **Panic Siphon** | off | siphon, wide and fast |
| **Off** | off | off |

  A mode overwrites what was set on single devices, so a room with its own settings (an engine chamber) keeps them only until someone presses one. Scrubber speed is SS3D's own setting: where /tg/ only goes wide, "fast" also means full speed here.
- **Each vent and scrubber can be set from its room's alarm**, with everything its own panel has: a vent's two pressures, its checks and its overclock, a scrubber's filters, speed, siphon and wide.
- **A gas sensor lets an alarm hang outside the room it watches.** It is a small wall panel, for a chamber nobody stands in. The alarms of its area read the air in front of it instead of the air in front of themselves; with several, each alarm reads the nearest. /tg/ links alarm and sensor by hand with a multitool; here sharing an area is enough. A sensor with no power, or a smashed one, leaves its alarm with no reading, not with the safe air outside.
- **Warnings can be switched off** on an alarm (/tg/ `tlv_no_checks`), for a chamber whose ordinary air would set it off, such as a supermatter's pure nitrogen. It still shows its readings, and says its warnings are off.
- **Every vent and scrubber the alarm drives is listed with its own pressures**: the room's pressure on its tile and the pressure in the line behind it, as /tg/'s air alarm lists each one's external and internal pressure. A vent that can't fill the room because its line is empty shows it at a glance.
- **Settings step, and run to their ends in one press.** A machine's setting moves one step per click, ten with Shift held, and MIN and MAX set it to the end of its range. A scrubber's rate reads as the moles a second it pulls at full power, not litres.

**An alarm actually alarms.** When its area's air goes bad — pressure dropping, oxygen low, plasma present, too hot — it sounds and lights up, so the people inside know to leave or put a mask on. That's the cheapest, most legible survival information on the station, and it costs no HUD chrome: the alarm on the wall is the readout.

**The handheld gas analyzer is the spot check.** Used on the tile in front of you, or on a gas tank or canister, it reads that one mixture: pressure, temperature, and each gas's share. The reading goes to the holder alone and resolves at once, the same instant-readout stance as chemistry's analyzer (`chemistry.md` §7). Alarms, meters and pump gauges stay the main readout, because they're on the wall and on the pipe where everyone can see them; the analyzer answers the questions they can't, such as what's in this canister, whether the air here is safe to breathe, and how much is left in this tank. It reads only what its holder can reach, as in /tg/: not the air behind a shut door. Engineers spawn with one until the atmospheric technician job exists, and the YouTool vendor sells more (owner, 2026-12-25). With the analyzer in hand, a click on a canister or a pump reads its gas instead of opening its panel, as in /tg/; an empty hand still opens the panel.

## 5. Fire

**Plasma burns.** A tile with enough plasma and oxygen, hot enough, ignites: the burn consumes both, produces carbon dioxide and a lot of heat, and the heat spreads to neighbouring tiles through the same heat equalization as §2 — which can ignite the next tile's mixture. That's how a fire spreads: through real fuel, real oxygen and real heat, not a fire object with a spread rule.

- **A fire stops when it runs out of something.** Vent the room to space, scrub the plasma, or let it eat the oxygen, and it goes out.
- **Fire burns people.** Standing in a burning tile is heat exposure (`health.md` §2), reduced by environmental protection (`armor.md` §1).
- **Sources.** A spark, an explosion (`explosives-destruction.md` §5) or an electrical fault (`electricity.md` §6) can ignite a mixture that's ready to burn. This follows /tg/'s `hotspot_expose`: a source hotter than plasma's ignition point (373 K) lights a tile that holds more than 0.5 mol each of oxygen and plasma. Sparks come from a shock, a machine breaking, and a light bulb that breaks while it's lit; a broken light that still has power sparks again every three to nine minutes, so a plasma leak in a room with a shot-out light is a fire waiting to happen. Every tile an explosion reaches catches. A flamethrower lights every tile its spray crosses, and burning napalm keeps lighting its own tile, at /tg/ `default_ignite`'s (tank temperature × 2) + 380 K. A lit welder, held or left lying, lights the tile it's on, at /tg/ `open_flame`'s 700 K (`construction.md` §2). An ordinary bullet never ignites airborne plasma, even where it sparks on steel, as in /tg/; shooting out a light can, through the light's own spark, and shooting spilled welding fuel or oil starts a floor liquid fire (`cleaning.md` §2) whose flames can then light plasma over it.
- **Burning liquid is a source too.** Welding fuel or oil burning on the floor lights plasma in the air over it, and the same sparks, blasts and flames that light plasma light fuel lying on the floor (`cleaning.md` §2).
- **A tile that catches burns at its source's temperature**, as a /tg/ hotspot does, not just past the ignition point: a tile lifted only just past 373 K would lose the heat to its neighbours before it burned.
- **Every flammable liquid burns alike.** Welding fuel, oil and liquid plasma on a floor burn by one fuel fire, with the same heat a litre, and a fire short of oxygen burns low, only the fuel it has oxygen for (`cleaning.md` §2).

The response to a fire is to contain it, then take away what it needs: firelocks seal the room (below), people leave, and someone vents or scrubs the room or puts the flames out with an extinguisher.

### Fire alarms and firelocks

**Firelocks** are emergency shutters that sit in doorways between areas, open and out of the way in normal running. Open, the shutter's top shows as a low plate across the doorway, so you can see which doors have one. They have no access lock: they aren't there to keep people out, only to hold air in.

**They close on their own** when the air beside them turns dangerous, on either side:

- **Fire** — the air is hot enough to burn, or the area's **fire alarm** sounds. A fire alarm is a wall pull-handle in each area (`area.md` §5), which needs power: anyone can pull it, it trips by itself when its area is burning, and while it sounds every firelock in the area closes. One that loses its power falls silent and lets its firelocks go, unless the air itself still holds them shut; it sounds again when the power returns. Resetting it silences it for 10 s even if the fire still burns.
- **Any air that could hurt someone** — too thin, too dense, freezing (below 260 K), short of oxygen, or carrying plasma or too much carbon dioxide: the same limits that set off an air alarm (§4), so the panel on the wall and the doors always agree. A breached room's firelocks close as its pressure falls below 80 kPa, well before anyone beyond them has to run. This goes further than /tg/, whose firelocks answer only to heat and cold (owner, 2026-12-10): a venting room here empties long before it freezes.

**A firelock contains a breach to its room.** A breach (§2) pulls the air of every tile connected to it toward space. When the firelocks around a breached room close, that room becomes the only thing venting: the rooms beyond them keep their air, and the wind stops at the shutter. This is what turns a hole in the hull from a station-wide decompression into one dead room that Engineering can seal and refill. It only holds where the shutters are: a blast that opens a wall between two rooms (`explosives-destruction.md` §4) joins their air beside the doorway, not through it, so both rooms vent until the wall is patched. A storage chamber opened to the station (§6) is contained the same way.

**An airlock inside a closed firelock won't open**, by hand or on approach, until the firelock does; one left open can still close. **Getting through a closed firelock** takes a crowbar, or the station AI, which can lift one for a few seconds with the door it stands across (`ai-cyborgs.md` §3). Prying it open holds it open while you stand in it; step through and it closes behind you 2 s later (/tg/'s delay for a pry nobody holds; owner, 2026-12-14), so it doesn't drop on your heels while you're still in the draught. Bare hands can only knock. While it's held open, air rushes through it like any open door, so walking out of a breached room costs the next room a gust and some pressure. The firelocks open again by themselves once the air on both sides is safe and the fire alarm has been reset. Anyone can reset a fire alarm by hand, but a firelock whose own air is still bad stays shut.

**Emergency beacons** are the rotating red lights on the walls. They stick out from the wall and sweep the room with two beams while their area's fire alarm rings or bad air holds one of its firelocks shut, so anyone who walks in knows at a glance that something is wrong. While they turn, the area's ordinary lights drop to their dim red emergency glow, even with the power on, so a crisis looks like one. The two mean different things: dim red alone is a power cut (`electricity.md`), and a turning beacon is danger. A power cut by itself doesn't start the beacons, but they run on their own batteries, so danger in a blackout still does. A broken one stays dark.

### Fire extinguishers

A handheld extinguisher, kept in wall cabinets along corridors and in departments. Spraying it covers a short cone, three tiles, in front of you: it puts out the fire on those tiles, burning liquid on the floor included, cools their air, and leaves the floor wet (`cleaning.md` §3). It doesn't remove the fuel, so plasma left hot enough, or fuel on the floor, can catch again; a fire is out for good only when the room is vented, scrubbed, or cooled below burning. An extinguisher holds a limited charge, twenty sprays, refilled from a water tank; examine says when it's empty, not how many are left (owner, 2026-12-25). It has a safety, on until you take it off: then your other hand takes the horn and points it ahead, so anyone can see it's live. That hand has to be free, and can't do anything else until the safety is back on; the safety also goes on by itself when the extinguisher leaves your hands. You turn to face what you spray, even on the move. With the safety off, holding the right button aims it as a gun: you and the horn follow the cursor, and a click sprays there, whatever is under it. A click without aiming sprays too, and a right click on something out of reach opens no menu for it (owner, 2026-12-25). And like any heavy thing it can be swung. Walls and shut doors stop the spray, and it also puts out burning fuel and people. Sprayed while floating in zero gravity, it pushes you the opposite way.

An extinguisher is a pressure vessel too. A round or a blade that gets through it leaves a hole its water sprays out of, cooling the tile it is on, until it is empty about nine seconds later, much as a handheld gas tank is; loose, it flies about on the jet (§6, Punctures push). Enough damage, a blast's too, ruptures it, and a ruptured one can't be refilled. /tg/'s can't be damaged this way; the 3D addition matches the gas tanks'.

A cabinet holds one extinguisher behind a glass door. You open and shut the door like a locker's; with it open, click the extinguisher to take it, or the cabinet with one in hand to put it back. Cabinets have no lock: anyone may grab one.

## 6. Pipe networks — bulk flow vs. open diffusion

Two regimes: open rooms keep pressure and gas per tile, so a gradient, a front and a draught all exist; a sealed, pump-driven pipe at game-tick timescales behaves close to one shared, well-mixed volume. Modeling them differently isn't a shortcut, it's the physically correct call for each case.

**A pipe network** is a connected run of pipe segments (one tile per segment), holding one pooled mixture and total volume. Welding a segment in or cutting one out changes which pipes form one network.

- **Distribution and waste are separate networks** on a normal station: vents draw from one, scrubbers feed the other (§4).
- **Gas pipes only.** Liquid plumbing is out of scope (§12).
- **Gas stays when the plumbing changes.** Joining two networks pools their gas, splitting one shares its gas between the pieces, and a removed segment lets its share out into the room.
- **Gas burns in a pipe too.** A line holding plasma and oxygen past the ignition point burns by §5's rule, and so would a canister or tank, as in /tg/. A waste line that has drawn in a fire can carry one.

### Pipe lines

Each tile carries up to four lines, and a pipe's name says what plugs into it, so an engineer can read a run without tracing it.

- **Supply** feeds vents.
- **Waste** takes what scrubbers pull.
- **Mixed** takes both, so a scrubber can feed a vent directly.
- **Surface** runs above the floor, where people can reach it. Pumps, valves and the larger machines sit on this line.

The first three run under the floor. A vent or scrubber connects to the matching line on its own tile by itself; a pipe it can't use may pass through that tile without touching it.

Pipes are insulated, as /tg/'s are: the gas in a line keeps its temperature whatever room it runs through. Only heat-exchange pipes (below) trade heat with their surroundings.

### Where station air comes from

**Storage chambers** are rooms held at a fixed mix that never runs out, so oxygen and nitrogen are places on the map, with intakes, pumps and mixers feeding the distribution network from them. An intake is a scrubber that siphons, as the ones in Paradise's gas tanks are, and shows the siphon's lights; its casing is amber so nobody mistakes it for a room's. It is set at its own panel: an air alarm in the same area neither lists it nor changes it, as neither /tg/ nor Paradise leaves a tank's device on its room's alarm (owner, 2026-12-27). A chamber opened to the station keeps pouring gas into it until someone seals the breach. A map can also start a line already filled, so a station has air from the first moment of the shift.

### Pipe devices

Every device sits where a pipe would, with fixed ports, so its facing decides which way gas moves. Filters and mixers have a flat form that sits on the floor over an underfloor line, reachable without lifting the floor, and a machine form on the Surface line.

- **Manifolds** sit across the pipes running through a tile and join those lines into one network. They are how an underfloor line reaches the Surface line.
- **Valves** connect two networks while open and part them while closed. A manual valve is turned by hand; a digital valve is switched from its panel and needs power.
- **Filters** split a stream: the gases an engineer selects leave by the side port and everything else carries straight on. They offer every gas individually, unlike a scrubber, which also has a broad toxins setting. When one outlet is full the gas bound for the other keeps flowing, as in /tg/ (`filter.dm`), so a full waste canister doesn't stop an engine's cooling. A filter passes up to 2,000 litres a second, as much as a volume pump.
- **Mixers** combine two inlets at a set ratio up to a target outlet pressure, and stop if either inlet runs dry, so a bad mix can't slip out unnoticed.
- **Volume pumps** move a set amount of gas rather than chasing a target pressure.
- **Pumps and mixers top out at 4500 kPa**, /tg/'s maximum output pressure and the pressure at which a filter calls its outlet full (owner, 2026-12-13: the old 9000 had no source).
- **Running devices show it.** Pumps, filters and mixers carry a small status lamp: dark when off or unpowered, amber when on but nothing is flowing, green while gas moves. Filters and mixers hum while they run, quieter than a pump.
- **Meters** read a line's pressure on the device itself, the same "world carries the information" convention as a pump's gauge (§7).
- **Injectors** release a line's gas into the room through a floor nozzle.
- **Ignitors** make a spark on demand (§5).
- **Connector ports** let a portable canister plug into a line, as both a source and a store of gas. A canister is dragged onto the port like onto any floor, since low pipe fittings (ports, pumps, valves, filters, mixers) don't block what is dragged, as on /tg/, where they aren't dense. A wrench fastens a canister standing on a port to it and unfastens it again, as on /tg/ (`machinery/portable/portable_atmospherics.dm` `wrench_act`). It stands on the port's plate, slides onto its middle as the wrench finishes, and the port's collar comes up round its foot, so anyone can see it is fastened (owner, 2026-12-28; /tg/ draws a connector on it); examine says so too. While fastened, the canister's gas is part of the line, so the two even out, and the canister can't be moved. This is how a cooling loop is filled.
- **Heat-exchange pipes** are Surface pipes that trade heat with whatever is around them, as /tg/'s do (`code/modules/atmospherics/machinery/pipes/heat_exchange/`). In a room they warm or cool its air; laid out in space they shed heat into it, slowly, so a cooling loop needs a long run of them. They glow while the gas in them is hot, as /tg/'s do: a dull red from 500 K, brightening to orange at 2,000 K, so a heater at its highest setting just shows and an overheating engine loop shows across the room (owner, 2026-12-17). The glow follows the line's gas, so a whole run lights up together, an empty one stays dark, and insulated pipes and the junction never glow. They join a plain pipe only through a heat-exchange junction, whose flat end takes the heat-exchange run, as /tg/'s `heat_exchanging/junction.dm` (owner, 2026-12-13).
- **Thermomachines** (freezer and heater) sit on the Surface line and pull the gas in their pipe toward a set temperature, as /tg/'s do (`code/modules/atmospherics/machinery/components/unary_devices/thermomachine.dm`). They need power from the room's APC on the Environment channel, so in a brownout they keep running after the equipment has shut down. Anyone who can reach one can set it, so switching a freezer to heat is sabotage anyone in the room can do. The pipe meets them at the port on their back, from the next tile; a small panel sets the target temperature, and the heater's coil glows while it runs (owner, 2026-12-13).

### Gas canisters and large tanks

Portable canisters hold gas at high pressure: air, oxygen, nitrogen, CO₂ and plasma, plus an empty one, and large 2 m tanks of air, oxygen and plasma. They follow /tg/ (`machinery/portable/canister.dm`): a canister spawns at 45 atm, half of its 90 atm rating, and anyone can open its valve to release gas into the room up to a release pressure set between 0.1 and 25 atm. The gas it gives out is the room's from then on, so an open plasma canister floods a room exactly as a plasma leak does. A canister isn't anchored, so anyone can drag it, and it vents wherever it stands; a large tank stays where it was built, as in /tg/. The large tanks work like big canisters, with the same valve, but only a canister fits a connector port.

**Damage makes a canister leak, then burst.** This is /tg/'s `gas_leaker`: below 90% integrity the casing leaks faster the more damaged it is, and at 40% (20% for a large tank) it bursts, which for a canister is the twelfth rifle round, as in /tg/, and dumps everything left into its tile with a spray. In 3D the leak has a place: a round, blade or shrapnel that gets through the casing leaves a hole where it struck, and gas jets out of each hole with a hiss, from the first hole on. One hole all but empties a full canister in about 45 seconds and a large tank in about a minute, and every further hole speeds it up; /tg/'s rate would take many minutes, too slow for a jet that strong. This lets a player see and hear which canister was hit, and from where, before the alarm sounds. A blunt blow only dents the casing until /tg/'s 90% threshold. A burst canister stays where it stood, empty, and its valve no longer works. Unlike /tg/, where a burst canister stops blocking movement, it still blocks its tile: the 3D casing is still standing there.

**Too much pressure, or a fire, bursts it too.** A canister holds 10,000 kPa and a large tank 46,000 kPa (/tg/'s tank limit). /tg/ gives canisters 500,000 kPa, which play never reaches; ours is low enough to matter (owner, 2026-12-16). A full canister passes it at about 640 K, so heat is the danger, not filling. Over the limit the casing wears from whole to burst in 18 s, /tg/'s rate, and faster the further over it is; air above 1,273 K wears it at that same rate, as in /tg/.

- **It warns you before any damage** (owner, 2026-12-16). From 80% of its limit (8,000 kPa, a full canister at about 510 K) the casing groans now and then and nothing wears; examining it and its panel say it is close to its limit. Cool it or open the valve there and it is as good as new. /tg/ has no such stage: its large tanks pop only once the damage runs.
- **Over the limit it sounds worse.** Pops join the groans and quicken as it wears. Examining it says it is groaning, and its panel shows the limit. A worn casing starts to leak before it bursts. Opening the valve or cooling it stops the wear, but doesn't undo it.
- **Its side lamps say it too** (owner, 2026-12-16). A portable canister lights one of three lamps: green when low, yellow from 10 atm, red when full (40 atm), none when empty. Near or over its limit the red one blinks. The pressures are /tg/'s and the colours are reversed: green reads as safe. Large tanks have no lamps.
- **Damage lowers the limit** (owner, 2026-12-16): down to half for a casing about to give way. A canister that has been shot or dented fails at a lower heat than a whole one. Half is the floor so that a full canister at room temperature never destroys itself, however worn.
- **The casing insulates** (owner, 2026-12-16). The gas inside trades heat with the room very slowly (SS3D's addition; /tg/ canisters don't at all): a canister at 300 °C takes about five minutes to bring a sealed 5×5 room to the air alarm's 50 °C. So the room won't save a hot canister in time; open its valve or put it on a connector port, where it takes the line's temperature. A fire still bursts a full one in about 18 s, by wearing the casing, so a fire in a canister store takes the canisters one after another. One that bursts comes off its port, as in /tg/.

**Handheld gas tanks** (oxygen, emergency oxygen and plasma tanks) follow /tg/'s `tanks.dm`: they take structural damage from projectiles, melee strikes, blasts and heat, begin leaking below 50% integrity, and leak faster as integrity deteriorates. As a 3D extension matching canisters, piercing strikes leave directional puncture holes that jet gas immediately and continue leaking whether the tank is dropped, held in hand or equipped on a suit while still supplying internals until empty. One hole all but empties a handheld tank in 5 to 10 seconds, so its flight is short and dies away as you watch. A full oxygen tank holds 250 mol at 6 atm, 83 minutes of breathing; the emergency one 36 mol at 10 atm, 12 minutes; a plasma tank 120 mol at 3 atm. The pressures are /tg/'s, the amounts ours: /tg/'s oxygen tank holds fourteen times its emergency one, ours about seven. We cut the oxygen tank's volume and contents by half to balance it against the other tanks, because it held far more than they did. Ambient heat conducts into the internal gas and raises its pressure; extreme heat or internal overpressure (past /tg/'s 30 / 35 / 40 atm thresholds) stresses the casing and causes an explosive rupture scaled by overpressure and gas quantity (`explosives-destruction.md` §2). Destroying a tank at normal pressure releases all remaining gas into the room non-explosively, and an empty tank produces neither gas nor blasts.

**Punctures push** (RE-SS3D/SS3D#1898). Gas jetting out of a hole pushes the vessel the other way. /tg/'s tanks and canisters don't move when shot; this is a 3D addition, because the jet is there to be seen and a pressure vessel that shrugs it off looks wrong. How far it goes depends on what it weighs:

- **Handheld tanks and fire extinguishers** fly about while they lie loose, up to the wall tops, and kick off a wall that stops them. A hole in line with the middle sends one straight; the further off the middle it is, the more it swirls, and it goes on spinning for as long as the jet pushes. The jet takes it to 16 m/s at most, fast enough not to look as if it floats, and a wall always stops it. Its jet never pins it to the floor or a wall; once the push can no longer lift it, it comes to rest. One in a hand, worn or stored stays put and only leaks.
- **Canisters** slide along the floor, away from the hole, until a wall stops them. One fastened to a connector port doesn't move, and dragging one overrides its push.
- **Large tanks** are too heavy to move.

The spray, its hiss and the push all follow the pressure left inside and fade together, so a canister grinds to a halt with gas still in it. Holes on opposite sides cancel out. A vessel blown into space goes on emptying there.

## 7. Pumps — flow as a function of differential

Two real stats on a pump, not one flat rate:

- **Rated max flow** — how much it moves per second under ideal, no-backpressure conditions. The property a better pump upgrades.
- **Max differential** — how much backpressure the motor can push against before stalling.

A pump runs at rated flow while its inlet is at or above its outlet. As the outlet climbs past the inlet, actual flow tapers toward zero, and the pump stalls outright if backpressure exceeds the motor's rated differential.

**A pump's gauge is a physical readout on the device itself** — current flow, and how hard it's working against differential — the "world carries the information" convention, not a hidden number.

This also doubles as the countermeasure for a hostile feed (§11A): pressurizing the receiving side against an unauthorized pump throttles or stalls it without needing a switch.

## 8. Pipe failure

**A line past its rating strains, then one of its pipes ruptures.** /tg/ and SS14 have nothing like it; the numbers are ours. Every pipe holds 9,000 kPa (owner, 2026-12-16), twice a pump's highest target. Ordinary machines stay under it: a pump stalls at 4,500 kPa, and a heater at its highest setting brings such a line to about 8,800. Passing it takes a fire in the line, an engine loop whose gas goes in but not out, or a full line that is heated hard. Heat, not a closed valve, is the main cause.

- **It warns you.** One pipe of the line creaks, pops and hisses, so you can find it by ear, through the floor too. At the rating it takes 20 seconds to burst, up to four times faster at higher pressure. Bring the pressure down and it is as good as new after 40 seconds. The line's meter marks the rating and says so when it is close or over, and examining the pipe says it creaks.
- **Which pipe goes is random** (owner, 2026-12-16), with a heat-exchange pipe ten times as likely as a plain one. Devices and manifolds never rupture, nor does a pipe under a wall or door.
- **A ruptured pipe is an open end.** Gas jets out of the torn ends until the line and the room are level, in 10 to 30 seconds for a station line; an emptier line draws room air in. There is no blast, the same venting-before-catastrophe pattern explosives set for walls (`explosives-destruction.md` §3).
- **A pump gone wild strains a pipe too.** In an electrical storm a pump may hammer one pipe beside it, whatever the line's pressure ([event-director](event-director.md) §5). It creaks as above and bursts after a minute; switch the pump off and it recovers.
- **Under the floor it blows the floor tile off**, so you see the pipe and can reach it. The plating stays: a rupture never opens the hull.
- **A welder closes it where it lies**, in four seconds. You can weld while gas still pours out, but the flame lights plasma. A wrench also takes the torn pipe out (below); it comes out as a steel rod, not a usable pipe.

### Wrenching pipes out and in

**A wrench takes a pipe out of its line and puts it back** (/tg/ `atmosmachinery.dm` `wrench_act`, `pipe/construction.dm`).

- **Taking out.** Uncover the pipe (pry up the floor tile; Surface pipes need nothing) and wrench it for 2 seconds. It comes out as a pipe item of its own kind and colour.
- **The cut ends seal themselves** (owner, 2026-12-16): only the removed pipe's own gas escapes, as in /tg/ and SS14.
- **Fitting.** Lay a pipe item on bare plating, or on a floor for a Surface pipe, and wrench it for 2 seconds. It joins every neighbour on its line, as in the map editor. It refuses with a reason when there's no plating, a floor tile over an underfloor line, a wall or door, or something already on that line. /tg/ fits at once; the 2 seconds match taking it out.
- **Not in walls or doors.** A pipe under a wall or door can't be wrenched out, and none can be fitted there.
- **Pressure decides how it goes** (owner, 2026-12-16), from the line's pressure above the room's:

  | Above the room | At the start | On finishing |
  |---|---|---|
  | Up to 202.65 kPa (2 atm) | Nothing | The pipe comes loose |
  | More | A loud hiss and a warning | It comes loose; the gas knocks you down and throws you away from the pipe |
  | The line is past its 9,000 kPa rating | The same | The pipe bursts where it is, an open end as above, and throws you |

  The pressure is read again on finishing, since the line can change in between. The throw grows with the pressure up to a pump's 4,500 kPa: about 3 m at 1,500 kPa. /tg/'s rule throws `pressure / 250` tiles, 18 tiles at a pump's outlet, so ours is capped. The safe way is to shut a valve and drain the line first.
- **Only plain, painted and heat-exchange pipes.** New pipes come from the rapid pipe dispenser. **Later pass:** pumps, valves and filters come loose the same way, under the same pressure rules, and can be picked up and laid again (owner, 2026-12-23). Meters, ports, manifolds and the heat-exchange junction stay fixed.

## 9. What you see

No per-tile objects. Gas that's dense enough or coloured enough to see shows as a soft cloud over the affected tiles, its opacity following the amount present, with soft edges so it never reads as grid-snapped squares. Plasma has its own colour, so a leak is visible before an alarm ever sounds. Fire shows as flame on the burning tiles, and it lights its surroundings (`rendering-lighting.md` §3, Effect tier). Every fire looks alike, whatever burns: flames with real depth in deep red, orange and yellow, torn at the top, with loose sparks. They stand in the room, go around people and furniture, and lean with the wind (owner, 2026-12-21: not cartoony, not flat cards). Fires on neighbouring tiles are one fire with no gaps between tiles. Burning gas keeps its cloud: the fire rolls through it, so the two show together.

- **Heavy gas lies low.** Plasma, the one heavy visible gas, lies on the floor as a violet haze from half a mole in a tile (/tg/ `MOLES_GAS_VISIBLE`), and its layer rises with the amount, up to the ceiling at about an atmosphere's worth. No SS13 version draws height; this is the vertical falloff a flat station can fake.
- **A closed door hides the gas behind it.** Gas trapped in a shut doorway doesn't show on either side, so a closed airlock doesn't give away what's in the room beyond.
- **Fire looks and feels hot.** Hot smoke takes the flame's colour, the air shimmers more the hotter it is, and standing in heat hazes the view, with a hard blur and glare when the air jumps hot.
- **Fire leaves marks.** Floors, walls and windows that burn scorch, building up with how long and how hot they burned: a tile is fully charred after about 4 s of full flame or 30 s of 2000 K air. People caught in a fire soot too: skin blackens zone by zone with its burn damage (`health.md` §5), and clothes soot from the fire around them and stay sooted when taken off (`armor.md` §3). All of this is cosmetic; it shows where a fire was and who was in it (vision §3, damage you can read at range). /tg/ burns floors and damages clothing outright; that repair loop is out of scope (§12).

## 10. Integration notes

| Doc | Section | What connects |
|---|---|---|
| `area.md` | §4 | Air alarms work per area; gas flow ignores areas. |
| `health.md` | §2 | Breathing, pressure damage to the lungs, toxin from plasma, burns from heat and cold. |
| `armor.md` | §1, §3 | Seals block pressure effects and cold, and scale heat; internals breathe from a tank instead of the tile; magboots anchor against wind. |
| `chemistry.md` | §6 | Gas release adds a linked gas to the tile's mixture. |
| `explosives-destruction.md` | §2, §4 | A breach connects air; a blast needs air to carry it and can ignite a mixture. |
| `shuttles.md` | §6 | Hull breach into atmosphere. |
| `electricity.md` | §4, §6 | Vents, scrubbers and alarms sit on the APC's Environment channel; electrical faults can ignite. |
| `area.md` | §5 | A fire alarm closes the firelocks in its area. |
| `chemistry.md` | §7 | The gas analyzer follows the chemical analyzer's instant readout. |
| `inventory-storage.md` | §2 | Gas tanks and internals are containers of the same mixture shape. |

## 11. Worked examples

**A — Plasma pumped through the vents:**

| Step | What happens | System state |
|---|---|---|
| 1 | A saboteur wires a plasma canister into the distribution network via a pump | Deliberate, physically visible misuse |
| 2 | Pump throttles up against the network | Flow runs near rated max (§7); plasma spreads through the network |
| 3 | Contaminated air reaches a vent into a populated area | Plasma clouds visibly enter the room (§9) |
| 4 | That area's air alarm detects plasma and sounds | Crew see and hear it; the alarm can switch to siphon (§4) |
| 5 | Engineering valves off the source, or pressurizes the network against the pump | The countermeasure §7 describes — physical, not a permission check |

**B — A fire in a plasma-filled room:**

| Step | What happens | System state |
|---|---|---|
| 1 | A spark lands in a room with plasma and oxygen | The mixture ignites (§5) |
| 2 | The burn consumes plasma and oxygen and heats the tile | Heat spreads to neighbours; the fire grows across the room |
| 3 | The air alarm and the fire alarm sound; the room's firelocks close | The fire is sealed in; crew without protection take burns (`health.md` §2) |
| 4 | An engineer pries a firelock, knocks the flames down at the door with an extinguisher, and sets the alarm to siphon | The firelock closes behind them; the extinguisher buys time while the siphon takes the fuel and oxygen |
| 5 | The room cools and the fire alarm is reset | The firelocks open again |

**C — A pump stalling against backpressure:**

| Step | What happens | System state |
|---|---|---|
| 1 | A pump feeds a network already well above its inlet pressure | Backpressure is close to the motor's rated differential |
| 2 | Actual flow tapers toward zero | Gauge shows the pump straining, low actual throughput |
| 3 | Receiving side is deliberately pressurized further, exceeding rated differential | Pump stalls outright — visible on the gauge |

**D — A meteor punches through the hull:**

| Step | What happens | System state |
|---|---|---|
| 1 | A hole opens in a storeroom floor | The storeroom vents to space (§2); wind pulls toward the hole |
| 2 | The storeroom's air thins past 80 kPa | Its firelocks close and its emergency beacon turns; the corridor outside keeps its air |
| 3 | An assistant caught inside pries a firelock to escape | The corridor takes a gust while it's held open, then the shutter closes behind them |
| 4 | An engineer checks the corridor with a gas analyzer, suits up and patches the hole | The storeroom refills from its vents (§4); the firelocks open once both sides are safe |

## 12. Out of scope for this pass

- **Solid deposits, liquid plumbing and pipe clogs** stay a later pass. Phase changes between liquid and gas are in (§3, `chemistry.md` §2): what dries or boils off a floor or an open container becomes water vapour, and cold rooms condense it.
- **Every reagent as a potential gas** — gases stay a curated set (§3).
- **Reactions at pipe junctions** — two networks joined just mix; what they hold then burns as any line does (§6).
- **Light gases drifting high** — heavy plasma lies low (§9), but no gas rises toward the ceiling.
- **Fire damaging floors and clothes** — scorch and soot are cosmetic (§9); /tg/'s burnt floor tiles and clothing wear come later.
- **Fire suits and other firefighting gear** beyond environmental protection (`armor.md` §1), and foam or other extinguisher variants.
- **People catching fire in burning air** — a gas fire stays heat exposure from the tile you stand in (§5). Burning liquid on the floor does set people alight (`cleaning.md` §2).
- **Perception-altering gases** — need an effect target in health or combat that hasn't been decided.
- **Numbers this doc doesn't state**, such as molar masses (a balancing pass, not a design decision).
- **Floor/ceiling and multi-level exposure** — no z-level system exists anywhere in this project.
- **Player transit through pipes** — not this system; disposal moves items and riders (`disposal.md` §8).

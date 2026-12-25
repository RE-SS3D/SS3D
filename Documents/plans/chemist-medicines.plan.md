---
name: A Chemist can treat patients
overview: "One PR for slice W10: /tg/'s 25 base reagents, eight medicines with their steps, a chemical heater, a ChemMaster for pills and bottles, and the Chemist job."
todos:
  - id: reagents-recipes
    content: "blind: author the 24 new taps, the intermediates and medicines, and 16 recipes in ReagentRegistryGenerator; content tests for every route, yields, flash and boiling points, and clashes with the drinks"
    status: completed
  - id: dissolved-gases
    content: "blind: BoilOff leaves what is a gas at room temperature dissolved in a vessel, except in canned air, which vents that way; update the pins that boil oxygen out of one"
    status: completed
  - id: body-effects
    content: "blind: brute, burn and brain effects, applied by HumanHealthController; zone sharing that never raises bleeding; epinephrine's hold; painkiller and sedation; antitoxin on irradiation; overdose by excess; medicines clear without the liver; dose tests"
    status: completed
  - id: raw-poisons
    content: "blind: body effects of the raw chemicals and intermediates; tap ethanol's alcohol strength"
    status: completed
  - id: heater-logic
    content: "blind: ChemicalHeater step (target, approach, insulated chamber, ledger heat, power draw, what waits, fire warning), with its snapshot, mapper and serializer; EditMode tests"
    status: completed
  - id: chemmaster-logic
    content: "blind: ChemMaster packing (pick, size, count, batch, stop) and labels, with its snapshot, mapper and serializer; EditMode tests"
    status: completed
  - id: pills-bottles
    content: "blind: Pill (swallow, give, dissolve), pill bottle storage, reagent bottle; EditMode tests"
    status: completed
  - id: panels
    content: "blind: UXML/USS and binders for the heater and ChemMaster panels, the dispenser's taps at 25 and its recipe tab, from the UI bible"
    status: completed
  - id: rig-content
    content: "rig: import the models; tier-B editor recipes for the machines, pills, bottles, taps, icons, chemist loadout and role; save prefabs through the editor"
    status: completed
  - id: rig-proof
    content: "rig: PlayMode scenario from tap to healed wound, panel captures, then the owner's hand test with a second client"
    status: in_progress
  - id: docs
    content: "blind: system maps, catalog rows CHM1-CHM4, slice W10, art index, UI bible status"
    status: completed
isProject: false
---

# A Chemist can treat patients

**Status:** approved by the owner on 2026-12-24, with every recommendation in §3. In progress.

## 1. Implements

- Slice **W10 Chemistry** ([working-station](../milestones/working-station.md)), catalog rows **CHM1–CHM4** ([expected-content-station](../milestones/expected-content-station.md)). C20 and DOC11 (medipens, the stimulant) stay open, so the slice does too.
- Design: [chemistry](../design/chemistry.md) §2, §4, §5, §8–§10; [health](../design/health.md) §6. Both are revised with this plan (see §4 below).
- Out: pH and purity (owner), patches, foam and blast hazards, the medicine fridge, medipens and hypospray, the grinder.

## 2. Starting state

- The dispenser, vessels, heat-gated reactions, syringe, stomach, blood, metabolism and overdose all work (`Assets/Scripts/SS3D/Systems/{Chemistry,Substances,Health}`).
- The dispenser pours water and three placeholder precursors (`DispenserPrefabSetup.cs`). Antitoxin is the only medicine, and nothing players can reach makes it.
- Reagents move only toxin, oxygen debt and blood (`BodyPool`). There is no heater, pill, ChemMaster or Chemist role.
- SS3D-Art has both machines, twelve pills, six pill bottles and the reagent bottle.

## 3. Owner questions

The build follows the recommendation unless you say otherwise. None is blocking.

| # | Question | Recommendation | Touches |
|---|---|---|---|
| Q1 | Should the dispenser list the recipes? | **Yes**, on a second tab. In /tg/ people keep the wiki open for this; a new player here has no wiki | `panels` |
| Q2 | ChemMaster: a switch per reagent for what goes in, or /tg/'s buffer you move reagents into? | **Switches.** They do the same separating with one list instead of two | `chemmaster-logic`, `panels` |
| Q3 | Are the doses right? One full 15 mL syringe of libital takes about 70 wound damage off in two minutes, half of it in the first 22 seconds. A brute patch takes 25 at once | **As in §5b.** Weaker than /tg/, strong enough that a Chemist matters; each is one number to change | `body-effects` |
| Q4 | May morphine put someone to sleep against their will? 15 mL by syringe: 3 seconds with a warning, asleep about 12 seconds later, for just under 2 minutes | **Yes**, as in /tg/ | `body-effects` |
| Q5 | Leave out the organ damage /tg/'s libital, aiuri and multiver do? | **Yes**, until something heals organs | `body-effects` |
| Q6 | Do Doctors get into chemistry? | **Yes**, it stays on Medical access. A separate level can come with a map that needs it | `rig-content` |
| Q7 | Will you put a heater and a ChemMaster on Classic MiniStation and Firststation before this merges? | **Yes, please.** Without them a Chemist can still make libital, aiuri, epinephrine, saline-glucose and mannitol, but no antitoxin, convermol, morphine or pills | `rig-content` |

## 4. Design changes

| Doc | Change | Source |
|---|---|---|
| chemistry §2 | Gases stay dissolved in a vessel; powders pour | /tg/ `chem_dispenser.dm`; adapted to our boiling points |
| chemistry §4 | Medicine follows /tg/'s recipes without pH, purity or overheating; yields match what went in | /tg/ `recipes/medicine.dm`, `cat2_medicines.dm`, `others.dm`; owner on pH |
| chemistry §8 | The medicine table; healing shared over the body; medicines clear without the liver; no organ side effects; raw chemicals poison; overdose grows with the excess | /tg/ `cat2_medicine_reagents.dm`, `medicine_reagents.dm` |
| chemistry §9 | How a pill is taken, given and dissolved | /tg/ `pill.dm`, `applicator.dm` |
| chemistry §10 | The heater; the ChemMaster replaces the pill press; labels name the main reagent only | /tg/ `chem_heater.dm`, `chem_master.dm` |
| health §6, §9 | Medicine in the blood, epinephrine, sedation. Sedation leaves the out-of-scope list, where it contradicted chemistry §8 | /tg/ `medicine_reagents.dm` morphine, epinephrine |

## 5a. Recipes

Parts are mL. Every batch makes as much as it uses.

| Makes | From | Heat |
|---|---|---|
| **Libital** 3 | phenol 1, oxygen 1, nitrogen 1 | – |
| **Aiuri** 4 | ammonia 1, sulfuric acid 1, hydrogen 2 | – |
| **Antitoxin** 2 | ash 1, salt 1 | 107 °C (380 K) |
| **Convermol** 3 | hydrogen 1, fluorine 1, oil 1 | 97 °C (370 K) |
| **Epinephrine** 6 | phenol, acetone, diethylamine, oxygen, chlorine, hydrogen, 1 each | – |
| **Saline-glucose** 3 | saltwater 2, sugar 1 | – |
| **Mannitol** 3 | sugar 1, hydrogen 1, water 1 | – |
| **Morphine** 2 + water 4 | carbon 2, hydrogen 2, ethanol 1, oxygen 1 | 207 °C (480 K) |
| Oil 3 | welding fuel 1, carbon 1, hydrogen 1 | – |
| Phenol 3 | water 1, chlorine 1, oil 1 | – |
| Acetone 3 | oil 1, welding fuel 1, oxygen 1 | – |
| Ammonia 4 | hydrogen 3, nitrogen 1 | – |
| Diethylamine 2 | ammonia 1, ethanol 1 | – |
| Ash 1 | oil 1 | 187 °C (460 K; /tg/ 480) |
| Salt 2 | sodium 1, chlorine 1 | – |
| Saltwater 2 | water 1, salt 1 | – |

**Taps (25):** aluminium, bromine, carbon, chlorine, copper, ethanol, fluorine, hydrogen, iodine, iron, lithium, mercury, nitrogen, oxygen, phosphorus, potassium, radium, silicon, sodium, stable plasma, sugar, sulfur, sulfuric acid, water, welding fuel. The three precursors leave the taps and stay in the registry for tests.

**Fire:** welding fuel left in a beaker lights at 57 °C, oil at 207 °C, ethanol and acetone at 227 °C (both raised from life, or making them would burn). Ethanol also boils at 247 °C instead of 78 °C: an open beaker at morphine's 207 °C would lose it. A correct recipe leaves no fuel, and the heater warns when the target is past any of them. Nothing else new burns.

## 5b. Doses

1 mL is one /tg/ unit. "Cleared" is the share used up each second, whatever state the liver is in, so a dose is worth the same in every patient. Times are for an injection; a pill lags by about ten seconds.

| Medicine | Per mL, in total | Cleared | Overdose past | What that means |
|---|---|---|---|---|
| Libital | 5 wound damage | 3 % | 30 mL | 5 mL heals about 20, 15 mL about 70 |
| Aiuri | 5 burn damage | 3 % | 30 mL | the same, for burns |
| Antitoxin | 0.04 toxin | 5 % | 30 mL | 15 mL clears 0.58, critical is 0.75; 10 mL also shortens irradiation as the medkit's does |
| Convermol | 0.04 oxygen debt; a fifth of what it removes comes back as toxin | 5 % | 35 mL | 15 mL clears 0.58, critical is 0.75 |
| Epinephrine | holds critical, slight oxygen relief | 1.25 % | 30 mL | 10 mL lasts about 2½ minutes, 5 mL 1½ |
| Saline-glucose | 1 % blood volume | 2 % | 60 mL | 15 mL gives about 14 %, a blood pack 35 % at once |
| Mannitol | 3 % brain function | 3 % | 15 mL | 10 mL heals about 27 % |
| Morphine | from 2 mL in the blood: halves incoming shock, and hides the patient's own Shock and Bleeding alerts and shock effects | 1 % | 30 mL | up to 10 mL never sleeps; 15 mL sleeps from 12 s to 2 min; 30 mL from 4 s to just over 3 min |

**Overdose** adds 0.0026 toxin a second for each mL over the line, instead of today's flat 0.05. With a healthy liver clearing it, 50 mL of morphine peaks near 0.25 toxin (sick) and 60 mL near 0.8 (critical); 45 mL of epinephrine barely shows. The health scanner marks a reagent that is over its line.

**Raw chemicals**, toxin per mL before the body's own recovery (0.03 a second in a healthy one): sulfuric acid 0.25; fluorine, mercury, radium 0.2; chlorine, bromine, phenol, acetone, ammonia, diethylamine, welding fuel, oil 0.1; lithium 0.07. So an injected 5 mL of acid peaks near 0.2 (sick), 10 mL past critical (0.75), and 50 mL kills. The first numbers forgot that recovery and poisoned nobody (PR #2003 review). Mercury also costs 0.5 % brain function per mL. Ethanol makes drunk (strength 65). The rest do nothing.

## 5c. Panels

Drawn in the [UI bible](assets/ui-bible/) (`python Documents/plans/assets/ui-bible/serve.py`, then **To review**):

- **`chem-heater`**: temperature now, target in steps of 1 and 10 °C (−20 to 300), a switch, what is waiting for heat, a fire warning, the vessel.
- **`chem-master`**: a switch per reagent, pills (5, 10, 15, 25, 50 mL) or bottles (10, 25, 50), the count worked out from the volume, one button; Stop while it runs.
- **`chem-dispenser`**: the 25 taps, and the recipe tab.

## 6. Decision log

| # | Decision | Tag | Source |
|---|---|---|---|
| 1 | The taps pour the existing `oxygen` and `nitrogen`; under 293 K boiling point nothing boils out of a vessel, but canned air opts out | adaptation | /tg/ `chemistry/machinery/chem_dispenser.dm`; `SubstanceContainer.BoilOff` |
| 2 | Hydrogen, chlorine and fluorine have no gas form yet; `stable_plasma` is its own reagent | tg | `chem_dispenser.dm` `default_dispensable_reagents` |
| 3 | Powders freeze at 200 K and boil at 1500 K; medicines boil above 500 K | adaptation | `MixtureOperations.IsLoose`; chemistry §2 |
| 4 | Leftover fuel in a heated beaker burns; the heater warns | SS3D | chemistry §5 |
| 5 | Ash at 460 K, under oil's flash point; ethanol and acetone flash at 500 K, so morphine keeps 480 K; no other new reagent burns | adaptation | /tg/ `recipes/others.dm`, `recipes/medicine.dm` |
| 6 | Sixteen recipes at /tg/'s parts, yields equal to the volume used | tg | `recipes/{medicine,cat2_medicines,others}.dm`; `RecipeTable.YieldTheVolumeUsed` |
| 7 | No overheating failure | taste | chemistry §4 |
| 8 | Raw chemicals poison; mercury hurts the brain; ethanol makes drunk | tg | `chemistry/reagents/{toxin,other}_reagents.dm`, `reagents/drinks/alcohol_reagents.dm`; amounts are ours |
| 9 | Body effects are computed in `BodyChemistry`, reported through `IHealthEffectModifier`, written by `HumanHealthController` only | SS3D | health system map; `TickHealth` hands modifiers a copy of the organs |
| 10 | Healing is shared over living zones by damage | adaptation | /tg/ heals overall damage; zones are ours |
| 11 | Healing never raises a zone's bleeding | SS3D | chemistry §8; `ApplyTreatment` would re-derive it |
| 12 | 1 mL of medicine is one /tg/ unit; drinks keep 5 mL | adaptation | /tg/ `syringes.dm` (15 u); `Drunkenness.MlPerUnit` |
| 13 | The doses in §5b (Q3) | taste | scaled from /tg/ `cat2_medicine_reagents.dm`, `medicine_reagents.dm` |
| 14 | No organ side effects (Q5) | adaptation | /tg/ `cat2_medicine_reagents.dm`; nothing here heals organs |
| 15 | Multiver's recipe makes `antitoxin`; it purges nothing | low-confidence | /tg/ `cat2_medicine_reagents.dm` multiver. A round where medicines are mixed would settle it |
| 16 | Antitoxin in the blood shortens irradiation, 10 mL as much as the medkit item | SS3D | health §2; `RadiationSimulation.AntitoxinLoadReduction` |
| 17 | Epinephrine holds critical and isn't the stimulant | tg | `medicine_reagents.dm` epinephrine; health §6 keeps the stimulant for DOC11 |
| 18 | Morphine: painkiller from 2 mL that hides the patient's own warnings, sleep above 10 mL, "You feel drowsy" first (Q4) | SS3D | health §6; sleep from /tg/ `medicine_reagents.dm` morphine |
| 19 | Sedation is its own value beside alcohol; both set the existing `PassedOut` | SS3D | chemistry §8; `Drunkenness` |
| 20 | Mannitol does nothing in cardiac arrest; nothing acts in the dead or in stasis | SS3D | health §4, §6 |
| 21 | Heater: closes a tenth of the gap a second, heating or cooling, stays on when emptied, stops without power | tg | `chem_heater.dm` |
| 22 | Heat goes in through the ledger from the structure account, and the APC pays for it | SS3D | chemistry §4; `LedgerAddHeat` retries waiting recipes |
| 23 | One ChemMaster for pills and bottles, switches instead of a buffer, no destroying (Q2) | taste | /tg/ `chem_master.dm` |
| 24 | Ten pills a run at 0.75 s each, in one pill bottle; no power or no vessel stops the run and keeps what is made | adaptation | `chem_master.dm`; ten items instead of fifty |
| 25 | A label shows the main reagent and size, is synced, clears when a bottle is emptied, and isn't an analysis: a poisoned pill is possible | tg | `chem_master.dm`; chemistry §7 |
| 26 | Pills: at once for yourself, 3 s on others, unconscious included, not the dead; dissolve in a vessel | tg | `reagent_containers/{pill,applicator}.dm` |
| 27 | Covered mouths don't block pills | low-confidence | drinking doesn't check either; do both together later |
| 28 | Recipes listed on the dispenser (Q1) | taste | – |
| 29 | Chemist: one slot, Medical access, medical jumpsuit, lab coat, medical headset and backpack, beaker, dropper, syringe (Q6) | taste | /tg/ `jobs/job_types/chemist.dm`; one slot is the owner's |
| 30 | The glass-fronted heater model (`ChemicalHeaterV2`), so the beaker shows | taste | SS3D-Art |
| 31 | The heater's chamber is insulated while it runs. Otherwise a small beaker loses heat to the room as fast as it gains it and settles far under 207 °C | adaptation | `SubstanceContainer.PostHeat`, `ContainerHeat.Conductance` |
| 32 | Overdose grows with the mL over the line | taste | the flat rate made a third syringe of epinephrine deadly; `BodyChemistry.OverdoseToxinPerSecond` |
| 33 | Medicines clear at their own rate without the liver; poisons and drink still need it | adaptation | health §6 on antitoxin; a failing liver would otherwise make one dose heal forever |
| 34 | A full dispenser store spilled as oxygen is about 45 mol of air; accepted | taste | `ReagentDispenser` store, 1000 mL |

## 7. Phases

**Blind, in this order.** `reagents-recipes` and `dissolved-gases` first, because every later test pours. Then `body-effects`, `raw-poisons`, `heater-logic`, `pills-bottles`, `chemmaster-logic`, `panels`, `docs`.

- New machine code goes in `Systems/Chemistry`; pills and bottles in `Systems/Substances`; nothing outside may depend on `Chemistry`.
- `SubstanceContainer.cs` is near its size limit: `dissolved-gases` and the insulated chamber change one condition each, and packing lives in its own class.
- Pins that change on purpose: the flat overdose in `MatterBodyChemistryTests`, and any test that boils oxygen out of an open vessel.
- Self-examine still reports wounds and bleeding under morphine: only what comes to the patient unasked is hidden.
- Snapshot and prefab changes break older clients: `Protocol-Bump: yes`.

**Rig, one visit.** `rig-content`, then `rig-proof`.

## 8. Done when

| Check | Lane and tier | Todo |
|---|---|---|
| Every recipe route makes its product from taps alone, heated ones without a fire, and no drink steals from one | blind, EditMode | `reagents-recipes` |
| Oxygen stays in an open beaker, leaves when spilled, and still vents from opened canned air | blind, EditMode | `dissolved-gases` |
| Each dose in §5b heals, overdoses and sleeps as the table says; a bandaged zone doesn't bleed again; mannitol does nothing in arrest | blind, EditMode | `body-effects` |
| Raw acid, mercury and fluorine poison; ethanol makes drunk | blind, EditMode | `raw-poisons` |
| The heater brings 15 mL in a small beaker to 207 °C through the real room exchange, holds it, sets off a waiting recipe, stops without power, and warns about fuel | blind, EditMode | `heater-logic` |
| Packing takes only what is switched on, conserves matter, and stops cleanly halfway | blind, EditMode | `chemmaster-logic` |
| A pill can be swallowed, given and dissolved, and is refused for the dead | blind, EditMode | `pills-bottles` |
| A body with a wound is healed by a pill made from the taps on up | rig, PlayMode scenario | `rig-proof` |
| The panels match the UI bible | rig, visual | `panels`, `rig-proof` |
| A second client sees the heater run, the pill bottle appear and a sedated body lie down, and can work both panels | rig, hand test: the pieces are covered, the round trip on a real client isn't | `rig-proof` |

## 9. Risks

| Risk | What shows it early |
|---|---|
| Medicine makes medkits pointless | the dose tests beside the patch's 25; the owner's first round |
| Twenty-five taps don't fit the panel at 1080p | the first panel capture |
| Leaving gases dissolved breaks canned air or a cold-vessel pin | the EditMode run after `dissolved-gases` |
| A tiny fuel remainder lights a correct mix | the ignition test over every heated recipe |
| Nobody can play it until the machines are on a map | ask the owner to place them when `rig-content` lands |

## Implementation notes

- `rig-content`: the prefabs were built once in the editor, not by tier-B recipes: the growth guard refuses new per-item recipes. Only the shared tables (sizes, sounds, boards, teardown) changed.
- Ethanol boils at 520 K; see §5a.
- Each map and test station got a Chemist spawn, since a map without one refuses to start.
- `rig-proof` left: the owner's hand test with a second client, which also checks the panels by eye.

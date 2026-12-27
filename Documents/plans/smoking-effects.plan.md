---
name: What smoking does to the body
overview: Nicotine that is inhaled from a burning smoke, gets you up sooner and hooks you; dipped and Syndicate cigarettes; one addiction rule for every drug; organs that mend by themselves, and lungs that smoke wears. Mood and the smoker quirk stay out.
todos:
  - id: design
    content: "blind — smoking.md §2a, §2b, §7, §9; chemistry.md §8, §8c, §9; health.md §3"
    status: completed
  - id: nicotine
    content: "blind — nicotine and omnizine in MedicineSeeds with their doses, ReagentIds.Nicotine; regenerate the registry"
    status: completed
  - id: smoke-contents
    content: "rig — a closed SubstanceContainer on Cigarette and Cigar, filled with nicotine and room for a dip, as Pill.prefab has"
    status: completed
  - id: inhale
    content: "blind — Smoking/SmokeDose.cs (pure): what a step of burning takes from the contents, and the share that reaches the lungs. Smokable moves it to the smoker's blood through the ledger, the rest to the air's account. BodyReagents.ServerInhaleFrom"
    status: completed
  - id: knockdown-pace
    content: "blind — a knockdown passes 1.5 times as fast with nicotine in the blood"
    status: completed
  - id: shaking
    content: "blind — HealthSnapshot.Shake (0–1), and TremorView trembling for it (first ShockJitterView, too harsh for it: owner, 2026-12-26); nicotine keeps it at 0"
    status: completed
  - id: dipping
    content: "blind — DipSmokeInteraction on an open vessel; what burns goes off when it is lit"
    status: completed
  - id: syndicate-smokes
    content: "rig — SyndicateCigarette and SyndicateCigarettePack prefabs (recoloured), their icons, examine texts, size and weight, map editor entries; a listing in OperativeUplinkCatalog at 2"
    status: completed
  - id: addiction
    content: "blind — Health/Addiction.cs (pure): points per mL used up, stages, loss, relief. BodyReagents steps it; HealthSnapshot.Withdrawal (0–3) drives the shake and StaminaController's recovery; coughs, vomiting and the lines from the server; a line in the health scanner"
    status: completed
  - id: organ-recovery
    content: "blind — OrganSimulation.Recover on the health tick: heart, lungs and liver"
    status: completed
  - id: lung-wear
    content: "blind — SmokeDose also says how much a pull wears the lungs; applied on the health tick through OrganSimulation.ApplyLungDamage, which already stops at 75 %"
    status: completed
  - id: smoky-room
    content: "blind — tobacco_smoke as the sixth core gas, given off by Smokable; the haze channel and its look; scrubbers take it slowly; Health/SmokeCough.cs"
    status: completed
  - id: tests
    content: "blind — SmokeDoseTests, AddictionTests, OrganRecoveryTests, SmokeContentsTests (the shipped mixes, dipping), the scanner's line in HealthScanSnapshotTests"
    status: completed
  - id: docs
    content: "blind — smoking, health, chemistry and stamina maps, INDEX, the PR text"
    status: completed
  - id: hand-test
    content: "rig — owner: a baton on a smoker, two cigarettes then three minutes without, a dipped smoke, one lit after a bath in welding fuel; a second client sees the shaking; three or four smokers in a closed room, then atmos gas smoke 25"
    status: pending
---

# What smoking does to the body

## Implements

- [smoking.md](../design/smoking.md) §2a and §2b, [chemistry.md](../design/chemistry.md) §8c and §9 (inhaling), [health.md](../design/health.md) §3 (recovery).
- No catalog row or milestone slice covers smoking. It was asked for by the owner on 2026-12-25, and its effects on 2026-12-26: all of /tg/'s, without mood and without the smoker quirk.
- It ships in the smoking PR, on `feature/smoking`, as ordered parts of one delivery.

## Starting state

- `Systems/Smoking/Smokable.cs` keeps on the server what has burnt, who pulls and how strong the breath is. It holds no chemical and does nothing to the smoker.
- `Systems/Health/BodyReagents.cs` holds a body's stomach and blood, steps drunkenness, sedation and tripping once a second, and takes injections from a vessel (`ServerInjectFrom`). `BodyChemistry.Metabolise` clears reagents and turns an overdose into toxin.
- `OrganSimulation` keeps brain, heart, two lungs and liver as a percentage. Nothing raises one again but an admin's heal, a defibrillator (heart) and mannitol (brain).
- `Ragdoll.ServerShock` shakes a body after a shock, through `ShockJitterView`.

## Owner questions

None of these blocks the build; it follows the recommendation.

| # | Question | Recommendation | Todos |
|---|---|---|---|
| 1 | How much sooner does nicotine get you up? | 1.5 times as fast: a 2.5 s stun takes 1.7 s. /tg/'s 3.5 times would leave 0.7 s and make smokers immune to batons | knockdown-pace |
| 2 | What stands in for the mood penalty of withdrawal? | Stamina that recovers 10, 20 and 30 % slower | addiction |
| 3 | How hard does smoke wear the lungs? | 10 % for a whole cigarette, 20 % for a cigar, never below 75 % | lung-wear |
| 4 | How do the Syndicate's cigarettes look? | The same pack in red and black, with no new model. The cigarette itself looks like any other | syndicate-smokes |

## Design changes

| Rule | Where | Source |
|---|---|---|
| Nicotine from what is pulled on, sooner up, overdose | smoking.md §2a | `cigarettes.dm` `handle_reagents`, `drug_reagents.dm` nicotine |
| Lungs wear, with a floor | smoking.md §2a | `cigarettes.dm` `lung_harm`; the floor is health.md §2's |
| Dipping, smokes that go off, Syndicate cigarettes | smoking.md §2b, §3 | `cigarettes.dm` (dip, `spark_act`, `/syndicate`), `badass.dm` `syndiecigs` |
| "A prop, not a system to manage" now says what it does to a heavy smoker | smoking.md §1 | the owner, 2026-12-26 |
| Addiction, for every drug | chemistry.md §8c | `withdrawal/_addiction.dm`, `generic_addictions.dm` |
| Inhaling is a way in | chemistry.md §9 | `cigarettes.dm` `trans_to(… INHALE)` |
| Hurt organs mend slowly; was "organs don't recover by themselves" | health.md §3, chemistry.md §8 | `organs/_organ.dm` `on_life`, `STANDARD_ORGAN_HEALING` |

## Decision log

| # | Decision | Tag | Source |
|---|---|---|---|
| 1 | Mood and the smoker quirk stay out | owner | 2026-12-26 |
| 2 | 15 mL of nicotine in a cigarette, 25 in a cigar | tg | `cigarettes.dm` `list_reagents`; 1 mL is one unit (chemistry.md §8) |
| 3 | Half of what burns under a pull is inhaled: 7 mL a cigarette | tg | `cigarettes.dm`: 36 drags of 0.2 units |
| 4 | Only what is pulled on counts; an idle smoke wastes its contents | adaptation | /tg/ removes them too when nobody wears it; ours can also be held |
| 5 | Nicotine poisons from 15 mL | tg | `drug_reagents.dm` `overdose_threshold` |
| 6 | Overdose is toxin alone, without /tg/'s oxygen loss | SS3D | chemistry.md §8: one overdose rule |
| 7 | Nicotine clears at 0.05 mL/s, twice /tg/'s rate | SS3D | `BodyChemistry.MetabolisedMinMlPerSecond`; no reagent clears slower |
| 8 | Knockdowns pass 1.5 times as fast | taste | question 1 |
| 9 | A dip fills what room there is, 15 mL, in one click | tg | `cigarettes.dm` `chem_volume` 30, `trans_to(src, chem_volume)` |
| 10 | 5 mL of anything flammable makes it go off, as a small blast | adaptation | /tg/ `spark_act`; the least is ours, so a drop of spilled vodka does nothing |
| 11 | Syndicate pack: 2 telecrystals, 10 mL nicotine, 15 mL omnizine, 2 minutes | tg | `badass.dm`, `cigarettes.dm` |
| 12 | Omnizine: 4 pools healed at once, each at half the strength of its own medicine, no recipe | tg | `medicine_reagents.dm` |
| 13 | Hooked at 600 points, over it below 400, at most 1000 | tg | `_addiction.dm`, `__DEFINES/reagents.dm` |
| 14 | Hooked by 10 mL of nicotine, 30 of morphine, 5 × (150 − strength) of a drink | tg | `addiction_types`, `alcohol_reagents.dm`; a mL of drink is a fifth of a unit |
| 15 | Stages at 1, 2 and 3 minutes without | tg | `WITHDRAWAL_STAGE*_START_CYCLE` |
| 16 | Slower stamina in place of mood | taste | question 2 |
| 17 | No hallucinations or seizures from alcohol, no addiction to LSD | SS3D | chemistry.md §8b: no damage, no overdose |
| 18 | The addiction is the body's, not the player's | adaptation | /tg/ keeps it on the mind; SS3D has no such store, and a cloned body starting clean is the better story |
| 19 | Heart, lungs and liver mend at 3 % a minute, above 0 % and out of Critical | tg | `_organ.dm` `on_life`; not the brain, which mannitol heals (chemistry.md §8) |
| 20 | No faster mending on a full stomach | taste | /tg/ adds up to 4 times for satiety; left until hunger wants a reward |
| 21 | 10 % lung wear a cigarette, floor 75 % | taste | question 3 |
| 22 | A room with many smokers turns hazy, and people cough in it | owner | 2026-12-26; /tg/ has only wisps |
| 23 | The haze is a gas in the station's air, not an effect of its own: doors, breaches, scrubbers and latecomers then need no code | SS3D | smoking.md §6a |
| 24 | Scrubbers take it with the CO₂ filter, 5 % of their tile a tick | taste | taken as other gases are, no room would ever fill |
| 25 | It harms nobody and gives no nicotine | taste | the bartender didn't choose to smoke |

## Phases

Each part leaves the game working, in the order the owner agreed.

### Part 1: inhaling and nicotine

`nicotine`, `smoke-contents`, `inhale`.

- **The contents burn with the length.** When a step burns `d` of the whole and `left` of it was unburnt, it takes `d / left` of what the container holds. Of that, the pulled share goes to the lungs. The last step empties it.
- **Through the ledger, both ways:** to the smoker's `BloodSite` at body heat, and to `MatterAccount.Fire` for what burns off. The container is closed and never pours by hand, so it shows no pour verbs and nothing drinks from it.
- `ServerBurnHere` already runs every half second; the dose goes with it, so a puff is a few ledger moves, not one a frame.

### Part 2: sooner up, and shaking

`knockdown-pace`, `shaking`.

- `Ragdoll` is over the class cap and may not grow. Its timer line counts down by `Nerves.KnockdownPaceOf`, which reads the synced snapshot, so every peer agrees and nothing else in `Ragdoll` changes.
- `Drunkenness.Apply` and `Tripping.Apply` show how a level gets into the snapshot without growing `HumanHealthController`, which is over the cap too.

### Part 3: dipping and the Syndicate's cigarettes

`dipping`, `syndicate-smokes`.

- `Smokable` stays the smoke; the brand is only the prefab's mix, times and share inhaled.
- The Syndicate pack has meshes of its own: the ordinary ones with their UVs moved to the palette's reds and blacks, so it shares the palette material.
- A soaked smoke that goes off raises `HazardKind.SmallBlast` through `ContainerHazards`, as a bad mix does, and is deleted without a butt.

### Part 4: addiction

`addiction`.

- `Addiction` is pure and allocates nothing: one small state for each drug kind, stepped with the mL of it used up that second. What the liver is about to clear comes from `BodyChemistry.Cleared`, the same step `Metabolise` takes.
- Which drug a reagent is belongs to its definition (a kind and the mL that hook), so a new drug needs no code.
- Only the stage syncs, inside the snapshot.

### Part 5: organs that mend, and lungs that wear

`organ-recovery`, `lung-wear`. Recovery first: without it a smoker's lungs would stay worn for the round.

### Part 6: the smoky room

`smoky-room`. Asked for once parts 1 to 5 were in. It adds a gas, so it changes the reagents' hash and what a chunk of air sends: old clients are refused.

## Done when

| Check | Lane | Tier |
|---|---|---|
| A cigarette pulled to its end gives 7–7.5 mL; one left burning gives none; the ledger balances | blind | EditMode |
| A second cigarette in a row doesn't poison, a third does | blind | EditMode |
| A dip takes what there is room for, and only while unlit; what burns needs 5 mL to go off | blind | EditMode |
| Hooked at 10 mL and not at 9; stages at 1, 2 and 3 minutes; one puff ends it; over it in about 4 minutes, at most 9 | blind | EditMode |
| A hurt lung gains 3 % a minute; a stopped one, a Critical body and a dead one gain nothing | blind | EditMode |
| A whole cigarette costs 10 % and a chain of them stops at 75 % | blind | EditMode |
| Coughs start at 0.3 mol of smoke a tile, come more often up to 0.8, and half as often for those hooked; a scrubber leaves most of the smoke each tick | blind | EditMode |
| Several smokers turn a closed room hazy, and nobody is hidden in it | rig | hand test |
| A stunned smoker is up sooner; withdrawal shakes and coughs, seen by a second client | rig | hand test |

## Risks

- **Nicotine as a fight drug.** If operatives and officers all smoke before a fight, the pace is too strong. It is one constant.
- **Gunshots heal between fights.** Hearts and livers mend as well as lungs. 3 % a minute is a lot over a 60 minute round; watch whether anyone still visits medbay for them.
- **Shared files.** `BodyReagents`, `Ragdoll`, the action message keys and tables, and health.md hold another session's uncommitted work. Commit only this plan's lines from them.
- **Old clients.** New snapshot fields and components on the smokes break them; the smoking PR already carries `Protocol-Bump: yes`.

## Out of scope

Mood, the smoker quirk, rolled smokes and other brands, blinding smoke, matches, pipes and vapes, a treatment for lungs.

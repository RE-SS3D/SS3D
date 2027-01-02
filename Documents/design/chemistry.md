# Chemistry — design document

> Status: active

Resolves two deferred items: the "anesthesia/sedation/chemistry system" `surgery.md` §6 and §11 explicitly assumed to exist without designing, and the antitoxin/field-treatment entries `health.md` §6 name-checks without defining what produces them. Builds on the systemic toxin/organ model (`health.md` §2–§3), the Tier 3 combine/use-with grammar (`main-hud.md` §8), the diegetic device-screen pattern and discovery-tier principle (`hacking-interface.md` §2–§4), Area's power derivation (`area.md` §5), and atmosphere as a system Area already decoupled from itself (`area.md` §4).

## 1. Design philosophy

Same recurring test as everything else in this project: does a mechanic trace to something physically real, or is it a legacy simplification wearing a science coat? SS13's classic chemistry is a fixed-ratio lookup table — combine exact quantities, the database returns an exact result — legible, but disconnected from *why* a reaction happens. This doc keeps the legibility and fixes the disconnect:

- **Reactions stay recipe-driven** — named ingredients, deterministic, no hidden roll; the ratio poured decides how much reacts, not whether it does (§4). This is the same "visible property, not a hidden roll" rule the accuracy cone and armor absorption already established, just applied to a beaker instead of a weapon.
- **Some recipes require a genuine physical condition beyond their ingredients** — heat or a catalyst reagent — so chemistry isn't purely a lookup table. A recipe that needs heat needs a heater in the world, actually running, the same way a fabricator recipe needs actual power. This is the hybrid approach chosen over pure fixed-ratio or full thermodynamic simulation — reactions now also carry a real thermal profile (exothermic/endothermic) that writes back into this same temperature check (§5), without escalating into a full simulation.
- **Unknown reagents aren't free information.** Possessing a beaker of something doesn't mean knowing what it is — same discovery-tiers principle the hacking interface already established for unfamiliar hardware (§3–4 there): a raw hardware ID until fingerprinted, a reagent's visible properties until analyzed.
- **Bad mixing is a real hazard, not a safe non-event.** An incompatible combination or a runaway reaction produces a genuine world consequence — foam, gas, fire, a blast — not a silent "nothing happens." This is "physical causation over hidden RNG" again: getting it wrong should look and feel like getting it wrong.
- **No parallel effect system.** A reagent doesn't carry its own bespoke "heals for X" stat sitting outside the health model. It's an input into the systemic pools (toxin, oxy, blood volume, organ function) `health.md` already defines — the same pools bandages, antitoxin, and CPR already read and write.

## 2. Reagents

A reagent record: name, category (medicinal, toxic, industrial/precursor, catalyst), physical state (liquid, gas or frozen — see below), a color (a real, always-visible property — see §7), an effect definition (which systemic pool(s) or organ function it touches, and how), a metabolism rate (how fast a dose in the bloodstream depletes), an overdose threshold, and a thermal profile — a reaction it participates in can be exothermic or endothermic, with a magnitude (see §5).

**A reagent is one substance in every state.** Most reagents are liquids; some also have a gas form, and that gas is the same substance in the air (`atmospherics.md` §3), not a separate thing. A liquid above its boiling point boils into its gas, taking heat with it; its gas meets a cold enough room and condenses back onto the floor; a puddle that dries up goes into the air rather than vanishing, where the reagent has a gas form. Below its freezing point a liquid is frozen: it stays put and doesn't pour, but it's still the same reagent in the same container or on the same floor. This is /tg/'s precedent, where water vapour is a real gas that wets floors and condenses, and SS14's, where puddles evaporate. Only an open container lets its contents boil off or take in condensation; every container, open or sealed, trades heat with the room (§5). Matter never appears or vanishes on its own: what leaves a container, a floor, a body or the air arrives somewhere, or goes to space, the walls, a fire or a body's chemistry. A liquid boils only as fast as heat reaches it, taking its latent heat from the air around it, so a kettle-sized spill in a warm room steams off slowly and one on a fire flashes off; a spill warms or cools the room it lies in; water vapour fogs the air faintly and beads back onto a cold floor. A sealed can doesn't boil off. Breathing a gas the body knows, such as plasma, carries it into the blood, where it acts as the reagent does.

**What is a gas at room temperature stays dissolved in a vessel.** Oxygen, nitrogen, hydrogen, chlorine and fluorine pour from the chem dispenser and sit in an open beaker as part of the mix; they leave as gas only once the mix is spilled. /tg/ keeps them in beakers the same way, and most of its medicine needs them (`code/modules/reagents/chemistry/machinery/chem_dispenser.dm`). **Powders pour.** Carbon, iron, salt, ash and sugar are fine powders that pour and mix like a liquid; only what has been chilled below its own freezing point is stuck.

**Color is diegetic partial information, not full identification.** A player can always see a beaker holds a clear blue liquid — that's a property of the world, not hidden — but "clear blue liquid" and "this is antitoxin" are two different facts. The first is free; the second needs §7.

## 3. Containers and transfer

Beakers, bottles, syringes, patches, and pill casings are the physical vessels reagents live in — each with a capacity, holding one mixed volume of reagents rather than segregated compartments. Moving reagent between two containers, or dosing a patch/pill from a beaker, is a plain interaction: hold one container and use it on the other. Dragging an item moves the item (`inventory-storage.md` §6), so it never pours.

- **Pour into and fill from.** Using a held container on another pours from the held one into the target; the same pair also offers the reverse, filling the held one from the target. Something that can only be drawn from, such as a fuel or water tank, only fills, and there a plain click does it. A full container or a dry tank says so instead, and a click never sets the container down on the tank. This is /tg/'s cup (`code/modules/reagents/reagent_containers/cups/_cup.dm` `interact_with_atom`, and its secondary for drawing).
- **A container pours a set amount.** Each kind of vessel has a few amounts it pours at a time (a beaker 5 to 50 mL, a bucket a quarter litre up to all of it), and the player steps through them on the held vessel. A pour moves that amount, or less when the source runs out or the target fills, and says how much went. Pouring out onto the floor and scooping a puddle up go by the same amount, so a vessel fills, pours and empties in the same steps (owner, 2026-12-19). A vessel holds what the real one does: the large beaker is 250 mL where /tg/'s holds 100, because a 100 mL one stood too close in size to the 50 mL to tell apart (owner, 2026-12-19). /tg/'s `amount_per_transfer_from_this` and `possible_transfer_amounts` (`code/modules/reagents/reagent_containers.dm`); a sink fills by the same amount (`code/game/objects/structures/water_structures/sink.dm`).
- **Open and sealed.** Only an open container pours in or out, or can be drunk from. A soda can starts sealed and is opened once; a tank's tap lets it be drawn from but not filled by hand. /tg/'s `REFILLABLE`, `DRAINABLE` and `OPENCONTAINER` flags (`code/__DEFINES/reagents.dm`) and its soda can's `open_soda`. A frozen reagent stays in its container (§2) while the rest pours.
- **Drinking** from a held open container is a gulp into the stomach (§9), at the player's own risk when the contents are unknown (§7), picked from its menu; a press of the use key drinks only from a container with a single amount, an opened can; holding it drinks from either, a gulp every 1.25 seconds (/tg/'s `loop_drink`; owner, 2026-12-22). /tg/'s cup `try_drink`. A gulp is 25 mL from a glass, a mug, a can or a bottle of drink, and 5 mL from lab glass, a chemist's bottle or a bottle of fertiliser or killer, whose mL is one of /tg/'s units. Buckets and the water cooler's jug aren't drunk from.
- **Spilling and breaking.** An open vessel knocked over, thrown or walked into spills, as a bucket does; held, it pours out onto the floor, and only a bucket is thrown out. A mug and the hot drinks' cups spill the same way; the robust coffee's lid has a hole to drink from and doesn't hold it in, as /tg/'s coffee cup is an open container. A drinking glass breaks on any hard hit, dropped from the hand, knocked off a table or thrown, and leaves all it held on the floor, and one time in three a glass shard (/tg/'s `prob(33)`); set down or shoved along the floor, it doesn't (the shove: owner, 2026-12-25). /tg/ smashes drinking glasses only when thrown (`code/modules/reagents/reagent_containers/cups/drinks.dm` `smash`); here any hard impact does (owner, 2026-12-18). A bottle breaks as a drinking glass does, but its broken neck stays behind, as in /tg/ (`smash` leaves a `broken_bottle`), and holds nothing any more. Thrown, it keeps its drink until it lands. /tg/'s bottle also breaks over a head it is swung at, and the broken one cuts; neither is in yet. Beakers are lab glass and don't break, as in /tg/: a chemist's work shouldn't end with a dropped beaker (owner, 2026-12-19).
- **Droppers and syringes** move small, exact amounts. A dropper holds 5 mL and moves 1 to 5 at a time; a syringe holds 15 mL and moves 5, 10 or 15. With either in hand, a plain click on a container draws up when it's empty and squirts or injects into it when it isn't; neither fills at a sink or pours on the floor, and neither is drunk from. /tg/'s `dropper.dm` and `syringes.dm`. /tg/ draws a syringe on right click; SS3D has none, so an empty syringe draws on a plain click as the dropper does, and its menu's Draw tops it up (2026-12-19).
- **Liquid looks liquid.** An open container's liquid stays level as it tips and sloshes when it's moved, stopped or swung (owner, 2026-12-19); it's a cue that something is in there, not a simulation, and nothing spills from a slosh alone.

**A container is the reaction vessel.** When two incompatible or matching-recipe volumes end up sharing one container, resolution runs immediately per §4–§6. There's no separate "mix" button; pouring is the trigger.

## 4. Reactions

**A recipe** names its ingredients, the parts of each it uses, and what it makes. Once they share a container it runs until one of them is gone, whatever the ratio poured; what is left over stays in the mix, and so does anything else that was in there. So a glass can be mixed one pour at a time, a sloppy pour wastes reagent rather than ruining the batch, and one product can be the next recipe's ingredient. When two recipes fit, the one with more ingredients goes first. This is /tg/'s rule (`code/modules/reagents/chemistry/holder/reactions.dm`), for medicine and drinks alike. It replaces the exact ratio this doc asked for before, where a wrong ratio was a hazard and a bystander stopped the reaction (owner, 2026-12-22).

**Condition-gated recipes** additionally require a real physical state at the moment of mixing — most commonly a temperature threshold (needs a heater actually running under the container) or the presence of a catalyst reagent that participates but isn't consumed. This is deliberately scoped narrow: not every recipe needs a condition, only the ones where "this actually requires heat" is a meaningful, teachable fact rather than busywork. A heater is a powered device drawing from its Area's APC exactly like a fabricator (`area.md` §5) — no separate power model for it. **A heat requirement doesn't care where the heat came from** — an external heater and the residual warmth left in a container by a prior exothermic reaction (§5) satisfy the identical check, since both are just the container's actual temperature at the moment of the pour.

**Resolution order on a pour:** two reagents flagged incompatible go first, as a bad mix (§6) → else the first recipe whose ingredients, catalyst and temperature are all there runs and applies its thermal profile (§5), then the mix is looked at again → a recipe that only lacks heat waits, and runs once the container is warm enough.

**Medicine follows /tg/'s recipes**, by the same names and parts (`code/modules/reagents/chemistry/recipes/medicine.dm`, `cat2_medicines.dm`, `others.dm`), without pH, purity or overheating. What a chemist can do badly is leave spare fuel in a beaker that is then heated (§5), leave the wrong leftovers in a dose, or give too much. Three things differ: a batch always makes as much as it used, since matter doesn't appear or vanish (§2), so morphine leaves water behind for the chemist to separate; and ash forms a little cooler than in /tg/, below the point where oil catches fire; and ethanol boils at 247 °C instead of 78 °C, or an open beaker hot enough for morphine (207 °C) would lose it (no SS13 precedent: /tg/ reagents don't boil off). Nothing boils off while the beaker sits in the heater.

### 4a. Drinks

The bar mixes by the same rule with the same vessels; a cocktail is a recipe. The booze dispenser and the soda dispenser pour /tg/'s two lists (`code/modules/reagents/chemistry/machinery/chem_dispenser.dm` `drinks/beer` and `drinks`), chilled, and every /tg/ cocktail that can be made from those taps alone is in (`code/modules/food_and_drinks/recipes/drinks/`), those built on another cocktail included: rum and cola make a Rum and Coke, and lime turns that into a Cuba Libre. Mixes that need fruit, blood, plasma or a trader's bottle come with the systems that supply them (owner, 2026-12-22).

- **Each drink has its own colour**, so a glass shows what is in it. Drinks that are clear in life (vodka, tonic, soda water) are clear here; /tg/ colours them for its sprites.
- **Ice is an ingredient** that pours, as in /tg/, not frozen water (§2).
- **Each drink has a strength**, /tg/'s `boozepwr`: beer 25, wine 35, vodka 65, whiskey 75. §8a says what it does.
- **Each soda can is full of its own drink**, as in /tg/ (`code/modules/reagents/reagent_containers/cups/soda.dm`): cola, tonic water, lemon lime in the Beepy Lime. The Duke Purple Tea holds tea (/tg/ serves it in a mug), the Canned Laughter holds /tg/'s laughter reagent, and the Canned Air holds oxygen where /tg/'s is four parts nitrogen to one of oxygen. Beep's Soda is SS3D's own drink, and the generic pop is soda water. Laughter does nothing to a body yet; /tg/'s makes the drinker laugh.
- **Each hot drink comes full in its own cup**, as in /tg/ (`code/modules/reagents/reagent_containers/cups/drinks.dm`): robust coffee holds coffee, the Duke Purple tea mug holds tea, and the hot cocoa mug holds hot cocoa (/tg/ adds sugar; ours counts as already sweetened). The caffe latte is SS3D's own cup, of the caffe latte /tg/ only mixes at the bar. The cups are refilled and drunk from like a mug. They come at the room's temperature for now, not hot.
- **Each bottle of alcohol comes full of its own drink**, by /tg/'s names (`code/modules/reagents/reagent_containers/cups/glassbottle.dm`): Chateau de Baton cognac, Doublebeard's wine, tequila, Tunguska vodka and Robert Robust's coffee liqueur (kahlua) hold 750 mL, and Magm-Ale and Space beer 330 mL. Original French wine is SS3D's own, with its own French wine, as strong as wine but no cocktail's ingredient. They come open, and the Booze-O-Mat sells them (`economy.md` §5).

## 5. Reaction thermodynamics

Every reaction — condition-gated or not — carries a thermal profile: exothermic (releases heat) or endothermic (absorbs heat), with a magnitude. The magnitude is an amount of heat per amount reacted, not a fixed temperature change: the same reaction warms a small vial far more than a large beaker, because there's less liquid to share the heat. This is the mechanism that makes "needs heat" in §4 a real physical fact rather than a flavor label on a recipe.

**A container tracks its own temperature**, starting at ambient (whatever the local atmosphere already provides, per the same black-box treatment atmospherics gets everywhere else in this project) and shifting by a reaction's magnitude the moment that reaction fires. Left alone, it decays back toward ambient over time — a rate, not a design decision. This one real number is read by §4's condition gates, written by every reaction that fires, and read again by the consequences below — one shared value, several consumers, not a parallel heat system bolted on beside the recipe system.

**Reaction chaining falls out of this for free.** Because a heat gate only cares about the container's actual temperature (§4), an exothermic reaction's own output can satisfy a second recipe's heat requirement without an external heater ever being involved — two reagents combine, the exotherm heats the container, a third reagent poured in immediately reacts against that residual heat. Nothing new to build for this; it's the same check reading the same number at a different moment.

**Runaway risk — correct doesn't mean safe.** An otherwise-correct exothermic reaction (right ratio, right condition) that pushes the container's temperature past that mixture's flash threshold triggers Ignition (§6) even though the recipe itself resolved exactly as intended. This is deliberate: getting the recipe right is necessary, not sufficient — walking away from a hot reaction, or stacking exotherms in the same container, is a real, learnable risk rather than something a correct recipe forecloses.

**Heat vents to the room, not just the container.** Once a container's temperature crosses a threshold, the excess heat bleeds into the local atmosphere — the same decoupled relationship every other doc already has with atmospherics (this doc's own gas-release consequence, a shuttle's hull breach, an electrical fault). A sufficiently hot reaction can measurably warm the room it's in, and if that room's atmosphere is already primed by something unrelated — a gas leak from a different mistake entirely — the vented heat is what ignites it. A real cross-system causal chain, not two systems that happen to share a word.

**Endothermic reactions are the mirror, and a real one.** A container's temperature can drop below ambient the same way it rises above it. Cold enough, it produces a visible frost/ice effect on the container and its immediate surroundings — an examinable, real cold object, not just a recipe flag. This isn't cryogenics — no cryo mechanic is designed here — but it's the exact physical primitive a future cryogenics pass would need (a real, trackable temperature value on a container), so that pass wouldn't have to invent one from scratch.

## 6. Bad mixes — real consequences

Two triggers produce a hazard event:

- **Flagged-incompatible pairs** — reagents that are volatile together regardless of ratio (an oxidizer and a reducer, for instance).
- **A runaway exotherm** — a *correctly* fired reaction whose own heat output (§5) pushes the container past a flash threshold. The recipe worked exactly as intended and the danger showed up afterward.

A wrong ratio or a missing condition is not a hazard: the ratio decides how much reacts, and a mix that is too cold waits (§4). /tg/ has no hazard for either (owner, 2026-12-22).

The consequence is chosen by what's actually in the container, not a random roll off a table:

| Consequence | What causes it | Where it plugs in |
|---|---|---|
| Corrosive foam | Certain incompatible pairs | Local area-of-effect; damages exposed limbs on contact using the existing brute/burn model |
| Gas release | Volatile pairs — **only for reagents with a gas form** (§2; the gas set is `atmospherics.md` §3) | Adds that gas to the tile's air (`atmospherics.md` §2), which reaches anyone breathing it the way any bad air does (`health.md` §2) |
| Ignition | Combustible reagents crossing their flash condition, including a correct exotherm's own container temperature crossing that same point (§5) | Burn damage on contact; if the air around can burn, it's fire's job from there (`atmospherics.md` §5) |
| Flash-freeze | The cold mirror of ignition — a flagged-incompatible cold pair, dropping container temperature hard enough to burst into frost | Local area-of-effect; a visible ice/frost burst, cold exposure on contact — cold exposure per `health.md` §2, not a new damage type |
| Small blast | A narrow set of genuinely explosive combinations | A small blast at the container's tile, through the general blast model (`explosives-destruction.md` §2) with a small yield |

No separate "chemistry accident chance" stat exists anywhere — the mixture and its actual temperature (§5) are the only inputs, so a player (or a wiki) could in principle predict every bad mix from first principles, the same "reason about it, don't guess" standard the hacking interface's real schematics already set.

## 7. Identifying unknowns

A reagent's visible property (§2's color) is always free. Its name and effects are not, until analyzed:

- **Chemical analyzer** — a handheld tool, Tier 2 action on a container. Resolves instantly (no minigame), consistent with this project's stance that gating information behind a device beats gating it behind a puzzle.
- **Before analysis**, examine shows only color, approximate volume, and state — enough to reason about ("don't drink the unlabeled orange stuff"), not enough to know exactly what it does.
- **A label is a claim, not an analysis.** What a ChemMaster packed says its main reagent and size (§10), and nothing about what else is in it. A poisoned pill is possible, as in /tg/.
- **After analysis**, the container's contents are legible the same way any other identified item is — full name, and on hover/examine, its known effect category.

This mirrors the hacking interface's crew/engineer/hacker discovery split in spirit (`hacking-interface.md` §3–4) without needing three separate views — chemistry only needed the one axis: analyzed or not.

## 8. Bloodstream — feeding the existing systemic model

This is the integration point the rest of the doc exists to set up. Once a reagent enters the bloodstream (§9), it isn't a new pool sitting beside health's existing ones — it's an input into them:

- **Metabolism.** Each reagent in the bloodstream depletes at its own rate. While present, it continuously applies its defined effect.
- **Medicinal reagents** subtract directly from the brute, burn, or toxin pools `health.md` §2 already tracks — this is what antitoxin (already name-checked there, never defined) turns out to be: a reagent whose effect is "reduce toxin pool per tick while present," nothing more exotic.
- **Healing from the blood is shared out.** A medicine that heals wounds or burns heals every hurt body part at once, each in proportion to how hurt it is, where a patch or a dressing heals the one it is put on. It never reopens a wound that was bandaged. A severed limb gets nothing.
- **Organ side effects are left out.** /tg/'s libital harms the liver, its aiuri the eyes and its multiver the lungs. Organs mend far slower than a course of medicine is taken (`health.md` §3), so the right dose would leave a patient worse off; overdose is the price of too much instead.
- **Raw chemicals are poison.** The acid, the halogens, the heavy metals, fuel and the half-made steps of a medicine all poison whoever swallows them, as in /tg/.
- **Medicine doesn't need a working liver.** It is used up at its own rate in any patient, so a dose is worth the same in all of them and sleep always ends. Poisons and drink are cleared by the liver.
- **Overdose is not a separate exotic state.** It grows with how far over the line the dose is: a little over makes someone sick, far over kills. That goes for antitoxin too: past its line it clears no more toxin. Crossing a reagent's dose threshold routes into the same toxin pool everything else poisons through — "too much of a good thing" and "poison" are mechanically the same event, the "one shared mechanism" principle already used elsewhere in this project rather than a parallel overdose system.
- **Sedation resolves surgery's deferred item.** A sedative reagent doesn't touch brain function (that's organ damage, and sedation isn't damage) — it pushes a separate, reversible consciousness-suppression value that gates against the same unconscious/critical threshold check `health.md` §4 already defines for brain function. Cross the threshold from either source and the character is unconscious; only the recoverability differs, and that difference is exactly correct — sedation wears off, brain damage doesn't. This is what makes surgery's "already unconscious or restrained" precondition (`surgery.md` §6) satisfiable through chemistry without inventing anything new there.

**The medicines**, by /tg/'s names (`cat2_medicine_reagents.dm`, `medicine_reagents.dm`). A mL of medicine counts as one /tg/ unit; a mL of drink as a fifth of one (§8a), because glasses here are larger.

| Medicine | What it does | Too much |
|---|---|---|
| Libital | Heals wounds | over 30 mL |
| Aiuri | Heals burns | over 30 mL |
| Antitoxin | Clears toxin and shortens irradiation (`health.md` §2). It is what /tg/'s multiver recipe makes, without multiver's purge of other medicine | over 30 mL |
| Convermol | Clears oxygen debt, and leaves a fifth of it behind as toxin | over 35 mL |
| Epinephrine | Holds a dying patient: while it is in the blood a critical patient's heart and brain stop failing. It cures nothing and doesn't restart a stopped heart | over 30 mL |
| Saline-glucose | Restores blood volume slowly, where a transfusion does it at once | over 60 mL |
| Mannitol | Heals the brain. It does nothing while the heart is stopped, so it can't stretch the time a defibrillator has | over 15 mL |
| Morphine | A painkiller (`health.md` §6) at any dose. Above about 10 mL the patient grows drowsy, then sleeps for a minute or more, and wakes by themselves | over 30 mL |
| Omnizine | Heals wounds, burns, toxin and oxygen debt all at once, slowly. It can't be made on the station; it comes in the Syndicate's cigarettes (`smoking.md` §2b) | over 30 mL |

### 8a. Alcohol

Drink raises one level, how drunk the body is, on /tg/'s scale and with its thresholds (`code/datums/status_effects/debuffs/drunk.dm`, `alcohol_reagents.dm`). Stronger drinks and more of them raise it faster; it always wears off; water dilutes the drink and sobers, so a glass of it alongside about halves the effect. Drinking a full 250 mL glass at once peaks near 16 for beer, 22 for wine and 48 for whiskey, and the alcohol stays in the blood for minutes, so glasses add up (owner, 2026-12-22).

| From | What happens |
|---|---|
| 11 | Others see they are flushed; shots spread wider, more with every step up |
| 16 | Speech slurs, with hiccups and burps, on the radio too |
| 25 | The path drifts off to either side while walking, the view sways a little, and sight starts to blur |
| 41 | Their breath smells of alcohol |
| 51 | Vomits now and then |
| 61 | Stumbles now and then; looks a drunken mess |
| 71 | Sight swims badly, in and out: the warning before passing out (/tg/ blurs only from here; owner, 2026-12-22) |
| 81 | Alcohol poisoning: toxin builds up and doesn't recover |
| 91 | Passes out, and comes to below 75; the poisoning doubles, and doubles again past 101 |

- **The walk drifts instead of turning at random.** /tg/ sends some steps the wrong way, which on a grid reads as a stagger; in 3D it reads as the keys not working. Here the path curves off course and back, so a drunk can still get somewhere by correcting for it. The sway of the view is kept small on purpose, against motion sickness (owner, 2026-12-22).
- **Poisoning uses the toxin pool** (§8), so antitoxin and rest treat it. /tg/ also harms the liver and the brain; that waits for a pass on long-term drinking.
- **A health scanner reads every such drink as alcohol**, in one line. /tg/'s lists each drink by name (owner, 2026-12-22).
- **Holding the use key drinks gulp after gulp** (§3), so nobody clicks a glass empty.
- **The blood keeps room for an injection**, so a drunk can always be treated.

### 8b. Hallucinogens

LSD is /tg/'s mindbreaker toxin (`code/modules/reagents/chemistry/reagents/toxin_reagents.dm`, the drug in its `lsd` pill): one part each of silicon, hydrogen and antitoxin, no heat. It does no damage and has no overdose; more of it only lasts longer. A 10 mL pill creeps up over about half a minute and lasts a few minutes (owner, 2026-12-24: sights, sounds and lines).

- **Sights.** The whole view melts: it flows and swirls like a liquid, rings run outward, bands of rainbow colour drift over everything, outlines glow and whatever moves leaves a trail. It is far stronger than the drunk's sway (§8a) on purpose (owner, 2026-12-24). It bends least in the middle, around the body, so its player can still walk, and the HUD stays straight and keeps its colours. A click still lands where the cursor really is, not where the thing seems to be.
- **Being hurt still shows.** Low oxygen, blood loss, shock and dying thin the trip out as they worsen, so the warnings on screen show through (`main-hud.md` §5).
- **It can be slipped to someone**, by syringe, in a pill or in a drink, as any reagent can. That suits a game of deception, and the health scanner gives it away.
- **Sounds that aren't there.** Every 20 to 80 seconds, twice as often at the height of it, the tripping player alone hears something nearby (a door, a shot, a distant blast, breaking glass) or reads a line such as "You feel a tiny prick!" The odds and the words are /tg/'s (`code/modules/hallucination/`).
- **Nobody else notices anything**, and nothing false is ever said about another player's actions.
- **Left out for now:** /tg/'s false people, items and fires, which need things in the world only one player sees. The health scanner has no special line: it lists LSD and its amount like any reagent in the blood.

### 8c. Addiction

A body that has used up enough of a drug starts to need it. The rule is /tg/'s (`code/modules/reagents/withdrawal/_addiction.dm`), and one rule serves every drug (owner, 2026-12-26). What is used up in the blood counts, not what is in it, so one large dose hooks nobody sooner than the same amount spread out.

| Drug | Hooked after | Early on | Then | At worst |
|---|---|---|---|---|
| Nicotine | 10 mL, about a cigarette and a half | A craving, a slight shiver | Shaking, a cough now and then | Shaking hard, coughing often |
| Alcohol | 375 mL of whiskey, 625 mL of beer: the stronger, the less | A craving, a slight shiver | Shaking | Shaking hard |
| Morphine | 30 mL | Aches | Aches, a slight shiver | Vomiting now and then |

- **It starts a minute after the last of the drug has left the blood**, and gets worse at two and at three minutes. Any of the drug stops it at once: a single puff, a sip, a small dose.
- **Withdrawal tires you.** Stamina comes back a tenth slower at first, then a fifth, then three tenths. This stands in for /tg/'s mood penalty, which SS3D has no system for. It is a nuisance, never a danger: no withdrawal does harm.
- **It passes.** Going without wears the addiction off, faster the worse it feels: about four minutes for someone barely hooked, at most nine for the heaviest user. Each player reads when a craving sets in, when it gets worse and when they are over it.
- **Others see the shaking and hear the coughs**, and the health scanner names the addiction. It is a tremble of the hands and head that comes and goes, with a shiver through the shoulders now and then, not the jolts of an electric shock (owner, 2026-12-26).
- **Needing several drugs at once shakes harder than needing one:** their shakes add up, as far as the hardest a body shakes (playtest, 2027-01-01). At their worst, nicotine and alcohol together already reach it. Only the shaking adds up: stamina follows the worst of them, and each drug keeps its own coughs or vomiting.
- **It belongs to the body.** A new body starts clean.
- **Left out:** hallucinations and seizures from alcohol, since both would do harm or need systems of their own, and addiction to hallucinogens, which here do no damage and have no overdose (§8b).

## 9. Delivery methods

- **Giving a drink** — an open vessel clicked on someone else, in help, gives them a gulp in 3 seconds, the vessel held to their mouth all the while; those near are told as it starts, and either of you moving stops it (/tg/ `_cup.dm`). The unconscious can be given one, the dead can't.
- **Ingestion** (drinks, pills) — slowest onset; enters the bloodstream at a metabolism-gated rate rather than instantly, giving food/drink a real, if minor, timing cost.
- **Pills** — swallowed at once by yourself; giving one to someone else takes 3 seconds, they're warned as it starts, and either of you moving stops it, as with a syringe (/tg/'s `applicator.dm`). An unconscious patient can be given one, a dead one can't. A pill can also be dissolved in any open vessel that has liquid in it. It goes through the stomach, so it is the wrong tool for a dying patient: that is what the syringe is for.
- **Injection** (syringe) — a Tier 2 targeted action against an exposed zone; fastest onset, direct to bloodstream. Into yourself it's at once; into someone else it takes 3 seconds, they're warned as it starts, and either of you moving stops it (/tg/'s `CHEM_INTERACT_DELAY(3 SECONDS)`). No more goes in than the blood has room for. Thick clothing over the zone blocks a needle, as in /tg/ (`try_inject`).
- **Medipen** (/tg/ `hypospray.dm` `medipen`) — one dose anyone can give: used in hand it goes into yourself, clicked on someone it goes into them, all of it at once with no wait. That is what it has over a syringe: it is for the body dying in front of you, in the hands of someone who isn't a doctor. It goes in through any clothing, a spacesuit included. The holder's hand turns the needle to the spot clicked, crouching to someone on the floor, or into their own thigh. Whoever it goes into feels the rush, as their player sees it: for a second and a half the view's colours split and its edges blur and darken, at once and then once more, softer (owner, 2026-12-31). The rush is only a look, only a medipen gives it, not a syringe, and it never flickers. Then the pen is spent: its cap is open with the needle out, its button in and its window red instead of green, in the hand and in the slot, and examining it says so. Nothing refills it. Frozen, it gives nothing and says so. The crew's holds 10 mL of epinephrine. /tg/'s also has formaldehyde, which keeps a corpse's organs, and coagulant; neither exists here yet.
- **Inhaling** (a smoke, `smoking.md` §2a) — goes from the lungs straight into the blood, a little with every puff, as fast as an injection but never as much at once. It is the only way in that leaves both hands free.
- **Patches** (transdermal) — applied to a zone, delivers passively over time. Sits in the same family as bandages and burn dressings in the health doc's field-treatment tier (§6 there) — a zone-applied item with a gradual effect, not a new interaction pattern.
- **IV** — a container attached and left running, continuous delivery over time. Reuses the existing "Blood transfusion / IV" field-treatment entry health §6 already names without defining the mechanism; the furniture/attachment specifics are out of scope (§13).

## 10. Production

- **Chem dispenser** — the wall-mounted source of base reagents. Reuses the diegetic device-screen pattern (`hacking-interface.md` §2): a tap list of base reagents with an amount selector, dispensing into the one container placed in it (taken back out by hand or from the screen; putting another in hands the first one back, /tg/'s `replace_beaker`). A press pours at once. No ID check: the chemistry room's door is the gate, as on /tg/ (owner, 2026-12-19). Each unit dispensed costs energy from the machine's own store, which its Area's APC refills slowly (`area.md` §5): /tg/'s cell, 100 J a unit from 100 kJ refilled at 300 W, so a run of heavy use leaves it recharging for a while. The amounts on offer are the placed container's own (§3). The bar's soda and booze dispensers are the same machine with a drinks list, and serve drinks cold. /tg/'s `chem_dispenser` and its `/drinks` subtype (`code/modules/reagents/chemistry/machinery/chem_dispenser.dm`).
- **Reagent grinder** — same diegetic-screen family, a small machine that extracts reagent from an inserted item (a plant, a piece of food). Assumes those source items already exist as holdable objects; doesn't design botany or food itself.
- **Chemical heater** — brings the vessel placed in it to a temperature the chemist sets, heating or cooling, and holds it there until switched off. Its chamber keeps the heat in while it runs. It names the recipe in the vessel that is still waiting for heat, and warns when something in it would catch fire before the target. It draws from its Area's APC (§4). /tg/'s `chem_heater.dm`, without the pH buffers.
- **ChemMaster** — packs what is in a placed vessel into pills or bottles of a chosen size. The chemist picks which of its reagents go in and the rest stay behind, so it is also how a mix is separated; /tg/ does this by moving reagents into the machine's own buffer (`chem_master.dm`). A run of pills comes out in one pill bottle. What it makes is labelled with its main reagent and size (§7). It replaces the pill press this section named before: /tg/ has one machine for both.

None of these invent a new machine-interaction pattern — they're all the fabricator/FDU screen wearing a chemistry-specific reagent list instead of a parts list.

**Water cooler** — a drinks point, not a dispenser: it serves the water of the jug set in its socket, and the jug owns that water (it is filled at a sink, carried over and set on top). A plain click with an empty hand drinks one gulp (50 mL) straight from the spout, with no cup, and a click with a vessel fills it by its pour amount. /tg/'s `water_cooler` hands out paper cups instead (`code/modules/reagents/reagent_dispenser.dm`); SS3D skips the cup. The jug moves only through the cooler's own verbs: anyone can set one on or take it off from the radial menu, and a jug in hand can't be drunk from. A dry jug is swapped for a filled one, or refilled where it stands by pouring a vessel onto the cooler, which pours into the jug.

## 11. HUD touchpoints

No new permanent chrome — same discipline as every other doc in this project.

- **A held container shows how much it pours** on its hand slot, the way a stack shows its count, and the pour verb says it too ("Pour 10 mL into"). The amount is picked from the held container's menu, where every amount is listed and the current one is marked, so changing it is one pick rather than a count of presses; the use key still steps to the next one, on every container with more than one amount, cups and glasses included, as /tg/'s in-hand click does (`code/modules/reagents/reagent_containers.dm` `attack_self`; owner, 2026-12-18). No amount is set by holding, timing or scrolling, and every change and every pour says in words how much moved.
- **Container contents** are legible via hold-examine, matching the existing on-demand readout convention: known contents show name and volume, unanalyzed contents show only color, approximate volume, and state (§7).
- **Container temperature is a free diegetic property, same as color.** Hold-examine shows a qualitative read — cool, warm, hot, frosted — without needing analysis (§7) to unlock it, and a hot or frosted container renders that state visibly on the object itself (steam, condensation, frost), the same "let the world carry the information" rule the rest of this project already follows.
- **Active bloodstream reagents** extend the existing organ-status readout (`health.md` §7) with a short list of what's currently metabolizing and roughly how much dose remains — same interaction, more revealed, no new panel.
- **Two new alert-stack entries**, following the existing hidden-until-relevant pattern: an overdose warning (toxin pool rising from dose rather than injury) and a sedation/unconscious-risk warning as the suppression value approaches the threshold in §8.
- **Dispenser, heater, ChemMaster and grinder** are diegetic device screens only, rendered on the machine itself — no separate chemistry panel.

## 12. Worked examples

**A — Standard treatment:**

| Step | What happens | Chemistry state |
|---|---|---|
| 1 | Chemist dispenses base reagents at the chem dispenser in the chemistry room | Screen shows the tap list and the store's charge; a tap pressed pours the vessel's amount at once |
| 2 | Correct ratio poured into one beaker | Reaction resolves immediately to antitoxin, yield per the recipe |
| 3 | Antitoxin drawn into a syringe, injected into a poisoned patient | Reagent enters bloodstream at injection's fast onset |
| 4 | Antitoxin metabolizes | Toxin pool ticks down each tick it's present, per §8 — the same pool the poisoning raised |

**B — Bad mix:**

| Step | What happens | Chemistry state |
|---|---|---|
| 1 | Player pours two reagents that need a heat step into an unheated beaker, ratio otherwise correct | Condition isn't met: the mix waits, and nothing is lost |
| 2 | They add a third reagent that is volatile with one of them | Gas release triggers |
| 3 | Released gas changes local atmosphere composition | Feeds into the existing atmospherics system, which raises toxin/oxy debt on anyone nearby exactly as a breached suit already would |

**C — Sedation enabling field surgery:**

| Step | What happens | Chemistry state |
|---|---|---|
| 1 | No table available, patient conscious | Surgery's restrained-or-unconscious precondition isn't met yet |
| 2 | Chemist applies a sedative patch to the patient | Suppression value begins rising per the patch's delivery rate |
| 3 | Suppression crosses the consciousness threshold | Patient goes unconscious — same threshold check health §4 already runs for brain function, different source |
| 4 | Surgeon proceeds without needing to cuff the patient | Surgery's deferred precondition (`surgery.md` §6) is now satisfied through chemistry |

**D — Identifying an unknown:**

| Step | What happens | Chemistry state |
|---|---|---|
| 1 | Security finds an unlabeled vial on a suspect | Examine shows only "clear liquid, ~10 mL" — no name, no effect |
| 2 | Vial is run through a chemical analyzer | Full identification resolves instantly, name and effect category now legible |

**E — Runaway exotherm:**

| Step | What happens | Chemistry state |
|---|---|---|
| 1 | Chemist mixes a condition-gated recipe correctly — right ratio, heater running | Reaction fires as intended, begins releasing heat per its exothermic profile (§5) |
| 2 | Chemist leaves the heater running instead of pulling the beaker once the reaction completes | Container temperature keeps climbing past the reaction's own flash threshold |
| 3 | Threshold crossed | Ignition triggers per §6 — despite the recipe itself having resolved correctly |

**F — Endothermic coolant, deliberate use:**

| Step | What happens | Chemistry state |
|---|---|---|
| 1 | Chemist mixes an endothermic recipe on purpose | Container temperature drops well below ambient per §5 |
| 2 | Frost visibly forms on the container | A real, examinable cold object — free diegetic information, per §11, same as color |
| 3 | (A future cryogenics pass, not designed here) reads this same container-temperature value | No new primitive needed when that pass happens — §5 already put one in place |

## 13. Out of scope for this pass

- Exact reagent list, ratios, dose thresholds, and metabolism rates (a balancing pass, not a design decision)
- Exact thermal numbers — reaction magnitudes, flash thresholds, ambient decay rate (§5) (a balancing pass, not a design decision)
- Cryogenics as a player-facing system — designed in `cryogenics.md`, which uses the real container-temperature primitive §5 established here
- Blast physics itself — `explosives-destruction.md`
- Gas diffusion/propagation specifics — assumed to already be atmospherics' domain (`area.md` §4), not redesigned here
- Botany/plant growth and food preparation as reagent sources — the grinder assumes harvestable/cookable items already exist as objects, doesn't design where they come from
- Solid reagents as items (powders, ice cubes) — reagents here are liquid, gas or frozen liquid (§2); solids as their own objects are a later content pass
- IV furniture specifics (bed/rack attachment, drip rate UI) — the delivery method itself is defined in §9, the hardware isn't
- Disease/infection interactions — designed in `virology.md`; cure reagents are ordinary recipes per this doc's §4, nothing further needed here

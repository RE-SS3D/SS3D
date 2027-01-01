# Botany — design document

> Status: active

Formalizes growing plants: the tray and what its plant needs, the crops, what is in their produce, how seeds breed and mutate, and the Botanist's job. The Cook needs ingredients, the Chemist can use a second source of medicine, and `hunger.md` wants raw food that isn't a crate. The owner set the scope on 2026-12-28: the whole /tg/ loop with genetics, trait genes and grafting, at /tg/'s pace.

## 1. Design philosophy

**A plant is a slow machine you keep fed.** Nothing happens in the first minute and nothing is lost in the first five. The work is a round of small visits: water, feed, weed, harvest. A Botanist with six trays always has one that wants something, and a crewmate who takes a single tray can manage it too.

**Neglect shows before it kills.** Every need has a light on the tray and a line on examine. A plant declines over minutes, so a Botanist called away comes back to a poor harvest more often than to a dead one.

**Genetics is the long game.** A first harvest feeds people. Breeding the same crop for potency, or coaxing out a mutation, is what a whole shift in hydroponics is for. Every seed carries its own numbers, and what a player does to a plant is passed on to its seeds.

**Precedent.** /tg/station (`code/modules/hydroponics/`): the tray's cycle in `hydroponics.dm`, seed stats and mutation in `seeds.dm`, `plant_genes.dm` and `hydroponics_chemreact.dm`, crops in `grown/`. The numbers below are its numbers unless §9 says otherwise.

## 2. The tray

A tray holds one plant, up to **100** water, **20** nutriment (fertiliser or anything else poured in), and keeps count of weeds (0–10), pests (0–10) and toxicity (0–100). Trays placed on a map start full: 100 water and 20 units of E-Z Nutrient, which feeds a plant for six to seven minutes.

Every **20 seconds** the tray takes one step. A living plant ages by one, and:

| Condition | What it does each step |
|---|---|
| Water | Drinks 1–6. At 10 or less it loses 0–1 health, and at 0 up to 2 more. Mushrooms don't mind being dry |
| Nutriment | Uses 1 in all. With none left it loses 1–3 health. Without a living plant the tray keeps its fertiliser; a killer or a poison goes on working and is used up |
| Watered and fed | Gains 1–2 health, up to its endurance |
| Dark | Loses 2 health; mushrooms are unharmed |
| Toxicity 40 / 80 | Loses 1 / 3 health; toxicity falls by 2 / 3 |
| Pests 4 / 8 | Potency falls by 1–4 / 2–6, never below 30 this way |
| Weeds 5 | Yield falls by 1–2, never below 3 this way |
| Older than its lifespan | Loses 1–5 health |

**Weeds show**: they come up as tufts at the edge of the tray from the first one, and ten of them crowd it. The alert light comes on at 5.

**Growing is something you see.** A plant sprouts, each new look starts at the height of the last and grows on over a few seconds, and what is pulled or picked sinks away with a few leaves flying. Weeds come up and go tuft by tuft. What was in the tray before you came near just stands there.

Weeds and pests arrive on their own: weeds by the plant's own weed chance and rate, pests one step in twenty. Weeds that fill a tray (10) can take it over with a wild mushroom when nothing grows there. At 0 health the plant dies and stays as a dead plant until someone clears it.

**The lamp needs power.** A tray's own lamp is its daylight, so an unpowered tray is dark. A **dirt mound** has no lamp, no lights and needs no power: slower to read, impossible to cut off.

**Lights on the tray**: water 10 or less, nutriment 2 or less, health at half of endurance or less, weeds or pests at 5 or toxicity at 40, and ready to harvest. Examining says the same in words and gives the water and nutriment figures.

## 3. Growing and tending

1. **Plant** a seed packet, or a graft (§6), in an empty tray. It is used up.
2. It grows through four looks until its **maturation** age, and carries its first produce **production** steps later.
3. **Harvest** by hand. It gives its **yield** in produce. A plant with perennial growth keeps standing and bears again after another production time; any other is used up.

**Handling a plant takes a moment, using a machine doesn't.** Planting and harvesting take 1 second, clearing weeds, grafting and gene shears 2, digging a plant out 5. Stepping away or getting hurt stops it. Pouring, composting and loading a machine are instant.

| Tool | Use |
|---|---|
| Any open vessel | Pours into the tray: water tops up the water, anything else goes to the nutriment. Fresh water dilutes toxicity |
| Cultivator | Clears all weeds |
| Plant bag | Harvests a tray straight into it (§7) |
| Spade | Digs the plant out, 5 seconds |
| Secateurs | Cut a graft (§6) |
| Gene shears | Cut a trait gene out (§6) |
| Plant analyzer | Reads the tray, a plant, a seed, produce or a graft (§5) |
| Produce | Put back in a tray, it composts into nutriment |

**Fertilisers and chemicals**, each step while at least a unit is in the tray:

| Reagent | Effect |
|---|---|
| E-Z Nutrient | Potency and yield creep up, instability a little |
| Left 4 Zed | Instability climbs fast; heals a little |
| Robust Harvest | Yield creeps up faster, instability falls |
| Weed killer | Weeds fall by 1–2; slightly toxic |
| Pest killer | Pests fall by 1–2; toxic |
| Unstable mutagen | Instability climbs |
| Ammonia, diethylamine | Health and potency; diethylamine also harms pests |
| Sugar | Feeds weeds and pests |
| Toxins, acids, fuels | Toxicity and lost health |

A new tray's first dose is already a fertiliser, so a crop grows with nothing but water for its first twenty steps. What is in the water tints it.

## 4. Crops

Ages are in steps of 20 seconds. **Yield** is produce a harvest, **potency** the starting potency.

| Crop | Mature | Then bears every | Yield | Potency | Starts with | Notable contents |
|---|---|---|---|---|---|---|
| Wheat | 6 | 1 | 4 | 15 | | nutriment |
| Potato | 10 | 1 | 4 | 10 | soil lover | nutriment, vitamin |
| Carrot | 10 | 1 | 5 | 10 | soil lover | oculine, vitamin |
| Cabbage | 3 | 5 | 4 | 10 | perennial | nutriment, vitamin |
| White beet | 6 | 6 | 6 | 10 | soil lover | sugar, vitamin |
| Onion | 3 | 4 | 6 | 10 | | nutriment, vitamin |
| Garlic | 6 | 6 | 6 | 25 | | garlic juice, nutriment |
| Watermelon | 6 | 6 | 3 | 10 | perennial | water, nutriment |
| Banana | 6 | 6 | 3 | 10 | slippery, perennial | banana juice, potassium |
| Coffee | 5 | 5 | 5 | 10 | perennial | coffee, nitrogen |
| Glowshroom | 15 | 1 | 3 | 30 | glow, fungal | radium, phosphorus |
| Plump helmet | 8 | 1 | 4 | 15 | fungal | nutriment, vitamin |
| Reishi | 10 | 5 | 4 | 15 | fungal | morphine, antitoxin |
| Ambrosia vulgaris | 6 | 6 | 6 | 5 | perennial | libital, aiuri, LSD, a little toxin |
| Cannabis | 8 | 6 | 3 | 20 | perennial | THC |

**Mutations.** An unstable plant can turn into a relative (§5). These never come from the vendor.

| From | Into |
|---|---|
| Wheat | Meatwheat: grain that bleeds |
| Carrot | Parsnip |
| White beet | Red beet, with densified chemicals |
| Onion | Red onion |
| Watermelon | Holymelon, glowing yellow |
| Banana | Mimana: tranquillising |
| Glowshroom | Glowcap; shadowshroom, twice the radium and a dim purple light |
| Ambrosia vulgaris | Ambrosia deus: omnizine; and from that, ambrosia gaia: more of it, and weeds with it |
| Cannabis | Lifeweed: omnizine; deathweed: poison; omega weed: far stronger, glowing green |

## 5. Seeds and genetics

Every seed has nine numbers: **potency** (0–100), **yield** (0–10), **maturation**, **production** (1–10), **lifespan** (10–100), **endurance** (10–100), **instability** (0–100), **weed rate** (0–10) and **weed chance** (0–67); and a set of trait genes. Produce carries its plant's genes, and seeds taken from produce are copies of them, so a harvest from a well-bred plant is worth replanting.

**Potency** sets how much of each reagent produce holds and how big it is. Potency 100 fills 100 units split by the crop's own rates; potency 10 a tenth of that.

**Drift.** While growing, instability does its work each step:

| Instability | Chance each step |
|---|---|
| 20 and up | Its own value, in percent: numbers shift a little (40 and up: twice as far) |
| 60 and up | Half its value: it turns into a mutation (§4), and its instability halves |
| 80 and up | Its value less 75: it gains a random trait gene |

**Cross-pollination.** A living plant next to another, corners included, moves toward its neighbour: each step it closes 10% of the difference in potency and instability, and half the difference in yield. With instability 20 or more it may also take up one of the neighbour's reagents.

**Produce of an unstable plant** can come out as a mutation: instability 30 and up, at a third of its value in percent.

**The plant analyzer** shows a plant's or seed's numbers, its trait genes, its reagents and which mutations it can reach, and a tray's water, nutriment, weeds, pests, toxicity and health.

## 6. Trait genes and grafting

A trait gene does one thing and is inherited by every seed. Those marked † can't be obtained yet: no crop starts with one, and none is gained or grafted.

| Gene | Effect |
|---|---|
| Perennial growth | Bears again after a harvest |
| Slippery skin | Produce on the floor slips whoever steps on it |
| Bioluminescence | Plant and produce give off light, farther with potency; yellow, green and shadow versions |
| Densified chemicals | Produce holds twice as much; yield can't pass 5 |
| Liquid contents | Thrown, produce bursts on whoever or whatever it hits, spilling what it holds |
| Hypodermic prickles | Thrown at someone, produce injects them |
| Prosophobic inclination † | Never turns into a mutation |
| Symbiotic resilience † | Its numbers never drift |
| Conserved genetics | Neighbours don't change its instability |
| Toxin resistance | Toxicity doesn't hurt it |
| Carnivory † | Eats pests and heals from them |
| Weed adaptation † | Weeds don't hurt it, and it doesn't need feeding |
| Fungal vitality | Does without water and light |
| Invasive spreading | Now and then seeds an empty tray beside it |
| Soil lover | In a hydroponics tray, seven tenths of the yield and less potent; in dirt, all of it |

Weed adaptation and fungal vitality are plant types: a plant has one at most, and gene shears can't cut them. Carnivory and soil lover can't be cut either.

**Gene shears** cut one chosen gene out of a growing plant. It needs more than 15 health and costs 15.

**Grafting.** Secateurs take one graft from each plant that is ready to harvest, for 5 health. Applied to another growing plant, the graft passes on its crop's own graft gene (perennial growth for most) and two thirds of the way to its donor's lifespan, endurance, production, weed numbers and yield, wherever the donor's are better. The graft is used up. A graft of a crop whose gene the plant already has still passes on the numbers. Planted in an empty tray or mound instead, a graft grows into a copy of the plant it was cut from, from the start.

## 7. Machines

- **Seed vendor (MegaSeed)**: every crop in §4 except the mutations, with the tools and fertilisers, so one vendor does the work of /tg/'s MegaSeed and NutriMax. Cheap for anyone in Service. Reishi and glowshroom are on its contraband shelf.
- **Seed extractor**: turns one produce into 1–4 packets of its seeds and keeps them, up to 1,000. Its panel lists them in piles of the very same genes, with their potency, yield and instability; a press puts one packet in a free hand. A packet used on it goes back in. Its monitor plays a loop of its work.
- **Biogenerator**: takes up to 20 produce, grinds their nutriment into biomass by itself, and makes the three fertilisers and two killers into a vessel, which stands under its needle. Its two screens play loops of its work.
- **Plant bag**: holds 40 pieces of produce, packets and grafts, and nothing else. A click gathers what lies on a tile. Used on a ripe plant it takes the harvest; used on the extractor or the biogenerator it empties what they take into them.
- **Bottles** of fertiliser and killer have a label and a cap in their own colour.

## 8. The Botanist

Service department, 3 jobs, /tg/'s total. Starts with the hydroponics jumpsuit, a service headset, a PDA, and a plant analyzer and a plant bag in the backpack, and has Service access. /tg/'s apron and leather gloves have no art yet. The room has trays, the three machines, a water source and the tools, so the first harvest needs nobody else.

## 9. Where this departs from SS13

| Departure | Why |
|---|---|
| Darkness means an unpowered tray, not a dark room | The server doesn't measure light; the tray's lamp stands in for it, and losing power still matters |
| Eating produce feeds its reagents bite by bite and its nutrition is fixed per crop (`hunger.md` §3) | Hunger here runs on bites, not on nutriment |
| Red beet is the only beet mutation, and bluespace fruit, rainbow weed and electrical genes don't exist | No art, or nothing in SS3D for the gene to act on |
| Gene shears offer each gene as its own action | No dialog needed |
| The biogenerator grinds by itself | One press less |
| The seed extractor always stores its seeds; /tg/ drops them on the floor unless you right-click | Loose packets are hard to pick up in 3D, and the panel is where you compare them |
| Planting, harvesting, weeding, grafting and shearing take 1–2 seconds; in /tg/ only digging out takes time (owner, 2026-12-29) | At this camera an instant change reads as a glitch, and a moment's work shows others what you are doing |
| Only a living plant uses up fertiliser; in /tg/ an empty tray does too | The first dose is there for a newcomer's first plant, however late they come to it |
| Weeds don't come up in a tray until something has been planted in it; in /tg/ any wet, fed tray grows them | Otherwise every unused tray would be full of weeds, then a wild mushroom, before a newcomer got to it |
| Trays start with 20 nutriment, not 10 (owner, 2026-12-29) | A first plant starved before a newcomer knew to feed it |
| A graft can be planted in any empty tray; in /tg/ only in vermaculite, a special soil | We have no vermaculite, and a cutting that nothing takes looks broken (owner, 2026-12-29) |
| A plant bag holds 40, not 100 | The storage panel shows every slot |
| Pest killer is rust red, not the purple of weed killer | Two bottles and two waters that look alike get mixed up |
| Weeds can be seen from the first one; /tg/ shows only the light at 5 | A crop is often done before the light would come on |

## 10. Out of scope for this pass

- Bees, replica pods, killer tomatoes and walking mushrooms
- Cooking, grinding and brewing produce
- Automatic irrigation and the portable seed extractor
- The DNA manipulator, which /tg/ has retired too
- Trays that are saved while something grows in them

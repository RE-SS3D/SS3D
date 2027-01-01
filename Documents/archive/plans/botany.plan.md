---
name: A Botanist can grow, breed and sell crops
overview: "BOT1–BOT5 with /tg/ genetics, trait genes and grafting: trays, 15 crops and their mutations, produce, machines, the Botanist job and a hydroponics room on Firststation."
todos:
  - id: growth-genetics
    content: "Growth and genetics as plain server logic, with EditMode tests"
    status: completed
  - id: art
    content: "Import plants, tray, machines and tools; prefabs through the editor"
    status: completed
  - id: tray
    content: "Tray interactions, examine text, lights and replication"
    status: completed
  - id: produce
    content: "Produce, seeds, grafts and their reagents"
    status: completed
  - id: machines
    content: "Seed vendor, seed extractor, biogenerator and plant analyzer with their panels"
    status: completed
  - id: job
    content: "Botanist role, loadout and access"
    status: completed
  - id: map
    content: "Hydroponics on Firststation"
    status: completed
  - id: docs
    content: "System map, catalog rows BOT1–BOT5, icons and indexes"
    status: completed
isProject: false
---

# Botany

Implements [botany](../../design/botany.md), catalog rows **BOT1–BOT5** ([expected-content-station](../../milestones/expected-content-station.md)). Approved by the owner on 2026-12-28, to be built unattended on `feature/botany`.

## Decision log

Choices made while the owner was away. Each follows /tg/ unless it says why not.

| # | Decision | Why |
|---|---|---|
| 1 | White beet is the vendor crop and red beet its mutation | The plan had it the other way round; this is /tg/'s order |
| 2 | "Dark" is a powered tray without power | Nothing on the server measures light |
| 3 | A dirt mound is never dark | It has no lamp to lose; soil is /tg/'s fallback |
| 4 | Traits left out: electrical activity, capacitive cells, bluespace, smoke, brewing and juicing changes, laughter, eyes, sticky, chemical heating and cooling, fire resistance, preserved, semiaquatic, one-bite | Nothing in SS3D for them to act on yet |
| 5 | Space drugs in ambrosia are LSD, and multiver in reishi is antitoxin | The reagents SS3D has for the same job |
| 6 | The biogenerator grinds by itself and makes only the three fertilisers and two killers | One press less; its /tg/ food and leather products have nothing to do here yet |
| 7 | Gene shears offer one action a gene; compost and shears are in the menu only | A plain click should never destroy produce or a gene |
| 8 | Mimana holds morphine; tearjuice in onions is skipped | SS3D has no mute toxin and no crying |
| 9 | Reishi and plump helmet are what weeds turn into | The wild mushrooms there is art for |
| 10 | The tray model's hood and hoses are left off | They hid the plant |
| 11 | Trays and machines can't be built from boards | No circuit boards for them; mappers place them |
| 12 | Harvest and packets land at the actor's feet | /tg/ drops them at the user too |
| 13 | A graft uses the potato sprout's mesh; secateurs and gene shears are recoloured wirecutters | No models in SS3D-Art |
| 14 | One vendor, MegaSeed, also sells the tools and fertilisers | No model for a NutriMax |
| 15 | Cannabis is sold openly; reishi and glowshroom are contraband | As /tg/'s MegaSeed stocks them |
| 16 | The Botanist wears black sneakers, with no apron or gloves | No art for either |
| 17 | Both panels wear the drinks dispenser's look | Service's trade colour in the UI bible |
| 18 | Hydroponics on Firststation is the mapper's own room: its eight empty frames became seven trays and the vendor | The room was drawn for it |

## Implementation notes

- Shipped on `feature/botany` 2026-12-29. Growing trays aren't saved in map files, as agreed.
- `BotanyScenarios` plays the loop from seed to fertiliser; a second player planting, scanning and harvesting was checked once with a throwaway multiplayer script, which isn't kept.

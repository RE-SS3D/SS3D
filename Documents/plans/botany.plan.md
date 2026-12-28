---
name: A Botanist can grow, breed and sell crops
overview: "BOT1–BOT5 with /tg/ genetics, trait genes and grafting: trays, 15 crops and their mutations, produce, machines, the Botanist job and a hydroponics room on Firststation."
todos:
  - id: growth-genetics
    content: "Growth and genetics as plain server logic, with EditMode tests"
    status: in_progress
  - id: art
    content: "Import plants, tray, machines and tools; prefabs through the editor"
    status: pending
  - id: tray
    content: "Tray interactions, examine text, lights and replication"
    status: pending
  - id: produce
    content: "Produce, seeds, grafts and their reagents"
    status: pending
  - id: machines
    content: "Seed vendor, seed extractor, biogenerator and plant analyzer with their panels"
    status: pending
  - id: job
    content: "Botanist role, loadout and access"
    status: pending
  - id: map
    content: "Hydroponics on Firststation"
    status: pending
  - id: docs
    content: "System map, catalog rows BOT1–BOT5, icons and indexes"
    status: pending
isProject: false
---

# Botany

Implements [botany](../design/botany.md), catalog rows **BOT1–BOT5** ([expected-content-station](../milestones/expected-content-station.md)). Approved by the owner on 2026-12-28, to be built unattended on `feature/botany`.

## Decision log

Choices made while the owner was away. Each follows /tg/ unless it says why not.

| # | Decision | Why |
|---|---|---|
| 1 | White beet is the vendor crop and red beet its mutation | The plan had it the other way round; this is /tg/'s order |
| 2 | "Dark" is a powered tray without power | Nothing on the server measures light |
| 3 | A dirt mound is never dark | It has no lamp to lose; soil is /tg/'s fallback |
| 4 | Traits left out: electrical activity, capacitive cells, bluespace, smoke, brewing and juicing changes, laughter, eyes, sticky, chemical heating and cooling, fire resistance, preserved, semiaquatic, one-bite | Nothing in SS3D for them to act on yet |
| 5 | Space drugs in ambrosia are LSD, and multiver in reishi is antitoxin | The reagents SS3D has for the same job |

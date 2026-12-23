# Crafting — design document

> Status: active

Crafting is how a player makes one thing out of others: by hand, item on item, or in a machine that turns stored sheets into finished parts. Building the station itself is `construction.md`. This doc also covers the weapon and armor making that `combat.md` §8 and `armor.md` §8 leave to crafting. It uses the same item-on-item action as building, the device-screen pattern from `hacking-interface.md` §2, and Area's power (`area.md` §5).

## 1. Design philosophy

Same thread as everything else in this project: no abstract menu floating independent of the world, no hidden roll standing in for a real mechanism. Crafting splits into two genuinely different jobs wearing one name — the same shape of split armor drew between combat mitigation and environmental sealing:

- **Freeform / hand construction** answers "can these two physical things become a third thing right now." It's manual, immediate, and small in scope — bolting a frame together, wiring a board. It reuses an interaction grammar that already exists rather than inventing one.
- **Fabrication** answers "can this machine turn stored material into a finished, precise object." It's industrial, gated, and produces the more complex/powerful items — weapons, armor plates, circuitry — the things freeform assembly by hand shouldn't plausibly produce.

Forcing both into one interaction model would either make simple assembly needlessly heavy (a full fabricator UI just to bolt two things together) or make fabrication feel like idle drag-and-drop when it should feel like running a real machine. Splitting them, and letting each reuse an existing pattern instead of inventing a new one, keeps both honest.

**Recipe discovery follows the same split, for the same reason.** Freeform recipes are known from the start — simple, physically intuitive combinations don't need a research gate, and gating them would only be friction plus a return of the "wiki-only knowledge" problem this project has already flagged and avoided once (comms doc §2, on typed radio prefixes). Fabricator designs all start unlocked. Pacing them behind research is a later pass (§4).

## 2. Freeform / hand construction

**Interaction:** use the item in your hand on another item. It is the action building already uses (`construction.md` §3), so there is no new pattern to learn.

**Discoverability without a menu:** pointing at something with an item in hand shows whether the two go together, and examining a half-built thing names its next step (`construction.md` §3, §11). That covers most of it. Long chains (a machine frame needing four or five steps) are harder to plan ahead, so the PDA later gains a **construction guide**, a plain reference list of known recipes and their steps (`pda.md`). This is a reference the player opens on demand, not a crafting menu that performs the action — the action still happens by combining real items in the world.

**Multi-step assembly:** each step is one use of an item with a short, visible completion timer — the same timed-interaction pattern SS13 already uses for wrenching, welding, and similar actions, not a new mechanic. A step is interruptible (moving away, taking damage cancels it), which is what keeps it physical rather than an instant, risk-free menu click.

**Partial state renders on the object.** An unfinished frame looks visibly different from a completed one — missing panels, exposed wiring, whatever the model supports — the same "let the world carry the information" rule the doll replacement and armor wear already follow. There's no separate "crafting progress" readout; the object *is* the readout.

**Tool gating:** some steps require a specific tool in hand (screwdriver to secure, welder to seal). This reuses the existing tool-interaction convention rather than introducing a crafting-specific tool-check system.

## 2a. Hand assembly and material conversions

Hand crafting as it plays. **Use the item in your hand on another item**, or right-click a held material stack to open its nested **Build** radial for stack conversions (menu-only, so plain Use never spends stock by accident). The item being worked on can lie on the floor or sit in your other hand. Each step is timed and interruptible, and nothing is used up until it finishes (`construction.md` §3). Floor crafting drops the output physically at the target; in-hand crafting merges into compatible stacks or fills a free hand before spilling to the floor.

| On | Use | Time | Gives | /tg/ precedent |
|---|---|---|---|---|
| Steel rod | 15 cable | 2 s | Wired rod | `/datum/crafting_recipe/wireprod` (`code/datums/components/crafting/melee_weapon.dm`) |
| Wired rod | Glass shard | at once | Makeshift spear | `/obj/item/wireprod` (`code/game/objects/items/weaponry/melee/spear.dm`) |
| Steel sheet (in hand, menu-only) | 1 steel sheet | 0.5 s | 2 steel rods | `sheet_types.dm` (`iron`, 1 → 2 rods) |
| Steel sheet (in hand, menu-only) | 1 steel sheet | 0.5 s | 4 floor tiles | `sheet_types.dm` (`iron`, 1 → 4 floor tiles) |
| Steel rods (stack ≥ 2) | Welder | 1 s | 1 steel sheet | `rods.dm` (`welder_act`, 2 rods → 1 sheet; exact 1:2 conservation) |
| Wood plank (in hand, menu-only) | 1 wood plank | 0.5 s | 4 wooden floor tiles | `sheet_types.dm` (`wood`, 1 → 4 wood tiles) |
| Glass sheet / Steel rod | 1 steel rod / 1 glass sheet | 1 s | 1 reinforced glass sheet | `glass.dm` (1 glass + 1 rod → 1 rglass, works either way) |
| Wood log | Hatchet | 2 s | 2 wood planks | `/tg/` `grown/log.dm` (chopping log into planks) |
| Empty bucket (menu-only, nothing in hand) | Proximity sensor and robot arm, in a hand, carried or within 2 m | 4 s | Cleanbot | `/tg/` `construction.dm` (two steps there; one here, all three used up, `bots.md` §4) |

/tg/ ties the rod with cable restraints, which cost 15 cable. SS3D has no restraints item, so the cable goes straight on. The spear is swung one-handed. Machine frames and freestanding furniture follow the same assembly graph (`construction.md` §9a–§9b).

The Cleanbot is the one build that holds nothing: right-click the empty bucket and choose **Build Cleanbot** while its other parts are in a hand, carried or within 2 m. The menu verb is the only way in, so a plain click on the bucket never starts it, and a part out of reach hides the verb ([bots.md](bots.md) §4).

**Exclusions:** stacking paper isn't a recipe, because sheets of paper stack by themselves and keep their writing (`paper.md` §5). Reinforced steel (/tg/'s plasteel) needs plasma sheets and smelting, which SS3D doesn't have.

## 3. Fabricators / machines

**The device:** a station-placed machine (protolathe-equivalent). Its screen becomes the interface exactly the way the field diagnostic unit's does — a diegetic HUD element rendered in-world on the machine itself, not a full-screen takeover (`hacking-interface.md` §2).

**Power:** drawn from the machine's Area's APC, the same derivation every other powered device already uses (`area.md` §5) — no separate wiring or authoring per fabricator.

**Material:** sheets are put into the machine by hand, and it holds what it is given. A shared store that feeds several machines is a later pass (§9).

**Selecting and running a job:** browse the list of designs, pick one, confirm. The machine visibly runs — a real build-time, not an instant pop — and ejects the finished item into an output tray on completion. Nothing here is a hidden roll: a job either has the material and power to start, or it doesn't; once running, it either finishes or gets interrupted by a real cause (power cut, material depletion mid-print), and either outcome is visible on the machine itself — a stalled printer with a part-formed item sitting in the tray, not a silent failure or a percentage that quietly ticked against you.

## 4. Recipe discovery / research

- **Freeform** — known from the start, per §1 and §2.
- **Fabricator** — the first lathe has every design unlocked. Later, research paces them as in SS13: points from scanning or destroying tech, spent in a tech web to unlock new designs. That system needs its own design first.

**Why the split holds up:** gating simple assembly behind research would just be friction — nobody needs to unlock bolting two metal sheets together. A fabricator that prints everything for good would flatten the tech tiers that pace an SS13 round, so its open list is only a starting point. The complexity split already made for scope carries the discovery split along with it at no extra cost — freeform is simple enough to be legible on sight, fabricator output is powerful enough to be worth pacing.

## 5. Materials

Real, countable physical stock — sheets, bars, ore, cable coils — not abstract crafting points, consistent with the "physical, not abstract" language already used for armor's absorption values and health's organ model. Hand crafting uses up the items themselves. Fabricators use the sheets loaded into them.

## 6. HUD touchpoints

No new permanent chrome — same discipline as every other doc in this project.

- **Freeform** uses the ordinary pointing and use action — no separate crafting-mode UI.
- **Fabricator** reuses the diegetic device-screen pattern (`hacking-interface.md` §2).
- **PDA** later gains the construction guide (§2), not a new permanent panel.
- **Action/build timers** render as a small progress indicator anchored to the object or machine itself, not a HUD-wide element — consistent with everything else in this project living in the world rather than in a fixed panel.

## 7. Worked examples

**Freeform — building a machine frame (`construction.md` §9a):**

| Step | What happens | Crafting state |
|---|---|---|
| 1 | Player holds 5 steel sheets, points at clear floor and picks the machine frame | Short visible timer runs; a loose frame stands on the tile |
| 2 | Player examines the frame | It names the next step: 5 cable |
| 3 | Player is interrupted while wiring by a passing hit | The step cancels; the frame stays as it was and no cable is used |
| 4 | Player wires it, puts in a circuit board and then the parts the board asks for | Each stage shows on the frame |
| 5 | Player finishes with a screwdriver | The frame becomes the board's machine |

**Fabricator — printing an armor plate:**

| Step | What happens | Crafting state |
|---|---|---|
| 1 | Player walks up to a lathe and puts steel sheets in | Its screen shows the sheets it holds and its designs |
| 2 | Player selects a plate design | The machine checks the sheets loaded in it and its Area's power before starting |
| 3 | Material and power are both sufficient | Job starts; machine visibly runs for its build time |
| 4 | Someone cuts power to the Area mid-print | Job stalls visibly — a part-formed plate sits in the tray, no progress lost silently, but nothing completes until power's restored |
| 5 | Power returns | Job resumes and completes; finished plate ejects to the output tray |

## 8. Integration notes

| Crafting element | Touches existing / needed system |
|---|---|
| Hand crafting action | Use item on item, timed and interruptible (`construction.md` §3) |
| Seeing what fits | Outline and examine (`construction.md` §11); the later construction guide (`pda.md`) |
| Fabricator interface | Diegetic device-screen pattern (`hacking-interface.md` §2) |
| Fabricator power | Area → APC derivation (`area.md` §5) |
| Fabricator material | Sheets put in by hand (§3) |
| Weapon/armor items produced | `combat.md`, `armor.md` — resolves both docs' deferred crafting items |
| Cleanbot | `bots.md` §4 |

## 9. Out of scope for this pass

- The full recipe list, material costs and build-time balancing (a balancing pass, not a design decision)
- A shared material store that feeds several machines
- Research and the tech web that would pace fabricator designs (§4)
- Repair mechanics using crafted parts — already flagged as a natural follow-up in `armor.md` §5, not designed here either
- Found-blueprint items as an alternate unlock path alongside research — a small, real future addition, but not needed for this pass


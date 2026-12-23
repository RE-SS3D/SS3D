# Surgery — design document

> Status: draft

Defines the procedure behind `health.md` §6's surgical treatment: that doc says what surgery *accomplishes*, and this one says how it is done. It doesn't introduce a new interaction system. It assembles one from pieces this project already has: the seven-zone targeting system (`main-hud.md` §6), using a held tool on a zone, the interruptible timed step (`crafting.md` §2), and health's own bleeding and blood-volume model.

Two uses are in scope: stopping **internal bleeding**, which a bandage can't reach, and **revival surgery** after brain death (accepted by the owner, 2026-12-01). Organ transplants, prosthetics and limb reattachment are not (§11).

## 1. Design philosophy

Classic SS13 surgery is a long, fairly granular tool-chain (incise → clamp → retract → saw → operate → set → close) partly there to give a skill-check system something to grind against. This project doesn't have hidden skill rolls anywhere else, so there's nothing for that granularity to serve — it would just be busywork. At the same time, trimming it to a single click would throw away the real thing that makes surgery tense: an open body is a genuine liability, not a menu you step through risk-free.

The resolution is the same one main HUD's zone system already used: trim to what carries real decisions, keep the physical stakes. Four stages, not seven:

**Incise → Clamp → Repair → Close**

Clamp is the one stage that's skippable by choice, not by accident — and skipping it has a real, visible, already-modeled consequence rather than a new failure roll (§5). Everything else about *why* a step succeeds or fails traces to physical state — right tool, right zone condition, patient not thrashing — the same "physical, not RNG" rule every other doc in this project follows.

## 2. Access — incise and clamp

**Incise:** scalpel on the target zone, used like any held tool: click the zone, with the aimed zone shown before you commit. Opens the zone surgically. An open incision is, physically, an open wound — it bleeds exactly like any other open wound in `health.md` §5, no new mechanic needed, and it renders on the model the same way (visible open site, same "body is the doll" rule as everything else, `main-hud.md` §5).

**Clamp:** hemostat on the open zone. Stops the surgical bleeding. **Not mandatory to progress** — Close can be attempted straight after Incise — but it's the one deliberate risk in the sequence (§5).

**Zone mapping for organs:** the seven-zone system doesn't subdivide the torso into an abdomen, so every organ in the torso is reached through the chest zone, and the brain through the head zone. Same reasoning main HUD §6 already used to justify seven zones instead of SS13's eleven — this doesn't need finer subdivision any more than combat did.

## 3. Repair

**Direct repair:** hemostat or cautery on the open zone. It reduces the zone's wound severity directly (per the tiers in `health.md` §5) or stops an internal bleed that a bandage can't reach. This is the surgical-grade version of what field treatment already does, for damage past what field treatment alone resolves.

**Revival surgery** brings back a body whose brain has died, once the defibrillator's window has closed (`death-cloning-respawn.md` §5). It works on the brain, through the head zone, with the same open-and-close shell around it. It is one short step followed by the defibrillator (owner, 2026-12-23):

1. **Repair the brain.** With the head zone open, a hemostat on the brain restores a little brain function: enough that the brain is no longer dead, not enough to make the patient well.
2. **Close**, as in §4.
3. **Shock the heart.** The defibrillator now works as it does inside its window (`death-cloning-respawn.md` §3).

The repair wakes nobody by itself. Whatever killed the patient still has to be treated, or the heart stops again. It needs the brain in the body: a headless body can't be revived this way.

## 4. Close

Cautery or suture on the open zone seals the site. Two real tools with a real trade-off, the same kind of material-logic choice armor's absorption types already established: **cautery** is faster but leaves minor burn damage on the zone; **suture** is slower with no side effect. Neither is strictly better — it's a speed-versus-cleanliness call the player makes in the moment, not a hidden stat difference.

## 5. What skipping Clamp actually costs

Closing an unclamped site converts whatever bleeding was still open into internal bleeding once sealed — invisible externally, still draining blood volume through the exact same systemic pool `health.md` §2 already tracks. It has to be reopened to find and fix. This is a deliberate, informed trade a surgeon can make under time pressure (skip clamping, close faster, accept the risk), not a hidden rule someone would need a wiki to learn — the open, still-bleeding wound is visibly bleeding on the model right up until the moment they choose to close over it anyway. The tell is in the world, same as everywhere else in this project.

## 6. Patient state

**No hard table requirement**, consistent with this project's general refusal to gate physical actions by location (combat and defib both work anywhere the zone is reachable). A table does one real thing: it holds the patient physically immobile, which removes the need for a separate restraint. Field surgery without a table is possible but requires the patient to already be unconscious or physically restrained — reusing handcuffs (`main-hud.md` §7) as the restraint path, not inventing a new one.

**A conscious, unrestrained patient can interrupt a step** by moving, the same interruption pattern already established for freeform crafting (`crafting.md` §2) and melee windup — a step in progress cancels, the zone stays in whatever partial state it was in, nothing lost but the interrupted step.

**How a patient becomes unconscious or sedated** (chemistry, natural unconsciousness from critical state, a stun) is not designed here — this doc only defines what patient-state gates during a procedure, the same way it treats the material silo or R&D tech tree elsewhere in this project as existing systems it hooks into rather than redesigns.

## 7. Tools

Scalpel, hemostat, cautery, suture — four dedicated tools, no kit or bespoke crafting-adjacent system. Gating reuses the existing tool-in-hand convention already established for freeform crafting steps and the diagnostic device's wired jack (`hacking-interface.md` §2), not a surgery-specific tool-check. **No access/ID gate on the tools themselves** — consistent with every other tool in this project (a screwdriver or welder isn't ID-gated either); physical possession of the tool is the gate, same as it is everywhere else.

## 8. HUD touchpoints

No new permanent chrome.

- Each step is an ordinary use of the held tool on a zone, named before you commit ("Incise"), as welding and prying are.
- Procedure state renders on the patient's model — an open incision, a clamped one — same "let the world carry the information" rule wounds and armor wear already follow. No separate surgery panel.
- Step timers render as a small progress indicator anchored to the patient, same convention as crafting's build/action timers (`crafting.md` §6).

## 9. Integration notes

| Surgery element | Touches existing / needed system |
|---|---|
| Incise, Clamp, Repair, Close | Held tool on a zone, seven-zone system (`main-hud.md` §6) |
| Revival surgery | Brain function (`health.md` §4), then the defibrillator (`death-cloning-respawn.md` §3, §5) |
| Open-site bleeding | Existing bleeding/blood-volume model (`health.md` §2, §5) |
| Unclamped-close → internal bleeding | Same systemic blood volume pool, no new mechanic |
| Interrupted steps | Freeform crafting's interruptible-timed-step pattern (`crafting.md` §2) |
| Patient restraint (no table) | Handcuffs (`main-hud.md` §7) |
| Anesthesia/sedation | Assumed to exist (chemistry or equivalent), not redesigned here |

## 10. Worked examples

**A — Internal bleeding, treated:**

| Step | What happens | Surgical state |
|---|---|---|
| 1 | A patient loses blood with no wound to see | Surgeon incises the chest zone with a scalpel |
| 2 | Open site bleeds like any open wound | Surgeon clamps with a hemostat |
| 3 | Repair | The internal bleed is stopped |
| 4 | Close, cautery chosen for speed | Site seals; minor burn damage left as the trade-off |

**B — In the field, no table:**

| Step | What happens | Surgical state |
|---|---|---|
| 1 | The same patient, conscious, far from medbay | Patient handcuffed so they hold still |
| 2 | Surgeon incises, clamps and repairs | Site is open but no longer bleeding |
| 3 | A stray hit interrupts the close step | Step cancels; site stays open and unsealed, nothing else lost |
| 4 | Surgeon resumes, closes with suture | No burn side effect, slower than cautery would've been |

**C — Skipped clamp, paid for later:**

| Step | What happens | Surgical state |
|---|---|---|
| 1 | Surgeon incises, then closes immediately under time pressure — no clamp | Bleeding was visibly still active at the moment of closing |
| 2 | Externally, everything looks fine | Internal bleeding drains blood volume with no visible wound |
| 3 | Patient's condition worsens without explanation | Site has to be reopened to find and fix the unclamped bleeder |

**D — Too late for the defibrillator:**

| Step | What happens | Surgical state |
|---|---|---|
| 1 | A body is brought in long after the heart stopped; the defibrillator shows no response | Brain function is at zero |
| 2 | Surgeon incises the head zone, clamps, and repairs the brain | A little brain function is back; the heart is still stopped |
| 3 | Close, and treat the wounds that killed the patient | Site is sealed |
| 4 | The ghost accepts the prompt and the defibrillator is used | The heart restarts; the patient is alive and still needs care |

## 11. Out of scope

- Organ transplants, cybernetics, prosthetics and limb reattachment (`health.md` §9)
- The anesthesia/sedation/chemistry system itself (assumed to exist, not designed here)
- Exact numeric values — step timers, cautery burn amount, complication severity (a balancing pass, not a design decision)
- Improvised surgical tools (a kitchen knife standing in for a scalpel) — plausible future hook in the same spirit as armor's improvised protection, not detailed here
- Multi-person surgical roles (an assistant holding retraction, etc.) — single-operator procedure assumed
- Disease/infection risk from surgery — resolves as an ordinary contact-exposure vector (`virology.md` §3), not a bespoke surgical mechanic
- Surgical skill/training affecting speed or quality — not assumed to exist, same caveat combat and stamina already apply to accuracy/exertion modifiers


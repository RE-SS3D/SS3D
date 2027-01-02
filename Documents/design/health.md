# Health — design document

> Status: active

Defines the body's damage, critical, death and treatment model, and where it shows up in the HUD. It builds on the seven body zones that zone targeting already uses (`main-hud.md` §6, `combat.md`) and on a set of organs that regulate the bloodstream.

## 1. Design philosophy

Same thread as every other doc in this project: failure should trace to something physical, not an abstract number. The combat doc drew the line at "a percentage roll going against you"; health draws a version of the same line at death. A character shouldn't die because a generic health bar hit zero — they should die because a specific, real thing (their brain) stopped functioning, for a specific, traceable reason (blood loss, suffocation, poisoning, trauma). Organs are what make that possible here in a way it wasn't in SS13's flatter model.

Two tiers fall out of this:

- **Physical damage is local.** A wound happens *to* a limb.
- **Systemic damage is regulated, not local.** Toxin and oxygen aren't properties of an arm — they're properties of a bloodstream, and organs are the mechanism that governs them.

The same rule covers staying on your feet. Nobody takes half a rifle magazine and keeps standing until they bleed out: the body is overwhelmed by the injuries themselves. That is **shock** (§4), and it is no more a hit-point bar than blood volume is. It is built from specific wounds on specific limbs, it falls when those wounds are treated, and it never kills by itself. It only hands off to the one death trigger. What is broken counts too: a body whose legs are both ruined falls over, whatever its shock (§5).

Same diegetic-first principle as vitals (§5 of the main HUD doc): wounds render on the actual character model, screen-space feedback communicates systemic state, panels are on-demand backup, not the primary way a player learns they're hurt.

## 2. Damage model — two tiers

### Physical (per-limb)

Brute and burn, tracked per zone across the seven body zones. Crossing thresholds within a limb produces escalating local effects: bruising → an open wound → a fracture or severe burn → the limb disabled. Severing is not simply the next threshold — see §5. Function degrades along the way, not just at the end — a damaged leg limps and slows before it stops working, a damaged arm loses grip/aim precision before it goes fully unusable. This is a refinement of, not a departure from, the "body itself is the doll" rule already established: these effects are exactly what should be rendering on the model.

### Systemic (whole-body, organ-regulated)

- **Toxin** — poison concentration in the bloodstream. Liver and kidneys clear it over time; damage to either slows clearance, and losing both means it doesn't clear on its own at all.
- **Oxy** — blood oxygen deficit. Lungs handle intake, heart handles delivery. Damage to either raises oxy debt even in a perfectly breathable atmosphere — this is what makes it possible to be suffocating while standing in clean air.
- **Blood volume** — drained by open wounds. Low blood volume degrades oxygen delivery independent of lung/heart health (there's simply less of it to carry oxygen) and degrades organ function generally through poor perfusion. It shows in fixed bands, never by chance: below 85 % your vision starts to narrow, and below 80 % you feel light-headed; below 60 % you feel faint and cold, can't sprint, move at most 85 % of your speed, and look pale to others. Critically low blood (40 %) is Critical (§4). Bleeding and transfusion move fixed amounts of blood, so a smaller body (§5, severing) drains and fills faster.

### Environment

The environment damages the body directly, without a weapon:

- **Heat and cold** — burn on every exposed zone while you stand in it, reduced by the environmental protection of what you wear (`armor.md` §1, §3).
- **Low pressure** — oxy debt (nothing to breathe) plus damage to the lungs themselves. Pressure wears the lungs down only so far: someone pulled out of a breach still recovers in clean air, if more slowly. Only weapons take the lungs lower.
- **Choked** (owner, 2026-12-29; `main-hud.md` §7) — someone choking you stops your breathing, whatever the air is and whether or not you are on a tank, as on /tg/. Oxy debt builds at twice the rate of having no air, so a healthy body passes out after about half a minute, and dies like any other suffocation if the choke goes on. Let go in time, they get their breath back as usual, and CPR and oxygen help.
- **Thin air** — below about 12 kPa of oxygen, breathing builds oxy debt; between that and normal air, you still recover, just more slowly.
- **Toxic gas** — through the lungs into the bloodstream, where it becomes toxin as it metabolises, the same path as a poison you drink (`chemistry.md` §8). Toxin keeps building for a while after you leave the gas, and an antitoxin treats both the same way. Any plasma in the air poisons: as in /tg/, toxin doesn't recover while plasma is in the blood, so even a thin leak turns critical in time (about 9 minutes at 5 % plasma, 1 minute at 50 %).
- **Radiation** — from a running or delaminating supermatter (`electricity.md` §2). Radiation that reaches someone leaves them **irradiated** for a while, as /tg/'s irradiated status does (`code/datums/status_effects/debuffs/radiation.dm`). While irradiated, toxin builds in the blood faster than the liver clears it, and every half-minute or so a burn blisters a random zone. It is its own condition, not a share of the toxin pool, so it wears off over minutes, sooner with antitoxin (§6), whatever else is in the blood. Being irradiated shows the radiation alert (`main-hud.md` §9), and a health scanner reports it. A full radiation suit keeps it out (`armor.md` §3). /tg/'s mutations and hair loss are not part of it. Unlike /tg/, which ignores a pulse on someone already irradiated, each further pulse adds a quarter dose up to a full one, so standing in the radiation keeps the load up instead of letting a first light dose run out. Walls and windows between the source and a person weaken it by /tg/'s insulation values: wall 0.7, reinforced wall 0.6, window 0.9, reinforced window 0.8, airlock and firelock 0.7, girder 0.9, open door 1.0.

A sealed suit blocks the pressure effects on the lungs; internals supply breath and keep toxic gas out (`armor.md` §3).

### What connects the two tiers

- **Bleeding.** An open wound (deep laceration, severe burn) creates a bleeding rate that drains blood volume over time. This is the one mechanism that turns local damage into a systemic problem — a bad arm wound left untreated eventually becomes a blood volume problem, not just an arm problem.
- **Head trauma → brain function.** Severe physical damage to the head zone specifically can push brain function down directly, a second, more direct cross-tier link distinct from bleeding.

## 3. Organs — integration, not redesign

Each organ's function state drives one part of the systemic model:

- **Heart** — circulation. Failing heart function means oxygen doesn't reach tissue even with healthy lungs and full blood volume. Zero function is cardiac arrest — see §4.
- **Lungs** — intake. Failing lung function raises oxy debt accumulation even in breathable air; destroyed lungs can't process air regardless of atmosphere. One working lung holds a resting body steady. A chest hit damages the lung on its side more.
- **Weakest link.** Breathing and circulation don't add up: whichever is worse — lungs and air, or heart and blood — sets how fast oxy debt builds or clears. That's why someone shot a few times in the chest, with a hurt heart and a hurt lung, still recovers once bandaged (§4).
- **Liver + kidneys** — toxin clearance rate, as above.
- **Recovery.** A hurt heart, lung or liver mends by itself, 3 % of its full function a minute, /tg/'s rate (`organs/_organ.dm`, `STANDARD_ORGAN_HEALING`): half an hour for one shot to ruin. It takes a living body that isn't Critical, and an organ that still works at all. One that has stopped stays stopped until it is treated, and the brain never mends without mannitol (`chemistry.md` §8). It is too slow to matter in a fight, and spares someone hurt early from a whole round out of breath (owner, 2026-12-26).
- **Brain** — consciousness, and the sole death trigger. Reduced function degrades vision/control before it's fatal (a natural extension of the existing screen-space feedback pattern — blurred vision, sluggish response); zero function is death.
- Any additional organs (eyes, stomach, etc.) plug into their own existing effects (vision, the existing hunger alert) the same way — this doc doesn't need to invent those if they're already handled elsewhere.

## 4. Shock, going down, critical and death

A badly hurt body goes down in two stages: **Downed**, still conscious, then **Critical**, unconscious and dying. Shock is what usually drives the first stage; the systemic thresholds below drive the second.

### Shock

Shock is the body being overwhelmed by trauma: pain, and the circulation faltering under it. It is a whole-body value, built from local wounds.

- **Every hit adds shock**, weighted by where it lands. Torso, groin and head count heavily; arms and legs count less. Burns hurt more than brute of the same amount. Aim matters: center mass drops people, leg shots slow them.
- **Wounds getting worse add a spike.** When a zone crosses into a worse wound tier (§5), shock jumps on top of the damage itself. The first serious wound on a limb hurts more than further damage to an already wrecked one. Players can see these moments, because they are the same moments a wound opens and blood sprays.
- **Armor doesn't make you immune.** Only damage that gets through armor counts in full, but a small part of what armor absorbs still becomes shock: the blunt force of a round stopped by a plate (`armor.md` §2). An operative in a hardsuit who soaks a whole magazine still staggers and eventually goes down, so a focused crew response feels like it's working before the suit breaks.
- **It builds over a few seconds.** A hit adds incoming pain that becomes shock over roughly 2–4 seconds, not instantly. Someone can take a burst, return fire, and then crumple. That leaves time for one last desperate act, such as throwing the disk or keying the radio, and the shooter can't be sure of a takedown the moment the shots land.
- **It drains over time, down to a floor.** Once the hits stop, shock falls, but every untreated open wound keeps a minimum under it, and low blood volume raises that minimum further. A bandage lets you get back up; a transfusion stops the shakes. Every treatment in §6 now counts toward staying on your feet, not just toward staying alive.
- **It wears you out.** Rising shock lowers the stamina ceiling (`stamina.md` §2): a hurt body tires faster and can't sprint as long, so a badly shot target can't simply run away.

Shock never kills on its own. Its last threshold hands off to Critical, below, and Critical's countdown to the heart.

### Downed

When shock crosses its first threshold, or both legs are disabled (§5), the body goes **Downed**: it falls to the floor, still conscious. It drops limp and ends on its belly, ready to crawl, whichever way it fell (owner, 2026-12-08).

- **What you can still do:** crawl slowly, and turn slowly too, at most 200° a second (owner, 2026-12-08), talk, use the radio, and keep what you are holding. You can use a one-handed item, such as a pistol with a very wide reticle or a bandage on yourself. You cannot fire a two-handed weapon, and you cannot hit anything, with your fists, a weapon or a stun baton, or shove anyone (owner, 2026-12-25): that keeps being down different from standing. Others can drag you.
- **What it is for:** the downed crew member crawling into cover, calling for a medic, or taking a last shot, and the attacker's choice to finish them, drag them off, or leave them for later.
- **It is not knockdown.** A knockdown (`combat.md` §5) is a fixed couple of seconds on the floor; Downed lasts as long as the shock does.
- **There is no finishing move.** You finish a downed body by doing what put it down: more damage builds more shock, toward Critical.
- **Down is not out.** A Downed or Critical antagonist is still alive. A win condition that needs them dead or restrained (`antagonist-content.md` §6) still needs exactly that, so a downed operative can still be rescued by their squad.

**Dragging.** Anyone can be dragged, whether standing, downed, unconscious or dead (`main-hud.md` §7). Dragging takes an empty hand, which stays busy until you let go, and you walk while you do it; you can't sprint. Someone on their feet breaks free by walking away. Someone still getting up is dragged along, and breaks free once they stand. A downed or cuffed person can't. A drag can tighten into a hold and a choke, which take resisting to get out of (`main-hud.md` §7).

**Getting back up.** A Downed body stands up on its own once shock falls below a **stand threshold**, set lower than the one that put it down, so a body near the line doesn't flicker up and down. Another player can **help it up** sooner, once shock is no higher than the Downed threshold. The helped-up body is unsteady for a few seconds. A body downed because both legs are disabled can't stand, on its own or with help, until at least one leg is splinted (§6).

**A helping hand** (owner, 2026-12-26). A plain click in help with an empty hand on another person always does something for them, as /tg/'s does. What the body needs comes first: CPR (§6), then helping up. Otherwise:

- **Lying down: a shake.** It takes 6 seconds off a knockdown (`combat.md` §5), /tg/'s number, so a friend gets you up from most of them at once. It wakes a sleeper only once the drink or the sedative has worn below the point that put them out (`chemistry.md` §8); a full dose keeps them under. It does nothing for someone Downed by shock, dying or dead, and someone playing dead stays down.
- **The head of someone standing: a pat.** You step up to them and pat the top of their head three times. A click just off the edge of the head still means the head.
- **Anywhere else: a hug.** You step in to them, put both arms round them and step back, wherever within reach they stand. A table between you stops the step. If they walk, the step follows them, and two people who hug each other meet half way.

Nobody can be touched while they are getting up, and someone who is Downed can shake a body beside them but not hug or pat.

Whoever is touched shows it, without being moved or stopped in what they do: patted, their head nods under each pat; hugged, they lean in, put their head past the other's and hold them back with whichever hands are free, unless they face away; shaken, the body on the floor rocks.

Everyone in sight reads who did it to whom (`action-messages.md` §2), and the shake reads the same whether the body is stunned, asleep, dead or only playing dead. The hand then waits 0.8 seconds, /tg/'s click delay, the same wait as after a punch or a shove. Left out from /tg/: the mood a hug gives, warming each other up, bloody hands staining clothes and the tail pull, as SS3D has none of those yet. Clicking yourself to check for injuries is examining yourself here (`examine.md` §2).

### Critical

**Critical** triggers when shock crosses its second, higher threshold, when any systemic value crosses its own threshold (blood volume critically low, oxy debt too high, toxin concentration too high), or when brain function drops below a consciousness threshold. Not one aggregate number: several independent, real thresholds, any one of which is dangerous on its own. Recoverable with treatment (§6) — but **critical is a countdown, not a resting state**. Left untreated, a critical patient's heart weakens until it stops, which starts the cardiac-arrest window below. Someone in critical will die if nobody helps them; that is what makes a medic's arrival matter. Shock is one more traceable route into this same countdown, like blood loss: someone who takes a full magazine passes through Downed into Critical quickly. Someone shot a few times stays Downed, and recovers if nobody finishes them off.

### Death

**Death** has exactly one canonical trigger: brain function reaching zero. Cardiac arrest doesn't equal death — it's the fast track toward it, since a stopped heart cuts off the brain's oxygen and its function starts dropping quickly. That's what gives a defibrillator something real to interrupt: a genuine physical window between the heart stopping and brain death finalizing, not a hidden countdown. Blood loss, suffocation, and poisoning all become real paths that lead to the same single, physical endpoint, rather than each needing its own separate "you're dead" rule.

**Decapitation is death.** A head separated from its body has no circulation, so the brain stops — the same single trigger, reached instantly. The brain itself can be recovered from the head afterwards, which is what later revival paths (`death-cloning-respawn.md`) work from. A talking severed head is not part of this design.

**Gibbing bursts the body.** A strong enough blast does it (`explosives-destruction.md` §5; owner, 2026-12-29). A gibbed body dies by the same trigger, brain death, then comes apart. Its limbs and organs fly out as real items, whatever it wore or carried falls loose, the blood left in it gushes onto the floor (a body that bled out leaves little), the guts spill out, and the body is gone. Its blood stands for a moment where the body did, in its shape, then falls and runs out into the pools. Chunks of meat and brain fly out with it and stick to the walls and floor they hit (the owner's call, 2026-12-11: a gib needs more volume). A part already cut off stays where it lies. The brain comes out whole, so revival still has something to work from. This is /tg/station's gib, which spills the organs, scatters the limbs and leaves gibs and blood behind. The blood pours out as three pools of different sizes, which then spread over the floor tile by tile, the way air moves in atmos: through open doors, not walls, and into space where the floor ends. Wind drives them: near a breach the blood streams across the floor and out of the hole, while a pool the wind hardly reaches stays (the owner's call, 2026-12-10; a departure, as /tg/'s blood is an anchored decal that wind leaves where it is). Every player sees the same pools, a late joiner included. One departure: /tg/ leaves blood as a decal on each floor tile, and here it is a liquid that spreads (the owner's call, 2026-12-09). Another: the splats, spatter, chunks and falling blood are only a look, made on each screen. They aren't blood anyone can sample, and a player who joins later doesn't see them. The guts are the two intestines, real items anyone can pick up, hanging as ropes that each screen swings by itself. A mop, cleaner spray or cleaner foam takes the pools, splats and chunks (`cleaning.md` §3), and the limbs and organs are picked up by hand or into a trash bag, as in /tg/. The round's end clears what is left. An admin can gib any body (`admin-tools.md` §5), and the debug double-barrel sometimes does (`combat.md` §3).

**A corpse comes apart under enough damage** (owner, 2026-12-29). A dead body bursts once it has taken **400** blunt damage in all, blasts included, and burns to ash at **1500** heat damage. What it took while alive counts, treated wounds don't. Both figures are SS14's (`Resources/Prototypes/Entities/Mobs/base.yml`, `BaseMobDestructible`). Bullets and blades don't count toward the burst: a blade takes a body apart limb by limb instead. The living never burst or turn to ash this way, however badly hurt, so a fight can't suddenly end in a gib; for them it takes a blast. So that fire can do it, a dead body goes on burning in a fire or hot air, and only that: cold, vacuum and bad air do nothing more to it. A body left in the hottest fire is ash in about a minute and a half. What it wore and carried falls loose, as in SS14. Ash leaves no brain, so burning a body is a real way to make a death permanent (`death-cloning-respawn.md` §6), and pulling a corpse out of a fire is worth doing.

**Dusted.** Touching the supermatter crystal (`electricity.md` §2) kills at once and leaves only bones and ash. /tg/ leaves one or the other (`code/modules/mob/living/carbon/human/death.dm`, `spawn_dust`); ours leaves both (owner, 2027-01-01). The person turns to ash where they stand, from the head down, clothes and everything carried with them, and the ash drifts away. Their skeleton is left in the pose they were in, without any limb they had lost, and a second later it drops onto a pile of ash. The skeleton is a body with no meat on it: it is dragged, shoved, thrown and put in a locker like a corpse, and there is nobody to revive, search, butcher or play. /tg/'s remains are a decoration that stays where it is; ours can be moved (owner, 2027-01-01). Someone dusted inside a locker, a disposal pipe or a stasis bed with its cover shut leaves only the ash, as there is no room in there for a skeleton to stand. On a stasis bed the ash lies on the cover, and on the mattress once that opens. Fire goes further and leaves ash, never bones. It isn't a gib: nothing falls loose and no organs are left to recover. Something the station can't lose, such as the nuclear authentication disk, turns up somewhere else on the station instead. An admin can dust any body (`admin-tools.md` §5).

A creature or a bot isn't part of this health model, but it is killed, gibbed and dusted the same way: a creature bursts into its blood, a machine into its parts (`npcs.md` §6, `bots.md`).

On death the player becomes a ghost (`observer.md`).

## 5. Wounds & bleeding

Wound severity is a function of accumulated brute/burn on a given zone, rendered on the model per the existing vitals-cluster rule (visible cuts, burns, blood, a limp). Roughly:

| Tier | What it looks like | Mechanical effect |
|---|---|---|
| Bruised | Discoloration, no open wound | Adds shock (§4), no bleeding |
| Wound | Visible laceration or burn | Bleeding starts, some function loss |
| Severe | Deep wound / bad burn | Faster bleeding, significant function loss |
| Disabled | Limb unusable | No further local input from that limb |
| Severed | Limb gone | Heavy bleeding until treated, function gone; reattachment is out of scope (§9) |

**Burnt skin soots.** A zone's skin blackens with its burn damage and clears as the burn heals (`atmospherics.md` §9). It is cosmetic; the burn itself is what hurts.

**Brute shows on the body and on what it wears.** A zone's skin bruises from the Bruised tier, spreading and darkening as damage builds, and opens into red cuts from the Wound tier. Slashes are long cuts across the limb, punctures are round holes, and a blunt hit bruises more than it cuts. Cloth worn over the zone shows the same damage: it scuffs, then tears, with blood soaked round each tear. On skin the marks follow the zone's damage and heal with it. **On cloth the blood stays** (contributor request, 2026-12-24; before, a garment showed its wearer's wounds only while worn): a bleeding wound soaks what is worn over it, more the longer it bleeds, and the blood is still there when the wound has healed, when the garment comes off and when someone else puts it on, until it is washed (`cleaning.md` §3). As in /tg/ (`code/modules/forensics/forensics_helpers.dm` `add_blood_DNA_to_items`), it gets on the outermost layer: a coat spares the jumpsuit under it, and shoes, belts and bags take none. A bandaged wound stains nothing, so washed or fresh clothes stay clean over it, an intact sealed suit keeps the blood in, and nothing soaks in stasis (§6). A dead body's open wounds stain what is over them once but no longer pour. Only the scuffs still follow the wearer's damage. This departs from /tg/, which draws its damage overlays under the uniform and only the bleeding over it: in 3D a jumpsuit covers most of the body, so a shot leg would look unhurt (the owner's call, 2026-12-15).

**Severing needs both damage and an edge.** A limb can only be cut off once it's already Disabled, and only by a sharp weapon (a blade, an axe). Blunt trauma breaks a limb but never removes it. The one exception is the debug double-barrel ([combat](combat.md) §3), which severs whatever it hits, for testing wounds. Severing the head is decapitation (§4). A severed limb takes its share of the body's blood with it — about 5 % for an arm, 16 % for a leg — so the body is smaller from then on: the blood ratio doesn't jump, but every later wound drains a bigger share of what's left (§2).

**Brute has a subtype** (`combat.md` §2). Slashing wounds bleed half again as fast as piercing ones, blunt ones half as fast; blunt trauma breaks a limb sooner. The tiers above are the same for all three.

**What a broken limb does to staying upright.** Crossing into a worse tier also spikes shock (§4). Beyond that:

- **One leg disabled:** a heavy limp.
- **Both legs disabled:** the body falls and is Downed (§4), whatever its shock, until at least one leg is splinted.
- **A wounded leg while sprinting:** a hit on a leg that is already at Wound or worse trips a sprinting body, a knockdown (`combat.md` §5), unless it was only a thrown item's (`combat.md` §3). Fleeing on a shot leg is a gamble.
- **An arm badly wounded:** a brute hit that takes an arm to Severe or worse makes that hand drop what it holds; a weapon held in both hands falls when either arm is hit that hard. Burn doesn't, and a Downed body keeps what it holds (§4). Picking it back up is allowed.
- **An arm disabled:** it can't hold anything new.
- **A severe head wound:** a large shock spike and blurred vision. It doesn't knock you out by itself: brain damage from head trauma (§2) covers that.

Bleeding rate scales with wound severity and stacks across multiple wounds. This is the acute, actionable version of the systemic story — see §7 for how it surfaces separately from the passive systemic bars.

## 5a. Senses

A body can lose its sight or its hearing for a while without being hurt. Both come back by themselves, and what stops them is worn before they happen, as in /tg/ (`code/modules/mob/living/carbon/carbon_defense.dm`, `flash_act` and `soundbang_act`).

- **Flashed.** The whole screen goes white, the HUD and every open panel with it, as in Counter-Strike (owner, 2026-12-30), and holds. In the last two seconds the white thins to a blur and the blur clears. Only the Escape menu shows over it, so there is always a way to the settings and out. While most of the sight is gone the body walks unsteadily, which is what everyone else can see of it. It is one slow fade, never a flicker. A setting, **Dark flashes**, sends the view dark instead of white, as /tg/'s `darkened_flash` preference does.
- **Deafened.** The world goes quiet and the ears ring (`audio.md` §4). Someone deafened makes out no speech and no radio (`comms.md` §3, §6). Their hearing returns over the last four seconds, words halfway through.

A second flash or bang never adds up with the first: the longer and the stronger of the two counts. Neither is damage, so there is nothing to treat, no alert and no scanner line, and shaking someone doesn't help. Dying ends both, and so does an admin's full heal.

**Protection is worn, not carried,** and only the best piece counts:

| Worn | Eyes | Ears |
|---|---|---|
| Sunglasses, the security HUD | 1 | |
| A welding mask, any hardsuit's helmet | 2 | |
| A headset of Security, the Head of Security, the Captain, CentCom or the Syndicate | | 1 |

Any eye protection stops a flash outright; how much of a bang ear protection takes depends on how loud it is (`combat.md` §5). These are /tg/'s values. Its bowman headsets are the ones that guard the ears, and SS3D's security headsets stand in for them.

What flashes and deafens so far is the flashbang (`combat.md` §5). Later: the handheld flash, welding without a mask, earmuffs, and lasting damage to eyes and ears, which /tg/ keeps in the organs.

## 6. Treatment

Organized by tier, and by how immediate the fix is — field treatment anyone can do, surgical treatment that needs medbay-grade tools.

### Field treatment — physical
- Bandages/gauze — stop or slow bleeding, gradual brute healing over time
- Burn dressing — gradual burn healing
- Brute patch — heals 25 brute on the targeted body part at once and is used up, on yourself or someone else (owner, 2026-12-14; at once rather than gradual until chemistry applies it over time)
- Splints — stabilize a fracture, restore partial limb function before full healing; a splinted leg lets a body downed by two broken legs stand again (§4). The brute patch also splints a broken limb, and offers it only there
- Helping up — pull a Downed body back to its feet sooner than it would stand on its own (§4)

### Field treatment — systemic
- Oxygen mask/tank — directly reduces oxy debt, independent of lung health (a real bypass, not a fix)
- CPR — manual assist for oxy damage; can stabilize a critical patient without addressing the underlying cause
- Antitoxin — chemically reduces toxin damage directly, doesn't require liver/kidney function to work
- Blood transfusion / IV — restores blood volume directly, which also lowers the floor under shock (§4)
- Painkillers — slow the buildup of shock for a while. The cost is that they also dull the pain you feel, so new wounds go less noticed: you can bleed out feeling fine. Too much is an overdose. This trade-off is the point: a painkiller is a choice, not a pure buff.
- Medicine in the blood — a chemist's pills and injections heal wounds, burns, oxygen debt, blood loss and the brain over a minute or two, across the whole body (`chemistry.md` §8)
- Epinephrine — keeps a critical patient from getting worse while it lasts: the heart and brain stop failing. It cures nothing and doesn't restart a heart. /tg/'s `epinephrine` (`code/modules/reagents/chemistry/reagents/medicine_reagents.dm`)
- Sedation — enough morphine puts a patient to sleep; it wears off by itself and harms no organ (`chemistry.md` §8). Others see someone passed out, as with drink
- Stimulants (adrenaline) — for a short time, shock can't put you Downed. When the stimulant wears off, the shock held back arrives as a crash. It's the "fight through it" button, and a natural part of an operative's kit as a medipen.

### Surgical treatment (medbay-grade)
- Internal repair for severe wounds and internal bleeding

Organ transplants, cybernetics, prosthetics and limb reattachment are out of scope (§9). The surgical procedure itself is `surgery.md`'s job.

### Stasis bed
The medbay's way to stop a patient getting worse while help is fetched (/tg/'s `/obj/machinery/stasis`, built into the lidded sleeper):

- **The cover** — glass, hinged at the hood. It moves only when someone opens or shuts it; it never shuts by itself.
- **Getting on** — with the cover open, lie down on it yourself, or put someone you drag on it (a couple of seconds, as into a disposal unit). Then shut the cover: someone beside the bed, or the patient, who can reach up and pull it down.
- **Stasis** — runs while someone lies on the bed, the cover is shut and the area has power. The patient's health stops: no bleeding or blood loss, no oxygen debt, no critical countdown, nothing in the blood acts. It also stops healing and shock draining. It revives nobody and treats nothing.
- **The patient's hands** — under the shut cover they have no use of them (/tg/'s hands-blocked stasis): no panel, no item. Pushing the cover open is the one thing left. On the open bed their hands are free.
- **Treating them** — open the cover. Stasis stops and their health runs again, so bandages, injections and the defibrillator work as anywhere else. Nobody reaches through a shut cover to treat, search, strip or drag the patient.
- **Getting off** — always with the cover open. A patient under a shut cover opens it first, then picks **Get up** from the bed's menu; holding the run key does the same two steps, one per hold. Their plain click works the cover, never gets them up. Anyone can take a patient off an open bed, or drag them off it. The unconscious and the dead stay until then; someone Downed is awake and can do it. With no room beside the bed, the patient stays on it.
- **Reading them** — the bed shows its patient's vitals on the health analyzer's screen, live, to whoever stands beside it. The screen faces out from the hood, so the patient can't see their own.

A bed that loses power keeps its patient but their health runs on. A destroyed bed lets them out.

Where it differs from /tg/, and why:
- **A cover instead of an off switch.** /tg/ buckles the patient to an open bed and switches stasis with an alt-click. The model here is a lidded pod, so the cover is the switch, seen from across the room.
- **Two steps out** — opening, then getting up, so stepping off a closed pod is never one stray click.
- **A readout on the bed.** /tg/ reads a patient with a health analyzer. The bed shows the same screen, so whoever is waiting with them needs no tool.

### Revival
- **Defibrillator** — restarts a stopped heart within the physical window described in §4, before brain death finalizes. This is the concrete mechanical payoff of the critical/death model above.
- **After brain death** — revival surgery (`surgery.md`) and cyborg conversion (`ai-cyborgs.md` §7). Both are covered in `death-cloning-respawn.md` §5.

## 7. HUD touchpoints

Not a redesign of the main HUD doc's vitals column (§5) — a note on what it reads:

- The health icon's band is /tg/'s share of max health, with this body's damage summed as /tg/ sums its own: 100, less the brute and burn on every part still attached, less the oxygen and toxin loss, each of those two counting 100 at its critical line (§4). A lost limb's damage leaves the sum with it, as a dismembered part's does in /tg/. Crit and dead are the body's own states, not a number at zero, so the icon never says CRIT. before the body is critical.
- The body icon colours each part by its own brute and burn, so the worst-affected limb shows where it is rather than in an average.
- **Self-examine** (`examine.md` §7) describes your condition in plain sentences ("your left arm is badly bruised", "you feel light-headed", "you feel faint and cold", "you're short of breath" once you're down to about one lung's worth). A per-limb and organ readout is a later pass.
- **Alerts** (`main-hud.md` §9) surface what's acute and actionable: **Bleeding** for active blood loss, **Shock** for rising shock and **Cardiac arrest** for a stopped heart, each with a warning and a critical severity.
- **Feeling shock rise.** Screen-space feedback steps up with shock: the edges darken and desaturate, sound muffles, and the view sways once collapse is near. While incoming pain is still building (§4) and would take you down, a heartbeat thump and a pulsing screen warn you: you are on the clock, and this is the moment for a last action.

What everyone else can read, without asking in chat:

| State | What onlookers see and hear | Examine says |
|---|---|---|
| High shock, still standing | A stumbling gait and a hunched posture | "is pale and shaking" |
| Downed | On the floor but moving, crawling; occasional groans | "is down, conscious and in pain" |
| Critical | Limp and still; ragged, shallow breathing up close | "is unconscious and breathing shallowly" |
| Dead | Ragdoll, silent | "is not breathing" |

Sound is the main cue at range: groaning means Downed, gasping means Critical, silence means dead.

## 8. Worked example

| Step | What happens | Health state |
|---|---|---|
| 1 | Melee hit lands on chest | Brute damage applied to chest zone (existing combat resolution) |
| 2 | Damage crosses the wound threshold | Chest wound opens, visible on the model, bleeding starts |
| 3 | Player doesn't treat it immediately | Blood volume drains steadily; "Bleeding" alert chip lights up |
| 4 | Blood volume keeps dropping | Oxy debt starts rising even though lungs and heart are both fine — there's simply less blood to carry oxygen |
| 5 | Another player applies a bandage | Bleeding stops; blood volume itself is still low until a transfusion |
| 6 | Left untreated long enough instead | Oxy debt crosses the critical threshold; player enters critical state |
| 7 | No one intervenes | Critical counts down until the heart fails; brain function starts dropping fast — the defib window opens and the Cardiac arrest alert fires |
| 8 | A defibrillator is used in time | Heart restarts before brain function reaches zero — recovery, not death |

A gunfight, where shock does the work:

| Step | What happens | Health state |
|---|---|---|
| 1 | An unarmored crew member takes a rifle burst to the torso | Chest wounds open with blood spray; incoming pain starts building |
| 2 | They return fire for a second or two | The heartbeat warning pulses; shock climbs past the Downed threshold |
| 3 | They crumple | Downed: on the floor, conscious, groaning; they key the radio and call for a medic |
| 4 | The operative moves on rather than finishing them | Shock stops rising but stays high, held up by the open wounds and the blood already lost |
| 5 | The Doctor arrives and bandages the wounds | The floor under shock drops; shock drains |
| 6 | The Doctor helps them up | Back on their feet, unsteady for a few seconds, with less stamina than before |
| 7 | Had the operative fired again at step 4 instead | Shock crosses the second threshold: Critical, and the countdown to the heart begins |

## 9. Out of scope

- Disease/infection — designed in `virology.md`, which builds directly on this doc's organ/systemic-pool model
- The surgical procedure itself (`surgery.md`)
- Organ transplants, cybernetics, prosthetics and limb reattachment
- Being gibbed by a meat spike
- A per-limb and organ readout on self-examine (§7: sentences only)
- Genetic/DNA damage and radiation mutations
- Nutrition and hunger — `hunger.md`
- Lasting damage to eyes and ears, and treating it (§5a: a flash and a bang wear off)
- Drug interactions beyond the painkiller, epinephrine, sedation and stimulant in §6
- Medical machines that heal a patient over time, starting with the **cryo pod**: a chilled tank that heals whoever lies in it. A later medical machine, and not `cryogenics.md`'s cryostorage, which only pauses a character leaving the round


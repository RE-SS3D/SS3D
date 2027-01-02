# Smoking — design document

> Status: active

Cigars, cigarettes, the lighter and the pack: what they do, how they burn away, and the smoke they make. Smoking gives a quiet moment something to do with your hands, and gives two people a reason to stand together. The owner asked for two things on 2026-12-25: a cigar gets smaller as it is smoked, and its smoke is fun, looks good and reacts to what touches it.

## 1. Design philosophy

**It is a prop first.** Smoking has no meter. What a player gets out of it is the look: the ember, the ash creeping down, a ring drifting across the bar. A cigarette now and then costs nothing; what it does to the body (§2a) shows only in a fight, or on someone who smokes one after another.

**You see how much is left.** There is no number. The smoke in your hand is as long as what remains of it.

**The smoke is a toy.** Anyone can walk through it, wave at it or be stood in it, and it behaves as smoke would. It never blocks sight and hides nobody, so it changes no fight.

**Precedent.** The items, burn times, heat, lip puffs, the smoke blown in a face and the butt are /tg/station's (`code/game/objects/items/cigarettes.dm`, `lighter.dm`, `storage/fancy.dm`). Departures are in §7.

## 2. Burning down

| | Left alone | Between the lips | Pulled on without a pause | Leaves |
|---|---|---|---|---|
| Cigarette | 6 minutes | under 2 minutes | about 10 seconds | A cigarette butt |
| Cigar | 11 minutes | under 4 minutes | about 22 seconds | A cigar butt |

- **It burns from the moment it is lit**, in a hand, between the lips or on the floor, and faster while someone pulls on it. Time left alone and time pulled add up.
- **It gets shorter as it burns**, the ember and ash moving down it, for everyone to see. At the end only the butt is left, on the floor. Its picture in a hand or a slot follows it, lit and shorter, and a burning lighter's shows it open with its flame (owner, 2026-12-26).
- **The ember is dull red, and flares while it is pulled on.**
- **It needs air.** Without oxygen it can't be lit, and a burning one goes out. What is left of it can be lit again. What counts is the air where its holder stands, also with the hand up against a wall.
- **It is hot.** A burning one lights plasma in the air of its tile, wherever it is held or lies, as in /tg/ (`heat = 1000`). It does not set off spilled fuel, which an open flame does (§4), and it does not heat tanks.

**Between the lips.** A smoke is worn in the mask slot, as in /tg/, so it can't share a face with a mask. It hangs from the mouth, both hands are free, and it is pulled on by itself every 10 seconds, which burns it three times as fast as lying about. The dead don't pull: between their lips it burns as if left alone. In a disposal pipe (`disposal.md` §8), carried or flushed by itself, it burns on, but its smoke, its heat and the smoker's breaths don't reach the rooms passed, and its butt comes out at the end.

### 2a. What it does to the body

Everything here comes from what is pulled into the lungs. A smoke that burns away in the hand does nothing to anyone (owner, 2026-12-26: all of /tg/'s effects but mood and the smoker quirk).

- **Nicotine.** A cigarette holds 15 mL and a cigar 25, /tg/'s amounts. Half of what burns while someone pulls goes into their blood (`chemistry.md` §9), and the rest is lost to the air. A whole cigarette gives about 7 mL, felt for two or three minutes.
- **It gets you up sooner.** With nicotine in the blood a knockdown (`combat.md` §5) passes half again as fast, and shaking stops. /tg/'s passes three and a half times as fast, but its stuns are far longer than the 2–3 seconds here, and a baton must still be worth swinging at a smoker.
- **Too much is poison**, as any overdose (`chemistry.md` §8): over 15 mL in the blood, which takes three cigarettes in a row without a pause.
- **It is addictive** (`chemistry.md` §8c): about a cigarette and a half is enough.
- **It wears the lungs.** A whole cigarette costs a tenth of what the lungs can do and a cigar a fifth, by how much of it was pulled on. They mend by themselves (`health.md` §3), so a cigarette every few minutes leaves no mark. Like thin air (`health.md` §2), smoke never takes them below three quarters: a chain smoker tires sooner, and doesn't choke.

### 2b. What is in it

- **Dipping.** An unlit smoke used on an open vessel, or on a puddle on the floor (owner, 2026-12-26), soaks up what is in it, as in /tg/ (`cigarettes.dm`, `dip`): up to 15 mL beside its tobacco. It is smoked along with the nicotine, in the same shares, so a cigarette can carry a medicine, a poison or a drink's worth of vodka. Nothing about the smoke gives it away. A health scanner does, once it is in the blood.
- **Soaked in something that burns, it goes off in the smoker's face** when it is lit, and is gone. It takes at least 5 mL of it.
- **Syndicate cigarettes** come in a pack from the operative's uplink (`antagonist-content.md` §4), /tg/'s price and mix: 10 mL of nicotine and 15 mL of omnizine (`chemistry.md` §8), which heals. Left alone they burn in a third of the time, and between the lips in under two thirds of it, about a minute. Nothing that is pulled on is lost to the air, so one pulled on to its end is about enough to hook you, and two in a row are an overdose. Their red and black pack is the only thing that tells them apart.

## 3. What you can do with it

| Verb | How | What happens |
|---|---|---|
| **Light** | With a burning light in hand, click a smoke: in your other hand, between your lips, in a pocket or bag, or lying about. Using the light itself lights the one in your other hand or mouth. An unlit smoke in hand, clicked on the light in the other, does the same | The two hands meet, or the flame comes up to the lips, and it is lit |
| **Light for someone** | With a burning light in hand, click the smoke in their mouth or hand, or click them anywhere for the one between their lips | You hold the light out to it, and it is lit |
| **Smoke** | Use the lit smoke in your hand, or the one in your mask slot | One puff. Hold the use key to keep pulling: the longer the pull, the bigger the breath out |
| **Put in mouth / Take out** | Use an unlit smoke in your hand, or with an empty hand pick it from the menu of one lying about, in a pocket or in a bag. Take it out from the mask slot | It moves to the lips, or from them into the hand |
| **Dip** | Click an open vessel or a puddle with an unlit smoke in hand | It soaks up what it can hold (§2b) |
| **Put out** | From the right-click menu | You drop it and tread on it: only the butt is left |

- **A light is anything small that burns**: the lighter, a lit welding tool, or another lit smoke.
- **The selected hand uses one on the other**, the light on the smoke or the smoke on the light. A smoke used on itself goes to the lips, even with a light burning in the other hand, and an empty hand never lights: it picks up or takes out what it clicks (owner, 2026-12-26).
- **On the floor, a click still picks a smoke up**; the menu also offers to put it in the mouth.
- **Lungs are full after 4.5 seconds** of pulling. The breath comes out then, whether or not the key is still held.
- **A big breath is seen and read by those nearby**, and starts with rings: one for a good pull, two for a long one, three for full lungs.
- **Blown into a face**, a big breath has a 20% chance of making that person cough (/tg/ `smoke_in_face`). Both must be awake and up, within arm's reach and face to face, with no wall, window or shut door between. Full lungs may make the smoker cough instead.
- **Putting it out can't be undone**, so neither the use key nor a click does it.

## 4. The lighter

**Use it to flip it open and light it, use it again to shut it.** With an unlit smoke in a hand or between the lips, using a burning lighter lights that first. It gives a little light, and shuts by itself when it is put away or there is no oxygen. Put away, it can only be shut, not lit.

**Its flame is an open flame**: it sets off plasma and spilled fuel around the person holding it. It never runs dry.

## 5. The pack

**A pack holds six cigarettes.** Using the pack in one hand flips it open and pulls a cigarette into the other, which must be empty. An empty hand can also take one from the menu of any pack it can get at: lying about, in the other hand, in a pocket or a bag. A click on a pack on the floor still picks the pack up. Examining it up close says how many are left, and the open pack shows them.

**An empty pack has a coupon on its back,** as in /tg/. Using the empty pack tears it off into the other hand; what it is for is in `cargo.md` §2. That leaves a discarded cigarette packet, good for nothing. /tg/'s one coupon that curses whoever tears it off isn't here.

## 6. The smoke

- **Off the tip**, one unbroken stream climbs thin and straight, then curls, spreads and frays into wisps. While someone pulls, less of it rises.
- **Out of the lips**, a breath billows forward, slows, spreads and thins into shreds. Coughs come out in three jerks.
- **Rings** hold their shape as they drift and open, until something breaks them.
- **It meets the world.** Moving air in the room carries it, and a leak draws it along. Someone walking through it drags it after them and breaks its rings; a thrown item cuts through it. Blown at a wall, it spreads along it.
- **It is lit by the room**: pale under a lamp, dim in a dark corridor.
- **What you see leave a smoke is a look only.** It sets off nothing, and each player sees their own version of the same breath. What it leaves in the air is real (§6a).

### 6a. The smoky room

Every smoke leaves some of itself in the air of the room, as a gas (owner, 2026-12-26). /tg/'s smokes only show wisps; a room there never fills.

- **It takes company.** One smoker in a room with a working scrubber leaves next to nothing. Three or four in a small closed bar turn it hazy within a few minutes, and a cigar counts for two cigarettes.
- **It behaves as air does:** it drifts through open doors, stays behind shut ones and leaves through a breach. Everyone sees the same haze, and someone who walks in later finds it there.
- **Scrubbers clear it slowly,** with the carbon dioxide they always take. Once people stop, a small room halves its smoke every minute and a half or so. Without a working scrubber it stays, so a smoky bar is also a sign that nobody looks after the air.
- **It hides nobody.** It hangs in slow, uneven banks, lit by the room, and at its thickest the floor and the people still show through.
- **Thick smoke makes people cough** (owner, 2026-12-26), where everyone near sees and hears it: every 40 seconds or so once a few people have smoked the room full, every 10 at its worst. Someone hooked on nicotine is used to it and coughs half as often. An air tank on internals keeps it out; a mask alone doesn't, as with any gas (`armor.md` §3).
- **It does no harm.** The smoke in the air gives no nicotine and wears nobody's lungs, so a bar full of smokers doesn't hook or hurt the bartender.

## 7. Where this departs from SS13

| Departure | Why |
|---|---|
| A pull burns the smoke faster and is the player's to take. In /tg/ a worn one burns at one rate and the use key puts it out | Smoking is something you do, and its length answers you (owner, 2026-12-25) |
| It can be smoked from the hand. /tg/ smokes only a worn one | The hand going up to the lips is most of the look |
| One in the hand can be pulled on through a mask or a sealed helmet. A /tg/ smoke is worn on the face, where neither leaves room for it | Eating and drinking work through both as well: what covers the mouth matters only to breathing (`armor.md` §3) |
| Lit by hand gestures with a light in the other hand, instead of clicking one item with the other | Both hands show what is going on; it takes the same two items |
| Rings | Fun |
| The smoke fills the room, and makes everyone in it cough. In /tg/ it is a picture above the smoker, and only a breath in the face does | A room full of smokers should look like one (owner, 2026-12-26) |
| Those hooked cough half as often in a smoky room. A /tg/ smoker never coughs from a breath of smoke | A room thick with it gets to them too |
| No mood from a smoke, and no smoker quirk | SS3D has neither system, and the owner wants both left out (2026-12-26) |
| Lungs lose a tenth to a whole cigarette, never below three quarters. /tg/ takes about a third, and has no floor | A cigarette here can be smoked in seconds, and nothing treats lungs yet but time |
| Syndicate smoke in the face makes someone cough, as any does. In /tg/ it also blurs and blinds | Smoke doesn't touch the eyes here; only a flash blinds (`health.md` §5a) |
| The lighter never burns your fingers. A cheap /tg/ lighter can | This one is a Zippo, which doesn't in /tg/ either |

## 8. Integration notes

| Smoking element | Touches existing / needed system |
|---|---|
| Heat and oxygen | `atmospherics.md` (what ignites, what needs air) |
| The smoky room | `atmospherics.md` §3 (the gas), §4 (scrubbers) |
| Mask slot | `inventory-storage.md` |
| Hold to repeat | The drinking verb (`chemistry.md` §8a) |
| Lines to those nearby | `action-messages.md` |
| Nicotine, omnizine, overdose, addiction, inhaling | `chemistry.md` §8, §8c, §9 |
| Lung wear and recovery | `health.md` §2, §3 |
| Knockdowns | `combat.md` §5 |
| What is left, whether it is lit | `examine.md` |

## 9. Out of scope for this pass

- Mood and the smoker quirk (owner, 2026-12-26)
- Rolled smokes, and /tg/'s other brands: each is only another mix (§2b)
- Matches, pipes, vapes, ashtrays and cigar cases
- Fuel in the lighter, and hitting someone with a lit one
- Nicotine or lung wear from other people's smoke, and smoke alarms
- Vending machines and crates that sell them

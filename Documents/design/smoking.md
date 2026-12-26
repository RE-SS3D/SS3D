# Smoking — design document

> Status: active

Cigars, cigarettes, the lighter and the pack: what they do, how they burn away, and the smoke they make. Smoking gives a quiet moment something to do with your hands, and gives two people a reason to stand together. The owner asked for two things on 2026-12-25: a cigar gets smaller as it is smoked, and its smoke is fun, looks good and reacts to what touches it.

## 1. Design philosophy

**It is a prop to play with, not a system to manage.** Smoking has no meter and no upkeep. What a player gets out of it is the look: the ember, the ash creeping down, a ring drifting across the bar.

**You see how much is left.** There is no number. The smoke in your hand is as long as what remains of it.

**The smoke is a toy.** Anyone can walk through it, wave at it or be stood in it, and it behaves as smoke would. It never blocks sight and hides nobody, so it changes no fight.

**Precedent.** The items, burn times, heat, lip puffs, the smoke blown in a face and the butt are /tg/station's (`code/game/objects/items/cigarettes.dm`, `lighter.dm`, `storage/fancy.dm`). Departures are in §7.

## 2. Burning down

| | Left alone | Pulled on without a pause | Leaves |
|---|---|---|---|
| Cigarette | 6 minutes | about 10 seconds | A cigarette butt |
| Cigar | 11 minutes | about 22 seconds | A cigar butt |

- **It burns from the moment it is lit**, in a hand, between the lips or on the floor, and faster while someone pulls on it. Time left alone and time pulled add up.
- **It gets shorter as it burns**, the ember and ash moving down it, for everyone to see. At the end only the butt is left, on the floor.
- **The ember is dull red, and flares while it is pulled on.**
- **It needs air.** Without oxygen it can't be lit, and a burning one goes out. What is left of it can be lit again.
- **It is hot.** A burning one lights plasma in the air of its tile, wherever it is held or lies, as in /tg/ (`heat = 1000`). It does not set off spilled fuel, which an open flame does (§4), and it does not heat tanks.

**Between the lips.** A smoke is worn in the mask slot, as in /tg/, so it can't share a face with a mask. It hangs from the mouth, both hands are free, and it is pulled on by itself every 10 seconds.

## 3. What you can do with it

| Verb | How | What happens |
|---|---|---|
| **Light** | With a burning light in hand, click a smoke: in your other hand, between your lips, in a pocket or bag, or lying about. Using the light itself lights the one in your other hand or mouth. An unlit smoke in hand, clicked on the light in the other, does the same | The two hands meet, or the flame comes up to the lips, and it is lit |
| **Light for someone** | With a burning light in hand, click the smoke in their mouth or hand, or click them anywhere for the one between their lips | You hold the light out to it, and it is lit |
| **Smoke** | Use the lit smoke in your hand, or the one in your mask slot | One puff. Hold the use key to keep pulling: the longer the pull, the bigger the breath out |
| **Put in mouth / Take out** | Use an unlit smoke in your hand, or with an empty hand pick it from the menu of one lying about, in a pocket or in a bag. Take it out from the mask slot | It moves to the lips, or from them into the hand |
| **Put out** | From the right-click menu | You drop it and tread on it: only the butt is left |

- **A light is anything small that burns**: the lighter, a lit welding tool, or another lit smoke.
- **The selected hand uses one on the other**, the light on the smoke or the smoke on the light. A smoke used on itself goes to the lips, even with a light burning in the other hand, and an empty hand never lights: it picks up or takes out what it clicks (owner, 2026-12-26).
- **On the floor, a click still picks a smoke up**; the menu also offers to put it in the mouth.
- **Lungs are full after 4.5 seconds** of pulling. The breath comes out then, whether or not the key is still held.
- **A big breath is seen and read by those nearby**, and starts with rings: one for a good pull, two for a long one, three for full lungs.
- **Blown into a face**, a big breath has a 20% chance of making that person cough (/tg/ `smoke_in_face`). They must stand within arm's reach, face to face. Full lungs may make the smoker cough instead.
- **Putting it out can't be undone**, so neither the use key nor a click does it.

## 4. The lighter

**Use it to flip it open and light it, use it again to shut it.** With an unlit smoke in a hand or between the lips, using a burning lighter lights that first. It gives a little light, and shuts by itself when it is put away or there is no oxygen.

**Its flame is an open flame**: it sets off plasma and spilled fuel around the person holding it. It never runs dry.

## 5. The pack

**A pack holds six cigarettes.** Using the pack in one hand flips it open and pulls a cigarette into the other, which must be empty. An empty hand can also take one from the menu of any pack it can get at: lying about, in the other hand, in a pocket or a bag. A click on a pack on the floor still picks the pack up. Examining it up close says how many are left, and the open pack shows them.

## 6. The smoke

- **Off the tip**, one unbroken stream climbs thin and straight, then curls, spreads and frays into wisps. While someone pulls, less of it rises.
- **Out of the lips**, a breath billows forward, slows, spreads and thins into shreds. Coughs come out in three jerks.
- **Rings** hold their shape as they drift and open, until something breaks them.
- **It meets the world.** Moving air in the room carries it, and a leak draws it along. Someone walking through it drags it after them and breaks its rings; a thrown item cuts through it. Blown at a wall, it spreads along it.
- **It is lit by the room**: pale under a lamp, dim in a dark corridor.
- **It is a look only.** It touches no gas, sets off nothing, and each player sees their own version of the same breath.

## 7. Where this departs from SS13

| Departure | Why |
|---|---|
| A pull burns the smoke faster and is the player's to take. In /tg/ a worn one burns at one rate and the use key puts it out | Smoking is something you do, and its length answers you (owner, 2026-12-25) |
| It can be smoked from the hand. /tg/ smokes only a worn one | The hand going up to the lips is most of the look |
| Lit by hand gestures with a light in the other hand, instead of clicking one item with the other | Both hands show what is going on; it takes the same two items |
| Rings | Fun |
| No smoke in a mood, no addiction, no nicotine | SS3D has no mood or addiction, and what tobacco holds is a chemistry question (§9) |
| No lung damage. /tg/ harms the lungs a little with each drag | Left out until the owner wants it (§9) |
| The lighter never burns your fingers. A cheap /tg/ lighter can | This one is a Zippo, which doesn't in /tg/ either |

## 8. Integration notes

| Smoking element | Touches existing / needed system |
|---|---|
| Heat and oxygen | `atmospherics.md` (what ignites, what needs air) |
| Mask slot | `inventory-storage.md` |
| Hold to repeat | The drinking verb (`chemistry.md` §8a) |
| Lines to those nearby | `action-messages.md` |
| What is left, whether it is lit | `examine.md` |

## 9. Out of scope for this pass

- Lung damage, nicotine, addiction and mood
- Dipping a smoke in a chemical, and rolled or drugged ones (`chemistry.md`)
- Matches, pipes, vapes, ashtrays and cigar cases
- Fuel in the lighter, and hitting someone with a lit one
- Vending machines and crates that sell them

# Hunger — design document

> Status: active

Formalizes hunger and eating for human characters: how hunger builds over a shift, what it costs, and what food does about it. `main-hud.md` §9 already names a hunger alert and nothing drives it. Without hunger, the kitchen, the bar's snacks and botany have no customers. The rules and the tick were set by the owner on 2026-12-24.

## 1. Design philosophy

**Hunger sends people to the kitchen; it doesn't kill them.** It is a slow, mild pressure that gives the crew a reason to visit the Cook and the Cook a reason to be there. Ignoring it is a choice a busy player can make and live with.

**Food only takes hunger away.** Eating past neutral buys time, not power. A well-fed character is no faster or tougher than a neutral one, so nobody has to eat before a fight to keep up.

**It is paced for 40 to 60 minute rounds** (owner, 2026-12-24). Rounds run 20 to 30 minutes today and are expected to lengthen as content and player count grow. Someone who only eats once very hungry does so about halfway through an hour-long round, and is very hungry again near its end. In today's shorter rounds hunger is lighter, which is accepted.

**Precedent.** The slow build and the refusal to overeat are /tg/station's (`code/modules/surgery/organs/internal/stomach/_stomach.dm` `handle_hunger`, `code/datums/components/food/edible.dm`). The pace and the penalty are SS14's: hunger moves by 1 a minute and a starving body walks at 0.75 speed (`Resources/Prototypes/Body/Satiation/Hunger/hunger.yml`, `Body/Satiation/base.yml`). Departures from both are in §6.

## 2. The hunger scale

A character's hunger is a number from **-10** to **30**. Everyone starts at **0** when they spawn, late joiners included, and gains **1 a minute**. It stops rising at 30.

| Hunger | Stage | Movement speed |
|---|---|---|
| Below 10 | Not hungry | 100% |
| 10 to 19 | Slightly hungry | 95% |
| 20 to 29 | Moderately hungry | 90% |
| 30 | Very hungry | 80% |

The speeds are starting values for playtests to tune.

- **It slows walking and running alike**, and multiplies with every other slowdown, such as a hardsuit (`armor.md` §3) or a hurt leg (`health.md` §5). A Downed body crawls at its usual pace however hungry it is: crawling is already as slow as it should get.
- **That is the only penalty for now.** Hunger deals no damage and touches nothing else (owner, 2026-12-24). Other effects are a later discussion (§7).
- **It stops with the body.** A dead body, one on a stasis bed (`health.md` §6) and one in cryostorage (`cryogenics.md`) gain no hunger.

## 3. Eating

**Food has nutrition.** One point of nutrition takes away one point of hunger, so it reads as minutes: a donk pocket is worth ten minutes. Nutrition is a property of the food, and the same for everyone.

**You eat in bites.** Use the food in your hand to take a bite; hold the use key to keep eating, bite after bite, the same as drinking (`chemistry.md` §8a). Each bite takes effect at once. When the last one is gone, so is the food, along with anything it leaves behind: a banana leaves its peel (`cleaning.md` §3), a steak, boneloaf or drumstick its bone, popcorn and space fries their empty bucket. None of these can be eaten.

**Some food shows how much is left** (owner, 2026-12-26). Popcorn and space fries lose a few pieces with each bite, and a steak loses a part with each of its three, until only the bone is left.

**Crumbs fall from the mouth** while you eat, in the colours of the food, for everyone to see. They land on the floor, lie there for half a second and fade: a look, not a mess to clean (owner, 2026-12-24). A refused bite drops none.

**Eating, drinking and getting full are heard** by those nearby (owner, 2026-12-24): each bite, each gulp, and a burp on reaching full, each picked at random from its recordings. /tg/ plays a sound for a bite and a gulp too; there a burp is only an emote, and here it tells those nearby what the green alert tells the player. A refused bite or gulp is silent.

**Bites let you stop.** A half-eaten meal keeps its remaining bites and can be put down, handed over or finished later. Examining it says that it has been bitten into.

**You can feed someone else** (/tg/ `edible.dm`, `EAT_TIME_FORCE_FEED`; `chemistry.md` §9 has the same for drinks). Food clicked on them, in help, gives them one bite after 3 seconds. You step in, or crouch to someone on the floor, and hold it to their mouth for as long as that takes, so everyone sees who is being fed (owner, 2026-12-31). Those near read it as it starts, so nobody is fed unawares, and either of you moving stops it. Someone unconscious can be fed, someone dead can't, and a full body refuses the bite.

| Food | Bites | Nutrition a bite | Total |
|---|---|---|---|
| Banana | 2 | 3 | 6 |
| Donk pocket | 2 | 5 | 10 |
| Grown produce ([botany](botany.md)): most; cabbage and coffee beans; melons | 2; 3; 5 | 2 | 4; 6; 10 |
| Cherry | 1 | 2 | 2 |
| Egg | 1 | 3 | 3 |
| Lemon, lime, potato, bread slice, tortilla, chocolate chip cookie, raw patty | 2 | 2 | 4 |
| Apple, orange, Space Twinkie | 2 | 3 | 6 |
| Dough, flat dough, raw drumstick, 4no Raisins | 3 | 2 | 6 |
| Popcorn | 8 | 1 | 8 |
| Raw boneloaf, chips, space fries, chocolate bar | 4 | 2 | 8 |
| Raw steak | 3 | 3 | 9 |
| Patty | 2 | 5 | 10 |
| Pumpkin | 6 | 2 | 12 |
| Drumstick | 3 | 4 | 12 |
| Baguette | 4 | 4 | 16 |
| Bread loaf | 5 | 4 | 20 |
| Boneloaf | 4 | 5 | 20 |
| Steak | 3 | 7 | 21 |
| A cooked meal (guide for the kitchen) | 4 | 5 | 20 |

A donk pocket or a cooked patty buys back one stage (10) and a cooked meal two, which is what makes the Cook worth the walk. A snack such as chips or a cookie buys back less than one (4 to 8). From very hungry to full takes 40: two meals or four donk pockets.

**The order of the numbers follows /tg/** (nutriment and vitamins in `code/modules/food_and_drinks/food/` and `code/modules/hydroponics/grown/`): snacks and raw produce are small, cooking a piece of meat at least doubles what it is worth, and a whole loaf feeds as much as a meal. The amounts are ours, as /tg/'s run on its own scale. Raw meat, eggs and dough can be eaten, as there, but do no harm yet (§9).

**Eggs come in a carton of twelve**, as /tg/'s egg box does (`code/game/objects/items/storage/fancy.dm`). It holds only eggs, one in each cup, and its lid swings up while someone looks inside.

## 4. Being full

Eating can carry a character below 0, down to **-10**, where they are **full**. A bite that would go past -10 stops there and the rest of that bite is wasted.

**A full character can't eat until they are back at 0**, ten minutes later. Trying says "You're too full to eat." and uses nothing up. Only reaching -10 does this: someone who stops at -9 may keep eating.

This keeps one player from clearing out the kitchen, and makes being full a fact with an end rather than a wall to nibble at every minute.

## 5. How the player knows

- **The hunger alert** (`main-hud.md` §9) is yellow while slightly hungry, orange while moderately hungry, and flashes red, icon and box, when very hungry. It turns green on reaching -10 and stays until the character can eat again at 0; -9 shows nothing. It is hidden otherwise (owner, 2026-12-24).
- **A line to yourself** as each stage begins, seen by nobody else (`action-messages.md`):

| Reaching | Line |
|---|---|
| Slightly hungry | You feel a little hungry. |
| Moderately hungry | You are hungry. Your legs feel heavy. |
| Very hungry | You are starving. You can barely keep up. |
| Not hungry again, by eating | You no longer feel hungry. |
| Full | You are full. |

- **No number and no meter.** The alert and the lines say what matters, in keeping with stamina and vitals (`stamina.md` §4).
- **Others see you eat**: "*Name* takes a bite of the donk pocket."

## 6. Where this departs from SS13

| Departure | Why |
|---|---|
| Hunger slows movement. /tg/ slows metabolism (`_stomach.dm` `metabolism_efficiency`) and leans on mood | SS3D has no mood, and a slower metabolism is hard to notice. SS14 slows movement too |
| Three mild steps instead of SS14's single drop to 0.75 | The player gets a warning before it hurts, and the worst step is a little gentler |
| Everyone starts neutral. /tg/ starts each character at a random level | Nobody spawns already hungry |
| Full means no eating until neutral. /tg/ refuses only past a limit and lets you eat again at once | A clear rule that spares the kitchen's stock |
| No getting fat | Out of scope, and not wanted for now |

## 7. Worked examples

| Minute | What happens | Hunger |
|---|---|---|
| 0 | An Engineer joins the round | 0 |
| 10 | The alert appears; they walk at 95% | 10 |
| 20 | They ignore it; 90% | 20 |
| 30 | Critical alert; 80%, or 64% in a hardsuit | 30 |
| 30 | They eat a cooked meal, four bites: slightly hungry again, 95% | 10 |
| 31 | A donk pocket on top; the alert clears and they walk at full speed | 1 |
| 40 | The alert is back | 10 |

| Minute | What happens | Hunger |
|---|---|---|
| 0 | An Assistant joins and finds two donk pockets | 0 |
| 1 | They eat one | -9 |
| 1 | They take a bite of the second: full, and four points are wasted | -10 |
| 2 | Another bite is refused: "You're too full to eat." | -9 |
| 11 | They can eat again | 0 |

## 8. Integration notes

| Hunger element | Touches existing / needed system |
|---|---|
| Speed penalty | Multiplies with armor (`armor.md` §3), wounds and shock (`health.md` §4–§5), exertion (`stamina.md` §3) |
| Alert | `main-hud.md` §9 |
| Bites, hold to repeat | The drinking verb (`chemistry.md` §8a, §9) |
| Banana peel | `cleaning.md` §3 |
| Pausing | Stasis bed (`health.md` §6), cryostorage (`cryogenics.md`) |
| Food before there is a kitchen | Crates from cargo (`cargo.md` §5) |

## 9. Out of scope for this pass

- **Other penalties**: slower stamina regeneration, pain, weaker toxin or disease resistance, organ damage, mood. SS13 servers differ on these; the owner wants each one discussed before it is added.
- **Benefits of being well fed.**
- Thirst, and nutrition from drinks or reagents
- Cooking, slicing ingredients and growing food
- Poisoned, spoiled or drugged food
- Vomiting making you hungry
- Hunger for creatures and for species other than humans
- A server setting for the hunger rate

---
name: Thrown hits
overview: "A thrown item hits the person in its way: they flinch, give way, are hurt a little and are named in a line."
todos:
  - id: flight
    content: "blind: ThrownItem looks ahead of a thrown item each physics step for a body, on the server"
    status: completed
  - id: hit
    content: "blind: ThrownHit and pure ThrownHitRules: flinch, push, thud, view kick, action line, rebound"
    status: completed
  - id: glass
    content: "blind: IThrownHitHandler, so an open cup splashes and a glass breaks on someone"
    status: completed
  - id: tests
    content: "rig: EditMode ThrownHitRulesTests; ThrowScenarios: a toolbox jolts someone, unhurt, and drops at their feet; the same for the local player"
    status: completed
  - id: film
    content: "rig: ThrownHitRecording, for the owner to approve (approved 2026-12-29)"
    status: completed
  - id: remote-check
    content: "rig: a remote client watches someone get hit"
    status: pending
  - id: damage
    content: "owner: switch on the small brute hit combat.md §3 already describes (asked for 2027-01-01, with no harm check)"
    status: completed
---

# Thrown hits

> Status: in-progress

Implements "Thrown items hurt a little" in [combat.md](../design/combat.md) §3. Owner, 2026-12-29: "items should collide with the player when thrown, the player has to show an impact when hit, no damaging for now"; 2027-01-01: "turn on thrown item damage, no harm check". Catalog row U4. /tg/: `code/modules/mob/living/living_defense.dm` `hitby`.

## Shape

- Loose items and bodies don't collide in physics, on purpose: nobody trips over a pen. So the server sweeps the item's own box ahead of it each physics step (`ThrownItem`; a thin sphere let a toolbox pass someone it visibly struck), against the zones of a body rather than its walking capsule. The sweep ends when the item touches anything solid.
- A hit is a flinch on the body's timeline with a code of its own (`ThrownHitRules.FlinchCode`), so it needs no new message. The one hit sees their view kick, without the red flash of a wound.
- Everything scales with weight: a pen is a twitch, a wrench a jolt, a toolbox makes them stumble a step. The push is at most a fifth of a shove; a melee blow gives a third.

## Decision log

| # | Decision | Tag | Source |
|---|---|---|---|
| 1 | No damage, armor or wounds; replaced by 9 | owner | 2026-12-29 |
| 2 | Never a knockdown or a stagger: what they are doing goes on | tg | `hitby` only hurts; knockdowns belong to thrown people. With damage on, this also means no trip for a runner hit on a wounded leg |
| 3 | The thrower is never hit by their own throw | tg | `throw_at` ignores the thrower |
| 4 | A bounce off a wall or the floor ends it | adaptation | /tg/ items stop where they land; here they roll |
| 5 | Someone knocked down but alive isn't jolted; a corpse is nudged | SS3D | ragdolled bodies play no flinch |
| 6 | Paper, which glides, is not felt | adaptation | `IThrowFlightModifier` |
| 7 | Creatures: the item bounces off with a thud, no reaction or damage | scope | [npcs.md](../design/npcs.md) leaves thrown objects hurting a creature out |
| 8 | The blunt hit sounds stand in for /tg/'s `throwtap.ogg` | scope | it isn't imported |
| 9 | A hit does blunt brute through armor, in help as in harm | owner, tg | 2027-01-01; `hitby` never looks at the thrower's combat mode |
| 10 | Brute by weight, 0 for a pen to 8, a punch's, from 5 kg up | adaptation | The owner asked for "small"; /tg/'s `throwforce` is per item (13 for a toolbox, 5 here) |
| 11 | A grenade or charge jolts without hurting | tg | combat.md §3 "does its own thing"; /tg/'s `_grenade.dm` sets no `throwforce` |

## Not here

Catching a thrown item with an empty hand (/tg/ does it in throw mode), and items flung by the mass driver, a disposal outlet or a blast.

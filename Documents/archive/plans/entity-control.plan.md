---
name: Control any entity
overview: A player's mind can be put in any living thing (a person, a creature, a bot, the engineering borg), and leaves it for a ghost when it dies. Any of them can be killed, gibbed, exploded or dusted, each leaving its own remains. Admins take control of a body, transform a player into another kind and spawn any kind, from the inspector (Ctrl+Shift+click) and the console.
todos:
  - id: mind-move
    content: "One way to move a mind: MindSubSystem.ServerMove(mind, body) and ServerGhostize(body). Mind.Body says which body it is in; EntitySubSystem's list follows it. Death, decapitation, respawn, observe and Take control use them. Remove SwapMinds, CmdSwapMinds and Mind.Empty"
    status: completed
  - id: stranded-players
    content: "Fix with mind-move: dying in a body taken by an admin leaves a ghost; a severed head no longer keeps the player (health.md: decapitation is death); kill on a ghost is refused instead of throwing"
    status: completed
  - id: creature-body
    content: "CreatureBody (an Entity) on every NPC prefab: the player's movement and bite reach the server, which drives NpcMover and NpcBite in place of the brain. Death, despawn and clearnpcs leave a ghost. It opens doors that need no access, as /tg/ bumpopen"
    status: completed
  - id: crew-readers
    content: "Code that means a crew member checks for Human: round-end survivors, Nuke Ops living operatives, airlock crushing, the HUD, outlines, locker doors"
    status: completed
  - id: entity-kinds
    content: "EntityKinds: one list of what can be spawned or become a body (human, and every NpcCatalog id), so a new creature needs no list edited"
    status: completed
  - id: commands
    content: "Console: spawn <kind> [count] beside spawn <item>, transform <kind> [target], control <target>. kill and nearest work on creatures. spawnnpc and spawndummy stay"
    status: completed
  - id: inspector
    content: "Ctrl+Shift+click: a creature gets its own page (health, kill, Take control, Transform into); people and ghosts get Transform into; a tile gets Spawn body here"
    status: completed
  - id: prefabs
    content: "Run SS3D → NPC → Run All NPC Prefab Recipes so the NPC prefabs carry CreatureBody"
    status: completed
  - id: tests
    content: "EditMode: kind lookup, command binding, steering rules, a body's burst share, the borg prefab. PlayMode: ghost after dying in a taken body and after decapitation, transform to a creature and back, a creature's death; gib, dust and explode on a creature and a bot; the borg driven, killed and gibbed. MPPM: a remote client drives a creature. Run 2026-12-21: all pass in batchmode; MPPM waits for the Editor"
    status: completed
  - id: living-contract
    content: "Entity.TryServerGib and TryServerDust beside CanDie and Kill. A person bursts into limbs, organs and blood; a creature into blood and chunks scaled to its size, with no corpse; a machine into its parts and sparks; dust leaves ash and nothing else. kill, gib, explode and a new dust command take any body; the inspector and the middle-click menu offer Gib, Explode and Dust on every body"
    status: completed
  - id: borg
    content: "The engineering borg is a CreatureBody run by BorgMind: 100 health, moved by the server's NpcMover, its own kind (borg), every door as /tg/'s silicons, Off, Idle and Walk on its Animator, two robot arms when destroyed. ThreadController and EngineerBorgAnimatorController are gone. Modules, laws and a cell stay out while ai-cyborgs.md is deferred"
    status: completed
---

# Control any entity

Design: [observer.md §5](../../design/observer.md) (one possession event), [npcs.md](../../design/npcs.md), [admin-tools.md §5](../../design/admin-tools.md).
Debt it closes: [TECH_DEBT §1.41](../../architecture/TECH_DEBT.md#141-creatures-cant-take-a-mind).

## How /tg/ does it

- `mind.current` is the one body a character is in; `mind.transfer_to(body)` is the one way to move it, and a player already in that body becomes a ghost (`code/datums/mind/_mind.dm`).
- Humans, animals, bots and borgs share `death()`, `gib()`, `dust()` and `ghostize()` (`code/modules/mob/living/death.dm`).
  A robotic mob's gibs are robot debris, not blood (`get_gibs_type`), a bot `explode()`s into its parts, and a dusted
  silicon leaves robot remains (`code/modules/mob/living/silicon/death.dm`). Silicons open every airlock unless its AI
  wire is cut.
- A creature's AI is off while a player is in it (`code/datums/ai/_ai_controller.dm`).
- An admin can assume direct control (`code/modules/admin/verbs/debug.dm`) or change a mob's type, which moves the mind to a new mob and deletes the old one (`code/modules/mob/mob_transformation_simple.dm`).

## Decisions

1. **The mind knows its body.** `Mind.Body` is written only by `MindSubSystem`. `EntitySubSystem.SpawnedPlayers` stays the replicated list of bodies players are in, and changes in the same call.
2. **Taking a body puts its player in a ghost**, as /tg/. Until now they were swapped into the admin's old body.
3. **A ghost that takes a body is removed.** A living body left behind stays, empty.
4. **A creature stays an `NpcActor`.** `CreatureBody` beside it is the `Entity` a mind fits in. The humanoid stack stays off creatures.
5. **`Entity` means "a body a mind can be in", not "a person".** Code that means a person asks for `Human`.
6. **Transform removes the old body**, and what a person carried drops where they stood.
7. **`spawn` takes a kind or an item.** A kind's name wins, so `spawn carp 3` and `spawn human` work beside `spawn MedicalPatch hand`.
8. **One contract for going for good.** `Entity` has `CanDie`, `Kill`, `TryServerGib` and `TryServerDust`; each body
   kind says what it leaves. Commands, the inspector and the middle-click menu call only these.
9. **A machine has no blood.** Gibbing a bot or the borg breaks it into its parts, as its death already does. Dusting
   leaves ash and no parts, as /tg/ makes dusting worse than a gib.
10. **The borg is a creature-style body.** It gets `NpcActor`, `NpcHealth` and `CreatureBody` like the Cleanbot, with a
    mind that stands it switched off while nobody is in it.

## Out of scope

- Ghosts possessing creatures by themselves (ghost roles): needs its own design pass.
- A creature HUD beyond hiding the human one.
- Borg modules, laws, a cell, and a dead borg left standing to be repaired: ai-cyborgs.md.
- The supermatter dusting creatures: its contact sweep looks for people only.

## Implementation notes

- **`nearest` still means people.** `hurt nearest` and `heal nearest` aim at people, and a creature beside you would win
  over them. A creature is a target by its name instead (`kill carp`, `control rat`): the closest one within 20 m.
- **Transform keeps the old body a moment.** Despawning a person in the same tick a new one spawns for the same player
  broke the new body's nested spawns on a host, so the old body is emptied and stilled, and goes 0.1 s later.
- **Creatures got a `ViewPoint`.** Without one a player in a creature heard no one speak. The prefab builder adds it.
- **The prefabs were changed by a script, not the recipe menu.** Running every NPC recipe would also rewrite
  `DefaultPrefabObjects.asset` and the Examine tables, which had other uncommitted changes. The script added
  `CreatureBody` and the `ViewPoint` to the eight NPC prefabs only; the recipe makes the same on its next run.
- **A disconnect hands the creature back to its brain**, and `TryReclaimEntity` gives it back on reconnect, as a body.
- **A person's kill goes through the brain.** `Human.Kill` forces brain death while the body still lives, and the
  brain's death calls `Kill` again to make the ghost. So `kill`, the inspector and tests that call `Kill()` all leave
  the health dead too.
- **A small body's burst is scaled.** `GibBroadcast.Share` is the body's box over a person's (0.45 m³). Pieces, drops,
  spatter reach and the sound's volume go with its square root, and pooled blood with the share itself. A rat throws
  a few drops and chunks; a carp about half a person's.
- **The borg prefab was converted by a one-time script**, not a recipe: it is hand-made (lights, emissive panels, clips
  bound under `Root`). Its model moved under a `Visual` child with the Animator, so the driver can glide it between
  ticks. Its client-side `ThreadController`, `CharacterController`, `NetworkAnimator` and the old movement-target box
  collider went. The animator kept its GUID; it had only an Idle state, and now has Off, Idle and Walk.
- **A body that dies a tick after it got its player** was torn down on the host before its client heard it had an
  owner, and FishNet called `OnOwnershipClient` on the destroyed `HumanoidController` (found by the gib scenario).
  It and `Hands` now return when destroyed.
- **The borg's Off clip keyed a headlight spot light the prefab never had** (one curve, from before this work). It was
  dropped through `AnimationUtility`, and `NpcAnimationBindingTests` now lets a creature's own `.anim` clips pass when
  every curve finds its object.
- **A carp is moved through its kinematic body.** Setting its transform in a test was undone by the move its mover
  queued; the control scenario moves the dummy instead.
- **A dead borg falls apart**, as the Cleanbot does. /tg/ leaves a dead cyborg standing to be repaired; that waits for
  ai-cyborgs.md.

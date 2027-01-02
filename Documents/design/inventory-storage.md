# Inventory & storage — design document

> Status: active

Defines what a character can carry and wear, and everything items are kept in: hands, worn slots, bags, lockers and crates. It is the system behind the HUD's gear strip (`main-hud.md` §8), armor's equip slots (`armor.md` §5) and cargo's crates (`cargo.md` §5).

## 1. Design philosophy

The same test as everywhere else: is a piece of this genuinely good design, or a BYOND-era abstraction that survived out of habit? Two things about SS13 storage pass cleanly, and one thing needs the same treatment the PDA already got.

- **Physical carrying, hands, and equip slots are good design.** Nothing here is a 2D-engine leftover — keep it, the same way main HUD §2 already kept two-hand item juggling as core gameplay, not legacy.
- **A closed bag genuinely hides its contents from the world.** Unlike a wound or a crate's printed manifest, there's no plausible way for the character model to carry "here's every item inside this backpack." That's the exact test the PDA doc already applied to message logs and recipe lists: *"before something becomes a [panel], it should already have failed the can-the-world-carry-this test"* (`pda.md` §1). Storage contents fail that test the same way. A panel here isn't an artifact surviving out of habit — it's the same legitimate exception PDA already carved out, just for a different kind of information.
- **A pile of parallel storage systems is the part that needs fixing.** SS13, and this project's own docs so far, treat backpacks, boxes, belts, pockets, lockers, and crates as separate mechanics that happen to look similar. That's exactly the shape this project keeps collapsing elsewhere — one BFS technique instead of four, one raycast system instead of six. Storage gets the same treatment.

Two rules fall out:

1. **One Container primitive, every consumer.** A backpack, a tool belt, a pocket, a supply crate, a station locker — all the same data shape, differing only in capacity and where they're worn or placed (§2).
2. **The panel is on-demand and minimal, never permanent chrome** — same discipline as everything else (main HUD §1 rule 3). It opens when a container is opened and closes when it isn't in use; it never competes with the always-on HUD.

## 2. The Container primitive

One shared shape underneath every place that can hold items:

- **Capacity** — a slot count, and a single max size-class the container accepts (§4). A backpack has twelve slots and takes items up to normal; a locker has sixteen and takes anything.
- **Contents** — a list of item references. Identical stackable items collapse into one slot entry with a count (§5).
- **Weight** — the sum of every contained item's own weight, including everything inside nested containers (§7). Always the true total. Weight never decides what fits (§4); its job is stamina (§10).
- **Lock** — optional. When present, reuses the ID/access check (§8), same as a cargo crate.
- **Where it lives** — a container is either worn in an equip slot, held in a hand, sitting as a freestanding world object, or nested inside another container. Same object, different context, no separate code path per case.

Cargo's crate (`cargo.md` §5) already built a piece of this — a crate is a Container with a lock and a printed-manifest examine string. Nothing about that doc needs to change functionally; it's just describable as an instance of this one primitive now rather than a parallel one-off object.

## 3. Equip slots

Two different things, easy to conflate:

- **Equip slots** — fixed, named mounts on the character, one item each: head, mask, eyes, ears, uniform, suit (outerwear/armor), suit storage, gloves, shoes, back, belt, ID, plus two pocket slots. **The two pockets are /tg/'s left and right pockets:** each holds one small item (or smaller), shown in its slot like any other worn item, with no panel to open (owner, 2026-12-16; /tg/'s `POCKET_WEIGHT_CLASS`). They are the uniform's pockets: without one worn they take nothing (owner, 2026-12-25). **Suit storage exists only while a suit is worn** and holds a full gas tank, so a suited player keeps their backpack (`armor.md` §3). **The belt needs a uniform under it.** Nothing worn stops a garment coming off: taking off the uniform drops the belt and what's in the pockets at your feet, and taking off the suit drops what's in suit storage, whether you take it off yourself or someone strips you (owner, 2026-12-15; /tg/'s `doUnEquip` does the same, and also drops the ID, which this pass keeps independent of the uniform). **The ID slot holds a bare ID card or a PDA** (with a card inside it, `id-access.md` §3) — there's no separate PDA slot. Each slot only accepts items tagged for its category. Most render visibly on the character model the moment they're worn — a helmet, gloves, a jumpsuit are visible the same way armor's wear already is (`armor.md` §6), because the model is the doll now, per main HUD §1.
- **Containers** — the multi-item holding capacity from §2. Several equip slots exist specifically to hold one: **back** holds a backpack, **belt** can hold a tool belt (itself a small Container), but the two **pocket** slots are not: each is a slot for one small item that any uniform gives — no uniform-specific pocket variance modeled this pass (§13).

Quick-access subset: hands, belt, ID, both pockets, and back stay visible as gear-strip icons (`main-hud.md` §8). The rest (head, mask, eyes, ears, uniform, suit, suit storage, gloves, shoes) don't get gear-strip icons — they're equipped and removed in the worn-gear grid beside it (`main-hud.md` §8).

## 4. Size class & fit

Every item has one size class. Storage and disposal's chute (`disposal.md` §2) read the same one, so an item is never big in one system and small in another.

**Five tiers:** tiny (a pen, a coin), small (a multitool, a flashlight, an emergency gas tank), normal (most handheld tools and weapons), bulky (a fire extinguisher, a toolbox, a backpack), huge (a full oxygen tank, a stretcher).

**Fit check:** a container declares the largest size class it accepts and a number of slots. An item fits if its size class is at or below that ceiling **and** there's a free slot — flat, binary, no partial-fit fuzziness, and no weight limit. A backpack capped at normal can't take a fire extinguisher no matter how many empty slots it has; the extinguisher goes in a hand instead. Same "physical logic over hidden math" instinct armor's absorption values already run on.

**A container can also take only certain kinds of item.** SS13's tool belt holds tools and nothing else, the crowbar among them, and the engineer's belt spawns with one (/tg/ `code/datums/storage/subtypes/belts.dm` `/datum/storage/utility_belt`; `code/game/objects/items/storage/belt.dm` `/obj/item/storage/belt/utility/full/engi`). So the tool belt's ceiling is normal, which a crowbar needs, and a kind filter keeps out everything that is no tool: a medkit is normal-sized and does not fit, nor does a small item that is no tool. The doctor has a belt of their own, as in SS13: it takes the health scanner and the patches and nothing else, and no tools (/tg/ `datum/storage/medical_belt`, `obj/item/storage/belt/medical`). It keeps the five small slots the doctor's kit had. The pockets have no filter and stay at small, so a crowbar never fits one.

## 5. Stacking

Identical stackable items (metal sheets, ammunition, medication) collapse into a single slot entry with a count, the same counted-unit treatment cargo's manifests already use — *"5× Advanced Medkit"* (`cargo.md` §5). A stack still contributes its full combined weight. Combining stacks is an ordinary drag. **Splitting** takes some off into an empty hand, from the right-click menu of a stack in your hand, on the floor, in what you wear or in any container you have open (a bag, a belt, a crate, a locker): 1, 5, 10 or half (accepted by the owner, 2026-12-31). /tg/ asks for a number (`stack.dm` `split_stack`); a short list needs no typing. A plain click still takes the whole stack. In the world and on the hand slots, clicking a matching stack with a stack in hand adds it to that one, ahead of anything else the click could mean. Taking a stack while another hand already holds the same adds it to that one too, when all of it fits, rather than filling a second hand; dragging a stack onto a particular hand still puts it there. A click in the world on a stack that can't join the one in hand, and that does nothing else, says why in the action feed: they are different items (both are named, as grey and white floor tiles look much alike), or together they are more than one stack holds. A click on a stack in a hand slot or an open container's panel doesn't say.

## 6. Storage UI — the panel

**Toolboxes and medkits.** As with /tg/station toolboxes and first-aid kits, one click opens the grid. A second click closes your panel. The lid stays open while anyone is looking inside and shuts when the last viewer leaves, so one player can finish without interrupting another.

**One shared panel type, opened per-container.** Opening a container — clicking its gear-strip icon, clicking an open crate, or picking View in an open locker's right-click menu — opens a lightweight panel anchored near where it was opened from: a grid of slots showing icons, and highlighting during a drag that shows where an item fits. A slot with an item in it is lit; an empty one is its outline alone. A world container with a door (a locker) only shows its panel while the door is open — close the door and the panel closes with it. Same flat-surface, hairline-border visual language as every other screen in this project — but it's a plain UI panel, not a diegetic device screen. Nothing physical justifies treating a bag like a terminal; it just follows the same restrained grammar so it doesn't read as a bolted-on app.

**An open locker shows its contents as a heap.** The items themselves lie in it, piled up as they fell. One put in drops on from the top and jolts the rest; one taken out lets the rest slump. Every item can be told apart and clicked: an empty hand takes it, a full one puts its item in. Nothing hangs in the air, shares a place with another item or pokes out of the locker. An item too big for the locker is drawn smaller in it, and so is everything in a locker packed past what its heap holds; each is its own size again outside. Behind a shut door nothing shows. The heap already lies there as the door swings open: nothing pops in behind it (owner, 2026-12-27). Every player sees the same items, though not always lying the same way. The panel still works alongside, from the right-click menu.

**A click on a locker's body opens it, and another shuts it** (owner, 2026-12-27). A click on something lying inside takes that, and with an item in hand a click puts it in. When the locker is full, the item goes on the floor just before it, whichever side the click came from, and the door stays open. Only when a wall or furniture leaves no room there does it land on the clicker's side. That is SS13's rule (owner, 2026-12-27): in /tg/ a click with an item always puts it on the open closet's tile, however much lies there, and shutting the closet leaves out what doesn't fit (`code/game/objects/structures/crates_lockers/closets.dm`). The panel with the contents list is an entry of the interaction menu. A crate differs: a click on an open one shows its panel, since what lies in it is only drawn there and can't be clicked, and its lid goes back on from the menu.

**A locker's door is a thing you can push.** It flies open and wiggles to a stop, and a body walking into its outside shoves it shut, which closes the panels looking into it like any closing does. It shuts once it is pushed below 70° (it stands open at 130°), and not in the first 0.45 s after opening, while it swings out past whoever opened it. SS13 has no such push, but anyone next to one of its closets can shut it anyway. Someone at the next locker along can't shut it by accident. Dragged with the door open, a locker loses its contents along the way, topmost first, one every fifth of a metre or so; dragged shut, it keeps them. SS13's closets instead dump everything on the floor the moment they open (`/obj/structure/closet/proc/dump_contents`) and sweep up what lies on their tile when they close (`take_contents`). Here closing a door takes in only who and what is in the locker itself (§8) and nothing from the floor around it, so a dump would leave every item to be put back by hand just for looking inside. Only moving it open spills. What falls out is an ordinary item on the floor, like one dropped from a hand: it is its own size again, anyone can pick it up, and a saved map keeps it where it lies.

**Opening a second container opens a second panel alongside the first**, not a replacement — this is what actually makes looting and transferring work. Rummaging a locker while your own backpack is open shows both panels side by side; dragging an item from one panel to the other moves it, the same way dragging onto a hand or a gear-strip icon does (`main-hud.md` §8). No hard cap on panels open at once, but in practice most interactions only ever need two.

**Click to take, click to put, hold to drag.** A plain click on an item in a panel takes it into the active hand, if that hand is empty. With something held, a click on an empty slot puts the held item there, and a click on a container item stores it inside, if it fits. Anything else does nothing: a click with a full hand never swaps. This is what a click on a HUD slot already does. Pressing and moving the pointer is a drag, as above. Taking an item out is at once; putting one away still waits for the hand to reach the storage. In the slot an item leaves, its icon goes up a little and fades, and in the slot it lands in it comes down into place (owner, 2026-12-25). A container item carries a small open button on its slot, which opens it (§7), and so does Alt + click anywhere on the slot (owner, 2026-12-25). It replaced a double-click, so a plain click takes at once instead of waiting for a second one (owner, 2026-11-14).

**Header by default; compact is a HUD setting** (owner, 2026-12-14, changed 2026-12-16). A panel shows a header line with the container's icon, name, weight and ×. The weight is in numbers, carried over capacity ("4.2/20 KG"), the carried part blue, amber from 70 % and red from 90 % (owner, 2026-12-25). Compact storage panels, a project-wide HUD setting (off by default, no longer a player option), leaves the grid alone: no name, weight readout or close button, since the open button on the slot it came from opens and closes it. An unanchored world container (a toolbox, medkit or locker), which has no HUD slot to toggle it, keeps its header even in compact mode, so its close button stays reachable. A tether runs from the slot to the panel; dragging the panel (by its header, or with none by its rim or an empty cell) leaves the tether's point on the slot and stretches it. A world container's panel has the tether too, its point on top of the container and following it as you and the camera move, while the panel stays put (owner, 2026-12-25). Unanchored world panels open near the container on screen, falling back to a cascade when it is off screen. A panel never covers the HUD's fixed parts or another panel: one that lands on the worn gear, the vitals, the ability bar, the OOC tab or an earlier panel moves up off it, or down when there's no room above (owner, 2026-12-16; other panels, 2026-12-17). The panel being dragged goes where the player puts it, and the others move off it. The look is in the UI bible's `#gameplay/storage`.

**Closes when not in use.** No panel is ever pinned open — walking away from a world container, or unequipping your own worn one, closes its panel, consistent with main HUD's minimal-permanent-chrome rule (§1 rule 3). Your own equipped containers reopen instantly from the gear strip at any time; closing never means losing access. Escape closes the panel opened last, one a press, before it opens the Escape menu (owner, 2026-12-14).

## 7. Nested containers

Full recursive nesting: a box can sit inside a backpack, and another box can sit inside that box. A few things fall out cleanly:

- **Weight is always the true total.** A backpack's weight is its own empty weight plus everything inside it, however deeply nested.
- **Capacity is per-container, not shared down the chain.** A backpack with 6 slots and a box with 4 slots inside it still only costs the backpack one slot — the box itself. The box's own 4 slots are separate capacity, not borrowed from the backpack. This is what makes nesting a real packing strategy instead of a no-op.
- **Opening is sequential, not X-ray.** Opening a backpack shows a nested box as a single icon; you have to open the box (with its open button, and another panel opens alongside, per §6) to see what's inside it. No panel ever shows contents more than one level deep at once — keeps §6's UI legible instead of becoming a nested tree view.
- **Locking is independent of depth.** A locked evidence box can nest inside an unlocked bag and vice versa — the lock is a per-container property (§8), not inherited or required up or down the chain.

**Fit still gates by size and slots**, same as anywhere else (§4): a box goes into a bag only if the box's own size class fits. Its contents' weight adds to what the carrier hauls (§10), not to whether it fits.

**A storage item only nests into a strictly larger storage item.** A toolbox (bulky) can hold a medkit (normal) but never another toolbox, and a medkit can't hold a medkit. Every step down the chain drops a size tier, so nesting stays a packing strategy and never becomes an endless toolbox-in-a-toolbox hoard. Hands, worn slots, and freestanding containers like lockers aren't storage items, so they take any storage item that fits (§4).

## 8. Locked storage

Personal worn containers (a backpack, pockets, a belt) aren't lockable this pass — there's no crew workflow that needs your own backpack to have a combination, and adding one would just be friction. **Freestanding world containers** — station lockers, safes, evidence boxes — reuse the identical ID-locked pattern cargo's crates already established (`cargo.md` §5): present an ID with the right access (`id-access.md` §3) and it opens. Crew see "locked" on examine. Picking or bypassing a lock is a hacking-interface job and a later pass (`hacking-interface.md`).

### What a locker comes with

**Each type of locker has preset contents** (owner, 2027-01-01), the kit its job or purpose needs, the same on every station: an engineering locker has a headset, a toolbox, an emergency tank, a gas mask and meson goggles. The lists are /tg/'s (`code/game/objects/structures/crates_lockers/closets`, each type's `PopulateContents`), kept whole, with what this game has of them packed: an item made later turns up in every locker /tg/ keeps it in. Where /tg/ rolls dice (oxygen and tool closets), whatever is there at least half the time is in the kit: random contents are a design of their own (§14). A map's author can switch a locker's preset off and add items of their own (`creative-mode.md` §3).

Plain, secure, evidence, freezer and Syndicate lockers are empty, as /tg/'s base types are. Surgery, mime, blue and purple lockers are empty until the game has something for them. The armory locker is empty until its guns are decided (catalog row C10).

**A locker the crew builds is empty**, whatever its type, as in /tg/. Two sheets of steel don't buy a tool kit.

### People in lockers

People fit in a station locker too, to hide or to be shut away, as in /tg/ (`code/game/objects/structures/crates_lockers/closets.dm`). Every full-height locker, wardrobe and freezer takes up to three people (/tg/'s number), however much else is in it. Wall cabinets and crates take none.

**Getting in.** Walk into an open locker and stand in it, in plain view: its front is open, its back and sides are solid. When the door shuts, whoever is in the locker's tile is shut in, on their feet or lying there (/tg/ `take_contents`; owner, 2026-12-30). It makes no difference who shuts it or how: you click it to hide, someone else clicks it to trap you, or a body walking into the door pushes it shut. Whoever shuts it from before it stands outside the tile and stays out. When three are in, a fourth is left standing before it. A loose item lying in it is stored, if it fits.

You are seen to go in: whoever is shut in, put in or shoved in steps into the locker and turns to face the door, for up to a second, and only then does it swing shut (owner, 2026-12-30). Someone already in it and facing out only shuffles back. Someone who can't stand is tipped upright on the way, limbs hanging. They are caught from the start, so there is no slipping out while the door waits.

**Being put in.** Drag or hold someone and click an open locker: four seconds, for everyone to see. They go in, the door shuts, and they lie in there for four more, which is time to lock it. A shove that would knock someone down against an open locker's front puts them in it instead, down for as long as any shove takes someone down. Against a shut one that isn't locked, the door flies open and they fall before it.

**Inside.** Once the door has shut nobody sees you, and nobody can touch, treat or target you. Your typing dots don't show, doors don't open for you and creatures lose you. The world outside sounds dull (`audio.md` §3), and voices carry half as far through the door, yours too (`comms.md` §3). You can't use your hands and see only a little round you, and you breathe the air around the locker. You let go of whoever or whatever you were dragging, and nobody outside is told what you do in there (`action-messages.md` §4). It goes where it is dragged or shoved, and you go along.

**Getting out.** Moving, holding run or the resist key (`main-hud.md` §7) pushes the door open, and you walk out. Whoever opens it finds you standing in it. Someone who can't stand falls out before it, Downed as much as unconscious, and so does a second or third person, for whom there is no room to stand. So a body can be hidden in a locker, and found. Someone knocked down, unconscious, dead or cuffed can't open it.

**Locked in.** Then the door won't budge. The resist key forces it: two minutes (/tg/ `breakout_time`), while everyone near sees the locker shake and hears it bang, but not who is in it. After that the lock is broken for the rest of the round. A locker wrapped as a parcel takes five seconds to tear open, and one in a disposal pipe can't be opened until it lands. A locker that is destroyed leaves the people in it standing there.

## 9. Picking up, dropping, and taking from others

**World items** are picked up into the active hand with a plain click, same as the existing two-hand system (`main-hud.md` §2) — no separate "loot" verb. A hand reaches from its arm's shoulder to the near edge of what it reaches for (owner, 2026-12-05). The shoulder stays with the body, so a reach is as long whatever the arm is doing. Every hand verb shares one reach, 1.5 m (owner, 2026-12-05): picking an item up, opening a door or a container, starting a drag, swinging (`combat.md` §2), building (`construction.md` §3), and keeping a machine's wire panel open, which closes once your hand can no longer reach the machine. /tg/ keeps its wire window open, read-only, out to five tiles. Picking up reached half as far as the other verbs from 2026-12-05, because the pickup animation can't reach a full tile away; the owner unified it with them on 2026-12-10, as SS13 uses one tile of adjacency for every hand verb. The arm still stops short of an item near the end of that reach, and the item jumps the rest of the way to the hand. A click on a loose item in reach picks it up rather than run its other verbs (arming a charge, switching a flashlight), which stay in the interaction menu.

**Quick equip** (/tg/ `quick_equip`, `smart_equip_belt`, `smart_equip_bag`): one key (Y) puts on what you hold, in the first slot that takes it: worn slots first, then the belt, suit storage and the pockets, then into the belt's or the backpack's storage. Two more, one for the belt (U) and one for the backpack (I), put the held item in it or, with an empty hand, take out the last thing put in; with none worn, a held belt or backpack goes on. Each is exactly the click on that slot, so it reaches, takes as long and is refused as the click is, and a refusal says why. A stack goes onto its like there. Pressed again before the item has landed, a key does nothing. /tg/ has these on E, Shift + E and Shift + B; E is the use key here.

**A click with an item in hand** on a backpack or an open locker stores the item in it, in the world and on the HUD. Not one that does its own job where you click, though: the mop, push broom, trash bag, spray bottle, light replacer and the two rapid dispensers (parts and pipes) go in only from the right-click menu, by a drag, or by a click on an empty slot, so a miss never puts the tool away (owner, 2026-12-23). A click with one of those opens the container instead (a locker's door shuts), and the spray bottle sprays it.

**Dropping** lets go of the item as a real world object: it falls beside the body, just out from the hand that held it (owner, 2026-11-29 and 2026-11-30). Holding the drop key aims the drop instead, and letting go lobs the item up to 1.6 m to that spot, on a counter as well as the floor (owner, 2026-11-30). A plain click puts the held item down only on something raised, such as a table; on the floor it does nothing, so a stray click never drops what you hold (owner, 2026-12-25). An open vessel (a bucket, a mug, a beaker, a bottle, a soda can) is the exception: it goes down there too, full or empty, and pouring it out or throwing out what is in it is only in the menu, so a spill is always meant (owner, 2026-12-29). The radial menu's Drop and dragging an item into the world place it where you point; dragging it onto an open container's panel (§6) puts it in there. Let go over any other part of the interface, a drag is called off and the item stays where it was: it never lands on the floor behind (owner, 2026-12-26). Nothing is put down on top of a wall, a window, a glass pane, a firelock or a door frame (owner, 2026-12-30; /tg/'s closed turfs hold no items); a drop aimed there lands at the wall's foot. The drop key works in help and harm alike (owner request 2026-12-08), as SS13's drop key has no combat-mode check; a click in harm still attacks and never drops.

**Taking from another character** works on **anyone** you can reach, as in SS13 — a corpse, an unconscious crew member, someone restrained, or someone standing in front of you. You open their **Search** view (`examine.md` §4), which lays out what they visibly wear and hold, and pick a slot to take from:

- **It takes time** — a few seconds of visibly rummaging, interrupted if either of you moves away.
- **A conscious victim is warned** the moment you start ("someone is reaching into your pocket") and can simply step away or fight back. Taking from a willing, sleeping, restrained or dead character is easy; taking from an alert one is a contest they can see coming.
- **No hidden roll.** If you finish the take, you have the item.

**Putting something on another character** works the same way, as /tg/'s strip menu equips as well as unequips: with an item in your active hand, pick one of their **empty** slots in the Search view. It takes as long as a take from that slot would, and a conscious target is warned ("Marcus Voss is trying to put the gas mask on you!"), or, for a pocket, the same blind-reach warning as a pickpocket. The slot's own rules still apply: a belt and a pocket need a uniform, a tank needs a suit (owner request, 2026-12-15). Dragging an item onto the empty slot does the same, from either hand or straight out of an open bag (owner, 2026-12-26); a slot that can't take it shows red, as in a panel (§6).

**Handing something over** (/tg/ `living_item_handling.dm` `give`, `offering_item`): a click with an item, in help, on someone holds it out to them, when the item does nothing of its own to a person (a bandage still bandages). It is a plain click, like a hug or a pat, and not a key of its own: in help a click on someone does the kind thing the hand can do. A stray click may offer something in front of everyone, and that is fine (owner, 2026-12-31). The arm stays out for all to see, and those near read who is offering what to whom. It is lowered while the giver's back is turned, while they point at something, and while both hands are on a gun. The other arm stays free: it waves, and a flashlight in it follows the cursor. They click you with an empty hand to take it, before anything else that hand would do to you (a hug, or helping you up if you crawl), and nobody is made to: it is a gift, not a placement. It ends when they take it, when you click them again, when you put the item away, when you go to harm, or when they are more than 2 m from you (to their nearest part, for someone on the floor). Only the person it is offered to can take it that way, and you offer one thing at a time. After offering or taking back, the hand needs 0.8 s before it does either again, as after a hug, so quick clicks don't fill everyone's feed.

An item with a use of its own on a person keeps it for the click, also while it is held out: a click with food or an open drink feeds them. Those are offered from the right-click menu, and taken back there with Stop offering.

## 10. Weight & encumbrance

Total carried weight — everything equipped, held, and in every worn container — feeds stamina (`stamina.md` §2): it lowers both the stamina cap and its regen. Not a separate "encumbrance" system: armor's weight and storage's weight are the same number (`armor.md` §4). A stuffed backpack costs mobility the same honest way a heavy suit already does.

## 11. HUD touchpoints

No new permanent chrome — same discipline as every doc in this project.

- Gear-strip icons (hands, belt, ID, the two pockets, back) are unchanged from `main-hud.md` §8; a well holding storage (a backpack, a tool belt) is the entry point into its panel, nothing added to the always-on layout.
- The storage panel (§6) is strictly on-demand and momentary, per main HUD §1 rule 3.
- The weight/capacity readout lives at the top of an open panel, not as a persistent HUD element — consistent with armor's own choice not to give equipped weight a permanent readout either (`armor.md` §6).
- Worn armor and clothing continue to render on the model exactly as armor §6 already specifies; this doc doesn't change that, just supplies the equip-slot data it was always assumed to read from.

## 12. Worked examples

**A — Packing for an away mission:**

| Step | What happens | Storage state |
|---|---|---|
| 1 | Engineer opens their backpack from the gear strip | Panel opens: twelve slots, up to normal-sized items, currently empty |
| 2 | Drags a toolbox (bulky) toward the bag | Highlight shows an invalid target — exceeds the bag's size ceiling; toolbox has to go in a hand instead |
| 3 | Drags a spare O2 tank (huge) the same way | Same rejection — a full tank rides in suit storage or a hand, not the bag |
| 4 | Packs six small tools instead | All six fit; weight readout climbs, still under their stamina-affecting threshold |
| 5 | Player checks their load | Stamina cap is marginally lower than empty-handed — same honest cost armor's weight already applies |

**B — Looting a locker with a nested box:**

| Step | What happens | Storage state |
|---|---|---|
| 1 | Security officer finds an unlocked locker, opens it, then picks View in its right-click menu | Locker's panel opens alongside their own already-open backpack panel |
| 2 | Locker contains a small lockbox | Shown as a single icon — contents not visible yet, one level deep only (§7) |
| 3 | Officer opens the lockbox | A third panel opens; it's ID-locked, their Security access passes the check (§8) |
| 4 | Officer drags a pair of handcuffs from the lockbox into their belt | An ordinary drag between two open panels; stack count and weight update on both containers immediately |

**C — Cuffing and searching a suspect:**

| Step | What happens | Storage state |
|---|---|---|
| 1 | Officer stuns a suspect and handcuffs them while they're down (`main-hud.md` §7) | Suspect is cuffed: hands empty, whatever they held is on the floor; no separate "search" mechanic needed |
| 2 | Officer opens the suspect's Search view | Their visibly worn and held items laid out slot by slot (§9) |
| 3 | Officer takes from a pocket; a few seconds pass | The cuffed suspect is warned but has no hands to stop it; the contraband lands in the officer's hand — no roll |
| 4 | Officer drags the suspect to the brig | An ordinary drag; a cuffed prisoner can't shake it off by walking away, only struggle out of the cuffs over time (`main-hud.md` §7) |

## 13. Integration notes

| Inventory element | Touches existing / needed system |
|---|---|
| Equip slots, gear-strip subset | `main-hud.md` §8; combined ID/PDA slot `id-access.md` §3 |
| Container weight → stamina | `stamina.md` §2, `armor.md` §4 |
| Worn item rendering | `armor.md` §6, main HUD §1's "world carries the info" rule |
| Locked containers | ID/access check (`id-access.md` §6) |
| Cargo crates as Container instances | `cargo.md` §5 |
| Disposal chute size check | `disposal.md` §2 |
| Taking items from another character | Search view (`examine.md` §4) |
| Stacking | `cargo.md` §5's counted-unit manifest precedent |

## 14. Out of scope for this pass

- Exact slot counts, size-class ceilings, and weight values per container (a balancing pass, not a design decision — same treatment armor and cargo already gave their own numbers)
- Uniform-specific pocket variance (a uniform with more or fewer pockets than the standard two) — every uniform has the same two this pass
- Item degradation/durability for non-armor items sitting in storage
- A standalone "quick loot everything" bulk-transfer action — a plausible UX convenience, not load-bearing for the system's shape
- Persistence of container contents mid-round — round snapshots are the mechanism (`persistence-save.md` §6), but the exact captured shape of live item/container state is this doc's own future work, not that doc's. Contents a builder authored into a map are already kept by the station template (`persistence-save.md` §3)
- Visual bulge/silhouette changes on a character model based on how full their bag is — a nice-to-have, not required for the panel-based approach to work
- Lock picking and bypass (`hacking-interface.md`)

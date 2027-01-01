# Main HUD — design document

> Status: active

## 1. Design philosophy

The test for every element below is the same one already applied to the radial menu and the diagnostic interface: is this a genuinely good piece of game design, or is it an artifact of SS13 being a 2D, top-down BYOND client? Those are different questions, and SS13's UI answers both the same way — as flat panels — because the engine gave it no other option.

Three rules:

1. **If the 3D model can carry the information, it should, instead of a panel.** A character now has a real rigged body. Damage, posture, and state can show up on that body directly — wounds, limp, blood, breathing — rather than in an abstract readout the player has to glance at and mentally translate back onto the character they're looking at.
2. **Keep what's good regardless of engine.** Two-hand item juggling, intent selection, limb-specific damage, a glanceable status-icon stack — none of these exist because of the top-down camera. They're just solid mechanics, and this pass keeps them close to as-is.
3. **Minimal permanent chrome.** Panels earn their place on screen at all times only if they convey something the world and the character model genuinely can't. Everything else should be on-demand (a held key) or momentary (a chip that appears and clears).

Visual language matches the diagnostic interface and radial menu work already done: flat surfaces, hairline borders, muted status colors reserved for real alerts, monospace for data-flavored readouts, sans for UI chrome. No neon, no glitch effects, no HUD-as-decoration.

## 2. What carries over unchanged

- **Intent as a persistent mode, not a menu** — carries over from the interaction-menu pass in spirit, but the shape of it changed since: a two-state help/harm toggle plus a few verbs on their own keys and clicks, rather than a four-way selector. See §7.
- **Alert icon stack** — pressure, temperature, fire, radiation, hunger/thirst, restrained, pulling, etc. This is one of SS13's cleanest systems: glanceable, only shows what's active, doesn't need a redesign — just a restyle.
- **Two-hand item juggling** — both hand slots stay. It's core tool-use gameplay, not a legacy artifact.
- **Per-limb damage as a data model** — the backend concept of tracking brute/burn/toxin/oxy damage per body part doesn't change. Only how the player perceives it changes (see §5).
- **Radial menu as the interaction surface** — this HUD is the canvas the radial and the diagnostic device screens render on top of.

## 3. What's being cut, and why

- **The targeting doll.** It exists because a 2D sprite can't be aimed at directly — clicking a limb in the world isn't possible when there's no 3D geometry to click. In SS3D there is. Direct world-space aiming replaces it entirely (§6).
- **A permanent, always-visible damage panel.** Once damage shows on the character model and through screen-space feedback, a panel that duplicates that information earns its keep only as an on-demand readout, not a fixture.

## 4. HUD layout

| Zone | Contents | Always visible? |
|---|---|---|
| Top-right | Alert icon stack (§9) | Only active alerts |
| Top-center | Station announcements (`comms.md` §8) and the action feed: what people around you just did, and why something you tried didn't work (`action-messages.md` §5) | Only while there are lines; the feed moves down while an announcement shows |
| Center | Aim reticle + zone label (§6) | Only while a valid target is under the cursor |
| Right edge, middle | Chat column — OOC, LOOC, dead chat, admin, and the history of what you heard and saw done (`comms.md` §7, §9) | Empty when idle; lines appear and fade |
| Bottom-left | Comms feed, in-character only — see `comms.md` | Collapsed strip, expands on activity |
| Bottom-center | Hands + gear strip (§8) | Yes |
| Just above the hands | The disk pinpointer's arrow and distance | Only while you hold or wear one (owner, 2026-11-30 and 2026-12-20) |
| Top-left | Ability bar (§8a), with the EVA switches | Only while something grants you an ability |
| Right edge, lower | Vitals column — health, body, internals (§5), under the out-of-character column | Yes |
| Bottom-right | Intent module — one square showing help or harm, docked on the right edge (§7) | Yes |

Nothing else is persistent. **A machine's screen replaces the HUD while it's open.** Using an APC, an air alarm or a vending machine puts its diegetic screen at the center and hides this layout until you step away — there's nothing else you should be doing with your hands at that moment, and two layers of UI would just compete. The station stays visible around the screen, not darkened, and the screen can be dragged aside by its header (owner, 2026-12-28).

## 5. Vitals column — health, body, internals

Three icons down the right edge, under the out-of-character column and clear of the intent module, each half again a gear slot's size, always on (owner, 2026-12-14, after /tg/'s health, health doll and internals icons in `screen_gen.dmi`; its mood face is left out). They sit on the world with no panel behind them, only a faint dark glow. Pointed at, each names itself.

- **Health:** a heartbeat trace in the colour of your health band, with a bright pulse running along it once a beat. The bands are /tg/'s (`carbon.dm`): full; over 80, 60, 40, 20 and 0 % of max health; crit; dead. Health here is this body's damage summed as /tg/ sums its own, and crit and dead are the body's own states (`health.md` §7). The trace goes from green to red through them and its beat races in the two worst. Its words are /tg/'s too: 100 % only when full and nothing in between, so you read your health from the colour, not a number. In crit, CRIT. flashes on a plate over a flat bar with a red pulse running along it; dead, DEAD sits on a red plate over a grey bar.
- **Body:** the health scanner's doll, small, in /tg/'s doll colours: each part goes from blue when unhurt through lime, yellow, amber and orange to blinking red as its damage nears its limit. A lost part blinks grey, a disabled one is a red and grey checker, and dead the whole doll is grey. A wounded part's outline pulses red, as /tg/'s does. Clicking it checks you over (examine yourself, `examine.md` §2), as /tg/'s doll does.
- **Internals:** the mask and tank with the state's word: OFF, ON, and ON on red with an empty tank. Clicking it turns internals on or off. /tg/'s icon file draws the third state but its code never shows it; here it warns that you are breathing from nothing.

This replaces the earlier plan here, a top-left card of four damage bars that avoided a body diagram (owner, 2026-12-14).

**Screen-space feedback backs the column up:**

| Condition | Feedback |
|---|---|
| Low oxygen | Peripheral desaturation / cold tint |
| High brute/burn pain | Red screen-edge pulse, intensity scales with damage |
| On fire | Heat-shimmer distortion at screen edges |
| Critical / dying | Slow heartbeat audio (personal tier, `audio.md` §4) + a visual pulse synced to it |
| Injected with a medipen | A second and a half of split colours and blurred, dark edges (`chemistry.md` §9) |

This is diegetic in the same sense the hacking interface is diegetic — the player learns their own state the way they'd learn it in real life, by how things *feel*, with the panel as backup, not primary.

**On-demand detail:** examining yourself (`examine.md` §2) describes your condition in plain sentences — "your left arm is badly bruised", "you feel light-headed". A per-limb readout is a later pass (`health.md` §7).

**The body shows its damage too:** damage renders directly on the character model — visible wounds, blood, burns, a limp on a hurt leg — both to the player (via self-view/camera framing) and to anyone else looking at them. This is a genuine upgrade over the old system: a medic can eyeball someone's injuries at a glance without opening anything, which SS13's 2D sprites couldn't really do. The HUD doll is for your own body, which you mostly can't see.

## 6. Zone targeting — doll replacement, part 2

Direct world-space aiming: you point at the part of the body you mean, and that's the zone.

**Zone set — trimmed from SS13's roughly eleven click-zones to seven:** head, chest, l_arm, r_arm, l_leg, r_leg, groin. Hand- and foot-specific effects (disarm, drop item, trip) move into the arm/leg zone's effect table instead of needing pixel-precise hits on a hand or foot — that precision made sense on a static 2D doll with generous click targets; it's punishing to demand in fast, camera-relative 3D combat.

**Reticle behavior:** the crosshair shows a small zone-label chip when hovering a valid limb on a targetable character (e.g. "chest"), confirming the target before it's committed. That's the same "know what you're about to hit" value the old doll gave, just resolved in the world instead of a side panel. Applies uniformly to ranged and melee — melee reads the same hover-and-confirm at contact range. Harm shows the chip as well as Help (owner, 2026-12-23).

**Zone selection works in every intent**, not just harm. Bandaging a leg, splinting an arm or injecting a shoulder is a help-intent action that needs a zone just as much as a punch does — SS13's body doll selects a zone whatever your intent is, and this keeps that.

**Self-targeting:** medical self-care reuses the same reticle system aimed at your own model (self-view / look-down), rather than reviving a doll just for that one case.

**The pointer says what a click will do** (owner requests, 2026-12-05 to 2026-12-08). Away from a reticle, the in-round pointer is a small game cursor rather than the bare OS arrow: an open hand over what a plain click picks up, a closed hand where Ctrl+click would drag, a pressing finger over what a click operates (a panel, a door, a locker, a switch), a wrench where the held tool would do its work, and a placing cross where the held item would be put down, where a throw or an aimed drop will land, or where a click would place what you drag. When the click is sent, the cursor confirms it for a fraction of a second: the closed hand shakes on a grab, the cross presses in on a placing, the finger jabs on a use, the wrench twists on tool work. In harm the pointer is a small crosshair, red when nothing in hand aims and light with a gun; help with a treatment item keeps the zone brackets. A 2D sprite under the mouse shows what it is; in 3D the cursor carries that instead, so what a click will do stays readable (`vision.md` §3).

## 7. Intent & combat verbs

SS13's four-way intent selector (help / harm / disarm / grab) collapses to a two-state help/harm toggle, and disarm becomes a shove on its own key, in either intent, instead of a menu. On screen the toggle is one square showing the intent there is, an open palm on green or a fist on red, docked on the screen's right edge like the OOC tab so it comes in from outside the screen, and a change morphs one icon into the other (owner, 2026-12-15). Grab isn't an intent either: it is what a drag of a person tightens into (below):

| Input | Result |
|---|---|
| Plain click | Resolves per current intent (help = gentle/non-damaging, harm = attack) |
| Tap 2 | Flips persistent help/harm state |
| F | Shove what is under the cursor: a person, a loose item or unbolted furniture |
| Alt + click | Open the container under the cursor, in the world or in an inventory slot; again closes it |
| Ctrl + click | Drag the body or object under the cursor. Ctrl + click again lets go, except on the person you drag, whom it takes into a hold, and then, in harm, a choke |
| Click the floor next to you while dragging, in help | Put what you drag on that tile, round you if it's on your other side; the drag goes on |
| Middle click | Point at the spot under the cursor, in help or harm |
| Tap R, then click | Throw the active hand's item at the clicked point, or, in harm with that hand empty, the person you hold |
| Tap R with an empty hand | Ready to catch: the next item that flies at you from ahead lands in that hand (`combat.md` §3) |
| Y / U / I | Put on what you hold / belt: stow it or take the last thing out / the same for the backpack (`inventory-storage.md` §9) |
| Hold right mouse, with a gun wielded | Aim: the gun is raised and fires, in harm, for as long as it's held; letting go lowers it and returns to help, unless harm was already on |
| Hold right mouse, in help with no gun wielded | Look at the spot under the cursor for as long as it's held; let go on a verb of the interaction menu to run it |

A plain click never starts a drag, on a body, furniture or an item; only Ctrl + click and the radial menu's Drag do (owner, 2026-12-14). Ctrl + click drags because that is SS13's pull: a ctrl-click pulls any body or unanchored object, so it reuses existing muscle memory rather than teaching a new one (owner request 2026-12-04). Shift is not an intent modifier: it's examine (`examine.md` §4).

**A click on the floor places what you drag** (owner requests 2026-12-12). While you drag something, a plain click in help with an empty hand on the floor of your own tile, or one of the eight around it, puts what you drag on the middle of the clicked tile, and you keep dragging it. If it's on your other side, it goes round you by whichever side is free, so it can be put behind you in one click (owner, 2026-12-12). It can't get past you in a corridor one tile wide. This is SS13's `Move_Pulled`, which runs when you click a turf while pulling, so a body or a crate can be set exactly where it should go. SS13 moves the pulled thing one tile toward the click, which is enough there because a pulled thing always stands next to you; here it trails further behind on its rope, so it goes all the way to the clicked tile. The hand pushes it there open, as a shove does. A body or a piece of furniture can't be put on the tile you stand on, as SS13 refuses a dense pulled thing there; a loose item can. Nothing goes onto a tile taken by a wall, a closed door or furniture. A click on something with a verb of its own (an item to pick up, a door to open) still does that. In harm a click swings instead. SS13 also puts a pulled object onto a table you click and lets go; that isn't in this pass.

**Furniture you drag comes the way you walked** (owner request 2026-12-23). Round a corner it follows your path instead of being pulled straight into the wall, and a long piece on wheels, such as the janitorial cart, curves round after you and keeps its ends out of walls and doors. An end may still brush a corner for a moment, and in a corner too tight for its length it squeezes through with its ends in the walls, so it doesn't jam there. SS13 needs no such rule: a pulled thing there steps onto the tile you left.

**Furniture passes over low fittings** (owner request 2026-12-28, for canisters and their ports). Dragged or shoved, furniture of any kind goes over a fixed thing no higher than a body steps over (0.3 m): a connector port, a pump, a valve, a low filter or mixer. On /tg/ these aren't dense either. Anything taller, and anything that can itself be moved, still stops it. Only a canister on a connector port stands on top (`atmospherics.md` §6); other furniture over a fitting stands on the floor with the fitting inside it.

**Shove is F, in help or harm** (owner request 2026-12-12). /tg/station folded its disarm intent into the shove, a right click in combat mode; here F always shoves, so a shove never waits on the toggle (owner, 2026-12-12). The hand pushes open, not as a fist. F shoves whatever is under the cursor within arm's reach, and costs the same short recovery as a swing (`combat.md` §2), which keeps it from being spammed. The toggle moved from F to 2 to make room, and holding the shove on a key rather than a chorded click keeps the mouse free for aiming. What a shove does follows /tg/'s `disarm`:

- **A person** is pushed about a tile away. Pushed into a wall, a closed door, a locker or another person within that tile, they fall instead, for about two seconds (`combat.md` §5). Pushed into an open locker, they go in it and the door shuts (`inventory-storage.md` §8). Someone already on the floor is pushed along and drops what is in their active hand. You can't shove from the floor, someone seated, or someone being dragged.
- **A loose item** is knocked away, lighter ones further. None is exempt: one too heavy just barely moves (owner, 2026-12-25). Only one fixed in place, such as an armed charge on a wall, stays put.
- **Unbolted furniture** (a locker, a crate) slides about a tile and stops at a wall. Bolted furniture doesn't move.

/tg/ only shoves mobs: an object is pushed there by walking into it. Shoving items and furniture is the owner's addition, so one key means "push that" whatever it is. A staggered target dropping its gun to a shove, as in /tg/, is not in this pass.

**Climbing furniture is in the right-click menu** (owner, 2026-12-29). **Climb onto**, on a table next to you, puts you on top of it, as dragging yourself onto one does on /tg/ (`code/datums/elements/climbable.dm`). It has no key and never answers a plain click, so nobody ends up on a table by accident.

- **It takes 2 seconds, and 2 more to get your balance** on top, when you can't walk or use your hands. Both are /tg/'s. Everyone nearby sees you do it and reads a line. Walking off, getting hurt, being knocked down or letting go of what you hold stops it.
- **One person at a time climbs a table.** The next can start once the first has their balance, so a crowd goes up one by one or by the next table. /tg/ lets several climb at once.
- **You have to be on your feet,** not floating, and neither dragging, dragged nor carrying a machine. Full hands don't matter. In handcuffs it takes twice as long.
- **Up there you move as on the floor:** walk, run, fight, cross to the next table, and step off any edge unhurt. A machine on the table leaves no room to climb it; loose items do. A glass pane along an edge is in the way: you climb by a side that is open.
- **A shove halfway up always floors you** (`combat.md` §5). A glass table breaks under you.
- **Tables only so far:** steel, wood, poker and glass. Never gas canisters, though /tg/ allows them (owner, 2026-12-29).

**A grab is a drag that tightens; handcuffs are what lasts** (owner, 2026-12-29; it replaces "no grab verb"). As on /tg/station, where the pull is the grab's first stage (`grabbedby`, `grippedby`), Ctrl + click on the person you already drag takes a firmer grip. This doc used to leave the grab out because SS13 stacks hidden states on one input. In 3D no stage is hidden: each is its own pose of both bodies, and everyone near reads a line when it changes.

| Stage | How you get there | What it does | How they get out |
|---|---|---|---|
| **Drag** | Ctrl + click, help or harm | They trail behind you, their hands their own | Walk away |
| **Hold** | Ctrl + click them again, help or harm; about half a second | Pulled in close, an arm round them. They can't walk off, and their hands do nothing, though they keep what they hold. You walk at about 60% of your pace | Resist (C) for about 3 seconds |
| **Choke** | Ctrl + click them again, in harm; 3 seconds standing still | Your arm round their neck: they can't breathe (`health.md` §2). You walk at about 30% of your pace | Resist (C) for about 10 seconds |

- **Only the choke needs harm.** A hold hurts nobody, so an officer can walk a suspect along and a doctor can steady a patient in help. /tg/ draws the same line: a pacifist there can take an aggressive grab but no tighter one. In help, Ctrl + click on someone you hold does nothing, so forgetting the toggle never drops a prisoner. Going back to help while choking eases it to a hold.
- **Letting go** is Ctrl + click anywhere but on them, or the Drop key on the holding hand, at any stage. Objects and items have no second stage, so Ctrl + click on what you drag still lets go of those.
- **It takes one hand.** The other is free, to cuff the person you hold or keep a gun on them.
- **Getting out is work, not a roll.** /tg/ rolls 60% every two seconds, divided by the stage. Here resisting takes a set time that comes to about the same, shown to both of you, and it wears the resister's stamina (`stamina.md`). Someone exhausted takes twice as long. Someone cuffed, stunned or limp can't, and C works at the cuffs instead when there are any. So a choke rarely works alone on someone fresh; it finishes someone tired, stunned or cuffed.
- **Others can break it.** A shove (F) on the holder loosens a hold or choke to a drag, as a shove does on /tg/, and knocking the holder down ends it.
- **Anyone can be held,** standing, Downed or limp. A limp body is held under the arms. Someone choked until they pass out stays in the choke until you let go or ease off.
- **Throwing them.** With a hold or a choke, in harm and with the active hand empty, R and a click throw them about three metres, a little further out of a choke, and they land knocked down (`combat.md` §5).
- **Slamming them on a table.** With a hold or a choke, in harm and with the active hand empty, a click on a table next to you puts them on it hard (`combat.md` §5).
- The held player sees a **Held** or **Choked** alert (§9) that names the resist key.

**One resist key** (C; /tg/'s B opens the build menu here). It does whichever of these is most urgent: rolls out a fire you are burning with (`combat.md` §3), works at your cuffs, gets you out of a hold, opens or forces the door of a locker you are shut in (`inventory-storage.md` §8), or gets you up from a seat, which holding run does too. Like the run key it leaves you on a vehicle until that has stopped (`cleaning.md` §4a).

The other two ways to move and stop someone are unchanged:

- **Moving someone is a drag** (Ctrl + click) — the same drag that moves a crate, a locker or any loose item, offered on any body (`health.md` §4). A loose item trails behind on its rope under physics, as SS13 lets you pull any unanchored object. A drag starts on what is in front of you, within about 60° of where you face, or on anything within 1.2 m whatever the facing, the same for bodies and furniture (owner hand test 2026-12-05); SS13 pulls from any adjacent tile. A conscious, standing person breaks free just by moving away; a cuffed one can't.
- **Restraining someone is handcuffs.** Handcuffs (or cable restraints, the improvised version) are an item used on a person. Cuffing takes a few seconds of standing next to them, so a suspect on their feet can step away and cancel it; a stunned, knocked-down or Downed one can't (`combat.md` §5). Once cuffed:
  - **No hands.** They can't hold, use, pick up or fire anything, and what they held when cuffed drops. They can still walk, talk and use the radio.
  - **Everyone can see it.** The cuffs are drawn on their wrists, holding the hands together behind the back, so a prisoner reads as one from across the room. Their examine reads "is handcuffed" (`examine.md` §5).
  - **Others take from them easily** (`inventory-storage.md` §9).
  - **They can break free over time.** Struggling against the cuffs means standing still for a long stretch, about a minute for handcuffs and half that for cable restraints, and moving cancels it. The resist key (C; /tg/'s B opens the build menu here) starts it, and so does "Struggle free" on your own body's menu. Everyone nearby sees them working at it, so a guard has time to notice. Breaking free removes the cuffs; cable restraints snap and are gone.
  - **Anyone can uncuff them** with a few seconds' work, the same as taking any other worn item. It is on the prisoner's right-click menu, not a plain click, which searches them.
  - The **Restrained** alert (§9) shows for as long as they're cuffed.

Handcuffs are for keeping someone; a hold lasts only as long as you stand there with a hand on them. No hidden state changes what a click means: a click with cuffs in hand cuffs, and a grip only tightens on a second Ctrl + click on the same person.

**Harm doesn't turn or slow you** (owner, 2026-12-25; it replaces the choice of 2026-12-08, when Harm faced the cursor and slowed the walk). You face where you go at your everyday speed, and a click turns you to what you clicked for half a second (`combat.md` §2). An aimed gun and an armed throw still face the cursor.

**Aiming a gun is a hold** (owner request 2026-12-04). With a gun wielded, holding the right mouse button switches to harm for as long as it's held, and letting go switches back to help; a quick right click still opens the interaction menu. It moves the same help/harm state the toggle does rather than adding a third. With harm already on, the hold only raises the gun, and letting go lowers it and keeps harm. The raised gun, the aim reticle and firing follow the hold itself: in harm, an unaimed gun is carried and a click swings it like any held item, and only an aimed one fires (owner, 2026-12-08; `combat.md` §3). SS13 has no equivalent, since its combat mode is only a toggle: this is a shooter's aim button on top of that toggle, for the moment a gun comes out.

**Looking is the same hold without a gun** (owner request 2026-12-05). In help, with no gun wielded, holding the right mouse button turns your character's head toward the spot under the cursor, and the torso part of the way, until you let go. Everyone who can see you sees where you look. A quick right click is still only the interaction menu, which then waits for a left click. The menu is up during the hold too, and letting go on one of its verbs runs it, so a verb takes one press instead of two clicks; letting go anywhere else runs nothing (owner, 2026-12-25). The menu appears, lights a verb and goes at once, with no animation (owner, 2026-12-25). When the cursor goes far round to one side, the whole body turns after it, but only while you stand still with nothing else to face: walking, you face where you go, and kneeling or working on something, you stay turned to your work. Switching to harm or being knocked down ends the look. A lit flashlight in hand shines at the same spot (`rendering-lighting.md` §3). SS13 has no equivalent, since a sprite only faces one of four ways. In 3D, where someone is looking is something others can read at a glance (`vision.md` §3), so it should be theirs to choose without taking a step.

**Throw is a mode, not a chord.** R arms a throw; the next click throws the active hand's item at the point under the cursor, in help or harm alike, and the mode ends. A click with an empty hand or Esc ends it too. It's a toggle rather than a held modifier because aiming a throw takes a moment of looking: holding a key while you pick a spot is a worse hand position than tapping once. While armed, the character shows the throw, and the screen draws nothing for it: no arc, ring or badge (owner, 2026-11-30). The body turns to the cursor and cocks the arm for the throw it would make there, low for a near target, overhand for a far one, and further back the further the cursor. If the item can't be thrown, the body doesn't ready. Same SS13 lineage as the other verbs (SS13's throw toggle), minus its silent "the next click might be a throw" state, since the raised arm shows the whole time the mode is live.

**The held keys can be rebound** (owner, 2026-12-23, from a Steam Deck test). Shift for examine, Ctrl for drag, Alt for opening a container and the middle button for pointing are defaults, not fixed keys: a Deck or a small keyboard may not have them in reach. Left and right click stay fixed. On a gamepad the right stick turns the camera.

**Pointing is a middle click** (owner request 2026-12-05). In help or harm alike, a middle click that doesn't move the mouse points the active hand's finger at the spot under the cursor, and everyone who can see you is told what it is (`action-messages.md` §2); a middle-button drag still turns the camera. The point lasts up to five seconds and ends early when you move, switch hands, or the hand is needed for something else. An arm that can't point (hurt, busy dragging, reaching, swinging or throwing, aiming a gun in harm, or holding something that takes both hands) stays down, and the others are still told; /tg/ likewise lets a restrained or armless body point. A spot more than 20 m away is pointed at, but the line names nothing there, and neither does a spot out of your sight (`fov.md` §6), since /tg/ names only what is in view. You can point at what someone holds, and at yourself. Harm used to rule pointing out because the arms are in the combat stance; the owner asked for it there too (2026-12-10), as /tg/ points whatever the combat mode, so an attack takes the arm back instead. SS13 points with shift + middle click or the Point To verb; here it is the plain middle click by default.

**The cost is discoverability, and it needs a mitigation.** A four-icon selector is self-documenting — every option is visible, every time. A toggle plus invisible modifiers is faster but only for players who already know the modifiers exist, which is exactly the kind of thing that ends up wiki-only knowledge in SS13. The intent toggle itself is two icons, an open palm for help and a fist for harm, with the chosen side lit green or red, and no key labels beside it (owner, 2026-12-12). The keys are taught elsewhere: the Controls settings tab lists each one with a short line on what it does.

## 8. Hands & gear strip

Previously left out of scope on the interaction-menu pass; covered here.

- Bottom-center: two hand slots, unchanged from SS13's swap convention. Active hand gets a distinct border, with a faint ring just outside it that is always on (owner, 2026-12-15). Every slot, here and in every container, has a soft dark shadow under its line and its item, for contrast over the world (owner, 2026-12-15; a third lighter, 2026-12-16). The hands themselves are the strip's centre: belt, ID and back hang off their left and the two pockets off their right, so neither moves the hands off the middle of the screen (owner, 2026-12-11 and 2026-12-14). Each hand is a wide slot marked L or R in its inner top corner. Clicking the other hand makes it the active one; with something in both hands, it uses the active hand's item on that one instead, as SS13 does. Clicking the active hand uses what it holds.
- A slim gear strip beside the hands: belt, ID, two pockets, back — icon-only, click to open that slot's contents. Belt, ID and back sit left of the hands, the two pockets side by side right of them. The empty ID slot shows a card turned 45° left. Each pocket is /tg/'s: it holds one small item, which shows in it like the belt's; a click equips or unequips against the active hand, and there is no pocket panel. A pocket looks and works like the other slots, frame and all, and like the belt takes nothing without a jumpsuit worn (owner, 2026-12-25; it was a bare glyph from 2026-12-16). The ID slot holds either a bare ID or a PDA with the ID inside it; there's no separate PDA slot (`id-access.md` §3). The full storage panel is `inventory-storage.md` §6.
- Everything else you wear sits in its own grid, which the Expand toggle folds away or opens. Its slots work like the strip's: a click equips from, or unequips into, the active hand.
- Slots show no names by themselves, and neither do the ability slots (§8a) or the equipment Expand toggle. Holding Shift, the examine key, shows the name of the one under the pointer, or of the item in a slot (owner, 2026-12-15). For an item, its examine panel says it (`examine.md` §4).
- Drag-and-drop between hands, gear strip, open storage panels and the world is one consistent drag language. While an item is dragged, every slot that can't take it is red (owner, 2026-12-25). Only the item's icon follows the pointer, with no slot around it (owner, 2026-12-15).
- **An item's menu opens over its slot** (owner requests 2026-12-14). A right click on an item in your inventory (in a hand, a gear or equipment slot, or an open storage panel) lists what it can do in a row just above that slot: for the held item what you can do with it and its own verbs, as a right click in the world lists them (a gun's two-hand grip, fire mode and reload; owner, 2026-12-14), less Drop, which needs a spot on the floor; for anything else what the held item can do with it, each an icon over its name, the one under the pointer lit, and a small caret pointing down at the slot. It behaves as the radial does: a left click picks a verb, or a held right button let go on it, and a click off the row or a second right click closes it. A right click on something in the world still opens the radial; on the item in your own character's hand, the radial lists what its hand slot would (owner, 2026-12-25). This is BYOND's right-click verb list for something you carry, kept beside the slot it sits in instead of at the pointer, since the item is right there; the use key (E) still runs the held item's first verb, as SS13's Z runs `attack_self`.
- **Item icons read like SS13's sprites.** An item's icon shows the whole item, centred and filling its slot, so a glance at the hands or gear strip tells you what you're holding as SS13's 32 px sprite does. The default is a flat orthographic view of the item at rest. An item may be framed on its own: turned to the side that identifies it, zoomed and moved to fill the slot, or seen through a perspective lens when foreshortening makes it easier to recognise. Small or oddly shaped things, such as body parts and organs, need this most, because a fit to their whole bounds leaves them tiny and off-centre (`vision.md` §3: 3D must not make an item harder to read than the 2D original).

## 8a. Ability bar

An ability is a verb the thing you control grants you: a ghost's jump to a player, follow and darkness (`observer.md` §3), and the living's gear switches (internals, magboots, suit helmet, suit jetpack, helmet lamp; `armor.md` §6), and the switches of gear you wear or carry on you, such as the T-ray scanner (`fov.md` §6b; meson goggles have no switch, they are on while worn), there while it is worn, held, pocketed or on your belt, and locked while your arms can't work it (/tg/ `code/datums/actions/item_action.dm` `check_flags`); later an antagonist's power or a borg module. **Every ability goes on one bar**, never a one-off button of its own, drawn in the UI bible's look (owner, 2026-12-07: "any kind of ability requires some kind of re-usable ability bar"). /tg/station does the same with its action buttons (`code/datums/actions/action.dm`) and the ghost's button row (`code/_onclick/hud/ghost.dm`).

- **One bar for the living and the ghost alike, in the top-left corner,** where /tg/ keeps its action buttons (owner, 2026-12-16: "yes lets move them there"; it was bottom-centre, beside the hands). Slots sit in the order they were granted. What a panel ability opens, such as the ghost's jump list, sits under the bar.
- **Hidden when empty** (§1 rule 3). A slot shows the ability's icon and its key, with no line around it (owner, 2026-12-16). Its name shows under it only while you point at it with Shift held, for the living and a ghost alike, like the inventory slots' names (owner, 2026-12-16: "make the ability names show only while Shift is held").
- **States:** a switch, an item you turn on, is green while on (owner, 2026-12-16: "if the item is an item you activate make the background green when on"); a panel ability is a light fill while its panel is open. Either fades while the body can't use it (its arms are out), and then a press does nothing. An ability with more than two steps, such as a ghost's Hide ghosts, says which one it is at after its name.
- **A key of its own** works beside the slot's and is the one printed: *Toggle Internals* (N) and *Toggle Magboots* (G). The vitals column's internals icon still turns internals on and off. The suit's jetpack and the helmet's lamp have no key of their own: the slot's key does it.
- **Keys are per slot**, *Ability 1–9*, rebindable, as SS14's hotbar does (`Resources/keybinds.yml` `Hotbar1`–`Hotbar9`). They do nothing while you type. The defaults are the digits, except that 1 and 3 belong to the alternative camera controls' quarter turns and 2 to the intent toggle (§7): slot 1, where the ghost's jump sits, is on J, and slots 2 and 3 have no key until the player binds one (owner, 2026-12-09 and 2026-12-12). Turning the alternative camera controls off does not give the digits back: 1 and 3 then do nothing, slot 1 stays on J and slot 3 stays unbound.

## 9. Alerts

Top-right icon stack, 20 px from the top like the HUD's other edges (owner, 2026-12-16; it was 48). Restyled only — same underlying set as SS13 (pressure, temperature, fire, radiation, hunger/thirst, pulling, restrained, held or choked (§7), and on fire yourself, which names the resist key while it would roll the fire out), plus the acute health alerts **Bleeding**, **Shock** and **Cardiac arrest** (`health.md` §7), **Knocked down** (`combat.md` §5), and two for a suited player: a **seal breach** and a **low tank** (`armor.md` §3). Icons are hidden, not grayed out, when inactive, so the stack is empty on a healthy, unencumbered character and only fills in with what's actually true.

**Two severities.** An alert can be a **warning** (act soon — light bleeding, pressure dropping) or **critical** (act now — heavy bleeding, a stopped heart, vacuum). The colour says which, so the stack reads at a glance without opening anything. Hunger alone has an orange step between them, and a green one that is no danger and makes no sound: too full to eat (`hunger.md` §5).

**A bite is the exception.** It is something that happened, not something still true: a red teeth chip pulses, fades out within a few seconds, and makes no alert sound (`npcs.md` §5). Hovering it says what bit you.

**The emergency shuttle's countdown sits here too**, though it is the round's and not the body's: when it docks, when it leaves, when it reaches CentCom. Everyone in the round sees it, ghosts as well (`round-end.md` §3).

## 10. Comms

Comms grew into its own system — local speech bubbles, distance/occlusion, crowd handling, radio and other non-positional channels, whisper/shout/announcement behavior, message composition, and the history log. It's spun out into its own document: `comms.md`. This doc keeps only what the main HUD needs to know: the feed's corner in §4.

## 11. Integration notes

| HUD element | Touches existing system |
|---|---|
| Vitals column (health band, body doll), on-demand readout | Per-limb damage model (unchanged data layer) |
| Zone targeting | Combat/medical damage application, character skeleton/rig |
| Hands, gear strip | `inventory-storage.md` §3, §6 |
| Intent module | Click-resolution logic (what a plain click and each modifier+click does) |
| Alerts | Atmospherics, hunger (`hunger.md` §5), thirst, restraint state |
| Comms | See `comms.md` for full integration notes |

## 12. Worked example — taking a hit and calling for help

| Step | What happens | HUD state |
|---|---|---|
| 1 | Player is set to help when the attacker rushes in armed | Taps 2 (the toggle lights the fist) and presses F on the attacker: a shove, which floors them against the wall behind |
| 2 | Attacker aims at player mid-melee | Attacker's reticle shows zone chip "l_arm" on hover |
| 3 | Hit connects | Player's screen edge pulses red once; wound appears on the arm model |
| 4 | Bleeding starts | "Bleeding" alert chip lights up top-right |
| 5 | Player checks severity | Examines themselves: "your left arm is bleeding badly" |
| 6 | Player calls for a medic | Switches the chat to the medical radio channel and asks for help (`comms.md` §5) |

## 13. Out of scope for this pass

- The storage panel itself — `inventory-storage.md` §6
- The ghost's screen — `observer.md` §3
- A per-limb self-readout (sentences only in this pass)
- Settings/options menus


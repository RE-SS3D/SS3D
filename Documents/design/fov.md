# Field of view — design document

> Status: active

Defines field of view: what your character can see right now, what the rest of the station looks like on screen while they can't see it, and the one line of sight that the rest of the game asks. `examine.md` §2, `action-messages.md` (public lines), `combat.md` §3 and `comms.md` §3 each assume there is a line of sight; this doc says what it is for sight and how it looks. It serves pillar 3 (what you can't see can hide an antagonist) and pillar 6 (line of sight is one of the things 3D has to earn, `vision.md` §3).

## 1. Design philosophy

SS13 and SS14 hide everything your character can't see behind solid black, and remember nothing. You stand at a closed airlock and know nothing about the room behind it until it opens. On a station where airlocks are airtight, that is the right feeling: every closed door is a question, and opening one is a small risk. This doc keeps it.

What 3D changes is the camera. In SS13 the camera looks straight down, so black tiles line up with the walls that cause them. Here the camera looks down at an angle, turns, and can look past a corner your character can't see round. Sight still comes from the character, never the camera, so the black has to read as "behind that wall", not as a shadow floating in the room.

3D also changes how busy the edge of sight looks. /tg/ works sight out tile by tile, and so does this. Where that would make black shapes sweep across the screen as you walk, this view forgives a little instead (§2, §3): you shouldn't notice the field of view working.

Four rules follow:

1. **You see what your eyes reach now.** Nothing is remembered; a room you walked out of goes black behind you (§3).
2. **Hidden is black, never dim.** Out of sight shows nothing at all, not a darkened view of the layout (§3). Meson goggles are the one exception: they draw walls and floors as a scanner picture (§6a). A T-ray scanner adds what lies under floors you can already see (§6b).
3. **People and things are shown whole or not at all.** Nobody is drawn cut in half by the edge of sight (§4).
4. **Nothing hidden leaks.** Apart from the sliver a rounded corner shows and the moment a fade takes (§3), a shadow or a far-side poster never gives away what's out of sight (§3, §4).

## 2. What blocks sight

Sight is all around you, not a cone in front of you, and it runs level across the station's single plane (`vision.md` §3). It is worked out tile by tile, as /tg/'s view is.

| Blocks sight | Doesn't block sight |
|---|---|
| Walls, including a plated girder (`construction.md` §6); /tg/ `turf/closed` | Windows and glass airlocks, shut or open (`construction.md` §7); /tg/ `structure/window`, `machinery/door/airlock/glass` |
| Shut solid doors and airlocks, whatever your access; /tg/ `machinery/door` | Open doors and airlocks, within the reach below |
| A shut solid firelock | An open firelock: it is sunk in the floor (`atmospherics.md` §5) |
| | A bare girder (`construction.md` §6) |
| | Furniture, machines, lockers, crates and people, however tall |

**You see a little round corners.** A tile is in sight when any floor within two tiles of yours that you could walk to has a straight line to it. From one point, every doorway and corner threw long black wedges that swung with each step. A departure from /tg/.

**An open door shows the whole room.** When an open door is in sight within six tiles, the room behind it shows whole, as far as ten tiles from the door, and stays shown until you are nine tiles away. Further off, the door shows nothing beyond it. A line through a doorway drew a wedge that swept the room as you walked past. A departure from /tg/, where an open door is a gap like any other.

**Glass is looked through in a line**, at any distance, and shows no room whole: you see what stands straight beyond the pane. An open glass airlock is both a door and glass: you look through it at any distance, and near it the room shows whole.

Furniture never blocks sight: the station reads as rooms and walls, and a vending machine is something you see past. It can still be cover against a shot (§8), but it never muffles a voice (`comms.md` §3).

How far you can see, and the reaches above (two, six, nine and ten tiles), are balancing, not design. It must be far enough that a lit corridor never ends on screen before it ends in the station.

## 3. What hidden looks like

**Solid black.** Everything out of sight is fully black: floor, walls, furniture, whatever is lying there. There is no dimmed layout, no outline, no memory of what was there.

**Space stays visible.** The stars and the void beyond the hull are never hidden; there is nothing to learn from them. Anything out there, a body, debris or an operative on a spacewalk, follows §4.

**A wall is seen from its near side.** A wall is cut down the middle: each face shows with the floor in front of it, and the far half is black. With the camera tilted, a whole wall shows its far face and top against a room you can't see, and reads as seeing into it. A departure from /tg/, which draws the whole wall tile.

**Edges are rounded and soft.** The corners of what you see are rounded, so it reads as one shape and not as a stair of tiles. Rounding can show a sliver of floor past a corner.

**Changes fade where they are.** What comes into sight fades up in a fifth of a second, and what goes out fades down in about a third. No edge slides across the floor: an edge that moves is something you watch.

**Darkness is a different thing.** A room in sight with its power out is dark in the way `rendering-lighting.md` §4 describes: a flashlight finds shapes in it. A room out of sight is black whatever its lighting. Dark tells you something about the room; black tells you that you can't see it.

## 4. People, things and what they give away

**Whole or not at all.** A person, an item or anything else that moves is shown, whole, when the tile they stand on is in sight, and not at all otherwise. A shoulder past a door jamb is not enough, because sight is by tile. One that leaves sight stays drawn until the floor under it has faded, so nobody blinks out on a lit floor.

**Wall-mounted things belong to the floor in front of them.** A poster, an APC, an air alarm, a light fixture: you see it when you can see the spot you would stand on to use it. The poster on the far side of a wall you can see stays hidden.

**Hidden people cast no visible shadow.** A shadow falling into view would show where they are.

**Light still travels.** A flashlight beam, a fire or a sparking machine round the corner still lights the floor you can see. The source stays hidden, but the light is honest information: someone is coming with a torch. Sound already reaches past sight the same way (`action-messages.md`, sound lines).

## 5. Sight comes from the eyes, not the camera

The camera is free to turn and zoom, and its angle changes with the zoom; sight isn't. What's round the corner stays black even when the camera can see round it. The black lies on the station's floor and walls, so turning the camera moves nothing in it.

Ghosts see everything (`observer.md` §2), and authoring the station shows everything (`creative-mode.md`); neither has a field of view.

## 6. One line of sight

The game decides with the same line it draws. What isn't in sight can't be examined (`examine.md` §2), isn't named when you point at it (`main-hud.md` §7), doesn't give you its public action line (`action-messages.md`), and isn't something you saw happen.

A room shown whole through an open door is in sight: you can examine what is in it. The rule is by tile. The picture rounds corners and fades, so it can show a sliver, or someone leaving, a moment past what the rule allows; nothing can be done to what the rule calls out of sight.

## 6a. Meson vision

Meson goggles let an engineer read the station's layout through walls, as /tg/'s optical meson scanner does (`code/modules/clothing/glasses/_glasses.dm` `/obj/item/clothing/glasses/meson`; `TRAIT_MESON_VISION` gives `SEE_TURFS` in `code/modules/mob/living/living.dm` `update_sight`). They are the one exception to §3's "hidden is black".

- **What shows: walls and floors only.** Out of sight, within seven tiles of your eyes, walls (including a plated girder) and floors show, and so does the plating where a floor tile is gone. The floor of a doorway or a window tile shows; the door, the pane and the frame don't. Nothing else does: furniture, machines, wall mounts, pipes and cable, people and items stay black. This is /tg/'s rule: `SEE_TURFS` shows turfs, not objects, and an airlock or a window is an object standing on a floor turf. So mesons never tell you whether a hidden door is open, or where a locker or a person is.
- **It reads as a scanner, not as sight.** What mesons show out of sight is drawn as a dim, unlit green picture: the shape of each surface, a faint tile grid on the floors and lines along the edges, with none of the room's own colour, light, gas or fire. Where your real sight ends, sight fades into the scanner picture instead of into black. Black still means you can't see it. Green means the goggles know the station is built there.
- **Seven tiles, whatever the zoom.** /tg/'s view is fifteen tiles across (`code/__DEFINES/hud.dm` `SQUARE_VIEWPORT_SIZE`). The picture fades out over the last tile and is black beyond it, even when the camera shows further.
- **The rest of the screen.** While you wear mesons, the world takes a faint green tint (/tg/'s lens colour, `wearable_client_colour`). Rooms in sight are lifted a little out of the dark, as /tg/'s `LIGHTING_CUTOFF_REAL_LOW` does (`rendering-lighting.md` §4). The HUD is not tinted.
- **Still out of sight.** A wall you see only through mesons is out of sight by §6: you can't examine it or point at it, and nothing that happens there gives you its public line. A departure from /tg/, where a turf you see with `SEE_TURFS` can be examined: the scanner picture is information about the station, not sight of it.
- **Always on while worn.** Mesons work whenever they are worn over your eyes, with no switch, as /tg/'s are (their `clothing_traits` apply while worn; owner, 2026-12-19: "Always on it is then"). Take them off to stop. Only the wearer sees a difference.
- **Not here:** /tg/'s supermatter madness immunity (SS3D's supermatter causes no hallucinations), night-vision mesons (a research item in /tg/), and /tg/'s engineering scanner goggles, which put mesons and a T-ray in one pair. The T-ray scanner (§6b) does the T-ray's job.

## 6b. T-ray scanner

The T-ray scanner shows the pipes, cable and disposal runs under an intact floor near you, so you find a cut run before you pry up tiles, as /tg/'s does (`code/game/objects/items/devices/scanners/t_scanner.dm` `/obj/item/t_scanner`, `t_ray_scan`).

- **What shows:** everything laid under the floor (cable, pipes, disposal) on the tiles within three tiles of you, counting diagonals (/tg/ `orange(3)`), seen through the floor as an x-ray: its real 3D shape in its own colours, a see-through body (/tg/ alpha 128) with glowing edges, fading out softly toward the edge of the three tiles rather than stopping at a tile line. What stands deeper in front of a run than the floor, such as a wall or a crate, still hides it. A run under a floor you can't see stays black: the scanner shows what is under the floor, not what is behind a wall. Meson goggles don't add to it.
- **It is a picture, not the thing.** You can't click, examine or work on a run you see only through the scanner; you still pry up the tile. /tg/'s scanner draws images, which can't be clicked either.
- **On while carried on you.** It works while switched on and held, in a pocket, on your belt or worn, not packed in a bag (/tg/ scans only from `loc`, the mob carrying it). Its switch is on the ability bar (`main-hud.md` §8a), and using it in hand switches it too (/tg/ `attack_self`). It starts off. Switching it makes a quiet scanner sound the people next to you hear (/tg/ `toggle_on`, `playsound`).
- **Steady, not pulsing.** /tg/ flashes the picture every couple of seconds as its scan repeats. Here it stays up while the scanner is on, since a flashing 3D overlay reads as a fault.

## 7. Worked examples

| Situation | What you see |
|---|---|
| You stand at a closed airlock you have no access to | The airlock, and black behind it. You learn what's there when it opens |
| The airlock opens within six tiles of you | The room behind it fades in, whole |
| You see an open airlock from further than nine tiles | The doorway, and black beyond it |
| You look through a window into the next room | What stands in line beyond the window, from any distance |
| You walk past an open firelock | Nothing changes: it is not a door to sight |
| An operative stands behind the jamb of an open door near you | The whole operative: the room shows whole, whichever corner they chose |
| The same operative shuts the door | The room fades to black, operative and all |
| A poster hangs on the far side of a wall you're looking at | Your half of the wall; not the poster |
| You turn or zoom the camera next to a corner | The black stays where it was on the floor and walls |
| Crew build a line of bare girders across a corridor | You see through them until they're plated (`construction.md` §6) |
| A room's door shuts behind you | It goes black; nothing is remembered |
| You hold a switched-on T-ray scanner over an intact floor | The cable and pipes under the three tiles around you, faint over the floor; you still need a crowbar to reach them |
| You wear mesons next to a shut airlock | The airlock in sight; behind it, the next room's walls and floor as a green scanner picture within seven tiles, with nobody in it and no machines |

## 8. Integration notes

- `vision.md` §3 — line of sight is one of the things 3D adds; this doc defines it for sight.
- `examine.md` §2 — examine targets only what's in sight, as defined here.
- `action-messages.md` — "anyone with line of sight" for public lines means in sight as defined here. Sound lines reach past it.
- `combat.md` §3 — "what you can't see, you can't hit" holds: sight is the most permissive of the three blockers. Furniture can be cover against a shot you can see past, and a closed door blocks both.
- `comms.md` §3 — what blocks sight blocks speech, and so does glass: you see through a window but hear only a muffled voice through it. Furniture blocks neither.
- `rendering-lighting.md` §4–§5 — darkness and light are separate from sight (§3, §4). Light round a corner shows; its source doesn't.
- `construction.md` §6–§7 — girder, plated girder and window sight rules are theirs; listed in §2.
- `observer.md` §2, `creative-mode.md` — no field of view for ghosts or authoring.
- `main-hud.md` §8a, `rendering-lighting.md` §4 — the T-ray scanner's switch is on the ability bar (§6b), and mesons lift the dark a little for their wearer (§6a).

## 9. Out of scope for this pass

- Remembering explored areas or last-seen states.
- A facing cone, peripheral vision or looking over your shoulder.
- Eyes and eyewear other than mesons (§6a): eye damage, night vision, x-ray, a welding mask narrowing the view. A flash (`health.md` §5a) and blurred vision (`health.md` §2) are drawn over the view and don't change what's in sight.
- Smoke, gas or fire blocking sight.
- Seeing through station cameras, an AI's view, or any remote viewpoint.
- Camera framing and tilt limits.

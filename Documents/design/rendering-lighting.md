# Rendering & Lighting — design document

> Status: active

What the station looks like and where its light comes from: the shading style, the kinds of light, what a room looks like when its power fails, shadows, post-processing, and the sky outside. Light comes from Area's power model (`area.md` §5).

## 1. Design philosophy

Same test this whole project keeps applying, aimed at rendering instead of UI or mechanics: is a piece of visual convention here because it's genuinely right for this game, or because it's a default inherited from a different kind of game? An outdoor-lit gradient sky with a directional "sun" as primary illumination is that second thing — it's the default for an open-world or outdoor game, and SS13 is neither. A space station has no sun. Every photon in it is either coming from a fixture someone installed and something is powering, a hazard that shouldn't exist, or a tool someone's carrying.

That has a direct mechanical consequence this doc treats as load-bearing, not aesthetic: **light should be scarce, authored, and power-dependent**, because the game already models it that way. Area already ties lighting to its APC (`area.md` §5, extended in §4 below) — "lighting going out when an area loses power is the same event, not two." If the renderer papers over a dead APC with ambient fallback fill, that mechanical beat gets visually undercut: sabotage a breaker, and the room should actually go dark, not just dim.

**Flat shading is a second reason the sun-and-sky default is wrong here.** Surfaces show their own flat colour times the light that reaches them, with no gloss doing extra work (§2). What gives a room shape is then the light itself, and a few authored fixtures with falloff supply that better than a diffuse ambient wash would.

Three rules fall out of this:

1. **No ambient fallback "sun."** Base light level is near zero by default. What a player sees, they see because something in the world is actually lit — a fixture, a tool, a fire. Outside the hull, the sky itself lights what is out in space (§9).
2. **Light sources map to something physical and powered**, the same "everything on screen maps to something physical" rule the hacking interface already established for its panels. A light exists because a fixture exists, on a circuit, on an Area's APC.
3. **Darkness is diegetic information, not an absence of information.** A dead or emergency-lit room is telling the player something (power's out, something's wrong) the same way a dark alert chip or a bleeding wound already do elsewhere in this project — it doesn't need a HUD icon layered on top to say "the power is out here," the room already says it.

## 2. Visual style & shading model

- **Low-poly geometry, smooth-shaded** — normals smoothed rather than faceted, which is most of what gives SS3D's models their soft, near-pastel read even before color grading touches anything.
- **Flat-lit, not banded** (owner, 2026-11-17). A surface is its own flat colour times the fixture light on it. The light wraps softly round the shape: no cel bands, no ramp, no shine on ordinary surfaces. A lit wall reads as its palette colour, as a sprite does in 2D SS13.
- **An open door is an empty doorway.** An airlock's leaves are drawn only inside their doorway: once open, the door reads as an empty frame, the way an open door reads in 2D SS13, not as a slab sticking through the wall beside it or showing through a window (vision §3). What can't be seen can't be hovered or clicked either: the hover outline and the click pick end at the doorway with the leaf, and so do damage marks and bullet holes on it.
- **URP, Forward+ render pipeline.** The practical payoff for this project specifically: Forward+ removes the old per-object light-count ceiling that made many-small-lights setups expensive. That's a direct fit for a station with dozens of rooms each carrying their own fixture(s), so no light has to be switched off to make room for another.

## 3. Light sources & hierarchy

Four kinds of light, named for what they physically are in a station:

| Tier | What it is, here | Powered? |
|---|---|---|
| **Hero** | Personal light — flashlight, helmet light, welding torch | Carried, battery-powered, independent of Area APC |
| **Key** | The room's own fixture(s) — the primary light source for wherever the player currently is | Tied to that Area's APC |
| **Ambient** | Bleed-through from adjacent rooms — light visible through windows, open doors, a lit room 1-2 hops away | Tied to *that* Area's APC, not the viewer's |
| **Effect** | Hazard light — fire, sparking consoles, plasma, hull-breach arcs, explosions, muzzle flashes | Not powered by any Area; exists because something is actively wrong |

**Personal light is a necessity.** In a station that can go genuinely dark rather than dimly ambient-lit, a personal light source stops being a nice-to-have and becomes the thing standing between a player and not being able to see at all. It is never dropped to save performance.

**A flashlight shines where its holder looks** (owner request 2026-12-05). A lit flashlight in hand points ahead of the body, as /tg/'s lights the way its holder faces. While its holder looks at a spot (`main-hud.md` §7), it points there instead: the hand turns, not just the beam, and it never reaches back round the body. In the dark that makes the beam two kinds of information: the holder picks what to light without walking toward it, and everyone else sees what the holder is looking at.

**Effect tier is often the only light in the room, deliberately.** A fire in a room whose APC was cut on purpose, with no other light source active, is a genuinely strong SS13 moment — worth protecting rather than accidentally flattening with ambient fill that would have washed it out anyway.

## 4. Area lighting states

Each Area's lighting sits in one of three states, driven by its APC's power state, and by a crisis in it:

| State | Trigger | What it looks like |
|---|---|---|
| **Normal** | The APC is lighting the room, from the grid or its own cell | Full fixture set active, at the Area's authored color/intensity |
| **Emergency** | The APC no longer lights it (cell low or empty, Lighting or the main breaker switched off, APC broken or gone) and the fixtures' own batteries hold; or an emergency beacon turning in the Area, power or not (`atmospherics.md` §5) | A distinct, reduced subset of fixtures — dim, red-tinted, battery-backed. Not a red-tinted variant of normal lighting; a genuinely separate authored state |
| **Dark** | The APC doesn't light it and no fixture battery is left | No Key-tier light at all. Only Hero (personal light) or Effect (hazard light) sources illuminate anything in the room |

**Emergency lighting is worth treating as its own state because it's one of the most recognizable "something is wrong" signals SS13 has**, and it's free diegetic information exactly per §1's third rule — no alert icon required, the room itself says it. Collapsing it into "normal lighting, but red" would lose the distinct fixture read (usually fewer, specific emergency units, not every fixture dimmed).

**Dark is genuinely dark, not dim.** This is where §1's "no ambient fallback sun" rule actually gets tested — if base ambient light quietly keeps a "dark" room visible anyway, this state doesn't mean anything.

**Eyewear made for it lifts the dark for its wearer only.** Meson goggles lift a dark room a little, with a green tint, on the wearer's screen and nobody else's, as /tg/'s meson `LIGHTING_CUTOFF_REAL_LOW` does (`code/modules/mob/living/living.dm` `update_sight`; `fov.md` §6a). The room is still dark for everyone else, and still tells the wearer it is dark.

## 5. Occlusion — walls stop light

A wall or a closed door stops a fixture's light, as it stops sight (`fov.md` §2). A lit room doesn't glow through its walls into a dark one; its light gets out only through windows and open doors. That is what lets §4's Dark be dark next to a room that still has power.

## 6. Departmental color, as an authored extension of Area

A room's light is a **colour temperature**, not its department's colour: medbay reads clean and cool, engineering warm and industrial, security colder-toned. That gives a player free wayfinding by light alone, the way the ambience track does by ear. It is authored per-area data shaped like ambience: the department picks a default and a room can override it (`area.md` §5).

| Profile | Departments | Look |
|---|---|---|
| Warm | Engineering, Service | Tungsten-orange |
| Cold | Command, Security, Medical, Science | Pale blue |
| Fluorescent | Cargo | Pale green |
| Sodium | Maintenance | Deep orange, and greys the view (§8) |
| Neutral | Hallways, and any room with no department | The fixtures' own white |

**A light floor is a fixture too** (owner, 2026-12-24). It is a floor tile with a glowing panel, /tg/'s `/turf/open/floor/light`. Its panel and the small pool of light round it take the room's profile like any wall fixture, and it runs on the room's Lighting power. It has no battery of its own, so it is dark in Emergency. /tg/'s needs no power and is coloured with a multitool; ours follows the room so that every light in it agrees (§1).

The profile only colours fixtures in Normal. Emergency keeps its red and Dark stays dark (§4). Exact colours and strengths are tuning (§12).

## 7. Shadows

**No real-time light shadows for now (owner, 2026-12-08).** Shadows are off on every quality tier, fixtures and flashlights alike: zoomed out they cost about a quarter of the frame for a difference side-by-side shots barely show, and shadows from people only (everything else not casting) still cost about a third of the frame while the player's shadow hardly showed from the gameplay camera. Low already shipped without them. The rest of this section describes the intended look if a cheaper approach brings them back.

With no directional sun, shadows are primarily cast by Key-tier fixture lights (and Hero-tier personal lights), not a cascaded directional shadow map.

**Shadow color shouldn't default to near-black.** Shadow is tinted rather than darkened toward black. That is a real part of getting the soft read rather than harsh dark patches on low-poly geometry, and it matters even more in genuinely dark rooms where players are relying on a flashlight cone to make out shape by contrast.

## 8. Post-processing stack

- **Bloom** — the highest-value single addition, and more important than it would be in a normally-lit game specifically because of §1–4: a flashlight cone cutting through real darkness, or emergency-red bleeding into a dark corridor, both depend on bloom to read as soft light rather than a hard-edged cone. Things that light themselves (visors, screens, indicator lights, energy weapons, exhaust) carry a coloured halo, as in the project's concept art, where a helmet's visor and a gun's strip glow in a dim room. /tg/'s emissive overlays likewise stay bright in the dark. The halo belongs to the source: surfaces that only reflect light don't glow, and dim indicators keep their authored colour. A glowing light keeps its hue: a green status lamp must never pass for a yellow one. Low quality turns bloom off, so there they stay flat.
- **Color Adjustments** — has to work across the full range this doc now implies: a fully-lit medbay and a near-black depowered maintenance tunnel, without crushing shadow detail to pure black in the tunnel case — players still need to make out silhouettes by flashlight there.
- **Sodium wash** — while the player stands in a Normal-lit sodium room, the whole view loses some colour (saturation −30), so maintenance reads as grimy orange instead of a cheerful one. It is screen-space, so it also greys a flashlight or a lit hallway seen through the door, and it stops at the room's edge. It goes away in Emergency and Dark. It adds to the low-oxygen and shock desaturation cues rather than replacing them.
- **Tonemapping** — none. Colours read as they were authored; a filmic curve crushes contrast and fights a deliberately soft palette.
- **Vignette** — subtle at most. Real screen-edge feedback is already doing communicative work (comms occlusion, low-oxygen desaturation, fire heat-shimmer, critical heartbeat pulse, per `main-hud.md` §5) — a strong vignette competes with those instead of sitting quietly underneath them.
- **Ambient Occlusion** — contact shading. It darkens where furniture meets the floor and where walls meet, so objects sit in the room instead of floating on it. It only takes away from light that is there, so it adds nothing to a dark room. It is the first thing the lower quality settings give up.
- **Fire** — crisp flame tongues with a pale hot core and dark gaps between them, rooted on the floor by a glow where the flames meet it and by flickering orange light on what stands near. It must not read as haze laid over the room. A nearly spent puddle burns small, but it still shows that it burns. Low quality draws it with fewer samples, so its edges are rougher up close.
- **Outlines** — an object under the cursor gets one thin coloured rim round its visible silhouette with a soft falloff, not a line round every part. People never get one from hovering, and the hover hints setting turns it off. Where one outlined object stands in front of another, the rim still runs between them. In general, outlines are a renderer feature, not strictly post-processing, but they belong in this stack. They reinforce silhouette read at low-poly, which has a real gameplay payoff beyond aesthetics: they directly help the zone-targeting reticle system (`main-hud.md` §6) read a character's silhouette clearly, including in the darker rooms this doc now assumes exist.

## 9. Space and starlight

Owner request, 2026-12-14: a different sky every round, drawn in the game's own style rather than a fixed texture, with something big in it (a gas giant, a star, a planet), and some light from space on what is out in it: lattices, catwalks, the outside of the hull and its doors.

**Every round has its own sky.** /tg/ picks a random parallax layer for each round (a gas cloud in a random colour, an asteroid field, or nothing), and some maps add a planet. SS3D does the same in 3D. The sky is rolled from the round, so everyone in a round sees the same one and the next round gets a new one. It doesn't change during a round. A sky is:

- a starfield of SS13's little dots and cyan cross sparkles, drawn smooth rather than pixelated, some of them flickering (owner request, 2026-12-24), a faint nebula in one of several colour pairs, and a band of the galaxy across it;
- one body, or none: a gas giant (the most common; banded, sometimes with a storm, a ring or a moon), a nearby star, a rocky world (desert, ice, molten, green or bare rock, sometimes with a moon), or nothing but nebula;
- set at a random bearing, always below the deck, between about 25° and 62° under the horizon. The camera looks down on the station, so space shows only through the gaps in and around it. A body above the deck would never be seen, and one near the horizon would sit behind the hull at most camera angles.

The sky is drawn per pixel, not from a texture, so it stays sharp at any resolution, and it uses the station's look: flat colour bands and soft terminators, no photographic detail. It is fixed to the world: turning the camera turns the view, not the sky.

**Space is a light source, the only one outside the station.** This is the one exception to §1's "no sun", and it keeps §1's second rule: the light comes from something in the world, the sky. /tg/ gives every space tile starlight (range 2, a pale blue-violet, tinted by some station traits) so the hull and the lattices out in space can be seen, and that light reaches a couple of tiles past the edge of space, through windows too. SS3D does the same:

- Whatever is out in space (lattices, catwalks, the hull's outer faces, an airlock's outer door) takes the sky's light: cool starlight from above (from the body's side when the body is a star), a faint fill from the body in its colour (planetshine), and a dim wash tinted by the nebula.
- It spreads up to two tiles in from open space across floors and through windows and glass doors, fading tile by tile, so a window lets a little starlight into a room, as in /tg/.
- Walls and solid doors stop it. Rooms away from space stay lit by their fixtures alone, so §4's Dark still means dark; a dark room with a window keeps a faint starlight by the glass, as it does in /tg/.
- It only changes how things look: nothing in the game reads it. It is not real global illumination: no bounced light and no lightmaps (§12).

## 10. Integration notes

| Rendering element | Touches existing / needed system |
|---|---|
| Key-tier fixture lighting, Area lighting states | Area → APC power derivation (`area.md` §4, §5) |
| Hero-tier personal lighting | Held-item/tool convention (flashlight, welding torch as equippable items) |
| Effect-tier hazard lighting | Atmospherics (fire, plasma) — same system already driving `main-hud.md` §5's heat-shimmer feedback |
| Light occlusion | Walls and closed doors, as for sight (`fov.md` §2) |
| Departmental color | Area's existing per-area ambience-track field (`area.md` §5), extended per §6 here |
| Outline pass | Zone-targeting reticle legibility (`main-hud.md` §6) |
| Space light, §9 | The tile map: which tiles are open to space (no floor, or only a lattice or catwalk), which let light through (floors, windows, glass doors) and which stop it (walls, solid doors). The round's sky comes from the round itself, with nothing extra sent to players |

## 11. Worked example — Engineering bay loses power mid-fire

| Step | What happens | Lighting state |
|---|---|---|
| 1 | Engineering — main bay is fully powered, normal round | Normal state: full fixture set, warm industrial color temperature per §6 |
| 2 | A fire breaks out and damages APC-ENG-03 | APC drops offline |
| 3 | The fixtures' own batteries take over | Area transitions to Emergency: dim, red-tinted, reduced fixture subset — distinctly different from normal, not a red filter over it |
| 4 | The fixture batteries run out | Area transitions to Dark: Key-tier light drops out entirely |
| 5 | Only the fire itself lights the room now | Effect-tier hazard light (fire) is the sole illumination — genuinely dark elsewhere in the bay |
| 6 | A crew member arrives with a flashlight | Hero-tier personal light is now the only other source in the room, cutting a real cone through real darkness |
| 7 | Power is restored | Area transitions back to Normal; fixtures return to their authored color/intensity |

## 12. Out of scope for this pass

- Exact numeric light intensities, color values, and shadow-tint values (a lighting/tuning pass, not a design decision)
- Global illumination / lightmapping strategy for static geometry (§9's space light is a stand-in, not GI)
- Volumetric fog parameters for gas/smoke interaction with dynamic lights
- Any planetside/exterior station variant that would reintroduce a real directional sun — this doc assumes a space station interior throughout
- Weather, and exterior lighting beyond §9's space light: no day and night, no body moving across the sky during a round, no eclipses


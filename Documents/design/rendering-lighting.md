# Rendering & Lighting — design document

> Status: active

Resolves the open item flagged during the light-budget system work: dynamic lighting had a distribution/culling shape (Hero/Key/Ambient/Effect tiers, room-graph culling, shadow-slot budget) before it had a visual philosophy tying it to what SS13 actually is. This doc is that philosophy, plus the post-processing and shading decisions that sit on top of it. Builds on Area's power/APC model (`area.md` §5) for where light comes from, and the shared occlusion raycast already established across comms (`comms.md` §3), the hacking interface's wireless scan (`hacking-interface.md` §2), and combat cover (`combat.md` §3) for how it's blocked.

## 1. Design philosophy

Same test this whole project keeps applying, aimed at rendering instead of UI or mechanics: is a piece of visual convention here because it's genuinely right for this game, or because it's a default inherited from a different kind of game? An outdoor-lit gradient sky with a directional "sun" as primary illumination is that second thing — it's the default for an open-world or outdoor game, and SS13 is neither. A space station has no sun. Every photon in it is either coming from a fixture someone installed and something is powering, a hazard that shouldn't exist, or a tool someone's carrying.

That has a direct mechanical consequence this doc treats as load-bearing, not aesthetic: **light should be scarce, authored, and power-dependent**, because the game already models it that way. Area already ties lighting to its APC (`area.md` §5, extended in §4 below) — "lighting going out when an area loses power is the same event, not two." If the renderer papers over a dead APC with ambient fallback fill, that mechanical beat gets visually undercut: sabotage a breaker, and the room should actually go dark, not just dim.

**Toon/half-toon shading changes what lighting needs to supply, and that's a second reason the sun-and-sky default is wrong here.** A PBR pipeline chases physically plausible response across many light sources. A toon/half-toon ramp does most of the visual work itself — banded diffuse, smoother specular/rim — off of far fewer lights. What that ramp actually needs is a clean lit/shadow split to band against, which a single authored fixture per room supplies better than a diffuse ambient wash would.

Three rules fall out of this:

1. **No ambient fallback "sun."** Base light level is near zero by default. What a player sees, they see because something in the world is actually lit — a fixture, a tool, a fire. Outside the hull, the sky itself lights what is out in space (§9).
2. **Light sources map to something physical and powered**, the same "everything on screen maps to something physical" rule the hacking interface already established for its panels. A light exists because a fixture exists, on a circuit, on an Area's APC.
3. **Darkness is diegetic information, not an absence of information.** A dead or emergency-lit room is telling the player something (power's out, something's wrong) the same way a dark alert chip or a bleeding wound already do elsewhere in this project — it doesn't need a HUD icon layered on top to say "the power is out here," the room already says it.

## 2. Visual style & shading model

- **Low-poly geometry, smooth-shaded** — normals smoothed rather than faceted, which is most of what gives SS3D's models their soft, near-pastel read even before color grading touches anything.
- **Toon / half-toon shader** — banded diffuse response (a ramp texture, not a hard binary cel-cutoff) with a smoother, less-banded specular/rim pass on top. This is what "half-toon" buys over full cel-shading: enough stylization to read as toon, without the harsh graphic-novel look full cel-shading tends toward on already-low-poly geometry.
- **An open door is an empty doorway.** An airlock's leaves are drawn only inside their doorway: once open, the door reads as an empty frame, the way an open door reads in 2D SS13, not as a slab sticking through the wall beside it or showing through a window (vision §3). What can't be seen can't be hovered or clicked either: the hover outline and the click pick end at the doorway with the leaf, and so do damage marks and bullet holes on it. Paper notes on a leaf don't yet (2026-12-07).
- **URP, Forward+ render pipeline.** The practical payoff for this project specifically: Forward+ removes the old per-object light-count ceiling that made many-small-lights setups expensive. That's a direct fit for a station with dozens of rooms each carrying their own fixture(s) — which is exactly the light-budget/tiering system already built. Tiering still matters (see §3), but it's now primarily about shadow cost and visual priority, not a hard light-count wall.

## 3. Light sources & hierarchy

Reframes the four tiers already established in the light-budget manager (Hero / Key / Ambient / Effect) around what they physically are in a station, rather than treating them as generic importance buckets:

| Tier | What it is, here | Powered? |
|---|---|---|
| **Hero** | Personal light — flashlight, helmet light, welding torch | Carried, battery-powered, independent of Area APC |
| **Key** | The room's own fixture(s) — the primary light source for wherever the player currently is | Tied to that Area's APC |
| **Ambient** | Bleed-through from adjacent rooms — light visible through windows, open doors, a lit room 1-2 hops away | Tied to *that* Area's APC, not the viewer's |
| **Effect** | Hazard light — fire, sparking consoles, plasma, hull-breach arcs, explosions, muzzle flashes | Not powered by any Area; exists because something is actively wrong |

**Hero tier's priority just went up.** In a station that can go genuinely dark rather than dimly ambient-lit, a personal light source stops being a nice-to-have and becomes the thing standing between a player and not being able to see at all. It should keep the "never culled" treatment the light-budget system already gives it, and this doc treats that as a real gameplay necessity, not just a rendering nicety. Its shadow slot is on hold while real-time shadows are off (§7).

**A flashlight shines where its holder looks** (owner request 2026-12-05). A lit flashlight in hand points ahead of the body, as /tg/'s lights the way its holder faces. While its holder looks at a spot (`main-hud.md` §7), it points there instead: the hand turns, not just the beam, and it never reaches back round the body. In the dark that makes the beam two kinds of information: the holder picks what to light without walking toward it, and everyone else sees what the holder is looking at.

**Effect tier is often the only light in the room, deliberately.** A fire in a room whose APC was cut on purpose, with no other light source active, is a genuinely strong SS13 moment — worth protecting rather than accidentally flattening with ambient fill that would have washed it out anyway.

## 4. Area lighting states

This is now a real addition to `area.md` §5's Lighting bullet, not just a rendering-layer convention layered on top of it — see the companion edit to that doc. Summarized here for this doc's own completeness:

Each Area's lighting sits in one of three states, driven by its APC's power state, and by a crisis in it:

| State | Trigger | What it looks like |
|---|---|---|
| **Normal** | The APC is lighting the room, from the grid or its own cell | Full fixture set active, at the Area's authored color/intensity |
| **Emergency** | The APC no longer lights it (cell low or empty, Lighting or the main breaker switched off, APC broken or gone) and the fixtures' own batteries hold; or an emergency beacon turning in the Area, power or not (`atmospherics.md` §5) | A distinct, reduced subset of fixtures — dim, red-tinted, battery-backed. Not a red-tinted variant of normal lighting; a genuinely separate authored state |
| **Dark** | The APC doesn't light it and no fixture battery is left | No Key-tier light at all. Only Hero (personal light) or Effect (hazard light) sources illuminate anything in the room |

**Emergency lighting is worth treating as its own state because it's one of the most recognizable "something is wrong" signals SS13 has**, and it's free diegetic information exactly per §1's third rule — no alert icon required, the room itself says it. Collapsing it into "normal lighting, but red" would lose the distinct fixture read (usually fewer, specific emergency units, not every fixture dimmed).

**Dark is genuinely dark, not dim.** This is where §1's "no ambient fallback sun" rule actually gets tested — if base ambient light quietly keeps a "dark" room visible anyway, this state doesn't mean anything.

**Eyewear made for it lifts the dark for its wearer only.** Switched-on meson goggles lift a dark room a little, with a green tint, on the wearer's screen and nobody else's, as /tg/'s meson `LIGHTING_CUTOFF_REAL_LOW` does (`code/modules/mob/living/living.dm` `update_sight`; `fov.md` §6a). The room is still dark for everyone else, and still tells the wearer it is dark.

## 5. Occlusion — a fourth consumer of the shared raycast

Comms occlusion, the hacking device's wireless-scan range, and combat cover already share one raycast/occlusion system rather than each maintaining its own (`combat.md` §3, `comms.md` §3). Light occlusion — what's actually lit by a given fixture versus what's in its shadow — is a natural fourth consumer of that same system rather than a separate light-occlusion query. A wall blocks a fixture's light exactly the same way it blocks a subtitle bubble or a wireless scan.

## 6. Departmental color, as an authored extension of Area

A room's light is a **colour temperature**, not its department's colour: medbay reads clean and cool, engineering warm and industrial, security colder-toned. That gives a player free wayfinding by light alone, the way the ambience track does by ear. It is authored per-area data shaped like ambience: the department picks a default and a room can override it (`area.md` §5).

| Profile | Departments | Look |
|---|---|---|
| Warm | Engineering, Service | Tungsten-orange |
| Cold | Command, Security, Medical, Science | Pale blue |
| Fluorescent | Cargo | Pale green |
| Sodium | Maintenance | Deep orange, and greys the view (§8) |
| Neutral | Hallways, and any room with no department | The fixtures' own white |

The profile only colours fixtures in Normal. Emergency keeps its red and Dark stays dark (§4). Exact colours and strengths are tuning (§12).

## 7. Shadows

**No real-time light shadows for now (owner, 2026-12-08).** Shadows are off on every quality tier, fixtures and flashlights alike: zoomed out they cost about a quarter of the frame for a difference side-by-side shots barely show, and shadows from people only (everything else not casting) still cost about a third of the frame while the player's shadow hardly showed from the gameplay camera. Low already shipped without them. The rest of this section describes the intended look if a cheaper approach brings them back.

With no directional sun, shadows are primarily cast by Key-tier fixture lights (and Hero-tier personal lights), not a cascaded directional shadow map. This actually simplifies the light-budget system's existing shadow-slot budget rather than complicating it — it was already built around "which lights currently hold a shadow-casting slot," and that logic barely changes; there's just no directional-light special case to carve out.

**Shadow color shouldn't default to near-black.** Most toon/half-toon shaders let the shadow band be tinted rather than darkened toward black — this is a real part of getting the pastel, soft read rather than harsh dark patches on low-poly geometry, and it matters even more in genuinely dark rooms where players are relying on a flashlight cone to make out shape by contrast.

## 8. Post-processing stack

- **Bloom** — the highest-value single addition, and more important than it would be in a normally-lit game specifically because of §1–4: a flashlight cone cutting through real darkness, or emergency-red bleeding into a dark corridor, both depend on bloom to read as soft light rather than a hard-edged cone.
- **Color Adjustments** — has to work across the full range this doc now implies: a fully-lit medbay and a near-black depowered maintenance tunnel, without crushing shadow detail to pure black in the tunnel case — players still need to make out silhouettes by flashlight there.
- **Sodium wash** — while the player stands in a Normal-lit sodium room, the whole view loses some colour (saturation −30), so maintenance reads as grimy orange instead of a cheerful one. It is screen-space, so it also greys a flashlight or a lit hallway seen through the door, and it stops at the room's edge. It goes away in Emergency and Dark. It adds to the low-oxygen and shock desaturation cues rather than replacing them.
- **Tonemapping** — Neutral over ACES, same reasoning as before: ACES crushes toward filmic contrast, which fights a deliberately soft, authored pastel palette more than it helps it here.
- **Vignette** — subtle at most. Real screen-edge feedback is already doing communicative work (comms occlusion, low-oxygen desaturation, fire heat-shimmer, critical heartbeat pulse, per `main-hud.md` §5) — a strong vignette competes with those instead of sitting quietly underneath them.
- **Ambient Occlusion** — mostly moot now rather than just de-prioritized. AO's job is softening gradient darkening in corners of an otherwise-lit scene; a lot of the station is now going to *be* dark rather than dimly gradient-shaded, so there's often no ambient light there for AO to gradient in the first place.
- **Outlines** — a renderer feature (inverted hull or normal/depth edge detection), not strictly post-processing, but belongs in this stack. Reinforces silhouette read at low-poly, which has a real gameplay payoff beyond aesthetics: it directly helps the zone-targeting reticle system (`main-hud.md` §6) read a character's silhouette clearly, including in the darker rooms this doc now assumes exist.

## 9. Space and starlight

Owner request, 2026-12-14: a different sky every round, drawn in the game's own style rather than a fixed texture, with something big in it (a gas giant, a star, a planet), and some light from space on what is out in it: lattices, catwalks, the outside of the hull and its doors.

**Every round has its own sky.** /tg/ picks a random parallax layer for each round (a gas cloud in a random colour, an asteroid field, or nothing), and some maps add a planet. SS3D does the same in 3D. The sky is rolled from the round, so everyone in a round sees the same one and the next round gets a new one. It doesn't change during a round. A sky is:

- a starfield, a faint nebula in one of several colour pairs, and a band of the galaxy across it;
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
| Light occlusion | Shared raycast/occlusion system (`comms.md` §3, `hacking-interface.md` §2, `combat.md` §3) |
| Shadow-slot budget | Existing light-budget/tiering manager (room-graph distance, shadow-slot cap, reevaluate interval) |
| Departmental color | Area's existing per-area ambience-track field (`area.md` §5), extended per §6 here |
| Outline pass | Zone-targeting reticle legibility (`main-hud.md` §6) |
| Space light, §9 | The tile map: which tiles are open to space (no floor, or only a lattice or catwalk), which let light through (floors, windows, glass doors) and which stop it (walls, solid doors). The round's sky comes from the round itself, with nothing extra sent to players |

## 11. Worked example — Engineering bay loses power mid-fire

| Step | What happens | Lighting state |
|---|---|---|
| 1 | Engineering — main bay is fully powered, normal round | Normal state: full fixture set, warm industrial color temperature per §6 |
| 2 | A fire breaks out and damages APC-ENG-03 | APC drops offline |
| 3 | Backup battery kicks in | Area transitions to Emergency: dim, red-tinted, reduced fixture subset — distinctly different from normal, not a red filter over it |
| 4 | Backup battery depletes under sustained draw | Area transitions to Dark: Key-tier light drops out entirely |
| 5 | Only the fire itself lights the room now | Effect-tier hazard light (fire) is the sole illumination — genuinely dark elsewhere in the bay |
| 6 | A crew member arrives with a flashlight | Hero-tier personal light is now the only other source in the room, cutting a real cone through real darkness |
| 7 | Power is restored | Area transitions back to Normal; fixtures return to their authored color/intensity |

## 12. Out of scope for this pass

- Exact numeric light intensities, color values, and shadow-tint values (a lighting/tuning pass, not a design decision)
- Global illumination / lightmapping strategy for static geometry (§9's space light is a stand-in, not GI)
- Volumetric fog parameters for gas/smoke interaction with dynamic lights (flagged as worth it in earlier light-budget discussion, not detailed here)
- Any planetside/exterior station variant that would reintroduce a real directional sun — this doc assumes a space station interior throughout
- Weather, and exterior lighting beyond §9's space light: no day and night, no body moving across the sky during a round, no eclipses


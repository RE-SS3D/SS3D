---
name: Room light profiles
overview: Each room's fixtures light in a colour temperature chosen by its department, with a per-room override (Warm, Neutral, Cold, Fluorescent green, Sodium). Maintenance gets a sodium look with a capped screen desaturation. Off-roadmap initiative
todos:
  - id: profile-catalog
    content: "blind: LightProfiles static catalog (code-defined, see Implementation notes) with Warm, Neutral, Cold, Fluorescent, Sodium; Resolve() falls back to neutral; department → profile default table"
    status: completed
  - id: area-field
    content: "blind: AreaRecord.LightProfileId + EffectiveLightProfileId; SetAreaLightProfileId (server); TryGetLightProfileId (registry, else FloorVisualCache); SavedAreaRecord.lightProfileId + AreaPaintingService snapshot"
    status: completed
  - id: profile-sync
    content: "blind: BufferLast RpcSyncAreaProfiles (ambience + light ids in one snapshot) into FloorVisualCache, sent on department/override/membership change and map clear; AreaProfilesChanged on server and client; Protocol-Bump: yes"
    status: completed
  - id: fixture-apply
    content: "blind: LightPower Normal state uses the profile (colour replaces baseline, intensity × multiplier, emissive colour, fill light too) through a static LightProfileColor helper; re-apply on OnAreaLightProfilesChanged, re-run CacheAreaId on membership change; remove _applyDepartmentalLightTint branch; Emergency/Dark unchanged"
    status: completed
  - id: editor-dropdown
    content: "blind: Map Editor room form 'Lighting' DropdownField (Department default + catalog ids) under Ambience; field joins the room-edit command's before/after state for undo/redo"
    status: completed
  - id: sodium-term
    content: "blind (Phase B): ScreenEffectsSubSystem adds −Desaturate×100 to its saturation sum when the camera's area (TryResolveAreaIdForWorldPosition) is Normal (TryGetLightingState); applied after the ghost-suppression gate; crossfaded"
    status: completed
  - id: editmode-tests
    content: "blind: EditMode tests for resolution (default, override, fallback, unknown id), snapshot cache, save round-trip, colour helper (Normal/Emergency/Off), sodium term incl. switch-off and Emergency gates"
    status: completed
  - id: compile-run
    content: "rig: first Unity compile of Phase A (written without an editor) + validate.sh --steps compile,editmode"
    status: completed
  - id: docs
    content: "blind: update-system-docs — area, electricity, screen-effects, area-authoring, persistence maps"
    status: completed
  - id: retag-template
    content: "rig: name and tag classic-ministation's rooms (Maintenance, Service bar, Medical, Hallways, …) in the Map Editor, set the overrides the requester listed, re-save the template"
    status: completed
  - id: tune-values
    content: "rig: tune profile colours and intensity multipliers and the sodium cap against the current StationShading look; owner signs off"
    status: completed
  - id: mp-smoke
    content: "rig: multiplayer smoke — host changes a room's Lighting, connected client relights, late joiner sees the new colour"
    status: completed
  - id: visual-check
    content: "rig: validate.sh visual — maintenance, bar, medbay shots in Normal and Emergency, before/after Phase B"
    status: completed
---

# Room light profiles

## Implements

- No milestone slice: the owner made this a separate off-roadmap initiative (2026-12-04).
- [rendering-lighting.md](../../design/rendering-lighting.md) §6 (departmental colour as colour temperature, an authored Area extension), §4 (Normal uses the authored colour; Emergency and Dark are their own states), §10 step 7, §11 (values are tuning).
- [area.md](../../design/area.md) §2 and §5, and [audio.md](../../design/audio.md) §2: the light follows the same pattern as ambience, a department default plus a per-room override.
- **Deviates from [area.md](../../design/area.md) §5** ("an area's department also gives it a colour — tinted light and floor stripes"). The plan uses one colour per department for the floor stripes (`DepartmentalLightTint`, A12 floor paint) and a separate colour-temperature profile for the light. This reads §5 together with rendering-lighting.md §6, which describes temperature ("medbay clean and cool, engineering warm"), not a department's identity colour. Blocking owner question Q1.

Origin: a player request for lighting chosen by room type ("Incandescent warm: lounges, waiting rooms, dept lead offices; Neutral: hallways, docking, escape; Cold: offices, research, medbay, interrogation, work areas; Fluorescent green: filing, bathrooms, prison, storage, armory; Sodium vapor orange: maintenance … all automatic").

## Starting state

- Rooms have a department from a fixed list (`Assets/Scripts/SS3D/Systems/Area/AreaDepartments.cs`). Ambience already uses department-default-plus-override end to end: `AreaRecord.AmbienceProfileId` / `EffectiveAmbienceProfileId`, `AreaSubSystem.SetAreaAmbienceProfileId` / `TryGetAmbienceProfileId` / `RpcSyncAreaAmbience`, `AmbienceProfileCatalog`, `SavedAreaRecord.ambienceProfileId`, and the room form dropdown in `MapEditorAreaView.cs`.
- `AreaRecord.DepartmentalLightTint` is optional and nothing sets it. It drives `AreaFloorStripeView`, and it tints fixture emissives only when `LightPower._applyDepartmentalLightTint` is on, which it isn't on either prefab.
- `LightPower` (`Assets/Scripts/SS3D/Systems/Electricity/LightPower.cs`) caches the prefab's colour and intensity. It renders Normal, Emergency and Off from the server SyncVar `_fixtureVisual`. Both fixtures (`LightBulbFixture`, `LightTubeFixture`) are #FFF5E6 (1, 0.96, 0.9).
- `ScreenEffectsSubSystem` owns one global Volume with `ColorAdjustments`. Its saturation is a clamped sum of body-state terms.
- The shipped templates have almost no room data. `classic-ministation.json` has 11 rooms named "Room N", only one of them tagged (Security). `ministation.json` has one untagged room.

## Owner questions

**Answered 2026-12-04:** the owner accepted every recommendation below (Q1 included, so the blocking point is cleared) and made this an off-roadmap initiative (Q7).

1. **Blocking. Is the light colour separate from the department colour?** area.md §5 can be read as "the department colour tints both the light and the floor stripes". Recommendation: keep them separate. The stripes stay the department's identity hue, and the light is a colour-temperature profile per §6, since a red Security light or a blue Medical light would fight §6's "colder-toned". Touches `profile-catalog` (the department default table only). The rest of the build doesn't depend on the answer.
2. **Engineering: Warm or Cold?** §6 says "engineering warm and industrial", and the requester puts work areas under Cold. Recommendation: Warm, per §6. Touches `profile-catalog`.
3. **Sodium monochrome: accept the screen-space cheat?** Phase B greys the whole screen while the camera is in a Normal-lit sodium room, capped at −60 saturation (tuned to −30, see notes). That includes flashlights, fire, and a lit hallway seen through the door, and the effect stops at the room boundary. Doing it per light means changing the station shader, which is deferred. Recommendation: ship it capped, because it is the requester's main wish and the cap keeps wire and blood hues readable. The alternative is to ship Phase A only. Touches `sodium-term`, `tune-values`.
4. **Colours and intensities.** Warm #FFD6AA, Neutral #FFF5E6 (unchanged from today), Cold #DEEFFF, Fluorescent green #E0F5C8, Sodium #FFAF38. The intensity multipliers start at 1 and get tuned in the rig. Shipped after `tune-values`: Warm #FFC280, Cold #B8D8FF, Fluorescent #CCF2A0, each ×1.1 intensity. Recommendation: the owner signs off in `tune-values`. Touches `profile-catalog`, `tune-values`.
5. **Department defaults** (other than Q1 and Q2): Command Cold, Security Cold, Medical Cold, Science Cold, Service Warm, Cargo Fluorescent, Maintenance Sodium, Hallways Neutral, no department Neutral. Recommendation: as listed. Rooms that differ from their department (heads' offices → Warm, filing/bathrooms/prison/armory/storage → Fluorescent, lounges → Warm) use the override. Touches `profile-catalog`, `retag-template`.
6. **Retag classic-ministation in this plan, or leave it to A6 testers?** Recommendation: retag it here. The Done when needs a station whose rooms are named and tagged, and nobody else is doing it. Touches `retag-template`.
7. **Gate placement.** Answered: a separate off-roadmap initiative, no milestone slice.

## Proposed design rules

| Rule | Source | Belongs in |
|---|---|---|
| A fixture's colour comes from where it is mounted. Bulbs are generic and carry no colour. | /tg/ `code/modules/power/lighting/light.dm` (`bulb_colour` on `/obj/machinery/light`; inserting a bulb copies only `brightness`), adapted from mapper-placed subtypes (`light_mapping_helpers.dm` `/obj/machinery/light/warm`, `/cold`) to the room's profile | rendering-lighting.md §6 |
| A room's light follows its department unless the room overrides it. A room with no department gets Neutral. | audio.md §2 pattern | rendering-lighting.md §6 / area.md §5 |
| A broken or empty socket shows dead glass, with no profile colour. | SS3D `LightBulbRules.CanEmit` | rendering-lighting.md §4 |
| Sodium rooms desaturate what the viewer sees, only while the room is in Normal. | SS14 `Resources/Prototypes/Entities/Objects/Power/lights.yml` `SodiumLightTube` (#FFAF38) for the colour; the effect is taste | rendering-lighting.md §8 |

## Decision log

| # | Decision | Tag | Source |
|---|---|---|---|
| 1 | The fixture renders its room's profile. Bulbs stay generic in v1, and colour on the bulb (SS14-style) is a later option. | tg + adaptation | /tg/ `light.dm` `bulb_colour`, insert copies only `brightness`; `light_mapping_helpers.dm`; SS14 `lights.yml` `LightBulb` colour |
| 2 | Department default plus a per-room override. No new room-function field. | SS3D | audio.md §2; area.md §2 |
| 3 | The light profile is separate from `DepartmentalLightTint`, which stays the stripe colour. | low-confidence | area.md §5 vs rendering-lighting.md §6 (Q1, blocking) |
| 4 | Engineering defaults to Warm. | SS3D | rendering-lighting.md §6, §10 step 1 (Q2) |
| 5 | Security, Medical: Cold | SS3D | rendering-lighting.md §6 |
| 6 | Command, Science: Cold. Service: Warm. Cargo: Fluorescent. Maintenance: Sodium. Hallways: Neutral. | taste | requester's list (Q5) |
| 7 | Roughly 1 room in 6 needs an override on a Metastation-scale map. | low-confidence | estimate from /tg/ room naming, not counted |
| 8 | Profiles are a data catalog (ScriptableObject): light colour, emissive colour, intensity multiplier, desaturate amount. No range changes. | taste | mirrors `AmbienceProfileCatalog` |
| 9 | Warm #FFD6AA | tg | `code/__DEFINES/colors.dm` `LIGHT_COLOR_TUNGSTEN` |
| 10 | Cold #DEEFFF | tg | `colors.dm` `LIGHT_COLOR_FAINT_BLUE` (`/obj/machinery/light/cold`) |
| 11 | Sodium #FFAF38 | SS14 | `lights.yml` `SodiumLightTube` |
| 12 | Neutral #FFF5E6, the current prefab colour that the existing light tune was done against | taste | rendering.md Pitfalls (2026-11-17/18 tuning) (Q4) |
| 13 | Fluorescent green #E0F5C8 | taste | neither oracle has one (Q4) |
| 14 | An intensity multiplier per profile, tuned in the rig | taste | rendering-lighting.md §11 (Q4) |
| 15 | Fallback is Neutral for no area, no department, or an unknown id | SS3D | audio.md §2 generic-sound analogue; `AmbienceProfileCatalog.GenericProfileId` |
| 16 | The profile applies in Normal only. Emergency keeps `_emergencyTint` and its multipliers. Dark and switch-off are off. | SS3D | rendering-lighting.md §4, §10 step 7; `AreaLightingStateDeriver` |
| 17 | Emissive glass matches the profile, on bulb and tube alike | taste | — |
| 18 | A broken or empty socket shows dead glass | SS3D | `LightBulbRules.CanEmit` |
| 19 | A wall fixture takes the room its front faces, the same room it draws power from | SS3D | area-authoring.md (front-facing tile rule) |
| 20 | Ornaments (auto-spawned decor per room) are out of scope | taste | no Done when needs them |
| 21 | Nightshift is out of scope | taste | /tg/ `apc_main.dm` `nightshift_lights`; not in SS3D design |
| 22 | Atmosphere plus soft wayfinding. No player read depends on the colour alone. | taste | no HUD area name exists (`MachineAreaLabel` only) |
| 23 | Sodium monochrome is an area-keyed, capped screen desaturation. The per-light shader version is deferred. | taste + low-confidence | rendering.md Pitfalls (StationShading defaults); Q3 |
| 24 | The sodium term goes into `ScreenEffectsSubSystem`'s existing saturation sum, not a second Volume | SS3D | `ScreenEffectsSubSystem.cs` BuildVolume, saturation sum |
| 25 | The sodium term follows the view. Ghosts and observers get it too, after the suppression gate. | taste | — |
| 26 | The sodium gate reads the area lighting snapshot (`TryResolveAreaIdForWorldPosition` → `TryGetLightingState`), and switch-off counts as Dark | SS3D | area.md map (`RpcSyncAreaLighting`); `AreaLightingStateDeriver` |
| 27 | World-space hues (wires, blood, outlines, floor paint) are muted under the cap. Screen-overlay UI is unaffected. | taste + low-confidence | UI Toolkit PanelSettings not checked |
| 28 | Clients get profiles from a BufferLast area snapshot. On/off stays on `_fixtureVisual`. | SS3D | area.md map, BufferLast snapshot pattern and Pitfalls |
| 29 | Fixtures re-apply when an event fires, never per tick, and re-run `CacheAreaId` on a membership change | SS3D | electricity.md Pitfall (OnTick fan-out); area-authoring.md |
| 30 | The profile replaces the baseline colour and multiplies intensity, the fill light included. `_applyDepartmentalLightTint` is removed. | SS3D | `LightPower.cs` |
| 31 | `lightProfileId` is added to saves; a legacy save loads as the department default; no schema bump | SS3D | AGENTS.md versioning |
| 32 | A new RPC, so `Protocol-Bump: yes`; the commit that finishes Phase A gets `Version-Bump: minor` | SS3D | 2026-10_game-versioning.md "changed RPC or broadcast signatures"; AGENTS.md |
| 33 | Only the host authors rooms, and Lighting joins the room-edit command's undo state | SS3D | `MapEditorArea` room-edit command (server-local) |
| 34 | No milestone slice; off-roadmap initiative | owner | owner answer to Q7, 2026-12-04 |
| 35 | Retag classic-ministation in this plan | low-confidence | templates checked: 11 rooms, 1 tagged (Q6) |

## Phases

### Phase A (blind): profiles, room field, sync, fixtures, editor

`profile-catalog`, `area-field`, `profile-sync`, `fixture-apply`, `editor-dropdown`, plus their parts of `editmode-tests`. Follow the ambience path step for step: catalog → `AreaRecord` effective id → save and snapshot → BufferLast RPC into `FloorVisualCache` → consumer. Keep the department → profile table in one place (`LightProfileCatalog.DefaultFor(department)`), so Q1, Q2 and Q5 each change one line.

### Phase B (blind): sodium look

`sodium-term` and its tests. Separate from Phase A so it can be dropped if the answer to Q3 is no.

### Docs (blind)

`docs`.

### Rig visit (one batch, on the owner's editor)

`retag-template` → `tune-values` → `visual-check` → `mp-smoke`.

## Done when

| Check | Lane | Tier | Todos |
|---|---|---|---|
| A room resolves its profile from its department, its override wins, and no department or an unknown id gives Neutral | blind | EditMode | profile-catalog, area-field, editmode-tests |
| The profile survives save and reload, and a legacy save without the field loads as the department default | blind | EditMode | area-field, editmode-tests |
| A fixture in Normal takes the profile colour, intensity and emissive. Emergency shows the emergency tint, Off shows dead glass. | blind | EditMode (helper) | fixture-apply, editmode-tests |
| The sodium term only applies while the camera's area is Normal; switch-off, Emergency and Dark remove it | blind | EditMode | sodium-term, editmode-tests |
| On the retagged classic-ministation, maintenance is sodium orange (and desaturated, Phase B), the bar is warm and medbay cold, with no per-fixture authoring | rig | visual + hand test | retag-template, tune-values, visual-check |
| The host changes a room's Lighting in the Map Editor: fixtures relight on the host and on a connected client, a late joiner sees the new colour, and undo restores the old one | rig | multiplayer smoke | editor-dropdown, profile-sync, mp-smoke |
| The owner signs off the colours, intensities and sodium cap | rig | hand test | tune-values |

## Risks

1. **Warm and sodium read dim or muddy under the current StationShading tune** (rolloff, contrast −16). This would show in the first `visual-check` shot. The intensity multipliers are the knob, and StationShading stays untouched.
2. **The ScreenEffects saturation clamp hides the sodium term while a body effect is active** (low oxygen plus sodium hits −100). This would show in the EditMode sum test. If it bothers anyone, cap the combined total higher or apply sodium after the clamp.
3. **A fixture's colour lags after a reflood or repaint** because `CacheAreaId` is sticky. This would show in the mp-smoke "repaint a room" step. Re-run `CacheAreaId` on the membership-change event.
4. **Late joiners get the colour before the area cache knows their fixture's room**, so the fixture stays Neutral. This would show in the mp-smoke late-join step. Re-apply when the area/floor cache is first filled, not only on profile change.
5. **The protocol bump lands alongside other work** and an old client connects. This would show in the release's version check. Keep the trailer on the PR that adds the RPC.

## Implementation notes

- **Phase A was written without a Unity editor** (cloud session, no compiler). `compile-run` is the first compile; expect small fixes there.
- **Catalog is code, not a ScriptableObject** (`Assets/Scripts/SS3D/Systems/Area/LightProfiles.cs`). A Resources asset can't be authored blind without hand-written YAML, and a static table is testable in EditMode. Tuning means editing that file. If artists want to tune in the Inspector, move it to an asset with a tier-B recipe.
- **No separate emissive colour per profile.** The glass tint is the profile's light colour divided by Neutral's (`LightProfiles.ComposeNormal`), so a neutral room's glass keeps its material's own emission, exactly as before.
- **Fixtures opt out with `LightPower._followRoomLightProfile`** (on by default, so both existing prefabs follow rooms). It replaces the unused `_applyDepartmentalLightTint`. The stale serialized key on the two prefabs is ignored until they are next saved.
- **Client room lookup:** pure clients never ran `CacheAreaId` before (only the server tick did). `LightPower` now resolves its room on clients from the synced floor cache when it applies Normal and on every `AreaLightProfilesChanged` / `OnAreaVisualsDirty`.
- **Protocol:** `RpcSyncAreaProfiles` replaces `RpcSyncAreaAmbience` and carries ambience and light ids as parallel arrays, and `RpcApplyArea` / `TargetAreaProperties` gained a `lighting` parameter. The PR carries `Protocol-Bump: yes`.
- **Class-size gate:** `AreaSubSystem`, `MapEditorSubSystem` and `MapEditorView` are over the 900-line cap and may not grow. One shared profile channel instead of a second ambience-style RPC, `EditAreaPropertiesCommand` in `Commands/`, the walkable-area scan in `AreaBoundaryEvaluator.CollectWalkableAreaIds` and the room form dropdowns in `MapEditorChrome.AddAreaFormDropdown` keep all three at or below develop. Phase B must do the same for `ScreenEffectsSubSystem` if it is over the cap.
- **Sodium follows the local player object, not the camera transform.** The top-down camera sits above and behind its subject, so its own position can resolve to the next room. `ScreenEffectsSubSystem` tracks `LocalPlayerObjectChanged` like `AmbienceSubSystem`, so ghosts get it too.
- **classic-ministation retag (Q6):** only Hallway and Maintenance (room 7, the gas-pump room) carry a department; Medbay, Bar and Engineering use the Lighting override instead, because a department tag sets the room's default door access and every airlock prefab has `_requireAccess` on (owner's choice). The Syndicate outpost rooms have no department; storage is fluorescent, the plating room sodium, the office cold.
- **Rig look (look-dev round):** every fixture takes its room's colour; in Maintenance the view sits at −60 saturation with only saturation overridden, and it clears when the room goes Dark or the viewer leaves. At −60 the sodium orange is mostly washed out, so Maintenance reads dim brown-grey rather than orange: the cap is the first knob for `tune-values`.
- **Tuned (2026-12-08, owner sign-off):** the first values read too strong for sodium and too weak for the rest. Sodium's `Desaturate` went 0.6 → 0.3 (view at −30), and Warm, Cold and Fluorescent moved further from Neutral (#FFC280, #B8D8FF, #CCF2A0) with a ×1.1 intensity multiplier to make up for the darker colour. Before/after shots were taken in the look-dev round (local `artifacts/lookdev/`, not committed). `visual-check` was the owner's look at Normal; Emergency and Dark run the unchanged fixture path (EditMode-tested), and the room form popover height wasn't looked at separately.
- **The effects Volume overrides only what it drives.** It used to override every `ColorAdjustments` parameter while active, which would drop the gameplay grade's contrast (−29.2) and colour filter for as long as the viewer stands in a sodium room. `visual-check` should compare a maintenance doorway against a hallway for contrast, not only hue.
- The room form gained a fourth dropdown. `visual-check` should look at the popover height.


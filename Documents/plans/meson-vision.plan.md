---
name: Meson vision and the T-ray scanner
overview: Meson goggles, always on while worn, show walls and floors through walls as a green scanner picture within seven tiles; the T-ray scanner (new item, model from SS3D-Art) shows the cable, pipes and disposal under the floor within three tiles and is switched from the ability bar through a new carried-item ability seam on the body. Both draw on the client from cached meshes, at zero cost while not in use
todos:
  - id: carried-abilities
    content: "blind — Systems/Abilities: ICarriedAbilityProvider (Switches: IReadOnlyList<IAbilitySwitch>; ServerTrySet(index, on)); CarriedAbilities NetworkBehaviour on the Human root: watches the hands, pockets, belt and clothing containers of the body the local client owns (not nested storage); per-frame ownership + lock poll (Health.Snapshot.CanUseArms, no EvaGearController reference); rebuilds only when one of those containers changes; registers providers' switches in grant order; owner-only ServerRpc CmdSetCarriedSwitch(container, slot, index, on), bounded and checked on the server (container on this body, slot in range, item there, provider, index, arms lock); listed in OfflineHumanoid.StripNetworking. Commit trailer Protocol-Bump: yes"
    status: completed
  - id: meson-goggles
    content: "blind — MesonGoggles marker component (no state, no switch: always on while worn, owner 2026-12-19); MesonViewState (client): active while the local living owned body wears an item with MesonGoggles in its Glasses slot"
    status: completed
  - id: tray-scanner
    content: "blind — TRayScanner : NetworkBehaviour + ICarriedAbilityProvider: SyncVar On, default off, not saved; offers its switch while held, pocketed, on the belt or worn; a use-in-hand interaction calls the same server path; toggle sound at the item, heard nearby; examine line; TRayViewState (client): active while on and carried by the local living owned body"
    status: completed
  - id: structure-set
    content: "blind — Systems/Vision/MesonStructureSet (client): the 15×15 tiles around the eye; per tile the Turf floor, else the Plenum; Wall generic-type objects whole; MesonFloorPart renderers on airlock and window/glass-panel tiles; cached (mesh, submesh, matrix) groups rebuilt only on a tile step or tile change beside ClientSightTiles.Stamp; Vision.Meson profiler marker"
    status: completed
  - id: tray-set
    content: "blind — Systems/Vision/TRayRevealSet (client): the 7×7 tiles around the eye (Chebyshev 3); objects on the Wire, Disposal, PipeLeft/Middle/Right and PipeManifold layers, read from their MeshFilters (so FishNet's host hiding and the cover forceRenderingOff don't matter); grouped by mesh, submesh and source material (palette _MainTex/_Color through a property block); rebuilt on a tile step or a change on those layers; Vision.TRay marker"
    status: completed
  - id: vision-passes
    content: "blind (code) — in VisionRendererFeature: VisionMesonPass, only while MesonViewState is active: DrawMeshInstanced of the structure set with an unlit instanced scanner shader (normal shading, 1 m world grid, edge lines, fade over the 7th tile) into an R8 + D16 RenderGraph transient; VisionComposite under _VISION_MESON: scene×v + meson×(1−v), v = min(mask, blur). VisionTRayPass, only while TRayViewState is active: DrawMeshInstanced of the T-ray set into the camera colour before the vision composite (so the sight mask still blacks out what's out of sight), unlit palette colour at alpha 0.5, ZTest Always, ZWrite Off. Off = no pass, no target, keyword off. Spike first: DrawMeshInstanced inside a RenderGraph raster pass on MetaStation; fallback single draws"
    status: completed
  - id: tint-and-lift
    content: "blind — while MesonViewState is active: ScreenEffectsSubSystem drives ColorAdjustments colorFilter only (overrideState on that parameter, per screen-effects Pitfall), faint light green; a client-local high-priority StationShading volume override lifts Ambient a little, green-tinted (/tg/ REAL_LOW 4.5, 5/15/5); both weight 0 while off"
    status: completed
  - id: editmode-tests
    content: "blind — EditMode CarriedAbilitiesTests (T-ray slot in hand, pocket, belt, worn, not in a backpack; MesonViewState only for goggles in the Glasses slot; drops on removal and on ownership loss; locked while !CanUseArms with the effect kept; grant order; defaults; out-of-range container/slot/index refused; a body that doesn't carry the item refused); MesonStructureSetTests (Turf over Plenum, walls whole, doors/panes/furniture/pipes excluded, MesonFloorPart included, 7-tile reach); TRayRevealSetTests (underfloor layers only, Chebyshev 3, covered runs included, PipeSurface and furniture excluded)"
    status: completed
  - id: docs-blind
    content: "blind — abilities.md (carried-item seam built: CarriedAbilities, ICarriedAbilityProvider; Pitfalls), fov.md map (meson and T-ray passes, the two sets, budget), screen-effects map line; ENG15 and ENG19 status"
    status: completed
  - id: tray-art
    content: "rig (Blender + Unity) — export SS3D-Art Assets/Models/Items/Functional/Tools/Engineering/TRayScanner.blend to Assets/Art/Models/Items/Functional/Tools/Engineering/TRayScanner.fbx; regenerate the art index (python3 Tools/generate_art_index.py)"
    status: pending
  - id: recipes
    content: "rig — tier-B recipes: MesonGoggles marker on GogglesMeson (clothing Run All); TRayScanner item prefab from the imported model (small, belt slot, Engineering), its examine string, audio collision material and Items.cs entry; AbilityDefinition TRay (lorc/radar-sweep.svg) under Assets/Content/Systems/Abilities/; the Engineer loadout gets a T-ray scanner in a pocket (/tg/ station_engineer.dm r_pocket); CarriedAbilities on Human.prefab via the Human Run All; MesonFloorPart via AirlockSkinSetup, ExternalAirlockSetup and the window/glass-panel recipe; AssetAudit MesonFloorPartAuditTests"
    status: pending
  - id: scenario
    content: "rig — scenarios:Meson (batchmode): Engineer spawn → meson view active, no meson slot, T-ray slot off; switch the scanner through the RPC and see the SyncVar; taking the goggles off ends the meson view; use in hand switches the scanner; the T-ray slot leaves when the scanner goes into a backpack; passes and targets exist only while on; a wall point behind a wall stays out of sight (IsVisible false, examine refused); a covered cable shown by T-ray can't be clicked or examined"
    status: pending
  - id: visual-and-perf
    content: "rig — VisionShots pictures (windowed): mesons on/off at a corner; a hidden airlock shut vs open gives the same picture (region diff); no black ring at the sight edge; T-ray over an intact floor (runs shown within 3 tiles, none behind a wall); Vision.Meson and Vision.TRay CPU and GPU on MetaStation at 1440p High against budget; remote-client hand check with a second MPPM client (the scanner's switch holds, follows a handover, nothing shows on the other client; the host sees covered runs through T-ray too)"
    status: pending
  - id: update-docs
    content: "rig — update-system-docs: maps Verified, ENG15 and ENG19 done, plan todos, slice status"
    status: pending
isProject: false
---

# Meson vision and the T-ray scanner

## Implements

- Catalog rows **ENG19** (meson goggles, added by this plan, tier `expected` proposed) and **ENG15** (T-ray scanner, `expected`) in [expected-content-station.md](../milestones/expected-content-station.md#station-engineer), slice **ENG** of [mvp2-full-shift.md](../milestones/mvp2-full-shift.md).
- [fov.md](../design/fov.md) §6a **Meson vision** and §6b **T-ray scanner** (new), the §1 rule 2 exception; [rendering-lighting.md](../design/rendering-lighting.md) §4 eyewear paragraph (new); [main-hud.md](../design/main-hud.md) §8a switches of worn and carried gear.
- Deviates from /tg/ in two points, recorded in fov.md: a wall seen only through mesons stays out of sight for examine (§6a, owner 2026-12-19), and the T-ray picture stays up instead of pulsing (§6b).
- Owner, 2026-12-19: "add the Meson Goggles/Advanced Meson Scanner functionality … through the abilities menu at the top … similar to tgstation yet still work with our 3D game and not perform terribly". Later the same day: "we already have the T-ray scanner model too, can't we add it in with its vision? And it's called 'Meson Goggles' in SS3D, it might be named incorrectly". So the work is the existing Meson Goggles plus the T-ray scanner. There is no third "advanced" item.

## Starting state

- `GogglesMeson` ("Meson Goggles", green lenses) exists as Glasses-slot clothing with no effect (`ClothingImportSetup.cs:136`), worn by the Engineer loadout (`:221`) and two in the Engineering supply crate (`SupplyCatalogSetup.cs:83`).
- The T-ray scanner model is only in SS3D-Art (`Assets/Models/Items/Functional/Tools/Engineering/TRayScanner.blend`, listed in `art-available-for-import.json`). No item exists.
- The client field of view draws everything out of sight black: a mask pass and a composite in `VisionRendererFeature` ([fov map](../architecture/systems/fov.md)). `ClientSightTiles.Stamp` restamps the tile kinds on each tile step.
- Covered underfloor objects (Plenum, Wire, Disposal, Pipe layers) exist on every client. Remote clients hide them with `forceRenderingOff`. On the host, FishNet turns their renderers off through `UnderfloorCoverCondition` ([tile map](../architecture/systems/tile.md) Pitfalls). Their `MeshFilter`s are there either way.
- The ability bar hosts the EVA gear switches through `IAbilitySwitch` (`EvaGearAbilities`, polled per frame). The item-ability seam is named in [abilities](../architecture/systems/abilities.md) but not built.
- Station shaders read ambient from `_SS3DStationAmbient` (`StationFlatLighting.hlsl`), and it is 0 in play. `ScreenEffectsSubSystem` owns the client-only ColorAdjustments overrides. Five rendering layers are named, and this plan adds none.

## Owner questions

Answered by the owner on 2026-12-19:

1. **The items:** no advanced meson item. SS3D's item is Meson Goggles, and the T-ray scanner comes in with its vision.
2. **A switch on Meson Goggles:** none. "Always on it is then": on whenever worn, as in /tg/.
3. **Examine through mesons:** "go with what you think is best". Not allowed: fov.md §6's one line of sight stays strict.
4. **ENG19's tier:** the same answer, so `expected` (MVP2b, ENG slice), beside ENG15.
5. **Smaller calls**, followed unless overridden:
   - the name stays "Meson Goggles" rather than /tg/'s "optical meson scanner" (`meson-goggles`);
   - the meson reach is 7 tiles, from /tg/'s 15 × 15 view (`structure-set`);
   - the scanner look: unlit green, normal shading, a 1 m grid and edge lines (`vision-passes`);
   - the T-ray picture is steady while on, where /tg/ pulses it (`vision-passes`);
   - the size of the meson tint and of its ambient lift (`tint-and-lift`);
   - the scanner's switch state is not saved across a load (`tray-scanner`);
   - the meson goggles have no lens glow; the T-ray scanner makes a quiet sound when switched, as in /tg/ (`tray-scanner`).

## Design changes

| Rule | Source | Doc and section |
|---|---|---|
| Meson goggles show walls, floors, exposed plating and doorway/window floors through walls within seven tiles as an unlit green scanner picture; never objects, doors, furniture, people or items | /tg/ `code/modules/mob/living/living.dm` `update_sight` (`TRAIT_MESON_VISION` → `SEE_TURFS`); `code/__DEFINES/hud.dm` `SQUARE_VIEWPORT_SIZE` | fov.md §6a (new), §1 rule 2, §7 row, §8 note, §9 bullet |
| Mesons tint the world faintly green and lift darkness a little, for the wearer only; the HUD is not tinted | /tg/ `_glasses.dm` `wearable_client_colour`, `color_cutoffs`; `living.dm` `LIGHTING_CUTOFF_REAL_LOW` | fov.md §6a; rendering-lighting.md §4 (new paragraph) |
| A wall seen only through mesons is still out of sight | owner 2026-12-19 (departure from /tg/) | fov.md §6a |
| Meson goggles are always on while worn, with no switch | owner 2026-12-19; /tg/ `_glasses.dm` `clothing_traits` | fov.md §6a |
| The T-ray scanner shows underfloor runs within three tiles, faint, only under floors in sight; not clickable; works while carried on you; starts off; steady, not pulsing | /tg/ `code/game/objects/items/devices/scanners/t_scanner.dm` `t_ray_scan`, `toggle_on`, `attack_self` | fov.md §6b (new), §7 row |
| Gear you wear or carry on you puts its switches on the ability bar, locked while the arms can't work them | /tg/ `code/datums/actions/item_action.dm` `check_flags` | main-hud.md §8a |

## Decision log

| # | Decision | Tag | Source |
|---|---|---|---|
| 1 | Rules live in new fov.md §6a and §6b; one line each in main-hud §8a and rendering-lighting §4 | adaptation | fov.md §9 had mesons out of scope |
| 2 | Items: the existing Meson Goggles and a new T-ray scanner; no advanced goggles, no night mesons | owner | owner 2026-12-19; `engi_nodes.dm` night_vision (research only) |
| 3 | Meson Goggles: always on while worn, no switch; T-ray scanner: one switch, off by default | owner + tg | owner 2026-12-19; `_glasses.dm:93` passive traits; `t_scanner.dm` `var/on = FALSE` |
| 4 | Mesons show walls (steel, reinforced, plated girder), floors, exposed plating, doorway and window floors; not doors, panes, girders, lattice, furniture, machines, mounts, underfloor, people, items | tg | `living.dm:2071` `SEE_TURFS` |
| 5 | Meson reach 7 tiles, one-tile fade, black beyond whatever the zoom | tg | `hud.dm:21` `SQUARE_VIEWPORT_SIZE` |
| 6 | Unlit green scanner picture with normal shading, grid and edges; faint world tint, HUD untinted | taste + tg | `_glasses.dm:86` `wearable_client_colour` |
| 7 | Small green ambient lift in sight for the meson wearer; no night vision | tg (+ taste for numbers) | `living.dm:2072` `LIGHTING_CUTOFF_REAL_LOW`; `_glasses.dm:96` |
| 8 | Meson-drawn tiles stay out of sight (IsVisible, examine, pointing, action lines) | owner | owner 2026-12-19; departure from /tg/; fov.md §6 |
| 9 | The meson picture never samples scene colour; nothing that moves or changes state is in it | tg + adaptation | `SEE_TURFS`; fov.md §1 rule 4 |
| 10 | Meson effect, lift and tint only while worn in the Glasses slot of the local living owned body | tg | `clothing_traits` apply while worn |
| 11 | T-ray works while on and held, pocketed, on the belt or worn; not in a bag | tg | `t_scanner.dm` `scan()` → `t_ray_scan(loc)` needs a mob `loc` |
| 12 | T-ray shows Wire, Disposal and Pipe-layer objects within Chebyshev 3 tiles at half opacity in their own colours; only under floors in sight; not clickable | tg + adaptation | `t_ray_scan` `orange(distance = 3)`, `MA.alpha = 128`, images |
| 13 | T-ray picture steady while on, not a 2 s pulse | taste | `t_ray_scan` `flick_time` |
| 14 | T-ray switched from the bar and by use in hand; quiet sound heard nearby | tg + owner | `t_scanner.dm` `attack_self`, `toggle_on` `playsound`; owner 2026-12-19 (ability bar) |
| 15 | The scanner's switch is locked while `!CanUseArms`; the effect stays while locked | tg | `item_action.dm:4` `check_flags` gates the button only |
| 16 | State on the item, follows a handover, not saved | tg + taste | `t_scanner.dm` `on`; item state |
| 17 | Meson goggles give no feedback beyond the view; others see nothing | tg | `_glasses.dm` `/meson` (no action, no toggle) |
| 18 | Supermatter madness immunity dropped | SS3D | electricity.md out of scope (hallucinations) |
| 19 | Engineer spawns with a T-ray scanner in a pocket and keeps Meson Goggles; Engineering crate unchanged | tg | `station_engineer.dm:61` `r_pocket = /obj/item/t_scanner`; `ClothingImportSetup.cs:221` |
| 20 | Cut: engineering scanner goggles, night mesons, borg meson, welding eye cover, lens glow, examine through mesons, persistence of switches | owner + taste | owner 2026-12-19; scope |
| 21 | ENG19 added, tier `expected`; ENG15 built here | owner | owner 2026-12-19 |
| 22 | `MesonGoggles` is a plain marker; `TRayScanner` is a NetworkBehaviour with a SyncVar; other clients render nothing from it; Protocol-Bump | SS3D | AGENTS.md networking |
| 23 | `CarriedAbilities` NetworkBehaviour on the Human root over hands, pockets, belt and clothing (not nested storage): per-frame ownership and lock poll, rebuild on container change, owner-only `CmdSetCarriedSwitch`, server bounds and checks; in `OfflineHumanoid.StripNetworking` | SS3D | abilities.md item seam and Pitfalls; `EvaGearController` ServerRpc shape |
| 24 | `MesonStructureSet`: 15 × 15 tiles, Turf else Plenum, Wall types whole, `MesonFloorPart` floors; rebuilt on a tile step or change | tg + SS3D | `TileLayer.cs`; tile.md airlock floor halves |
| 25 | `TRayRevealSet`: 7 × 7 tiles, underfloor layers read from MeshFilters, so neither FishNet's host hiding nor the cover hide needs to change | adaptation + SS3D | tile.md Pitfalls (`UnderfloorCoverCondition`, `forceRenderingOff`) |
| 26 | `VisionMesonPass` into an R8 + D16 transient, blended by the composite; `VisionTRayPass` into camera colour before the composite, so sight still applies | adaptation + SS3D | systems/fov.md; rendering.md GPU Resident Drawer |
| 27 | Both passes use DrawMeshInstanced from cached sets; no rendering-layer bits used | SS3D | systems/fov.md Pitfall (R8, five named) |
| 28 | Budget: zero while off; meson on: GPU ≤ 0.3 ms at 1440p High, CPU ≤ 0.1 ms per tile step; T-ray on: ≤ 0.05 ms each; MetaStation; spike first, single draws as fallback | taste | M13 budget, systems/fov.md Pitfalls |
| 29 | Tier-B recipes for the components, the T-ray prefab, the ability assets, the loadout, `CarriedAbilities`, `MesonFloorPart` | SS3D | agent-first composition; editor tooling tiers |
| 30 | The T-ray model is exported from SS3D-Art's `.blend` to FBX under `Assets/Art/`, then the art index is regenerated | SS3D | art-asset-index.md import steps |
| 31 | Tests as in **Done when** | SS3D | testing philosophy |
| 32 | Built simpler than planned: one switch per carried item (`ICarriedAbilityProvider` in `Systems/Inventory/Items`, not `Systems/Abilities`, since Abilities may use only Inputs); the press is `CmdToggle(NetworkObject)`, and the server finds the item in this body's containers again instead of taking container, slot and index | adaptation | SystemsFolderCycleTests; no carried item has two switches yet |
| 33 | The lens tint is in the meson composite (`LensTint`) and the dark lift a `_SS3DEyewearAmbient` global added in `StationFlatLighting.hlsl`, not ColorAdjustments and a StationShading volume: no volume weight to manage, and the tint is off exactly when the composite's meson pass is | adaptation | rendering-lighting.md §4 |
| 34 | T-ray draws its runs flattened just over the floor, depth tested (not ZTest Always), so a person or a crate still hides the pipe under it; stencil bit 7 keeps a run's overlapping triangles from stacking | adaptation | fov.md §6b "only under floors in sight" |
| 35 | PipeManifold is left out of the T-ray set: `TileUnderfloorVisibility` doesn't hide it, so it is already in sight above the floor | SS3D | TileUnderfloorVisibility.IsUnderfloorLayer |
| 36 | EditMode covers the pure rules (`MesonVisionTests`); the body-side checks the plan listed for `CarriedAbilitiesTests` (refused when not carried, locked, ownership loss) need a spawned body, so they move to `scenarios:Meson` | adaptation | testing philosophy: test where the behaviour lives |

## Phases

**Blind** (no running game):

1. `carried-abilities`, `meson-goggles`, `tray-scanner`.
2. `structure-set`, `tray-set`, then `vision-passes` (code and shaders; its spike needs the rig and runs first in phase 4), `tint-and-lift`.
3. `editmode-tests`, `docs-blind`. Validate with `Testing/ui/validate.sh --steps compile,editmode`.

**Rig** (one visit to the owner's machine):

4. The `vision-passes` spike, `tray-art`, then `recipes`.
5. `scenario`, `visual-and-perf`, `update-docs`. Validate with `--steps compile,editmode,scenarios:Meson,visual` plus `scenarios:VisionShots` in a windowed Editor.

## Done when

| Check | Lane | Tier |
|---|---|---|
| An Engineer spawns wearing mesons (view on, no slot) and a T-ray scanner off in a pocket, whose slot and key switch it | rig | scenario `scenarios:Meson` |
| Slot rules: where each item must be, drops on removal and death, lock without arms (effect kept), grant order, defaults | blind | EditMode `CarriedAbilitiesTests` |
| The server refuses a switch for an item the caller doesn't carry, and out-of-range containers, slots or indices | blind | EditMode `CarriedAbilitiesTests` |
| Walls and floors behind a wall show as the scanner picture within 7 tiles; doors, furniture, people and items don't; the picture is the same with a hidden airlock shut or open | blind + rig | EditMode `MesonStructureSetTests`; `VisionShots` region diff |
| Every airlock and window floor half carries `MesonFloorPart` | rig | AssetAudit `MesonFloorPartAuditTests` |
| T-ray shows covered cable and pipes within 3 tiles under floors in sight, on a remote client and on the host, and nothing behind a wall | blind + rig | EditMode `TRayRevealSetTests`; `VisionShots`; hand check |
| A meson-drawn wall and a T-ray-drawn cable are not clickable or examinable | rig | scenario `scenarios:Meson` |
| Sight fades into the meson picture with no black ring; tint and lift only while on | rig | `VisionShots` (visual) |
| Off costs nothing; on stays within budget on MetaStation | rig | `VisionShots` `Vision.Meson`, `Vision.TRay` + GPU timing |
| A remote client's scanner switch holds, follows a handover, and shows nothing on other clients | rig | hand check, second MPPM client |

## Risks

1. **`DrawMeshInstanced` in a RenderGraph pass misses the GPU budget, or misbehaves on some backend.** The spike on MetaStation shows it first, and single draws from the cached sets are the fallback.
2. **Underfloor materials may not all follow the palette convention** (`_MainTex` × `_Color`), so some runs draw in the wrong colour through T-ray. The first T-ray picture shows it. Fall back to a flat per-layer colour.
3. **Character materials may not read `_SS3DStationAmbient`.** If so, the meson lift brightens walls but not people. Check in the first rig visit with one look in a dark room.
4. **The tile step is already over M13's 0.5 ms** (systems/fov.md Pitfalls), and two set rebuilds add to it. The markers measure them separately. Move the rebuilds into Burst beside `VisionRooms.Fill` if needed.
5. **Adding `CarriedAbilities` to Human.prefab** may break the offline preview body. `OfflineHumanoidTests` goes red at once.

---
name: Poster hanging
overview: Hang the rolled poster item on a wall face, take it down whole with wirecutters and hang it again, or rip it down by hand, as in /tg/station
todos:
  - id: hang-rules
    content: "blind: PosterHangRules: FaceFor(wallCell, actorCell) (cardinal only, diagonal refused), CanHangOn(wallName) (girder stages refused), refusal strings"
    status: completed
  - id: rolled-poster
    content: "blind: RolledPoster on the item: SyncVar kind name (TileObjectSo NameString), default PosterVertical, unresolved kind falls back with a warning, IPersistentSetup (null at default), IExamineNameProvider \"rolled poster - <kind>\""
    status: completed
  - id: hang-interaction
    content: "blind: RolledPoster's held-item hang: DelayedInteraction 3.7 s, WallWork, silent (owner dropped the /tg/ hang sound); server re-checks stance, wall and hand at completion; ConstructionService.TryPlaceTile(kind, wall, face) then despawn the item only on success"
    status: completed
  - id: give-or-drop
    content: "blind: AssemblyItemSpawner.GiveOrDrop(Item, Hand, Vector3) factored out of DeliverStack (free hand, else PlaceLooseAt at the user's feet)"
    status: completed
  - id: wall-poster
    content: "blind: WallPoster on wall posters: instant Take down (wirecutters, tool sound) returning a RolledPoster of this kind; instant Rip down (empty hand, plain Help click and radial, rip sound, action message); both TryClearTile(WallMountLow, dir) from the front cell only; IExamineDescriptionProvider hint line"
    status: completed
  - id: action-message
    content: "blind: ActionMessageKeys.PosterRip (action.poster_rip) with its config entry, viewers in sight plus the actor's self-line"
    status: completed
  - id: sounds
    content: "blind: import /tg/ poster_ripped.ogg as Assets/Art/Sound/Items/Posters/TG/PosterRip.ogg, a CC-BY-SA-3.0 row in ATTRIBUTIONS.md (poster_being_created.ogg dropped by the owner)"
    status: completed
  - id: recipe
    content: "blind: PosterPrefabRecipe (idempotent, under SS3D → Construction → Run Content Prefab Recipes): WallPoster on every prefab under WallMounts/Posters, RolledPoster on the Poster item"
    status: completed
  - id: editmode-tests
    content: "blind: EditMode PosterTests: every poster tile resolves, is WallMountLow and isLarge; default kind; FaceFor and CanHangOn; build-check refusals (window, occupied face, isLarge neighbour); RolledPoster setup round-trip and name; every poster prefab has a collider, Selectable and WallPoster"
    status: completed
  - id: docs
    content: "blind: tile.md Posters bullet, systems/construction.md (poster verbs, Posters folder), examine.md note on the item's name, ATTRIBUTIONS; mark AST12 partial/done"
    status: completed
  - id: run-recipe
    content: "rig: run the recipe menu, commit the ~50 one-component prefab diffs and the item"
    status: completed
  - id: examine-strings
    content: "rig: run by PosterPrefabRecipe (run-recipe): PosterVertical becomes Lusty Xenomorph with /tg/'s desc, the item a Rolled poster, and the hint key; check the table diff"
    status: completed
  - id: scenarios
    content: "rig: PlayMode PosterScenarios (NUnit category Posters, step scenarios:Posters): hang, cut, back in hand, hang again; rip; diagonal stance refused; occupied face refused"
    status: completed
  - id: mppm
    content: "rig: mppm:posters (Testing/multiplayer/mppm/posters-host.txt, posters-client.txt): host hangs and the client sees it; host cuts and the client sees it gone; client rips and the host sees it gone. Cancelled: the owner's 2026-12-19 rule (#1901) keeps MPPM for session lifecycle, authority under latency and visibility, not one feature's replication"
    status: cancelled
  - id: hover-check
    content: "rig: in round, hover and click reach a hung poster ahead of the wall's collider on classic, panelled and dual-grid faces; fix if not"
    status: completed
---

# Poster hanging

## Implements

- **Catalog row** AST12 in [expected-content-station.md](../../milestones/expected-content-station.md) (Assistant), added by this plan: tier `later`, Slice MVP3 **(proposed)**. No milestone slice links it yet: MVP3 has no slice doc, and gates are the owner's.
- **Design**: [construction.md](../../design/construction.md) §9c Posters, added by this plan from /tg/ `code/game/objects/effects/posters/poster.dm`.
- **Deviates from** nothing in a design doc. The adaptations from /tg/ (the poster stays in hand until it's up, face slots for "no room") are recorded in §9c.

## Starting state

- One poster item, `Assets/Content/WorldObjects/Items/Functional/Generic/Poster.prefab` (Item, Selectable, SimpleExaminable; rolled mesh from `Posters.fbx`, `PosterLustyXeno.mat`). No map, loot table or vendor holds it.
- About 50 wall posters under `Assets/Content/WorldObjects/Structures/WallMounts/Posters/{Vertical,Horizontal}`: standalone prefabs with PlacedTileObject, WallMountStandoff, ImageExaminable and Selectable. Their tile assets are WallMountLow, `isLarge`, `indestructible`. Only the map editor places them.
- `PosterVertical` already shows the Lusty Xeno art and is placed on the shipped maps (classic-ministation ×17, Firststation ×6), with the examine name "Vertical Poster".
- Nothing in game places or removes a wall mount from an item. `TileAssemblyHost` doesn't resolve wall mounts, and assembly's PlaceTile takes no face. `ConstructionService.TryPlaceTile(so, world, Direction, …)` and `TryClearTile(world, layer, dir)` do take a face.

## Owner questions

None block the build. The build follows each recommendation.

1. **Gate for AST12?** Recommendation: MVP3, as for other `later` rows. Touches: the catalog row only.
2. **Ripped-poster art later?** /tg/ leaves a "ripped poster" that wirecutters then clear. Recommendation: rip leaves nothing for now; add a `PosterRipped` wall mount when art exists. Touches: `wall-poster`. **Answered 2026-12-19:** the owner modelled `PosterRipped` in SS3D-Art's `Posters.blend`; rip now leaves it and wirecutters clear it.
3. **Keep the plain-click rip?** /tg/ rips on any empty-hand click; in 3D a stray click is easier. Recommendation: keep it (/tg/), and revisit if testers rip by accident (the fallback is radial-only, one priority change). Touches: `wall-poster`.
4. **Should the map editor refuse low mounts on girders too?** Girders count as walls in `BuildChecker`, so only the hang refuses them. Recommendation: leave the editor alone. Touches: `hang-rules`.
5. **Library label.** The map editor still lists `PosterVertical` as "Poster Vertical" (it uses asset names), while the game calls it Lusty Xenomorph. Recommendation: leave it. Touches: `examine-strings`.

## Design changes

- [construction.md](../../design/construction.md) **§9c Posters** (new), from /tg/ `poster.dm`: one rolled item for every kind (`/obj/item/poster`, `contraband.dm` `rolled_poster`); hanging rules and 3.7 s (`interact_with_atom`, `PLACE_SPEED`); wirecutters (`wirecutter_act`); ripping (`attack_hand`, `tear_poster`); front cell only (`fov.md`); out-of-scope list.

## Decision log

| # | Decision | Tag | Source |
|---|---|---|---|
| 1 | One generic poster item carries its kind; wirecutters on any wall poster return it set to that kind | tg | `poster.dm` `/obj/item/poster` `Initialize`, `return_to_poster_item` |
| 2 | Every kind looks the same in the hand (rolled mesh, current material); only the name differs | tg | `contraband.dm` `poster_item_icon_state = "rolled_poster"` |
| 3 | Lusty Xeno is the existing `PosterVertical` kind; no new prefab, no map migration; it is the item's default kind | taste | shipped station templates place `PosterVertical` |
| 4 | `PosterVertical` is named "Lusty Xenomorph" with /tg/'s desc | tg | `contraband.dm` `/obj/structure/sign/poster/contraband/lusty_xenomorph` |
| 5 | Item name "rolled poster - <kind>" via `IExamineNameProvider`; generic desc | adaptation | SS3D has no contraband/official split; `IExamineNameProvider.cs`, `DisposalConstruct` |
| 6 | A kind that no longer resolves falls back to `PosterVertical` with a warning | taste | — |
| 7 | The face is toward the player's cell; stand directly in front; diagonal refused | tg | `poster.dm` `interact_with_atom` (`get_dir`, `GLOB.cardinals`) |
| 8 | Finished walls only (any wall kind, panelled or not); windows, doors and girders refused; girder check lives in the hang only | tg / taste | `isclosedturf` in `interact_with_atom`; `BuildChecker.NoLowMountOnWindow` |
| 9 | Occupancy is `BuildChecker` on WallMountLow (one per face, `isLarge` neighbours) | adaptation | `BuildChecker.cs` (`LargeWallMountOverlap`); /tg/'s three-object count is 2D |
| 10 | 3.7 s delayed hang, ring, WallWork pose; item stays in hand; place on completion; cancel changes nothing; no ghost | tg / adaptation / taste | `PLACE_SPEED 37`; /tg/ puts it up early only for its unroll flick |
| 11 | Two hangers: server re-checks at completion and refuses the second | adaptation | follows from 10 |
| 12 | Wirecutters: instant, tool sound, free hand else at the user's feet, Help intent, click and radial | tg | `wirecutter_act`, `roll_and_drop` |
| 13 | Rip: instant, plain Help click with an empty hand and radial; leaves `PosterRipped` showing the torn kind's print, which wirecutters clear and which keeps the face until then; Harm swings as usual | tg | `attack_hand`, `tear_poster`, `/obj/structure/sign/poster/ripped`; owner's mesh 2026-12-19; `examine.md` (examine is not a click) |
| 14 | Hang, cut and rip from the front cell only | SS3D | `fov.md` "Wall-mounted things belong to the floor in front of them" |
| 15 | Anyone the interaction pipeline lets act; rip needs an empty hand; no NPCs | SS3D | `interactions-runtime.md` |
| 16 | The wall going deletes the poster (existing cascade); `indestructible` stays | adaptation / taste | `BuildChecker.GetToBeClearedLocations`; /tg/ `atom_mounted` drops a non-rehangable sign (`_signs.dm` `atom_deconstruct`) |
| 17 | Horizontal kinds follow the same rules | SS3D | poster tile assets |
| 18 | Out of scope: shard trap, mood, holiday, random, contraband trait, printing, burning | taste | — |
| 19 | No in-round source this pass; catalog row AST12, Slice MVP3 (proposed) | taste | catalog convention ("`later` rows wait for MVP3") |
| 20 | Hanging is silent, /tg/ rip sound on rip; CC-BY-SA-3.0 | tg / owner | `sound/items/poster/poster_ripped.ogg`; the owner dropped `poster_being_created` as a mechanical whir that doesn't fit paper (2026-12-19) |
| 21 | Rip sends `action.poster_rip` to viewers, with a self-line; hang and cut send none | tg / taste | `tear_poster` `visible_message`; action-messages system |
| 22 | Hang refusals show on the ring; instant verbs are simply not offered when refused | SS3D | `interactions-runtime.md` (refused Start tells the client) |
| 23 | Wall posters get one examine hint line via `IExamineDescriptionProvider`, string in the Examine table | SS3D / taste | `ExamineContentResolver.cs` |
| 24 | Hang is a held-item interaction (`RolledPoster`) calling `ConstructionService.TryPlaceTile` directly, not an assembly step | SS3D | `construction.md` map (WallPanels precedent); `ConstructionService.cs` |
| 25 | Take down and rip live on `WallPoster`; return via `SpawnDropped` plus a new `GiveOrDrop(Item, …)` | SS3D | `AssemblyItemSpawner.cs`; `GiveReturns` can't carry a kind |
| 26 | Server authority: rules at start and completion; place first, despawn the item only on success | SS3D | `interactions-framework.md` (server-only `Start`) |
| 27 | Kind is a SyncVar plus `IPersistentSetup`; a hung poster saves as a tile | SS3D | `persistence.md` object setup |
| 28 | Idempotent `PosterPrefabRecipe` adds the components; prefabs are standalone | SS3D | `2026-07_agent-first-composition.md`, `WallPanelRecipe` |
| 29 | Mid-round placement reaches observers through TileMap; hover reach checked in rig | SS3D | `tile.md` (WallMountStandoff `TurfObserver`) |
| 30–32 | EditMode `PosterTests`, PlayMode `scenarios:Posters`, MPPM `mppm:posters` (cancelled 2026-12-19, #1901) | SS3D | `Testing/ui/validate.py`, `Testing/multiplayer/mppm/assembly-*` |

## Phases

### 1. Blind (no Unity needed)

1. `hang-rules`: pure rules first, with their EditMode tests.
2. `give-or-drop`, `rolled-poster`, `hang-interaction` in `Assets/Scripts/SS3D/Systems/Construction/Posters/`.
3. `wall-poster`, `action-message`, `sounds`.
4. `recipe`, `editmode-tests`, `docs`.

Validate with `Testing/ui/validate.sh --steps compile,editmode`.

### 2. Rig (one editor visit)

`run-recipe`, `examine-strings`, then `scenarios`, `mppm` and `hover-check`. Validate with `--steps compile,editmode,scenarios:Posters`.

## Done when

| Check | Lane | Tier | Todos |
|---|---|---|---|
| Holding the Lusty Xeno poster in front of a wall, a 3.7 s hang puts it on that face | rig | PlayMode | `hang-interaction`, `scenarios` |
| Wirecutters take it down into a free hand, named "rolled poster - Lusty Xenomorph", and it hangs again | rig | PlayMode | `wall-poster`, `give-or-drop`, `rolled-poster`, `scenarios` |
| An empty-hand click rips it, leaving a remnant with the torn kind, and wirecutters clear that | rig | PlayMode | `wall-poster`, `scenarios` |
| Diagonal stance, window, girder, occupied face and `isLarge` neighbour are refused | blind + rig | EditMode, PlayMode | `hang-rules`, `editmode-tests`, `scenarios` |
| Any map poster cut down returns an item of its own kind | blind | EditMode | `rolled-poster`, `editmode-tests` |
| A remote client sees the hang, the takedown and a rip | rig | by hand (MPPM cancelled, #1901) | `mppm` |
| A loose poster keeps its kind across a save | blind | EditMode | `rolled-poster`, `editmode-tests` |
| Hover and click reach a hung poster on classic, panelled and dual-grid faces | rig | hand test (collider reach isn't covered by a scenario) | `hover-check` |

## Risks

1. **The wall's collider stands in front of the poster**, so hover and clicks land on the wall (the map editor hit this: `tile.md` "Dropper / Select / Move missed wall mounts"). Shows at `hover-check`; test it first in the rig visit.
2. **A plain empty-hand click may already belong to something on a wall** (a verb on `WallPanels` or the wall itself). Shows in `scenarios` if the rip isn't the one picked; check the priority against the wall's own verbs.
3. **`isLarge` refuses more faces than players expect** next to light switches and air alarms. Shows in play; the fallback is dropping `isLarge` for the hang check only.
4. **The kind's name lookup needs `TileSubSystem` on clients** before the item shows a name. Would show as a bare "rolled poster" on a late joiner.
5. **Instant verbs reach a poster that a cascade just deleted** (a wall destroyed mid-click). The server's `TryClearTile` fails safely; the scenario checks no item is handed out.

## Implementation notes

The blind lane landed on 2026-12-19. The same day, headless Unity on the worktree ran the recipe (63 wall posters, the item, the strings and sounds), the full EditMode suite (12,255 passed, 0 failed) and `PosterScenarios` (3 of 3). `mppm:posters` was cancelled by the owner's MPPM rule the same day (#1901).

After the owner tried it in game (2026-12-19), hanging went silent and the rip leaves the owner's `PosterRipped` mesh, exported into `Posters.fbx` with settings (recorded in the construction map's Pitfalls) that keep the three existing meshes identical (bounds checked in Unity). Then the full EditMode suite ran (12,266 passed; the map editor catalog and the damage audit's list needed the new tile, both since fixed and rerun) and `PosterScenarios` passed 3 of 3, rip and clear included. Not covered by a test: hanging on a face that holds a remnant (the face's build check refuses it as "no room").

The owner then split the ripped mesh by shape (2026-12-19): `PosterRipped` became `PosterVerticalRipped` (renamed in Unity, so its GUIDs stayed) and `PosterHorizontalRipped` was added for the three landscape posters, each wall poster naming its remnant in `WallPoster.RippedTile`.

- **Refusals are action lines, not ring text.** `DelayedCancelReason` has no free text, so "Hang poster" is offered on any wall in reach and a refused start or completion warns the player (`action.poster_not_in_line`, `action.poster_not_a_wall`, `action.poster_no_room`), as /tg/'s balloon alerts do. Take down and rip are simply not offered away from the front cell.
- **The rip line names no poster** ("X rips down a poster in a single, decisive motion!"): the poster despawns in the same step, before viewers would format its name.
- **The recipe writes the examine strings** (Lusty Xenomorph, Rolled poster, the hint), so `examine-strings` is part of `run-recipe`.
- **Examine text lives in Examine.** The name and hint providers are `RolledPosterExamineName` and `WallPosterExamineHint` in `Systems/Examine`, beside `RolledPoster` and `WallPoster`: implementing them in Construction added a Construction ↔ Examine folder cycle (G4 ratchet, 51 of 50).
- **Hover:** the selection pick reaches a hung poster ahead of its wall (`PosterScenarios.HungPoster_IsWhatTheCursorPicks_OverItsWall`, on a classic wall); panelled and dual-grid faces aren't covered by a scenario.
- **Scenarios** run in the `Construction` category, not a separate `Posters` one, like the other construction scenarios. An occupied face is checked in EditMode (`PosterTests.ATakenFace_OrATakenFaceBeside_IsNoRoom`), not in a scenario.
- **Sounds** were imported with fixed GUIDs (`PosterAudioTrackIds`); the recipe registers them in the Sounds database.

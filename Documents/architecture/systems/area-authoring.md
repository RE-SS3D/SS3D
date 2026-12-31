> Parent map: [area.md](area.md)
> Status: partial
> Verified: 5bd647ee7 — 2026-12-30

# Area authoring

## Overview

**Scripts → Rooms** uses the existing editor toolbar: Construct paints the room selected in the palette; the New room palette entry (large + indicator) creates and paints a room as one undo step; generated names use the first unused Room 1 / Room 2 / … label. Select opens properties, Dropper picks a room and returns to Construct, and Delete erases membership. Rooms need no APC. Drag paints a line; Shift-drag fills a rectangle; Escape or switching tools cancels. A colored preview precedes the server edit. Painting skips walls and space; floor and door tiles accept membership. Delete works on any tile, so a room whose floor was deleted first can still be erased: one tile of a room with no floor left takes all of it. Properties also use the shared history. Deleting/replacing a room’s last floor/door tile retires its metadata and residual wall-origin IDs; undo restores the whole room. Partial erasure keeps the room. Palette selection centers the orbital camera on the room, preserving angle and zoom.

The first room creation/paint freezes the existing APC-generated partition as authored data. Authored maps never geometrically reflood on wall damage, APC placement/removal or template restore. Wall-mounted APCs link through the same front-facing tile rule as lights (even without a wall present); their physical origin remains the wiring/save identity. Non-mounted APCs use their walkable origin or facing tile, with at most one per room. Removing an APC leaves the room and its metadata intact; its local power becomes unavailable. A paint stroke that would add an APC to a room that already has one is rejected atomically. A room that already shares APCs (an APC placed into it after painting) does not block other strokes, and Map Check flags it as "N APCs in <room>" with the extra APC's position.

Room controls and Layer View Mode both use `MapEditorView.SwitchRow` via `AddSwitchRow`, including the same track/thumb USS; department mode shows read-only access bits and preserves the custom override. Areas is a separate default-off layer with chunk meshes and room-name labels. Scripts markers follow the Scripts category; Rooms keeps Areas enabled across Construct/Select/Dropper/Delete; leaving the category hides it. The owner manually accepted room authoring in the editor on 2026-10-31; hand tests of the Room tool in a release build remain ([playing-together.md](../../milestones/playing-together.md) T6).

## Start here

- `Assets/Scripts/SS3D/Systems/Area/AreaPaintingService.cs` — membership validation, reversible strokes, APC linking, metadata capture/restore
- `Assets/Scripts/SS3D/Systems/Area/AreaAuthoring.cs` — AreaSubSystem authoring API, mutation invalidation, map reset
- `Assets/Scripts/SS3D/Systems/Tile/MapEditor/MapEditorAreaPainting.cs` — drag input, bounded stroke geometry, admin RPCs, creation/stroke undo wrappers
- `Assets/Scripts/SS3D/Systems/Tile/MapEditor/MapEditorArea.cs` — selection, room metadata RPCs and undo
- `Assets/Scripts/SS3D/Systems/Tile/MapEditor/UI/MapEditorAreaView.cs` — brush controls, room form (name, Department, Ambience, Lighting, access; dropdowns via `MapEditorChrome.AddAreaFormDropdown`), name labels
- `Assets/Scripts/SS3D/Systems/Tile/MapEditor/Commands/EditAreaPropertiesCommand.cs` — the room form's apply as one server-local undo step
- `Assets/Scripts/SS3D/Systems/Tile/MapEditor/MapEditorAreaOverlay.cs` — membership mesh and stroke preview
- `Assets/Scripts/SS3D/Systems/Tile/SavedObjects/SavedAreaRecord.cs` — optional `authored` / `noApc` flags

## Extension points

- `AreaSubSystem.TryPaintArea` delegates to the production painting service; server RPCs authorize before accessing it.
- `AreaPaintingService.AreaPaintChange` reverts the complete stroke including whether the map was already authored.
- Chunk `areaIds` already persist tile membership. `SavedAreaRecord.authored` and the area chunk’s `authored` flag prevent restore-time reflood (the chunk flag survives deletion of the final room); `noApc` keeps unpowered rooms out of the APC-position lookup. The flat legacy map carries `hasAuthoredAreas` through migration. Empty authored maps remain empty; missing flags preserve legacy APC-default behavior; no envelope schema bump is required for these additive fields.
- Only records with floor/door membership are broadcast into the room-name palette. Map clear resets registries, authored state, buffered area/name/profile (ambience + light)/lighting snapshots and client editor selection. Do not leave records from the previous map alive.
- Membership changes invalidate device, electricity and atmos membership indexes and refresh lighting/visual snapshots.
- Room RPCs authorize through `MapEditorPermissions.TryAuthorize` and execute commands with the caller's `ClientId`, so open-build players can undo only their own strokes/properties. Map Check re-validates automatically after a room paint.

## Pitfalls

- **Saved painted IDs disappear on load:** chunks already store membership, but deferred APC flood used to overwrite it. Authored records must suppress all geometric rebuild entry points, including deferred restore and APC removal.
- **One shared room locked every stroke:** `TryPaint` used to count every APC on the map, so placing a second APC into an authored room (placement is unchecked) made every stroke anywhere fail with "A room can have only one APC". The check now compares per-room APC counts before and after the stroke and rejects only a room whose count grows past one. Hit 2026-11-11 (bug report 6, [#255](https://github.com/henkhooft/SS3D/issues/255)).
- **Membership outlives the floor:** deleting a tile's plenum keeps its room id, so rebuilding brings the room back. Code that edits membership can't assume a floor: `TryPaint` skipped tiles without one for erasing too, and such a room couldn't be deleted (playtest, 2026-12-30).
- **Room drafts reset on a toast:** `RefreshPopover` recreates controls; keep the room popover mounted during unrelated chrome refreshes.
- **Blank text / white controls in builds:** runtime panels do not inherit the Editor theme. Room styles explicitly provide font, text colors, field geometry and pill appearance.

## Tests

`Assets/Scripts/Tests/EditMode/Area/AreaPaintingTests.cs`: transfer/erase undo, walls/space, APC relinking/removal, atomic multi-APC rejection, an existing shared-APC room not blocking other strokes, metadata + chunk membership JSON round-trip, legacy defaults and bounded stroke geometry. `MapEditorAreaViewTests` covers labels, layer/category state, shared layer/room switches, room palette controls and read-only department access. Run with `Testing/ui/validate.sh --steps compile,editmode`. Release-build dogfood (milestone A2.5) remains owner-run.

## Depends on / Used by

- **Depends on:** [tile](tile.md), [persistence](persistence.md), [id-access](id-access.md), [area](area.md)
- **Used by:** [map editor slice](../../milestones/playing-together.md) T6

## Related docs

- Design (read-only): [area](../../design/area.md) §3; [creative-mode](../../design/creative-mode.md) §§3, 6–7

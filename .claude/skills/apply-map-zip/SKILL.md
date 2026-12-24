---
name: apply-map-zip
description: Put a station map someone shared (a zip or .json from the in-game map editor's Save & Export, usually posted on Discord) into the repo. Use when the user hands over a map zip, says a mapper sent an updated map, or asks to update or add a station map from a file.
---

`Tools/maps/applymap.py` does the merge. Never unzip a shared map over the official file, not even a "newer" one: that silently reverts everything others changed since the mapper started.

1. **Start from current `develop`**, on a new branch in a clean worktree, unless the user names a branch. An open PR for the same map is the better start: check with `gh pr list --search "<map name>"`.
2. **Run it:** `python3 Tools/maps/applymap.py <zip>`. It picks the official map, finds the version the mapper started from (allow half a minute), keeps later changes and updates objects from older game versions.
3. **Act on the exit status:**
   - **0, updated.** Go to step 4.
   - **1, spots to settle.** Nothing was written. Each spot shows what it was, the mapper's version and the current one. Settle the ones with a clear answer and rerun with a `--take c1=mapper --take c2=current` for each: a side that only carries a rename, a re-save or a mechanical conversion loses to a deliberate edit. Ask the user about real design choices, naming the room and both versions. An overlap has no pick: give the user the merged zip and the printed message to send to the mapper.
   - **2, nothing done.** The output says why. If it can't tell which map this is, use `--map ID` or `--new NAME` (a new dev map), and ask if the user didn't say. "Update your checkout first" means the copy is newer than this branch: fetch and merge, don't force it.
4. **Read the changelog as a reviewer.** Tell the user what the mapper added, removed and changed, by room. Point out large removals and every object it left out because this version lacks it. If an object was only renamed, add it to `RenamedTileObjects` and rerun from the untouched file.
5. **Check it:** `python3 -I -B Tools/maps/test_manifest.py`, then the EditMode tests `SavedAssetLookupTests` and `MapManifestTests`. How it looks and plays needs someone in the game; say so if nobody has.
6. **Commit** only the map file (and `maps.json` for a new map), crediting the mapper by the name the user gives. Push or open a PR only when asked.

Background: [map lifecycle](../../../Documents/architecture/2026-12_map-lifecycle.md), "Getting a map in" and "Older maps".

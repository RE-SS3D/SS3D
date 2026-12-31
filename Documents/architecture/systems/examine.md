> Code paths: Assets/Scripts/SS3D/Systems/Examine/, Assets/Scripts/SS3D/UI/Examine/, Assets/Scripts/SS3D/Localization/
> Entry points: ExamineSubSystem, ExamineOverlaySubSystem, ExamineContentResolver, ExamineKeywordFormatter, PresentedIdentity, CharacterExamineHealthBuilder, SearchInteraction, TakeFromCharacterInteraction
> Status: partial
> Verified: 462f14bed — 2026-12-29

# Examine

## Overview

Hover tooltips and shift-hold detailed examine panels, range-gated off the [selection](selection.md) system's current `IExaminable`. A target under the FOV mask counts as no target ([design §2](../../design/examine.md): what you can see, you can examine): `ExamineOverlaySubSystem` asks `VisionSubSystem.IsVisible` about the point under the cursor, on hover change and every 0.1 s, since doors and walking change visibility with no selection event. Supports text and image panel variants. Localization uses Fluent `.ftl` bundles (`Assets/StreamingAssets/Localization/en/Examine.ftl`) through `LocalizedTextService`; dynamic content via `IExamineContentProvider` (multi-provider on one GameObject) and character health builders.

Glance examine (hover + Shift-hold) is **not** an `IInteraction` — `ExaminableBase` is read by `ExamineSubSystem` from the current selection. Opening another character's paperdoll **is** the **Search** interaction (`SearchInteraction` / `HandSearchExtension` on hand prefabs; icon `InteractionIcons.Search`).

**Rendering is UI Toolkit** (`ExamineOverlaySubSystem`, `Assets/Scripts/SS3D/UI/Examine/`) — the previous uGUI trio has been deleted, not ported (Phase 0 purge). Surfaces: `GenericExamineHoverView` (name, detail text, detail image) and `CharacterExamineWindowView` (the search window: `CharacterPaperdollGrid` in a `MachineWindow`). Their look is the UI bible's (`#gameplay/examine-hover`, `#gameplay/examine-window`) on `ui-tokens.uss`, in `Examine.uss` and `MachineWindow.uss`; change it in the bible first.

**Hover hints:** the player can hide the name label that follows the cursor (Display tab "Hover hints", or the Toggle Hints key, H by default; `HoverHints.Enabled`, see [selection](selection.md)). Holding Shift still opens the detailed read, since that is asked for, and the Map Editor's cursor badge (`CursorLabelOverride`) still shows.

**Built against the revised design** ([examine.md](../../design/examine.md), effort [2026-11_examine-and-action-feedback](../2026-11_examine-and-action-feedback.md) phases 1–4): keyword colours (`<k=good|warn|danger|dept:id|amount|size:x|temp:x|colour:x>` markup in strings, `ExamineKeywordFormatter`; a new kind is a row in its `KindColors`, and a line's wording lives twice: its `Examine…Keys` fallback and `Examine.ftl`; a line with an amount that can run low goes through `ExamineText.GetAmount`), two range bands (`ExamineSection.Band`; beyond `ExamineConfig.CloseRange` the panel drops Close lines, the description and the image), a live panel (held examine re-resolves every 0.1 s; the cache serves hover), the bare-item fallback (`ItemFallbackExaminable`: `Item.Name`, size class, stack count, the item's providers), self-examine by pointing at your own model ("You are presenting…") or by clicking the vitals column's body icon (`VitalsHud.ExamineSelf` pins it through `ExamineSubSystem.ShowDetailedExamine`, [inventory](inventory.md) Main HUD), and Search hiding pockets on conscious targets. The examine cue and action lines are built too ([action-messages](action-messages.md)). Still to build: sound lines, the Actions history, failure reasons and organ condition. Medical scanner (numeric pools) stays out.

**Character examine** (design §7): no new `Human.prefab` component — `Human.asset` is `Type: CHARACTER`; overlay reads sibling `HumanInventory` / `HumanHealthController`. Do **not** reintroduce `CharacterExaminable` ([TECH_DEBT.md](../TECH_DEBT.md) §1.1).

- **Hover** → name tooltip only. Identity is `PresentedIdentity.DisplayName`, /tg/'s face-and-ID rule (design §5): the face is the character's own name (`Human.Appearance.Name`), unless something in the Head or Mask slot has `Cloth.HidesFace` (closed helmets, hoods, gas masks, the welding mask); the ID is a card in the ID or PDA slot (bare or inside the worn PDA crew spawn with), or in hand. Face and ID that differ read "Milo Finch (as Ana Reyes)", a hidden face goes by the ID, and with neither it is a short look at the outfit. `TryResolve` is the ID alone (job and department colours). Works on self and others. A voice (radio, the speech chip) keeps the real name.
- **Shift (hold)** → name + presented job (others) + `ExamineData` details + health lines (`CharacterExamineDetail`). Tier 0 (self + others): state + one consolidated appearance sentence (`I` vs `he`). Tier 1 (self only): short feel lines (`I feel dizzy`), then "You are presenting: Name, Job". Quiet when healthy. Health rebuilds each frame while held. Does not open the paperdoll.
- **Shift, no target** → nothing (design §2: nothing under the cursor never means yourself).
- **Search** (radial petal or **Shift+Click** shortcut; never a plain click, it is an `IMenuOnlyInteraction`; owner, 2026-12-26) → persistent paperdoll on **other** characters only. Same Discover/`CmdRunInteraction` path; client opens UI via `SearchClientInteraction` → `ExamineSubSystem.RequestCharacterWindow`.
- **Click-to-take** — `TakeFromCharacterInteraction` on anyone in reach: 1.5 s dead/unconscious, 3 s open, 4.5 s blind into a hidden slot; a conscious victim gets `TakeFromCharacterWarning` (a target-only action line). The window closes out of reach. A click on an **empty** slot while the active hand holds something puts it on (`PutOnCharacterInteraction`, same windups and warning, `action.put_on`); `CharacterExamineWindowView.HoldingItem` gates that click, and the server picks take or put in `CharacterSlotInteractions.TryCreate`. An inventory drag let go on an empty slot is a put too, of the dragged item from wherever the taker may take it: `CharacterSlotDropTargets` hands the open window's slots to `StoragePanelHost.SetCharacterDropTargets`, and the request goes out flagged as a drop, so it can never turn into a take.
- **Hidden slots** — on a conscious target, pockets and suit storage show occupied (`InventorySlot.Unknown`, "?") or empty (`BuildSlots(inventory, revealHidden)`). UI-only: the SyncList still reaches every client ([TECH_DEBT](../TECH_DEBT.md) §1.31). Clothing covering other slots is not modelled. Slot↔`ContainerType`: `CharacterExamineSlotContainerMap`.

**Editor:** **SS3D → Data → Rebuild All UI Catalogs** (the Examine builder runs inside the umbrella). Hand Search wiring: `HandsPrefabSetup.Wire` / `HumanPrefabRecipes`.

**Shock lines (health.md §7):** `CharacterExamineHealthBuilder` reads "pale and shaking" from shock 35 and "down, conscious and in pain" while Downed (keys `examine.health.shock.*` / `examine.health.downed.*`, seeded by `ExamineIdentificationKeySetup.AddExamineFeedbackKeys`).

## Start here

Paths are under `Assets/Scripts/SS3D/Systems/` unless they start with `UI/` (`Assets/Scripts/SS3D/UI/`).

- `Examine/ExamineSubSystem.cs` — hover/detailed/character-window events
- `Examine/ExamineContentResolver.cs` / `ExamineData.cs` / `IExaminable.cs` / `ExaminableBase.cs` / `IExamineContentProvider.cs` / `IExamineDescriptionProvider.cs` (optional: rewords the static description from state, e.g. a supply crate naming its style)
- `Examine/ExamineSection.cs` / `ExamineBand.cs` / `ExamineConfig.cs` / `ExamineDetailText.cs` — range bands and panel body
- `Examine/ExamineKeywordFormatter.cs` — `<k=…>` → colour spans; `ExamineText.cs` — table lookup with formatted English fallback
- `UI/StoragePanel/SlotExamineHover.cs` — inventory slots: HUD wells and storage cells tell `ExamineSubSystem` the pointer is on them (`EnterInventorySlot`), and `InventoryItem` then takes the place of the world selection, which is empty over the interface. The overlay skips the field-of-view check, counts it as close, and shows nothing until the examine key is held
- `Examine/ItemFallbackExaminable.cs` / `ItemExamineLines.cs` — bare items; `ExamineSubSystem.GetCurrentExaminable` makes the fallback
- `Examine/PresentedIdentity.cs` / `CharacterExamineDetail.cs` — identity resolver, character panel body (`Lines` is the same text for the station AI)
- `Examine/CharacterExamineHealthBuilder.cs` / `ExamineHealthKeys.cs` — Tier 0/1 health lines from `HealthSnapshot` + `HealthDebugDetail`
- `UI/Examine/ExamineOverlaySubSystem.cs` — surfaces + take wiring + self fallback
- `UI/Examine/ExamineHoverTarget.cs` — what the hover is over, for the overlay: a character's inventory, and whether the FOV hides the point under the cursor
- `UI/Examine/GenericExamineHoverView.cs` / `CharacterExamineWindowView.cs`
- `Examine/CharacterExamineContentBuilder.cs` — slot icons + visible identity
- `Examine/CharacterExamineSlotContainerMap.cs` / `CharacterExamineTargetUtility.cs`
- Providers outside Examine: `Combat/RangedWeaponRoundsReadout.cs` (rounds/charges, synced), `Electricity/BasicPowerConsumer.cs` + `MachinePowerConsumer.cs` (powered), `Furniture/Disposal/Parcel.cs` (the destination tag, synced), `Furniture/Nuke.cs` (disk, armed and time left, panel; `ExamineNukeKeys`)
- `Examine/IdentificationCardExaminable.cs` (owner/role lines, and the account balance and paying budget: [economy](economy.md)) / `StructuralIntegrityExaminable.cs` (damaged/cracked lines for walls, windows and tables; added by `StructuralIntegrityPrefabSetup`) — content-provider examples
- `Examine/RolledPosterExamineName.cs` ("Rolled poster - <kind>") / `WallPosterExamineHint.cs` (how a wall poster comes down) — name and description providers for posters, kept here so Construction doesn't depend on Examine; added by `PosterPrefabRecipe`
- `Examine/Editor/` — localization JSON export/import menus; `ExamineIdentificationKeySetup` seeds keys (no menu): `AddExamineFeedbackKeys` writes every tagged and new key from its fallback constant
- `Inventory/Interactions/SearchInteraction.cs` / `HandSearchExtension.cs` — paperdoll open as Help Instant
- `Inventory/Containers/CharacterLootUtility.cs` / `Inventory/Interactions/TakeFromCharacterInteraction.cs` / `Inventory/Interactions/PutOnCharacterInteraction.cs` / `Interactions/CharacterSlotInteractions.cs`
- UITK examine is `SS3D.UI.Examine` (avoids Systems↔MachineInterface cycle)

## Extension points

- `SimpleExaminable` / `ImageExaminable` / multiple `IExamineContentProvider`s on one GameObject. An item needs no examinable: any component implementing the provider on the item root is read. Mark fine print `ExamineBand.Close`; tag state words `<k=good|warn|danger>`; add the key with its English to `AddExamineFeedbackKeys`. For a line on things that carry no component of yours, such as any floor tile, register one provider with `ExamineContentResolver.AddEverywhere` (the liquid on a tile, [liquids](liquids.md)).
- Character health: extend `CharacterExamineHealthBuilder` (no Human prefab component).
- `ExamineSubSystem.SetCursorLabelOverride(text)`: while non-null the hover badge shows that text and examines nothing (detailed examine off; empty hides the badge). The Map Editor uses it to name what Edit is about to place; it must pass null when it closes.
- Follow-ups: obscured-slot filtering; StoragePanel foreign-loot; medical scanner (virology).

## Pitfalls

- **Take without Discover:** start via `InteractionController.RequestTakeFromCharacter`, never `CmdRunInteraction` name resolve.
- **Search vs glance:** Shift-hold detail is examine overlay; paperdoll open is Search (Shift+Click runs Search via `SearchClickInput.TryHandle`, asked by `InteractionController`, not a separate overlay click path).
- **Foreign `CmdTransferItem` rejects** containers not in `ContainerViewer` display list — take uses `Hand.Pickup` instead.
- **Catalog missing in builds:** run **Rebuild All UI Catalogs** and commit `Resources` asset.
- **`InventorySlot` white HUD:** never put `overflow: hidden` on `.inventory-slot__well` (shared with Main HUD).
- **DDOL overlay vs Online hub / Selection enable order:** bind examine/selection events with `Update` retry.
- **Hover label off-screen:** UiShell `ConstantPhysicalSize` — use `InputInterface.ScreenToPanel` then `style.left`/`style.top`.
- **Hover paperdoll blocks Search:** paperdoll is Search/Shift+Click-only; hover is name tooltip.
- **A plain click on someone opened their inventory by accident:** Search (priority 20) was the default click on a body, and also hid Help up and CPR (priority 0) from it. It is menu-only now, so those get the click. Hit 2026-12-26 (playtest).
- **Clothing pick hides CHARACTER:** walk ancestors via `CharacterExamineTargetUtility`.
- **Zone severity for remote examine** reads synced `HealthDebugDetail` (name is historical) — do not expand `HealthSnapshot` just for examine lines.
- **`word-spacing` is in hundredths of the font size**, whatever its unit says: `-20px` in `Examine.uss` takes 2 px off a gap at 10 px.
- **Keyword colours fade with their label:** a `<color>` span takes the alpha of the label's own colour, so a label carrying keywords needs an opaque colour (`Examine.uss` uses a grey, not `--ui-text-dim`).
- **Held detail is shown again every frame:** `GenericExamineHoverView.SetActivePanel` returns early for the plate already up; hiding and showing it would replay its entrance each frame.
- **No `box-shadow` in USS:** UI Toolkit rejects it.
- **The pick pass ignores the FOV mask:** selection still reports targets under the black, so anything showing hover information has to ask `VisionSubSystem.IsVisible`. Do not gate examine with `LineOfSight`: it stops at windows, which the FOV sees through, and at furniture, which it doesn't, so it would disagree with the screen.

- **`[MISSING: key]` while bundles are unavailable:** if the service cannot find the `.ftl` file (e.g. StreamingAssets missing in a test harness), `LocalizedTextService` returns the missing marker for real keys. Look up through `ExamineText.Get`, which formats the English fallback with the same arguments.
- **Examinable with no `ExamineData` showed nothing:** soda cans carry a bare `SubstanceContainerExaminable`; `GetData() == null` read as "no target". `ExamineSubSystem.GetCurrentExaminable` now falls back to the item. `ExamineDataTests.EveryItemPrefabResolvesToAnExamineName` keeps such items named.
- **Remote examine named nobody:** crew spawn with their card inside a PDA in the ID slot, and the old resolver read only a bare card; `PDA.GetInsertedIdCard` also returned null on clients (its container was set only server-side).
- **World object with no `ExamineData` showed nothing:** reinforced walls and windows, girders, three floor tiles, the fuel and water tanks, the airlock panel and the jukebox had a null `key` or no examinable; hover and Shift were silently empty. `StructuralIntegrityPrefabSetup` swaps a `SimpleExaminable` for a `StructuralIntegrityExaminable` but drops the key when the original had none. `ExamineDataTests.EverySelectableWorldObjectHasExamineData` now fails on any selectable non-item prefab without data. After a text edit of a prefab's `key`, the open editor can keep a stale null in memory until the next domain reload; trust a real EditMode run, not an `execute_code` check.
- **Holder-only state:** `RangedWeaponItemExtension` rounds reach only the holder (TargetRpc). Anything examine shows must be synced to observers; check before adding a provider.

## Tests

- EditMode: `ExamineKeywordFormatterTests`, `ExamineDetailTextTests`, `PresentedIdentityTests`, `ExamineContentLineTests`, `SearchVisibilityTests`, `ExamineContentResolverTests`, `ExamineCanonicalKeyGeneratorTests`, `CharacterExamineHealthBuilderTests`, `CharacterExamineContentBuilderTests`, `CharacterExamineSlotContainerMapTests`, `CharacterLootUtilityTests`, `SearchInteractionTests`, `VisionFovTests` (FOV depth lookup).
- PlayMode: `VisionScenarios` (`IsVisible` against real walls); `TaserScenarios.TaserShot_LowersTheChargeExamineShows` (synced rounds).
- AssetAudit: `ExamineDataTests` (every item prefab named; every selectable world object has `ExamineData`; every keyword tag known and closed).

## Depends on / Used by

- **Depends on:** [selection](selection.md), [localization](localization.md), [inputs](inputs.md), [inventory](inventory.md), [health](health.md), [interactions-framework](interactions-framework.md), [interactions-runtime](interactions-runtime.md), [ui-shell](ui-shell.md), [core-subsystems](core-subsystems.md)
- **Used by:** Most world objects with examine content; [tile](tile.md) Map Editor (cursor label override); [structural-destruction](structural-destruction.md) integrity lines, [id-access](id-access.md) card lines

## Related docs

- Known design deltas: [REVIEW_2026-10 — Known delta](../../design/REVIEW_2026-10.md#known-delta-revised-design-vs-code) — rows: id-access (a PDA held in the hand isn't read)
- Effort: [2026-11_examine-and-action-feedback](../2026-11_examine-and-action-feedback.md) — in-progress
- Plan: [examine_localization_design_5ca361a6.plan.md](../../archive/plans/examine_localization_design_5ca361a6.plan.md), [health_implementation_plan.md](../../plans/health_implementation_plan.md) Phase 6
- Design (read-only): [Documents/design/examine.md](../../design/examine.md), [health.md](../../design/health.md) §7
- Defaults: [2026-07_default-input-scheme.md](../../archive/architecture/2026-07_default-input-scheme.md)

> Code paths: Assets/Scripts/SS3D/UI/MachineInterface/, Assets/Content/Systems/UI/MachineInterface/
> Entry points: MachineInterfaceSubSystem, MachineInterfaceHost, MachineInterfaceRegistry, MachineUiAssetCatalog
> Status: shipped
> Verified: e2002f93 — 2026-11-18

# Machine interface UI

## Overview

UI Toolkit panels for station machines, networked via FishNet snapshots. Templates and styles load from a committed `MachineUiAssetCatalog` (`Resources.Load`) rebuilt from `MachineUiAssetPaths` — not Game.unity SerializeFields. APC and SMES use the diegetic `DiegeticDeviceShell` with full-screen engineering ID access gates; atmospheric devices use an inline ID reader row. Both variants share server-side credential checks and expose idle, scanning, granted, and denied UI states. Vending uses the diegetic shell without an access gate. The operative uplink is the first panel on a held item: `OperativeUplinkController` offers **Open uplink** only while it is in the acting hand, and its binder keeps tab, selection, ledger fold and banner dismissal client-local. Shared view-model/binder pattern with `MachineUiCatalog` registration and `IMachineOptimisticControlHandler` for client optimistic controls. Open is server-only via validated interaction (`ServerHandleOpenRequest`); there is no open ServerRpc. Air alarm panels discover real area vents/scrubbers, apply preset modes server-side, and read the turf cell in front of the wall mount. Scrubber panels persist per-gas filter toggles into `ScrubberController` simulation state. Vent target pressure is enforced in `VentController`. Pump panels control `AtmosPumpController` directly — pumps are not area-linked. The same panel drives volume pumps, and digital valves with the set point hidden (`PumpRegulation`). Filter, mixer and meter panels read gas through `GasPanelReadings`: each snapshot carries its own gas table (`GasPanelRow`), so a client needs no registry. The meter has no ID gate; its one control, **Next line** (`Atmos.NextLine`), shows only when its tile holds more than one pipe line and steps it to the next. Diegetic open dims the overlay scrim and softens the 3D world via `ScreenEffectsSubSystem.SetUiBackdropBlur` (UITK chassis stays sharp), with a DOTween bring-up/dismiss (opacity, scale, translate). Close awaits the dismiss tween before disabling the `UIDocument`.

## Start here

- `Assets/Scripts/SS3D/UI/MachineInterface/MachineInterfaceSubSystem.cs` — open/close/refresh; `InterfaceOpened` / `InterfaceClosed`; awaits host close anim
- `Assets/Scripts/SS3D/UI/MachineInterface/MachineInterfaceHost.cs` — panel host; catalog; diegetic backdrop + DOTween open/close
- `Assets/Scripts/SS3D/UI/MachineInterface/MachineUiAssetPaths.cs` — path constants for templates/styles
- `Assets/Scripts/SS3D/UI/MachineInterface/MachineUiAssetCatalog.cs` — ScriptableObject catalog type
- `Assets/Content/Systems/UI/MachineInterface/Resources/MachineUiAssetCatalog.asset` — committed runtime catalog
- `Assets/Scripts/SS3D/Editor/MachineUiAssetCatalogBuilder.cs` — builder statics; menu via **SS3D → Data → Rebuild All UI Catalogs**
- `Assets/Scripts/SS3D/Editor/UiCatalogRebuildAll.cs` — umbrella UI catalog rebuild
- `Assets/Scripts/SS3D/UI/MachineInterface/MachineUiCatalog.cs` — registers UI templates/binders into `MachineInterfaceRegistry`
- `Assets/Scripts/SS3D/UI/MachineInterface/MachineInterfaceBehaviour.cs` — networked open/refresh/close base
- `Assets/Scripts/SS3D/UI/MachineInterface/AccessGatedMachineInterfaceBehaviour.cs` — server ID scan; syncs access states
- `Assets/Scripts/SS3D/UI/MachineInterface/OpenMachineInterfaceInteraction.cs` — open panel (server-validated only)
- `Assets/Scripts/SS3D/UI/MachineInterface/Components/DiegeticDeviceShell.cs` — diegetic chassis shell
- `Assets/Scripts/SS3D/UI/MachineInterface/GasPanelReadings.cs` / `GasPanelViews.cs` — gas table, line readings and mix text shared by gas panels; `Components/GasPortCard.cs`, `GasMixBar.cs`, `GasFilterRow.cs`, `GasCompositionRow.cs`, `GasHistoryBars.cs` draw them
- `Assets/Content/Systems/UI/MachineInterface/Tokens/diegetic-tokens.uss` — diegetic design tokens
- `Assets/Scripts/SS3D/UI/MachineInterface/HealthScannerInterfaceController.cs` — handheld panel: sits on the `HealthScanner` item, offers `HealthScanInteraction` ("Scan vitals", Help, Targeted) as a source extension, remembers each viewer's patient and opens the VSU-5R screen, then re-reads the patient every 0.5 s on the panel tick while they stay within 3 m (else the screen freezes on "Out of Range · Last Reading"). `HealthScanSnapshotBuilder` (health state → snapshot, pure) / `HealthScanSnapshotMapper` (thresholds, colours) / `Bindings/HealthScanBinder.cs`; `Components/HealthScanDoll.cs` stacks the `Assets/Art/Graphics/UI/Harm/` masks and hit-tests their alpha, `HealthScanGauge` / `HealthScanTrace` draw with Painter2D
- `Assets/Scripts/SS3D/UI/MachineInterface/OperativeUplinkController.cs` — telecrystal uplink on a held item, selling its serialized `UplinkCatalog` asset: Buy (`MachineInterfaceControlIds.Uplink.Buy`, catalog index; each listing snapshot carries its icon item id, so the client needs no catalog), delivery to the free hand or feet; snapshot/serializer/mapper/view model `OperativeUplink*`, binder `Bindings/OperativeUplinkBinder.cs`, template `Templates/OperativeUplinkInterface.uxml`. Rules in [gamemodes-roles-traits](gamemodes-roles-traits.md)
- `Assets/Scripts/SS3D/UI/MachineInterface/CanisterInterfaceController.cs` — gas canister and large tank panel, open to anyone as /tg/'s is: tank and room pressure, contents by share, flow status, the valve (`Atmos.Power`) and release pressure (`Atmos.TargetPressure`, steps × `CanisterRelease.ReleaseStepKpa`, clamped to /tg/'s 0.1–25 atm). A burst canister locks both. `CanisterInterface*` snapshot/serializer/mapper/view model, `Bindings/CanisterInterfaceBinder.cs`, `Templates/GasCanisterInterface.uxml` (cloned from the pump's)
- The APC's cell cover is `ApcCover` in `Systems/Electricity/` ([electricity](electricity.md)), not in this assembly. The panel reads the cell, not a stored value: `ApcBatteryState.Missing` maps to "NO CELL" and the headline "NO POWER CELL" (a cell-less APC's screen is dark, so neither shows)
- `Assets/Scripts/SS3D/UI/MachineInterface/MachineAreaLabel.cs` — server-side panel location label: `"{room name} — {device kind}"` from the device's [area](area.md) (wall mounts use the tile in front); APC title `"APC · {ROOM}"`, air alarm `ZONE {ROOM}` line

## Extension points

**New diegetic/modal machine checklist:**
1. Add id in `MachineInterfaceIds`; control ids in `MachineInterfaceControlIds` if needed.
2. Snapshot + FishNet serializer + view model + mapper + binder + UXML/USS.
3. Prefab controller subclassing `MachineInterfaceBehaviour` (concrete TargetRpc snapshot types — FishNet does not support generic RPC parameters). Prefer Editor setup tools over hand-editing machine prefab YAML ([agent-first composition](../2026-07_agent-first-composition.md)). A verb of its own that opens the panel (as `WorkWiresInteraction`, `OpenUplinkInteraction` do) implements `IUseInteraction`, like `OpenMachineInterfaceInteraction`, so the game cursor shows the pressing finger over it and jabs it on the click ([interactions-runtime](interactions-runtime.md) Hover cursors); the base class is already an `IUseTarget`.
4. Add paths to `MachineUiAssetPaths` + entry in `MachineUiCatalog.RegisterAll`; run **SS3D → Data → Rebuild All UI Catalogs** and commit the catalog asset (no Game.unity template wiring).
5. Register snapshot in `MachineInterfaceNetworkRegistry`.
6. Add `IMachineOptimisticControlHandler` for client optimistic Apply* (register in `MachineOptimisticControlRegistry.EnsureRegistered`).
7. Optional: dev harness scenario / editor preview.

**Engineering ID gate (two UI variants):** subclass `AccessGatedMachineInterfaceBehaviour`; wire `ReadId` action in binder. Full-screen: `AccessGatedRegion` + `AccessGatePanel` + `AccessStrip` (APC/SMES). Inline: `AtmosIdReaderRow` in a `panel-section` (pump/vent/scrubber/air alarm). Snapshots must include `AccessGranted`, `AccessScanning`, and `AccessDenied`.

**APC switches:** `ChannelRow` is one channel's Off / On / Auto buttons (sent as an action control, value = `ApcChannelSetting`) with its own fed-or-cut state; the main breaker and cell charging are `ToggleSwitch`es (bool controls `Apc.MainBreaker`, `Apc.ChargeMode`).

**Steppers:** `Components/NumericStepper` sends `DeltaRequested` in steps: ±1 per click, ±`ShiftSteps` (10) with Shift, ±`LimitDelta` (100000) from MIN and MAX. The panel never knows its range; every `ApplyNumericControl` and optimistic handler clamps, so a new stepped control must clamp too or MIN/MAX overflows it (`StepperLimitTests` checks the atmos ones). The canister bounds the delta to ±`LimitDelta` before scaling, against NaN and absurd RPCs.

**Air alarm device rows:** each `AirAlarmDeviceSnapshot` carries the device's `RoomKpa` and `LineKpa` (NaN with no line) from `AtmosPortControllerBase.GetPressures`, read on the server in `AtmosAreaDeviceQuery.BuildRecord`; the row's state is `AirAlarmInterfaceBinder.DeviceState` ("On · 101 / 340 kPa"), and the selected device's detail panel spells both out ("Room (external) 101 kPa", "Line (internal) 340 kPa"; `AirAlarmDeviceDetailPanel.SetPressures`, owner 2026-12-13).

**Panels without a power gate:** the meter and canister binders hold `DiegeticDeviceShell.PowerOk` true (neither has a power consumer), so a burst canister or an overpressured line shows its own status, not "NO PWR".

**Dark without power:** `MachineInterfaceBehaviour.ScreenPowered` decides whether a panel's screen is on. The default reads the machine's `IPowerConsumer` (no consumer, so a canister, a meter or a handheld, is always on); `ApcController` (cell and charge or grid), `SmesController` (charge or a producer on its circuit) and `WirePanelController` (always on) override it. The server sends it to each viewer after the open and every refresh, `DiegeticDeviceShell.ScreenOff` covers the screen and disables the content, and the three `CmdSet*` RPCs drop input while it is off. A new panel gets this for free; override only for a machine that powers itself some other way.

**Handheld devices:** put the controller on the item root (it is an `InteractionTargetNetworkBehaviour` on the item's NetworkObject), return no target interactions, and open from a source interaction via `ServerHandleOpenRequest(interactionEvent)` — the viewer resolves from the holding hand (`TryResolveViewerConnection`). Override `OnInterfaceTick` to refresh what the device reads (it runs on the 5 Hz electricity tick, so throttle it). Wire the component with a tier-B recipe (`MedicalItemPrefabSetup.SetupHealthScanner`).

**Panel location labels:** prefabs author only the device kind (`_deviceKind`, e.g. "Atmospheric Vent"); never bake a room name into a prefab. Build the subtitle in the server snapshot with `MachineAreaLabel.ComposeForDevice(this, _deviceKind)` so the panel follows the room the device sits in, and falls back to the kind alone outside any room. Renaming a room shows on the next open/refresh.
Connection-row text comes from `MachineStatusLine` (APC/SMES grid feed, vending power) — do not author invented node/port ids.

**UI Toolkit masking:** never combine `border-radius` and `overflow: hidden` on the same `VisualElement` (renders as a flat white block). Split painted and clipping layers — see `DiegeticDeviceShell` (`_screen` vs `_screenContent`) and `PanelSection` (`panel-section` vs `panel-section__clip`).

**Terminal sounds:** a console's controller overrides `MachineInterfaceBehaviour.IsConsole` (false by default) to play /tg/'s `terminal_on` / `terminal_off` as its screen opens and closes and a key press per control, from `ConsoleAudio`, at the machine for everyone near it. `IdConsoleController` is always a console and `CargoConsoleController` only while powered; panels such as vents, APCs and vendors leave it off.

Dev harness: `MachineInterfaceDevHarness.cs`; editor previews via `SS3D → Machine Interface` menu.

## Pitfalls

- **Scanner doll hover does nothing:** `HealthScanDoll` hit-tests with `GetPixelBilinear`, which needs the `Harm*.png` imports Read/Write enabled (their metas set `isReadable: 1`, uncompressed). Reimporting them with default settings silently disables hover and pinning; the tints still draw.
- **The preview window can't show the game's fonts:** `SS3D → Machine Interface → Preview …` logs `Advanced text system cannot render using static font asset` and draws Terminal, Arcade and Titling text blank, on every panel. Layout reads true; check text in Play Mode. Leave no preview open before `validate.sh`: its untitled window fails a step as a modal dialog. Hit 2026-11-06.
- **Missing catalog in builds:** host loads `Resources/MachineUiAssetCatalog`. If the asset was never rebuilt/committed, Play Mode and builds fail at awake with an explicit error — not a silent null at panel open (that was the old `EnsureEditorAssets` trap). Main HUD now has the same trap/fix class (`MainHudAssetCatalog`); do not grow a third copy — see [ui-shell-consolidation](../2026-07_ui-shell-consolidation.md) § Explicit non-goals.
- **New UXML without rebuild:** adding paths in C# without running **SS3D → Data → Rebuild All UI Catalogs** leaves the committed SO stale; Editor Play Mode uses the SO, not `AssetDatabase` path strings.
- **Editor asmdef:** builders live in `SS3D.Editor` and must reference the UI assemblies for catalog types. Do not add another per-surface rebuild MenuItem.
- **No UITK backdrop-filter:** USS cannot blur the 3D world behind a panel. Diegetic focus uses a dark overlay scrim plus Dual Kawase fullscreen blur (`UiBackdropBlurRendererFeature` via [screen-effects](screen-effects.md) `SetUiBackdropBlur`); the Screen Space Overlay chassis stays sharp on top. URP Gaussian DoF is too weak for this — do not reintroduce DoF for UI focus.
- **Close must await dismiss tween:** disabling `UIDocument` mid-DOTween kills the tree. `MachineInterfaceHost.Close(onComplete)` teardowns only after the sequence; SubSystem keeps input blocked / `IsOpen` until then. Starting the close tween must not clear `_pendingCloseComplete` — that skipped `FinishClose` and left `InputContext.MachineUI` stuck (no movement).
- **Do not hide Main HUD / storage from MI:** chrome visibility is owned by [inventory](inventory.md) `MainHudSubSystem` and `StoragePanelHost` observing `InterfaceOpened` / `InterfaceClosed` (asmdef is MainHud/StoragePanel → MI; reverse would cycle). That owner currently fully hides the HUD rather than layering MI on top of it, a known design deviation from `main-hud.md` — see the "Design deviation from main-hud.md § diegetic overlays" paragraph in [inventory](inventory.md). Don't reimplement visibility logic here either way.
- **Open interface from across the room on air alarm:** prefab lacked a collider; unresolved interaction point made `RangeCheck` pass everywhere — see [interactions-framework](interactions-framework.md). AirAlarm now has a BoxCollider.
- **A ScrollView inside a panel neither clips nor holds its rows' height:** machine panels load no default runtime theme, so a nested `ScrollView`'s viewport has no `overflow: hidden` (rows scroll over the headers above), its rows shrink to fit instead of overflowing, and its scroll bar is laid out under the content as a stub over the last lines. Give the viewport `overflow: hidden` and the rows `flex-shrink: 0` in the template USS, as `OperativeUplinkInterface.uss` does, and state the scroller's layout, as `DiegeticDeviceShell.uss` does for the screen scroll. Hit 2026-11-18 (uplink ledger) and 2026-12-12 (the shell's own bar).
- **Titling and terminal fonts have no triangle glyphs:** ▾/▸ in a `font-titling` or `font-terminal` label draws a missing-glyph box with no warning. Put chevrons in a `font-body` label (Liberation Sans has ▼ and ►), as the uplink ledger does. Hit 2026-11-18.
- **Snapshots refresh on every electricity tick (5/s):** a binder that rebuilds its buttons on each refresh drops clicks. Rebuild a section only when its content signature changes (`ProductGrid`, `DispenseTray`, `OperativeUplinkBinder`); carry one-shot events (a refusal, a delivery) as a sequence number so the panel shows each once.
- **Client open also opens MI on listen-server host:** `TargetRpc(RunLocally = true)` re-enters on the server for every send. `DispatchClientOpen`/`Refresh`/`Close` must call `ShouldApplyTargetedUi(conn)` so only the local client connection applies UI (host opening for self still works).
- **Two machine interfaces on one prefab:** a vending machine carries both `VendingMachineController` and `WirePanelController`. Each would offer "Open interface"; `WirePanelController` overrides `CreateTargetInteractions` with its own "Work the wires" (needs the maintenance hatch open), so only the vendor's offers the generic one. Added 2026-12-02.
- **Wire panel (engineering hacking):** `Systems/Engineering/` holds the game side: `MaintenancePanel` (screwdriver toggles a synced hatch; hides a cover mesh and/or drives a blend shape), `MachineWiring` (the network side: synced bolts / wire power / electrified read by `AirLockOpener` and `VendingMachineController`, pulse timers, the vendor's flinging), `WireBoard` (the rules, plain C#: what cutting, mending and pulsing each wire does, the lamps and state line), `WireSets` / `WireSchemes` (each kind's wires; colours and node rows dealt per round and shared by a wire group, set per prefab by department prefix as /tg/ does by area) and `Electrocution` (insulated-glove check, burn and knockdown). `WirePanelController` only shows it per viewer and closes on walk-off or hatch shut. Prefabs get all three from `SS3D.Editor.WirePanelPrefabSetup.Run`. The owner's call on 2026-12-01 is now in `design/hacking-interface.md` (the note at the top). Added 2026-12-02.
- **A sibling panel on an unpowered machine goes dark with it:** the default `ScreenPowered` reads the consumer on the same GameObject, so a second panel that must work unpowered (the vendor's wire panel) has to override it.
- **Deleted APC keeps powering its room:** FishNet clears `IsServer` during despawn, before `OnDestroy`, so an `IsServer`-gated unregister in `OnDestroyed` never runs (and a replacement APC is refused). Do server-side unregistration (area, electricity) in `OnStopServer`; keep only event unsubscribes in `OnDestroyed`.

## Tests

- EditMode: `MachineInterfaceSnapshotTests`, `OperativeUplinkTests` (rules, serializer, mapper, content), `GasPanelSnapshotTests`, `MachineInterfaceAccessReaderTests`, `AirAlarmInterfaceInteractionTests`.
- EditMode: `GasCanisterTests` (canister panel round trip, burst mapping, optimistic stepper range).
- EditMode: `StepperLimitTests` (MIN/MAX lands each atmos setting on its range's ends), `MachineInterfaceSnapshotTests.AirAlarmDevices_CarryRoomAndLinePressure_AndListThem`.
- EditMode: `HealthScanSnapshotTests` (builder, thresholds, arrest flat line, round trip).
- EditMode: `CargoConsoleTests` (serializer, mapper); PlayMode `CargoScenarios` ([cargo](cargo.md)).
- EditMode: `WireBoardTests` (every wire's cut, mend and pulse, when a touch shocks, pulses wearing off, lamps, state line), `WireSchemesTests` (one scheme per group per round, unique colours, shuffled rows), `SpeechStutterTests` (the shock stutter).
- PlayMode: `AtmosDeviceScenarios` opens the filter, mixer and meter panels through their snapshot RPCs.

## Depends on / Used by

- **Depends on:** [health](health.md) (scanner reads `Snapshot`, `DebugDetail`, organ function), [electricity](electricity.md), [area](area.md), [atmospherics](atmospherics.md), [id-access](id-access.md), [interactions-framework](interactions-framework.md), [selection](selection.md), [inventory](inventory.md), [screen-effects](screen-effects.md) (diegetic backdrop blur)
- **Used by:** `ApcController`, `SmesController`, `VendingMachineController`, `IdConsoleController` (debug ID console, [id-access](id-access.md)), `AirAlarmInterfaceController`, `ScrubberInterfaceController`, `VentInterfaceController`, `PumpInterfaceController`, `FilterInterfaceController`, `MixerInterfaceController`, `MeterInterfaceController`, `CanisterInterfaceController` ([atmospherics](atmospherics.md) canisters), `OperativeUplinkController`, `CargoConsoleController` ([cargo](cargo.md)), `HealthScannerInterfaceController`, `WirePanelController` (airlocks and vending machines); Main HUD observes open/close for suppress

## Related docs

- Architecture efforts: [phase 1](../../archive/architecture/2026-07_machine-interface-phase1-foundation.md), [phase 2](../../archive/architecture/2026-07_machine-interface-phase2-apc-networking.md), [phase 3](../../archive/architecture/2026-07_machine-interface-phase3-smes-generalization.md), [diegetic screen UI](../../archive/architecture/2026-07_diegetic-screen-ui-framework.md), [mi-area-electricity debt](../../archive/architecture/2026-07_mi-area-electricity-debt.md), [area foundation](../../archive/architecture/2026-07_area-foundation.md), [agent-first composition](../2026-07_agent-first-composition.md), [mi path catalog](../../archive/architecture/2026-07_mi-path-catalog.md)
- Target shell: [ui-shell](ui-shell.md)
- Plan: [areas_implementation_plan_c0639343.plan.md](../../archive/plans/areas_implementation_plan_c0639343.plan.md)
- Design (read-only): [Documents/design/id-access.md](../../design/id-access.md), [Documents/design/main-hud.md](../../design/main-hud.md)

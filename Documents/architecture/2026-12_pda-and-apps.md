> Implements: Documents/design/pda.md §2 (the device), §3 (apps), §4 (private messaging), §5 (manifest), §6 (notifications); Documents/design/id-access.md §3
> Touches systems: inventory, id-access, machine-interface, gamemodes-roles-traits, chat-audio-screens, economy, area
> Status: in-progress

**Progress:** The home screen, Settings, Messaging, Notes, the Software Hub and the Crew manifest are drawn in the UI bible (`#gameplay/pda-os`), in the SMES's window. Every model in `PDAs.fbx` is an item and each role in the game spawns with its own. Phase 1 is built: a PDA has card, pen and cell slots and is no longer storage. Phase 2 is built: it runs on its cell, and its screen opens in the machines' window with a home page, four themes, Settings, Notes and the Crew manifest, on an app system that finds new apps by itself. Phases 3 to 5 are built: the Software Hub, job apps, Messaging, Pay, supply requests, the atmospheric scan and the custodial locator. Phases 6 and 7 are built: data disks, and a station computer with a desktop and a mouse. The app list is /tg/'s basic apps only (pda.md §3). The owner has checked it in game. Left: placing computers and disks on the stations.

# PDA and apps (Dec 2026)

A PDA with /tg/'s modular apps: each app is a definition plus a small server half and a small client half, installed on a device, given by job, and drawn inside the same device window as the SMES. It copies /tg/ apart from the interface. The first phase replaces the PDA's storage grid with /tg/'s slots and can land alone.

## Starting state (2026-12-24, `870156db5`)

- **The PDA is a storage item.** `PDA.cs` is an `Item` over an `AttachedContainer`: a 2×2 grid filtered to the ID card trait. A card takes one cell, so several fit, and `GetInsertedIdCard` reads only the first.
- **Where "Open" comes from.** Not the item: `ContainerInteractive` offers only store and take, because `_hasUi` is off. The HUD adds it. `ItemStorage.TryGetStorageOn` falls back to any container without UI, so `MainHudSubSystem.RefreshOpenButtons` and `StorageSlot` show the open button on the ID slot, and it opens the grid as a storage panel.
- **Card readers that must keep working:** `AccessCredentialResolver`, `PresentedIdentity`, `EconomySubSystem`, `IdAccessCommandUtilities`, and `RoleSubSystem.SpawnIdentificationItems`, which puts the starting card in through `EnsureStartingIdCardInserted`. All go through `PDA.GetInsertedIdCard` or the item tree.
- **A slot on an item already has a pattern:** `IPowerCellSocket` with its insert and take interactions (`Systems/Electricity/PowerCellInteractions.cs`), a hidden 1×1 container the interactions alone reach.
- **A panel on a held item exists:** `OperativeUplinkController` is a `MachineInterfaceBehaviour` on an item, offered only from the acting hand.
- **The window:** `WtSmesScreen` is a complete screen of its own inside `DiegeticDeviceShell`, styled from its own USS, registered in `MachineUiCatalog`, dragged by its header (`PanelDragManipulator`). [machine-interface](systems/machine-interface.md).
- **Snapshots are one type per controller.** FishNet has no generic RPC parameters, so each panel has its own pair of `TargetRpc`s. Controls carry a bool, a float or an int; nothing carries text.
- **Binders can draw without the window:** `SupermatterMonitorBinder` falls back to the root it is given when there is no `DiegeticDeviceShell`, so an existing monitor can be an app's page. Others need checking one by one.
- **A battery-run item exists too:** `StunBaton` is an `IPowerCellSocket` with a hidden slot, a starting cell and a screwdriver to take it out. Our standard cell holds /tg/'s 10 kJ, and `PowerCellCharger` charges it.
- **For the pen slot:** black, blue and red pens and the epinephrine medipen exist, all Tiny. Crayons, lipstick, penlights and cigarettes don't.
- **Data that exists:** the crew manifest (`RoleSubSystem.Manifest`, name and job, already on every client), crew records and access, accounts, objectives, areas, `HandheldLight`, `IEmaggable`, `RequestLimiter`.
- **Missing:** data disks, a sequencer to use `IEmaggable`, a wall recharger, private messages, any station network, the feed's scrollback, medical and security records.
- **One item per PDA model** (32), all but `PDA` and `SecurityPDA` variants of `PDA.prefab`, so a change to the base reaches 31 of them. Several jobs can share one (Doctor and Paramedic), so a job's apps go on the role, not on the prefab as /tg/'s do.

## /tg/, in short

Read at `e4e019f59d`, `code/modules/modular_computers`. One base object serves PDAs, laptops, consoles and cyborgs. A program is a datum with a unique file name, size, category, the devices it runs on, whether it needs the network, `download_access`, `run_access`, and flags for the station store, the Syndicate store and one-copy-only. The computer keeps a list of installed programs and used capacity, refuses duplicates, oversize and unsupported ones, and shows either the main menu or the active program in one window. PDA subtypes list each job's `starting_programs`.

**Power** (`computer_power.dm`): 2 W while on, ×1.1 with the light, plus 2 W for the active program and half that for each one in the background, from a 10 kJ cell. Messenger costs nothing. At zero it closes everything and shuts down. A screwdriver drops the cell.

**Slots** (`pda.dm`, `computer.dm`): card, disk and cell, plus one small item from a list, starting with a pen and swapped by using another on it.

We take all of it. What waits, and for what, is in pda.md §10.

## Decisions

1. **An app is a `ComputerAppDefinition` asset.** Stable string id, name, description, icon, category, size, devices (PDA, computer), needs network, access to download, access to run, in the store, system (can't be removed), one copy only. `ComputerAppCatalog` is every such asset in a `Resources/ComputerApps` folder, so none is listed. Which devices come with an app is a field on it. Tuning an app is an asset edit.
2. **An app's code is two halves found by type, not listed.** Server `ComputerApp` (builds its data, handles its inputs, and listens to its system for as long as it is installed) and client `ComputerAppView` (draws it, raises inputs), each naming its app id, discovered as `InspectorKinds.All` does. A new app is new files, one asset and nothing edited. A test fails if a definition lacks a half or a half lacks a definition.
3. **One snapshot for the device, with the open app's data as bytes inside.** `ComputerSnapshot` carries the bar (time, signal, mute), the card's name and job, the installed app ids, storage used, the download, the theme, the light, the open app's id and its `byte[]`. The app's two halves own the format, with no version in it: a client and its server always share a build. *Rejected:* an RPC pair per app, which makes every app edit the controller.
4. **Which app is open is the device's state, on the server**, as in /tg/, so a PDA handed over opens where it was left. Pages inside an app stay on the client.
5. **One new input RPC:** `CmdAppInput(app id, action, int, string)`, revalidated and rate limited. The server drops it unless the sender is a viewer who has the PDA on them, the app is installed and open, and the text is within that app's limit. Existing controls cover the device's own switches.
6. **"On them" is one check:** in either hand, or in the ID slot, of a body that can act. It is asked on open, on every input and on the tick, which closes the screen for whoever fails it.
7. **The device's rules are plain C#:** `ComputerStorage` (install, remove, capacity, duplicates, one copy), `ComputerAppAccess` (download, run), `ComputerPower` (what is open, to watts) and `DownloadProgress`, all in EditMode tests, with `ComputerDevice` as the network side. They live in `Systems/Computers/` and don't know what a PDA is, so a console can use them later.
8. **The screen follows the SMES**, from an assembly of its own. `UI/Computers/` holds the system's parts and registers itself with the machines' window, which doesn't know it. It is styled from its own USS and tokens, inside `DiegeticDeviceShell` in the SMES's own frame (`DeviceFrame.uss`). A theme is a class on the screen's root that swaps USS variables and assets. It uses the SMES's glow and typing where they are (`WardTakahashi/`), now public.
9. **Apps by job are on the job's PDA prefab** (`ComputerDevice._jobApps`, and `_capacity` for a head's), as /tg/'s subtypes have them. Each role already has a PDA of its own, so a list on `RoleData` would say the same thing twice, and a PDA placed on a map has its job's apps too.
10. **One component owns the device's slots.** `DeviceSlots` holds the card, pen and cell containers (later the disk): 1×1, not interactive, each with its own filter. One way in (`ServerInsert`, swapping) and one out, with one pair of interactions. The cell goes the same way instead of through `IPowerCellSocket`, so a drag, a click and a refusal behave alike for all of them; only the screwdriver is its own verb. `GetInsertedIdCard` keeps its signature and reads the card slot. `ItemStorage` stops treating a non-interactive container as storage; that removes the open button from the PDA, and from any other item with a hidden slot.
11. **The ID slot's open button opens the screen** for an item that has one. MainHud already depends on MachineInterface, so it asks for a small interface on the item instead of knowing about PDAs.
12. **Private messages go through comms.** The server resolves the sender from the card in the sending PDA, never from what the client says, applies comms' rate limit and transcript, stores the line in both devices' bounded histories, and sends it only to whoever has each device.
13. **Signal is one question, `StationNetwork.HasSignalAt(position)`.** First answer: good inside any station area, none outside, wired for a station computer. A relay replaces the answer later, not its callers.
14. **Only /tg/'s apps, and only those whose system exists.** Objectives, the uplink, admin help, the comms log and a construction guide were dropped: /tg/ has no such apps, and each has a place of its own.
15. **A computer is the same device with another screen.** `ComputerInterfaceBehaviour` is what a PDA's and a station computer's window share; each kind says who may work it. `ComputerScreen` picks touch or mouse by the device's kind. An app draws the same page on both unless it has a layout for the desktop (`<Name>View.Computer.cs`), so a new app works on a computer without one.

## Phases

Each is one PR off `develop`, checked in game, with `update-system-docs` run. The prototype and pda.md are their own PR before them.

### Phase 0: Prototype in the real window

- [x] Put the bible's `pda-os` screen inside the shared device shell, as `smes-wt` is, with a PDA chassis.
- [x] Give each role its own PDA (`RolePdaTests`).
- [x] Draw a flat PDA.
- [x] Draw the shut down control, the Software Hub (list, app page, downloading, no space, no access, no signal, a disk in), the Crew manifest, and access levels on the ID page.

### Phase 1: Slots, not a container

Built; [computers](systems/computers.md) describes it.

- [x] `DeviceSlots` with insert, swap and take out, their sounds and action messages; a refusal line for anything no slot takes.
- [x] The card slot, and the pen slot starting with a pen. The `PDAPen` trait and filter say what fits: the three pens and the medipen now, crayon, lipstick, penlight and cigarette as they are made.
- [x] The cell slot, starting with a standard cell, a screwdriver taking it out. It drains nothing until Phase 2.
- [x] `ItemStorage` skips non-interactive containers. Clicking or dragging a card, pen or cell onto the PDA in the HUD or a storage panel inserts it. The prefabs this changes: the PDAs, the stun baton, the paper bin and bundle, and the parcels. None relied on it: the bin still takes a sheet from a click, now through its own verb (`IInventoryUseTarget`).
- [x] The server refuses a transfer, drop or placing out of or into a device slot (`ItemStorage.IsShut` in `ContainerViewer.CanModifyContainer`), so a modified client gains nothing.
- [x] `PDA.prefab` and `SecurityPDA.prefab` carry the slots and no `ContainerInteractive`; the rest are variants. They were wired once from a throwaway script, since the growth check allows no new per-item recipe. Commit as `Protocol-Bump: yes`.
- [x] A saved map with two cards in one PDA loads the first and reports the other. The pen and cell aren't saved: a loaded PDA starts with fresh ones.
- **Done when:** a PDA never opens as storage; card, pen and cell go in and come out from the hand, the HUD and the menu; a door refuses its owner while the card is out, on a second client too.

### Phase 2: The device, its window and three apps

Built; [computers](systems/computers.md) describes it.

- [x] `Systems/Computers/`: definitions, catalog, storage, access, `ComputerDevice`.
- [x] `PdaInterfaceController`, the snapshot envelope, `CmdInput`, the home page, themes, light colour, mute.
- [x] Settings with the ID summary, Notes, Crew manifest.
- [x] Power: on, off and shut down, the drain on a server tick from `ComputerPower`, the real percent in the bar, the light on `HandheldLight`'s pattern. An empty PDA's window goes dark, as an unpowered machine's does.
- [x] No apps left running in the background. An installed app hears its system without being open, so /tg/'s minimised programs would only cost power.
- [x] Opening from the hand and from the ID slot.
- **Done when:** a stolen PDA opens on the thief's screen with its owner's notes, and closes on the owner's; a flat one stays dark, still opens doors, and works again with a fresh cell.

### Phase 3: Software Hub and jobs

- [x] Hub page, downloads on a server clock while the screen is closed, removal with its warning.
- [x] Job apps on the job's PDA. First: the engineer's supermatter monitor, drawn with the same parts as every app.
- **Done when:** pda.md §9 example C plays out as written.

### Phase 4: Messaging

- [x] Comms' address mode, device histories, delivery failure, the line in the feed and its sound. An off or flat PDA still collects messages; a flat one makes no sound.
- **Done when:** pda.md §9 examples A and B play out between two clients.

### Phase 5: More apps

- [x] Pay, supply requests, atmospheric scan, custodial locator. Each is an asset, a server half in its system's folder and a view.

### Phase 6: Data disks

- [x] The disk item and slot, copying both ways in the Hub, and three disks: a plain one, the Chief Engineer's and Cargo's. Maintenance disks wait for apps and themes to put on them.

### Phase 7: Station computers

- [x] A computer of its own (`StationComputer`), on the furniture layer: wired signal, room power, a card and a disk slot, a desktop with windows. Consoles that have a screen of their own keep it.
- [ ] Mappers place it.

### Waiting on another system

The hacked device and Syndicate store (a sequencer), viruses and rigged messages (Phase 6 and the sequencer), charging a whole PDA (a wall recharger), losing the network (telecommunications).

## Owner answers (2026-12-24)

| Question | Answer |
|---|---|
| Wait for a milestone to need it? | No. Build it now |
| How close to /tg/? | The same, battery and pen slot included. Only the interface is ours |
| Identity from the card alone, or /tg/'s remembered name? | The card alone |
| Network without telecommunications? | Works on the station, not off it |

## Risks

- **Clicks lost to refreshes.** Send on change only, and update rows in place ([machine-interface](systems/machine-interface.md) Pitfalls).
- **The bible's look in USS.** Washes read greyer in linear space, some glyphs are missing from the terminal fonts, and a `ScrollView` in a panel needs its layout stated. Compare in Play Mode, one theme at a time.
- **Two cards in one PDA** may exist in saved maps (Phase 1).
- **Player text** (messages, notes): plain text only, with rich text off when drawn, and messages in the server's comms transcript for admins.

## Tests

- EditMode: `ComputerStorage`, `ComputerAppAccess`, `ComputerPower` (against /tg/'s watts), `DownloadProgress`; each app's data round trip; every definition has both halves; every job's apps exist and fit its PDA; `ItemStorage` finds no storage on a PDA.
- PlayMode scenarios: insert, swap and remove for each slot, with a door check; a PDA running flat and coming back; open from hand and slot; close on losing the device; an input from someone without the device is dropped.
- By hand: two clients for the stolen PDA and messaging.

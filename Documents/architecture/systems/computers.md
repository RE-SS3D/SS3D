> Code paths: Assets/Scripts/SS3D/Systems/Computers/, Assets/Scripts/SS3D/UI/Computers/, Assets/Content/Systems/UI/Computers/, Assets/Content/Data/ComputerApps/
> Entry points: ComputerDevice, ComputerApp, ComputerAppView, ComputerAppDefinition, ComputerInterfaceBehaviour, PdaInterfaceController, StationComputerController, DeviceSlots, DataDisk
> Status: partial
> Verified: 3fbae7eb5 — 2026-12-24

# Computers

## Overview

Devices that run apps ([pda.md](../../design/pda.md) §2–4): the PDA and the station computer, their slots, power and screens, the data disks that carry apps between them, and the apps. Built in [pda-and-apps](../2026-12_pda-and-apps.md).

**Three layers, each blind to the next.** An app knows its device but not the window; the device knows apps only as `ComputerApp`; the window knows apps only as `ComputerAppView`.

| Layer | Where | What it holds |
|---|---|---|
| The device | `Systems/Computers/ComputerDevice.cs` | Server state: installed apps, the open one, theme, mute, light, on or off, and the bill to the cell. Raises `Changed` and `ShutDown` |
| An app | a `ComputerAppDefinition` asset, a `ComputerApp` (server half) and a `ComputerAppView` (client half), joined by id | What the app keeps, answers and shows |
| The window | `UI/Computers/`, its own assembly | `ComputerInterfaceBehaviour` sends the screen and takes its requests; `PdaInterfaceController` and `StationComputerController` say who may work it. `ComputerScreen` draws the bars, the home page and the open app. The frame around it is the one every device wears (`MachineInterface/Components/DiegeticDeviceShell.uss`) |

**Nothing lists the apps.** Definitions are every asset in a `Resources/ComputerApps` folder (`ComputerAppCatalog`), halves are found by type in any assembly (`ComputerAppHalves<T>`), and `ComputerAppTests` fails if one lacks another.

**An app connects to a system from its own side.** Its server half subscribes in `OnInstalled` and lets go in `OnRemoved`, so it hears of things while closed, and the system never learns that devices exist. It sits in that system's folder: `Systems/Roles/CrewManifestApp.cs`. There are no apps "left running": an installed one always listens.

**One snapshot for every app.** `ComputerSnapshot` carries what every screen shows and the open app's part as bytes that only its two halves read. It is sent when something changed, at most five times a second plus once per request. Inputs come back through one RPC (`CmdInput`: app, action, number, text), dropped unless the sender's body may use the device (`MayUse`: a PDA in a hand or the ID slot, a computer in reach), the app is the open one, and the text is within its `MaxTextLength`.

**Another card is another person.** When the card changes, the device brings the open app up again: `OnClosed` and `OnOpened` run, `ComputerDevice.Opening` goes up, and the screen makes a new view, so nothing half done passes to whoever is next. Notes, the Hub and Settings are the device's own and carry on (`ComputerApp.IsTheCards`).

**A station computer goes by its user's own card.** `StationComputerController` tells the device whose turn it is (`ComputerDevice.ServerSetUser`), and with the slot empty `ComputerDevice.Card` is the card they have on them (`AccessCredentialResolver`), looked up again each tick and before each input. Apps read `Card` and `Access` and need not know; `CardIsWorn` tells, for the screen and for messaging, which doesn't list such a computer as a person's device. For the slot itself ask `DeviceSlots.ItemIn`.

**The two kinds** (`ComputerKinds`) differ in four places, and an app needn't care:

| | PDA | Station computer |
|---|---|---|
| Power | its cell, billed each second (`ComputerPower`) | the room's, through `BasicPowerConsumer`; it starts again when power returns if someone still looks at it |
| Signal | on the station only (`StationNetwork`) | always, and downloads run twice as fast |
| Screen | `ComputerTouch`, `ComputerHome`: a tap ring, a short wait, lists pulled | `ComputerMouse`, `ComputerDesktop`: a click sound, icons picked and then opened, scrollbars |
| Who works it | whoever holds or wears it | the first to open it; the rest watch in the machines' VIEW ONLY mode (`ServerSetViewOnly`), and the next in line takes over (`TurnQueue`) |

**An app's page is the same on both**, in smaller type on a computer. Settings, Notes, Messaging, the Hub, the Crew manifest and Supply have a desktop layout too, in `Views/<Name>View.Computer.cs`, made of `ComputerProgramParts` (tabs, tables, a status line) and `ComputerMenu`.

**Data disks** are items with a `DataDisk`: a `ComputerStorage` of their own that only the server knows. The Hub copies apps to and from the one in the slot, asking for neither a card nor a signal.

**Slots, not storage.** `DeviceSlots` sits on the device's root and owns up to four 1×1 `AttachedContainer`s, none of them interactive. A computer has only a card and a disk slot, and what it lacks is simply not wired:

| Slot | Container | Takes | Saved with the map |
|---|---|---|---|
| Card | the item's root container, shown at `CardPoint`, shrunk so only its top edge clears the case (the card's model is longer than the PDA's), read by `PDA.GetInsertedIdCard` | `Filters/Identification/PDA.asset` | yes |
| Pen | child `PenSlot` | `Filters/Identification/PDAPen.asset`, Tiny | no, a black pen is packed at spawn |
| Cell | child `CellSlot` | any `PowerCellItem` that isn't a megacell | no, a standard cell is packed at spawn |
| Disk | child `DiskSlot` | any `DataDisk` | no |

**In.** `ServerInsert` is the one way in: it picks the slot, refuses with a warning line, swaps a full card, pen or disk slot (`DeviceSlotSwap`: the old one goes to where the new one was) and plays the sound. Three things call it: `InsertIntoDeviceInteraction` from a click in the world or the inventory, the same interaction from the menu, and `CmdInsert` for a drag onto the device or a wrong item clicked on it.

**Out.** Eject and Take out are menu-only, so no click empties a slot: to the acting hand, the other hand, or the floor. A screwdriver drops the cell.

**Nothing else moves them.** `DeviceSlots` is an `IStorageAccessGate` that is always shut, and `ContainerViewer.CanModifyContainer` refuses a shut item's containers (`ItemStorage.IsShut`), so no transfer, drop or place command reaches a slot, whatever a client sends.

## Start here

- `Assets/Scripts/SS3D/Systems/Computers/ComputerDevice.cs` — the device; `ServerInstall`, `ServerRemove`, `ServerOpenApp`, `TryGetApp<T>`
- `Assets/Scripts/SS3D/Systems/Computers/ComputerApp.cs`, `ComputerAppDefinition.cs` — an app's server half and its data
- `Assets/Scripts/SS3D/Systems/Computers/ComputerStorage.cs`, `ComputerAppAccess.cs`, `ComputerPower.cs`, `StationNetwork.cs` — /tg/'s rules for space, access, watts and signal, as plain code
- `Assets/Scripts/SS3D/Systems/Computers/Apps/` — Notes, Settings and the Software Hub. The rest sit with their systems: `Systems/Roles/CrewManifestApp.cs`, `Systems/Comms/MessagingApp.cs`, `Systems/Economy/PayApp.cs`, `Systems/Cargo/SupplyRequestsApp.cs`, `DepartmentOrdersApp.cs` and `Bounties/BountiesApp.cs`, `Systems/Supermatter/SupermatterApp.cs`, `Systems/Atmospherics/AirScanApp.cs`, `Systems/Cleaning/CustodialLocatorApp.cs`, `Systems/Bots/BotKeeperApp.cs`
- `Assets/Scripts/SS3D/Systems/Comms/Conversation.cs` — a private conversation as a device keeps it, and whose card began it (`Of`); `MessagingApp` finds the devices that go by a person's card, and on a computer shows each card only its own
- `Assets/Scripts/SS3D/UI/Computers/ComputerAppView.cs`, `ComputerPage.cs`, `ComputerParts.cs` — an app's client half, and the rows, facts, buttons and fields it draws with
- `Assets/Scripts/SS3D/UI/Computers/ComputerScreen.cs`, `ComputerTouch.cs`, `ComputerMouse.cs`, `PullList.cs` — the screen; taps, clicks, lists
- `Assets/Content/Systems/UI/Computers/` — the layout, the styles, and a block of colours per theme in `Tokens/computer-tokens.uss`
- `Assets/Scripts/SS3D/Systems/Computers/DeviceSlots.cs` — the slots, what fits, insert and take out, examine lines, where the card shows
- `Assets/Scripts/SS3D/Systems/Computers/DeviceSlotInteractions.cs` — the three verbs
- `Assets/Scripts/SS3D/Systems/Computers/DeviceSlotSwap.cs`, `DeviceAudio.cs` — the swap and the hand-back; the sounds
- `Assets/Scripts/SS3D/Systems/Inventory/Containers/HeldItemUse.cs`, `IInventoryUseTarget.cs` — a held item used on an item in the inventory; `UI/StoragePanel/InventoryDrop.cs` for a drag
- `Assets/Scripts/Tests/EditMode/DeviceSlotTests.cs`, `Assets/Scripts/Tests/PlayMode/Scenarios/DeviceSlotScenarios.cs`; `ComputerAppTests.cs`, `ComputerScreenTests.cs`, `ComputerDeviceScenarios.cs` for the rest

## Extension points

**A new app**, with nothing edited outside its own files:

1. **Create → SS3D → Computers → App** in `Assets/Content/Data/ComputerApps/Resources/ComputerApps/`. The asset sets the id, name, icon, size, the devices it runs on, who may download or open it, and its place on the home page.
2. **Default or not:** *Comes With* names the devices that have it from the start; none means it must be installed. *Is System* keeps it from being removed.
3. The server half, a `ComputerApp` in the folder of the system it shows. Subscribe in `OnInstalled`, unsubscribe in `OnRemoved`, call `Changed()` when what `Write` sends has changed, `Device.ServerAlert()` for a sound, and check everything `Input` is given. It starts again when the card changes; if nothing in it is the card's and that would lose something, override `IsTheCards`.
4. The view, a `ComputerAppView` in `UI/Computers/Views/` (or any assembly that refers to it). `Read` mirrors `Write`; `Draw` fills a `ComputerPage` from `ComputerParts`, which look right in every theme; `Send` answers.

- **Reaching an app from its system:** `device.TryGetApp(out MyApp app)`.
- **Another theme:** a line in `ComputerThemes` and a `.pda-theme--id` block.
- **Another icon for rows:** a line in `ComputerIcons.uss`.
- **A PDA whose owner others don't see in Messaging:** tick *Unlisted* on its `ComputerDevice`, as the Syndicate one has.
- **Losing the network:** `StationNetwork.HasSignalAt` is the one place that decides.
- **Another item with a screen:** implement `IItemScreen`, and its slot in the HUD gets the open button.
- **A desktop layout for an app:** `if (OnComputer)` in its `Draw`, and the layout in `<Name>View.Computer.cs`. Without one it works as it is.
- **A computer that opens on an app:** derive from `AppTerminal` for a plain on or off setting, or call `ComputerDevice.ServerDedicate` (`ComputerDedication.cs`) with the app's id: it installs it and sets `StartApp`, so it comes up each time the computer is turned on. `DepartmentConsole`, `BountyTerminal` and `CargoConsole` ([cargo](cargo.md)) do.
- **A page that changes in place:** build it once in `Draw`, put each part that changes in a `ComputerPane`, and have `Refresh` call `Show` on each with what it shows now; it is filled again only when that differs. Lists keep their place and fields their text. For a clock use `ComputerParts.Clock` with `Left(seconds)`, so the server half needn't send one every second.
- **An app for a job:** add it to *Job Apps* on that job's PDA prefab. **A disk with apps:** a variant of the disk items with other *Apps*.
- **Another kind of device:** a controller from `ComputerInterfaceBehaviour` that says who may use it.
- **Something else for the pen slot:** put the `Traits/Identification/PDAPen.asset` trait in the item's starting traits. It must be Tiny.
- **Another item that takes things without being storage:** implement `IInventoryUseTarget` (a click runs its target verb) and `IInventoryDropTarget` (a drag asks the server). Its verb reads the held item through `HeldItems` and its reach through `HeldBy.CanReach`, which work from the world and from a slot.
- **A new PDA:** a variant of `PDA.prefab` inherits the slots. `SecurityPDA.prefab` isn't a variant, so a change to the slots goes in both.

## Screen size

A PDA's screen is always 762×562. A computer's takes 68% of the game window's width and 74% of its height, from 762×562 up to 1400×860 (`ComputerBinder.Fit`), so a program there must fill what it is given.

## Depends on / Used by

- **Depends on:** [inventory](inventory.md), [electricity](electricity.md) (`PowerCellItem`, the tick), [id-access](id-access.md) (the card's record), [area](area.md) (signal), [machine-interface](machine-interface.md) (the window and the SMES's typing and glow), action messages
- **Used by:** the systems that have an app (`Systems/Roles`). `Systems/Inventory` must not: `PDA` reads its own root container and knows nothing of `DeviceSlots`

## Pitfalls

- **A page is never drawn again under a press.** `ComputerScreen` holds back what arrives while the button or finger is down, a list glides, or a button waits for its second tap (`IsBusy`), then shows the latest. A `Redraw` or `TurnPage` the app asks for itself comes at once.
- **Don't redraw under someone typing.** A view with something half done returns true from `KeepsPage`, as Notes does.
- **`Write` and `Read` must match**, field for field: the bytes carry no names. Give each app a round-trip test.
- **Player text goes through `ComputerParts.Text`**, which never reads it as markup.
- **Filters read traits a server fills in:** in EditMode an item has none until the test adds its `_startingTraits`, so a filtered slot refuses everything.
- **`CanContainItem` is false for a full slot**, so it can't tell "wrong kind" from "occupied". `DeviceSlots` asks the slot's filter and size instead.
- **A PDA saved with two cards** (the slot used to be 2×2) loads with the first; the second is left out and named in the map's load report.

## Related docs

- Design: [pda.md](../../design/pda.md), [id-access.md](../../design/id-access.md) §3
- Effort: [2026-12_pda-and-apps](../2026-12_pda-and-apps.md)

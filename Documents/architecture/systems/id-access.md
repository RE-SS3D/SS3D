> Code paths: Assets/Scripts/SS3D/Systems/IdAccess/
> Entry points: IdAccessSubSystem, AccessCredentialResolver
> Status: partial
> Verified: 9339a7f97 — 2026-12-23

# ID / access

## Overview

Server-side crew identity rail and shared access checks per `Documents/design/id-access.md`. A `CrewRecord` holds the authoritative access bitmask; physical `IDCard` tokens bind to that record. Every consumer calls `IdAccessSubSystem.CheckAccess` against the holder's on-person credential. Machine interfaces, doors, and the ID console share this path.

## Start here

- `Assets/Scripts/SS3D/Systems/IdAccess/IdAccessSubSystem.cs` — crew records, card binding (`CardsBoundTo` lists a record's cards), `CheckAccess` (all of the required levels; `needsAll: false` takes any one, for a door an admin set so), console edits
- `Assets/Scripts/SS3D/Systems/IdAccess/AccessCredentialResolver.cs` — finds bound ID on inventory containers and hands (direct card or PDA-inserted)
- `Assets/Scripts/SS3D/Systems/IdAccess/AccessMask.cs` / `AccessLevel.cs` — flat bitmask model
- `Assets/Scripts/SS3D/Systems/IdAccess/AccessLevelCatalog.cs` — editable level list for ID console UI
- `Assets/Scripts/SS3D/Systems/IdAccess/AuthLogDeviceBehaviour.cs` — per-device auth log adapter
- `Assets/Scripts/SS3D/Systems/Inventory/Items/Identification/IDCard.cs` — physical token; no independent access state. It shows its record's bank balance, which the [economy](economy.md) pushes to it
- `Assets/Scripts/SS3D/Systems/Furniture/AirLockAccessGate.cs` — door access from room explicit/department requirements; legacy skin masks only outside assigned rooms
- `Assets/Scripts/SS3D/UI/MachineInterface/AccessGatedMachineInterfaceBehaviour.cs` — server ID scan session for machine UIs
- `Assets/Scripts/SS3D/UI/MachineInterface/IdConsoleController.cs` — Change ID gated editing
- `Assets/Scripts/SS3D/Systems/IngameConsoleSystem/Commands/IdAccessCommands/` — dev `accesscheck`, `accessgrant`, `accessrevoke`, `accesspreset`

## Extension points

**New consumer:** call `IdAccessSubSystem.CheckAccess(inventory, requiredMask, authLogDevice)`; attach `AuthLogDeviceBehaviour` when logging is needed.

**Credential resolution:** scans all `HumanInventory.Containers` plus `Hands.HandContainers`; accepts direct `IDCard` or card inside `PDA`.

**Machine UI gate:** subclass `AccessGatedMachineInterfaceBehaviour`, set `ReadIdControlId` and `RequiredAccess`; sync `AccessGranted`, `AccessScanning`, `AccessDenied` in snapshots.

**Per-viewer gate:** `VendingMachineController` keeps its own read for each viewer and checks again at each vend (not at a take from the tray), instead of the shared scan session.

**Department colour:** only the UI has one, the `--ui-dept-*` tokens in `Assets/Content/Systems/UI/Tokens/ui-tokens.uss`. Nothing in the world is coloured by department: map editor floor paint is named by colour (2026-12-20, owner; `TilePaintColors`, [tile](tile.md) Floor paint).

**Dev testing:** use in-game console commands, or turn on **SS3D → Dev → Id Access → Allow Console Access Editing** (`IdAccessDevSettings.AllowConsoleAccessEditing`) to bypass Change ID on the ID console. It is off by default, so editor play checks access as a release build does, and it resets with each domain reload. Release builds (not development builds) never bypass.

## Pitfalls

- **An empty required mask passes with no card at all:** `CheckAccess` with `AccessMask.None` succeeds for a bare body. A consumer that wants any crew ID must resolve the bound record first (`AccessCredentialResolver.TryResolveBoundRecord`, then `TryGetRecordView`), as the vendor does.

## Tests

- EditMode: `Assets/Scripts/Tests/EditMode/IdAccessTests/`.
- PlayMode `VendingScenarios` (`scenarios:Access`): the SecTech refuses an Engineering card and a revoked one.
- `Testing/ui/validate.sh --steps compile,scenarios:Access` (`AccessScenarios`): the test room's Security door refuses a body with no ID and one with an unprivileged ID, by click and by proximity, and opens once `accessgrant Security` updates the card's record.

## Depends on / Used by

- **Depends on:** [inventory](inventory.md) (ID cards, PDA, `HumanInventory`), [roles](gamemodes-roles-traits.md) (spawn-time record creation)
- **Used by:** [machine-interface](machine-interface.md), [economy](economy.md) (the card that pays), [area](area.md) (door defaults), [furniture](furniture.md) (airlocks)

## Related docs

- Design (read-only): [Documents/design/id-access.md](../../design/id-access.md)
- **Design deviation:** `AccessPresets.Captain` and the access bits on `Assets/Content/Data/Roles/Captain.asset` (102399) lack `Armory`, and [id-access.md](../../design/id-access.md) §5 also gives the Captain Evidence Lockup and AI Upload (owner, 2026-12-23). A Captain can't open an armory locker today; the preset and the asset both need changing.
- **Design deviation:** `AccessCredentialResolver` accepts a card in any container on the person. [id-access.md](../../design/id-access.md) §3 counts only the ID slot (bare or in a worn PDA) and the active hand.
- **Design deviation:** every airlock carries an `AuthLogDeviceBehaviour` (`AirLockAccessGate` requires it), so ordinary doors log too, and nothing shows a log to a player yet. [id-access.md](../../design/id-access.md) §6 logs only secure doors and the ID console.
- **Design deviation:** `AccessPresets.SecurityOfficer` (`IdAccessPermissionMapper.cs`) and `Security.asset` still include `Armory`, so an officer opens an armory. [id-access.md](../../design/id-access.md) §5 gives that level only to the Warden, the Head of Security and the Captain (station catalog Decision 7). No shipped map has an armory yet, and the owner is leaving the code as it is for now (2026-12-23).

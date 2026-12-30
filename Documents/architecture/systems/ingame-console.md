> Code paths: Assets/Scripts/SS3D/Systems/IngameConsoleSystem/, Assets/Scripts/SS3D/UI/DevConsole/
> Entry points: CommandsController, CommandRegistry, DevConsoleHost
> Status: partial
> Verified: fdd8c3397 — 2026-12-30

# In-game console

## Overview

The F12 dev/admin console. `CommandRegistry` (plain C#) discovers every `Command` subclass in every loaded assembly (not only `SS3D.Systems`, so UI assemblies can host commands that would otherwise create an asmdef cycle). It tokenizes lines, binds arguments against each command's declared parameters, and writes help, usage lines and "did you mean" suggestions from those same declarations. `CommandsController` is the FishNet shell: it routes a line to where its command runs, checks the caller's `PermissionSubSystem` role on the server, and writes one `AdminAction` line for every successful Administrator-or-higher command into the round's admin log, `AdminActionLog`, which the [admin inspector](admin-inspector.md) shares ([admin-tools.md](../../design/admin-tools.md) §1).

Commands are grouped by `CommandCategory` (Admin, Debug, Session, Test). The category only affects how `help` groups and hides commands; `AccessLevel` decides who may run them. `help` lists what your role can run, `help test` and `help all` widen it, and `help (command)` shows signatures, value lists and an example. Targets are `me`, a ckey (case-sensitive), `nearest` (closest body with health within 5 m, so combat dummies are reachable), `#<network object id>`, or a creature's name (`carp`: the closest one within 20 m). In the editor and development builds, holding the middle mouse button still on a body opens `EntityDebugMenu`, which runs `heal`, `down`, `ragdoll`, `kill` or `control` on it. The rework that produced this shape: [2026-11_console-commands](../../archive/architecture/2026-11_console-commands.md).

**Gaps against [admin-tools.md](../../design/admin-tools.md):** `round hold` holds the end screen (`RoundAdminAction.HoldEnd`), not the countdown that §6 describes; nothing pauses the countdown yet. `round extend` (`RoundAdminActions`) only lengthens the countdown, while §6's Extend adds time to the running round. The round's admin log (`AdminActionLog`) is in memory and readable only per target from the inspector so far; the admin panel's round log (§6–§7) reads the same store later.

**The panel** (UI Toolkit, shell Debug layer; drawn in the UI bible as `gameplay/dev-console.js`): the log, one line to type in, its suggestions and the command's arguments. Suggestions, the red of a mistake and the argument strip all come from the commands' declarations, so a new command gets them for free. Tab (or Right at the end of the line) takes the lit suggestion, Down goes into the list, Up steps through earlier lines that start with what is typed, Escape closes the list and then the panel, F12 toggles it (not while a machine panel has the keyboard). A line that can't work isn't sent, one your role can't run among them (the open panel follows a role that changes); who a target or an item is stays the server's to judge. Anyone can open it and is offered only what their role can run ([admin-tools.md](../../design/admin-tools.md) §8). Character names beside ckeys show only to Administrator and up, since they would give people away.

**Log viewer:** the third-party `IngameDebugConsole` prefab in `Boot.unity` is separate from this command console. It shows Unity logs and toggles on `` ` `` (BackQuote, which types ' on some layouts), except while a text field has focus (`InputInterface.IsCapturingText`, an SS3D edit in `DebugLogManager`; owner 2026-12-14); its corner counter is off unless Settings > Display > Show Log Indicator is on ([player settings](../2026-10_player-settings.md)). `IngameDebugConsole.Runtime` references `SS3D.Systems`, so code that touches `DebugLogManager` must live in a UI assembly, not Systems.

## Start here

- `IngameConsoleSystem/CommandRegistry.cs` — discovery, tokenizer, binding, `Execute` (never throws), help, suggestions, `Validate` (declaration rules)
- `IngameConsoleSystem/CommandsController.cs` — `ClientProcessCommand` (returns the result for help, unknown and Local commands; null when the server will answer), role check, admin log, answers
- `IngameConsoleSystem/EntityDebugMenu.cs` — the hold-middle-mouse testing menu; creates itself, uses IMGUI, suppresses interaction, camera and Escape while open
- `IngameConsoleSystem/CommandResolver.cs` — live `ICommandResolver`: `me` / ckey / `nearest` / `#id` / creature targets, body kinds (`EntityKinds`; a kind's name wins over an item's) and item names (`TryResolveItemAsset`: asset id, then prefab name, then item name, so a shared item name can't shadow a prefab; no `Assets.Get` missing-asset error)
- `IngameConsoleSystem/Commands/Command.cs`, `CommandParameter.cs` (`P.Target/Int/Float/Enum/Choice/Item/Text/Rest`), `Subcommand.cs`, `CommandArgs.cs`, `CommandResult.cs`, `CommandContext.cs` — the declaration API
- `IngameConsoleSystem/CommandCompletion.cs` — what fits at the caret, best first, and the line with a suggestion in it; `CommandLineCheck.cs` — what each word is and the first thing wrong, without running it; `CommandLine.cs` — words with their place in the line; `ConsoleHistory.cs` — Up and Down. Plain C#, no scene needed
- `IngameConsoleSystem/Commands/CommandValues.cs` — where suggested values come from (targets, players, items, reagents, access levels…)
- `UI/DevConsole/DevConsoleHost.cs` — on `Console.prefab` beside the controller: builds the panel on the shell, F12, sends lines and shows answers, holds the Console input context while the panel has focus. `DevConsoleView.cs` (the line and the keys), `DevConsoleLog.cs`, `DevConsoleList.cs`, `DevConsoleStrip.cs`, `DevConsoleWords.cs` (word colours, read from `DevConsole.uss`)
- Admin: `KillCommand` (`kill <target>`: any living body, through `Entity.Kill`), `HealCommand` (`heal <target>` is a full heal), `HungerCommand` (`hunger <target> <-10..30>`), `AddictCommand` (`addict <target> [0..3] [drug]`: puts a body in a stage of withdrawal at once, 0 cures it; without a stage it lists how hooked it is), `HurtCommand`, `BloodCommand` (`blood <target> <ratio>`: sets the blood ratio to test the blood bands; refused on invincible bodies), `SeverCommand`, `GibCommand` (`gib <target>`: bursts any body, `Entity.TryServerGib`: a person into limbs and organs, a creature into its blood, a bot into its parts, [health-gib](health-gib.md); also the MMB entity menu's **Gib**), `DustCommand` (`dust <target>`: any body to ash, `Entity.TryServerDust`; also the MMB menu's **Dust**), `ExplodeCommand` (`explode <target>`: gibs the body, then a blast on its tile, yield 340 and falloff 170, that reaches only the tiles beside it but breaks even a reinforced wall there, so a body against the hull opens the room to space; also the MMB menu's **Explode**), `SpillCommand` (`spill <liquid> [litres]`: pours a reagent on the floor in front of you, [liquids](liquids.md)), `DefibCommand`, `RagdollCommand`, `DownCommand` (`down <target>`: Downed and held there until a full heal), `GravityCommand` (`gravity [toggle|on|off]`: the station's gravity at once, every gravity generator forced to match, [gravity](gravity.md)), `InvulnerableCommand` (`invulnerable [toggle|on|off]`: your own player, no damage and open space walked on, the same flag as the map editor's Player Invincible and the editor toolbar's Invulnerable; it still floats without gravity), `ItemCommands/SpawnCommand` (`spawn <item> [feet|hand]`; `hand` routes two-handed rifles like a pickup; `spawn <body> [count]`: `spawn human`, `spawn carp 3`, up to 10 near you; `spawn Janicart`: one-off furniture, which is no item, on the free tile in front of you, `CommandResolver.Furniture`), `TransformCommand` (`transform <body> [target]`: turns a player into that kind), `ControlCommand` (`control <target>`: you take that body, and its player becomes a ghost), `SpawnDummyCommand`, `DiskCommand` (`disk [target]`, T3 wedge tool), `RoundCommand` (`round start|force|extend|cancel|end|hold|resume` → `RoundSubSystem.ServerRoundAdminAction`), `IdAccessCommands/` (`accesscheck`, `accessgrant`, `accessrevoke`, `accesspreset`), `ChangePermsCommand` (ServerOwner), `PlayerListCommand`, `GhostJumpCommand`, `PmCommand` (`pm <target> <message>`: an admin's message to one player, pinned in their OOC column with the bwoink, via `CommsSubSystem.SendAdminMessageTo`), `DeadChatCommand` (`deadchat`: a playing admin's dead chat, on or off for the body they're playing; off with each new body), `InspectCommand` (`inspect <target|#id> [overview|fields|log]`: prints what the [admin inspector](admin-inspector.md) shows)
- Debug: `BlastCommand`, `HurtStructureCommand`, `AtmosCommand` (`atmos heat|gas|pipe|wake`; `pipe <kPa>` fills the lines under the caller; heat and gas cover the caller's room unless `tile` is given, the gas spread over it), `AtmosDamageCommand`, `WindCommand` (`wind on|off|status`, `AtmosWind.BodiesIgnoreWind`), `DoorCommand` / `LightsCommand` (nearest airlock, caller's area), `AreaAmbienceCommand`, client-side `ScreenEffectCommand`, `EnergyVfxCommand`, `RangedMarkersCommand`, `ZoomCommand` (`zoom <3–15>`: local camera zoom, as the scroll wheel; lets scripted perf runs measure the zoomed-out view), `LagCommand` (`lag [ms] [jitter] [loss%]`: Local; adds a round trip to this client's connection through `SS3D.Networking.SimulatedLag`, `lag 0` stops it; editor and development builds only; the editor toolbar's Network Settings sets the same), `ItemCommands/CellChargeCommand` (`cellcharge <0–100>`: the charge of the [power cell or megacell](electricity.md) in your selected hand; Administrator), and `UI/MainHud/Commands/AlertStackCommand.cs` (MainHud asm)
- Test / Session: `ObserveSyncCommand` (Local; `observesync baseline|held|hurt|door-opened|lights-off|atmos [assert]`), `QuitCommand`, `ReconnectCommand`

**Awaiting answers:** `CommandsController.AnswerShown` fires for every answer the local console shows, local or from the server. `ScenarioConsole` (PlayMode tests) awaits it. `LineRun` fires before it for every line this client runs, typed or sent by a tool, and says whether the server answers; the log pairs answers with lines in order.

## Extension points

**New command:** subclass `Command` with a public parameterless constructor. Declare `Name` (lowercase, unique), `Category`, a one-sentence `Description` (no usage text), `AccessLevel`, `Type`, `Parameters` (a static array of `P.*`) or `Subcommands` (cached via `??=`), and an `Example` (arguments after the name). Implement `Perform(CommandContext, CommandArgs)` returning `CommandResult.Success` / `Error`. Use `context.CallerEntity` for "the caller's body" and a `P.Target()` first parameter for "acts on someone". Rules (checked by `CommandRegistry.Validate` in EditMode): an optional parameter can't be followed by a required one, and an optional `Target` or a `Rest` must be last.

**Suggested values:** targets, items, enums and choices suggest theirs by themselves. A `P.Text` whose values the game knows says where they come from: `P.Text("reagent").Suggest(CommandValues.Reagents)`, or a new `CommandValueSource` in `CommandValues` (read on the client, once while the caret stays on the argument). When the values hang on an earlier argument, `Suggest((role, before) => …)` gets the words before it: `spawn` offers no place for a body. Leave out what the command always refuses. `CommandValue`'s icon is a `con-icon--…` class in `DevConsole.uss`.

**Commands that call UI assemblies (MainHud, etc.):** put the `Command` subclass in that UI assembly (MainHud → Systems is fine; Systems → MainHud cycles).

**ID access dev commands:** use `IdAccessCommandUtilities` for inventory lookup, level/preset parsing and `UpdateRecordAccess`.

**Screen-effect debug:** client commands call [screen-effects](screen-effects.md); F2 menu is an alternate path on the same subsystem.

**Alert-stack debug:** client `alertstack` lives in [inventory](inventory.md) MainHud; F4 menu is the alternate path (F3 is local-speech debug).

## Pitfalls

- **T/B open chat or the map editor while typing in the console:** the Console input context belongs to the panel's focus (`InputTextEntryScope` in `DevConsoleHost`), not to it being open: with it open and the world clicked, the player walks on. The host lets go of it in `LateUpdate`, not as the focus goes: a machine panel under the console reads Escape in its own Update and closed on the same press.
- **One press does something twice:** UI Toolkit sends Tab as a key, as the letter it types and as a focus move, and Enter as a key and a letter. `DevConsoleView.Once` lets a key act once a frame.
- **The item database is keyed by asset GUID,** not name: suggest `item.gameObject.name`, which the resolver takes.
- **A tint from the bible glares in game:** UI Toolkit blends in linear space, so white at 7 % over the near-black plate reads as about 30 % grey. The console's tints are in `Tokens/dev-console-tokens.uss`.
- **A harness assertion that throws instead of returning `Error` fails the script outright:** `wait_console` retries on a returned `!Ok` result; `Execute` turns an exception into an error result too, but write "not yet" as `CommandResult.Error`, not a throw.
- **A command class that isn't public and top-level is invisible:** `DiscoverCommands` skips nested and non-public types, so the EditMode tests' private fakes stay out of the roster. Declare real commands as `public class`.
- **Arity is checked before parsing:** extra tokens fail as "too many arguments" before any target resolves. Before that, `disk one two` reported `no player with ckey 'one'`.
- **Ckeys are case-sensitive targets** (`PlayerSubSystem.GetPlayer` matches exactly); `me` avoids the problem in scenarios.

## Tests

- EditMode: `Tests/EditMode/CommandRegistryTests.cs` — tokenizer, binding, defaults, subcommands, help, suggestions, declaration rules, and every real command's declaration and example. `ConsoleLineTests.cs` — suggestions, taking one, word kinds, mistakes and history, and every real example through the panel's own check. `DevConsoleLogTests.cs` — which line each answer lands on, also after a clear. `DevConsoleViewTests.cs` — the panel driven with keys: a role that changes under a line, and Down after taking a line from the log.
- PlayMode scenarios drive commands through `ScenarioConsole` (`Tests/PlayMode/Framework/Scenarios/`), which awaits `AnswerShown`; `ConsoleToolScenarios` covers disk, ghostjump, `nearest` on a dummy, error and usage answers, role refusal and `round` mode checks; `EntityControlScenarios` covers `spawn` with a body and with furniture, `transform` and `control`.
- Multiplayer smoke: `Testing/multiplayer/scenarios/observer-sync*.txt` use `atmos`, `door`, `lights`, `hurt` and `observesync`; `late-join*` use `playerlist`.

## Depends on / Used by

- **Depends on:** [permissions](permissions.md), [id-access](id-access.md) (access dev commands), [entities](entities.md), [inventory](inventory.md) (incl. MainHud-hosted `alertstack`), [screen-effects](screen-effects.md), [rounds-lobby](rounds-lobby.md) (`round`), [inputs](inputs.md) (Console context), [ui-shell](ui-shell.md) (Debug layer)
- **Used by:** [Multiplayer testing](networking-session-testing.md) (`console` / `wait_console` route through `CommandsController.ClientProcessCommand`), PlayMode scenarios

## Related docs

- Effort: [2026-11_console-commands](../../archive/architecture/2026-11_console-commands.md) — shipped
- Design (read-only): [admin-tools.md](../../design/admin-tools.md) — permission tiers, ahelp, stealth observation, world intervention, moderation this system will eventually need to expose
- [id-access](id-access.md)
- [screen-effects](screen-effects.md)
- [2026-07_agent-first-composition](../2026-07_agent-first-composition.md)
- [ui-shell](ui-shell.md)
- [INDEX.md](../INDEX.md)

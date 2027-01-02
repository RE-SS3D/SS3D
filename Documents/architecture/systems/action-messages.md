> Code paths: Assets/Scripts/SS3D/Systems/ActionMessages/, Assets/Scripts/SS3D/Interactions/Interfaces/INarratedInteraction.cs
> Entry points: ActionMessageSubSystem, INarratedInteraction, InteractionNarration
> Status: partial
> Verified: 857098978 — 2026-12-27

# Action messages

## Overview

Short narrated lines for what an animation alone doesn't explain ([action-messages.md](../../design/action-messages.md)). The server picks recipients by visibility level and sends a string key plus actor, target and item `NetworkObject` refs over a TargetRpc, never formatted text. Each client formats names through [examine](examine.md)'s `PresentedIdentity`, so a disguise reads the same in examine and in action lines.

- **Public** — everyone within `ActionMessageConfig.PublicRange` (hearing range); each client drops the line if its `VisionSubSystem.IsVisible` rejects the actor, or if the actor is a ghost the viewer has hidden.
- **Close** — filtered on the server to `CloseRange` (2.5 m).
- **TargetOnly** — the target's owner only. The actor never gets their own line, so a line for the one who did it goes out with no actor (`TellActor`, Extension points).

A line whose actor is behind a locker's door or in a disposal pipe (`StowRegistry`, [disposal](disposal.md)) goes out as TargetOnly whatever its level (`ActionMessageRecipients.LevelFor`): a client could not drop it by sight, since the locker itself is in view.

`CommsFeedController` binds both client events, `ClientLineReceived` (an `ActionLine`) and `ClientWarningReceived`, and does two things with each line ([chat-audio-screens](chat-audio-screens.md)):

- **The action feed**, top centre of `UiLayer.Hud`: `ActionFeedModel` (pure; five lines, 5 s and a 0.4 s fade, a repeat counted, the oldest of the lowest `ActionFeedKind` dropped when full) drawn by `ActionFeedView` inside `CommsFeedView`. While the announcement banner is up, `CommsFeedView.Tick` moves the stack down by the banner's height (`MoveDown`, eased by the USS transition).
- **The chat window:** `CommsSubSystem.LogAction` puts the plain text in `ClientChatLog` as `OocChannel.Action`, which the chat column and the Chat tab read.

The kind comes from the line (`ActionFeedModel.KindOf`): not aimed at the viewer is Routine, aimed and hostile is Hostile, otherwise AimedAtYou; a warning is a Refusal. An injury with no actor (`ShockFelt`, `CrushFelt`, in `ActionMessageKeys.IsHostile`) is Hostile too. Only a line with an actor other than the viewer is aimed at them (`IsAimedAtViewer`), so anything else sent with no actor, what came of your own action or what your body feels, is Routine. Repeats are counted per actor (`ActionLine.ActorId`). Nothing here is drawn over a head (owner, 2026-12-27).

Every line's names are coloured, the actor in amber and the target in cyan (`ActionNameColours`; an item's name only loses its angle brackets, `Plain`), with the words between them italic (`ItalicAround` wraps each stretch of text outside a name from its first letter to its last). `ActionLine.Markup` carries the tags and `ActionLine.Text` is the same line without them, for the log. Names are player-authored, so `ActionNameColours` removes their angle brackets before wrapping them. The point is the one gesture line (`ActionMessageKeys.IsGesture`, `ActionLine.Gesture`): its row has a pointing hand. A person is named bare and said as "you" when it is the viewer, a thing takes "the", the pointer's own body says "is pointing at themselves" (`PointAtSelf`, for everyone, the pointer included), and a bare spot says "is pointing over there". The actor sees their own copy: `ShowOwnLine` raises it on the owner's client, from the target their screen already shows, since the server never sends an actor their own line. Both come from Inventory's events (`Hands.ServerPointed` on the server, `PointAim.OwnerPointed` on the owner), and `PointKeyFor` picks the key here, so Inventory doesn't use this system.

Consumers: the examine cue (holding examine on someone within `CueRange`, one per pair per 5 s), the take-from-character warning (target-only), the light switch (public), slipping on a banana peel or a wet floor, a dry mop or an empty bucket, and throwing up, peeing and pooping (public, or target-only for "You don't need to go."; [cleaning](cleaning.md)), planting a breaching charge (close), the nuclear device (loading the disk and unscrewing the panel close; arming and cutting the wires public, each said as the step starts), pointing (public; `Hands.CmdPoint` names the target, see [inventory](inventory.md)), petting a creature (public, `NpcPetInteraction`) and an unarmed hit on a creature (public, "hits", or "kicks" on a pet; `MeleeHitInteraction`, see [npcs](npcs.md)). A creature with a proper name (Ian) keeps its capital mid-sentence; other examine names are lower-cased. Not built: sound lines, failure reasons (`IExplainsFailure`). Status per phase: [2026-11_examine-and-action-feedback](../2026-11_examine-and-action-feedback.md).

**Warnings.** A refusal the player has to notice goes through `Warn`, not `Narrate`: an amber row in the same feed, and in the chat window. Client-side refusals (the hardsuit helmet's "Remove your headgear first.", a denied map editor) reach it through `CommsFeedController.ShowNotice`; the main HUD's go by way of `HudNotices.Show`. `WarnLocal` is `Warn` raised on the player's own client, with the same keys and templates: a click on a stack that can't join the one in hand (`StackRefusalNotice`, `Systems/Interactions`).

## Start here

- `Systems/ActionMessages/ActionMessageSubSystem.cs` — `Narrate` (server), `RequestExamineCue` / `CmdExamineCue`, `TargetLine` → `ClientLineReceived`, `Warn` and `WarnLocal` (client) → `ClientWarningReceived`
- `Systems/ActionMessages/ActionMessageRecipients.cs` — the recipient split (pure, EditMode-tested)
- `Systems/ActionMessages/ActionMessageKeys.cs` — keys and English templates (`{0}` actor, `{1}` target, `{2}` item)
- `Systems/ActionMessages/SmokingLines.cs` — smoking's keys, here so that this folder doesn't use `Smoking`
- `Systems/ActionMessages/ActionNameColours.cs` — the two name colours, the markup guard, `Plain` and `Strip` (pure, EditMode-tested)
- `Systems/ActionMessages/ExamineCueLimiter.cs`, `ActionMessageConfig.cs`, `ActionLine.cs`, `ActionVisibility.cs`
- `Systems/ActionMessages/Editor/ActionMessageHubRecipe.cs` — puts the subsystem on `NetworkSystemsHub.prefab`
- `Interactions/Interfaces/INarratedInteraction.cs` — `INarratedInteraction`, `InteractionNarration.ServerNarrated`; raised by `InteractionSource` after a server `Start`
- `Systems/Comms/CommsFeedController.cs` — `HandleActionLine`, `ShowNotice`; `ActionFeedModel.cs`, `UI/ActionFeedView.cs`, styles at the end of `CommsFeed.uss` (`action-line--*`)

(Paths under `Assets/Scripts/SS3D/`.)

## Extension points

- **Narrate an interaction:** implement `INarratedInteraction.TryGetNarration` (return false when nothing happened; failures are private, design §3). `ToggleInteraction.NarrationKey` covers simple toggles. Capture anything the effect destroys (a held item's parent) during `Start`.
- **Narrate a non-interaction event:** `SubSystems.Get<ActionMessageSubSystem>().Narrate(key, actor, target, item, level)` on the server.
- **What came of the player's own action** ("You refill the welder."): `TellActor(key, actor, target, item, amountMl)`, or `PourLines.ToActor` from an interaction's `TryGetNarration`; `Tell(key, actor, word)` when the line says a word no object carries. `Narrate` with the player as actor, at target-only, reaches nobody. Design §3 says which of these a player should get.
- **Why something didn't work:** `Warn(key, actor, word, item)`, never a target-only `Narrate`, which the feed shows as an ordinary line. An interaction that narrates its refusal lists the key in `ActionMessageKeys.IsRefusal`, and `ActionMessageSubSystem` warns with it; such a template may only name the item ({2}).
- **Why a click did nothing, when the player's own client already knows:** `WarnLocal(key, word, item)`, with the word as {0} and the item as {2}. Only for a refusal that decides nothing and reads state every client has; when the server refuses, it calls `Warn`.
- **New line:** add the key and English template to `ActionMessageKeys`, then run `ExamineIdentificationKeySetup.AddExamineFeedbackKeys` to write it into the Examine table.

## Pitfalls

- **The Interactions assembly can't reference Systems:** narration goes out through the static `InteractionNarration.ServerNarrated` event, which `ActionMessageSubSystem` subscribes to in `OnStartServer`. Raising it before the hub has started drops the line silently.
- **Don't filter Public lines with server `LineOfSight`:** it disagrees with the FOV at windows and furniture ([examine](examine.md) Pitfalls). The client's `VisionSubSystem.IsVisible` decides.
- **"You" is opt-in:** a line names the viewer by their own name unless its key is in `ActionMessageKeys.NamesViewerAsYou` (the point, and the help lines: hug, pat, shake, helped up). Word such a line so it reads with a name and with "you".
- **A thing in a line worded for people needs its "the":** people go by a bare name ("throws Ana Ruiz"), so a dusted person's skeleton, which is grabbed, thrown and crushed in the same lines, gets it from `ActionMessageKeys.WithThe` ("throws the human skeleton").
- **Lines live in the Examine table** under `action.` keys, not a separate ActionMessages table, so the Examine keyword audit covers them. A new key reads its English template until `ExamineIdentificationKeySetup.AddExamineFeedbackKeys` has written it into the table.
- **Rich text is only for the names a line colours.** The feed's labels parse tags for narrated lines, so any other text that goes into `ActionLine.Markup` must not carry player-authored `<`; `ActionNameColours` is the one place that wraps a name. Refusal rows and the chat window have rich text off: give them `ActionLine.Text`.
- **`TargetWord` keeps an `actor` parameter it no longer uses**, so that the RPC reads the same to older clients. Drop it with the next protocol bump.

## Tests

- EditMode: `ActionMessageTests` (recipient split per level, cue rate limit, formatting, the lines told to the actor, the point's keys and coloured names, markup guard, `Strip`, toggle narration); `ActionFeedTests` (the feed's order, count, cap and expiry, each line's kind, the refusals, the merged chat log and what the column recalls of it).
- PlayMode: `ExplosivesScenarios.AttachedCharge_FallsWhenItsWallIsDestroyed` (plant narration on a live host).
- AssetAudit: `ServerRpcAuthorityAuditTests` lists `CmdExamineCue` as Revalidated.

## Depends on / Used by

- **Depends on:** [examine](examine.md) (`PresentedIdentity`, `ExamineText`), [entities](entities.md), [interactions-framework](interactions-framework.md), vision ([rendering](rendering.md)), [core-subsystems](core-subsystems.md) (hub)
- **Used by:** [chat-audio-screens](chat-audio-screens.md) (feed, chat window), [examine](examine.md) (cue), [inventory](inventory.md) (take warning), [interactions-runtime](interactions-runtime.md)

## Related docs

- Design (read-only): [action-messages.md](../../design/action-messages.md), [examine.md](../../design/examine.md) §4–§5
- Effort: [2026-11_examine-and-action-feedback](../2026-11_examine-and-action-feedback.md) — in-progress
- Visual brief (chip and sound-line look): [examine-feedback-visual-brief.md](../../plans/examine-feedback-visual-brief.md)

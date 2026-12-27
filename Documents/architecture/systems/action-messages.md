> Code paths: Assets/Scripts/SS3D/Systems/ActionMessages/, Assets/Scripts/SS3D/Interactions/Interfaces/INarratedInteraction.cs
> Entry points: ActionMessageSubSystem, INarratedInteraction, InteractionNarration
> Status: partial
> Verified: 5fac0a4ed — 2026-11-11

# Action messages

## Overview

Short narrated lines for what an animation alone doesn't explain ([action-messages.md](../../design/action-messages.md)). The server picks recipients by visibility level and sends a string key plus actor, target and item `NetworkObject` refs over a TargetRpc, never formatted text. Each client formats names through [examine](examine.md)'s `PresentedIdentity`, so a disguise reads the same in examine and in action lines.

- **Public** — everyone within `ActionMessageConfig.PublicRange` (hearing range); each client drops the line if its `VisionSubSystem.IsVisible` rejects the actor.
- **Close** — filtered on the server to `CloseRange` (2.5 m).
- **TargetOnly** — the target's owner only. The actor never gets their own line.

Lines render as chips on the actor through the local speech chip controller ([chat-audio-screens](chat-audio-screens.md)): `SpeechMode.Action`, smaller, italic, `LocalSpeechConfig.ActionFadeDuration` (2.5 s), sharing the crowd cap. `CrowdCapRanker.RankByTier` orders speech, then hostile lines aimed at you, then lines aimed at you, then routine ones, then proximity. A line aimed at you with no actor sits on your own head.

The point is the one gesture line (`ActionMessageKeys.IsGesture`, `ActionLine.Gesture`): "{actor} is pointing at {target}.", the actor in amber and the target in cyan (`ActionNameColours`), as rich text on the chip's line label (the one line that turns rich text on; every other chip keeps it off and names its actor in its own label, [chat-audio-screens](chat-audio-screens.md)), with the words between and after the names in italic (owner request 2026-12-05: "italic for the 'is pointing at' part, keep names as they are"): `ActionNameColours.ItalicAround` wraps each stretch of text outside a name from its first letter to its last, so the spaces around the names and the closing full stop stay upright. A gesture chip is drawn as a speech chip (the speak look, upright; the mode stays `Action` for ranking, visibility and the department edge) 30% smaller (owner request 2026-12-05: `comms-subtitle--gesture` is `scale: 0.7` about the chip's bottom centre, so the width maths stay the speech chip's), led by an icon, `LocalSpeechConfig.PointIcon` (the Kenney Outline `hand_thin_point` SVG as a `VectorImage`), set on `LocalSpeechBubbleChip`'s icon in the slot the other chips' icons use. A person is named bare and said as "you" when it is the viewer, a thing takes "the", the pointer's own body says "is pointing at themselves" (`PointAtSelf`, for everyone, the pointer included), and a bare spot says "is pointing over there". Names are player-authored, so `ActionNameColours` removes their angle brackets before wrapping them, and the chip measures its width on `ActionNameColours.Strip(text)` (which takes out our colour and italic tags and nothing else) because the tags take no room. The actor sees their own copy: `ShowOwnLine` raises it on the owner's client, from the target their screen already shows, since the server never sends an actor their own line. Both come from Inventory's events (`Hands.ServerPointed` on the server, `PointAim.OwnerPointed` on the owner), and `PointKeyFor` picks the key here, so Inventory doesn't use this system.

Consumers: the examine cue (holding examine on someone within `CueRange`, one per pair per 5 s), the take-from-character warning (target-only), the light switch (public), slipping on a banana peel or a wet floor, a dry mop or an empty bucket, and throwing up, peeing and pooping (public, or target-only for "You don't need to go."; [cleaning](cleaning.md)), planting a breaching charge (close), the nuclear device (loading the disk and unscrewing the panel close; arming and cutting the wires public, each said as the step starts), pointing (public; `Hands.CmdPoint` names the target, see [inventory](inventory.md)), petting a creature (public, `NpcPetInteraction`) and an unarmed hit on a creature (public, "hits", or "kicks" on a pet; `MeleeHitInteraction`, see [npcs](npcs.md)). A creature with a proper name (Ian) keeps its capital mid-sentence; other examine names are lower-cased. Not built: sound lines, the comms feed's Actions history (the feed has no scrollback yet), failure reasons (`IExplainsFailure`). Status per phase: [2026-11_examine-and-action-feedback](../2026-11_examine-and-action-feedback.md).

**Warnings.** A refusal the player has to notice goes through `Warn`, not a chip: it shows on the HUD's notice line at the top of the screen (`MainHudView.ShowNotice`, as the hardsuit helmet's "Remove your headgear first." does). Disposal's refusals use it: a chip over your own head was missed (owner play, 2026-12-16).

## Start here

- `Systems/ActionMessages/ActionMessageSubSystem.cs` — `Narrate` (server), `RequestExamineCue` / `CmdExamineCue`, `TargetLine` → `ClientLineReceived`, `Warn` → `ClientWarningReceived`
- `Systems/ActionMessages/ActionMessageRecipients.cs` — the recipient split (pure, EditMode-tested)
- `Systems/ActionMessages/ActionMessageKeys.cs` — keys and English templates (`{0}` actor, `{1}` target, `{2}` item)
- `Systems/ActionMessages/SmokingLines.cs` — smoking's keys, here so that this folder doesn't use `Smoking`
- `Systems/ActionMessages/ActionNameColours.cs` — the two name colours, the markup guard and `Strip` (pure, EditMode-tested)
- `Systems/ActionMessages/ExamineCueLimiter.cs`, `ActionMessageConfig.cs`, `ActionLine.cs`, `ActionVisibility.cs`
- `Systems/ActionMessages/Editor/ActionMessageHubRecipe.cs` — puts the subsystem on `NetworkSystemsHub.prefab`
- `Interactions/Interfaces/INarratedInteraction.cs` — `INarratedInteraction`, `InteractionNarration.ServerNarrated`; raised by `InteractionSource` after a server `Start`
- `Systems/Comms/LocalSpeechBubbleController.cs` — `HandleActionLine`; styles in `LocalSpeechBubble.uss` (`comms-subtitle--action`)

(Paths under `Assets/Scripts/SS3D/`.)

## Extension points

- **Narrate an interaction:** implement `INarratedInteraction.TryGetNarration` (return false when nothing happened; failures are private, design §3). `ToggleInteraction.NarrationKey` covers simple toggles. Capture anything the effect destroys (a held item's parent) during `Start`.
- **Narrate a non-interaction event:** `SubSystems.Get<ActionMessageSubSystem>().Narrate(key, actor, target, item, level)` on the server.
- **New line:** add the key and English template to `ActionMessageKeys`, then run `ExamineIdentificationKeySetup.AddExamineFeedbackKeys` to write it into the Examine table.

## Pitfalls

- **The Interactions assembly can't reference Systems:** narration goes out through the static `InteractionNarration.ServerNarrated` event, which `ActionMessageSubSystem` subscribes to in `OnStartServer`. Raising it before the hub has started drops the line silently.
- **Don't filter Public lines with server `LineOfSight`:** it disagrees with the FOV at windows and furniture ([examine](examine.md) Pitfalls). The client's `VisionSubSystem.IsVisible` decides.
- **"You" is opt-in:** a line names the viewer by their own name unless its key is in `ActionMessageKeys.NamesViewerAsYou` (the point, and the help lines: hug, pat, shake, helped up). Word such a line so it reads with a name and with "you".
- **Lines live in the Examine table** under `action.` keys, not a separate ActionMessages table, so the Examine keyword audit covers them. A new key reads its English template until `ExamineIdentificationKeySetup.AddExamineFeedbackKeys` has written it into the table.
- **Rich text is only for the names a line colours.** The chip's line label parses tags, so any other text that goes through `ActionLine.Text` must not carry player-authored `<`; `ActionNameColours` is the one place that wraps a name. Any new width measure of an action line has to `Strip` first. A gesture chip's icon slot (28 px) is in the USS padding and in `FitChipWidth`'s `padX`: change both together.

## Tests

- EditMode: `ActionMessageTests` (recipient split per level, cue rate limit, formatting, the point's keys and coloured names, markup guard, `Strip`, ranker tiers, toggle narration).
- PlayMode: `ExplosivesScenarios.AttachedCharge_FallsWhenItsWallIsDestroyed` (plant narration on a live host).
- AssetAudit: `ServerRpcAuthorityAuditTests` lists `CmdExamineCue` as Revalidated.

## Depends on / Used by

- **Depends on:** [examine](examine.md) (`PresentedIdentity`, `ExamineText`), [entities](entities.md), [interactions-framework](interactions-framework.md), vision ([rendering](rendering.md)), [core-subsystems](core-subsystems.md) (hub)
- **Used by:** [chat-audio-screens](chat-audio-screens.md) (chips), [examine](examine.md) (cue), [inventory](inventory.md) (take warning), [interactions-runtime](interactions-runtime.md)

## Related docs

- Design (read-only): [action-messages.md](../../design/action-messages.md), [examine.md](../../design/examine.md) §4–§5
- Effort: [2026-11_examine-and-action-feedback](../2026-11_examine-and-action-feedback.md) — in-progress
- Visual brief (chip and sound-line look): [examine-feedback-visual-brief.md](../../plans/examine-feedback-visual-brief.md)

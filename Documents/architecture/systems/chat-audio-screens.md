> Code paths: Assets/Scripts/SS3D/Systems/Comms/, Assets/Scripts/SS3D/Systems/Screens/, Assets/Content/Data/Comms/Channels/, Assets/Content/Systems/UI/Comms/
> Entry points: CommsSubSystem, LocalSpeechBubbleController, CommsFeedController, PlayerCameraSubSystem, CameraSubSystem, CameraFollow
> Status: partial
> Verified: e2f86cf20 — 2026-11-05

# Chat / audio / screens

## Overview

In-game comms hub, local-speech UI, non-diegetic radio/announcement feed, and camera/screen
controllers. Audio has its own map — [audio](audio.md). Camera pose is still multi-writer — see
[camera ownership](../2026-07_camera-ownership.md).

**Chat command:** `/bug <note>` is intercepted in the server's OOC handler (`CommsSubSystem.Ooc.cs`) and in-round compose forwards it to OOC; it writes `bugs.jsonl` and answers with a notice instead of posting ([rounds-lobby](rounds-lobby.md), `BugCommand`). A bare `/bug` never reaches the server: `CommsSubSystem.SendOoc` opens the bug report dialog through `BugReportRequests` ([ui-shell](ui-shell.md)).

**Comms hub:** `CommsSubSystem` owns local speech (proximity ObserversRpc) and non-positional radio /
announcements (`CommsMessage` broadcast; radio to all clients, announcements only to connections
with a spawned crew body, so lobby clients never get the round-start welcome). Legacy `ChatSubSystem` / `Engine.Chat` purged;
channel SOs live under `Assets/Content/Data/Comms/Channels/` (`CommsChannel` / `CommsChannels`).

Local speech: weighted chips + T-compose (Enter speak / Shift+Enter whisper / Ctrl+Enter shout). Action lines ride the same chips as `SpeechMode.Action` (smaller, italic, 2.5 s) and share the crowd cap; `CrowdCapRanker.RankByTier` ranks speech above action lines ([action-messages](action-messages.md)). Chip text helpers: `LocalSpeechChipText`.
**Tab / Shift+Tab** cycles Local → compose-available radio (Engineering/Security). Leading slash
prefixes (`/eng`, `/sec`, `/announce`) also route commit (prefix wins over Tab); Announcement is
prefix-only (not in Tab). Radio → `CmdSendRadio`; announce → `CmdSendAnnouncement`. Feed UI on
`UiShell` HUD: middle-left radio stack + top ALL-STATION banner.

**OOC / LOOC / Admin chat (comms.md §7):** server-attributed, rate-limited broadcasts in the
`CommsSubSystem.Ooc.cs` partial. OOC goes to everyone, Admin only to Administrators, and LOOC to
spawned players within 10 m of the sender's body. The server keeps a bounded OOC/Admin history,
replayed by id on connect. The lobby/Escape shell Chat tab is the only UI so far; there is no
HUD feed yet.

## Start here

- `CommsSubSystem.cs` — local + radio/announce hub; `SendAnnouncement` / `HandleAnnouncementRequest`;
  `TryResolveComposePrefix`; transcript `Logs/Comms.txt` on server. `SendPrivateFeed` (server) puts one line
  in a single player's radio feed under a custom header, overheard by nobody (Nuke Ops `OperativeBriefing`).
- `CommsSubSystem.StationCue.cs` — `SendStationCue(soundId)` (server): a sound with no banner for every player with a body, played by `CommsFeedController` on the announcement source (the nuke's final alarm)
- `CommsSubSystem.Ooc.cs` — `SendOoc` / `RequestOocHistory` (client), `PostOocSystem` (server); `OocChat.cs` — messages, `OocChatRules`, `OocRateLimiter`, `OocChatHistory` (EditMode-tested in `OocChatTests`).
- `LocalSpeechEmitter` — `CmdSpeak` / `CmdSendRadio` / `CmdSendAnnouncement` on the speaking Entity; `CanSpeak` reads health. All three server handlers refuse critical, unconscious, arrested or dead speakers; OOC remains separate.
- `CommsComposePrefix` — pure `/token` parse/strip (EditMode-tested).
- `LocalSpeechBubbleController` + `LocalSpeechBubbleView` — head chips + compose on
  `UiShell` `UiLayer.Overlay` (not the hub/MI UIDocument).
- `CommsFeedController` + `CommsFeedView` — attaches to `UiLayer.Hud`; radio middle-left (header +
  radio-tower icon + sender top row), announce top. Announcements always play `StationAnnounce`
  first; when it ends, the banner reveals and optional `CommsMessage.SoundId` follow-up (e.g.
  `StationWelcome`) starts in parallel.
- Channel settings: `Assets/Settings/CommsChannelsSettings.asset`.
- Screens: `PlayerCameraSubSystem`, `CameraSubSystem`, `CameraFollow` (guard `isActiveAndEnabled`).
- Camera controls (as in Space Station 3D Deluxe): the scroll wheel zooms out to 16 m. A middle drag picks its axis from its first 8 pixels: sideways turns the view (a fast flick snaps 90°), up or down tilts it between 30° (side-on) and 85° (almost straight down), 0.25° a pixel. `=` / `-` still tilt.

## Extension points

- Mode-pip fading hints (comms.md §5); whisper presence-while-typing for other viewers.
- OOC/LOOC lines in the in-round `CommsFeedView` (§7 typography); mute/ban moderation; persistent history.
- PDA log / history ([comms.md](../../design/comms.md) §9).
- A station device speaking on a department radio channel: server `CommsSubSystem.SendDeviceRadio(channelId, sender, text)` (the cargo console announces pending orders on `Supply`, [cargo](cargo.md)).
- Channel radial; headset/ID gating (MVP2 S4) — replaces interim Tab + slash prefixes.
- More compose prefixes: set `CommsChannel.ComposePrefix` (or Radio Abbreviation fallback) +
  `AvailableInCompose` / announcement writability flags.

## Pitfalls

- **Critical characters talking:** validate `LocalSpeechEmitter.CanSpeak` inside all three server handlers, not only in the compose UI. Critical can still have `IsConscious == true`, so speech must require Healthy state as well as consciousness and no cardiac arrest.

- **Local speech on UiShell Overlay:** do not attach bubbles/compose to the hub UIDocument —
  `MachineInterfaceHost` disables it while closed, and a child `UIDocument` under the hub cannot
  set its own `PanelSettings` (Unity asserts parent panel mismatch). Use `UiLayer.Overlay`.
- **Channel pick (design deviation):** Tab cycle + slash prefixes replace design §6 radial /
  §5 “no typed prefixes” for this slice. Do **not** add SS13 `;` / `:h` aliases — slash only.
  `CommsChannel.ComposePrefix` optional; Radio defaults to lowercased Abbreviation. Unknown `/token`
  stays literal local text. Empty body after a known prefix closes compose.
- **Announcements:** all `Announcement`-kind traffic uses the top banner (no routine→feed split yet).
  Client always plays `StationAnnounce` first; missing clip falls through to immediate reveal.
  Optional `CommsMessage.SoundId` is a follow-up started with the banner (round-start:
  `StationWelcome` + welcome copy). Player `/announce` is unlocked (`StationAlerts` not CodeOnly);
  not listed in Tab. Third-party clip credit:
  [Sound ATTRIBUTIONS](../../../Assets/Art/Sound/ATTRIBUTIONS.md).
- **Headset traits** on `CommsChannel` are data-only until MVP2 gating — Tab compose only lists
  channels with `AvailableInCompose` (Engineering + Security for now).
- **Radio feed:** middle-left stack (`justify-content: center`); top row is radio-tower icon +
  channel header left + sender (ckey) right. Icon is `delapouite/radio-tower.svg` (VectorImage),
  tinted to the channel accent.
- **Do not resurrect UGUI always-on chat.**
- **Speech bubbles invisible / NaN size:** `EnsureOverlay` must require `root.panel != null` and tear
  down on disable (UIDocument rebuild orphans).
- **Compose:** `TextEntry` + `InputTextEntryScope` + TrickleDown Enter/Tab; draft focus lock; measure
  draft width via Label proxy; no USS `translate: -50%` on draft or announce banner.
- **Tab channel cycle:** while composing, Tab is edge-detected from `Keyboard.current` in
  `LateUpdate` — UITK TextField focus swallows Tab (focus navigation) so InputActions/KeyDown are
  unreliable. Also ignore `NavigationMoveEvent` on the draft. Draft chrome shows `LOCAL` /
  `ENG > OPEN` / `ALL-STATION` (prefix). Empty channel settings recover via loaded assets / Editor
  AssetDatabase.
- **Objectives hold-to-show removed:** legacy `Other/Fade` (Tab) binding erased; uGUI panel stays
  hidden until the PDA objectives tab ships.
- **UITK:** do not combine `border-radius` + `overflow: hidden` on the same element.
- **Occlusion:** shared `SS3D.Utils.LineOfSight` — no private raycast in `LocalSpeechListener`.
- **`CameraFollow` ignores `enabled = false`:** Coimbra `LateUpdateEvent` needs `isActiveAndEnabled` early-out.
- **Scroll zooms through UI panels:** zoom is the only action on the scroll wheel and fired under the console's scroll view. `CameraFollow.HandleZoom` returns while `InputInterface.IsPointerOverInterface()` is true (which also covers focused text fields).
- **Follow the body in LateUpdate:** Coimbra does not order `UpdateEvent` listeners, and `CameraFollow` registers before the player spawns, so in Update it read the previous frame's body position and the owner's body jittered on screen with uneven frame times (noticed while hosting). Keep `CameraFollow` on `LateUpdateEvent`, after all movement.
- Radio/Announcement **head-chip** CSS is draft/preview only; live path is `CommsFeedView`.

- **OOC sender identity:** never trust a client-supplied name. The server resolves the ckey from the connection. Chat labels set `enableRichText = false`.
- **OOC history replay** may arrive after live lines. `OocChatHistory.Add` inserts by id and dedupes, so don't append blindly.

## Tests

- `Testing/ui/validate.sh --steps compile,scenarios:Speech` (`SpeechScenarios`) exercises healthy delivery, critical refusal, treatment recovery and corpse refusal for speak/whisper/shout, radio and announcements in a host session. Remote clients and OOC are outside it.

## Depends on / Used by

- **Depends on:** [health](health.md) (speech capability), [player-control](player-control.md), [inputs](inputs.md), [ui-shell](ui-shell.md)
- **Used by:** [rounds-lobby](rounds-lobby.md) (announcements), [gamemodes](gamemodes-roles-traits.md) (operative briefing), [tile](tile.md) (map editor camera),
  [interactions-runtime](interactions-runtime.md)

## Related docs

- Known design deltas: [REVIEW_2026-10 — Known delta](../../design/REVIEW_2026-10.md#known-delta-revised-design-vs-code) — rows: comms (OOC/LOOC in the in-round feed), admin-tools (two-way Admin help)
- Design: [Documents/design/comms.md](../../design/comms.md)
- Effort: [2026-07_comms-non-diegetic-feed.md](../../archive/architecture/2026-07_comms-non-diegetic-feed.md)
- Plan: [comms_non_diegetic_feed.plan.md](../../archive/plans/comms_non_diegetic_feed.plan.md)
- [2026-07_agent-first-composition](../2026-07_agent-first-composition.md)
- [2026-07_input-arbitration](../../archive/architecture/2026-07_input-arbitration.md)
- [2026-07_camera-ownership.md](../2026-07_camera-ownership.md)

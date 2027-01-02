> Code paths: Assets/Scripts/SS3D/Systems/Comms/, Assets/Scripts/SS3D/Systems/Screens/, Assets/Content/Data/Comms/Channels/, Assets/Content/Systems/UI/Comms/
> Entry points: CommsSubSystem, CommsAudience, AnnounceCommand, LocalSpeechBubbleController, CommsFeedController, OocColumnController, PlayerCameraSubSystem, CameraSubSystem, CameraFollow
> Status: partial
> Verified: 2d2150c5a — 2027-01-01

# Chat / audio / screens

## Overview

In-game comms hub, local-speech UI, non-diegetic radio/announcement feed, and camera/screen
controllers. Audio has its own map — [audio](audio.md). Camera pose is still multi-writer — see
[camera ownership](../2026-07_camera-ownership.md).

**Chat command:** `/bug <note>` is intercepted in the server's OOC handler (`CommsSubSystem.Ooc.cs`) and in-round compose forwards it to OOC; it writes `bugs.jsonl` and answers with a notice instead of posting ([rounds-lobby](rounds-lobby.md)). `Comms/BugCommand` parses it and answers one with no note; the rest goes out through `BugReports/BugReportRequests`. Comms depends on BugReports and never the other way: a reference back fails `SystemsFolderCycleTests`. A bare `/bug` never reaches the server: `CommsSubSystem.SendOoc` opens the bug report dialog through `BugReportRequests` ([ui-shell](ui-shell.md)).

**A slash word of another system** (`/vote`): implement `IChatCommand` and register it with `SceneRegistry<IChatCommand>` on every peer (`ChatCommands.cs`). The server's OOC handler runs it before the mute and rate checks, so bound it yourself, and answers only the sender; compose and the typing dots ask `ChatCommands.IsCommand`, so the line is never spoken aloud. Comms knows no system that uses it.

**Comms hub:** `CommsSubSystem` owns local speech (proximity ObserversRpc) and non-positional radio /
announcements (`CommsMessage` broadcast to `CommsAudience.Of(channel)`: ghosts, and bodies wearing a
headset that carries the channel, so lobby clients get neither). Legacy `ChatSubSystem` / `Engine.Chat` purged;
channel SOs live under `Assets/Content/Data/Comms/Channels/` (`CommsChannel` / `CommsChannels`).

Local speech: weighted chips + T-compose (Enter speak / Shift+Enter whisper / Ctrl+Enter shout). Only what characters say or emote is a chip; what they do is the action feed's (`CommsFeedController`, [action-messages](action-messages.md)). Chip text helpers: `LocalSpeechChipText`.
**Tab** steps through Local → the radios the worn headset carries (`HeadsetRadio.CarriedOf`); **Shift+Tab** through the out-of-character channels
(OOC, LOOC, then AHELP for players or ADMIN for admins; see `LocalSpeechBubbleController` below). Leading slash
prefixes (`/eng`, `/sec`, `/announce`) also route commit (prefix wins over Tab); Announcement is
prefix-only (not in Tab). So do SS13's radio keys (`;`, `:e`, `:h`; `CommsChannel.ComposeKey`), while the selection is in character. Radio → `CmdSendRadio`; announce → `AnnounceCommand.Request`. Feed UI on
`UiShell` HUD: middle-left radio stack + top ALL-STATION banner.

**OOC / LOOC / Admin / dead chat / admin help (comms.md §7):** server-attributed, rate-limited broadcasts in the
`CommsSubSystem.Ooc.cs` partial. OOC goes to everyone, Admin only to Administrators, LOOC to
spawned players within 10 m of the sender's body (with the sender's character name), and dead chat
to ghosts, observers and admins (named by the character the ghost joined as). A living admin's is off: the `deadchat` console command turns it on for the body they're playing, and a new body starts with it off (`AdminDeadChat`, `OocChatRules.ReadsDeadChat`). Admin help (`OocChannel.Help`, admin-tools.md §3): a player's AHELP goes to every
online admin and back to them; an admin's answer (`/pm <ckey>` in compose, a click on the AHELP line, or the `pm`
console command) goes to that player as a PM (`OocChatMessage.Recipient`, pinned and bwoinking on their side) with
plain copies to the other admins. Never muted, never kept in history; no ticket claiming yet. The server keeps a bounded OOC/Admin history, replayed by id on
connect; LOOC and dead chat keep none. An admin can mute OOC from Server Settings; the server
refuses non-admin OOC while it's muted. In a round the lines show in the HUD's right-edge OOC
column (`OocColumnController`); the lobby/Escape Chat tab shows the same log. That log is client-side, `ClientChatLog`
(`CommsSubSystem.ClientLog`): the server's messages (`OocChatHistory`) merged with this client's own in-world lines
(`OocChatRules.IsInWorld`), the newest 200 of each channel, so a busy room can't push the talk out. In-world lines are what
the player saw done (`OocChannel.Action`) and heard (`Local`, `Radio`; comms.md §9). `HeardLines` words the heard ones:
`LocalSpeechBubbleController.HandleSpeechReceived` logs speech at the tier it was heard at, a garbled line marked
`(partially heard)`, and `CommsFeedController` logs every feed line under its header. `OocChatMessage.Heading` (the tag) and
`RadioColour` are `[ExcludeSerialization]`, so they never travel. The server refuses these channels
(`OocChatRules.IsValidChannel`), and the lines never flash up in the closed column: they showed live where they happened.
The column recalls them only while its panel is open or the key is held, not for *Always show OOC chat*
(`OocColumnModel.Collect`, `withInWorld`). Heard lines count as talk in its last 30; action lines are only the last 6
(`RecallActionLines`) beside it: the panel doesn't scroll, so more would push the talk off its far edge. In a panel dragged short they get at most half of
`OocColumnView.LinesRoom`, and none if the newest line of talk would be cut off. The row heights the model and the view
reckon with are constants that follow `OocColumn.uss`. With no talk to show they get all 30. A
pinned admin message takes its room first, and history that doesn't fit under it is left out (`FitUnderPinned`): it sits at
the end the panel cuts off.

## Start here

- `CommsSubSystem.cs` — local + radio/announce hub; `HandleRadioRequest`, `SendAnnouncement` (the station's own);
  `TryResolveComposePrefix`; transcript `Logs/Comms.txt` on server. `SendPrivateFeed` (server) puts one line
  in a single player's radio feed under a custom header, overheard by nobody (Nuke Ops `OperativeBriefing`).
- `HeadsetRadio` — which channels a body has: an item on either ear with the channel's `RequiredTraitInHeadset`, or a `BuiltInRadio` component listing the channel (robots; on `EngineeringBorg`, beside the `LocalSpeechEmitter` it needs to talk). Used by the server to gate talking and by the compose box to list channels. `CommsAudience` — who hears a channel, radio and announcements alike: the headset, and a body that could hear speech (`LocalSpeechListener.HearingCap`).
- `AnnounceCommand` — the admins' `/announce`: a client broadcast (`AnnouncementRequest`), not an RPC on the body, so ghosts and lobby admins can send it. The server resolves the ckey from the connection, needs Administrator, and tells anyone else no. `SendChatTab` is the send for the lobby/Escape Chat tab and the OOC column's field.
- `CommsSubSystem.StationCue.cs` — `SendStationCue(soundId)` (server): a sound with no banner for every player with a body, headset or not, played by `CommsFeedController` on the announcement source (the nuke's final alarm)
- `CommsSubSystem.Ooc.cs` — `SendOoc` / `RequestOocHistory` / `OocMessageReceived` (client), `PostOocSystem` / `ServerSetOocMuted` (server); `OocChat.cs` — messages, `OocChatRules` (`CanPost`: mute, admin and dead-chat access), `OocChatFormat` (tags, names, compose words), `OocRateLimiter`, `OocChatHistory` (EditMode-tested in `OocChatTests`).
- `OocColumnController` + `OocColumnView` + `OocColumnModel` — the out-of-character column on `UiLayer.Hud`, right edge, middle (main-hud.md §4), shown only while the local player is spawned and the Escape menu is closed (the menu's Chat tab has the same lines; fixed 2026-12-16, it used to stay up under the menu). Lines stack from a small always-present CHAT tab (40 × 56 px, no key on it) toward the middle of the screen: above it on the lower half, below it on the upper half, lined up with its outer side (the tab drags anywhere and docks to a side edge within 24 px, saved as `PlayerDisplaySettings.OocColumnTabPosition`; double-click puts it back). They fade after `OocColumnModel.ShowSeconds` and go. Hovering the tab or a showing line opens the panel (0.3 s grace on leave), a 472 px window on the container plate, 6 px off the tab (which keeps its own look; a tab joined to the frame still showed a seam) and flush with the screen's edge where the tab is docked (`OocColumnView.ApplyEdges` sets those lines, corners and the gap): the channel filter chips on its top line, then the last 30 lines (`OocColumnModel.RecallLines`; the oldest clip at the panel's far edge), then a field to write in. Its channel button opens a menu of the channels `ComposeTargets.OocTargets` gives this player (dead chat for a ghost, LOOC for the living, AHELP, or ADMIN for an admin; the compose box cycles the same list), and Tab steps it; the placeholder says where the line goes. Focused, the field holds an `InputTextEntryScope` and keeps the panel open; Enter sends through `ComposeTargets.RouteChatTab` (slash words and `/pm` as in the Chat tab) and lets go of the keyboard, Escape lets go and keeps the draft, and hiding the column (Escape menu, death) lets go too. The far edge drags to resize the panel (`PlayerDisplaySettings.OocColumnHeight`, a fraction of the screen; 0 takes all the room to the screen's edge; double-click goes back to that). The room is counted from where the tab is drawn: on a short screen (720p) `HudLayout` moves the tab up off the vitals, and the view hears it through `HudFrame.Moved` and shrinks the panel to stay on screen (it used to run off the top, 2026-12-16). Growing up, it also stops under the alert chips (`HudLayout.TopLimit`, refitted on `HudLayout.Changed`; owner, 2026-12-16: the open panel covered them), down to its 120 px floor, so at 720p with alerts showing it still overlaps them. Redrawn 2026-12-04 (owner: bigger text, the hotkey shown once, chips at the top) and 2026-12-16 (owner: 10 % narrower, flush with the edge, resizable, the channel and name on one line, the key on the chips' line, a field to write in; the *Always show* chip and the Tab hint went; the key went with F5, 2026-12-23). Holding *Show OOC Chat* (unbound) or the *Always show OOC chat* setting (Settings → Display → Interface) also recalls the last 30, up to the panel's height. An admin's message to you is pinned until dismissed, then shows in recall as ordinary history. PM and AHELP lines offer "Click to reply" (`LocalSpeechBubbleController.BeginReply`): a player answers on AHELP, an admin gets `/pm <ckey> ` filled in. History the server replays on connect comes marked `OocChatMessage.Replay` and goes to the log, never flashing up; no clocks are compared, so a client clock ahead of the server's can't hide live lines. The panel's chips (no outline; a wash of the channel's colour when it shows, none when filtered out) filter OOC, LOOC, dead and admin chat, speech, radio and the action lines out of the column (`PlayerDisplaySettings.OocColumnHidden`, an `OocColumnFilter` flag per `OocChannel`); server notices and persistent lines always show, and the lobby Chat tab is unfiltered. A `Persistent` line stays on top with a dismiss button and the bwoink (`PersonalAudioSubSystem.PlayAdminMessageCue`, SS14 `adminhelp.ogg`), sent by the admin `pm <target> <message>` console command (`CommsSubSystem.SendAdminMessageTo`, logged as `[PM]`); admins may write first, and players answer on AHELP. The lobby/Escape Chat tab routes slash words and an admin's `/pm` the same way (`ComposeTargets.RouteChatTab`), so a `/pm` typed there never goes out as OOC. Style: `Assets/Content/Systems/UI/Comms/OocColumn/OocColumn.uss`, ported from the UI bible's `#gameplay/ooc-column` card over `ui-tokens.uss` (change the card first); channel colours as the lobby Chat tab's, dead chat `--ui-cat-access`, speech `--ui-cat-medical`, a radio line its channel's `CommsChannel.Color` (`CommsFeedView.TintLine` and `TintText`, which the feed and the Chat tab share); sizes (a step down on 2026-12-16, owner: more lines in the open history): words 13 px, names 12, tags 11, chips 12, a line up to 450 px with its channel tag and name on one line over the words, the name in its channel's colour lightened (45 % toward white; `--name-tone`).
- `LocalSpeechEmitter` — `CmdSpeak` / `CmdSendRadio` on the speaking Entity; `CanSpeak` reads health. Both server handlers refuse critical, unconscious, arrested or dead speakers; OOC remains separate.
- `CommsComposePrefix` — pure `/token` and radio key parse/strip (EditMode-tested). `ComposeTargets.Route` decides what a key opens, `:h` included (`OwnDepartment`).
- `LocalSpeechBubbleController` + `LocalSpeechBubbleView` — head chips + compose on
  `UiShell` `UiLayer.Overlay` (not the hub/MI UIDocument). Tab steps through local and the worn
  headset's radios, Shift+Tab through OOC, LOOC and AHELP (ADMIN for admins); a ghost has only DEAD, OOC and
  AHELP/ADMIN, so both keys step through those (`ComposeTargets.Cycle`). A radio's name and edge take `CommsChannel.Color`, as in the feed.
  `/ooc`, `/looc`, `/dead` (`/dsay`) and `/admin` (`/asay`) send one message out of character; a radio
  slash word wins over an OOC Tab selection. Out of character the draft is framed in the channel's
  colour (`comms-draft--ooc-*`). There is no key that opens compose on OOC (F5 did until 2026-12-23): `Shift+Tab` in the box goes there.
  The two lists and the word-over-selection route live in `ComposeTargets` (EditMode-tested), which the
  draft frame and the send both ask, so the box always shows where the line goes.
- Chip look (`LocalSpeechBubble.uss`, ported 2026-12-04 from the UI bible's speech card; `LocalSpeechBubbleChip`, `LocalSpeechBubbleComposeHint` (the Tab hints under the compose box; Settings → Display → Interface turns them off, `PlayerDisplaySettings.ShowChatHints`), `LocalSpeechSpeakerLooks`, `LocalSpeechChipText`): two codes. WHO is the speaker's department (the job on the ID they present, read twice a second; no ID is grey): it colours the name and a 2 px edge under the chip (`comms-subtitle--dept-*`). HOW is an icon and an outline: shout warn all round, whisper access blue, muffled faint, radio info on the left, an announcement warn on top. Padding 3 / 9 / 4 px; the OOC compose box is one row (icon, tag, text). The line's face is chosen once under "THE BUBBLE FACE" at the top of the USS: Chakra Petch (OFL, the owner's pick; TTFs in `Assets/Art/Font/Fonts/`, static assets `ChakraPetchRegularSDF` and `ChakraPetchSemiBoldSDF` in `Content/Systems/UI/Font/Fonts/`, both baked and in `UiFontFallbacks`), with the sizes at 0.85 of the old ones. A shout uses the SemiBold asset through its USS rules, so the C# asks for no synthetic bold.
- Voice typing (comms.md §5; `Systems/Comms/Voice/`): `VoiceTypingSubSystem` (client only, hold *Voice Typing*, V) → `VoiceMicrophone` → `VoiceTranscriber` (sherpa-onnx, `Scripts/External/SherpaOnnx`, off the main thread) → `VoiceTextFixes` → `LocalSpeechBubbleController.ComposeWith`. `VoiceTypingChip` is the chip over your head. `VoiceModelDownload` fetches the model into `persistentDataPath/VoiceModel` from the `speech-model-1` release. Settings: `SettingsVoiceGroup.cs`. Licences ship in `StreamingAssets/Licenses/VoiceTyping`.
- Speech from a machine (`DeviceSpeechChannel.cs`, `DeviceSpeech.cs`): the server's `DeviceSpeechChannel.Send` sends each player within 15 m the point nearest them. The client shows a chip there, or at the screen's edge when the machine is out of the picture (`LocalSpeechAnchor.TryGetNearestHostPoint`), and plays the station voice from it, one line at a time; an urgent line cuts in, a late one stays text. The chip waits for the voice to begin, 4 s at most on a slow computer (`IsTextDue`); without a voice it shows at once. The server hears local speech through `LocalLineSent`. Used by the [station AI](station-ai.md).
- Station AI voice (comms.md §8, prototype; `Systems/Comms/StationVoice/`): `CommsFeedController` asks `StationVoiceSubSystem.Prepare` for a line as its announcement is queued, so it is spoken during the 3.3 s chime, and plays it with the banner in place of a recorded announcer (`CommsMessage.IsSoundSpeech`, which the sender sets with `SendAnnouncement(…, isSoundSpeech: true)`; an alarm plays beside the voice). The next announcement waits until it is done; unspoken, one already waiting lets the banner stand for its 10 s (`SecondsUntilNext`). `StationVoiceSynthesizer` runs Supertonic 3 on sherpa-onnx off the main thread, voice 9, 6 refinement steps (4 and 5 left glitches), then `StationVoiceShaper` lengthens the pauses, flattens the pitch and plays the line through a wall panel's speaker, twice as loud as the plain voice (EditMode-tested; its heavy loops are Burst direct calls in `StationVoicePitch` and `StationVoiceIntercom`, since a job can't be started off the main thread; the numbers to tune are its public constants and the synthesizer's `Speed`). The model downloads by itself, once the player has agreed to play with an AI, unless they turned the voice off (`FetchOnce`, one try per launch; `VoiceModelDownload`, the `station-voice-1` release, 126 MB) into `persistentDataPath/StationVoiceModel`; it holds [sherpa-onnx-supertonic-3-tts-int8-2026-05-11](https://github.com/k2-fsa/sherpa-onnx/releases/tag/tts-models) and a notice. What the AI says in a room is made sentence by sentence (`PrepareInParts`, `StationVoiceLine`), so it begins after 0.4 to 0.7 s instead of up to 2.5 s; an announcement is made whole during its chime. Settings: `PlayerVoiceSettings.StationVoice` and `StationVoiceStyle` (`Systems/Settings/`, which may not depend on Comms) (natural, metallic, robotic, half robotic), read at each line. The styles are the same voice and model with another last step (`StationVoiceRobot`): all on one fixed note, so sentences made apart match; "Hear it" in the settings is `StationVoiceSubSystem.PlaySample`.
- Typing dots (comms.md §5; look from the UI bible's speech card, its typing states): `TypingReporter` (owner) reads the compose box or voice typing each frame and, when the answer changes, sends a `TypingState` through `LocalSpeechEmitter.CmdReportTyping`; the server keeps it in a `SyncVar` on the speaker. `LocalSpeechEmitter.Typing` is what to draw: none for half a second after a line lands and while `CanSpeak` is false. `TypingBubbles` (viewer) picks who gets a `TypingChip`: within `LocalSpeechConfig.Speak.Reach`, and drawn by the field of view (`VisionSubSystem.IsShown`), in the places the crowd cap leaves. It lifts the speaker's last line one slot (`LiftOf`), and a line that lands on the dots pops in (`ActiveSpeech.FromDots`).
- Emotes (comms.md §5a; `Systems/Comms/Emotes/`): `EmoteTable` lists them. `*word` in compose (`EmoteParser`) or the wheel on Z (`EmoteMenu`, over `RadialInteractionSubSystem`) → `LocalSpeechEmitter.CmdEmote(id)` → `EmoteServer.Handle` (`EmoteRules`, the emitter's `EmoteCooldowns`, `EmoteArms` for the arm, the clip, the transcript) → `RpcReceiveEmote(id, how)`, or a private notice. Only the number and the server's flags travel. Each client words the line (`EmoteText`) and decides what its viewer gets (`EmoteBubbles`, `EmotePerception`), and the body's gesture is `HumanoidEmoteGesture` ([entities](entities.md)).
- `CommsFeedController` + `CommsFeedView` — attaches to `UiLayer.Hud`; radio middle-left (header +
  radio-tower icon + sender top row), announce top. Ported from the UI bible 2026-12-16 (`CommsFeed.uss`): one 300 px
  column of near-black cards (`--ui-float`) with the channel's colour on the edge, header and icon, the sender's full
  name under the channel in a lighter tone of it, Disket headers and Kode lines. The banner stands apart: a warm dark
  plate framed in `--ui-warn`, its title near-black on an amber band between three chevrons a side, the line between two
  amber megaphone badges, and signed. Its lights run on one scheduled `TickBanner` from when it shows: the frame and band
  flash three times as it lands (`--flash`), one chevron a side is lit stepping inward, and the badges glow on
  `ui-pulse--on`; it stops when the banner hides. The line is 19 px, 17 past 70 characters and 15 past 140 (`--long`,
  `--longer`), and the banner is 640 to 1000 px wide, kept 488 px clear of each side for the OOC column. Signing: `AnnouncementSignature.Sign` (server) adds the job and
  department of the ID the player presents (`PresentedIdentity`) to `CommsMessage.SenderJob` / `SenderDepartment`, and
  the job takes its department's colour; a station message (`AnnouncementSignature.StationSender`) is unsigned, and an admin with no living body signs as `CentralCommandSender`. A card
  slides in from the left and the banner drops from the top (`UiMotion`); both fade out in `Tick`. Announcements always play `StationAnnounce`
  first; when it ends, the banner reveals and optional `CommsMessage.SoundId` follow-up (e.g.
  `StationWelcome`) starts in parallel. The action feed (`ActionFeedView`) sits in the same view, 20 px from the top, and
  `Tick` moves it down by the banner's height while the banner is up.
- Channel settings: `Assets/Settings/CommsChannelsSettings.asset`.
- Screens: `PlayerCameraSubSystem`, `CameraSubSystem`, `CameraFollow`.
- Camera follow (owner's request, 2026-12-10): `CameraFollow` centres the view on a point that follows the body's hips over the floor on a spring (`ElasticFollow`, on the procedural body's `SecondOrderVector`): a little ahead of a moving body (about 0.15 m at a run, computed), carrying on slightly when it stops, then back on it. `_followSpring`'s Response sets that: above 2 leads, 2 holds the body in the middle, below 2 trails it. The owner tried a trailing spring first and found it too far behind (2026-12-10). `_maxStretch` (a share of the camera's distance) levels the stretch off, so a fast body or a close view never loses it; a jump over `ElasticFollow.TeleportMeters` in one frame takes the view along at once. While the view turns, the point comes in to the body (`ElasticFollow.Turn`), so the camera turns about the body with it in the middle, and stretches again after. The height is fixed (`_focusHeight`, 0.91 m: the middle of a standing body, so without the look-ahead below the body sits in the middle of the screen, as /tg/'s view centres on your mob). The wheel's zoom eases on its own critically damped spring (`_zoomSpring`). A new target (a ghost) is glided to, with the camera controls live. All of it is tuned on `PlayerCamera.prefab`, which holds the values: changing the defaults in code does not reach the game.
- Camera framing (owner's request, 2026-12-17, tuned live): the view angle is `_verticalAngle` (70.3°) fully zoomed out, less up to `_zoomInAngleDrop` (18°) as the zoom closes in, about 64° at the default zoom and 52° at the closest, never under `MinVerticalAngle`. The player cannot tilt it. `-` and `=` loosen and tighten the follow instead (`_followSpring.Frequency`, 0.4 to 8 Hz, starting at 1.78, not saved; the input action is still named `Vertical Rotation`). The camera starts at zoom 11 with a 73° field of view, which `PlayerCameraSubSystem` reads off the camera in `PlayerCamera.prefab` and returns to after the spawn's punch.
- The right stick of a gamepad turns the camera like the rotate keys (`InputSubSystem.CameraStick`, owner's request, 2026-12-23), as fast as they do at full tilt.
- Alternative camera controls (owner's request, 2026-12-04): `Systems/Screens/AlternativeCameraControls.cs` holds the player's on/off flag (Display tab "Camera"; on by default since 2026-12-05; pushed by `PlayerSettingsSubSystem`, so Screens never depends on Settings) and the look-ahead maths. Standard controls: Ctrl+Q / Ctrl+E snap a quarter turn, a fast middle-mouse flick snaps too, middle-mouse drag turns smoothly. On: the same keys, but the flick no longer snaps (a middle-mouse hold is purely smooth), 1 and 3 snap a quarter turn each way (`InputSubSystem.AlternativeSnapLeft/Right`, rebindable under Camera, ignored by `CameraFollow` while the setting is off; 1 turns the way Ctrl+E does and 3 the way Ctrl+Q does, on purpose: the owner found them inverted the other way round), and zooming in looks past the head (owner's call, 2026-12-05): `ZoomLookAhead` shifts the point `CameraFollow.MoveAroundTarget` passes to `LookAt` up to `ZoomLookAheadMeters` (0.6 m) along the camera's direction over the floor, linear in zoom distance, eased (`_zoomLookAhead`) and scaled by `CameraFollow._zoomLookAheadShare` (1; 0 keeps the body in the middle). The head sinks into the lower half of the frame at close zoom. It never points the look direction under `MinVerticalAngle` (30°), where the fog of war reads as a wall of black.

## Extension points

- Not built yet from comms.md: a shout's priority in the crowd cap (§8; `CrowdCapRanker` ranks shouts with speech, by distance), its screen-edge direction ping past its reach (§8), and of the history (§9) the
  location tag on spoken lines. Emotes and announcements aren't kept in the log either.
- A new emote: a number in `EmoteId` (fixed, it goes over the network) and a row in `EmoteTable`; the word, the wheel and `*help` follow. A new gesture is a curve in `EmoteGestureCurves`. A clap, a laugh and a sigh have no recording yet: add the clip ids to their rows. Server code goes in `EmoteServer`: `CommsSubSystem` is at the class-size cap.
- A player setting that hides your own typing dots from the others (/tg/ has one, on by default): make `TypingReporter` report none.
- Admin help past the first pass (admin-tools.md §3): ticket claiming, kept threads, an Admin help channel for admins in the Chat tab. Ban moderation; persistent history.
- Hearing what is said on the server: listen for `CommsLineSent` (every radio line and announcement, with the sender's ckey; not OOC or local speech), as the [station AI](station-ai.md) does.
- A station device speaking on a department radio channel: server `CommsSubSystem.SendDeviceRadio(channelId, sender, text)` (the cargo console announces pending orders on `Supply`, [cargo](cargo.md)). Only headsets carrying that channel, and ghosts, hear it.
- A new headset: give the item the trait its channel names (`CommsChannel.RequiredTraitInHeadset`); several traits carry several channels, and General brings announcements too. `HeadsetChannelDataTests` pins the shipped set. Its model is a left and right mesh ([inventory](inventory.md), Starter clothing).
- Announcing from a communications console: check the console's access, then `BroadcastCommsMessage` as `AnnounceCommand.ServerHandle` does; don't loosen `/announce`.
- More compose prefixes: set `CommsChannel.ComposePrefix` (or Radio Abbreviation fallback) +
  `AvailableInCompose` / announcement writability flags, and `ComposeKey` for a radio key (`:` and /tg/'s letter).
- A new radio channel's colour is its asset's `Color`; the feed, the column and the Chat tab all take it from there.
- Another kind of line in the player's own log: build an `OocChatMessage` in `HeardLines` and pass it to `CommsSubSystem.ClientLog.AddOwn`.

## Pitfalls

- **Station voice speeds up:** Supertonic speaks a sentence on its own 10 to 20 % faster than inside a line. So `StationVoiceSynthesizer` speaks a sentence on its own at 0.84 and a whole line at 0.9, which measures as the same pace. Change them together.
- **Garbled lines read in full:** `TextGarbler` ran its generator on a signed state, which stays negative once it turns negative, and a negative roll kept every letter. Two muffled lines in five came through whole. The state is unsigned now (`LockerHideRulesTests`). Hit 2026-12-29.
- **Critical characters talking:** validate `LocalSpeechEmitter.CanSpeak` inside both server handlers, not only in the compose UI. Critical can still have `IsConscious == true`, so speech must require Healthy state as well as consciousness and no cardiac arrest.

- **Local speech on UiShell Overlay:** do not attach bubbles/compose to the hub UIDocument —
  `MachineInterfaceHost` disables it while closed, and a child `UIDocument` under the hub cannot
  set its own `PanelSettings` (Unity asserts parent panel mismatch). Use `UiLayer.Overlay`.
- **Channel pick:** Tab cycle, slash prefixes and SS13's radio keys, as comms.md §5 asks. Keys are read only while the
  selection is in character, or `;)` in OOC would go out on General. `CommsChannel.ComposePrefix` optional; Radio defaults to lowercased Abbreviation. Unknown `/token` or `:x`
  stays literal local text. Empty body after a known prefix closes compose.
- **Announcements:** all `Announcement`-kind traffic uses the top banner (comms.md §8).
  Client always plays `StationAnnounce` first; missing clip falls through to immediate reveal.
  Optional `CommsMessage.SoundId` is a follow-up started with the banner (round-start:
  `StationWelcome` + welcome copy). `/announce` is admins only, checked in
  `AnnounceCommand.ServerHandle`; not listed in Tab. Third-party clip credit:
  [Sound ATTRIBUTIONS](../../../Assets/Art/Sound/ATTRIBUTIONS.md).
- **A channel with no `RequiredTraitInHeadset` is heard only by ghosts**, announcements included: no headset
  can carry it, only a `BuiltInRadio` (Binary is meant that way). The announcement channel names
  General, which every headset but the Syndicate's has. Tab also needs
  `AvailableInCompose`. `ComposeOrder` places a channel in the Tab list: Syndicate -20, Binary -10,
  General 0, Command 10, CentCom 20, departments 50 (then by name).
- **`Public` is General.** The asset keeps its name because it is the channel id (`SendDeviceRadio("Public", …)`, the
  supermatter); players see GEN and the slash word is `/gen`.
- **The Tab list isn't refreshed while compose is open**, and an unusable radio word still routes to the radio.
  Falling back to local speech would say a private line out loud; the server refuses it with a notice instead
  (`HeadsetRadio.RefusalNotice`).
- **An announcement at round start misses players.** Round-start spawns are spread over frames
  (`RoundStartSpawnQueue`), and a player with no body yet wears no headset. Send it once they have all
  spawned, on `InitialPlayersSpawned`, as `CommsSubSystem.Welcome` does, not when the round turns Ongoing. Two-player check: `mppm:round-welcome`.
- **A ghost still has its character's mind:** check `GhostObserverCondition.ConnectionIsGhost` before signing
  anything with `Mind.DisplayName`.
- **Radio feed (design deviation):** middle-left, where main-hud.md §4 and comms.md §6 put the feed bottom-left. Stack (`justify-content: center`); top row is radio-tower icon +
  channel header left + sender (ckey) right. Icon is `delapouite/radio-tower.svg` (VectorImage),
  tinted to the channel accent.
- **Do not resurrect UGUI always-on chat.**
- **Speech bubbles invisible / NaN size:** `EnsureOverlay` must require `root.panel != null` and tear
  down on disable (UIDocument rebuild orphans).
- **Compose:** `TextEntry` + `InputTextEntryScope` + TrickleDown Enter/Tab; draft focus lock; measure
  draft width via Label proxy; no USS `translate: -50%` on the draft.
- **Announce banner centring:** its flex strip centres it, fitted to the screen's width only. Setting `left` from the
  banner's own measured width never settles at some window sizes ("Layout update is struggling", every pass).
- **Tab channel cycle:** while composing, Tab is edge-detected from `Keyboard.current` in
  `LateUpdate` — UITK TextField focus swallows Tab (focus navigation) so InputActions/KeyDown are
  unreliable. Also ignore `NavigationMoveEvent` on the draft. Draft chrome shows `LOCAL` /
  `Engineering` (`CommsChannel.ResolveRadioHeader`: `DisplayTitle`, else the asset name) / `ALL-STATION` (prefix). Empty channel settings recover via loaded assets / Editor
  AssetDatabase.
- **Objectives hold-to-show removed:** legacy `Other/Fade` (Tab) binding erased; uGUI panel stays
  hidden until the PDA objectives tab ships.
- **UITK:** do not combine `border-radius` + `overflow: hidden` on the same element.
- **Occlusion:** shared `SS3D.Utils.LineOfSight` — no private raycast in `LocalSpeechListener`. Only `SpeechBlockers` block (the `VisionOccluder` layer, plus colliders under a `DualGridWallConnector` or `DoorAdjacencyConnector`: windows and glass doors); furniture on the Default layer used to, and a plasma tank hid a room's speech while the typing dots, which follow sight, still showed (2026-12-21). The door of a [locker](furniture.md) someone is shut in doubles the distance `TryMeasure` gives (`StowRegistry.IsDoorBetween`), so speech and lines on screen follow it; `VisionSubSystem.IsShown` is false for a hidden body, which drops the dots.
- **Ranges per mode:** `LocalSpeechConfig.Speak` / `Shout` / `Whisper` (`SpeechRange`: Clear, Reach, Grace); `LocalSpeechListener.Classify` is the pure rule, EditMode-tested in `LocalSpeechHearingTests`. The controller casts one ray per speaker (`TryMeasure` to `MaxReach`) and judges each line by its own mode. A whisper past its clear range shows only `LocalSpeechChipText.WhisperCue`. The server still sends every line, whispers included, to all of the speaker's observers; the range is applied on the client.
- **Scroll zooms through UI panels:** zoom is the only action on the scroll wheel and fired under the console's scroll view. `CameraFollow.HandleZoom` returns while `InputInterface.IsPointerOverInterface()` is true (which also covers focused text fields).
- **Follow the body in LateUpdate, after it is posed:** in Update `CameraFollow` read the previous frame's body position and the owner's body jittered on screen with uneven frame times (noticed while hosting). It runs in Unity's `LateUpdate` at order 50, after the procedural body and the layers over it (10 to 40): earlier, the hips are still in the Animator's pose, not the drawn one. Unity also stops it while it is disabled, which Coimbra's `LateUpdateEvent` does not (the map editor's orbit was overwritten every frame).
- **Head chips go in panel units, not camera pixels:** `LocalSpeechAnchor.TryGetHostPoint` turns the head's `WorldToScreenPoint` into the overlay host's space through `InputInterface.ScreenToPanel` and gives `left` / `bottom` from there; the speech lines, typing dots, voice chip and draft all take that point. They used to take raw pixels, which is right only when the shell panel's scale is exactly 1: it is the screen height's factor times the player's UI scale (and, until 2026-12-30, the desktop's dpi / 96), so on a high-dpi screen (often the players who drop render scale to 50 %) or with the UI scale moved, the chips sat far from the heads or off the screen. Render scale itself moves nothing: URP leaves the camera's matrices and pixel rect alone.
- **Head chips are placed through `ScreenProjector`:** `LocalSpeechBubbleController.RenderFrame` is handed it each frame at the start of PostLateUpdate, after the root draw (PreLateUpdate), `CameraFollow` and the body (LateUpdate), and before UI Toolkit repaints. In Update a head still sat at the tick's stepped pose against last frame's camera, so chips shook while walking; [SS3D0018](analyzer-gate.md#ss3d0018) now rejects that for all UI. The compose box therefore shows late in the frame that opens it, and `FocusDraft` waits for that.
- **The follow height is fixed to the deck:** a collision can lift the body's root, and following it bobbed the view. `CameraFollow.FollowedPoint` takes only where the hips are over the floor; don't read the target's own height there. It also takes off what a blow does to the hips, the lunge and the kick back (`ProceduralHumanoidAnimator.StrikeHipShift`), so hitting something doesn't move the view (owner, 2026-12-25).
- **Turn the spring with the view:** orbiting a point off the body swings a running one across the screen, and movement is camera-relative, so a turn also pulls the point sideways. `CameraFollow` passes each frame's yaw to `ElasticFollow.Turn` before `Step`, which turns the stretch by the same angle. Anything new that turns the view must do the same.
- **The hips sway with every step:** the walk moves them about 3 cm side to side near the follow spring's own frequency (1.3 Hz), which would swing the view. `_hipSlack` (6 cm) leaves that out; past it (a ragdoll, a lunge) the hips are followed all the way. Raise it if a new gait sways more.
- **`_verticalAngle` is not the angle on screen:** `CameraFollow.MoveAroundTarget` takes the zoom's drop off it each frame, so dev tools that set it (`StationLookDev`, `VisionShots`) get that angle only at the farthest zoom. Anything that needs the shown angle must work it out the same way.
- **The map editor changes the player camera's field of view:** opening it applies its own Field of View slider (72 unless moved) to that camera, and nothing puts it back until the next spawn's punch.
- Radio/Announcement **head-chip** CSS is draft/preview only; live path is `CommsFeedView`.

- **OOC sender identity:** never trust a client-supplied name. The server resolves the ckey from the connection. Chat labels set `enableRichText = false`.
- **OOC history replay** may arrive after live lines. `OocChatHistory.Add` inserts by id and dedupes, so don't append blindly.
- **Dead chat and LOOC keep no history** (`OocChatRules.KeepsHistory`): a replay goes to everyone who asks, and the living must never get dead chat.
- **The OOC column is click-through** except over showing lines (hover recall, the dismiss button); with no lines, nothing on the right edge eats world clicks.
- **The OOC panel is chips, lines, hint in that order wherever the tab sits.** Only the lines' own order turns in the upper half of the screen (`flex-direction` on `.ooc-column__lines`), so the newest line stays next to the tab; a pinned admin message then sits at the far end of the list. UITK has no `:last-child`: the lines container's -5 px margin cancels the first line's top margin.
- **The speaker's name and department come from the presented ID, not the Mind** (`LocalSpeechChipText.ResolveSpeakerName`, which the bubble, the log and emotes share; `LocalSpeechSpeakerLooks` keeps both for half a second), so an ID-less speaker goes by their look and has the grey edge. On the radio they are `HeadsetRadio.SenderName`: the ID's name, else "Unknown", since listeners can't see a look. `Mind.DisplayName` is who they really are: shown to other players it undoes a disguise. The server's chat record does keep it, as "Character/ckey" (`CommsServerLog.SpeakerLabel`), so pass that to `BroadcastCommsMessage`, never `CommsMessage.Sender` alone.
- **Chip labels have rich text off**, as the other chat labels do: colour a part of a line with a second label, never a `<color>` tag.
- **The station voice's licence (OpenRAIL-M) has rules for its users:** while the voice is on, small print above its settings says so, and its "All its rules" opens them (`StreamingAssets/Licenses/StationVoice`), and the zip carries them. Keep all of them, and keep saying that the voice is computer-generated.
- **More threads don't make the station voice faster:** 2, 4 and 6 measured the same.
- **Never replace a speech model release's file:** shipped games pin its SHA-256 (`VoiceModelDownload`). A new model gets a new release tag and a new URL and hash.
- **Starting or stopping the microphone holds up a frame** (about 25 ms, also when a clip fills up by itself), so `VoiceTypingSubSystem` leaves it on for `KeepOnSeconds` after a line.
- **Text set in the draft field the frame it opens scrolls out of view:** the field is still one narrow line. `LocalSpeechBubbleView.FillDraft` waits for its layout.
- **A draft that starts with a slash word shows no dots until the word ends** (`TypingReporter`): "/oo" still routes to local speech, so every /ooc line would flash dots. A lone `:` shows none either. An emote shows none either, by the route (`ComposeRoute.IsEmote`, which the box and the send ask too), not by the draft's first letter: `/eng *wave` is one, a starred announcement isn't.
- **The "stopped typing" change arrives after the line it belongs to** (the `SyncVar` goes out at most every 0.1 s), hence the quiet half second in `LocalSpeechEmitter.Typing`. Don't drop fast reports on the server instead: a lost "none" leaves the dots up for good.
- **A text field's rounded well goes on the field, never its input:** the input clips its text (the theme's `overflow: hidden`), and a rounded element that clips draws as a white block over the text ([inventory](inventory.md) pitfalls). The OOC field was a white bar with no text until its corners moved to `.ooc-compose__field` (2026-12-16).

- **Free text must not arrive as an emote:** `CommsSubSystem.HandleSpeakRequest` turns `SpeechMode.Emote` into Speak, or a changed client could put any words over its head with no speaker's name. An emote goes by `CmdEmote`.
- **`RadialMenuFlow` keeps listening after a menu closes without a pick**, so a second flow gets the first one's picks. `EmoteMenu` has one listener of its own and acts only on an `EmoteInteraction`. It opens nothing while something waits for the next click (`EscapeOrder.State.Aiming`: throw mode, an armed tool, a drop's aim), which would be the pick.
- **`EmoteText` keys (`emote.*`) are not in the Examine table yet**, so each logs one missing-key warning in the editor and shows its English.

## Tests

- `EmoteTests` (EditMode): the table, the parser, the rules, the waits, the arms and who gets what. `StarredLine_IsAnEmote_NeverSaid` in `SpeechScenarios`: a typed wave, a critical body's refusal, and free text sent as an emote. A second client has not been checked.
- `Testing/ui/validate.sh --steps compile,scenarios:Speech` (`SpeechScenarios`) exercises healthy delivery, critical refusal, treatment recovery and corpse refusal for speak/whisper/shout and radio; radio by worn headset and for ghosts; and `/announce` by role, headset and ghost, in a host session. Remote clients and OOC are outside it.
- `HeardLinesTests` (what is kept of speech and radio, and how it reads), `CommsComposePrefixTests` (the radio keys) and `OocChatTests` (the log, the column's recall) are EditMode. `SpeechScenarios` also checks that what was said and sent by radio is in the log.
- `HeadsetRadioTests` (the headset rule, who hears, and that the unconscious don't) and `HeadsetChannelDataTests` (the shipped headsets, channels and job loadouts) are EditMode.

## Depends on / Used by

- **Depends on:** [health](health.md) (speech capability), [player-control](player-control.md), [inputs](inputs.md), [ui-shell](ui-shell.md), [fov](fov.md) (`VisionSubSystem.IsShown`: no typing dots or silent emotes from someone out of sight), [interactions-runtime](interactions-runtime.md) (the wheel), [entities](entities.md) (the gestures), [dragging](dragging.md) (`BodyGrab`: a hold, a choke)
- **Used by:** [rounds-lobby](rounds-lobby.md) (announcements), [gamemodes](gamemodes-roles-traits.md) (operative briefing), [tile](tile.md) (map editor camera),
  [interactions-runtime](interactions-runtime.md)

## Related docs

- Design: [Documents/design/comms.md](../../design/comms.md)
- Plan: [emotes.plan.md](../../plans/emotes.plan.md) — in-progress
- Effort: [2026-07_comms-non-diegetic-feed.md](../../archive/architecture/2026-07_comms-non-diegetic-feed.md)
- Plan: [comms_non_diegetic_feed.plan.md](../../archive/plans/comms_non_diegetic_feed.plan.md)
- [2026-07_agent-first-composition](../2026-07_agent-first-composition.md)
- [2026-07_input-arbitration](../../archive/architecture/2026-07_input-arbitration.md)
- [2026-07_camera-ownership.md](../2026-07_camera-ownership.md)

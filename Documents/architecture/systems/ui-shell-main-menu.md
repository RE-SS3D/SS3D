> Parent map: [ui-shell.md](ui-shell.md)
> Status: partial
> Verified: db359c989 — 2026-11-06

# Main menu

## Overview

Client main menu, first built from the owner's **SS3D Main menu design(1).zip** reference and restyled on 2026-11-21 in the UI bible's look ([main-menu-restyle](../../plans/main-menu-restyle.plan.md); the bible's **main menu** tab is the spec). `MainMenuSubSystem`
(DDOL, created by `SystemsBootstrap` by type name, never on dedicated servers or batch/Null-GFX
clients) attaches `MainMenuView` to the shell's Modal layer whenever the **Launcher** scene loads:
a build started without command-line args, `-forceLauncher`, or the editor **Launcher** toolbar
toggle. Launches with args, and editor Play with the toggle off, still go through Intro and `ServerConnectionView`, which keeps that scene's own failure screen (see Pitfalls). The lobby's **Quit to
menu** returns here from any session (`NetworkSessionSubSystem.LeaveToMainMenu`).

What is live: name (defaults to the OS user name), join a recent server, one of the project's own under Public
(`MainMenuServers.Official`; first on the list on a first launch; once joined, also under Recent, and both rows join with
the remembered entry's admin token) or a pasted
`host[:port]` / `[ipv6]:port`, play locally on the port the Port button shows under its name (default 1151; the button opens the port field), per-server label
and admin token, Remove, a status query per listed server (version, players/cap, ping), the
Connecting / Starting local session / Update dialogs with real progress steps, one dialog for joining,
refusals and lost connections (Retry, Back to servers, a token field on an admin-token refusal), refusal rows and
direct-connect errors, the GitHub update banner and **Update and restart**, Quit, the music bar
(on/off, track title, Next, volume) and links to the SS3D Discord and the SS3D-Art repo.

**Music:** every clip in `Assets/Art/Sound/World/Music` except `Intro` / `IntroSneeze`, streamed,
random first track then in order. It plays on the menu, server list, settings and Connecting, and
fades out for Starting local session / Update. The source belongs to the process-wide `MenuMusicSubSystem`
(Systems/Audio), not the menu: after a join it plays on into the lobby, which fades it when the player
spawns or observes ([lobby effort](../../archive/architecture/2026-11_lobby-character-window.md) Decision 15). Returning to Launcher restarts
the current track from the beginning; toggling music off/on within one visit still resumes it. On/off is saved in
`main-menu.json`; the slider is the player's **Music** volume (same as the in-game Sound tab), and
the source plays through the mixer's Music group. `Space Theme` was converted from the 65 MB WAV to OGG. Not live: a public list fetched from
outside the game; Public holds only the servers compiled into the build.

**Look:** `MainMenu.uss` is the bible's main-menu CSS in USS, on `ui-tokens.uss` (imported by the sheet): floating `--ui-editor-panel` plates 16 px from the screen's edges, Disket Mono Bold labels and Kode Mono text (the baked `DisketMonoBoldSDF` / `KodeMonoSDF`), colour for what an operation is, a server's state, refusals and the update news. Join a server is info and Play locally ok (a left edge and an icon on their rows), as their dialogs: the dialog's `--op` (hosting ok, joining info, updating warn, lost or failed danger, as `main-menu__overlay--*`) colours its top edge, title icon, progress bar and working step. A server's state is a coloured icon (`main-menu__state-icon--*`). **Motion:** the dialog eases in (`main-menu__overlay--in`, added a frame after it shows), the progress bar fills with eased width and a glint runs along it while a step works, and a finished step's check grows in from the spinner's size. Steps are updated in place between Presents (rebuilt only when their labels, failure or reason change) so the transitions run. `MainMenuView.Animate`, scheduled every 16 ms, spins whatever carries `main-menu__spin` (the working step, a server being checked) and moves the glint; USS has no keyframes. Elsewhere (2026-11-21 polish) the sidebar's rows stagger in when the menu first shows and again when a dialog closes, the side panel and Settings slide in from the right when opened, server rows stagger in when the list opens, and section headings carry an icon and a rule. A server card's left edge takes its state's colour on hover and while open (danger once refused). The one ambient loop: a still wallpaper drifts very slowly on the home screen and settles behind dialogs. `MainMenuView` primes an element while it is hidden, lets `UiMotion.Enter` bring it in, then settles it (drops the entrance classes) so its own hover transitions come back. Settings' tabs carry an icon and a colour each (Display, Audio, Controls), which the open tab lends to the header, the group ticks and the slider lines. The sidebar is a tab column: the white plate marks where you are, on Join while nothing is open (`main-menu__button--accent`) and on the open screen's row with a notch (`main-menu__nav--selected`). `MainMenuView` picks classes and sets no colours. The live Settings screen (`PlayerSettingsPanel`) mounts in the panel, restyled the same way, so the lobby's Settings tab and the Escape menu changed with it.

**Scale:** the shell's PanelSettings are constant pixel size, but the menu is drawn at the bible's reference size: `UiReferenceScale.Fit` lays `.main-menu` out at 1200 × 675 (wider or taller to the screen's shape) and scales it to fill the screen, times the player's UI scale (the shell PanelSettings' `scale`). At 1080p that is 1.6×, so the USS numbers are the bible's as they are.

**Wallpaper:** half of the picks are a looping silent video, the rest a still (`MainMenuAssetCatalog.PickWallpaper`), never the same one twice in a row. A new pick lands on every visit to the Launcher and every 60 s on the menu, server list and settings: the screen dips to black, swaps, and lifts once a new video has a frame (`MainMenuWallpaperRotation`, 1.5 s timeout). Dialogs hold the timer. A video opens on the same black until it has a frame, because showing its fallback still first read as a wrong wallpaper jumping to a video. A video's index wraps onto that still, which stays if the video fails or misses the timeout. Connecting, Starting local session and Update pause the video and blur its current frame (or the still). It stops and frees its render texture when Game loads, and restarts on return. Stills load lazily; each one shown stays loaded until the next scene load.

The set has 40 stills and 6 videos that rotate, with no seasonal filtering ([main-menu.md](../../design/main-menu.md) §8). The owner reviewed it against the no-gore rule on 2026-11-05: `MurderGrinderA` was removed, and `Bug_Pandemic` and `Malf` stay. `Gibber` was removed on 2026-11-06. The restyle cut the set to Clownin alone on 2026-11-21; the owner brought the rotation back on 2026-11-23 for the variety of art and Bug's clips.

## Start here

- `Assets/Scripts/SS3D/Launcher/MainMenuSubSystem.cs` — controller: show on Launcher, hide on Game, join/host/cancel, status refresh, update check
- `Assets/Scripts/SS3D/Launcher/MainMenuState.cs` — `MainMenuJoinAttempt` (one join, kept for Retry), `MainMenuState` / `RecentServer` (newest five) and `MainMenuStore` (`persistentDataPath/Settings/main-menu.json`; tokens in plain text)
- `Assets/Scripts/SS3D/Launcher/MainMenuAddress.cs`, `MainMenuServers.cs` — address parsing; status → row (`Classify` by protocol and capacity)
- `Assets/Scripts/SS3D/Launcher/ReleaseCheck.cs` — newest stable `vX.Y.Z` with this platform's zip; `IsNewer` (dev builds of the same version are older; `0.0.0-*` never updates)
- `Assets/Scripts/SS3D/Systems/Audio/MenuMusicSubSystem.cs` — menu music for the whole process; the menu calls `SetMainMenu`, `HandOverToLobby` (on hiding for a session), `Restart`, `Next` and reads `Title` / `TrackChanged`. Source and titles: `MenuMusicPlayer.cs`
- `Assets/Scripts/SS3D/Launcher/UpdaterLauncher.cs` — starts `Update_SS3D.ps1 -WaitPid -Restart` (visible console) or `update_ss3d.sh --wait-pid --restart` (detached, `update.log`), then the menu quits
- `Assets/Scripts/SS3D/Networking/Status/` — `ServerStatusPacket` (wire format) and `ServerStatusQuery` (own LiteNetLib socket, 3 s timeout; 4 nonce-tagged probes, median round trip as the ping)
- `Assets/Scripts/SS3D/Systems/Rounds/ServerStatusPublisher.cs` — server side, answers on the game port while a server runs
- `Assets/Scripts/SS3D/UI/Shell/MainMenu/MainMenuView.cs` — `Present(MainMenuPresentation)`; raises `CommandIssued` / `FieldChanged`
- `Assets/Content/Systems/UI/MainMenu/MainMenu.uxml` / `MainMenu.uss`, `MainMenuAssetPaths.cs` / `MainMenuAssetCatalog.cs`, `MainMenuWallpaper.cs` (blurred dialog backdrop)
- `Assets/Scripts/SS3D/Launcher/MainMenuAmbience.cs` — the wallpaper: the pick on each visit, the rotation tick, the video playing or paused; writes the presentation's wallpaper fields
- `Assets/Scripts/SS3D/Launcher/MainMenuVideoWallpaper.cs` — `VideoPlayer` into a render texture; `Frame` is null until there is one to show
- `Assets/Scripts/SS3D/Launcher/MainMenuWallpaperRotation.cs` — pure timing of the hold, dip, swap and lift; `HoldSeconds` sets the interval
- `Assets/Art/Textures/UI/Wallpapers/`, `Assets/Art/Videos/Wallpapers/` — every file in these folders joins the pick
- `Assets/Scripts/SS3D/Editor/MainMenuPreviewWindow.cs` — **SS3D → UI → Preview Main Menu**, sample states; ignores the view's events
- `Assets/Content/Systems/Launcher/LauncherObjects.prefab` — now only the Launcher scene's black camera

## Extension points

- The view never acts on its own: add a `MainMenuCommand` / `MainMenuField`, raise it from the view and handle it in `MainMenuSubSystem.HandleCommand` / `HandleField`.
- Status reply fields: extend `ServerStatus` and bump the `SS3D-STATUS?1` / `!1` magic, so older clients stop decoding instead of misreading. The query is outside FishNet, so it needs no `ProtocolVersion` bump. Servers answer both the original `?1` request and the `?2` + nonce probe (reply `!2` + nonce); keep answering `?1`, because older clients and the client's fallback for pre-probe servers still send it.
- Another official server: add it to `MainMenuServers.Official`, by host name. Shipped builds keep the list, so a server that moves keeps its DNS name.
- A public list backend adds to `MainMenuPresentation.Public` and `PublicList`; the rows reuse `MainMenuServers.Present`.
- New wallpaper: drop it in the folder and rebuild the catalogs. Stills are 1920×1080 with no transparency. Videos need the encode below.
- Encode a video as VP8 `.webm` with no audio, converting the matrix: `-an -vf scale=in_color_matrix=bt709:out_color_matrix=bt601,format=yuv420p -c:v libvpx -b:v 6M -crf 6`. Check the seam first: compare the last frame with the first, and trim to a matching pair if they differ. `Bug_Animation` keeps source frames 5–154 and `Bug_Pandemic` 18–217 for this reason.
- Rebuild assets through **SS3D → Data → Rebuild All UI Catalogs** (`UiCatalogRebuildAll.TryRebuildAll` for automation).

## Pitfalls

- **Rounded `overflow: hidden` containers render solid white at runtime on Linux.** The server panel and progress dialog were white rectangles in Play Mode, though the editor preview looked right. The panel and dialog no longer clip; the header carries its own top radii. Check Play Mode screenshots, not only the preview.
- **A failed join from the menu used to reload Boot.** Before the client transport reaches Started, FishNet's offline scene is still Boot, so `DefaultScene` replaced the Launcher scene with Boot (duplicate NetworkManager destroyed). `BeginSession` calls `ClientConnectionRecovery.ArmEmptyOfflineScene()` first; a failure now lands on Empty and the DDOL menu returns to the server list.
- **A local host loads Game in the frame it starts.** `StartHost` starts the network session synchronously and the Game scene loads in that frame (about 1 s in the Editor), so the Starting local session dialog would show for one frame. `HoldHostingDialog` keeps it over the lobby (brought to the front of the Modal layer each frame, input ignored) while its last steps play, 0.35 s each, then hides it; joining a remote server spans real frames and needs no hold.
- **The menu owns connection failures, and a join isn't done until the login is accepted.** The dialog stays up over the loaded Game scene through the Logging in step, until `ConnectionNotices.LoginAccepted`; only then does the menu hide and `Remember` the server, so a refused join saves nothing. Back to servers shows the reason on the server's row: a remembered one saves it, an official one takes it from the last `MainMenuJoinAttempt`, and only an address with no row puts it under the address field. A refusal swaps Game for Empty under the dialog, with no need to reload Launcher. A session lost with no menu up raises `ClientConnectionRecovery.ConnectionLost`: `HandleConnectionLost` leaves to the Launcher scene and `Show` opens the dialog titled CONNECTION LOST, name and reason, no steps. There is no in-game overlay.
- **Intro keeps its own failure screen.** `ServerConnectionView` stays because Intro is reachable by more than `-ip=` launches (any command-line arg, and editor Play with the Launcher toggle off). It only owns a failure while Intro stays loaded; a rejection after the transport started swaps to Empty and goes to the menu dialog.
- **A host whose own client drops goes to the menu, which stops its server.** There is no dialog or Retry for that case, only a Play Locally error; with the old box the host could reconnect to its running server. Tests that drop a host's client on purpose set `FailureUiOwnedElsewhere` (`LobbyLifecyclePilot`).
- **Lost-session Retry uses the menu's name.** After a `-ip= -ckey=` launch the dialog's Retry joins as the menu's saved player name, not the `-ckey`.
- **The token field is in the dialog.** An admin-token refusal shows it next to Retry, so a first-time address needs no prior join: `MainMenuJoinAttempt` holds the token and writes it to the new row once the login is accepted. On a known server it saves to the row as it is typed.
- **The ping is timed on the receive thread, not in `Tick`.** `ServerStatusQuery` runs its socket with `UnsyncedEvents` and stamps each reply when it arrives; the nonce matches it to its probe. Reading replies in `Update` once put frame time (video wallpaper, list rebuilds) into the number, so a LAN server's ping jumped by tens of ms per refresh. Shown ping is the median of up to 4 probes, never below 1 ms. A server that predates probes only answers the original request: it gets one fallback request after 0.75 s and a single-sample ping.
- **The server must answer on arrival too.** Tugboat's server `NetManager` only processed unconnected packets in `PollEvents` (once per FishNet tick), adding up to a tick to every reply. The SS3D patch sets `UnsyncedUnconnectedEvent` (new in our vendored LiteNetLib) so `UnconnectedRequestHandler` runs on the receive thread; it must only read the cached bytes. Re-apply with the other `SS3D patch` edits on a FishNet upgrade.
- **Re-presenting rebuilds the server list.** Status replies that arrive while a field in the list has focus are deferred (`IsEditingServerList`), and address/label/token typing never re-presents; otherwise focus and caret are lost mid-typing. The name field keeps its untrimmed value for the same reason.
- **Servers without the status patch never answer**, so the menu shows them Offline and disables Join until they update.
- **`NetworkSettings` is an asset.** In the editor, the menu's writes (name, address, port, network type) outlived Play Mode and overwrote the developer's editor settings. `MainMenuSubSystem` remembers the first values it overwrites and restores them in `OnDestroyed`.
- **Leaving a session must wait for FishNet's offline swap.** Stopping the client makes `DefaultScene` load Empty (Single); loading Launcher immediately would be replaced by it. `LeaveToMainMenu` waits until both transports are stopped and Empty is active, then loads Launcher. The menu re-unlocks the cursor on show.
- **No AudioListener after a failed join.** The Empty scene has no camera, so the music went silent ("no audio listeners" spam). The menu adds its own listener whenever none exists and removes it on hide.
- **Launcher music survives scene changes.** The DDOL source pauses after fading out; `Show` must call `MenuMusicSubSystem.Restart` before presenting a fresh launcher visit or it resumes the old playback position.
- **Unity's Slider sits high in a row.** Its field box is taller than the tracker and the tracker hugs its top. The thumb must use absolute positioning to avoid its default relative vertical offset. The music slider pins the input, drag container, tracker and dragger to a 16px box, with a rounded thumb and a value-driven filled track matching the reference.
- Wallpaper imports must preserve NPOT dimensions; the catalog builder keeps the supplied 1920×1080 size, disables mips and uses BC7 (`CompressedHQ`).
- **Launching a build with any window or log flag skips this menu.** It opens on Intro instead; add `-forceLauncher`.
- **Play from a scene other than Boot has no `NetworkManager`.** The menu shows but Play Locally refuses. `InstanceFinder` logs and rescans the scenes on every miss, so anything polling it each frame guards on `NetworkManager.Instances.Count` first.
- **Wallpaper changes use `MainMenuView.PresentWallpaper`, not `Present`.** A full present rebuilds the server list and is deferred while a field in it has focus, which would leave the veil black.
- **The catalog sits in Resources, so a plain `Texture2D[]` loads every wallpaper at launch.** `_wallpapers` is `LazyLoadReference<Texture2D>[]`; validate with `.isSet`, because `.asset` would load them all.
- **Unity decodes VP8 as BT.601, and VP8 has no tag to say otherwise.** The HD sources are BT.709, so an unconverted encode plays with shifted colours and no error. Measured against the source: 35.3 dB unconverted, 38.4 dB converted.
- **Use VP8, not the source H.264.** Unity decodes VP8 itself on every target; H.264 relies on the OS. Tested on the Linux player only; Windows is unconfirmed.
- **The video layer fades over 0.5 s, so the blur is hidden on the first dialog frame.** A screenshot taken then shows the sharp video and looks like a bug. Wait for the fade.
- **Static font assets need the standard text generator.** `DisketMonoBoldSDF` and `KodeMonoSDF` are static; editor panels (the preview window) default to the advanced generator, which draws no text with them ("Advanced text system cannot render using static font asset"). `MainMenu.uss` and `PlayerSettingsPanel.uss` set `-unity-text-generator: standard` on their roots.
- **A white plate's hover must be a hue or a movement.** `--ui-menu-selected` is already nearly white, so a hover to pure white shows nothing: the accent buttons wash faintly in info (joining, connecting), Settings' in ok, and the Join row nudges its icon.
- **No `DropdownField` under the scaled menu.** Unity opens its list at the panel's root and sizes it against the scaled field: it came out 2 px wide in the wrong place. Settings' Resolution is a `UiSelect` (SS3D.UI.Shell, styled by `Tokens/ui-controls.uss`), whose list opens on the nearest `ui-select-host` (the settings panel's root), so it scales with the menu. Its list is opaque: UI Toolkit blends in linear space, so at 96 % the rows' text showed through at about 20 %.
- A ScrollView's percentage content min-height did not pin the footer; the view sets the sidebar content's min-height from its own geometry.
- Editor-window capture must use a linear RenderTexture (an sRGB target washes out colours); screen-pixel readback can return black on Linux. Use `MainMenuPreviewWindow.CaptureFrame`.

## Tests

- `MainMenuTests` (EditMode): wallpaper index order and fallback stills, the video/still split, no repeat picks, rotation timing (timeout, dialogs), wallpaper import settings, videos silent and untranscoded VP8, track titles, status packet round trip and clipping, classification, row naming, address parsing, recent-server ordering/cap, join attempts (refusal adds no row, token kept for Retry and written on success), reason rendering, the dialog's joining, refused and lost states, store round trip and broken file, release selection and `IsNewer`, and status queries over loopback (probe path, fallback to the original request for older servers, unreachable) with the nonce wire format.
- `python3 -B Tools/updater/test_update_linux.py` and `Tools/updater/test-update.ps1` cover `--wait-pid` / `-WaitPid` and `--restart`.
- Play Mode check (2026-11-02, ad hoc): Launcher toggle on, menu → Join → direct connect to a closed port returns to the list with the error and no OnGUI box (scene Empty); Play Locally reaches the lobby; a raw UDP status query to the host returned protocol, name, 1/32 players. Music (same day): plays on the Music group, Next and the toggle change track/fade, keeps playing after the failed join (menu listener added), and has faded to silence once the lobby loads; editor NetworkSettings were unchanged after Play Mode. Quit to menu: host → lobby → Quit to menu → host again → Quit to menu in one process, and an Intro-started host → Quit to menu, all without errors. Not yet covered: a real join to a remote server through the menu, and an in-game update of a packaged build.

- Play Mode check (2026-11-06, ad hoc, real dedicated server): first-time address with an admin name → held over Game on Logging in → refused with the token field, no row added → wrong token refused → Back shows the reason at direct connect → right token accepted, row saved with the token → server kick → CONNECTION LOST with the message on the row → Retry rejoins. Commands went through `HandleCommand`/`HandleField`, so real mouse and keyboard input on these buttons and the token field is unverified.
- Smoke `connection-refused`: refused twice with the right code, no leftover `UnauthorizedPlayer`, joins with the token, then kicked with the message.

## Depends on / Used by

- **Depends on:** [ui-shell](ui-shell.md) layers/catalogs; [networking-session](networking-session.md) (`NetworkSessionSubSystem`, `ClientConnectionRecovery`, Tugboat status patch); release updaters ([CI release pipeline](../2026-07_ci-develop-release-pipeline.md#windows-release-updates)).
- **Used by:** players launching a build without arguments.

## Divergence from design

[main-menu.md](../../design/main-menu.md) keeps networking.md §6's **Retry / Quit** choice after losing a server. The dialog's second button is **Back to servers**, which is that spec's "Quit returns to the menu" under a clearer name.

## Related docs

- [rounds-lobby](rounds-lobby.md) — the lobby the menu hands over to; it mounts the same `PlayerSettingsPanel` as its Settings tab, and its sidebar music row drives the same `MenuMusicSubSystem`
- [agent-first composition](../2026-07_agent-first-composition.md)

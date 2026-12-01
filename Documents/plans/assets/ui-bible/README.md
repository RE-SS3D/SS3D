# UI bible

An HTML/CSS prototype of SS3D's main UI, rebuilt from the old-build reference screenshots, for tuning the look in a browser before it moves to UI Toolkit.

## Open it

```
python Documents/plans/assets/ui-bible/serve.py
```

Then open `http://localhost:8642/Documents/plans/assets/ui-bible/`. In the Claude desktop app, the `ui-bible` entry in `.claude/launch.json` starts the same server. The server roots at the repo so the page can load sprites and fonts from `Assets/` by relative path, and it turns caching off so CSS edits show on reload. Opened straight from disk, the page still draws, but Chromium blocks the fonts over `file://`.

## Files

| File | Holds | Ports to |
|---|---|---|
| `tokens.css` | Every colour, size and type decision as a `--ui-*` custom property | A token USS on the UiShell root, same names |
| `components.css` | The components, written in the subset of CSS that USS also speaks; lines that can't port say `web-only` | Component USS, mostly line for line |
| `index.html` | One tab per section: overview, all elements, states, foundations, one per component (each compared against its reference screenshot), the character setup screen, the map editor (B), the main menu, the lobby and the character window at 1200 × 675 reference px, the CSS → USS notes and open questions | UXML (each specimen's **uxml** button copies its tree) |
| `bible.js` | Builders and demo behaviour standing in for the C# views | Nothing; C# views |
| `bible.css` | The page's own chrome and the stand-in backdrops | Nothing |
| `references/` | The old-build screenshots each specimen is compared against (JPEG copies); `old/` holds the shipped main menu, lobby and character window, captured in the Editor at 1920 × 1080, behind those tabs' **design → old** switch; `old/gameplay/` holds the shipped in-round surfaces (`<surface>[-<state>].jpg`, crops of the 1920 × 1080 Game view); `in-game/gameplay/` will take each surface's capture after its port | Nothing |
| `renders/` | Stand-ins rendered in the Editor for what the page can't draw: the lobby's character model (`lobby-character.png`, the preview booth's camera with a transparent background), also the character tab's. That tab's style pictures and job icons are the game's own, from `Assets/Art/Icons/Lobby/`. The gameplay tab's: the clean world frame (`gameplay-world.jpg`, and `gameplay-world-blur.jpg` behind a machine) and `gameplay/`, the runtime item icons | Nothing; the live renders |
| `gameplay/` | The gameplay tab: `trees.js` (each state's visual tree, dumped from the running game beside its capture), `uss2css.py` and its output `shipped.css` (the shipped USS as CSS: sizes, positions and round shapes; rerun when the USS changes), `skin.css` (the redraw's look), `layout.css` (its spacing and alignment), `dress.js` + `dress.css` (shorter wording, icons, category colour, merged rows), `widgets.js` + `widgets.css` (the scanner's vitals, drawn from scratch, and the radial wheel, a copy of the `#radial` specimen: change both together), `motion.css` and `render.js` (draws a tree, or one element of it for the kit); `new.js` + `new.css` (screens the design calls for that the game doesn't have, written as the same kind of tree); `ss13.js` + `ss13.css` (each card's comparison with /tg/station) |
| `ss13-live/` | /tg/station's own screens, built on this machine with made-up data (see **Next to SS13**). Git ignores everything in it | Nothing | The stylesheets → the shipped USS files, and `dress.js`'s changes → UXML and C#; `shipped.css`, `trees.js` and the renderer are the page's |
| `serve.py` | A no-cache server rooted at the repo, so the page can load `Assets/` | Nothing |
| `fonts/` | Disket Mono for the page. Disket Mono Bold and Kode Mono are now in the project too, for the map editor (`Assets/Art/Font/Fonts/`, baked UI font assets in `Assets/Content/Systems/UI/Font/Fonts/`); the page still loads Kode Mono from Google Fonts | `Assets/Art/Font/Fonts/` plus a baked SDF asset |

## Conventions

- Sizes are UI Toolkit reference px. The shell's PanelSettings are constant pixel size (1 px per screen px at 96 dpi), so a screen tab (main menu, lobby) is drawn on a 1200 × 675 stage and the port scales its root to fill the screen (`UiReferenceScale`, 1.6× at 1080p). The map editor shipped its numbers as they are.
- Class names reuse the shipped USS where one exists (`inventory-slot`, `hands-gear-strip`, `storage-panel`, `radial-interaction-menu`, …).
- Sprites and fonts come from `Assets/`; nothing is copied in, except the trial fonts in `fonts/`.
- Only what the reference screenshots show is built. New pieces (vitals, alerts, the full HUD) wait until these are polished.
- Every specimen built from a screenshot has a **reference** strip: side by side, or overlay (the UI see-through over the screenshot). Screenshots are pinned at their own scale (mostly ~1.87 screenshot px per UI px; each one's is in `CMP`), so size differences show; drag a reference to nudge it. **low res** blurs the UI by each screenshot's own measured softness, and side by side puts the specimen on the screenshot's floor tone, so both halves are judged alike. The pins, scales, blur and floor tones live in `CMP` in `bible.js`.
- The **states** tab draws every element in each of its states. Hover, pressed and focus are forced through twins of the real `:hover` / `:active` / `:focus` rules (`.is-hover`, `.is-pressed`, `.is-focus`), so they draw exactly like the live ones.
- Tokens are edited in `tokens.css`; there is no live tweak panel.

The page is tabbed: one section at a time, named by the URL hash (`#strip`, `#setup`, …), so a link opens a tab and back/forward step between them. The **open questions** tab lists where the references, the design docs and the shipped HUD disagree, and the gameplay redraw's judgement calls.

## The gameplay tab

`#gameplay` tracks the in-round UI's redraw and its port with tabs of its own. **overview** (`#gameplay/overview`, also the bare `#gameplay`) holds the counts, one row per surface and the new tokens. Each group then has a tab per surface (`#gameplay/apc`) marked with its port status (not started → captured → redrawn → approved → ported → verified, or not porting; a screen the game doesn't have goes drawn → approved → built → verified), which the surface's card repeats as steps. Tabs, rows and cards come from one array, `GAMEPLAY_SURFACES` in `bible.js`: change a surface's `status` there. Each card compares the shipped capture (**old**) with the redraw (**new**), states switch both, and an **in game** image waits for the port.

**Screens the game doesn't have** (`fresh` in `GAMEPLAY_SURFACES`) show only the new drawing, with their design source and what they wait on. They come from `new.js`: shared parts (shell, section, button, switch, badge, status chip) styled as the machines are, plus `new.css`. Add a state there and its card picks it up.

**Next to SS13.** A card whose id is in `ss13.js` shows how /tg/station does the same job: whether theirs is an HTML window, sprites or chat, a table of parts, what theirs also does and their source files. It sits under the drawing, or beside it with the compare bar's **vs SS13**: the stage widens to the window, both sides draw at one scale, and the choice carries to the next card (the ported screens have no drawing on their card, so theirs stays underneath). It is written from their source (the commit is in the file's header) in our own words; copy no code or art of theirs.

**Their screens** are live, not pictures. A tool outside this repo, `D:\Projects\ss13-render` (its README says how), builds them from a clone of tgstation and tgui-core: their React windows and chat with made-up data, and their sprite HUD assembled from the `.dmi` files. `node publish.mjs` there writes `ss13-live/`, which holds their AGPL-3.0 code and CC BY-SA 3.0 art and so stays out of git. Without it a card says its screen isn't built here and keeps the table. Serve the page: opened from disk, icons and sprites don't load.

A card's redraw is the shipped visual tree (names, classes, text, resolved flex and spacing) laid out by the converted shipped USS, with `skin.css` (colours, edges, type) and `layout.css` (tighter padding and realigned rows) on top, then `dress.js` and `widgets.js`. The states are the game's; spacing, some wording and a few parts aren't, so old and new don't line up pixel for pixel in the overlay. `layout.css` lines are all `!important` only to beat the dump's inline values: the port writes them as plain USS. Gameplay panels are constant physical size at 96 dpi (1 USS px = 1 screen px at UI Scale 1), so their cards are crops of a 1920 × 1080 frame, not the menus' 1200 × 675 stage.

Motion is web-only CSS with a **motion** switch and **replay** on every card and the kit; it ignores the system's reduced-motion setting, and the game port should offer its own. Icons are the project's Heroicons and game-icons.net files (CC BY 3.0: credit them).

`render.js` gives labels the new fonts' line boxes, shows the state colours C# sets as the matching tokens, fits dumped scroll offsets to the new sizes, and shows a captured hover through an `.is-hover` twin of each `:hover` rule, so the stylesheets stay as the port will write them.

`#kit` shows each shared gameplay element on its own, with its states and the surfaces that use it. Its specimens are copied from the drawn surfaces (`KIT` in `bible.js` lists them: surface, state and class), the scanner's vitals built from plain values, so a change to the redraw shows there and on the cards.

## In the game

The **map editor** tab is built in UI Toolkit: `Assets/Content/Systems/UI/MapEditor/MapEditor.uss` over `Assets/Content/Systems/UI/Tokens/ui-tokens.uss` (this folder's `tokens.css` under the same names; the glyph alphas become tint colours there), with the layout in `MapEditorView` ([tile](../../../architecture/systems/tile.md) map). The **main menu** tab is `Assets/Content/Systems/UI/MainMenu/MainMenu.uss` and its Settings state `SettingsPanel/Resources/PlayerSettingsPanel.uss` ([ui-shell-main-menu](../../../architecture/systems/ui-shell-main-menu.md)). The **lobby** tab's layout B is `Assets/Content/Systems/UI/Lobby/Lobby.uss` with `LobbyJoin.uss` and `CharacterSwitcher.uss` ([rounds-lobby](../../../architecture/systems/rounds-lobby.md)); its Last Round summary is not ported. Change a token or rule here first, then copy it across. One deliberate difference: `--ui-float` is opaque in game, because UI Toolkit blends in linear space. The **character** tab is `Assets/Content/Systems/UI/Lobby/CharacterWindow.uss`, which imports `Lobby.uss`. The rest of the bible (the component tabs' HUD pieces, character setup and every surface on the **gameplay** tab) is not ported yet ([gameplay-ui-restyle plan](../../gameplay-ui-restyle.plan.md)). The 2026-11-21 polish (clearer state and department colours, soft fills, motion) went into the game first: `tokens.css` carries its colours; its motion lives in USS transitions and `UiMotion`, which the bible doesn't mimic beyond the main menu's dialog.

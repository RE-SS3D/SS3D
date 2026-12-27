# UI bible

The look of SS3D's UI, drawn live in HTML/CSS with the project's own sprites and fonts, to tune in a browser before it goes into UI Toolkit.

## Open it

```
python Documents/plans/assets/ui-bible/serve.py
```

Then open `http://localhost:8642/Documents/plans/assets/ui-bible/`. On Windows, double-click `serve.cmd` instead. The server roots at the repo so the page can load `Assets/`, and turns caching off so edits show on reload. `serve.py <port>` runs a second copy beside it. Opened straight from disk, fonts and tinted icons are missing.

## Find your way

The sidebar lists every page; **Find a page** (or `/`) filters it. Each group has a colour, which its pages and the tracker share; a machine's is its category's, as on its screen. The mark beside an in-round screen is its port status, in the tracker's colour: full in the game, half drawn, empty not drawn.

| Page | Holds |
|---|---|
| Overview | What waits for a look, how far the port is, the six rules of the look |
| To review (`#pending`) | One folding card per change the owner asked for that isn't both approved and in the game |
| Port status (`#gameplay`) | Every screen and its status, filtered by the counts at the top |
| Foundations | Colour, type and sizes, icons |
| Components | Inventory (slot, strip, equipment, storage, pile picker, search sheet), radial menu, menu controls, all states, machine and HUD parts (`#kit`) |
| Menus | Main menu, lobby, character: live, at 1200 × 675 reference px. Map editor: live, on its 1920 × 1080 screen, with its states one click each |
| Machines by category (power, atmospherics, supply, medical, control), Inventory and HUD, Overlays, Handhelds, AI/admin/ghost | One page per in-round screen (`#gameplay/<id>`) |
| Reference | Decisions (what is open, and the rules of the redraw), CSS to USS |

A page shows its heading, one line, then the drawing; everything else is folded under it. Keep it that way: say a thing once, on the page it is about.

The URL hash names the page, and can name a part of one (`#storage`), a change (`#pending/speech-bubbles`) or a lobby state (`#lobby/chat`).

A drawing's bar picks the view (**new**, **old**, **side by side**, **overlay**, **vs SS13**) on the left and the size on the right, with its states in the row below. What only a comparison needs (opacity, size, **low res**) sits under the drawing. The view stays as you move between in-round screens; a state with no old capture shows the new one.

## Files

| File | Holds | Ports to |
|---|---|---|
| `tokens.css` | Every colour, size and type decision, as `--ui-*` properties | `ui-tokens.uss`, same names |
| `components.css` | The components, in the CSS that USS also speaks; what can't port says `web-only` | Component USS, mostly line for line |
| `index.html` | The sidebar and the pages | UXML (**copy UXML** on a component) |
| `bible.js` | Page behaviour, builders standing in for the C# views, and the data: `GAMEPLAY_SURFACES`, `PENDING`, `GP_RULES`, `KIT` | Nothing |
| `bible.css` | The page's own look and the backdrops | Nothing |
| `gameplay/trees.js`, `shipped.css`, `uss2css.py` | Each in-round screen's visual tree, dumped from the running game, and the shipped USS as CSS (rerun the script when the USS changes) | Nothing |
| `gameplay/skin.css`, `layout.css`, `dress.js`, `dress.css` | The redraw: look, spacing, wording, icons, category colour | The shipped USS, UXML and C# |
| `gameplay/widgets.*`, `motion.css` | Parts drawn from scratch (the scanner's vitals, the radial wheel, a copy of `#radial`: change both) and motion | Painters, UiMotion |
| `gameplay/new.js`, `new.css` | Screens the game didn't have when they were drawn, from the same parts | New screens |
| `gameplay/wt.*` | The SMES's Ward-Takahashi terminal, and the screen effects other devices borrow (`WtFx`: start-up, typed lines, glow, afterglow) | `UI/MachineInterface/WardTakahashi/` |
| `gameplay/pda-os.*` | The home screen of the PDA (a touchscreen, large icons) and of computers (a mouse, small icons), its themes and its apps, on those effects, in the machines’ window | New screens |
| `gameplay/apc-wt.js`, `.css` | The APC on the SMES terminal's parts (`wt.js`), laid out as /tg/'s | `UI/MachineInterface/WardTakahashi/` |
| `gameplay/escape-shuttle.js`, `.css` | The escape shuttle's console, on the SMES terminal's parts (`wt.js`) | Not built |
| `gameplay/dev-console.js`, `.css` | The F12 console, working: its suggestions, checks and keys, on a copy of the game’s command declarations | In game: `UI/DevConsole/`; `complete` and `check` are `CommandCompletion` and `CommandLineCheck` |
| `gameplay/console-screens.js` | The loops machines play on their screens while nobody uses them, frame by frame | A flipbook texture on the monitor's material |
| `gameplay/render.js` | Draws a tree, or one element of it | Nothing |
| `gameplay/ss13.js`, `ss13.css` | How /tg/station does the same job | Nothing |
| `editor/map-editor.css`, `uss2css.py` | The shipped `MapEditor.uss` as CSS, rule for rule, made by the script (rerun it when the USS changes; it overwrites the CSS) | `MapEditor.uss`, rule for rule |
| `editor/map-editor.js` | The map editor's trees as `MapEditorView` and its panels build them in C#, the real palette, sample maps, issues and traces, and the page's scenes and state specimens | The C# view each tree names |
| `editor/uitk-theme.css`, `map-editor-web.css` | What the game gets from outside its sheet: UI Toolkit's built-in theme (approximate), `pickingMode` as pointer-events, the glyph masks, the drawn world | Nothing |
| `editor/map-editor-redraw.css` | A redraw under review, over the game's look, scoped to `.me-redraw` (the page's **redraw** / **in the game** switch); its tree changes branch on `R()` in `map-editor.js` | `MapEditor.uss` and the C# views, once approved |
| `references/`, `renders/` | Old-build screenshots, captures of the shipped UI (`old/`), and Editor renders the page can't draw | Nothing |
| `fonts/` | Disket Mono for the page | `Assets/Art/Font/Fonts/` and a baked SDF asset |
| `ss13-source/`, `ss13-live/`, `ss13_fetch.py` | /tg/station's own screens, see below. Git ignores the two folders | Nothing |

## Conventions

- **Sizes** are UI Toolkit reference px. Menus are drawn at 1200 × 675 and the port scales the root to the screen (`UiReferenceScale`, 1.6× at 1080p). In-round UI is one USS px per screen px, so its drawings are crops of a 1920 × 1080 frame: **fit** shows the whole drawing in the window, **1:1** shows it at game size. The map editor's panel is one px per screen px too (`HudOverlayPanelSettings`, constant physical size at 96 dpi), so it is drawn as a whole 1920 × 1080 screen.
- **Class names** reuse the shipped USS where one exists.
- **References** are pinned at their own scale (`CMP` in `bible.js`), never fitted, so a size difference shows. In **side by side** and **overlay**, drag the reference to nudge it; **low res** blurs the drawing to the screenshot's softness.
- **States** use the real rules: each `:hover`, `:active` and `:focus` rule gets a twin (`.is-hover`, `.is-pressed`, `.is-focus`).
- **`layout.css`** is `!important` only to beat the dump's inline values; the port writes plain USS.
- **Old and new** don't line up pixel for pixel: spacing and some wording changed.
- **Icons** are Heroicons and game-icons.net files (CC BY 3.0: credit them).

## Keep it true

- **A new page or screen** gets its group, colour and icon in `LOOK` (`bible.js`).
- **Port status** is `status` in `GAMEPLAY_SURFACES`: not-started → captured → redrawn (or drawn, for a new screen) → approved → ported → verified, or not-porting. Add `since` (date, PR) once a screen is in the game. `calls` are its notes, `needs` what it waits on.
- **In doubt**, read its stylesheet: a ported one uses `--ui-*` tokens, an unported one `--ss3d-*`.
- **A change to review** is an entry in `PENDING`. Bump `rev` when it changes, which clears the browser's "reviewed" tick. Delete it once it is approved and in the game.
- **A rule for every in-round screen** goes in `GP_RULES`, a question for the owner in the Decisions page's list.
- **Change a token or rule here first**, then copy it across.
- **The map editor** follows the game, not the other way round: after `MapEditor.uss` changes, rerun `editor/uss2css.py`; after its C# trees change, change `editor/map-editor.js` to match. A prototype to review goes in `map-editor-redraw.css` and the `R()` branches of `map-editor.js`, so the game's look stays one switch away, with an entry in `PENDING`.
- The speech bubbles' **bubble font** picker is web-only; the port keeps the chosen face.

## In the game

| Page | Stylesheet |
|---|---|
| Map editor | `MapEditor/MapEditor.uss` ([tile](../../../architecture/systems/tile.md)) |
| Main menu and settings | `MainMenu/MainMenu.uss`, `SettingsPanel/Resources/PlayerSettingsPanel.uss` ([ui-shell-main-menu](../../../architecture/systems/ui-shell-main-menu.md)) |
| Lobby | `Lobby/Lobby.uss`, `LobbyJoin.uss`, `CharacterSwitcher.uss`, `LobbyPlayers.uss`, `RoundEnd/RoundEnd.uss` for Last round ([rounds-lobby](../../../architecture/systems/rounds-lobby.md)) |
| Character | `Lobby/CharacterWindow.uss` |
| In-round screens | The radial menu, speech bubbles, side chat, ability bar, ghost jump, wire panel, comms feed, round end, equipment grid, examine and the search window; the rest wait ([gameplay-ui-restyle plan](../../gameplay-ui-restyle.plan.md)) |

Paths are under `Assets/Content/Systems/UI/`. `--ui-float` is opaque in the game on purpose, because UI Toolkit blends in linear space. The 2026-11-21 polish went into the game first: `tokens.css` has its colours, and its motion is in USS transitions and `UiMotion`.

## SS13's screens

**vs SS13** in a drawing's bar puts /tg/station's version beside ours, with a table of differences. It is written from their source (the commit is in `ss13.js`) in our own words; copy no code or art of theirs.

Their live screens hold AGPL-3.0 code and CC BY-SA 3.0 art, so they stay out of git. Where they aren't built, the panel offers **Download required SS13 assets**: `serve.py` runs `ss13_fetch.py`, which downloads about 55 MB into `ss13-source/` at pinned revisions and builds them into `ss13-live/`. From a terminal: `python Documents/plans/assets/ui-bible/ss13_fetch.py` (`--status` says what is there).

Building needs the ss13-render tool, which is not in this repo (its mocks quote some of their text). It is copied from `SS13_RENDER` or an `ss13-render` folder above the repo; otherwise put a copy at `ss13-source/ss13-render`. Without it the comparison keeps its table.

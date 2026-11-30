---
name: Gameplay UI restyle
overview: Every in-round gameplay UI surface redrawn in the UI bible's look on a new gameplay tab (same content and states; new skin, tighter spacing), then ported to the game's USS on ui-tokens.uss. Phase 1 is the bible only
todos:
  - id: bible-tab
    content: "UI bible: a 'gameplay' tab with a tracker (one row per surface, from GAMEPLAY_SURFACES in bible.js) and one card per surface (#gameplay/<surface>): new / old / side by side / overlay, state chips, a 'what changed' table, room for an 'in game' image"
    status: completed
  - id: captures
    content: "Capture every surface as it ships, in the Editor in Play Mode at 1920 x 1080, into ui-bible/references/old/gameplay/, with each state's visual tree dumped beside it (ui-bible/gameplay/)"
    status: completed
  - id: redraw-machines
    content: "Machines: the shared shell and parts first, then APC, SMES, air alarm, scrubber, vent, filter, mixer, pump, gas meter, vending, ID console, health scanner, operative uplink"
    status: completed
  - id: redraw-hud
    content: "Inventory and HUD: hands + gear strip, EVA switches, equipment grid, intent module, alert stack, zone reticle, HUD notice, storage panel, examine hover and window"
    status: completed
  - id: redraw-overlays
    content: "Overlays: radial menu, armed overlay, throw overlay, progress ring, speech bubbles and compose, comms feed, respawn prompt, round-end summary and banner, construction placement label"
    status: completed
  - id: redraw-modal
    content: "Modal: the bug report dialog and its toast"
    status: completed
  - id: bible-docs
    content: "UI bible README (the tab, references/old/gameplay/, gameplay surfaces not ported yet) and the open questions tab (every judgement call)"
    status: completed
  - id: first-review-round
    content: "Owner's first review (2026-11-30): near-solid containers, smaller padding, alignment fixed where it reads better (gameplay/layout.css), and a kit tab of the shared elements (#kit)"
    status: completed
  - id: second-review-round
    content: "Owner's second review (2026-11-30): more motion, icons and colour coding, less wording, more compact; the scanner's gauge, trace and vial redrawn from scratch; the radial as the specimen's petal wheel"
    status: completed
  - id: third-review-round
    content: "Owner's third review (2026-11-30): the radial as the plain #radial specimen with nothing behind the hub item; the intent module as icons only; the gameplay page's screens as its own tabs, each with its port status"
    status: completed
  - id: owner-review
    content: "Owner reviews the redraws and settles the open questions; a row moves to 'approved' in GAMEPLAY_SURFACES"
    status: pending
  - id: port-shared
    content: "Phase 2: gameplay tokens into ui-tokens.uss, Disket Mono Bold / Kode Mono on the gameplay stylesheets, machine tokens replaced by the shared ones; the colours set from C# moved into USS classes"
    status: pending
  - id: port-machines
    content: "Phase 2: port the machine shell, parts and panels"
    status: pending
  - id: port-hud
    content: "Phase 2: port the HUD, storage, examine, the other overlays and the bug report dialog"
    status: pending
  - id: port-radial
    content: "Phase 2: the in-game radial menu becomes the petal wheel (owner confirmed 2026-11-30, to be done later)"
    status: pending
  - id: in-game-captures
    content: "Phase 2: capture each ported surface into references/in-game/gameplay/ (the cards' third image) and mark it ported, then verified"
    status: pending
  - id: docs-sync
    content: "Phase 2: update-system-docs (ui-shell, machine-interface, inventory, examine, interactions-runtime, chat-audio-screens, rounds-lobby)"
    status: pending
isProject: false
---

# Gameplay UI restyle

Follows [main-menu-restyle](main-menu-restyle.plan.md) and [lobby-restyle](lobby-restyle.plan.md): the bible first, then a USS port that keeps behaviour. The [UI bible's gameplay tab](assets/ui-bible/index.html#gameplay) is the tracker; per-surface status lives there (`GAMEPLAY_SURFACES` in `bible.js`) and nowhere else.

## Starting state

The in-round UI is UI Toolkit but has not been through the bible. Maps: [ui-shell](../architecture/systems/ui-shell.md), [machine-interface](../architecture/systems/machine-interface.md), [inventory](../architecture/systems/inventory.md), [interactions-runtime](../architecture/systems/interactions-runtime.md), [examine](../architecture/systems/examine.md), [chat-audio-screens](../architecture/systems/chat-audio-screens.md), [rounds-lobby](../architecture/systems/rounds-lobby.md) (round end).

- Machine panels, the main HUD and storage panels each own a `UIDocument`; examine, radial, armed, throw, progress ring, speech, comms feed, respawn, round end, construction label and bug report attach to the UiShell.
- Every panel is constant physical size at 96 dpi: 1 USS px is 1 screen px at UI Scale 1, so the gameplay UI is drawn at 1 : 1 on a 1920 x 1080 frame, unlike the menu and lobby (which `UiReferenceScale` lays out at 1200 x 675).
- Two local palettes: `ss3d-tokens.uss` (HUD, overlays) and the machines' `diegetic-tokens.uss`. Fonts are Liberation Sans, Gurajada, Spessman, OdeToIdleGaming and SquareDeal.
- The bible already has old-build specimens for the slot, strip, equipment grid, storage panel, pile picker, search sheet and radial menu.

## Phase 1: the bible redraw (done, awaiting the owner’s review)

**Scope is the bible only.** No USS, UXML or C# changes. Redesigns are out of scope: where the style seems to need a different structure it is recorded as an open question and not made. Since the owner's first review (2026-11-30), padding and alignment may change where that reads better, and containers are near-solid.

**How a surface is drawn.**

1. In Play Mode each state is captured (the "old" image) and its live visual tree dumped to `ui-bible/gameplay/` (element types, names, classes, text, inline styles, sprites).
2. `ui-bible/gameplay/uss2css.py` converts the shipped USS to CSS, layout declarations only (sizes, spacing, flex, positions, and the 50 % radii that are shapes), scoped per stylesheet set. Colours, backgrounds, other radii and fonts are dropped.
3. `ui-bible/gameplay/skin.css` is the new look on the shipped class names, built on `tokens.css`; `ui-bible/gameplay/layout.css` is the spacing and alignment changed from the shipped layout.
4. Since the second review: `dress.js` / `dress.css` change wording, add icons and category colour and merge a few rows; `widgets.js` / `widgets.css` draw the scanner's vitals from scratch and the radial wheel (since the third review, a copy of the `#radial` specimen); `motion.css` animates. The port copies the stylesheets into the shipped USS and makes the rest in UXML and C#.

So each card starts from the shipped tree, and every difference from it is a line in one of those files or comes from type (the new faces are wider or narrower, with their own line boxes). The kit tab (`#kit`) copies each shared element from the drawn surfaces.

The Editor scripts that took the captures and dumps were one-off and are not in the repo. The bug report images come from its editor preview window, whose grab encodes colour twice; each was decoded once.

**Shipped bugs found while capturing, not fixed in game.**

- `PanelSection` adds its own tree to its content container, so every `ss3d:PanelSection` section draws empty (ID console, component preview). The cards show it both ways.
- `PressureFlowReadout` adds the pipe node’s two class names as one string, so the node gets no style (vent, pump). The redraw shows it fixed.
- Machine panels draw their vertical scrollbar under the scroll view’s bottom-left corner. The redraw puts it on the right (`layout.css`).
- The gas meter’s chassis reads “NO PWR” when the line is over pressure or contaminated (`MeterInterfaceBinder` sets the power light from the scenario). Drawn as shipped.

## Phase 2: the in-game port (pending)

After the owner approves the cards. Per surface: rewrite its USS from the redraw's stylesheets, make `dress.js`'s changes in UXML and C# (icons as elements, the radial's new layout, the scanner's painters), write the motion with UiMotion and transitions with a reduced-motion setting, give labels explicit heights where the font asset's line box differs (UI Toolkit sizes them from the font), replace what USS can't say (`web-only` lines, `:last-child`, `:has`), move colours set in C# into classes, capture it in game, mark it ported then verified. Details are written when Phase 1 is approved.

**Radial menu.** The owner confirmed (2026-11-30) that the in-game radial is to change to the bible’s petal wheel, later, in the simpler form of the [radial menu](assets/ui-bible/index.html#radial) specimen (`.radial-interaction-menu` in `components.css`; `widgets.js` draws the gameplay card’s copy): a 290 px black ring in place of the shipped 240 px menu of round 52 px buttons, icon over name for each verb, a white wedge that follows the pointer, and the held item in the see-through hub. The shipped close button and the badge on verbs that arm the cursor or combine with the held item go; the hub still closes the menu. It lands in `RadialInteractionMenuView.cs`, `RadialInteractionPetal.cs` and `RadialInteractionMenu.uss`.

## Out of scope

Redesigns; the condemned uGUI (in-game console, screen effects debug, gamemode objectives panel), the F1 menu and dev windows and the FPS counter; the main menu, lobby, character window and map editor (already ported).

> Code paths: Assets/Scripts/SS3D/Systems/Paper/, Assets/Scripts/SS3D/Systems/Bureaucracy/, Assets/Content/WorldObjects/Items/Functional/Generic/Paper/ and /Stamps/, Assets/Art/Font/Fonts/Paper/, Assets/Art/Textures/Items/Paper/Stamps/
> Entry points: NetworkedCanvas, Paper (Read / Write, Crumple, Fold, Put together), PaperForm, PaperStack, PaperEditorController, PaperPrefabSetup.SetupAll (editor recipe), Photocopier, BlankForms, HandLabeler, NameLabelSubSystem
> Status: partial
> Verified: cd2155173 — 2026-12-31

# Paper and networked canvases

## Overview

Paper is an editable two-sided image. A **writing utensil** (`WritingUtensil`: pens and the fifteen rubber stamps
now, a borg's built-in writer later) decides what you can do to it: type text in your handwriting, draw freehand, draw
straight lines (all a borg gets) or stamp. Click paper with a pen, or use held paper while the other hand holds one,
to open the **page window**; with nothing to write with, the same window opens read-only. Turn over flips the sheet
(with a short turning animation). **Done** (or Escape) saves every side's edits in one commit and closes the window
once the server takes them; a refusal keeps the window open with the reason and a Discard button. Plan and open phases: [paper plan](../../plans/paper.plan.md). Design: [paper.md](../../design/paper.md).

**A page is edits, not pixels.** `NetworkedCanvas` holds each side as an ordered list of `CanvasOp`s (text box,
stroke, line, stamp), packed into a versioned blob (`CanvasSerializer`) in one `SyncList<byte[]>` entry per side.
Observers and late joiners get the page with the object, and every client draws it itself. A full side is about
20 KB. Photos will reuse the canvas with an image op.

**Editing is a server session.** The Read/Write interaction calls `ServerOpenEditor(hand, utensil)`, which records
the session for that connection (the hand, the utensil, the writer's handwriting) and opens the window through a
TargetRpc. Confirm sends only the new edits (`CmdCommit`). The server keeps only what `CanvasEditRules` allows:
- the utensil sets ink, widths, text size and the stamp;
- the writer's handwriting sets the font (`Handwriting.ServerFor`, rolled once per mind from `PaperSettings`);
- coordinates are clamped to the page;
- edits the utensil can't make refuse the whole Confirm.

**Handwriting.** `PaperSettings` (Project Settings › SS3D › Assets › Paper, preloaded) lists the fonts by stable id
with base weights. Its role rules multiply a font's weight or force a font:
- Engineers are 4× likelier to get Rock Salt.
- About half of Doctors get Redacted Script, the unreadable scrawl.
- Silicons always get Courier Prime.
- The ornate hands are rare.

The handwriting and print fonts are third-party (OFL / Apache 2.0), with their licenses beside each font. F-01 and
F-02, the Nanotrasen script on printed forms, are Eiko's own (FontStruct, shipped by their author's choice).
`Fonts/Paper/README.md` lists them all.

**Ink comes from Palette05.** A utensil names a palette cell; `PaperPrefabSetup` bakes the colour into the prefab,
and `PaperCanvasTests` keeps the two in step.

**Stamps.** A stamp utensil only stamps. **A click with a stamp stamps at once** (`QuickStampInteraction` →
`NetworkedCanvas.ServerQuickStamp`): no window, the mark lands somewhere on the front at a slight random angle, or
inside a form's stamp area (`ServerSetStampArea`; a packing slip sets its "STAMP HERE" box). It goes through the same
rules, rate limit and flags as the window. "Place stamp" in the radial menu opens the page window to place it by hand. Its mark is Eiko's white stamp art (`Assets/Art/Textures/Items/Paper/Stamps`)
tinted with the stamp's ink, faded a little and turned with the scroll wheel; a stamp without art falls back to a box
around its word. A stamp can set a **flag** on the document (`approved`, `denied`, each head's own, `received` for the
generic one): `NetworkedCanvas.HasFlag`, a server-written `SyncHashSet` of flag names. Who stamped stays on the
server (`ServerTryGetStamper`), never sent to clients. Flags can't be cleared. Cargo slips read them. Examine (`StampExamine`) says what a flat sheet is stamped from any
distance ("It's stamped APPROVED and CAPTAIN."), never who stamped it (a stamp can be stolen); a bundle does the same
for its top sheet.

**Shapes.** `PaperForm` keeps one NetworkObject with a child per shape (Flat, Crumpled, Plane from the SS3D-Art
PaperCrafts blend), a server `SyncVar`, and per-shape collider and grip. Only a flat sheet reads, writes or bundles;
the writing survives every shape. Smoothing a ball out leaves the sheet `Wrinkled` (a slightly greyer page).

**Holding.** A flat sheet and a bundle are held in the Pinch (the thumb and index brought together, see
[entities](entities.md)), upright like a page being read: long edges vertical, held by the middle of a long edge (the right hand holds the right edge, the left hand the left), square to the body, the page reaching straight across it and the written face straight back at the holder
(`PaperForm.FlatGripPosition`). Each carries an `ItemHoldStyle`; `PaperForm` sets it to Pinch while flat and back
to Auto (by size) when crumpled or folded, since a ball or a plane would go through the fingers. The hand re-reads
an item's own hold when it changes (`HumanoidHoldPoses`).

**Throwing.** `IThrowFlightModifier` (in `ThrowRules.cs`) changes an item's range, flight time and the share of gravity
its flight is planned with; the throw's range and the server launch both read it (`ThrowFlight.For`). The item cancels
the rest of gravity itself while airborne. A flat sheet: range ×0.15, slow, floaty and wobbling. A plane: ×1.3 with its
nose kept along its flight. A ball and a bundle throw like anything light (a bundle ×0.3).

**Stacks.** `PaperStack` keeps real sheets in a hidden `AttachedContainer` (top last), so every page keeps its writing:
- **Paper bundle:** a flat sheet in hand used on another flat sheet ("Put together"). It shows its top page, takes
  more sheets on top, and lets you read or write on the top sheet where it lies. Taking the top sheet off a two-sheet
  bundle turns it back into the last sheet (in the hand that held it, or where it lay).
- **Paper bin:** the SS3D-Art tray. It fills itself with 15 blank sheets when spawned (its container's
  `_saveContents` is off, so a map save doesn't keep them on top of the refill), hands one to an empty hand, and
  takes sheets back. A bundle's sheets are saved.

**Stuck-on paper.** A `PaperMount` is one place a flat sheet hangs on a surface: a one-slot `AttachedContainer`
with a display point turned so the sheet lies flat, front out, top up (so it networks, freezes and saves like
anything stored). `PaperMounts` on the object's root offers "Stick paper on" (a flat sheet in hand) and "Take paper
off" (empty hand) for the mount facing you, both at priority 65. Sticking on beats opening a door (30).
Taking off is radial-menu only on a door, so a click still opens and closes it with a note on; a crate sets
`_clickTakesOff` (`EnsureMounts(..., clickTakesOff: true)` in `SupplyCrateSetup`), so a click tears its slip off
first, and sticking it back on is radial-menu only there, so a click with the slip in hand opens the crate. Every
placeable door has one on each face (against the middle seam of the leaf on your left as you face it, halfway up: `NoteFront` on the left leaf,
`NoteBack` on the right; the
external airlock's ride its sinking bone), added by `PaperPrefabSetup.SetupDoorMounts`; rerun it after the door
recipes (`AirlockSkinSetup`, `ExternalAirlockSetup`) rebuild the doors. A supply crate's packing slip is taped to its
front ([cargo](cargo.md)). Examine says "There's a note stuck to it." (or "paperwork" on a crate). "Read note" (or "Read paperwork") in the radial menu
opens the sheet read-only where it hangs; it's menu-only, so a plain click still opens the door or tears a crate's slip off. A stuck-on
sheet can only be read or taken off (`PaperMount.IsStuckOn`): crumple, fold, put together and quick stamp refuse it,
a pen opens it to read (`Paper.UtensilFor`), and the server holds the same line (`ServerOpenEditor` drops the
utensil, `ServerQuickStamp` and a commit refuse) so a client can't write on it.

**A parcel's note** ([disposal](disposal.md)) is a mount marked `OnParcel`, on parcel items and on the wrapping of a
crate, locker or canister (`PaperPrefabSetup.EnsureParcelMount`, which `EnsureMounts` leaves in place). It is used
only while there is a parcel, takes one sheet that can't be taken off by hand, and gives it back on unwrapping
(`PaperMounts.ServerRemoveParcelNote`). The sheet is a target of its own, like any stuck-on sheet: a click reads it
(a stuck sheet's Read ranks just above Drop, so it reads with something in hand too), and the parcel is clicked on the
paper round it, which `ParcelShape.NoteScale` leaves.

**Printed forms.** The server can print onto a sheet with `NetworkedCanvas.ServerPrint` (no utensil, trusted ops).
The first form is cargo's **packing slip** (`PackingSlip.Build`, packed into every supply crate): a dark header band
with "NANOTRASEN SUPPLY" in Eiko's F-01 script, the order details, a checklist of the contents (seven rows; more are
summed up), a ruled notes area when there's room, instructions, a signature line, a box to stamp in
(`PackingSlip.StampBox`) and F-02 fine print. Real text is Courier Prime; F-01 and F-02 (font ids 10 and 11, weight 0)
are decoration and never anyone's handwriting. `NetworkedCanvas.ServerFlagSet` tells listeners when a stamp first
sets a flag. The server also remembers who wrote or drew on a page (`ServerHasWriter`; not stamps), never sent to
clients or shown: cargo uses it to see whether the orderer signed for a delivery.

**Edit log, for admins.** Every change to a page is logged on the server (`CanvasEditLog`, `NetworkedCanvas.ServerLog`):
the time, the player's account and character, and what they did ("wrote a text box and drew 3 lines on the front",
"quick stamped APPROVED on the front", "printed a form", "loaded from the map"), up to 100 lines a page for the
round. Never sent to clients or shown in game: players stay anonymous to each other. Admins read it with the
`paperlog` console command, for the paper in their hands or the written page nearest them (a door note, a crate's
slip), which is how a note on a door can be traced to its writer.

**Map saves keep the writing.** `NetworkedCanvas` is an `IPersistentSetup` (`NetworkedCanvas.Setup.cs`): a written
page saves every side's edits and its flags (not who made them), and loads back with a "loaded from the map" log
line. A blank page saves nothing. A mapper's door note, or a pre-filled form, survives a save.

## The photocopier and the hand labeler

Both live in `Assets/Scripts/SS3D/Systems/Bureaucracy/`. Nothing else under `Systems/` may use that folder (`SystemsFolderCycleTests`), so what others need sits outside it: names in `Inventory/Items/NameLabelSubSystem.cs`, the stock a machine drops in `Inventory/Containers/IMachineStock.cs`.

- **`Photocopier`** ([design §9](../../design/paper.md)): two one-item slots (tray and toner), a synced sheet count and a server coroutine that makes one sheet at a time. A copy is a new `Paper` printed with the original's edits in greys (`BlankForms.Photocopy`), title and stamp flags included. Paying and scrapping happen once, in `Settle`. Its stock-part grades set speed, capacity and ink.
- **`BlankForms`**: /tg/'s `strings/blanks` as `Resources/BlankForms.json`, laid out into edits. What is to be filled in is a printed line, not characters, so the 2,000-character limit stays free for the player. `NetworkedCanvas.ServerPrint` puts it on the sheet.
- **`TonerCartridge`**: a synced charge.
- **`HandLabeler`**: an aimed tool like the [universal scanner](cargo.md). It writes to `NameLabelSubSystem`, a synced dictionary on the `NetworkSystemsHub` by object id, so any networked object can carry a label with no component of its own. `Item.Name` and `ExamineContentResolver` add it; `Item.PlainName` leaves it out.
- Windows: `PhotocopierInterfaceController` and `HandLabelerInterfaceController` ([machine-interface](machine-interface.md)).
- Recipes: `Systems/Bureaucracy/Editor/PhotocopierSetup.cs` and `HandLabelerSetup.cs`, each with a `SetupAll`; `NameLabelHubRecipe` adds the label system to the hub. The toner cartridge and the label roll borrow the megacell's and toilet paper's models until they have their own.

## Guard rails

- **Server (`CanvasLimits`, `CanvasRateLimiter`, `NetworkedCanvas.CmdCommit`):**
  - an open, unexpired session is required;
  - the writer must still hold the utensil, with the page within 2 m of the writing arm's shoulder (`Hand.ReachOrigin`);
  - each connection has a token bucket: 4 Confirms back to back, then one every 3 s;
  - each canvas has a 0.5 s floor between accepted edits;
  - a draft is capped at 16 KB and 32 edits;
  - a side is capped at 2,000 characters, 96 edits, 4,096 points, 16 stamps and 48 KB;
  - the unpacker never allocates past the bytes it was given.
- **Client (`PaperSurface`, `CanvasBaker`, `CanvasTexturePool`; the surface is off on a dedicated server):**
  - a side is redrawn only after it changes;
  - it's redrawn only while its renderer is on screen within 12 m;
  - checks run four times a second;
  - one side is drawn per frame, through one shared offscreen panel;
  - blank sides take no texture;
  - about 48 side textures live; the least recently seen that's off screen is freed and redrawn on sight. A page on
    screen is never freed: with more than 48 in view the pool grows instead of flickering.
  - The server never draws.

## Start here

- `Assets/Scripts/SS3D/Systems/Paper/NetworkedCanvas.cs`: sides, sessions, `CmdCommit` and its checks
- `CanvasOp.cs`, `CanvasSerializer.cs`, `CanvasEditRules.cs`, `CanvasLimits.cs`, `CanvasRateLimiter.cs`: data and rules
  (pure, EditMode-tested)
- `CanvasVisuals.cs`: UI Toolkit elements for edits, shared by the baker and the window
- `CanvasBaker.cs`, `CanvasTexturePool.cs`, `PaperSurface.cs`: client drawing onto the item
- `PaperEditorView.cs`, `PaperEditorController.cs`: the page window (UI shell Diegetic layer, under a flashbang's white; `InputContext.MachineUI`)
- `Clipboard.cs`: a clipboard's pen slot, beside a `PaperStack` with `_isClipboard` set that keeps its papers (`PaperStack.Turn` brings the bottom one up)
- `Paper.cs`, `PaperForm.cs`, `PaperStack.cs`, `WritingUtensil.cs`, `Handwriting.cs`, `PaperSettings.cs`, `PaperFonts.cs`
- `Assets/Scripts/SS3D/Systems/Inventory/Containers/Editor/PaperPrefabSetup.cs`: settings asset (fonts, stamps), pens
  and stamps (SS3D-Art blends via `Tools/export_item_meshes.py`), the sheet with its shapes, the bundle and the bin
- Tests: `Tests/EditMode/PaperCanvasTests.cs` and `BureaucracyTests.cs`, `Tests/PlayMode/Scenarios/PaperScenarios.cs` and `BureaucracyScenarios.cs`

## Pitfalls

- **Rounded clips draw a solid block.** A UI Toolkit element with `overflow: hidden` and a border radius clips
  through the stencil. In the UI shell's panel that mask draws as a solid white rectangle over everything inside it.
  The page window's frame clips square for this reason. A clipping, scaled page inside another clip can also lose
  its contents, so `CanvasVisuals.CreatePage(clip: false)` inside the window. (2026-11-29)
- **Don't trust client ink.** Colour, size, width, stamp and font in a client's draft are ignored: the server fills
  them from the session's utensil and the writer. Never read them from the RPC.
- **Close and reopen from the server in the same tick.** A `CloseEditor` ServerRpc that arrives after a direct
  `ServerOpenEditor` ends the new session. A real client's messages arrive in order; tests that call both must not
  interleave them.
- **Font and stamp ids are stored in pages.** Never renumber a `PaperSettings` font or stamp id.
- **Icon clones run `Awake`.** `Item.GenerateIcon` instantiates the item to render it. A component whose `Awake`
  applies state and raises inventory events (a content change) recurses until the stack overflows, and one that
  forces a default shape draws the wrong icon. `PaperForm.Awake` does neither; the prefab starts flat. (2026-11-30)
- **Container adds and removes land a tick later.** `AttachedContainer` parents and frees items in its sync
  callbacks. A stack that despawns right after letting its last sheet go can take the sheet with it when a late
  "added" re-parents it, so `PaperStack` waits a moment before despawning. (2026-11-30)
- **Spawn sheets and bundles from prefab references.** Item ids are asset GUIDs, not names, so `Paper` and
  `PaperStack` hold the bundle and sheet prefabs.

## Not yet

- The photocopier copies single sheets: no bundles, photos or people. Labels aren't saved with maps.
- Folders (SS3D-Art has them), borgs with their
  straight-line writer, photos: see the plan's phases. Stamp art for lawyers, security officers and detectives exists
  (`Lawstuff`, `Sec4`, `sec`) with no stamp model yet.
- Paper planes don't hit eyes (D5) and there is no "crumpled paper" item name: examine adds a line instead.
- Written pages save with the map (setup), not with round snapshots: those don't exist yet (`persistence.md`).

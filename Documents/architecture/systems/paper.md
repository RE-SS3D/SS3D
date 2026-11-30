> Code paths: Assets/Scripts/SS3D/Systems/Paper/, Assets/Content/WorldObjects/Items/Functional/Generic/Paper/, Assets/Art/Font/Fonts/Paper/
> Entry points: NetworkedCanvas, Paper (Read / Write), PaperEditorController, PaperPrefabSetup.SetupAll (editor recipe)
> Status: partial
> Verified: ad6ee0290 — 2026-11-29

# Paper and networked canvases

## Overview

Paper is an editable two-sided image. A **writing utensil** (`WritingUtensil`: a pen now, stamps and a borg's built-in
writer later) decides what you can do to it: type text in your handwriting, draw freehand, draw straight lines (all a
borg gets) or stamp. Click paper with a pen, or use held paper while the other hand holds one, to open the **page
window**; with nothing to write with, the same window opens read-only. Confirm bakes your edits onto that side; Flip
turns the page over. Plan and open phases: [paper plan](../../plans/paper.plan.md). There is no design doc; the plan
carries the owner's spec.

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

The fonts are third-party (OFL / Apache 2.0); licenses sit beside each font, and `Fonts/Paper/README.md` lists them.

**Ink comes from Palette05.** A utensil names a palette cell; `PaperPrefabSetup` bakes the colour into the prefab,
and `PaperCanvasTests` keeps the two in step.

## Guard rails

- **Server (`CanvasLimits`, `CanvasRateLimiter`, `NetworkedCanvas.CmdCommit`):**
  - an open, unexpired session is required;
  - the writer must still hold the utensil, with the page within 2 m;
  - each connection has a token bucket: 4 Confirms back to back, then one every 3 s;
  - each canvas has a 0.5 s floor between accepted edits;
  - a draft is capped at 16 KB and 32 edits;
  - a side is capped at 2,000 characters, 96 edits, 4,096 points, 16 stamps and 48 KB;
  - the unpacker never allocates past the bytes it was given.
- **Client (`PaperSurface`, `CanvasBaker`, `CanvasTexturePool`):**
  - a side is redrawn only after it changes;
  - it's redrawn only while its renderer is on screen within 12 m;
  - checks run four times a second;
  - one side is drawn per frame, through one shared offscreen panel;
  - blank sides take no texture;
  - at most 48 side textures live; the least recently seen is freed and redrawn on sight.
  - The server never draws.

## Start here

- `Assets/Scripts/SS3D/Systems/Paper/NetworkedCanvas.cs`: sides, sessions, `CmdCommit` and its checks
- `CanvasOp.cs`, `CanvasSerializer.cs`, `CanvasEditRules.cs`, `CanvasLimits.cs`, `CanvasRateLimiter.cs`: data and rules
  (pure, EditMode-tested)
- `CanvasVisuals.cs`: UI Toolkit elements for edits, shared by the baker and the window
- `CanvasBaker.cs`, `CanvasTexturePool.cs`, `PaperSurface.cs`: client drawing onto the item
- `PaperEditorView.cs`, `PaperEditorController.cs`: the page window (UI shell Modal layer, `InputContext.MachineUI`)
- `Paper.cs`, `WritingUtensil.cs`, `Handwriting.cs`, `PaperSettings.cs`, `PaperFonts.cs`
- `Assets/Scripts/SS3D/Systems/Inventory/Containers/Editor/PaperPrefabSetup.cs`: settings asset, pens (SS3D-Art Pens
  blend via `Tools/export_item_meshes.py`) and the paper sheet
- Tests: `Tests/EditMode/PaperCanvasTests.cs`, `Tests/PlayMode/Scenarios/PaperScenarios.cs`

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

## Not yet

- Stamps and flags (cargo packing slips), crumple / paper plane / stacking and the throw range per form, clipboards
  and paper bins, borgs with their straight-line writer, photos: see the plan's phases.
- No save of written pages: round snapshots don't exist yet (`persistence.md`).

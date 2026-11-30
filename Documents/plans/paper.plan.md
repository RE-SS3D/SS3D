---
name: Paper
overview: "Paper as an editable two-sided image. Writing utensils place text in the writer's handwriting, draw, or stamp. A confirmed edit is baked onto that side. Paper can be flipped, crumpled, folded into a plane, or stacked. Built on a generic networked canvas that camera photos will reuse."
todos:
  - id: p1-canvas-core
    content: "Canvas core: CanvasDocument (sides, ordered ops, flags), the packed wire and save format, the server's edit rules, and NetworkedCanvas (a SyncVar blob per side plus a ServerRpc for edits). EditMode tests cover round-trips and limits."
    status: completed
  - id: p1-rasterizer
    content: "CanvasRasterizer: an offscreen UI Toolkit panel renders a side's ops (text, strokes, lines, stamps) into a RenderTexture. The edit window and the paper's material both use it."
    status: completed
  - id: p2-handwriting
    content: "Handwriting trait: a HandwritingTable asset (base odds per font, per-role multipliers or forced fonts). The handwriting is rolled at spawn, stored on the character, and used for every text op that character makes."
    status: completed
  - id: p2-utensils
    content: "WritingUtensil item extension: ink colour (a Palette05 cell), stroke width, text size, and modes (text, freehand, straight line, stamp). It also sets the stamp image and flag. Pens and stamps become prefabs."
    status: completed
  - id: p2-edit-ui
    content: "Paper edit window. It opens on Use with a utensil; the default text box fills the page inside the margins, and you can drag out a new box. Draw, place stamps, flip sides, then Confirm to bake or Cancel."
    status: completed
  - id: p3-stamps-flags
    content: "Stamps: draw-only utensils that place their image and set a named flag on the document (for example Approved or Denied, plus who stamped it). Cargo will read these on packing slips."
    status: completed
  - id: p4-forms-throw
    content: "Paper forms: flat, crumpled, or plane on one NetworkObject (child visuals). Adds a throw-range modifier: flat paper barely leaves the hand, a ball flies normally, a plane glides."
    status: completed
  - id: p4-stacking
    content: "Stacking: blank sheets come from a paper bin (the SS3D-Art tray, 15 sheets), and sheets put together make a paper bundle (ordered sheets, top sheet shown, take from the top). See D3."
    status: completed
  - id: p5-art
    content: "Import Paper, Pens, Stamps (with Approve, Deny and department stamp textures) and Clipboard from SS3D-Art, with size and weight rows, collision audio and map-editor catalog entries."
    status: pending
  - id: p6-cargo-slips
    content: "After the cargo first pass merges, each supply crate spawns a packing slip. Done as the /tg/ manifest loop: some slips are wrong on purpose; stamp APPROVED or DENIED and hand it in at the cargo console for credits (a bonus when the orderer signed it, a penalty for a bad stamp job)."
    status: completed
  - id: p7-photos
    content: "Later: camera photos on the same canvas core (an Image op carrying JPEG bytes on the front, and writing on the back)."
    status: pending
  - id: docs
    content: "Add a paper system map, register it in INDEX, and note the canvas in rendering and networking. Add the inventory and throwing pitfalls."
    status: pending
isProject: false
---

# Paper

Eiko's design, 2026-11-29. There is no design doc in `Documents/design/` for paper; this plan carries the spec, and
the owner may write a design doc from it later. The image model is Eiko's own; tg was checked for everything around
it (ideas only, tg is AGPL).

## The spec, as given

- **Paper is effectively an image.** Each sheet has two sides. The utensil you hold decides what you can do to the
  image: place text, draw, or stamp.
- **Text:** draw a box and type. You start with a standard box that fills the page inside proper margins.
- **Handwriting** is random per character, with odds you can define and adjust per role:
  - Borgs always get Courier Prime.
  - Doctors have a high chance of the illegible Redacted Script; everyone else has a very low chance.
  - The ornate fonts are generally unlikely.
  - Engineers are more likely to get Rock Salt.
- **Utensils** set the brush colour and size, derived from **Palette05**.
- **Stamps** are utensils that can't write, only draw (stamp). A stamp can set a flag on what it stamps, which cargo
  packing slips will use: you confirm a slip by stamping it.
- **Confirm** bakes your typing and drawing onto that side. You can flip the page and edit the other side.
- **Paper can be** crumpled, folded into a paper airplane, or stacked. A flat sheet thrown (not crumpled, not a
  plane) barely goes anywhere.
- **The canvas is generic**, so other editable and networked textures (camera photos first) can use it.
- **Borgs** can only draw with a straight-line tool.

## What exists today (2026-11-29)

None of the pieces exist yet. There is no paper, pen or stamp prefab. Nothing renders text to a texture, no
texture is sent over the network, and there is no per-character random trait. Notes on what does exist:

- **Palette05** (`Assets/Art/Textures/World/Palette05.png`, 16×16) has no named colours. Cells are addressed as
  (column, row from the top). Only `SurfacePipePaintSetup` names a few cells.
- **Roles:** `RoleSubSystem` holds roles on the server, and `IDCard.RoleName` is a SyncVar. There are no borgs in
  play: `EngineeringBorg.prefab` exists, but nothing spawns it.
- **Character state:** `Human._appearance` (a `CharacterAppearance` SyncVar applied in `EntitySubSystem.SpawnPlayer`)
  is the pattern for state set at spawn.
- **Large payloads:** FishNet splits big messages onto the reliable channel. There is no compression, and nothing
  sends textures except the bug report's JPEG upload. Late joiners get state through SyncVars or buffered RPCs.
- **Saving:** `IPersistentSetup` saves authored item setup as JSON; round snapshots don't exist yet.
- **Throwing:** range depends only on weight (`ThrowRules.MaxRange`). There is no per-item modifier.
- **Changing an item's look:** one NetworkObject with child visuals (the clothing pattern). `inventory.md` forbids a
  second NetworkObject for an alternate form.
- **Machine interfaces** only send bool, float and int controls to the server, so text and strokes need their own
  ServerRpc.
- **Art** waiting in SS3D-Art: Paper, Pens, Stamps (Approve, Deny, departments), Clipboard, Folders, the camera and
  the photocopier.
- **Fonts:** in `Assets/Art/Font/Fonts/Paper/` (README lists licenses): eight hands, plus Redacted Script for the
  doctor and Courier Prime for borgs.

## Architecture

### 1. Canvas core (generic: paper now, photos later)

**`CanvasDocument`** is plain data: N sides, each an ordered list of **ops**, plus a small set of **flags**.

| Op | Holds | Notes |
|---|---|---|
| `Text` | rect, string, font id, colour, size | The font is the writer's handwriting, set by the server. |
| `Stroke` | points (quantized to the page), colour, width | Freehand. |
| `Line` | two points, colour, width | Borgs only get this one. |
| `Stamp` | stamp id, centre, rotation | Uses the stamp's image. |
| `Image` | JPEG bytes, rect | For photos later; paper won't use it. |

- **Flags** are named values with who set them, for example `stamp.approved = "Jane Doe"`. A stamp sets them, and
  gameplay reads them (cargo slips).
- **Ops are kept, not pixels.** Every client draws the same ops into its own texture. That is what baking means
  here: confirmed ops are permanent and drawn into the side's texture. A page stays a few KB instead of a few
  hundred, survives any texture size, and saves easily (see D1).
- **Wire and save format:** each side packs into a versioned byte blob (a header, then the ops).
  - On the network it travels as a **SyncVar per side** on `NetworkedCanvas`, so new observers and late joiners
    get the page with the object.
  - An edit is one **ServerRpc** carrying only the new ops (the draft). The server checks it, appends it and
    republishes the side.
  - Bumps `ProtocolVersion`.
- **The server's rules:**
  - The editor must be holding the paper (or have it in reach on a table) and the utensil.
  - Colour, width and size come from the utensil on the server, never from the client.
  - The font comes from the editor's handwriting on the server.
  - Op kinds must be ones the utensil allows.
  - Limits per side: 2,000 characters, 64 ops, 4,096 stroke points and 16 stamps (tunable, tested).

**`CanvasRasterizer`** (client only) draws a side's ops into a `RenderTexture`.
- It uses an offscreen UI Toolkit panel (`PanelSettings.targetTexture`):
  - a `Label` per text box, in the font asset for its font id;
  - a `Painter2D` element for strokes and lines;
  - an `Image` per stamp, rotated.
- The same visual tree is the live page in the edit window, so what you see while writing is what gets baked.
- Rendered on change, then left as a static texture on the paper's material (one per side).

### 2. Handwriting

- **`HandwritingTable`** (a ScriptableObject, in Project Settings › SS3D like `DepartmentColors`):
  - every hand with a base weight;
  - per-role rules that multiply weights or **force** a hand (borg: Courier Prime only);
  - a `silicon` rule ready for when borgs are playable.
- **Starting weights,** to tune in the asset:

| Hand | Base weight | Role rules |
|---|---|---|
| Caveat | 20 | |
| Indie Flower | 18 | |
| Reenie Beanie | 18 | |
| Rock Salt | 10 | Engineer ×4 |
| Cedarville Cursive | 12 | |
| Qwitcher Grypen | 4 (ornate) | |
| Water Brush | 4 (ornate) | |
| Cherish | 3 (ornate) | |
| Redacted Script | 0.5 | Doctor ×80, about 1 in 2 doctors |
| Courier Prime | 0 | Forced for silicons; no one else gets it |

- **Rolled once on the server at spawn,** after the role is known, using the round seed and the character. It's
  stored as a SyncVar beside `_appearance`, so it holds for the round and every client sees the same hand.
- Shown on the character's examine-self page ("Your handwriting is neat / scrawled / unreadable").

### 3. Writing utensils

**`WritingUtensil`** (an item extension, `IInteractionSourceExtension`) has:
- **Ink:** a Palette05 cell (column, row). An editor recipe reads the PNG and bakes the `Color32`, and a test checks
  that they match.
- **Stroke width and text size.**
- **Allowed modes:** Text, Freehand, Line, Stamp.
- **For stamps:** the stamp texture and the flag it sets.

**First set:**

| Utensil | Ink (Palette05 cell) | Modes |
|---|---|---|
| Black pen | (1,0) #131314 | text, freehand |
| Blue pen | (6,7) #39579d | text, freehand |
| Red pen | (4,3) #8d3131 | text, freehand |
| Marker | (2,0) #353538, wide | text (large), freehand |
| Approved stamp | green (10,8) | stamp; sets `approved` |
| Denied stamp | red (4,3) | stamp; sets `denied` |
| Department stamps | from the stamp textures | stamp |

A borg's built-in writer is Line mode only, with Courier Prime for text. There's no borg to give it to yet, so it's
covered by a test.

### 4. Edit window

- **Opening:** Use with a utensil on a held paper, or the paper's radial "Write". UI Toolkit, following the
  machine-interface checklist, but with its own ServerRpc for drafts.
- **The page:** the current side's baked texture, with the draft drawn live on top.
- **Tools follow the utensil:**
  - **Text:** the default box fills the page inside the margins. Drag on the page to make a new box. Typing uses a
    `TextField` under an `InputTextEntryScope`.
  - **Freehand or Line:** drag to draw.
  - **Stamp:** click to place, scroll to rotate.
- **Buttons:**
  - **Undo** steps back through the draft only; baked ink is permanent.
  - **Flip** saves the draft for this side and shows the other.
  - **Confirm** sends the drafts and bakes them.
  - **Cancel** throws the drafts away.
- **Reading** without a utensil opens the same window read-only, with a Flip button.

### 5. Forms, throwing, stacking

- **One NetworkObject, `PaperForm` SyncVar** (Flat, Crumpled, Plane) switching child visuals, as clothing does.
  The document is kept in every form.
  - **Crumple:** radial verb on the paper. Turns it into a ball.
  - **Fold into plane:** radial verb on a flat sheet. Unfold returns the flat sheet.
  - **Smooth out:** radial verb on a ball, if allowed (D4).
  - Writing needs Flat.
- **Throwing:** a new `IThrowRangeModifier` on items, read by `ThrowRules.MaxRange`.
  - Flat: range ×0.15, about 1.5 m, and it flutters down.
  - Crumpled: the normal range for its weight.
  - Plane: ×1.3 with a longer, flatter flight time, so it glides.
  - tg's 2% eye hit is a candidate (D5).
- **Stacking:** see D3.

### 6. Stamps and flags

- Stamping is the Stamp tool in the edit window. Confirm bakes the stamp image and sets the stamp's flag on the
  document, recording who stamped and when.
- Flags can't be cleared (stamps can't be removed, as in tg).
- `CanvasDocument.HasFlag("approved")` is what cargo's packing slip checks.

### 7. Cargo packing slips (after the cargo first pass merges)

- Each delivered crate also spawns a paper **packing slip**. It's printed in Courier Prime by the server (premade
  text ops), with the manifest and "Stamp to confirm receipt".
- Stamping it Approved confirms receipt in the ledger (`CargoLedger` gets a Received step).
- tg's manifest errors and rewards are a later option for the owner.

### 8. Photos (later)

- The camera makes a paper-like item whose front side is one `Image` op (JPEG bytes, so a big payload, which
  FishNet already splits). The back is a normal writable side.
- Same rasterizer and rules. The only addition is a byte cap per image.

## Decisions for the owner

| # | Question | Recommendation |
|---|---|---|
| D1 | Network and save what's written as ops (text, strokes, stamps) or as pixels? | **Ops**: a few KB per page, sharp at any texture size, easy to save and check. Photos add one image op. |
| D2 | Page size and texture? | Shipped: the SS3D-Art sheet's own shape (24.6 × 32.3 cm), 1000 × 1313 page units, drawn 400 × 525 on the world model and at screen size in the window. |
| D3 | "Stacked": what is a stack? | **Blank sheets** use the normal item stack, like tg's paper bin. **Written sheets** dropped on each other make a **paper bundle** (ordered, top sheet visible, take the top). |
| D4 | Can a crumpled ball be smoothed out? | **Yes**, the writing survives and a wrinkle texture is laid over the page. |
| D5 | Paper plane eye hits? | Skip for the first pass. |
| D6 | Erasing? | **None after Confirm**; Undo only works on the draft. |
| D7 | Who can read a page? | Anyone holding it or within reach. Lighting and literacy rules later. |
| D8 | First utensils? | Black, blue and red pens; a marker; Approved and Denied stamps; department stamps as their art lands. |
| D9 | Where does a character keep their handwriting? | A SyncVar on `Human` next to `_appearance`, rolled at spawn, so it's the same for the whole round. |

## Phases

1. **Canvas core and rasterizer,** with EditMode tests (pack round-trip, limits, server checks).
2. **Handwriting, utensils, edit window,** and blank paper plus pens (placeholder meshes until P5).
3. **Stamps and flags.**
4. **Forms, throw modifier, stacking.**
5. **Art import.**
6. **Cargo packing slips,** after the cargo first pass merges.
7. **Photos.**

Phases 1 and 2 are the first PR: you can pick up paper and a pen, write, draw, flip and confirm, and other clients
see it. Each later phase is its own PR.

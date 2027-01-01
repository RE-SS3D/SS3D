# Paper — design document

> Status: active

Gives the crew something to write on. Forms, orders, confessions, threats taped to a door and a doctor's unreadable prescription are a large part of how SS13 tells its stories, and other systems lean on them: cargo's packing slips (`cargo.md` §5) and notes on parcels (`disposal.md`). This doc covers the sheet, what you write with, whose hand it's in, stamps, and what else a sheet of paper can become.

## 1. Design philosophy

**A page is a picture, not a text field.** Whatever you put on a sheet stays where you put it: a paragraph, a sketch, a crooked stamp, a signature at the bottom. In SS13 paper is formatted text; here you write and draw on the page itself, and everyone who looks at it sees the same page. This is the owner's own model. Around it, the game follows /tg/station.

**What you hold decides what you can do.** There is no menu of tools on the page. A pen writes and draws in its own ink, a stamp only stamps, and with nothing to write with you can only read.

**Paper is evidence.** Ink is permanent, a page can change hands, and the handwriting says something about who wrote it. But a page never names its writer. Working out who did is for the players.

## 2. Writing and drawing

- **Two sides.** Every sheet has a front and a back, and both can be written on.
- **Open it** by using a pen on a sheet, or the sheet while the other hand holds a pen. Without one, the same page opens to read.
- **Text.** You start with a text box that fills the page inside its margins, and can draw a smaller one anywhere. Text comes out in your handwriting (§3).
- **Drawing** is freehand with a pen. A cyborg only gets straight lines.
- **Ink** belongs to the pen: black, blue or red.
- **Done makes it permanent.** Until then you can undo. After that nothing on the page can be erased, by you or anyone.
- **A page has a limit.** A side holds a full page of writing, not an endless one.

## 3. Handwriting

**Everyone has a hand.** A character's handwriting is picked at random and stays the same for the whole round, so two notes by the same person look alike, and a note can be matched to other things they wrote.

**The job tilts the odds:**

- About half of all Doctors write an illegible scrawl. Almost nobody else does.
- Engineers are likelier to write in rough capitals.
- Cyborgs and the AI always write in plain typewriter print.
- Ornate hands are rare for everyone.

An unreadable note is meant to be a nuisance. It sends you to find the Doctor and ask.

## 4. Stamps

**A stamp marks a document as something:** approved, denied, received, or seen by a particular head of department. Each has its own picture and colour.

- **One click stamps**, slightly crooked, or inside the box a form has for it. A stamp can also be placed by hand.
- **Stamps can't be removed**, as in /tg/station.
- **Other systems read stamps.** Cargo checks whether a packing slip was approved or denied (`cargo.md` §4).
- **Examining a sheet says what it's stamped with, never who stamped it** (`examine.md`). A stamp is an object and can be stolen, so a Captain's stamp proves that someone had the Captain's stamp.

## 5. What a sheet can become

The writing survives all of these.

- **Crumpled into a ball.** It throws like any small item. Smoothed out again, the page stays wrinkled.
- **Folded into a paper plane**, which glides further than a ball and keeps its nose forward.
- **Flat**, it's hopeless to throw: it flutters down a step away. Only a flat sheet can be read, written on or bundled.
- **A bundle.** Put one sheet on another and they become a stack in order, with the top page showing. Take sheets off the top.
- **A paper bin** holds blank sheets for an office and takes sheets back.
- **Stuck to something.** A flat sheet can be stuck on a door, a supply crate or a parcel. There it can be read by anyone in reach, and written on only after it's taken down. On a door a plain click still opens the door. A parcel's note stays on until the parcel is unwrapped (`disposal.md`).

## 6. Printed forms

The station can print a form: a sheet with its text already on it and a box for a stamp. The first is cargo's **packing slip** (`cargo.md` §5). A printed form is ordinary paper afterwards, so it can be signed, defaced, folded into a plane or lost.

## 7. Who wrote this?

Players get the clues in the world: the handwriting, the ink, the stamps, and who was seen holding a pen. The game doesn't tell them more. **Administrators can see** who made each change to a page, so abusive writing can be traced (`admin-tools.md`).

## 8. Integration notes

| Paper element | Touches |
|---|---|
| Packing slips | `cargo.md` §4–§5 |
| Notes on parcels | `disposal.md` |
| Stamps on examine | `examine.md` |
| Thrown sheets, balls and planes | Throwing (`main-hud.md` §7, `combat.md` §3) |
| A cyborg's writer | `ai-cyborgs.md` §6 |
| Copy charges | Crew accounts (`economy.md`) |
| Labels on names | `examine.md` |

## 9. The photocopier

An office machine that copies a sheet or prints a blank form. It follows /tg/ (`code/modules/paperwork/photocopier.dm`).

- **Copying.** Put a sheet in its tray, set up to 10 copies and press Copy. Each one comes out of the chute on its left side, or at the front when something solid stands there, with the same writing, drawings, stamps and title, front and back, in greys. A copied stamp counts as one on examine, but Cargo takes only the slip it printed (`cargo.md` §5).
- **Forms.** It holds /tg/'s blank forms, sorted by department. Search or pick one and print it, then fill it in by hand.
- **It runs on paper and toner.** It holds 30 sheets, topped up with blank sheets or a paper bin. A full cartridge prints 80 sheets, and prints pale once two fifths are left. A better matter bin holds more paper, a better scanning module works faster and a better micro laser takes less toner.
- **The first copy is free.** Each further one in the same job costs 5 credits, from the account on your ID. If that can't be paid, the whole job is scrapped. An emagged copier charges nobody.
- **Destroying it** leaves its paper, whatever was in the tray and an empty cartridge in a puddle of ink.

Left out: copying a person, photographs or a whole bundle at once.

## 10. The hand labeler

A tool that sticks a name on things (/tg/ `code/modules/paperwork/handlabeler.dm`), so the third crate of steel can say whose it is.

- **Turn it on, type a text, click the thing.** Its name becomes "supply crate (Engineering)" everywhere a name shows, for everyone, and examine says it has a label.
- **Anything can be labelled** but people and animals: items, crates, lockers, machines. A wrapped locker's label is on its paper, and goes with it.
- **It works like Cargo's scanner**: held out and aimed, it shows what a click would do.
- **A roll holds 30 labels.** Changing the text on a labelled thing takes none. A new roll refills it.
- **Turned off, it takes labels off.**
- A text has at most 42 letters, and the name and label together at most 64.

It never says who wrote a label. Labels last until the thing is gone, and aren't saved with a map.

## 11. Later passes

- Folders.

**The clipboard** is in the game, as in /tg/: papers clip on top of each other, in order, and the top one shows and can be read, written on or stamped where it is. Its clip also holds one pen. A pen used on it goes in the clip if that is empty; an empty hand takes the pen out first, then the top sheet. In place of /tg/'s list of papers, **Turn page** in its menu brings the bottom sheet to the top.
- Photographs: a picture on the front, writing on the back.
- A cyborg's built-in writer.

## 12. Out of scope

- Erasing or washing ink off a page.
- Forging someone else's handwriting.
- Reading skill, languages, or light level deciding whether you can read a page.
- A paper plane hurting someone's eyes, which /tg/station has.

# PDA — design document

> Status: draft

One canonical spec for the PDA and the system it runs, which other docs lean on: the ID slot that holds it (`id-access.md` §3) and private messaging (`comms.md` §11). It covers the device, the apps on it and how they get there, and private messaging.

**The apps are /tg/'s, and only the basic ones whose systems the game has** (owner, 2026-12-24): §3 lists them. Another /tg/ app joins when what it shows exists.

## 1. Design philosophy

Main HUD §1 sets the governing rule for this whole project: if the 3D model or the world can carry a piece of information, it should, instead of a panel. The PDA exists because some information can't clear that bar: a conversation, a list of names, a balance. No wound, posture or light says "here's what she wrote ten minutes ago." Rather than let each system that hits this problem invent its own popup, they all become apps on one object.

Three rules fall out of that:

1. **The PDA is the fallback, not the default.** Before something becomes an app, it should already have failed the "can the world carry this" test. A system that could plausibly show its state on the character or in the world belongs there instead. This is why your body's condition is on the vitals column and in self-examine, not in an app.
2. **One system, many apps.** A new reference panel is an app, not its own device and screen. The same system runs on PDAs and on computers, as /tg/station's does (`code/modules/modular_computers`).
3. **An app is something you have, not something everyone has.** What's on your PDA says what your job is, can be added to, and is lost with the device.

**The PDA works as /tg/'s does, with a better interface** (owner, 2026-12-24). Its slots, battery, apps, sizes and numbers are /tg/'s, and a difference in how it works needs a reason stated here. There are four so far: the card alone sets the identity (§2), one app both gets and removes apps (§3), that app copies to and from disks too, and one person at a time works a computer (§3).

## 2. The device

A physical item, worn in the ID slot with your card inside it (`id-access.md` §3); it has no slot of its own.

**It's a real object, not omnipresent access.** The screen opens only for someone holding the PDA or wearing it, and closes when it leaves them. It can be dropped, stolen or handed off. That is deliberate: stealing someone's PDA, and whatever ID is in it, is a real, physical act with real stakes, as it is in SS13.

**Each job has its own PDA**, told apart by its colours, so you can guess someone's job from their hip, and a stolen PDA looks stolen. Only the look and the starting apps (§3) differ: any card fits any PDA.

| PDA | Issued to |
|---|---|
| Standard | Assistant, Civilian |
| Captain, Head of Personnel, Head of Security, Chief Engineer, Chief Medical Officer, Research Director, Quartermaster | That head |
| Security, Warden, Detective | Security Officer; Warden; Detective |
| Engineering, Atmospheric | Engineer; Atmospheric Technician |
| Medical, Chemist, Geneticist, Virologist | Doctor and Paramedic; Chemist; Geneticist; Virologist |
| Science, Roboticist | Scientist; Roboticist |
| Cargo, Miner | Cargo Technician; Miner |
| Bartender, Chef, Botanist, Janitor, Chaplain, Lawyer, Librarian, Clown, Mime | That job |
| Syndicate | Nuclear Operatives |
| Clear | Nobody; a rare find |

**The screen opens in the same device window every machine uses**, as the SMES's does, with the PDA's own system inside it. It isn't a full-screen takeover, and it doesn't have a window style of its own around it. Opening it from the ID slot and using it in hand do the same thing.

**It isn't a container.** Nothing opens a PDA as storage. It has four slots, each for one kind of thing, as in /tg/ (`computer.dm`, `pda.dm`):

| Slot | Takes | Put in | Taken out |
|---|---|---|---|
| **Card** | An ID card | Use the card on the PDA | Eject, on the screen or in the right-click menu |
| **Pen** | One tiny item: a pen, crayon, lipstick, penlight, medipen or cigarette | Use the item on the PDA | From the right-click menu |
| **Cell** | A small power cell | Use the cell on the PDA, once the slot is empty | With a screwdriver |
| **Disk** | A data disk (§3) | Use the disk on the PDA | Eject, on the screen or in the right-click menu |

Using a card, pen item or disk on a full slot swaps the two, and the old one comes back to your hand. What comes out goes to your hand, or to the floor if both are full; a cell always drops to the floor. A PDA starts with a pen and a charged cell in it. The pen slot isn't only for show: a medipen in it is always on you and doesn't cost a pocket.

The card slot matters most:

- **You can see whether a card is in it**, on the device itself: its top edge shows above the case (/tg/ draws an `id_overlay`).
- **A station computer needs no card in it** (owner, 2026-12-31). With its slot empty it goes by the card of whoever works it, in the ID slot or a PDA there, and stops when they leave or it is the next one's turn (§3). A card in the slot comes first. /tg/ does this in its ordering programs and most of its consoles; here every app does.
- **Taking the card out has a price.** A worn PDA with no card presents no ID, so doors, vendors and your name on examine all go with it (`id-access.md` §3).

**The card inside is the PDA's identity.** Its name and job are what the screen shows, what messages are sent as, and what every access check on the device reads. Swap the card and the identity changes at once. An app that is open starts again for the new card, so nothing half done passes to the next person; only the device's own apps (Notes, the Hub, Settings) carry on. /tg/ instead remembers a name until someone imprints a new one. Here the card alone decides, so there is no second identity to keep in step, and a stolen PDA works as §9 describes.

**A PDA has a small light**, in a colour its user picks, weaker than a flashlight. It can be muted.

**It runs on its power cell**, and the screen shows the charge. The numbers are /tg/'s (`computer_power.dm`), on the standard 10 kJ cell:

| Drawing power | Use |
|---|---|
| The PDA, while on | 2 W, or 2.2 W with the light on |
| The open app | 2 W more; Messaging uses none |

Leaving an app closes it. /tg/ can also leave two running behind the open one, for 1 W each; here an installed app hears what concerns it without being open, so there is nothing to leave running.

That is about 83 minutes switched on with nothing open, or 42 with an app open. A PDA is off until someone first uses it, and can be shut down from Settings to save its charge. Closing its screen leaves it on. The clock in its corner starts at 12:00 each round.

**An empty PDA turns off**: no screen, no light, no way to send. Messages still arrive and wait on it, without a sound. The card in it still opens doors, because the card needs no power. You get it back by swapping the cell or charging it in a cell charger (`electricity.md` §4). A better cell lasts longer. A computer that is part of the station runs on the room's power instead.

## 3. Apps

The home page shows the apps installed on this device. A PDA has a small touch screen: large icons, one app at a time, opened with a tap, and lists you pull instead of a scrollbar. A computer has a mouse: small icons down the left opened with a double click, a cursor, scrollbars, and programs in windows with tabs, menus and tables. The device decides which, never the player.

**One person works a computer at a time** (owner, 2026-12-24), so nobody closes an app or a half-written note under someone else. Whoever opens it first has it; others next to it see the same app, marked VIEW ONLY, and the next in line takes over when they leave. In /tg/ everyone next to it works the one screen.

**Themes** change the whole look of the system, not only its colours. Everyone can pick from the standard set. The Syndicate one appears only on a hacked device (§10).

### What each device starts with

| On | Apps |
|---|---|
| Every device, can't be removed | **Settings** (ID summary, light, sounds, theme, about this device) and **Software Hub** |
| Every device | **Messaging**, **Notes**, **Crew manifest**, **Pay** |
| A PDA issued to a job | The above plus that job's own apps |
| A computer set up for a department | The above plus Department orders, which is up when the computer is turned on |
| The supply ordering console | The above plus Supply, which is up when the computer is turned on (`cargo.md` §2) |

A job's apps are part of its starting gear, like its uniform. They follow /tg/'s lists (`role_tablet_presets.dm`), as far as the apps exist:

| Job | Extra apps |
|---|---|
| Engineer, Atmospheric Technician | Supermatter monitor, atmospheric scan |
| Chief Engineer | The same, BotKeeper, and twice the storage |
| Cargo Technician | Supply, BotKeeper |
| Captain, Head of Personnel, Quartermaster | Supply, BotKeeper, and twice the storage |
| Chief Medical Officer, Head of Security, Research Director | BotKeeper, and twice the storage |
| Security Officer, Warden, Detective, Medical Doctor, Roboticist | BotKeeper |
| Janitor | Custodial locator |
| Everyone else | None |

- **ID summary** (in Settings) — the inserted card's name, job and access levels, read-only. The same "crew see only whether their own ID would work" framing as the hacking interface's permissions panel (`hacking-interface.md` §3), on your own device.
- **Crew manifest** — see §5.
- **Messaging** — see §4.
- **Notes** — plain text you write for yourself. /tg/ puts a notepad on every PDA. A note lives on the device, so whoever takes the PDA can read it.
- **Pay** — your balance, your history, and sending credits to someone (`economy.md` §11).
- **Supermatter monitor** — the crystal's health, power and gas (`/tg/ supermatter_monitor.dm`).
- **Atmospheric scan** — the air where the device is.
- **Supply** — the cargo catalogue. It asks for a pack or buys it privately, one at a time. For a head of staff it orders at once, and has the crew's requests to approve and the next shipment. The shuttle stays at the ordering console (`cargo.md` §3).
- **Department orders** — a department's free packs from Cargo, for the department's own ID card (`cargo.md` §3). Computers only, and the Software Hub doesn't offer it: a mapper sets a computer up for a department. /tg/ also has a head link a blank computer with a silver ID card, which waits for that card.
- **BotKeeper** — the station's bots that the device's ID card has access to, and orders for them (/tg/ `robocontrol.dm`): everything a MULEbot can be told, and a Cleanbot's patrol (`bots.md` §3a).
- **Custodial locator** — where the mops, buckets, carts and cleanbots are (`cleaning.md`).

### Getting and removing apps

The **Software Hub** lists every app the station offers, by category, with its size and whether this device can run it. It also lists what's installed, and removes it. /tg/ splits these between its Software Hub and its File Manager; one place is easier to learn.

- **Storage is limited.** Each app has a size, in /tg/'s GQ (gigaquads). A PDA holds 64 GQ, a head's PDA or a computer 128, and an app that doesn't fit can't be installed: the Hub says "Not enough space". Sizes and capacities start at /tg/'s.
- **A download takes time and needs the network.** One at a time, faster on a better connection. It carries on while the screen is closed, waits while there is no connection, and is lost if the device shuts down.
- **Some apps need access to download.** The Hub reads the card in the device: Engineering for the supermatter monitor, for one. **A downloaded app keeps working for whoever holds the device**, whatever card is in it. That is /tg/'s split between `download_access` and `run_access`, and it is what makes a job's PDA worth stealing or lending.
- **A few apps check the card every time they run**, where using it is the sensitive part.
- **Removing an app frees its space.** Anything in it, such as notes, goes with it, and the Hub says so first.

**Data disks carry apps between devices** without a network or an access check, which makes them worth stealing. The Hub shows what's on the disk in the slot and copies apps either way. An ordinary disk holds 16 GQ. Departments and heads have disks with their own apps on them, a head's with room for 32 (`role_disks.dm`): so far the Chief Engineer's and Cargo's.

**A hacked device** (a cryptographic sequencer used on it) turns to the Syndicate theme, stops checking access to run apps, and its Hub also lists the Syndicate's own.

### The network

Messaging, the Hub and any app that reads the rest of the station need a connection. The PDA shows how good it is. A PDA has a good signal anywhere on the station and none away from it; a computer on the station is wired and always connected. Without a signal those apps say so and keep what they already have. Notes, Settings and the light work anywhere.

/tg/ ties this to a relay the crew can lose. That waits for telecommunications (§10).

## 4. Private messaging — resolving the gap

Comms (`comms.md`) deliberately scopes to proximity-based local speech and channel-based radio. Neither covers SS13's classic PDA feature: a direct, location-independent text message from one specific person to another. There were two ways to go.

- **Option A — don't add it.** Radio channels already cover cross-station coordination; adding a second, parallel messaging concept risks exactly the "parallel systems" problem this project keeps avoiding.
- **Option B — add it, but as an address mode of the existing system, not a new one.** A private message uses comms' message and log backend (`comms.md` §11), the same pipeline that already handles local speech and radio, addressed to a person instead of a channel or a radius.

**This doc takes Option B.** The use case is real and distinct from radio: quiet one-to-one coordination without broadcasting to an entire department channel, which matters for ordinary crew and matters even more for an antagonist who specifically doesn't want a channel full of witnesses.

- **A message goes to a person's PDA.** You pick a name from the crew, and it arrives at the device holding that person's card, and at the station computer they are working at.
- **The nuclear operatives aren't on that list**, nor on the crew manifest: a card in a Syndicate PDA is left out, as in /tg/ (`messenger.invisible`). An operative can write to the crew, which gives them away to that person, who can then answer.
- **Both ends need a card and a signal.** With no card in it, a PDA can't send and nobody can reach it. The sender is told when a message couldn't be delivered.
- **Conversations stay on the device**, on both sides. Whoever holds a PDA can read and answer them, with any card in it.
- **A station computer shows a card only that card's own conversations**, as anyone can walk up to it. They stay on it, and are there when that card is back. In /tg/ the messenger runs only on PDAs, so a shared machine never holds anyone's messages.
- **It is written on the device's screen**, not in the compose box, so writing one takes your attention off the room.

## 5. Crew manifest — the location question, deferred on purpose

SS13's PDA-linked manifest sometimes doubles as a tracking tool (implant-based live location). That's a much bigger decision than an app: it has real antagonist-balance and privacy-within-the-fiction implications, and it overlaps with the AI's camera network (`ai-cyborgs.md`) as the more natural home for "who can see where crew are" as a mechanic.

This doc commits only to the safe version: name, job, and a coarse online/offline, alive/no-signal, or in-cryostorage status (`cryogenics.md` §3). A first pass with only name and job is fine. Live coordinates are explicitly **out of scope for this pass** (§10): a plausible future extension, to be designed alongside whatever tracking implant or AI sensor would gate it.

## 6. Notifications

An incoming message rings, and shows as a line in the comms feed that only whoever has the device sees. It rings when the device is switched off too, but not when it is muted or its cell is flat; the line comes either way. No permanent "unread" icon sits on the ID slot; that would be exactly the kind of standing chrome main HUD §1 rule 3 argues against. The home page marks an app with something new, and opening it clears the mark.

The line reaches whoever is holding or wearing the PDA. One lying on a table makes its sound there.

## 7. HUD touchpoints

No new permanent chrome — same discipline as every other doc in this project.

- The ID slot is its only always-present footprint, and that slot is there with or without a PDA in it. With a PDA in it, the slot's open button opens the screen.
- The device screen itself only exists while open, in the device window (§2).
- A message's line is the comms feed's, per §6.

## 8. Integration notes

| PDA element | Touches existing / needed system |
|---|---|
| Where it's worn | The combined ID slot (`id-access.md` §3; `main-hud.md` §8) |
| Device window | The one machine screens open in; diegetic device pattern (`hacking-interface.md` §2) |
| Physical possession as the gate | Existing tool-possession convention (`surgery.md` §7) |
| Card slot, identity | Existing ID/access system (`id-access.md` §3) |
| Power cell, charging | Cells and the cell charger (`electricity.md` §4) |
| Access to download or run an app | The shared access check (`id-access.md` §6), read from the card the device goes by (§2) |
| A job's starting apps | Job starting gear (`lobby.md` §7) |
| Pay app | Accounts (`economy.md`) |
| Crew manifest app | ID/access + connection data |
| Messaging app | Comms message/log backend (`comms.md` §11) — new address mode (§4) |
| Supply app | The cargo catalogue and its orders (`cargo.md` §3) |
| Station computer | The room's power (`electricity.md`), the console sounds (`audio.md`) |
| A message's line | The comms feed (`comms.md` §9) |
| The light | Carried lights (`rendering-lighting.md` §3) |

## 9. Worked examples

**A — Quiet coordination without a department channel:**

| Step | What happens | PDA state |
|---|---|---|
| 1 | A player wants to loop in one specific engineer without broadcasting to the whole engineering channel | Opens the PDA, then Messaging, and picks the engineer by name |
| 2 | Sends a short message | Delivered wherever either of them is on the station; kept in both PDAs' conversations |
| 3 | Engineer isn't currently looking at their PDA | Hears it ring and gets a line in the feed; opens the PDA at their own convenience to read it |

**B — Stolen PDA as a real physical consequence:**

| Step | What happens | PDA state |
|---|---|---|
| 1 | An antagonist knocks out a security officer and takes their PDA and ID | PDA changes hands as a real item — no separate "hijack" mechanic needed |
| 2 | Antagonist opens it | The ID summary shows the officer's real access levels; antag now has a working credential, not just a prop. The officer's notes and conversations are there too |
| 3 | Officer's contacts message "them" | Messages arrive at the antagonist's screen, indistinguishable from the real officer unless the sender gets suspicious some other way |

**C — An app from another department:**

| Step | What happens | PDA state |
|---|---|---|
| 1 | An assistant helping in Engineering wants the supermatter monitor | The Hub lists it but won't download it: their card lacks the access |
| 2 | An engineer puts their own card in the assistant's PDA and starts the download | The Hub now accepts it. The engineer stands there without an ID until it's done |
| 3 | The engineer ejects the card and gives the PDA back | The monitor stays installed and works with the assistant's own card in |

## 10. Out of scope for this pass

- Live location/tracking tied to the manifest (§5) — deferred pending a tracking-implant or AI-sensor system that would actually gate it
- Objectives, admin help, the comms feed, recipes and a traitor's uplink as apps. /tg/ has no such apps, and each has its own place: the Notes panel (`objectives.md` §8), the chat (`admin-tools.md` §3, `comms.md` §9), examine (`crafting.md` §2) and the disguised device (`antagonist-content.md` §4)
- What each virus disk does, and rigged messages that make a PDA explode. The disk slot (§2) is where they will go
- Laptops, and replacing the consoles that still have a screen of their own (the supermatter monitor). A station computer is a machine of its own that mappers place

These are part of the design, and each waits for something that doesn't exist yet:

- More of /tg/'s apps: records, alarms, station status, shipping, a ringtone to set, and the rest of `modular_computers`
- Maintenance disks with apps and themes found nowhere else
- Losing the network when its relay is down: telecommunications
- Hacking a PDA (§3): the cryptographic sequencer
- Charging a whole PDA without taking its cell out: the wall recharger (`electricity.md` §11)
- pAIs, photos kept on a PDA, and tapping cash on it to pay it in: those items

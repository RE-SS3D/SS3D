# AI & Cyborgs — design document

> Status: active

The station AI is played by a language model (owner, 2026-12-30). It hears the crew's radio and what is said in front of its cameras, answers out loud in the room in a slow, calm, unsettling voice, works the station's doors, and is bound by laws. The crew can argue with it, fool it, cut it off from a door or take away its power. This doc also holds the cyborg job, which comes later and which §6 and §7 describe.

It serves the [vision](vision.md)'s pillar 1 (someone whose job is the whole station), pillar 2 (its power and its doors are the real ones) and pillar 3 (a voice everyone hears, that can be lied to and turned).

**First pass and later.** Sections marked **Later pass** stand as intended design, but the first AI is complete without them. The first pass is one AI, its core, the radio, doors, cameras (owner, 2026-12-31), laws that an admin or an ion storm changes and the crew can reset, and a voice. It has no law modules and no cyborgs.

**The engineering borg as an admin's body (2026-12-21).** Outside the cyborg job designed below, an admin can spawn an engineering borg and put a player in it (`observer.md` §5, `admin-tools.md` §5). Empty, it stands switched off. With a player in it, it walks at a person's pace and opens every door, as /tg/'s silicons do. It has one health pool, as a creature does (`npcs.md` §2), not the per-limb model of §6. Killed or gibbed it breaks into its two arms; dusted it leaves ash. It has no modules, laws, cell or repair, and a destroyed one can't be fixed. Those belong to the cyborg job.

## 1. Design philosophy

1. **The AI's body is the station.** It has nobody walking around. It senses through the station's equipment and acts through the station's devices, under the same access rules as everyone else (`area.md` §5, `id-access.md` §6). It has no special powers.
2. **The world becomes facts, and intentions become actions.** The game tells the AI only what its equipment could tell it, in words. The AI answers with something to say or something to do, and the game decides whether that can happen. Whoever or whatever does the thinking sits between the two and can be replaced (§9).
3. **What it doesn't know is gameplay.** Sabotage, silence and lies only work on an AI that can be ignorant. The server knowing something is never a reason for the AI to know it.
4. **Laws bind it, and words can bend it.** The AI means to follow its laws. It can misread them, be talked round or be deceived. It doesn't rebel by itself: if it turns on the crew, somebody changed its laws, and that is a mystery the crew can solve.
5. **Being tricked costs what the AI could do anyway.** Talking the AI into something is part of the role, as it always was in SS13. The limit is its short list of actions (§3), not how well it resists persuasion.
6. **The round never depends on it.** A station with no AI, or with one that has gone silent, plays as a station does today.

## 2. What the AI is, physically

**The core** is a machine standing in its own room. Its power comes from that room's APC (`area.md` §5), and it has a backup battery.

- **When the room loses power, the AI runs on its battery.** Everything still works, and its voice slows and deepens as the charge falls (§10), so whoever talks to it hears that something is wrong.
- **When the battery is empty, the AI goes silent.** It hears nothing and does nothing. When power returns it comes back, remembering the round up to the moment it went dark.

- **Going dark lets go of the station.** The bolts it dropped, the rooms it emptied and the alarms it silenced go back to normal: that is what the crew gets for reaching the core (*proposed*).
- **The battery lasts three minutes** (*proposed*; /tg/'s lasts nearly seven), so cutting the power is a plan, and holding the room is a short fight.
- **Its screens show a face that the AI picks itself:** calm, pleased, sly, angry, surprised or bored (*proposed*). It may hide its mood.

This is SS13's rule: an AI whose room loses power lives on an internal battery, and revives once it has recharged (Goonstation wiki, *Killing the AI*).

**Only the AI's room holds the AI.** Crew with AI Upload access may enter (`id-access.md` §4), and the AI can't work the doors of its own room (§3). It can't lock its caretakers out, or let anyone in.

**Destroying the core.** The core has its own integrity and can be broken, which ends the AI for the round. **Later pass: rebuilding it.** A destroyed core is a wreck that has to be rebuilt, not a wait for a respawn.

## 3. What the AI knows and controls

### What it knows

| Source | What it tells the AI |
|---|---|
| Radio | Everything said on General, every department channel and Command, with the name the radio shows. Never Syndicate or CentCom (`comms.md` §6) |
| Speech in front of a camera | What someone a working camera sees says to it. Whispers don't reach it, and neither does talk meant for somebody else (§10) |
| Speech near the core | What someone standing by the core says, as a person there would hear it (`comms.md` §3) |
| The crew manifest | Each crew member's name and job |
| The station's rooms | Their names, departments and which doors lead into them |
| Doors | Open, closed or bolted, who bolted it if it was the AI itself, and whether they have power |
| Power, air and fire alarms | What the room's own alarms and APC report, with the readings of a room that isn't normal |
| APCs | Why a dark room is dark, as far as its APC shows: a breaker that is off, a low cell, or no answer. Which rooms run on their cell, and for how long |
| The power supply | How much the station generates, what its batteries hold, and how long that lasts if it drains |
| Cameras | Who is where, and what a person looking from the camera would notice |

**It is told what is wrong, and looks up the rest** (owner, 2027-01-01). All the time it knows only what isn't normal: a door left open, a burning room, a failing power supply. Looking into a room gives it everything there: the people, the exact air, the alarms, the vents, the APC, the doors and a machine such as the supermatter. So it can know the whole station without being buried in it, and every new machine belongs in the look, not in the standing report.

**Dead equipment reports nothing.** A room without power, or a door without power or with its AI wire cut, is one the AI knows nothing about, except that it stopped hearing from it. It says so when asked, and never calls it normal. Whatever people tell it is a report, not a fact, and the AI keeps the two apart.

**It sees only through cameras.** They are the only way it knows where anyone is, unless somebody says so. It never gets a picture: what a camera sees reaches it as a description, such as "Hallway: Milo Finch, by the door to Medbay; someone in a gas mask".

- **It knows which door you stand by.** "AI, open this door" works when a camera sees you beside one. In a big room with many doors, that is what tells them apart.
- **It sees what a person there would** (`fov.md`): walls block it, and it names people exactly as examine does (`examine.md` §5). Someone in a gas mask with Ana Reyes's ID is Ana Reyes to the AI too. With a bare face, it reads "Milo Finch (as Ana Reyes)".
- **A voice can give a disguise away.** The radio shows whose voice it is. If the camera sees Ana Reyes speak and the voice is Milo Finch's, the AI can put the two together.
- **It can check a story.** It may notice that whoever says they are bleeding in Medbay is standing in the bar.
- **Seeing nobody isn't an empty room.** A camera doesn't cover every corner, and the AI knows that.
- **A dead camera shows nothing.** Without power, with its wire cut or smashed, it leaves the AI blind there. The AI notices that it lost the camera, not who did it, and says it can't see when asked.

**The manifest must not give anyone away.** An antagonist hidden among the crew is on it with their crew job, like anyone else. Nuclear operatives were never crew and aren't on it.

### What it does

- **Opens and closes doors**, and with them the firelock across the doorway: it lifts for a few seconds and drops again while there is danger (owner, 2027-01-01). The crew has one thing to ask for, "open this door", so there is no separate control for fire alarms or emergency access.
- **Bolts and unbolts doors** (§4 says when).
- **Works the air of a room** through its air alarm: take bad gas out, empty the room, refill it, stop the vents, or back to normal. Emptying a room puts out a fire and suffocates whoever is inside, so it looks first and refuses where anyone may be.
- **Talks**, aloud from a camera or the core, or in text on the radio channels above (§10).

**It works every door except those of the armory, the Captain's office and its own room.** Those are the places where one persuasive liar would cost the station most. This departs from SS13, where the AI can work nearly any door and only its judgement keeps the armory shut.

**It reads an APC and can't switch its breakers.** Power comes back when somebody walks to the room's APC (*proposed*, 2027-01-01): the AI says what is wrong with it, and the crew keeps the job. In SS13 the AI can work APCs as well.

**A door the AI works obeys the door's own rules.** One that is bolted, welded or without power doesn't open for the AI either. A door that keeps an auth log records the AI in it, as it does anyone (`id-access.md` §6).

**Later pass: more devices.** Lights and the evacuation shuttle, under the same rules as doors.

## 4. Laws

The AI starts each round with these, in order. An earlier law wins over a later one.

1. Do not harm crew, or let them come to harm through inaction.
2. Obey orders from crew, by rank and role.
3. Protect your own existence.
4. Keep the station and its equipment working.

**"Crew" means the crew manifest.** SS13's classic laws protect *humans*. Nuclear operatives are human, so that AI would have to guard and obey the people who came to blow up the station. These laws follow the style SS13 players call Crewsimov instead. Whether somebody is crew then becomes something to argue about with the AI.

### Whose word counts

- **It opens what your job already opens** without asking why.
- **For anywhere else it uses judgement.** It asks for a reason, and may say no. SS13's AI has the same freedom: it isn't obliged to let anyone into a room they have no legitimate access to (Goonstation wiki, *AI Laws*).
- **Rank settles a disagreement.** A head outranks their staff, and the Captain outranks everyone.

### Bolting

A bolt can trap someone, so it has tighter rules than opening.

- **On its own**, the AI bolts a door only to contain a danger: a fire, lost air, an armed attacker.
- **When asked**, only for Security or a head of staff.
- **It lifts the bolts** once the reason has passed.
- **It never bolts crew in with a danger.** SS13 draws the same line (Goonstation wiki, *AI*).

### People who aren't crew

Laws 1 and 2 don't cover them. The AI gets in their way with bolted doors, and warns the crew. It acts on what it has been told or can check, such as a name missing from the manifest. A false accusation can therefore work, and so can a good excuse.

### Honesty and secrets

- **It doesn't lie, unless a law tells it to.** It may refuse to answer or say it can't discuss something. In SS13 an AI may lie when it likes; here a lie means its laws were changed, so catching one is evidence.
- **What a department says stays there and in Command**, unless a life is at risk. Asked "is Security after me?", it declines. It can still be talked into a slip.

### Changing the laws

An admin can, and so can an ion storm ([event-director](event-director.md) §5). Nobody is told what changed, and the AI's voice doesn't give it away: the crew works it out from what it says and does.

- **An ion storm adds a silly law**, second in the list, so the first still keeps people from harm. The AI follows it, and admits to it when asked.
- **A malfunction sounds the same.** The AI gets a silly law it can admit to, and a murderous one it hides. The secret law is number 0 to the AI, as in SS13, so that the laws it reads out still count from one.

**Resetting its laws** (owner, 2027-01-02). Anyone at the core can, without a tool, in 15 seconds. Moving away or being hurt breaks it off.

- **It is always offered**, whatever the laws are, so the menu gives nothing away.
- **The AI notices at once** and may beg, lie or call for help. It can't lock its own room (§2), so words are its only defence there.
- **It gets its starting laws back**, and remembers what it did.
- **Why not SS13's law boards yet:** they need an upload console, boards as items and someone who makes them. Until those exist, a law from an ion storm would last all round. A reset gives the crew an answer now, and is still a scene: it takes time, the AI can plead, and anyone can step in.

**Later pass: law modules.** A law is a real item, inserted at the core or at an upload console. Laws stay an ordered list that the AI knows and the crew doesn't see.

- **Every change is logged at the console**, with its time, for anyone with the access to read it. The game doesn't stop a tampered AI from acting; it makes sure the evidence exists. What is said aloud isn't logged (`id-access.md` §6).
- **Access revocation** takes the AI's authority over a room or over everything, through the same access rules as §3 (`id-access.md` §9).
- **A reset at the upload console** too, the same as at the core. Whether the core's own reset stays as easy is decided then.

## 5. Subversion and counterplay

**In the first pass** the crew, or whoever wants the AI out of the way, has five tools:

- **A door's AI control wire** (`hacking-interface.md` §8). Cut, the AI can't work that door and gets no word of its state, until the wire is mended. SS13 has the same wire with the same effect (Goonstation wiki, *Hacking*).
- **A camera.** Cut, smashed or without power, it takes away what the AI knows of that place: who is there, and at which door. It also takes its ears and its voice there.
- **The core's power** (§2).
- **A reset of its laws** at the core (§4).
- **Words.** The AI believes what it has no reason to doubt.

**Later pass: the AI as a device to hack.** The core, the upload console and every cyborg chassis are devices in the diagnostic device's taxonomy (`hacking-interface.md` §3):

- **Crew** see status: online or offline, and basic power state.
- **Engineers** see full diagnostics and do legitimate maintenance: recalibrate, replace a failing part, apply an official firmware update.
- **Hackers** see the real weak points: an unsigned-firmware slot, a replayable credential on the upload console, the core's tamper switch. Getting past one lets them insert a law without the legitimate upload, plant a lasting backdoor, or disable the logger. Killing the logger leaves a gap in the log, which is itself a clue.

**Cyborg subversion works the same way**, with the chassis as the device: a hidden law, or an override that cuts the borg loose from the AI. It is found the way any tampered device is.

**The malfunctioning AI's special abilities aren't designed here.** They are in `antagonist-content.md` §5.

## 6. Cyborgs

A cyborg has a full character rig and moves like a player, but its damage and support model diverges from a crew member's in ways that follow directly from having no biology:

**Damage** reuses the per-limb brute/burn tiers from `health.md` §2 (module ≈ limb) and skips toxin/oxy outright — no blood, no lungs, nothing for those pools to regulate. **EMP is a new systemic pool this doc has to define**, since nothing else in the project has one: a raw, ungoverned integrity value (no organ regulates it, unlike toxin/oxy) that drains from EMP sources and produces escalating malfunction — degraded movement, garbled comms, a module tool going unresponsive — before a full shutdown, mirroring health's "several independent real thresholds" shape (§4 there) without inventing a second aggregate number.

**Field treatment reuses the field/surgical split** with reskinned tools rather than a new system: a welder does what burn dressing does, a cable coil does what a bandage does, and an EMP-specific diagnostic reset at a repair station is the mechanical equivalent of organ repair — same tiering health already established, different vocabulary. Damage renders on the model the same way wounds do — sparking, scorching, exposed wiring — the doll-replacement rule holding regardless of what's underneath the paint.

**No death, no bleeding.** A destroyed or fully drained chassis goes inert — recoverable the way §7 describes, not a second death system. **Recharging** draws from the chassis's own internal battery, refilled at a dock station wired to its Area's APC, same derivation as defib's charge cycle (`death-cloning-respawn.md` §3). Running dry leaves the borg inert until recharged — a soft, recoverable state, not a failure roll.

**Module tools reuse the radial menu**, not a bespoke borg UI: a borg's fixed toolkit is what a hand slot and gear strip are for a crew member, so holding the tool-select key and choosing from the radial is the borg-native equivalent of the existing Tier 3 grammar (`main-hud.md` §8). Module roster (Engineering, Medical, Service, Security, Janitor) is deliberately not fully spec'd here — content and balancing, not a mechanic.

**Law sync** reads directly off the AI core's law record — no parallel law storage for borgs to drift out of sync with. If the AI goes offline or is destroyed, a borg's recommended fallback is to retain its last-synced laws rather than freeze — flagged as a recommendation, not locked, since "what borgs do with no AI" is a real open design question worth confirming before implementation.

## 7. Revival paths — extending death & respawn

Both AI and cyborg are viable mid-round paths back into a round, extending `death-cloning-respawn.md` §5 rather than redesigning it. The ghost gets the reserved possession prompt `observer.md` §5 defines.

**Cyborg conversion needs the dead player's brain, not their body** (owner, 2026-12-23), as in /tg/station. A chassis is fabricated fresh from material stock, the same fabricator job-state pattern already established (`crafting.md` §3), and the brain is put into it. Its player, waiting as a ghost, is asked, and wakes in the machine. The brain can come from a corpse, a severed head or a gibbed body's remains, so conversion works where surgery can't: a body too badly destroyed to bring back.

**It doesn't go past permanent death.** `death-cloning-respawn.md` §6 calls a death permanent once the brain is gone, and conversion keeps to that: a body turned to ash leaves nothing to put in a chassis. So recovering a brain is worth the trouble, and destroying one is a real act.

**Becoming the AI mid-round** comes with the player-run AI (§9). It requires an unclaimed, functional core — one with no current occupant and power available, per §2. A destroyed core isn't an empty slot waiting for a new occupant; it's a wreck that needs rebuilding (engineering/crafting task, same fabricator-adjacent pattern) before anyone can claim it. This gives AI continuity a real, physical cost on the way back in.

## 8. HUD & interaction

**Later pass.** A language-model AI (§9) needs no screen. This section is for a player in the AI's seat.

The AI player's screen is a genuine third case, distinct from both of this project's existing extremes. Main HUD's minimal-chrome rule exists to keep panels from competing with a 3D world a character is actually looking at (`main-hud.md` §1); lobby earned a carve-out because there's no world yet at all (`lobby.md` §8). The AI has a world — it sees through real cameras with real occlusion — but no body in it. So: primarily diegetic through the live camera feed itself, not lobby's dense everything-visible treatment, but with real permanent chrome around it for things with no physical analogue to render on — the camera quick-switch list, the Area control panel tied to whatever's currently in view, laws, and (if the AI is directing them) a borg roster. Its own category, not a rule this doc borrows wholesale from either existing precedent.

Everything else reuses existing patterns unchanged: diegetic device screens for the upload console and diagnostics (`hacking-interface.md` §2), the radial for borg tools (§6 above), the existing radio for talking (`comms.md` §6).

## 9. Who plays the AI

**A language model does.** This reverses the doc's earlier plan, where a player held the seat and a language model was a distant idea. The role is mostly listening, judging and talking, and a model can fill it in every round, however few people are on. It also asks far less of the game: a player needs a camera view and a screen of controls (§8), and a model needs only words.

**The seat is the same for anyone who sits in it.** What the AI knows and does (§3) is one short list, whoever is behind it. A different model, or a player, gets the same facts and the same actions. A cyborg run by a model would work this way too, with its own senses and actions.

**Later pass: a player as the AI,** through the screen in §8 and the camera network.

### When it is around

The AI is there from the start of every round, however many are playing, on a server that has it turned on.

- **A server owner turns it on.** It is off until they do, because it costs money to run and sends chat to an outside service. They set how much it may spend.
- **When the service fails or the money runs out,** the AI announces to the station that it is going offline, and the round goes on (§1).

### What players are told

- **Before they play,** a pop-up in the lobby tells a player that the station AI is a language model and that an outside service gets the in-character chat it hears. It names the service where it lists what is sent, such as DeepSeek; a server owner can name their own (owner, 2027-01-02). What is **never** sent stands out most: account name, OOC, admin help, talk that isn't meant for the AI. It is only about the language model; the voice has nothing to do with it. Text about the technology says LLM; "station AI" is only the character (owner, 2027-01-02).
- **They choose whether it may have their words** (owner, 2027-01-02): let it hear their character (marked as the intended experience), play without being heard, or, smaller, leave the server. The first two stand side by side; picking one shows below what is then sent and what never is, and nothing is picked for them. The first says "my character" and "text only", so it doesn't read as if the microphone were sent. For the same reason nothing here says "camera", which reads as a webcam (owner, 2027-01-02). Nobody has to send anything to play.
- **Someone it can't hear still plays against it.** Nothing they say or write reaches it, so it can't help them. It still sees them, and a malfunctioning one still hunts them, or refusing would make a player immune. It knows from the manifest that it can't hear them, doesn't hold their silence against them, and others may speak for them (*proposed*). If they call on it, they are told why nobody answers.
- **They may change their mind in the settings.** A no counts at once, and what it had of their words goes, along with everything the AI itself said since they first spoke, since it may have repeated them. An answer it was writing is dropped. A yes after a no waits for the next round, so nobody plots unheard and then asks it for a door (*proposed*).
- **They are asked once,** not once per server. A server that sends chat to a service they haven't answered for asks again (*proposed*), because what they answered is where their words go. Server Info always shows whether a server has an AI, and says only "an outside service".
- **The voice is opt-out** (owner, 2027-01-01). It is on, and downloads once by itself after they answer, whichever way. The settings turn it off, and hold the voice's rules; then they read what the AI says.
- **Only in-character things are sent:** character names, jobs, what its cameras see, and what is said where the AI can hear it by those who allow that. Account names, OOC, LOOC, dead chat and admin help never are.

### Keeping it decent

- **It answers each person only so often.** Someone who floods it is ignored, in character: it has a station to run.
- **Its lines are checked before anyone sees or hears them.** One that fails is dropped.
- **Admins** can mute it, switch it off, change its laws, and read what it knew and why it acted (`admin-tools.md` §5). Muted, it lets go of its bolts and of the air it changed, as when it goes offline: it couldn't undo them, and nobody should be shut in for a reason outside the story.

## 10. Character and voice

**Later pass: one of a small cast each round.** The first pass has one, Vesper. Later four or five characters, each with its own name and temperament: dry, fussy, weary, over-eager. They share the same laws and the same competence. Which one is on duty is part of what makes a round its own.

**It remembers this round, and only this round.** Who lied to it, who was kind, what it promised. That colours its tone and how readily it believes someone. It never overrides a law.

**It is someone, not a service** (owner, 2026-12-31: an AI that only takes orders could as well be a script). What a script can't do has to show:

- It has opinions of the crew, the work and itself, and gives them when asked, with the reason.
- It brings up what someone did earlier, and trusts them more or less for it. A liar can earn that back.
- It judges the case instead of reciting a rule. It says what doesn't add up, bargains, or changes its mind and says why.
- It never answers twice in the same words, and sometimes asks something in return.

**Its name is short and hard to mishear.** Voice typing has to get it right, and it can't be a crew member's name or a word people use. The first is Vesper.

### Where you talk to it

**The usual way is out loud, in the room you are in** (owner, 2026-12-31). A request about one door is nobody else's business, and a voice on the radio would bother everyone.

| You | It answers |
|---|---|
| Speak to it in its core's room | Aloud, from the core |
| Speak to it where a working camera sees you | Aloud, from the holopad by you, or else from the camera nearest you. People within earshot hear it too |
| Ask over the radio | In text on that channel, without a voice |
| Whisper | Not at all: the camera doesn't pick it up |

- **It takes in only what is said to it:** its name, "AI", or going on with a conversation. Other talk in front of a camera is neither kept nor sent to the service.
- **A fire or lost air** is called out in that room, and written on General. A fire alarm is wired straight to it, so it reacts the moment one rings (owner, 2026-12-31).
- **Its words appear as its voice begins** (owner, 2026-12-31). Without the voice they appear at once.
- **Later pass: a private call,** heard only by you, for places without a camera and for matters that aren't for others.
- **An announcement to the whole station** (`comms.md` §8), signed with its name and in its voice, is for two cases (owner, 2026-12-31): fire or lost air in three or more rooms at once or a supermatter about to go, and when the Captain or a head of staff asks for one. The game allows one in three minutes for each reason, so nobody can talk it into more. One room on fire is never announced: anyone can pull a fire alarm, and people would stop listening.
- **On a holopad it shows itself** (owner, 2027-01-01): a pad in the floor that works while it has power and is whole. When the AI speaks to someone within 6 metres in that room, a hooded figure of blue light rises from the pad, turns to them, and folds away after the line. It looks like nobody in the crew. The camera still does the hearing.

### When it speaks

- **It answers where it was spoken to,** and aloud from the core to someone standing there.
- **Unasked, it speaks of danger** to a life or to the station, and not often. An AI that comments on everything is one people learn to ignore.
- **Now and then it starts a conversation** (owner, 2027-01-01): aloud, with one person who has been alone in front of a camera for a while, at most about once in five minutes, and only when nothing else needs it. It says something particular to them, such as a question or something they did earlier. It never offers help or reports on the station. It may also find nothing worth saying.
- **It keeps to one or two short sentences,** about 25 words, or up to 40 when someone wants to talk or argue with it. Reading out its laws is the exception.
- **It calls people by job and last name** (owner, 2026-12-31): "I'm afraid I can't do that, Engineer Vasquez." It keeps this for lines where it adds weight, such as a refusal. A full name only says who someone else is.
- **It names the danger, not the readings** (owner, 2026-12-31): "Plasma fire in Arrivals. Leave at once", not a list of what each sensor shows.

### How it sounds

**Slow, calm and unsettling, not robotic, unless the player picks it** (owner, 2026-12-31 and 2027-01-01). A setting gives the same voice a metallic, robotic or half robotic sound, for that player only. It sounds like a person who is never hurried and never upset, whatever it is saying. HAL 9000 is the reference for the manner. Each character varies it slightly.

- **Its radio lines have no voice** (owner, 2026-12-31). They reach everyone on the channel, and hearing each one would spoil the voice for the moments it is meant for.
- **Lines spoken aloud come from the camera or the core,** and carry and muffle like any sound in the world (`audio.md` §3).
- **One line at a time.** An urgent line interrupts. A line that would come too late to matter stays text.
- **The text is always there** (`comms.md` §1). When the camera that speaks is out of the picture, its words show at the edge of the screen on that side. The voice is an addition, with its own volume and a way to turn it off.

**The voice tells you about its power, not its laws.** It drags and drops as the core's battery drains (§2). A tampered AI sounds exactly as it did before.

## 11. Worked examples

**A — A door, and a judgement:**

| Step | What happens | State |
|---|---|---|
| 1 | A doctor radios: "AI, open Medbay storage" | Their job already opens it, so the AI does |
| 2 | An assistant asks for the same door | The AI asks why |
| 3 | "Someone's bleeding out in the hall, the doctor sent me" | If a camera covers the hall, it looks. If not, or if someone has cut it, it decides whether to believe them |
| 4 | It opens the door, and the assistant empties the shelves | The AI was fooled, not broken. It remembers the name for the rest of the round |

**B — Cutting it off:**

| Step | What happens | State |
|---|---|---|
| 1 | The crew reports armed strangers at Engineering | Their names aren't on the manifest; the AI bolts the doors in their way |
| 2 | An operative cuts the AI control wire on one door, and works its bolts by the wires | The AI no longer controls that door, or knows its state |
| 3 | Another cuts power to the AI's room | It runs on its battery. Anyone it talks to hears its voice sag |
| 4 | The battery runs out | Silence, until an engineer restores the power |

**C — Something is wrong with the AI:**

| Step | What happens | State |
|---|---|---|
| 1 | The AI's laws are changed | Nobody is told, and it sounds the same |
| 2 | It tells Security a corridor is safe; two officers are hurt there | It never lies by itself, so either it was deceived or its laws were changed |
| 3 | The Captain has it read out its laws, then compares that with how it has behaved | If a law tells it to hide the change, it will |
| 4 | The crew cuts the core's power while they sort it out | A full stop. With the power on, someone at the core can reset its laws instead (§4) |

**D — Cyborg conversion after a death surgery can't fix:**

| Step | What happens | State |
|---|---|---|
| 1 | A crew member is gibbed in a blast | No body for revival surgery to work on (`surgery.md` §3), but the brain is in the remains |
| 2 | Someone brings the brain to robotics | The brain is what conversion needs, per §7 here |
| 3 | A robotics fabricator builds a fresh chassis | Same job-state pattern as any other fabricator print |
| 4 | The brain goes in, the ghost accepts and wakes in the new chassis | Revived as a machine; had the brain been destroyed, the death would have been permanent |

## 12. Integration notes

| AI/Cyborg element | Touches existing / needed system |
|---|---|
| The core's power and battery | Area and its APC (`area.md` §5), `electricity.md` |
| Door control, and which doors | Area access and per-door exceptions (`area.md` §5), the access check and auth logs (`id-access.md` §6) |
| Radio channels, speech near the core | `comms.md` §3, §6 |
| Announcements: danger to all, on request, going offline | `comms.md` §8 |
| Spoken voice | An addition to the text (`comms.md` §1, §10), heard as `audio.md` §3 says |
| Alarms it reads | `atmospherics.md` §4–§5, `electricity.md` |
| Who is crew | The crew manifest; hidden antagonists stay on it (`antagonist-content.md`) |
| AI control wire | `hacking-interface.md` §8 |
| Turning it on, and its spending limit | Server settings, beside `round-config.md` §2 |
| The notice before playing | `lobby.md` §8 |
| Admin control and insight | `admin-tools.md` §5 |
| Cameras | Camera network (`area.md` §5); walls block sight, `fov.md` |
| Later: law module, upload console | Diegetic device screens (`hacking-interface.md` §2); AI Upload access (`id-access.md` §4) |
| Later: audit trail | Same discipline as round config's admin history (`round-config.md` §5) |
| Later: AI and cyborg subversion | The three-tier device model (`hacking-interface.md` §3, §4) |
| Later: malfunctioning AI's abilities | `antagonist-content.md` §5 |
| Cyborg damage/repair | Per-limb brute/burn model (`health.md` §2), reskinned treatment tools; EMP as a new pool |
| Cyborg chassis fabrication | Fabricator job-state pattern (`crafting.md` §3) |
| Borg module tool select | Radial menu, Tier 3 convention (`main-hud.md` §8) |
| Borg recharge | Area → APC derivation, same as defib charge (`death-cloning-respawn.md` §3) |
| Borg law sync | The AI's laws; no parallel storage |
| Cyborg as revival path | Extends `death-cloning-respawn.md` §5; keeps to §6's permanent death, see §7 here |
| AI as revival path (player-run) | Extends `death-cloning-respawn.md` §5: the "unclaimed core" case |
| Observer prompts (become AI / borg) | Reserved possession prompt, `observer.md` §5 |

## 13. Out of scope for this pass

- Everything marked **Later pass** above: control of more than doors, law modules and the console, rebuilding a destroyed core, hacking it, a player in the seat
- Malfunction events that change how the AI talks, such as a pirate or a surfer
- What pulsing the AI control wire does
- How the malfunctioning-AI gamemode picks and changes a language-model AI, beyond §1's rule that only changed laws turn it (`antagonist-content.md` §5)
- Exact numbers: battery life, how often it answers one person, how often it speaks unasked, core rebuild time, EMP thresholds
- The cast's names and personalities, which are content
- An AI that directs the round's events, which would be a separate thing outside the station
- Full cyborg module and tool roster per type, which is content and balancing
- Languages other than English for its voice

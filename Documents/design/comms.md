# Comms — design document

> Status: active

Split out from `main-hud.md` once this grew past what a single HUD-layout section could hold. Same design philosophy applies throughout (§1 of that doc): if the world can carry the information, use the world instead of a panel; keep what's genuinely good regardless of engine; minimal permanent chrome.

## 1. Design philosophy

Same split already used for vitals: hearing is momentary and diegetic, history is persistent and on-demand. Speech is text throughout — rendered as in-world subtitles, not dependent on voice chat — which keeps the whole system accessible and leaves voice as an additive layer later rather than a requirement now (§10).

## 2. What's being cut, and why

- **The always-on scrolling chat box.** It exists because BYOND's client has no other way to surface dialogue — everything funnels through one text stream regardless of who's talking or where. It works, but it means players spend a surprising amount of a round reading a corner of the screen instead of looking at the world.
- **Needing cryptic radio prefixes** (`;`, `:h`, `:c`, etc.). Functional, but effectively wiki-only knowledge for new players. Nobody has to know them here: the compose box shows the channel, **Tab** and **Shift+Tab** step through the ones you have, and readable slash words (`/ooc`, `/eng`) suit players who like typing (§5). The prefixes still work for hands that already know them (owner, 2026-12-31).

The text itself isn't being cut — SS13 players use chat for exact quotes, coordination, and investigation, and none of that goes away. It's demoted from the primary interface to a collapsible feed and its history (§9).

## 3. Local speech

Face-to-face talk renders as a subtitle chip anchored near the speaker's head, not a comic-book bubble — flat surface, hairline border, matches the rest of the HUD's visual language. It fades a few seconds after the line finishes, scaling roughly with message length.

**Distance and occlusion — three tiers, not a full propagation sim:**

| Tier | Condition | Rendering |
|---|---|---|
| Clear | Within 10 m, unobstructed | Full text, full opacity |
| Muffled | 10–15 m unobstructed, **or** blocked within a grace distance of 5 m | Garbled/partial text — signals someone's talking without revealing content |
| Inaudible | Beyond 15 m, or blocked and beyond the grace distance | Nothing renders |

Distances run eye to eye. The clear range was ~5 m until the 2026-12-21 playtest, where two people across a room read each other garbled; 10 m covers a room, about what /tg/'s 7-tile say range (anyone on screen) and SS14's 10 m give (owner, 2026-12-21). Shouts and whispers carry differently (§8).

The grace distance matters: occlusion isn't just "beyond range," it can trigger at close range too — a closed door, a window between two adjacent tiles. If blocked always meant inaudible, two people standing right next to each other with a thin obstruction between them would get a jarring hard cutout. So blocked-but-close degrades to muffled (you can hear someone arguing through a door without making out words); only blocked-*and*-far, or an explicitly sealed barrier, drops to fully inaudible.

Only walls, windows and closed doors block: what blocks sight (`fov.md`), plus glass, which you see through but don't hear through. Tanks, lockers, machines and other furniture never do: sound goes round them, and a tank between two people in one room hid their words while the typing dots (§5) still showed. The speaker's and listener's own bodies don't block either, so facing away never muffles anyone, and an open airlock is an open doorway (owner, 2026-12-21).

**A locker's door makes a voice sound twice as far off** to or from someone shut in it (`inventory-storage.md` §8): speech reads in full to 5 m and garbled to 7.5 m. A locker that stands between two people still never blocks. Nobody sees the typing dots (§5) of someone in there. /tg/ lets speech through a closet unchanged as far as we found; here it goes with the dulled sound inside (`audio.md` §3).

**A line keeps the tier it was heard at.** Walking up to a speaker lets you hear their next line, not the one you already half-heard; walking away can still garble or hide a line on screen. **The listener's body caps it too:** a listener in critical hears speech muffled, and one who is unconscious, in cardiac arrest or dead hears nothing (/tg/'s unconscious mob hears nothing). Neither does one a bang has deafened, until about half their hearing is back (`health.md` §5a).

The muffled tier is worth keeping deliberately even though it's the more complex option: a flat binary (audible / not) loses the "someone's talking, I can't quite make it out" tension that rewards moving closer, which is a genuinely good piece of social gameplay. A full physical propagation model (pressure, vents, open doors modulating range) is real engineering scope on top of atmospherics already simulated elsewhere in the game — worth flagging as a natural later hook once this base version is proven, not something to block v1 on.

**Speaker attribution is free.** The bubble originates at the speaker and sits near their nameplate, so there's no "Name: message" prefix to parse the way a scrolling log needs — position and the character model already answer "who's talking" the way they would in person.

**The chip reads the speaker the way their ID does.** The speaker's name on the chip and the chip's edge take the colour of the department on the ID they present: a card in the ID slot, bare or in a worn PDA, or a card in a hand (`examine.md` §5). A speaker with no card shows no colour. The name follows the face and the ID, as examine's does (`examine.md` §5): a visible face gives the real name, a hidden one the card's, and with neither they are named by their look. Because it is the presented ID, a stolen or forged card carries through here as it does on examine. /tg/'s runechat colours a speaker by their name instead; department colour is the 3D addition, so a crowd reads as "who is who" at a glance (`vision.md` §3).

## 4. Crowd handling

Bubbles are capped per viewer, prioritized by proximity — the nearest handful of speakers get bubbles, everyone beyond that compresses into a small "+4 more talking nearby" chip. Same restraint the alerts stack already uses: show what's actionable, compress the rest instead of enumerating everything. A packed bar or a security debrief with a dozen people talking at once needs this from day one, not as a later fix. Shouts get priority in this cap — see §8.

**Only speech and emotes (§5a) are bubbles.** What people do — pouring, pointing, taking — is told in the action feed at the top of the screen (`action-messages.md` §5) and takes no place in this cap (owner, 2026-12-27).

## 5. Composing a message

Everything above is display. Input stays symmetric with how intent works (`main-hud.md` §7) — a base action plus a modifier changes what it does, rather than a separate mode you pre-select and forget:

| Input | Result |
|---|---|
| Compose key (e.g. `T`) | Opens a lightweight input box — appears on demand, gone after sending, no permanent chrome |
| `Enter` | Sends as normal speech |
| `Shift+Enter` | Sends as a whisper |
| `Ctrl+Enter` | Sends as a shout |

The box shows which one's about to fire: its look changes while the modifier is held.

**Choosing a channel.** The compose box shows which channel the message will go to — local speech by default. Two keys step through the channels you can use, one list each, so neither gets long: **Tab** the in-character ones (local, then your radio channels: General first, then Command and CentCom, then the departments; the Syndicate's and the robots' channels go before General. You see only the ones you have), **Shift+Tab** the out-of-character ones (OOC, LOOC, then Admin help, or Admin for an admin). Each wraps within its own list, and coming from the other list starts at the top. A ghost has nothing in character to pick, so both keys step through its out-of-character channels. The box shows the channel's full name ("Security"), as its lines do in the feed, and updates as you go, and a radio channel's tag and edge take that channel's colour, the one its lines have in the feed (§6). Under the box, on every channel, a hint names the two keys: `Tab` IC Channels, `Shift+Tab` OOC Channels; a setting turns it off. Enter and Escape get none, since they do what they do everywhere. /tg/ sets the channel with typed prefixes or its say window's channel button; two keys keep the choice visible without a list to wade through. A **slash word** at the start of a message (`/ooc`, `/looc`, `/eng`) sends that one message to that channel without changing the selection. `/vote` is a slash word that sends nothing to a channel: it starts or answers a vote (`round-config.md` §7a), only you read its answer, and it is never spoken aloud. Both are visible: you always see where a message is going before you send it. A line that starts with `*` is an emote (§5a), and the box shows it as one.

**SS13's radio keys** (owner, 2026-12-31). A line that starts with one of these goes to that radio channel, so a player from SS13 can type as they always have. The letters are /tg/'s:

| Key | Channel |
|---|---|
| `;` | General |
| `:h` | Your headset's own department |
| `:c` | Command |
| `:s` `:e` `:m` `:n` `:u` `:v` | Security, Engineering, Medical, Science, Supply, Service |
| `:y` `:t` `:b` | CentCom, Syndicate, Binary |

- **A key works like a slash word:** it sends that one message, leaves the selection alone, and the box shows the channel as soon as the key is typed. A space after it is optional.
- **`:h` picks Command on a headset with several departments**, the Captain's and the Head of Personnel's, and the first channel on one with none (General on a Civilian's). /tg/'s Head of Personnel gets Service, the one department they have there.
- **Spaces before a key or a slash word don't count.** The box reads past them as the send does.
- **Only in character.** While the box is on OOC or LOOC, `;)` is a smile. In character it goes out on General, as in /tg/.
- **Any other `:`** (`:x`, `:)`) is ordinary speech.

**Voice typing** (owner, 2026-12-10). Hold a key (`V` by default) and speak instead of typing: the game turns the speech into text, as a faster way to write for anyone who doesn't want to stop and type. It stays a way to *write*: everyone else sees an ordinary line, and nobody hears the player's voice. Your speech is turned into text on your own computer and never leaves it. You can keep moving and fighting while you speak, which typing doesn't allow; that is intended. It is off until the player turns it on. A setting decides whether the words go into the compose box to check first, or are sent when the key is let go, always in a normal voice; whispering and shouting need the compose box. Either way Tab and Shift+Tab pick the channel while the key is held, and a chip over your head shows which, so the rule above still holds. /tg/ has no equivalent; this is an SS3D addition.

**Someone typing.** While a player writes a line, the people who can see them see three moving dots in a small chip over their head, where the line will appear, so a pause reads as "about to say something" and nobody walks off mid-sentence. The chip has the speaker's department edge but no name: that comes with the words. After 5 seconds without a key the dots go small, dim and still; they go when the line is sent or dropped, and the line takes their place. A radio line shows an antenna before the dots, since no bubble will follow. Voice typing shows the same dots. Nothing shows for anything out of character (§7), for someone who can't speak, or over your own head, where the compose box already is.

The dots are **seen, not heard**: they need line of sight within the reach of normal speech, with no muffled version and none through a wall. A whisper (§8) is no exception, because a line only becomes one when it is sent: its dots reach as far as anyone's, and say only that something is being written. They take whatever places the crowd cap (§4) has left after real lines, and never count as someone talking. This follows /tg/, which shows a typing bubble and a thinking one, with the same 5 seconds; the antenna is an SS3D addition.

## 5a. Emotes

An emote is something a character does to be noticed: a wave, a nod, a cough. It reads as a line over the head in italics, "Marcus Voss waves.", and some come with a voice or a gesture of the body.

| Group | Emotes | Who gets it | The body |
|---|---|---|---|
| Gestures | wave, salute, bow, clap | whoever sees it; a clap is heard too | does it, unless its hands are bound |
| Gestures | nod, shake the head, shrug | whoever sees it | does it |
| Mood | smile, frown, laugh, sigh | whoever sees it; a laugh and a sigh are heard too | — |
| Sounds | cough, burp, gasp, groan, scream | whoever sees or hears it; a scream carries as far as a shout (§8) | its voice |

**Two ways in.** Type `*wave` in the compose box, on local speech or a radio channel, as in /tg/; `*help` opens the wheel. Or press the emote key (`Z` by default) for that wheel: three groups, then the emotes in each. /tg/ gives every emote a key of its own and leaves them all unset; one wheel shows a new player what there is.

**A starred line is never spoken.** A word no emote has, or more than one word, sends nothing and tells only the player why, so a slip never comes out as speech or over the radio. Out of character `*` is an ordinary character, and an announcement may start with one.

**Seen or heard, never garbled.** Seeing the body, within the reach of normal speech, gives the whole line. So does hearing a heard emote clearly. One that is only half heard, through a wall or from far off, and not seen, reads "Someone laughs.": you know what, not who. Beyond that there is nothing. A viewer who is unconscious or dead in their body gets none, as with speech; one who can't hear still reads what they see, as in /tg/.

**What stops one:**

- **Unconscious, in cardiac arrest or dead:** none. **In critical:** only a gasp. /tg/ lets the unconscious gasp too; here the body does that by itself.
- **Hands cuffed, or held by someone:** nothing done with the hands. Things in the hands stop nothing: the arm waves with what it holds, though a clap then stays a line. With both hands on one gun, the hand that only steadies it waves, and while one hand holds something out to someone ([inventory-storage.md](inventory-storage.md) §9), the other.
- **Choked:** a voice makes no sound, and only those who see it read the line.
- **On the floor, or an arm too hurt to rise:** the line goes out and the body stays as it is, as with pointing. A shrug is then only the shoulders, as it is while an arm is taken: aiming, dragging, holding something out, or both hands on one gun, which then stay on it.
- **Too soon:** 0.8 s between any two, whichever they are, so nobody can fill a room with screams. The player is told. /tg/ also waits 2 s between two that are heard, 5 s before the same one again and 10 s before another scream; in a playtest that read as lag, so those are left out (2027-01-01).

A robot has no hands and no human voice: it can't wave, and its cough is only a line.

## 6. Radio & other non-positional channels

A bubble means "this is happening at this physical point" — radio isn't a physical point relative to the listener, so it never renders as one. Radio, department broadcasts, and similar channels render instead as a screen-space line in the comms feed (bottom-left of the main HUD), tagged with a channel icon and department, e.g. a small chip reading `Engineering · Bob: plasma leak in engineering`.

**Channel selection** happens in the compose box (§5). Which radio channels you can use depends on the headset you wear and the access it was issued for (`id-access.md`).

**The headset is the radio** (issue #1913, as in /tg/station, where the headset's keys decide its channels). You hear and talk on a channel only while a headset that carries it is on your ear; one in a pocket, bag or hand does nothing. That goes for lines from station devices too, such as a cargo request.

| Headset | Worn by | Channels |
|---|---|---|
| Civilian | Assistant, Civilian, Janitor, Librarian, Chaplain | General |
| Clown | Clown | General |
| Mime | Mime | General |
| Service | Chef, Bartender, Botanist | General, Service |
| Security | Security Officer, Warden, Detective | General, Security |
| Head of Security | Head of Security | General, Security, Command |
| Engineering | Engineer | General, Engineering |
| Atmospheric | Atmospheric Technician | General, Engineering |
| Chief Engineer | Chief Engineer | General, Engineering, Command |
| Medical | Doctor, Paramedic, Geneticist, Chemist | General, Medical |
| Chief Medical Officer | Chief Medical Officer | General, Medical, Command |
| Science | Scientist | General, Science |
| Research Director | Research Director | General, Science, Command |
| Supply | Cargo Technician, Miner | General, Supply |
| Quartermaster | Quartermaster | General, Supply, Command |
| Head of Personnel | Head of Personnel | General, every department, Command |
| Captain | Captain | General, every department, Command |
| CentCom | CentCom officials | General, every department, Command, CentCom |
| Syndicate | Nuclear Operatives | Syndicate |

Every headset is in the game. Most of these jobs aren't yet; each takes its headset from this table when it's added.

- **A head of staff has their own department and Command.** Only the Head of Personnel and the Captain hear every department. In /tg/ the Head of Personnel has only Service and Command; here they oversee the whole crew.
- **The Janitor wears the Civilian headset**, not the Service one they have in /tg/.

- **General** is the channel everyone shares, /tg/'s Common. It is grey; each other channel has its own colour.
- **Syndicate is the operatives' own.** They spawn with its headset, which has no General: they plan in private, but hear neither the crew nor station announcements. No other headset carries it, the Captain's included. /tg/ locks its operatives' headsets to the team channel the same way.
- **CentCom** is for Central Command's visitors, and the heads of staff don't hear it, as in /tg/.
- **Binary is for robots and the AI**, whose radio is part of them, so they need no headset. They also have General, every department and Command, but not Syndicate or CentCom. /tg/'s silicons share a binary channel and hear the station's too.
- **Announcements** (§8) reach every headset but the Syndicate's, and robots.
- **The compose box offers only the channels your headset carries.** A line for a channel it lacks, typed with a slash word or a radio key (§5) or sent after the headset came off, isn't sent, and you're told why. It is never spoken aloud instead: that would give away a private message.
- **The radio names you by the ID you present** (`id-access.md` §3), so a stolen card talks as its owner. Without one you are **"Unknown"**: listeners can't see you, so unlike a bubble it doesn't describe your outfit. Robots and the AI go by their own name.
- **Who hears no speech hears no radio** (§3): the deafened (`health.md` §5a), the unconscious, those in cardiac arrest and the dead, announcements included. What was said meanwhile is missed for good: it isn't in their log either (§9). The deafened can still talk on it.
- **Ghosts hear every channel and talk on none** (`observer.md` §2).

## 7. Non-diegetic channels

OOC, LOOC, dead chat, and admin messages get **their own column on the right edge of the screen**, apart from everything in-character: OOC isn't happening in-character at all. One addition (owner, 2026-12-14): a dead chat line also floats as a bubble over the ghost who said it, for the ghosts around it. Ghosts are seen only by ghosts, so the living never see these bubbles, and the line still lands in the column. Where a line appears tells you whether it's happening in the world, before you read a word: the bottom-left feed (§6, §9), subtitles and the action feed at the top (`action-messages.md` §5) are in-character; a line that comes up by itself on the right edge never is. Typography alone, in one shared feed, was the earlier answer — space is the stronger signal. Only the history you open yourself holds both, each line with its tag.

**The open column also keeps what you heard and saw done**, as SS13's one chat panel held everything: speech and radio lines (§9), and the action lines (`action-messages.md` §6; owner, 2026-12-27). They only join the history there. Live, they show over heads, in the feed and in the action feed, also when the column is set to always show. Action lines are in their own colour and smaller than the talk, and the open column shows only the newest few of them, fewer in a short panel, so the talk keeps its room. The tab reads CHAT for that reason.

**The column is quiet when idle.** A new line appears, then fades after a few seconds; with nothing new, the column is empty — minimal chrome, per `main-hud.md` §1 rule 3. A key or hovering the column brings back recent lines to read. A player setting keeps it always visible instead, for those who want it.

**Every line carries its channel.** A short tag and colour per channel (OOC, LOOC, DEAD, ADMIN), so four channels in one column stay distinct. In the lobby's Chat tab, where OOC is the default, OOC lines go untagged and the other channels keep their tag and a coloured edge. OOC and admin lines show the sender's **account name**, never their character, so OOC can't casually tie a player to who they're playing. LOOC shows both — "Marcus Voss (henk)" — since it's about the people around you.

**Admin messages can't be missed.** A message from an admin to you persists in the column until you dismiss it, with its own sound. In the open column older lines make way for it, talk included. Server and system notices (a round restarting, a bug-report confirmation) sit in the same column in neutral grey.

Each channel can be **filtered** out of the column, with the buttons on the open column, by a player who'd rather not see it; speech, radio and action lines have a button each. The same channels also live in the **Chat tab** of the lobby and the Escape menu, for longer reading.

- **OOC** — out of character, server-wide. **Rate-limited**: a player can't post more than a few messages in a short window, so a playtest's OOC stays readable.
- **LOOC** — local out of character: reaches players within about **10 m** of the speaker. For "sorry, lagged" and "how do I open this?" without breaking the scene for the whole server.
- **Dead chat** — ghosts and observers, plus admins; off for an admin while they play a living body unless they turn it on (`observer.md` §4).
- **Admin help** — a two-way conversation between one player and the admins (`admin-tools.md` §3). Admins also have an admin-only channel among themselves.

- **Admins can mute OOC mid-round** from the server settings (`round-config.md` §2) — a common guard against out-of-character coordination. LOOC, dead chat and admin messages are never muted by it.

**Out-of-character messages use the same compose box** (§5): the channel tag and slash words route them, and the box takes the destination channel's **colour** as well as its tag, so "you are typing in OOC" is unmistakable before you send — typing in the wrong world is the mistake worth designing against. `Shift+Tab` in the box switches to the out-of-character channels; the separate "talk OOC" key (F5) went on 2026-12-23. The open OOC column also has a field of its own at its foot, its channel picked from a menu of the same out-of-character channels and shown in that channel's colour (owner, 2026-12-16), like the chat input under SS13's chat panel, for answering while reading the history.

## 8. Communication modes

Shape, size, position, and icon carry the distinction between modes, not color alone — keeps it legible for colorblind players and avoids leaning on color for meaning the way the rest of this HUD already avoids doing.

- **Speak** — standard bubble, standard size and duration, three-tier distance/occlusion per §3.
- **Whisper** — privacy-preserving, not just quieter. No muffled tier: within a tight clear range (1.5 m) the listener reads it in full, outside that range they get nothing — the whole point of whispering is that content stays private. But fully invisible communication is exploitable (two people coordinating right next to a third with zero tell), so bystanders within a slightly wider notice range (3 m) see a presence-only cue — an ellipsis over the speaker, no text, enough to know something private is being said, never what. Nothing of a whisper goes through a wall or window.
- **Shout** — does double duty. Within an extended clear range (20 m), full text, same as speak but further out; garbled out to 30 m, and through a wall or window within 10 m. Beyond that range, players still get a non-verbal directional ping (screen-edge indicator, no words) — the mechanical equivalent of hearing someone yell without catching the words, useful for calling for help across distance. Shouts also get priority in the crowd cap (§4): if the room's at capacity and someone shouts, it bumps a normal speaker rather than competing on proximity alone, since the entire point of shouting is not getting lost in noise.
- **Radio** — screen-space chip with a consistent channel icon, regardless of which department channel.
- **Station announcements** — a banner at the top of the screen that reaches everyone wearing a headset, whichever it is except the Syndicate's, and every robot and ghost, wherever they are, with its own sound so it's noticed. Needing a headset is a deliberate departure from /tg/station, where an announcement reaches the whole crew: here it is one more thing the headset brings you, so losing it matters (issue #1913). Announcements are rare enough in this pass (the welcome once everyone has spawned, a late arrival by name and job, a nuclear device armed, `antagonist-content.md` §6, and a round ending) that one treatment serves all of them: a banner at the top that looks like nothing else on the HUD, framed in amber with its title on an amber band between chevrons that chase toward it, flashing three times as it lands, the line between two amber megaphone badges whose squares glow while it shows. A long message is set a size or two smaller so even the longest stays a few lines, and the banner never grows under the OOC column (owner, 2026-12-16). A player's announcement is signed with their name and the job on the ID they present, the job in its department's colour, as /tg/station's captain announcements name their sender; whoever holds the captain's card announces as the captain. The station's own messages are unsigned (owner, 2026-12-16). For now only admins can make one, with `/announce`, and they need no headset or body for it; the crew's way is the communications console, a later pass (issue #1913). An admin without a living body, a ghost or in the lobby, signs as Central Command, as /tg/ admins' announcements do, so a dead character's name isn't put on the banner. Separating urgent banners from routine notices is a later pass.
- **The station AI's voice** (the sound: owner, 2026-12-31; the rest is a prototype, not decided) — the station AI answers out loud from the camera nearest whoever speaks to it (`ai-cyborgs.md` §10; owner, 2026-12-31). It also reads announcements out loud as their banner shows, for now all of them, whoever wrote them. Its radio lines have no voice. By default it sounds like a calm person, not a robot (each player can pick one of three robotic sounds for themselves; owner, 2027-01-01): an even voice that waits a little too long between sentences and comes through a wall panel's small speaker (owner, 2027-01-01) and says "hull breach" exactly as it says "good morning". The alarm sounds carry the urgency. Proposed: it never sounds different when the AI is subverted, so the voice gives nothing away. /tg/'s announcer is a recorded human too (`welcome.ogg`), and its AI can speak announcements from recorded words (VOX); this one can say anything. The text stays the source of truth (§10): each player's own computer makes the voice from it, a player can turn it off, and without the voice installed the recorded clips play as before.

## 9. History / log

Everything heard gets logged, including muffled lines the player only partially caught — flagged as "(partially heard)" rather than silently dropped, the way a real half-caught sentence would stick with you. Whisper content a player wasn't in range for is not backfilled into their log (they didn't hear it; the presence-only cue is what they get). Nor is anything said while you were deaf or unconscious.

**The history is the chat window.** Open the column at the right edge (§7) and the last things you heard are there, among the out-of-character lines in the order they came. The **Chat tab** of the Escape menu goes further back and gives each line its time. This is where the exact-quote, investigation, and coordination use cases that made SS13's chat box valuable actually live. The feed's own scrollback was the earlier answer. In the playtest both players opened the chat to find what had been said (issue #2099), which is where SS13 keeps it, and one place to read back beats two.

- **A spoken line** is tagged LOCAL, WHISPER or SHOUT, with the name the speaker went by when you heard it: what the ID they presented said, or their look (§3). Reading back never tells more than listening did.
- **A radio line** has its channel's name and colour, and the name the feed gave its speaker (§6). Lines only you got there, such as a PDA message (`pda.md` §6), are kept with them.
- **Spoken lines get a rough location tag**, where you heard them.

## 10. Voice compatibility

This is about hearing each other; speaking instead of typing is §5's voice typing.

Nothing here assumes audio exists. If voice chat gets added later, it runs as an additional channel of the same speech event — the subtitle rendering, occlusion tiers, crowd cap, and log all keep working unchanged; voice supplies audio alongside the text that was already the source of truth. The station AI's spoken lines follow the same rule (`ai-cyborgs.md` §10).

## 11. Integration notes

| Comms element | Touches existing / needed system |
|---|---|
| Local speech, occlusion | Character positions, wall/collision geometry for the raycast |
| Crowd cap | Same restraint pattern as the alerts stack |
| Compose input | Intent module's modifier-chording |
| Emotes | What a body can do: `health.md`; cuffs and holds: `main-hud.md` §7 |
| Radio & channels | Headset and its issued access (`id-access.md`); ghosts (`observer.md` §2) |
| Admin help | `admin-tools.md` §3 |
| Dead chat | `observer.md` §4 |
| Out-of-character column placement | `main-hud.md` §4 |
| OOC mute | `round-config.md` §2 |
| Action lines on screen and in the chat window | `action-messages.md` §5–§6 |
| Announcements | `antagonist-content.md` §6, `round-end.md` |
| History | The chat window and the Chat tab (§7), beside the action lines (`action-messages.md` §6) |

## 12. Worked examples

**Coordinating quietly next to a third party:**

| Step | What happens | Comms state |
|---|---|---|
| 1 | Two crew members want to plan without a third overhearing | Both within ~1.5m of each other, one sends `Shift+Enter` |
| 2 | Whisper resolves | The two see full text; the third crew member, standing a bit further off but in notice range, sees a presence-only ellipsis icon over them — no text |
| 3 | Third party gets curious | Moves closer; if they enter the tight whisper range before the line ends, they'd see it too — otherwise it's already faded |

**Calling for help across a corridor:**

| Step | What happens | Comms state |
|---|---|---|
| 1 | Player is hurt, no one's in normal speaking range | Sends `Ctrl+Enter`: shout |
| 2 | Nearby crew within extended shout range | See the full bubble, larger and bolder than normal speech |
| 3 | Crew further out, beyond even shout's text range | See a directional screen-edge ping only — no words, but they know someone's calling from that direction |
| 4 | A packed room nearby was already at bubble cap | The shout bumps a lower-priority normal speaker's bubble to show instead |

## 13. Out of scope for this pass

- Free-text emotes (`*me leans on the counter`), emotes aimed at someone, faces that change, and emotes for creatures and ghosts (§5a)
- Actual voice chat implementation, if it's ever added (this doc only guarantees the text/subtitle system keeps working alongside it)
- Full physical speech propagation (pressure, vents, open doors modulating range) — a later hook (§3)
- Material-aware occlusion (glass vs. metal vs. vents transmitting differently) — every wall, window and closed door blocks the same (§3)
- Lip sync, head-turning, voice portraits, or other animation-driven "who's speaking" cues
- Announcing from a communications console (§8)
- Separate urgent banners and routine notices for announcements (§8)


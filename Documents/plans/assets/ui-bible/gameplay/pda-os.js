/*
 * SS3D UI bible: the home screen of the PDA and of computers (a prototype), after the owner's mockups of 2026-12-24.
 *
 * Drawn as HTML and clickable, like the Ward-Takahashi terminal (wt.js), whose effects it reuses through WtFx: the
 * start-up, lines that write themselves in, the glow on what is live, the afterglow of a changed reading and buttons that
 * reverse, here when pressed. wt.css draws them from the --wt-* colours, which each theme in pda-os.css sets.
 *
 * It sits in the machines' own window, as the SMES terminal does (owner, 2026-12-24): the SMES's frame and header, with this
 * for a screen. The header says which device it is and whether it has power, and closes it.
 *
 * The PDA is a touchscreen: a tap shows where it landed, and an app opens a moment later so the tap is seen. A computer has a
 * cursor of its own, a click that sounds, and apps that open on a double-click. Neither reacts to a pointer merely passing.
 */
(() => {
    'use strict';

    const { el, button, boot, typeIn, linger } = window.WtFx;
    const add = (parent, ...kids) => window.WtFx.add(parent, ...kids.filter(Boolean)); // so a part can be left out
    const ID = 'pda-os';
    const ICONS = '../../../../Assets/Art/Icons/';

    // SS3D-Art's role symbols, then solid Heroicons to go with them.
    // `size` in units, `access` (a card with any of these may download it) and `runs` (the only device it works on) are /tg/'s.
    // `at` is its place on the home screen, a column and a row; an app without one takes the first free place. `brief` names it there.
    const APPS = [
        { id: 'messaging', name: 'Messaging', icon: 'Pda/Civilian.png', at: [0, 0], kind: 'Device tools', size: 0, about: 'Write to someone else’s PDA.', holds: 'messages' },
        { id: 'notes', name: 'Notes', icon: 'Pda/Librarian.png', at: [1, 0], kind: 'Device tools', size: 2, about: 'Plain text, kept on this device.', holds: 'notes' },
        { id: 'settings', name: 'Settings', icon: 'Pda/Engineer.png', at: [0, 1], kind: 'System', size: 0, about: 'Theme, light, alerts and ID card.', system: true },
        { id: 'hub', name: 'Software Hub', icon: 'Heroicons/Solid/ShoppingBag.png', at: [1, 1], kind: 'System', size: 4, about: 'Gets, copies and removes apps.', system: true },
        { id: 'manifest', name: 'Crew manifest', brief: 'Manifest', icon: 'Heroicons/Solid/ClipboardList.png', at: [2, 0], kind: 'Device tools', size: 0, about: 'Everyone on the crew and their job.' },
        { id: 'pay', name: 'Pay', icon: 'Heroicons/Solid/Cash.png', at: [2, 1], kind: 'Device tools', size: 2, about: 'Your balance, your history, and sending credits.' },
        { id: 'chat', name: 'Chat rooms', icon: 'Heroicons/Solid/ChatAlt2.png', kind: 'Device tools', size: 8, about: 'Rooms anyone can open and join.' },
        { id: 'sensors', name: 'Suit sensors', icon: 'Heroicons/Solid/Heart.png', kind: 'Equipment', size: 5, access: ['Medical'], runs: 'pda', about: 'Points to crew whose suit sensors are on.' },
        { id: 'custodial', name: 'Custodial locator', brief: 'Custodial', icon: 'Heroicons/Solid/LocationMarker.png', kind: 'Equipment', size: 2, access: ['Service'], runs: 'pda', about: 'Points to mops, buckets and carts.' },
        { id: 'cards', name: 'Access control', icon: 'Heroicons/Solid/Identification.png', kind: 'Equipment', size: 8, access: ['Command'], about: 'Changes the job and access on an ID card.' },
        { id: 'arcade', name: 'Arcade', icon: 'Heroicons/Solid/Puzzle.png', kind: 'Games', size: 6, about: 'Outbomb Cuban Pete, made for small screens.' },
        { id: 'news', name: 'Newscaster', icon: 'Heroicons/Solid/Newspaper.png', kind: 'Games', size: 2, access: ['Service'], about: 'Read and post station news from anywhere.' },
        { id: 'secrecords', name: 'Security records', brief: 'Security', icon: 'Heroicons/Solid/ShieldCheck.png', kind: 'Security and records', size: 4, access: ['Security', 'Command'], runs: 'pda', about: 'The crew’s security records, to read.' },
        { id: 'medrecords', name: 'Medical records', brief: 'Medical', icon: 'Heroicons/Solid/DocumentReport.png', kind: 'Security and records', size: 4, access: ['Medical', 'Command'], runs: 'pda', about: 'The crew’s medical records, to read.' },
        { id: 'supermatter', name: 'Supermatter monitor', brief: 'Supermatter', icon: 'Heroicons/Solid/Sparkles.png', kind: 'Engineering', size: 5, access: ['Engineering'], about: 'The state of the supermatter crystal.' },
        { id: 'atmos', name: 'Atmospheric scan', brief: 'Atmos scan', icon: 'Heroicons/Solid/Cloud.png', kind: 'Engineering', size: 4, about: 'Reads the air around the device.' },
        { id: 'alarms', name: 'Alarm monitor', brief: 'Alarms', icon: 'Heroicons/Solid/Bell.png', kind: 'Engineering', size: 4, about: 'Fire, air and power alarms across the station.' },
        { id: 'grid', name: 'Power monitor', icon: 'Heroicons/Solid/LightningBolt.png', kind: 'Engineering', size: 8, access: ['Engineering'], runs: 'computer', about: 'Supply and demand on the wire below.' },
        { id: 'orders', name: 'Supply requests', brief: 'Supply', icon: 'Heroicons/Solid/Archive.png', kind: 'Supply', size: 10, runs: 'pda', about: 'Order from Cargo, paid by you or your department.' },
        { id: 'shipping', name: 'Shipping', icon: 'Heroicons/Solid/Tag.png', kind: 'Supply', size: 6, about: 'Tags crates, so a sale pays you a share.' },
        { id: 'bots', name: 'Robot control', brief: 'Robots', icon: 'Heroicons/Solid/Chip.png', kind: 'Science', size: 6, about: 'Simple orders for the station’s robots.' },
        { id: 'nuke', name: 'Nuclear disk finder', brief: 'Disk finder', icon: 'Heroicons/Solid/SearchCircle.png', kind: 'Syndicate', size: 5, runs: 'pda', syndicate: true, about: 'Points to the nuclear authentication disk.' },
        { id: 'flood', name: 'Traffic generator', brief: 'Traffic', icon: 'Heroicons/Solid/Rss.png', kind: 'Syndicate', size: 20, syndicate: true, about: 'Floods a relay until the network fails.' },
        { id: 'revelation', name: 'Revelation', icon: 'Heroicons/Solid/Fire.png', kind: 'Syndicate', size: 13, syndicate: true, about: 'Destroys the device it is opened on.' },
        // Never in the Hub: it is on one disk, and moves instead of being copied.
        { id: 'arcade-ez', name: 'Arcade Ez', icon: 'Heroicons/Solid/Star.png', kind: 'Games', size: 6, unique: true, about: 'A fan’s easier Arcade, against George Melon.' },
    ];
    const KINDS = { Syndicate: 'Exclamation', 'Device tools': 'DeviceMobile', Equipment: 'Identification', Games: 'Puzzle', 'Security and records': 'ShieldCheck', Engineering: 'LightningBolt', Supply: 'Archive', Science: 'Chip' };
    const STARTS = { computer: ['messaging', 'notes', 'settings', 'hub', 'manifest', 'pay'] };
    STARTS.pda = [...STARTS.computer, 'supermatter', 'atmos', 'alarms']; // an engineer's (pda.md §3)
    const ROOM = { pda: 64, computer: 128 };
    const DISK_ROOM = 16;
    const SPEED = { wired: 2, good: 1, low: 0.5, none: 0 }; // units a download gains...
    const STEP = 2000; // ...in this many ms
    // The card in the slot. An engineer's access, as in id-access.md §5, with the two levels nearly everyone has (§4).
    const CARD = { name: 'Max Martino', job: 'Station Engineer', access: ['Engineering', 'EVA', 'Maintenance', 'Crew'] };
    // Names and jobs only (pda.md §5). A department's head comes first.
    const CREW = {
        Command: [['Helena Voss', 'Captain'], ['Tomas Lindqvist', 'Head of Personnel']],
        Security: [['Ruth Okafor', 'Head of Security'], ['Dario Conti', 'Security Officer'], ['Mei Tanaka', 'Security Officer']],
        Engineering: [['Ivan Petrov', 'Chief Engineer'], ['Maria Santos', 'Station Engineer'], ['Max Martino', 'Station Engineer']],
        Medical: [['Ada Price', 'Medical Doctor'], ['Leo Fischer', 'Medical Doctor']],
        Science: [['Priya Nair', 'Research Director']],
        Cargo: [['Kofi Mensah', 'Cargo Technician']],
        Service: [['Sam Whitlock', 'Bartender'], ['Olga Reyes', 'Janitor']],
        Civilian: [['Jonah Hale', 'Assistant'], ['Wren Abbott', 'Assistant']],
    };
    // Whole looks (colours, font, buttons, background), as /tg/'s Themeify swaps style sheets; pda-os.css has one block for each.
    const THEMES = [
        { id: 'nanotrasen', name: 'Nanotrasen' },
        { id: 'dark', name: 'Dark' },
        { id: 'retro', name: 'Retro' },
        { id: 'terminal', name: 'Terminal' },
        { id: 'syndicate', name: 'Syndicate', hacked: true }, // only a hacked device offers it, as an emagged one does in /tg/
        { id: 'sample', name: 'Picture', sample: true }, // no real theme: shows that one may bring a picture
    ];
    // The PDA's built-in light, as in /tg/: a switch and a colour. /tg/ takes any colour that isn't dark; these stand in for its picker.
    const LIGHTS = { White: '#ffffff', Warm: '#ffd9a0', Red: '#ff6b6b', Green: '#7dff8e', Blue: '#7db4ff', Violet: '#d08bff' };
    // /tg/'s four signals.
    const SIGNALS = { wired: 'Network: wired', good: 'Network: good signal', low: 'Network: weak signal', none: 'No network signal' };
    const TAP = 260; // ms a tap is seen before it opens or closes something
    const CLICK = '../../../../Assets/Art/Sound/Furniture/Machines/TG/Click.ogg'; // /tg/'s, already in the game
    // The device decides the icons' size and how they open: large on the PDA, small on a computer (owner, 2026-12-24).
    const BASE = { app: null, page: null, theme: 'nanotrasen', hacked: false, light: false, lightColour: 'White', muted: false, device: 'pda', signal: 'good', minutes: 12 * 60, battery: 98, owner: 'Max Martino (Engineering)', get: null, disk: null };
    const FOUND = { disk: ['medrecords', 'arcade-ez'] }; // a disk someone left lying about
    const STATES = [
        ['home', 'PDA', {}],
        ['computer', 'computer', { device: 'computer', signal: 'wired' }],
        ['dark', 'dark theme', { theme: 'dark' }],
        ['retro', 'retro theme', { theme: 'retro' }],
        ['terminal', 'terminal theme', { theme: 'terminal' }],
        ['syndicate', 'hacked', { theme: 'syndicate', hacked: true }],
        ['picture', 'theme with a picture', { theme: 'sample' }],
        ['messaging', 'messaging', { app: 'messaging' }],
        ['conversation', 'conversation', { app: 'messaging', page: 0 }],
        ['mail', 'computer messaging', { app: 'messaging', device: 'computer', signal: 'wired' }],
        ['notes', 'notes', { app: 'notes' }],
        ['editor', 'computer notes', { app: 'notes', device: 'computer', signal: 'wired' }],
        ['settings', 'settings', { app: 'settings' }],
        ['settings-theme', 'settings: theme', { app: 'settings', page: 'theme' }],
        ['settings-pc', 'computer settings', { app: 'settings', device: 'computer', signal: 'wired' }],
        ['light', 'light on', { app: 'settings', page: 'light', light: true, lightColour: 'Warm' }],
        ['muted', 'muted', { muted: true }],
        ['low', 'low battery', { battery: 9 }],
        ['flat', 'flat battery', { battery: 0 }],
        ['weak', 'weak signal', { signal: 'low' }],
        ['no-signal', 'no signal', { signal: 'none', app: 'messaging', page: 0 }],
        ['no-id', 'no ID card', { owner: null, app: 'messaging' }],
        ['hub', 'software hub', { app: 'hub' }],
        ['hub-app', 'hub: an app', { app: 'hub', page: 'get/Science/bots' }],
        ['hub-loading', 'hub: downloading', { app: 'hub', page: 'get/Supply/orders', get: { id: 'orders', done: 3 } }],
        ['hub-waiting', 'hub: signal lost', { app: 'hub', page: 'get/Supply/orders', get: { id: 'orders', done: 3 }, signal: 'none' }],
        ['hub-full', 'hub: no space', { app: 'hub', page: 'get/Supply/orders', more: ['chat', 'arcade', 'bots', 'shipping', 'secrecords', 'medrecords'] }],
        ['hub-access', 'hub: no access', { app: 'hub', page: 'get/Security and records/secrecords' }],
        ['hub-no-signal', 'hub: no signal', { app: 'hub', signal: 'none' }],
        ['hub-remove', 'hub: an installed app', { app: 'hub', page: 'mine/notes' }],
        ['hub-disk', 'hub: a disk in', { app: 'hub', page: 'disk', ...FOUND }],
        ['hub-hacked', 'hub: hacked', { app: 'hub', page: 'get/Syndicate', theme: 'syndicate', hacked: true }],
        ['hub-pc', 'computer hub', { app: 'hub', device: 'computer', signal: 'wired', at: { tab: 'Get apps', kind: 'Engineering', pick: 'grid' } }],
        ['hub-pc-disk', 'computer hub: a disk in', { app: 'hub', device: 'computer', signal: 'wired', at: { tab: 'Data disk', side: 'disk', pick: 'arcade-ez' }, ...FOUND }],
        ['manifest', 'crew manifest', { app: 'manifest' }],
        ['manifest-pc', 'computer crew manifest', { app: 'manifest', device: 'computer', signal: 'wired' }],
        ['id', 'settings: ID card', { app: 'settings', page: 'id' }],
        ['id-pc', 'computer settings: ID card', { app: 'settings', device: 'computer', signal: 'wired', tab: 'ID card' }],
        ['off', 'shut down', { off: true }],
        ['boot', 'start-up', { boot: true }],
    ];

    const THREADS = [
        { name: 'Maria Santos', job: 'Station Engineer', unread: true, lines: [[false, '11:52', 'Meet me by the SMES. Not on radio.'], [true, '11:53', 'Two minutes.'], [false, '11:53', 'Bring insulated gloves.']] },
        { name: 'Ada Price', job: 'Medical Doctor', unread: true, lines: [[false, '11:31', 'Your scan is clean. Stay out of the engine room.']] },
        { name: 'Kofi Mensah', job: 'Cargo Technician', lines: [[true, '11:12', 'Any steel left?'], [false, '11:15', 'Two crates at the front desk.']] },
    ];
    // A note's first line is its name.
    const NOTES = ['East hall APC\nCell swapped at 11:40.', 'SMES 2\nInput is still down. Ask Santos.', 'RPED\nReturn it to the lathe room.'];

    const clock = m => [Math.floor(m / 60) % 24, m % 60].map(n => String(n).padStart(2, '0')).join(':');
    const mask = (e, file) => {
        e.style.maskImage = e.style.webkitMaskImage = `url("${ICONS}${file}")`;
        return e;
    };
    const icon = (cls, file) => mask(el('i', cls + ' pda-mask'), file);
    // The glow sits on a wrapper: a filter on the masked element itself would be cut off by its mask.
    const glyph = (cls, file) => add(el('span', cls + ' wt-lit-block'), mask(el('i', 'pda-mask'), file));
    const mark = (cls, s) => mask(el('span', cls + ' pda-mask'), s.theme === 'syndicate' ? 'Pda/Syndicate.png' : 'Pda/NanotrasenLogo.svg');
    // A weak signal lights only the inner arcs.
    function signal(kind) {
        const e = el('span', `pda-signal pda-signal--${kind} wt-lit-block`);
        e.setAttribute('role', 'img');
        e.setAttribute('aria-label', SIGNALS[kind]);
        const layer = (cls, file) => mask(el('i', cls + ' pda-mask'), file);
        if (kind === 'low') e.append(layer('is-faint', 'Heroicons/Outline/Wifi.png'));
        return add(e, layer('is-lit', { wired: 'Pda/NetworkWired.svg', none: 'Heroicons/Outline/StatusOffline.png' }[kind] || 'Heroicons/Outline/Wifi.png'));
    }

    // ── The apps: on the PDA an old phone's (a list whose rows open pages), on a computer the old desktop program ──
    const rows = (...all) => add(el('div', 'pda-rows'), ...all);
    const status = (...cells) => add(el('div', 'pda-status'), ...cells);
    const last = t => t.lines[t.lines.length - 1];
    const envelope = t => `Heroicons/Outline/${t.unread ? 'Mail' : 'MailOpen'}.png`;

    // Messaging: an inbox whose rows open a conversation; on a computer a mail program, the inbox over the open conversation.
    function messaging(s, does) {
        if (!s.owner) return add(el('div', 'wt-prompt'), el('span', 'wt-prompt__headline', 'Insert an ID card to read messages'));
        if (s.page !== null) {
            does.title(s.threads[s.page].name);
            return conversation(s, s.threads[s.page]);
        }
        if (!s.threads.length) return add(el('div', 'wt-prompt'), el('span', 'wt-prompt__headline', 'No messages'));
        s.threads.sort((a, b) => last(b)[1].localeCompare(last(a)[1])); // the newest first
        return s.device === 'pda' ? inbox(s, does) : mail(s);
    }

    function inbox(s, { open }) {
        return rows(...s.threads.map((t, i) => add(button('pda-row' + (t.unread ? ' is-unread' : ''), undefined, () => open(i)),
            icon('pda-row__icon', envelope(t)),
            add(el('div', 'pda-row__two'), el('span', 'pda-row__line', t.name), el('span', 'pda-row__line pda-row__sub', last(t)[2])),
            el('span', 'pda-row__now', last(t)[1]))));
    }
    function conversation(s, t, sent = () => {}) {
        t.unread = false;
        const lines = el('div', 'pda-thread__lines');
        const input = el('input', 'pda-input');
        const line = ([mine, time, words]) => add(el('div', 'pda-line' + (mine ? ' is-mine' : '')), el('span', 'pda-line__time', time), el('span', 'pda-line__words', words));
        const send = () => {
            const words = input.value.trim();
            if (!words || s.signal === 'none') return;
            const said = [true, clock(s.minutes), words];
            t.lines.push(said);
            const e = line(said);
            lines.append(e);
            typeIn(e, 0, '.pda-line > *');
            lines.scrollTop = lines.scrollHeight;
            input.value = '';
            sent();
        };
        lines.append(...t.lines.map(line));
        setTimeout(() => { lines.scrollTop = lines.scrollHeight; }); // once it is on the page: the newest is what one opens it for
        input.maxLength = 200;
        input.placeholder = s.signal === 'none' ? 'No signal: can’t send' : 'Message ' + t.name;
        // What has arrived can still be read.
        const post = button('pda-push', 'Send', send);
        input.disabled = post.disabled = s.signal === 'none';
        input.addEventListener('keydown', e => { if (e.key === 'Enter') send(); });
        return add(el('div', 'pda-thread'), lines, add(el('div', 'pda-compose'), input, post));
    }
    function mail(s) {
        const pane = el('div', 'pda-mail__pane');
        const count = el('span', 'pda-status__cell');
        const { choice, refresh } = choices();
        const show = [];
        const update = () => {
            show.forEach(f => f());
            const unread = s.threads.filter(t => t.unread).length;
            count.textContent = `${s.threads.length} conversations, ${unread} unread`;
        };
        const read = i => {
            s.thread = i;
            const t = s.threads[i];
            pane.replaceChildren(add(el('div', 'pda-mail__from'), el('span', '', t.name), el('span', 'pda-mail__job', t.job)), conversation(s, t, update));
            update();
        };
        const list = s.threads.map((t, i) => {
            const [mark, words, time] = [icon('pda-mail__mark', envelope(t)), el('span', 'pda-mail__words'), el('span', 'pda-mail__time')];
            const b = choice('pda-item pda-mail__row', 'option', () => s.thread === i, () => { read(i); typeIn(pane, 0, '.pda-line > *'); }, mark, el('span', 'pda-mail__name', t.name), words, time);
            show.push(() => {
                mask(mark, envelope(t));
                b.classList.toggle('is-unread', !!t.unread);
                [, time.textContent, words.textContent] = last(t);
            });
            return b;
        });
        read(s.thread);
        refresh();
        return add(el('div', 'pda-program'),
            add(el('div', 'pda-mail__list'), add(el('div', 'pda-mail__head'), el('span', 'pda-mail__mark'), el('span', 'pda-mail__name', 'From'), el('span', 'pda-mail__words', 'Last message'), el('span', 'pda-mail__time', 'Time')), ...list),
            pane, status(count, el('span', 'pda-status__cell', SIGNALS[s.signal])));
    }

    // Notes: a list whose rows open a note; on a computer a text editor with menus.
    const noteName = words => words.trim().split('\n')[0] || 'New note';
    const notes = (s, does) => {
        if (s.device === 'pda' && s.page !== null) return note(s, does);
        s.notes = s.notes.filter(n => n.trim()); // one left empty is not kept
        return s.device === 'pda' ? noteList(s, does) : editor(s, does);
    };
    // Deleting asks once more, on the button itself.
    function sure(b, ask, run, word = b.firstElementChild) {
        const calm = word.textContent;
        let asked = false;
        b.addEventListener('click', () => {
            if (asked) { run(); return; }
            asked = true;
            word.textContent = ask;
        });
        b.addEventListener('blur', () => { asked = false; word.textContent = calm; });
        return b;
    }
    const wordy = (cls, text, run) => add(button(cls, undefined, run || (() => {})), el('span', '', text));
    function sheetOfPaper(value, write) {
        const page = el('textarea', 'pda-page');
        page.value = value;
        page.spellcheck = false;
        page.setAttribute('aria-label', 'Note');
        page.addEventListener('input', () => write(page.value));
        return page;
    }
    function noteList(s, { open }) {
        const row = (file, name, run) => add(button('pda-row', undefined, run), icon('pda-row__icon', file), el('span', 'pda-row__name pda-row__line', name), icon('pda-row__more', 'Heroicons/Outline/ChevronRight.png'));
        return rows(row('Heroicons/Outline/PencilAlt.png', 'New note', () => { open(s.notes.length); }),
            ...s.notes.map((n, i) => row('Heroicons/Outline/DocumentText.png', noteName(n), () => open(i))));
    }
    // Only Save keeps what was written (owner, 2026-12-24); it shows once there is something to keep. On the PDA it closes the note too.
    const shown = (b, on) => { b.style.display = on ? '' : 'none'; };
    function note(s, { title, open }) {
        const i = s.page;
        const kept = s.notes[i]; // none yet for a new note
        let words = kept || '';
        const save = button('pda-push', 'Save', () => { s.notes[i] = words; open(null); });
        const show = () => { title(noteName(words)); shown(save, words !== (kept || '')); };
        show();
        const end = el('div', 'pda-note__end');
        if (kept !== undefined) end.append(sure(wordy('pda-push', 'Delete'), 'Tap again to delete', () => { s.notes.splice(i, 1); open(null); }));
        return add(el('div', 'pda-note'), sheetOfPaper(words, v => { words = v; show(); }), add(end, save));
    }
    function editor(s, { title, close }) {
        const draft = [...s.notes]; // what is written, in every note, until Save
        let at = 0;
        let wrap = true;
        const changed = () => draft.some((n, i) => n !== (s.notes[i] || ''));
        const keep = () => { s.notes = [...draft]; named(); page.focus(); };
        const save = button('pda-push pda-menus__save', 'Save', keep);
        const where = el('span', 'pda-status__cell');
        const page = sheetOfPaper('', v => { draft[at] = v; named(); });
        const named = () => {
            title(noteName(draft[at]) + ' - Notes');
            shown(save, changed());
        };
        const place = () => {
            const before = page.value.slice(0, page.selectionStart).split('\n');
            where.textContent = `Line ${before.length}, column ${before[before.length - 1].length + 1}`;
        };
        ['input', 'keyup', 'pointerup', 'focus'].forEach(name => page.addEventListener(name, () => setTimeout(place)));
        const read = i => {
            at = i;
            if (draft[at] === undefined) draft[at] = '';
            page.value = draft[at];
            page.setSelectionRange(0, 0);
            named();
            place();
        };
        const line = () => el('i', 'pda-menu__line');
        const item = (text, run, on, off) => {
            const b = add(button('pda-item', undefined, () => { shut(); run(); page.focus(); }), icon('pda-menu__tick', 'Heroicons/Outline/Check.png'), el('span', '', text));
            b.classList.toggle('is-ticked', !!on);
            b.disabled = !!off;
            return b;
        };
        const remove = () => {
            const b = add(button('pda-item', undefined, () => {}), add(el('span', 'pda-menu__sure'), el('span', '', 'Delete')));
            return sure(b, 'Click again to delete', () => { shut(); draft.splice(at, 1); s.notes.splice(at, 1); read(Math.max(0, at - 1)); page.focus(); });
        };
        const MENUS = {
            File: () => [item('New', () => read(draft.length)), item('Save', keep, false, !changed()), line(), ...draft.map((n, i) => item(noteName(n), () => read(i), i === at)), line(), remove(), item('Close', close)],
            Format: () => [item('Word wrap', () => { wrap = !wrap; page.classList.toggle('is-long', !wrap); }, wrap)],
        };
        const bar = el('div', 'pda-menus');
        const shut = () => bar.querySelectorAll('.pda-menu').forEach(m => { m.classList.remove('is-open'); m.querySelector('.pda-menu__list').replaceChildren(); });
        bar.append(...Object.entries(MENUS).map(([name, items]) => {
            const list = el('div', 'pda-menu__list');
            const menu = el('div', 'pda-menu');
            return add(menu, button('pda-menu__name', name, () => {
                const was = menu.classList.contains('is-open');
                shut();
                if (was) return;
                menu.classList.add('is-open');
                list.append(...items());
            }), list);
        }));
        bar.append(save);
        bar.addEventListener('focusout', e => { if (!bar.contains(e.relatedTarget)) shut(); });
        bar.addEventListener('keydown', e => { if (e.key === 'Escape') shut(); });
        read(0);
        return add(el('div', 'pda-program'), bar, page, status(where));
    }

    // ── The Software Hub: a list of pages on the PDA; on a computer a dialog with tabs, as old systems had for adding and removing programs ──
    const find = id => APPS.find(a => a.id === id);
    const total = ids => ids.reduce((sum, id) => sum + find(id).size, 0);
    const free = s => ROOM[s.device] - total(s.apps) - (s.get ? find(s.get.id).size : 0); // a download's room is kept for it
    const has = (s, a) => s.apps.includes(a.id);
    const loading = (s, a) => !!s.get && s.get.id === a.id;
    const without = (ids, a) => ids.filter(id => id !== a.id);
    const offered = s => APPS.filter(a => !a.system && !a.unique && (!a.syndicate || s.hacked));
    const kinds = s => Object.keys(KINDS).filter(k => offered(s).some(a => a.kind === k));
    const percent = s => Math.round(s.get.done / find(s.get.id).size * 100);
    const ONLY = { pda: 'Only on a PDA', computer: 'Only on a computer' };
    const gq = size => size + ' GQ'; // /tg/'s unit of storage, the gigaquad
    const lacks = 'Not enough space';
    // Why an app can't be put on this device: a word for lists, and a sentence. A disk asks for no network and no card.
    function bar(s, a, disk) {
        if (a.runs && a.runs !== s.device) return [ONLY[a.runs], ONLY[a.runs]];
        if (!disk && s.signal === 'none') return ['No signal', 'No signal'];
        if (!disk && a.access && !(s.owner && a.access.some(x => CARD.access.includes(x)))) return ['No access', `Needs a card with ${a.access.join(' or ')} access`];
        if (a.size > free(s)) return ['No space', lacks];
        if (!disk && s.get) return ['', `Wait for ${find(s.get.id).name} to finish`];
        return null;
    }
    function diskBar(s, a) {
        if (s.disk.includes(a.id)) return 'Already on the disk';
        const left = DISK_ROOM - total(s.disk);
        return a.size > left ? lacks : null;
    }
    const state = (s, a) => (has(s, a) ? 'Installed' : loading(s, a) ? 'Downloading' : (bar(s, a) || [''])[0]);
    function gauge(cls, share) {
        const fill = el('i');
        const e = add(el('div', 'pda-gauge wt-bar ' + cls), fill);
        e.set = x => fill.style.setProperty('--fill', x);
        e.set(share);
        return e;
    }
    const space = (used, of) => [gauge('', used / of), el('span', 'pda-space', `${used} of ${gq(of)} used`)];
    // A download's bar and what it says, kept current while it runs.
    function progress(s, live) {
        const line = el('span', 'pda-about__note');
        const e = gauge('', 0);
        const show = () => {
            if (!s.get) return;
            e.set(s.get.done / find(s.get.id).size);
            line.textContent = s.signal === 'none' ? `Waiting for a signal, ${percent(s)}%` : `Downloading, ${percent(s)}%`;
        };
        show();
        live(show);
        return [e, line];
    }
    // What can be done with an app, and a line on why not. `from` is 'disk' for one on the disk.
    function acts(s, a, { tapped, redraw, run, up, live }, from) {
        const push = (text, act, off) => {
            const b = button('pda-push', text, () => tapped(act));
            b.disabled = !!off;
            return b;
        };
        const again = s.device === 'pda' ? 'Tap again to remove' : 'Click again to remove';
        const remove = act => sure(wordy('pda-push', 'Remove'), again, () => tapped(act));
        const move = a.unique ? 'Move' : 'Copy';
        if (from === 'disk') {
            const no = has(s, a) ? 'Already on this device' : (bar(s, a, true) || [])[1];
            return { note: no || (a.unique ? 'Can’t be copied: it leaves the disk' : ''), buttons: [
                push(move + ' to device', () => { s.apps.push(a.id); if (a.unique) s.disk = without(s.disk, a); up(); }, no),
                remove(() => { s.disk = without(s.disk, a); up(); })] };
        }
        if (loading(s, a)) return { progress: progress(s, live), buttons: [push('Cancel', () => { s.get = null; redraw(); })] };
        if (!has(s, a)) {
            const no = (bar(s, a) || [])[1];
            return { note: no, bad: !!no, buttons: [push('Download', () => { s.get = { id: a.id, done: 0 }; redraw(); }, no)] };
        }
        const open = push('Open', () => run(a.id));
        if (a.system) return { note: 'Part of the system: can’t be removed', buttons: a.id === 'hub' ? [] : [open] };
        const buttons = [open, remove(() => {
            s.apps = without(s.apps, a);
            if (a.holds) s[a.id === 'notes' ? 'notes' : 'threads'] = [];
            up();
        })];
        const no = s.disk && diskBar(s, a);
        if (s.disk) buttons.push(push(move + ' to disk', () => { s.disk.push(a.id); if (a.unique) s.apps = without(s.apps, a); redraw(); }, no));
        return { note: a.holds ? `Removing it deletes its ${a.holds}` : no, buttons };
    }
    const file = name => `Heroicons/Outline/${name}.png`;
    const more = () => icon('pda-row__more', file('ChevronRight'));
    const insertDisk = (s, does) => button('pda-push', s.disk ? 'Eject disk' : 'Insert disk', () => does.tapped(() => { s.disk = s.disk ? null : [...FOUND.disk]; does.redraw(); }));

    function hub(s, does) {
        if (s.device !== 'pda') return installer(s, does);
        const [at, kind, id] = s.page ? s.page.split('/') : [];
        const app = at && find(at === 'get' ? id : kind);
        if (app) return appPage(s, app, does, at);
        if (at === 'get') {
            does.title(kind, file(KINDS[kind]));
            return rows(...offered(s).filter(a => a.kind === kind).map(a => appRow(s, a, state(s, a), does)));
        }
        if (at === 'mine') {
            does.title('On this device', file('DeviceMobile'));
            return rows(...s.apps.map(i => appRow(s, find(i), find(i).system ? 'System' : '', does)));
        }
        if (at === 'disk') return diskPage(s, does);
        const row = (name, pic, now, page) => add(button('pda-row', undefined, () => does.open(page)), icon('pda-row__icon', pic), el('span', 'pda-row__name', name), el('span', 'pda-row__now', now), more());
        return rows(
            add(el('div', 'pda-fact'), el('span', 'pda-fact__name', 'Storage'), ...space(total(s.apps), ROOM.pda)),
            s.get && add(button('pda-row', undefined, () => does.open('now/' + s.get.id)), icon('pda-row__icon', file('Download')),
                add(el('div', 'pda-row__two'), el('span', 'pda-row__line', find(s.get.id).name), ...progress(s, does.live).reverse()), more()),
            row('On this device', file('DeviceMobile'), s.apps.length + ' apps', 'mine'),
            row('Data disk', file('Save'), s.disk ? s.disk.length + ' apps' : 'None', 'disk'),
            el('div', 'pda-rows__head', 'Get apps'),
            ...(s.signal === 'none' ? [add(el('div', 'pda-fact'), el('span', '', 'No signal'))]
                : kinds(s).map(k => row(k, file(KINDS[k]), String(offered(s).filter(a => a.kind === k).length), 'get/' + k))));
    }
    const appRow = (s, a, now, does) => add(button('pda-row', undefined, () => does.open(s.page + '/' + a.id)), icon('pda-row__icon', a.icon),
        add(el('div', 'pda-row__two'), el('span', 'pda-row__line', a.name), el('span', 'pda-row__line pda-row__sub', gq(a.size))), el('span', 'pda-row__now', now), more());
    function appPage(s, a, does, from) {
        does.title(a.name, a.icon);
        const act = acts(s, a, does, from);
        return add(el('div', 'pda-about'),
            add(el('div', 'pda-about__top'), icon('pda-about__icon', a.icon),
                add(el('div', 'pda-about__words'), el('span', 'pda-about__text', a.about), el('span', 'pda-about__size', `${a.kind}, ${gq(a.size)}`))),
            add(el('div', 'pda-about__state'), ...(act.progress || [act.note && el('span', 'pda-about__note' + (act.bad ? ' danger' : ''), act.note)])),
            add(el('div', 'pda-about__end'), ...act.buttons));
    }
    // In the game the disk goes to your hand, and comes back by using it on the device, as the card does.
    function diskPage(s, does) {
        does.title('Data disk', file('Save'));
        if (!s.disk) return add(el('div', 'pda-slot'), add(el('div', 'pda-card is-empty'), el('span', '', 'No disk in the slot')), insertDisk(s, does));
        return add(el('div', 'pda-disk'), rows(
            add(el('div', 'pda-fact'), el('span', 'pda-fact__name', 'Storage'), ...space(total(s.disk), DISK_ROOM)),
            ...s.disk.map(i => appRow(s, find(i), has(s, find(i)) ? 'Installed' : '', does))),
        add(el('div', 'pda-disk__end'), insertDisk(s, does)));
    }

    function installer(s, does) {
        const at = s.at;
        const { choice, refresh } = choices();
        const pick = (change, then = does.redraw) => () => { Object.assign(at, change); then(); };
        const sheet = el('div', 'pda-sheet pda-install');
        const table = (apps, now) => add(el('div', 'pda-mail__list'),
            add(el('div', 'pda-mail__head'), el('span', 'pda-mail__mark'), el('span', 'pda-mail__words', 'Name'), el('span', 'pda-install__size', 'Size'), el('span', 'pda-install__state', 'State')),
            ...apps.map(a => choice('pda-item pda-mail__row', 'option', () => at.pick === a.id, pick({ pick: a.id }), icon('pda-mail__mark', a.icon), el('span', 'pda-mail__words', a.name), el('span', 'pda-install__size', gq(a.size)), el('span', 'pda-install__state', now(a)))));
        const details = (a, from) => {
            if (!a) return el('div', 'pda-install__app');
            const act = acts(s, a, { ...does, up: does.redraw }, from);
            return add(el('div', 'pda-install__app'), icon('pda-install__icon', a.icon),
                add(el('div', 'pda-install__words'), el('span', 'pda-install__name', a.name), el('span', '', a.about),
                    ...(act.progress ? [act.progress[1]] : [act.note && el('span', 'pda-about__note' + (act.bad ? ' danger' : ''), act.note)])),
                add(el('div', 'pda-install__end'), ...act.buttons));
        };
        const chosen = ids => (ids.includes(at.pick) ? find(at.pick) : null);
        const TABS = {
            'Get apps': () => {
                const apps = offered(s).filter(a => a.kind === at.kind);
                return [add(el('div', 'pda-install__lists'),
                    add(el('div', 'pda-items pda-install__kinds'), ...kinds(s).map(k => choice('pda-item', 'option', () => at.kind === k, pick({ kind: k, pick: null }), el('span', '', k)))),
                    table(apps, a => state(s, a))), details(chosen(apps.map(a => a.id)))];
            },
            'On this device': () => [table(s.apps.map(find), a => (a.system ? 'System' : 'Installed')), details(chosen(s.apps))],
            'Data disk': () => {
                const side = (name, id, ids, of) => add(el('div', 'pda-group pda-install__side'), el('span', 'pda-group__name', name),
                    add(el('div', 'pda-items'), ...ids.map(find).filter(a => !a.system).map(a => choice('pda-item', 'option', () => at.side === id && at.pick === a.id, pick({ side: id, pick: a.id }), icon('pda-mail__mark', a.icon), el('span', 'pda-install__of', a.name), el('span', '', gq(a.size))))),
                    add(el('div', 'pda-install__space'), ...space(total(ids), of)));
                const none = add(el('div', 'pda-group pda-install__side'), el('span', 'pda-group__name', 'Data disk'), add(el('div', 'pda-items pda-install__none'), el('span', '', 'No disk in the slot')), add(el('div', 'pda-install__space'), insertDisk(s, does)));
                const disk = s.disk ? side('Data disk', 'disk', s.disk, DISK_ROOM) : none;
                if (s.disk) disk.lastChild.append(insertDisk(s, does));
                const a = at.side === 'disk' ? s.disk && chosen(s.disk) : chosen(s.apps);
                return [add(el('div', 'pda-install__lists'), side('This device', 'device', s.apps, ROOM.computer), disk), details(a, at.side)];
            },
        };
        const tabs = add(el('div', 'pda-tabs'), ...Object.keys(TABS).map(name => choice('pda-tab', 'tab', () => at.tab === name, pick({ tab: name, pick: null, side: null }), el('span', '', name))));
        sheet.append(...TABS[at.tab]());
        refresh();
        const now = add(el('div', 'pda-status__cell pda-install__now'));
        if (s.get) now.append(el('span', '', find(s.get.id).name), progress(s, does.live)[0]);
        return add(el('div', 'pda-program'), add(el('div', 'pda-dialog'), tabs, sheet),
            status(add(el('div', 'pda-status__cell pda-install__now'), ...space(total(s.apps), ROOM.computer)), now, el('span', 'pda-status__cell', SIGNALS[s.signal])));
    }

    // ── The crew manifest: names and jobs by department; on a computer a table, sorted by the column clicked ──
    function manifest(s) {
        const stale = s.signal === 'none' && `No signal: this list is from ${clock(BASE.minutes - 4)}`; // it keeps the last one it had
        const all = Object.entries(CREW).flatMap(([department, crew]) => crew.map(([name, job]) => ({ name, job, department })));
        if (s.device === 'pda') {
            return rows(stale && el('div', 'pda-rows__head danger', stale), ...Object.entries(CREW).flatMap(([department, crew]) => [el('div', 'pda-rows__head', department),
                ...crew.map(([name, job]) => add(el('div', 'pda-fact pda-crew'), el('span', 'pda-crew__name', name), el('span', 'pda-row__now', job)))]));
        }
        const list = el('div', 'pda-mail__list pda-roll');
        let by = 'department';
        const show = () => {
            const crew = by === 'department' ? all : [...all].sort((a, b) => a[by].localeCompare(b[by]));
            list.replaceChildren(add(el('div', 'pda-mail__head'), ...['name', 'job', 'department'].map(c => {
                const b = add(button('pda-roll__cell pda-roll__sort', undefined, () => { by = c; show(); }), el('span', '', c[0].toUpperCase() + c.slice(1)), by === c && icon('pda-roll__down', file('ChevronDown')));
                b.setAttribute('aria-pressed', by === c);
                return b;
            })), ...crew.map(c => add(el('div', 'pda-roll__row'), el('span', 'pda-roll__cell', c.name), el('span', 'pda-roll__cell', c.job), el('span', 'pda-roll__cell', c.department))));
        };
        show();
        return add(el('div', 'pda-program'), list, status(el('span', 'pda-status__cell', all.length + ' crew'), el('span', 'pda-status__cell', stale || SIGNALS[s.signal])));
    }

    // ── Settings: an old phone's on the PDA (a list whose rows open pages), an old computer's on a computer (a dialog with tabs) ──
    const themes = s => THEMES.filter(t => (!t.hacked || s.hacked) && (!t.sample || s.theme === t.id));
    const themeName = s => THEMES.find(t => t.id === s.theme).name;
    // A theme's screen in small, drawn in that theme's colours.
    function mini(theme) {
        const glyphs = APPS.slice(0, 3).map((a, i) => {
            const e = icon('pda-mini__icon', a.icon);
            e.style.top = 8 + i * 30 + '%';
            return e;
        });
        return add(el('div', 'pda-mini pda-t-' + theme), el('i', 'pda-mini__bar'),
            add(el('div', 'pda-mini__desk'), mark('pda-mini__logo', { theme }), ...glyphs, add(el('div', 'pda-mini__window'), el('i', 'pda-mini__title'))),
            el('i', 'pda-mini__bar'));
    }
    function idCard(s) {
        if (!s.owner) return add(el('div', 'pda-card is-empty'), el('span', '', 'No card in the slot'));
        return add(el('div', 'pda-card'), el('i', 'pda-card__stripe'),
            add(el('div', 'pda-card__body'), add(el('div', 'pda-card__photo'), icon('', 'Heroicons/Outline/User.png')),
                add(el('div', 'pda-card__words'), el('span', 'pda-card__name', CARD.name), el('span', '', CARD.job))));
    }
    // In the game the card goes to your hand, and comes back by using it on the device; here one button does both.
    function idSlot(s, paint) {
        const page = el('div', 'pda-id');
        const show = () => {
            page.replaceChildren(add(el('div', 'pda-slot'), idCard(s), button('pda-push', s.owner ? 'Eject card' : 'Insert card', () => {
                s.owner = s.owner ? null : BASE.owner;
                paint();
                show();
            })));
            // Read-only: only an access console changes them (id-access.md §7).
            if (s.owner) page.append(add(el('div', 'pda-access'), el('div', 'pda-rows__head', 'Access'), add(el('div', 'pda-access__levels'), ...CARD.access.map(level => add(el('div', 'pda-access__level'), icon('pda-access__key', 'Heroicons/Outline/Key.png'), el('span', '', level))))));
        };
        show();
        return page;
    }
    const facts = s => [
        ['Device', s.device === 'pda' ? 'PDA' : 'Computer'],
        ['System', s.theme === 'syndicate' ? 'SYNDIX 1.0' : 'NT-OS 1.0'],
        ['User', s.owner || 'No ID card'],
        ['Network', { wired: 'Wired', good: 'Good signal', low: 'Weak signal', none: 'No signal' }[s.signal]],
    ].map(([name, value]) => add(el('div', 'pda-fact'), el('span', 'pda-fact__name', name), el('span', 'pda-fact__value', value)));
    // Buttons that show which of them is on. `kind` is what a reader calls them: radio, checkbox or option.
    function choices() {
        const all = [];
        const refresh = () => all.forEach(show => show());
        const choice = (cls, kind, on, pick, ...holds) => {
            const b = add(button(cls, undefined, () => { pick(); refresh(); }), ...holds);
            b.setAttribute('role', kind);
            const show = () => { b.classList.toggle('is-on', on()); b.setAttribute(kind === 'option' || kind === 'tab' ? 'aria-selected' : 'aria-checked', on()); };
            all.push(show);
            show();
            return b;
        };
        return { choice, refresh };
    }
    const tick = kind => el('i', 'pda-tick pda-tick--' + kind);

    const PAGES = {
        theme: { name: 'Theme', icon: 'Heroicons/Outline/ColorSwatch.png', now: themeName },
        light: { name: 'Light', icon: 'Heroicons/Outline/LightBulb.png', now: s => (s.light ? 'On' : 'Off') },
        alerts: { name: 'Alerts', icon: 'Heroicons/Outline/Bell.png', now: s => (s.muted ? 'Muted' : 'On') },
        id: { name: 'ID card', icon: 'Heroicons/Outline/Identification.png', now: s => (s.owner ? 'Inserted' : 'None') },
        about: { name: 'About', icon: 'Heroicons/Outline/InformationCircle.png', now: () => '' },
    };
    function phone(s, { paint, open, tapped, shutDown }) {
        if (!s.page) {
            const down = add(button('pda-row', undefined, () => {}), icon('pda-row__icon', 'Heroicons/Outline/Moon.png'), el('span', 'pda-row__name', 'Shut down'));
            return rows(...Object.entries(PAGES).map(([id, p]) => add(button('pda-row', undefined, () => open(id)),
                icon('pda-row__icon', p.icon), el('span', 'pda-row__name', p.name), el('span', 'pda-row__now', p.now(s)), icon('pda-row__more', 'Heroicons/Outline/ChevronRight.png'))),
                sure(down, 'Tap again to shut down', () => tapped(shutDown), down.lastElementChild));
        }
        const { choice } = choices();
        const row = (kind, name, on, pick, ...more) => choice('pda-row', kind, on, () => { pick(); paint(); }, tick(kind), el('span', 'pda-row__name', name), ...more);
        return {
            theme: () => rows(...themes(s).map(t => row('radio', t.name, () => s.theme === t.id, () => { s.theme = t.id; }, mini(t.id)))),
            light: () => rows(row('checkbox', 'Light on', () => s.light, () => { s.light = !s.light; }), el('div', 'pda-rows__head', 'Colour'),
                add(el('div', 'pda-rows__pair'), ...Object.entries(LIGHTS).map(([name, colour]) => {
                    const lamp = el('i', 'pda-lamp');
                    lamp.style.setProperty('--lamp', colour);
                    return row('radio', name, () => s.lightColour === name, () => { s.lightColour = name; }, lamp);
                }))),
            alerts: () => rows(row('radio', 'On', () => !s.muted, () => { s.muted = false; }), row('radio', 'Muted', () => s.muted, () => { s.muted = true; })),
            id: () => idSlot(s, paint),
            about: () => rows(...facts(s)),
        }[s.page]();
    }

    // Theme and alerts wait for OK or Apply, as such dialogs did; the card comes out at once.
    function dialog(s, { paint, close, shutDown }) {
        const draft = { theme: s.theme, muted: s.muted };
        const { choice, refresh } = choices();
        const sheet = el('div', 'pda-sheet');
        const apply = () => { Object.assign(s, draft); paint(); changed(); };
        const applies = button('pda-push', 'Apply', apply);
        const changed = () => { applies.disabled = Object.keys(draft).every(k => draft[k] === s[k]); };
        const group = (name, ...holds) => add(el('div', 'pda-group'), el('span', 'pda-group__name', name), ...holds);
        const monitor = el('div', 'pda-monitor__glass');
        const preview = () => monitor.replaceChildren(mini(draft.theme));
        preview();
        const TABS = {
            Display: () => add(el('div', 'pda-display'),
                add(el('div', 'pda-monitor'), add(el('div', 'pda-monitor__case'), monitor), el('i', 'pda-monitor__neck'), el('i', 'pda-monitor__foot')),
                group('Theme', add(el('div', 'pda-items'), ...themes(s).map(t => choice('pda-item', 'option', () => draft.theme === t.id, () => { draft.theme = t.id; preview(); changed(); }, el('span', '', t.name)))))),
            Sounds: () => group('Alerts', choice('pda-check', 'checkbox', () => !draft.muted, () => { draft.muted = !draft.muted; changed(); }, tick('checkbox'), el('span', '', 'Play a sound when a message arrives'))),
            'ID card': () => idSlot(s, paint),
            System: () => add(el('div', 'pda-system'), icon('pda-system__icon', 'Heroicons/Outline/DesktopComputer.png'), add(el('div', 'pda-system__facts'), ...facts(s),
                add(el('div', 'pda-system__end'), sure(wordy('pda-push', 'Shut down'), 'Click again to shut down', shutDown)))),
        };
        let tab = s.tab || 'Display';
        const show = () => { sheet.replaceChildren(TABS[tab]()); refresh(); };
        const tabs = add(el('div', 'pda-tabs'), ...Object.keys(TABS).map(name => choice('pda-tab', 'tab', () => tab === name, () => { tab = name; show(); }, el('span', '', name))));
        show();
        changed();
        return add(el('div', 'pda-dialog'), tabs, sheet, add(el('div', 'pda-dialog__end'), button('pda-push', 'OK', () => { apply(); close(); }), button('pda-push', 'Cancel', close), applies));
    }
    const settings = (s, does) => (s.device === 'pda' ? phone : dialog)(s, does);
    const DRAW = { messaging, notes, hub, manifest, settings };
    const undrawn = () => add(el('div', 'wt-prompt'), el('span', 'wt-prompt__headline', 'This app isn’t drawn yet'));
    // What a button holds, not the button: one still being written in would miss its click.
    const LINES = '.pda-app > *, .pda-window__title > *, .pda-line > *, .pda-row > *, .pda-fact > *, .pda-card > *, .pda-item > *, .pda-page, .pda-about > *, .pda-install__app > *, .pda-roll__row > *, .pda-access__level > *, .wt-prompt > *';

    const click = new Audio(CLICK);
    click.preload = 'auto';
    function clickSound() {
        const c = click.cloneNode(); // so a double-click is heard twice
        c.volume = 0.16; // the file is recorded loud
        c.play().catch(() => {});
    }

    // On the PDA a long list is pulled, as on a phone: it follows the finger, glides on when let go, and gives a little at its ends.
    const LISTS = '.pda-page, .pda-rows, .pda-thread__lines, .pda-access__levels, .pda-home';
    function pulling(frame) {
        let list = null; // the one held, or still gliding
        let [at, most, speed, held, pulled, frameId] = [0, 0, 0, false, false, 0];
        let ends = [0, 0]; // its own padding, which stretches past either end
        const within = () => Math.min(Math.max(at, 0), most);
        const show = () => {
            const over = at - within();
            list.style.paddingTop = over < 0 ? ends[0] - over + 'px' : '';
            list.style.paddingBottom = over > 0 ? ends[1] + over + 'px' : '';
            list.scrollTop = within() + Math.max(over, 0);
        };
        const stop = () => {
            cancelAnimationFrame(frameId);
            if (list && list.isConnected) { at = within(); show(); }
            list = null;
        };
        const glide = then => now => {
            if (held || !list) return;
            if (!list.isConnected) { list = null; return; }
            const time = Math.min(now - then, 40);
            at += speed * time;
            speed *= 0.95 ** (time / 16);
            if (at !== within()) {
                speed *= 0.6 ** (time / 16);
                at += (within() - at) * (1 - 0.82 ** (time / 16));
            }
            if (Math.abs(speed) < 0.02 && Math.abs(at - within()) < 0.5) { stop(); return; }
            show();
            frameId = requestAnimationFrame(glide(now));
        };
        frame.addEventListener('pointerdown', e => {
            pulled = !!list && Math.abs(speed) > 0.1; // a touch that stops a moving list presses nothing
            stop();
            const under = e.target.closest(LISTS);
            if (!under || under.scrollHeight <= under.clientHeight + 1) return;
            list = under;
            held = true;
            speed = 0;
            most = list.scrollHeight - list.clientHeight;
            at = list.scrollTop;
            const style = getComputedStyle(list);
            ends = [parseFloat(style.paddingTop), parseFloat(style.paddingBottom)];
            const scale = frame.offsetWidth / frame.getBoundingClientRect().width;
            const from = at;
            let last = [e.clientY, e.timeStamp];
            const move = m => {
                const gone = (e.clientY - m.clientY) * scale;
                if (!pulled && Math.abs(gone) < 8) return; // still a tap
                pulled = true;
                if (list.selectionStart !== undefined) list.selectionEnd = list.selectionStart; // a pull over a note selects nothing
                const time = m.timeStamp - last[1];
                if (time > 0) speed = 0.6 * (last[0] - m.clientY) * scale / time + 0.4 * speed;
                last = [m.clientY, m.timeStamp];
                at = from + gone;
                const over = at - within();
                at = within() + over / (2 + Math.abs(over) / 110); // harder the further it goes, and never past 110
                show();
            };
            const drop = u => {
                ['pointerup', 'pointercancel'].forEach(name => window.removeEventListener(name, drop));
                window.removeEventListener('pointermove', move);
                held = false;
                if (u.timeStamp - last[1] > 80) speed = 0; // it was held still
                frameId = requestAnimationFrame(glide(performance.now()));
            };
            window.addEventListener('pointermove', move);
            ['pointerup', 'pointercancel'].forEach(name => window.addEventListener(name, drop));
        });
        // Letting go of a pulled list isn't a tap on the row under the finger.
        frame.addEventListener('click', e => { if (pulled && e.detail) { e.stopImmediatePropagation(); e.preventDefault(); } }, true);
    }

    // `shell` is the window it is in: its header shows the power and the PDA's light.
    function screen(stateId, shell) {
        const s = { ...BASE, thread: 0, threads: JSON.parse(JSON.stringify(THREADS)), notes: [...NOTES], ...JSON.parse(JSON.stringify(STATES.find(x => x[0] === stateId)[2])) };
        s.apps = [...STARTS[s.device], ...(s.more || [])];
        s.at = s.at || { tab: 'Get apps', kind: 'Device tools', pick: null }; // where a computer's Hub is
        const touch = s.device === 'pda';
        const root = el('div', `wt pda pda--${touch ? 'touch' : 'mouse'}` + (s.boot ? ' wt--boot-only' : ''));
        const frame = el('div', 'pda-frame');
        const time = el('span', 'pda-bar__text wt-lit', clock(s.minutes));
        const battery = el('span', 'pda-bar__text pda-bar__battery wt-lit', s.battery + '%');
        const user = el('span', 'pda-bar__text pda-bar__user wt-lit');
        const sign = (pic, says) => {
            const e = add(el('span', 'pda-signal wt-lit-block'), mask(el('i', 'pda-mask'), pic));
            e.setAttribute('role', 'img');
            e.setAttribute('aria-label', says);
            return e;
        };
        const muted = sign('Heroicons/Outline/VolumeOff.png', 'Alerts muted');
        const getting = sign('Heroicons/Outline/Download.png', 'Downloading');
        const leave = button('pda-exit wt-lit', '', () => tapped(() => { if (s.page !== null) up(); else if (s.app) go(null); else closed(); }));
        const body = el('div', 'pda-body');
        const back = el('div', 'pda-back');

        const paint = () => {
            THEMES.forEach(t => root.classList.toggle('pda-t-' + t.id, t.id === s.theme));
            back.replaceChildren(mark('pda-back__logo', s));
            shell.classList.toggle('is-lit', s.light && s.battery > 0 && !s.off);
            shown(muted, s.muted);
            shown(getting, s.get);
            user.textContent = s.owner ? 'User: ' + s.owner : 'No ID card';
            shell.style.setProperty('--lamp', LIGHTS[s.lightColour]);
            battery.classList.toggle('danger', s.battery <= 15);
        };
        // Row by row, four across on the PDA and six on a computer.
        // A computer fills down each column, as a desktop does. The PDA fills across, around the apps with a place of their own.
        const spots = () => {
            if (!touch) return s.apps.map((id, i) => [find(id), [Math.floor(i / 5), i % 5]]);
            const taken = s.apps.map(id => find(id).at).filter(Boolean).map(String);
            const across = 4;
            let next = 0;
            return s.apps.map(id => {
                const a = find(id);
                if (a.at) return [a, a.at];
                while (taken.includes(String([next % across, Math.floor(next / across)]))) next++;
                return [a, [next % across, Math.floor(next++ / across)]];
            });
        };
        const home = () => add(el('div', 'pda-home'), ...spots().map(([a, at]) => {
            // A keyboard's Enter is a click with no count, and opens on either device.
            const b = add(button('pda-app', undefined, e => { if (touch || !e.detail) tapped(() => go(a.id)); }), glyph('pda-app__icon', a.icon), el('span', 'pda-app__name wt-lit', a.brief || a.name));
            b.style.setProperty('--col', at[0]);
            b.style.setProperty('--row', at[1]);
            if (!touch) b.addEventListener('dblclick', () => go(a.id));
            return b;
        }));
        const app = a => {
            const page = (a.id === 'settings' && PAGES[s.page]) || a;
            const name = el('span', 'pda-window__name', page.name);
            const picture = icon('pda-window__icon', page.icon);
            const title = add(el('div', 'pda-window__title'), picture, name);
            if (!touch) {
                const x = add(button('pda-window__close', undefined, () => go(null)), icon('', 'Heroicons/Outline/X.png'));
                x.setAttribute('aria-label', 'Close');
                title.append(x);
            }
            const does = {
                paint, tapped, redraw, up, shutDown,
                open: id => tapped(() => go(a.id, id)),
                close: () => go(null),
                run: id => go(id),
                live: show => live.push(show),
                title: (text, pic) => { name.textContent = text; if (pic) mask(picture, pic); },
            };
            return add(el('div', 'pda-window pda-window--' + a.id), title, add(el('div', 'pda-window__body'), (DRAW[a.id] || undrawn)(s, does)));
        };
        // On the PDA, wait until the tap has been seen; a second tap meanwhile does nothing.
        let waiting = false;
        function tapped(run) {
            if (!touch) { run(); return; }
            if (waiting) return;
            waiting = true;
            setTimeout(() => { waiting = false; run(); }, TAP);
        }
        let live = []; // what shows a download's progress on the page now open
        function draw() {
            live = [];
            body.replaceChildren(s.app ? app(find(s.app)) : home());
            paint();
        }
        // The same page with what has changed, where it was scrolled to.
        function redraw() {
            const lists = () => [...body.querySelectorAll('.pda-rows, .pda-items, .pda-mail__list, .pda-home')];
            const were = lists().map(e => e.scrollTop);
            draw();
            lists().forEach((e, i) => { e.scrollTop = were[i] || 0; });
        }
        // Out of a page to the one that lists it, where it was left.
        const left = {};
        const spot = () => `${s.app}/${s.page}`;
        function up() {
            const above = String(s.page).split('/').slice(0, -1).join('/');
            go(s.app, ['', 'get', 'now'].includes(above) ? null : above);
            const list = body.querySelector(LISTS);
            if (list) list.scrollTop = left[spot()] || 0;
        }
        function go(id, page = null, delay = 0) {
            const list = body.querySelector(LISTS);
            if (list) left[spot()] = list.scrollTop;
            s.app = id;
            s.page = page;
            draw();
            // One place to leave from: out of a page, then the app, then the PDA.
            leave.textContent = id ? 'Back' : 'Exit';
            typeIn(body, delay, LINES);
        }
        function start() {
            frame.querySelectorAll('.wt-boot, .pda-off').forEach(e => e.remove());
            if (!s.battery) { flat(); return; }
            if (s.off) { shutDown(); return; }
            go(s.app, s.page, 0.4);
            const screen = boot(mark('wt-boot__logo', s), s.theme === 'syndicate' ? 'SYNDICATE' : 'NANOTRASEN', [s.theme === 'syndicate' ? 'SYNDIX 1.0' : 'NT-OS 1.0', 'ROM CHECK .......... OK',
                'ID CARD ' + (s.owner ? '............ OK' : '.......... NONE'), 'NETWORK ' + { wired: '......... WIRED', good: '............ OK', low: '.......... WEAK', none: '..... NO SIGNAL' }[s.signal]]);
            screen.addEventListener('click', () => typeIn(body, 0, LINES));
            frame.append(screen);
        }
        const power = shell.querySelector('.diegetic-device-shell__power-label');
        const powered = { tone: power.dataset.tone, holds: [...power.childNodes] };
        function dark(says, tone) {
            shell.classList.add('diegetic-device-shell--unpowered');
            power.dataset.tone = tone;
            power.textContent = says;
            s.get = null; // a download is lost, as in /tg/
            paint();
        }
        // An empty cell: a dead screen, and the header says why, as on a machine without power.
        function flat() {
            dark('No power', 'danger');
            frame.append(el('div', 'pda-off'));
        }
        const press = touch ? 'Tap' : 'Click';
        // Shut down, it saves its charge. In the game the window closes, and using the device again turns it on; here a click does.
        function shutDown() {
            s.off = true;
            dark('Off', '');
            frame.append(button('pda-off', `Shut down. ${press} to turn it on`, () => {
                s.off = false;
                [s.app, s.page] = [null, null];
                shell.classList.remove('diegetic-device-shell--unpowered');
                if (powered.tone === undefined) delete power.dataset.tone; else power.dataset.tone = powered.tone;
                power.replaceChildren(...powered.holds);
                paint();
                start();
            }));
        }
        // Exit, or the window's own close, only closes the window: it stays on, as it was, and a download carries on.
        function closed() {
            if (frame.querySelector('.pda-off')) return;
            const shut = button('pda-off', `Closed. ${press} to open it again`, () => shut.remove());
            frame.append(shut);
        }

        // Where the pointer is on the screen, whatever size the page draws it at.
        const place = (e, at) => {
            const box = frame.getBoundingClientRect();
            const scale = frame.offsetWidth / box.width;
            at.style.left = (e.clientX - box.left) * scale - frame.clientLeft + 'px';
            at.style.top = (e.clientY - box.top) * scale - frame.clientTop + 'px';
        };
        if (touch) {
            pulling(frame);
            // Only a tap shows: a ring where it landed, and the button lit. Held still, a button lights early; a drag shows nothing.
            let down = null;
            const dragged = e => Math.hypot(e.clientX - down.clientX, e.clientY - down.clientY) * frame.offsetWidth / frame.getBoundingClientRect().width >= 8;
            frame.addEventListener('pointerdown', e => {
                const b = e.target.closest('.wt-button');
                down = e;
                const light = setTimeout(() => { if (b) b.classList.add('is-touched'); }, 120);
                const off = () => {
                    clearTimeout(light);
                    if (b) b.classList.remove('is-touched');
                    window.removeEventListener('pointermove', move);
                    ['pointerup', 'pointercancel'].forEach(name => window.removeEventListener(name, off));
                };
                const move = m => { if (dragged(m)) off(); };
                window.addEventListener('pointermove', move);
                ['pointerup', 'pointercancel'].forEach(name => window.addEventListener(name, off));
            });
            frame.addEventListener('click', e => {
                if (!e.detail || !down) return; // a keyboard's
                const b = e.target.closest('.wt-button');
                if (!b && dragged(e)) return;
                const ring = el('i', 'pda-tap');
                place(e, ring);
                ring.addEventListener('animationend', () => ring.remove());
                frame.append(ring);
                if (!b) return;
                b.classList.add('is-touched');
                setTimeout(() => b.classList.remove('is-touched'), TAP);
            }, true);
        } else {
            const cursor = el('i', 'pda-cursor');
            frame.append(cursor);
            const move = e => {
                place(e, cursor);
                cursor.classList.toggle('is-text', !!e.target.closest('input, textarea'));
            };
            frame.addEventListener('pointermove', move);
            frame.addEventListener('pointerdown', e => {
                move(e);
                clickSound();
                const picked = e.target.closest('.pda-app');
                body.querySelectorAll('.pda-app').forEach(b => b.classList.toggle('is-on', b === picked));
            });
        }

        // Time runs fast here (a minute every 6 s), to show the old reading fade behind the new one.
        const running = setInterval(() => {
            if (!root.isConnected) { clearInterval(running); return; }
            const old = clock(s.minutes++);
            time.textContent = clock(s.minutes);
            linger(time, old);
            if (s.minutes % 5 === 0 && s.battery && !s.off) {
                const was = s.battery-- + '%';
                battery.textContent = s.battery + '%';
                linger(battery, was);
                paint();
                if (!s.battery) flat();
            }
        }, 6000);
        // At /tg/'s own pace. It carries on under any app, or with the window closed.
        const downloading = setInterval(() => {
            if (!root.isConnected) { clearInterval(downloading); return; }
            if (!s.get) return;
            const { size } = find(s.get.id);
            if (s.get.done >= size) {
                s.apps.push(s.get.id);
                s.get = null;
                if (!s.app || s.app === 'hub') redraw(); else paint();
                return;
            }
            s.get.done = Math.min(size, s.get.done + SPEED[s.signal]);
            live.forEach(show => show());
        }, STEP);

        add(frame, add(el('div', 'pda-bar'), time, add(el('div', 'pda-bar__right'), getting, muted, signal(s.signal), battery)), add(el('div', 'pda-desk'), back, body), add(el('div', 'pda-bar pda-bar--bottom'), user, leave));
        paint();
        start();
        const header = shell.querySelector('.diegetic-device-shell__chassis-header');
        if (touch) header.insertBefore(el('i', 'pda-led'), header.querySelector('.diegetic-device-shell__power-group'));
        header.querySelector('.diegetic-device-shell__close').addEventListener('click', closed);
        return add(root, frame);
    }

    // The machines' window: the SMES's, renamed, with its screen swapped.
    const nominal = window.GP_TREES.smes.find(x => x.id === 'nominal');
    window.GP_TREES[ID] = STATES.map(([id, label]) => ({ ...JSON.parse(JSON.stringify(nominal)), id, label, crop: [546, 200, 828, 680], img: null, note: '' }));

    const render = window.GpRender.render;
    window.GpRender.render = (canvas, state, surface) => {
        if (surface.id !== ID) return render(canvas, state, surface);
        render(canvas, { ...state, id: 'nominal' }, { id: 'smes' }); // so the dressing gives it that header
        const shell = canvas.querySelector('.diegetic-device-shell');
        const pda = (STATES.find(x => x[0] === state.id)[2].device || BASE.device) === 'pda';
        shell.classList.replace('diegetic-device-shell--smes', 'diegetic-device-shell--pda-os');
        shell.dataset.cat = 'access';
        shell.querySelector('.diegetic-device-shell__model-label .u-text__run').textContent = pda ? 'PDA' : 'COMPUTER';
        mask(shell.querySelector('.gp-device'), pda ? 'Heroicons/Outline/DeviceMobile.png' : 'Heroicons/Outline/DesktopComputer.png');
        shell.querySelector('.connection-status-row').remove(); // the screen's own bar shows its network
        const host = shell.querySelector('.diegetic-device-shell__screen');
        host.classList.add('wt-host');
        host.replaceChildren(screen(state.id, shell));
        return undefined;
    };
})();

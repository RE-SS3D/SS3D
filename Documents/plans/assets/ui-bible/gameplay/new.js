/*
 * SS3D UI bible: the screens the design calls for that the game doesn't have yet.
 *
 * Nothing here was captured. Each state is written as the same kind of tree trees.js holds, out of the shared parts the
 * shipped machines use (shell, section, button, switch, badge, status chip), so skin.css, layout.css and motion.css
 * style them as they style the redraws; new.css lays out what is new. Content follows Documents/design/*; names and
 * numbers are examples. The trees are added to GP_TREES, so the cards draw them like any other surface.
 */
(() => {
    'use strict';

    // ══ Trees ═══════════════════════════════════════════════════════════════
    const nd = (t, cls, kids = [], extra = {}) => ({ t, c: cls ? cls.split(' ').filter(Boolean) : [], free: true, k: kids.flat().filter(Boolean), ...extra });
    const box = (cls, ...kids) => nd('VisualElement', cls, kids);
    const row = (cls, ...kids) => box('n-row ' + cls, ...kids);
    const col = (cls, ...kids) => box('n-col ' + cls, ...kids);
    const txt = (cls, text, extra) => nd('Label', cls, [], { x: String(text), font: 'body', ...extra });
    const cap = (cls, text, extra) => txt(cls, text, { font: 'arcade', ...extra });
    const ic = (name, cls = '') => ({ icon: name, c: cls.split(' ').filter(Boolean) });
    const with_ = (node, extra) => Object.assign(node, extra);
    const cat = (name, node) => with_(node, { attr: { ...(node.attr || {}), cat: name } });
    const dept = (name, node) => with_(node, { attr: { ...(node.attr || {}), dept: name } });
    const vars = (v, node) => with_(node, { vars: { ...(node.vars || {}), ...v } });
    // An icon and a few words on one line.
    const lbl = (icon, text, cls = '') => row('n-lbl ' + cls, icon && ic(icon), txt('n-lbl__text', text));
    const tag = (icon, text, tone = '') => row('n-tag' + (tone ? ' n-tag--' + tone : ''), icon && ic(icon), cap('n-tag__text', text));

    const btn = (text, icon, variant = '', { off, cls = '' } = {}) => nd('SteelButton', `steel-button ${variant ? 'steel-button--' + variant : ''} ${cls}`, [
        nd('Button', 'steel-button__control gp-icontext' + (off ? ' u-disabled' : '') + (text ? '' : ' n-iconbtn'), [icon && ic(icon)],
            { x: text, font: 'arcade', s: { ta: 'MiddleCenter' } }),
    ]);
    const toggle = on => nd('ToggleSwitch', 'toggle-switch' + (on ? ' toggle-switch--on' : ''), [
        cap('toggle-switch__label', on ? 'ON' : 'OFF'),
        box('toggle-switch__track' + (on ? ' toggle-switch__track--on' : ''), box('toggle-switch__thumb')),
    ]);
    const badge = (text, tone = 'neutral', icon) => nd('StatusBadge', 'status-badge n-badge tone-' + tone, [icon && ic(icon), cap('status-badge__label', text)]);
    const bar = (fraction, tone = 'ok', cls = '') => box(`n-bar n-bar--${tone} ${cls}`, vars({ '--at': Math.round(fraction * 100) + '%' }, box('n-bar__fill')));
    // A row of equal choices, the picked one the white plate.
    const seg = (items, on, cls = '') => row('n-seg ' + cls, items.map((it, i) => {
        const [text, icon] = [].concat(it);
        return row('n-seg__item' + (i === on ? ' is-on' : ''), icon && ic(icon), text && cap('n-seg__text', text));
    }));

    const section = (title, icon, category, ...kids) => cat(category, nd('PanelSection', 'panel-section', [
        box('panel-section__clip',
            box('panel-section__header', nd('Label', 'panel-section__header-title gp-icontext', [icon && ic(icon)], { x: title, font: 'arcade' })),
            box('panel-section__content', ...kids)),
    ]));

    const identity = (title, sub) => box('device-identity-block', cap('device-identity-block__title', title), sub && txt('device-identity-block__subtitle', sub));
    const chip = (tone, headline, words) => box('glanceable-status-chip tone-bg-' + tone,
        cap('glanceable-status-chip__headline', headline), words && txt('glanceable-status-chip__right', words));

    // The shared machine device. `key` picks the icon and category (dress.js SHELLS); `title` and `state` share a row.
    const shell = (key, model, { power = true, title, sub, state, width } = {}, ...body) => vars({ '--n-w': width + 'px' },
        nd('DiegeticDeviceShell', `diegetic-device-shell diegetic-device-shell--${key} n-device`, [
            box('diegetic-device-shell__chassis-header',
                box('diegetic-device-shell__model-group', cap('diegetic-device-shell__model-label', model)),
                box('diegetic-device-shell__power-group',
                    nd('StatusDot', 'status-dot tone-' + (power ? 'success' : 'danger')),
                    cap('diegetic-device-shell__power-label', power ? 'PWR OK' : 'NO PWR')),
                nd('Button', 'diegetic-device-shell__close', [], { x: '×', font: 'body', s: { ta: 'MiddleCenter' } })),
            box('diegetic-device-shell__bezel', box('diegetic-device-shell__screen',
                title && row('n-titlerow', identity(title, sub), state),
                box('n-body' + (power ? '' : ' n-body--off'), ...body))),
        ]));

    // The sheets the shipped machines load, so their parts lay out as in game.
    const SHEETS = () => window.GP_TREES.apc[0].roots[0].sh;

    // ══ States ══════════════════════════════════════════════════════════════
    const FRAME = [1920, 1080];
    // A state: its content centred in a crop of the frame (or placed by its own class), over a world backdrop.
    function state(id, label, [w, h], content, { world = 'blur', at, place = 'center', note } = {}) {
        const [x, y] = at || [Math.round((FRAME[0] - w) / 2), Math.round((FRAME[1] - h) / 2)];
        const root = nd('TemplateContainer', 'n-stage n-stage--' + place, [content], { r: [x, y, w, h], sh: null });
        root.sh = SHEETS();
        return { id, label, crop: [x, y, w, h], world, img: null, note, roots: [root] };
    }

    const SCREENS = {};
    // Built when first asked for: they need trees.js loaded and nothing else.
    const define = (id, build) => { SCREENS[id] = build; };

    // ══ Handhelds ═══════════════════════════════════════════════════════════
    // The PDA: a held device with the ID inside it. Tabs for what other designs already promised it.
    // The page window, as the game draws it (PaperEditorView.cs: inline styles, no stylesheet yet). The sheet sits on a
    // dark panel with a shadow, sized to 80 % of the screen's height; the toolbar beside it holds the utensil's ink, the
    // tools it allows and the page's actions. Nothing here is restyled: new.css copies the C#'s colours and sizes.
    define('paper', () => {
        const HAND = 'Reactor shift, day 2\n\nSMES at 60 %, charging.\nRadiation shielding holds.\nKeep the east door bolted!\n\n— M. Voss';
        const btnP = (text, { on, done, faint } = {}) => box('n-paper__btn' + (on ? ' is-on' : '') + (done ? ' n-paper__btn--done' : '') + (faint ? ' n-paper__btn--faint' : ''), txt('', text));
        const label = text => txt('n-paper__section', text);
        const bar = ({ mode = 'write', refused } = {}) => {
            const edit = mode !== 'read';
            const tools = mode === 'stamp' ? [btnP('Stamp', { on: true })] : [btnP('Write', { on: true }), btnP('Draw')];
            const hint = mode === 'stamp' ? 'Click to stamp. Scroll to turn it.' : 'Type in the dashed box. Drag on the page for a new box; drag the tab to move it, the corner to resize.';
            return col('n-paper__bar' + (mode === 'stamp' ? ' n-paper__bar--stamp' : ''),
                row('n-paper__head', txt('n-paper__title', edit ? 'WRITING' : 'READING'), txt('n-paper__side', 'FRONT')),
                edit && row('n-paper__ink' + (mode === 'stamp' ? ' n-paper__ink--stamp' : ''), box('n-paper__swatch'), txt('n-paper__sample', mode === 'stamp' ? 'Ink' : 'Your handwriting')),
                edit && label('TOOLS'), ...(edit ? tools : []), edit && txt('n-paper__hint', hint),
                label('PAGE'), edit && btnP('Undo'), btnP('Turn over'),
                edit ? btnP(refused ? 'Try again' : 'Done', { done: true }) : btnP('Close'),
                refused && btnP('Discard changes', { faint: true }),
                refused && txt('n-paper__status', 'There’s no room left on this side for that much writing.'));
        };
        // The text box: dashes in the ink, the move tab on its left (three white bars), the resize grip at its corner.
        const zone = typed => box('n-paper__zone', txt('n-paper__typed', typed),
            col('n-paper__move', box('n-paper__movebar'), box('n-paper__movebar'), box('n-paper__movebar')), box('n-paper__resize'));
        const page = (...marks) => box('n-paper__panel', box('n-paper__stack', box('n-paper__shadow'), box('n-paper__page', ...marks)));
        const written = (cls = '') => txt('n-paper__hand ' + cls, HAND);
        const win = (sheet, toolbar) => box('n-paper', row('n-paper__win', sheet, toolbar));
        const s = (id, label, content, note) => state(id, label, [934, 864], content, { world: 'world', at: [493, 108], place: 'fill', note });
        return [
            s('write', 'writing (pen)', win(page(zone('Reactor shift, day 2\n\nSMES at 60 %, char')), bar()),
                'A pen in hand: the dashed box starts filling the page inside its margins and you type in your handwriting. A pen writes and draws; a borg’s tool only draws lines. Done or Escape saves every side and closes.'),
            s('read', 'reading', win(page(written(), box('n-paper__stamp n-paper__stamp--placed')), bar({ mode: 'read' })),
                'No pen in hand: the page opens to read. Turn over shows the back (the sheet narrows to its edge and widens again).'),
            s('stamp', 'stamping', win(page(written(), box('n-paper__stamp n-paper__stamp--ghost')), bar({ mode: 'stamp' })),
                'A stamp in hand: its mark follows the mouse in the stamp’s ink; a click stamps it, scrolling turns it. Stamping APPROVED or DENIED also sets that flag on the document.'),
            s('refused', 'save refused', win(page(written('n-paper__hand--draft')), bar({ refused: true })),
                'The server refused the save: the drafts stay, the reason shows in warn under the buttons, Done becomes Try again and Discard changes closes without them.'),
        ];
    });

    define('pda', () => {
        const TABS = [['comms', 'chat'], ['guide', 'wrench'], ['id', 'card'], ['crew', 'users'], ['messages', 'send']];
        const ANTAG = [['objectives', 'target'], ['uplink', 'crystal']];
        const device = (tab, body, { antag, unread, title } = {}) => {
            const tabs = antag ? TABS.concat(ANTAG) : TABS;
            return box('n-pda',
                row('n-pda__top',
                    row('n-pda__owner', ic('user'), col('', cap('n-pda__name', 'M. Voss'), txt('n-pda__job', 'Station Engineer'))),
                    tag('card', 'ID in', 'ok'),
                    row('n-x', ic('x'))),
                row('n-pda__tabs', tabs.map(([id, icon]) => with_(row('n-pda__tab' + (id === tab ? ' is-on' : '') + (ANTAG.some(a => a[0] === id) ? ' n-pda__tab--antag' : ''),
                    ic(icon), id === unread && box('n-dot')), { n: id }))),
                box('n-pda__screen', cap('n-pda__title', title || tab), body));
        };
        const line = (time, channel, who, words, tone) => row('n-log',
            txt('n-log__time', time), dept(tone, cap('n-log__channel', channel)), col('n-log__body', cap('n-log__who', who), txt('n-log__words', words)));
        const comms = [
            seg([['All'], ['Local'], ['Eng'], ['Cmd']], 0),
            line('08:12', 'ENG', 'Santos', 'On my way with a multitool.', 'engineering'),
            line('08:14', 'LOCAL', 'Reyes', 'Door to the east hall is stuck.', 'civilian'),
            line('08:15', 'CMD', 'Captain', 'All departments, report in.', 'command'),
            line('08:17', 'ENG', 'Wrenchman', 'Power is out in the east hall.', 'engineering'),
        ];
        const access = (name, icon, d, has) => dept(d, row('n-access' + (has ? '' : ' n-access--no'), ic(icon, 'n-cat'), txt('n-access__name', name), ic(has ? 'check' : 'x', 'n-access__mark')));
        const crew = (name, job, d, status) => dept(d, row('n-crew', box('n-crew__edge'), col('n-crew__who', cap('n-crew__name', name), txt('n-crew__job', job)),
            status === 'ok' ? tag('check', 'Online', 'ok') : status === 'cryo' ? tag('clock', 'Cryo', 'info') : tag('minus', 'No signal', '')));
        const bubble = (mine, who, words, time) => col('n-msg' + (mine ? ' n-msg--mine' : ''), row('n-msg__meta', cap('n-msg__who', who), txt('n-msg__time', time)), txt('n-msg__words', words));
        const step = (n, words, icon) => row('n-step', cap('n-step__n', n), txt('n-step__words', words), ic(icon, 'n-step__tool'));
        const objective = (words, st) => row('n-objective n-objective--' + st, ic(st === 'done' ? 'checkCircle' : st === 'failed' ? 'xCircle' : 'clock'),
            txt('n-objective__words', words), cap('n-objective__state', st === 'done' ? 'Done' : st === 'failed' ? 'Failed' : 'Open'));
        const deal = (name, icon, price, desc) => row('n-deal', ic(icon, 'n-deal__icon'), col('n-deal__body', cap('n-deal__name', name), txt('n-deal__desc', desc)), btn(String(price), 'crystal', 'blue'));
        const s = (id, label, content, opts) => state(id, label, [460, 640], content, opts);
        return [
            s('comms', 'comms log', device('comms', box('', ...comms), { title: 'Comms log' })),
            s('access', 'ID and access', device('id', box('',
                row('n-idcard', ic('card'), col('', cap('n-idcard__name', 'Marcus Voss'), txt('n-idcard__job', 'Station Engineer'))),
                access('Engineering', 'wrench', 'engineering', true), access('Maintenance', 'gears', 'engineering', true),
                access('External airlocks', 'door', 'cargo', true), access('Command', 'crown', 'command', false),
                access('Armoury', 'pistol', 'security', false)), { title: 'ID and access' })),
            s('crew', 'crew manifest', device('crew', box('',
                crew('Dana Reyes', 'Head of Personnel', 'command', 'ok'), crew('Maria Santos', 'Station Engineer', 'engineering', 'ok'),
                crew('Ivan Petrov', 'Security Officer', 'security', 'none'), crew('Ada Price', 'Medical Doctor', 'medical', 'ok'),
                crew('Kofi Mensah', 'Cargo Technician', 'cargo', 'cryo'), crew('Lena Fischer', 'Scientist', 'science', 'ok')), { title: 'Crew · 6' })),
            s('messages', 'messages', device('messages', box('',
                row('n-to', txt('n-to__label', 'To'), tag('user', 'Santos', 'info'), ic('swap')),
                bubble(false, 'Santos', 'Meet me by the SMES. Not on radio.', '08:19'),
                bubble(true, 'You', 'Two minutes.', '08:20'),
                bubble(false, 'Santos', 'Bring insulated gloves.', '08:20'),
                row('n-compose', txt('n-compose__text', 'Message Santos'), btn('', 'send', 'blue'))), { title: 'Messages', unread: 'messages' })),
            s('guide', 'construction guide', device('guide', box('',
                row('n-recipe', ic('box'), cap('n-recipe__name', 'Steel wall'), badge('7 steps', 'info')),
                step(1, 'Anchor a girder', 'wrench'), step(2, 'Add steel sheets ×2', 'box'), step(3, 'Weld the seams', 'burn'),
                row('n-recipe n-recipe--shut', ic('cube'), cap('n-recipe__name', 'Window'), badge('3 steps', 'neutral')),
                row('n-recipe n-recipe--shut', ic('door'), cap('n-recipe__name', 'Airlock frame'), badge('9 steps', 'neutral'))), { title: 'Construction guide' })),
            s('objectives', 'objectives (antagonist)', device('objectives', box('',
                objective('Steal the Captain’s spare ID', 'done'), objective('Kill Ivan Petrov', 'open'), objective('Escape on the shuttle', 'open')),
                { antag: true, title: 'Objectives' }), { note: 'The two antagonist tabs exist only for characters who hold an objective or Traitor status, and go with the device if it is stolen.' }),
            s('uplink', 'uplink (traitor)', device('uplink', box('',
                row('n-balance', ic('crystal'), cap('n-balance__n', '14'), txt('n-balance__unit', 'crystals')),
                deal('Forged ID', 'card', 5, 'Copies access once'), deal('C4 charge', 'bomb', 4, 'One wall'),
                deal('Chameleon kit', 'vest', 3, 'Look like anyone'), deal('Emag', 'chip', 8, 'Opens ID locks')), { antag: true, title: 'Uplink' })),
            state('notify', 'message arrives (HUD)', [380, 150], box('n-hud', row('n-notice', ic('send'), col('', cap('n-notice__who', 'Santos'), txt('n-notice__words', 'Meet me by the SMES.')), box('n-dot'))),
                { world: 'world', at: [1500, 150], place: 'fill', note: 'A momentary chip, as an alert: no standing unread icon on the gear strip (pda.md §6).' }),
        ];
    });

    // The field diagnostic unit: seven panels, and what you see of each depends on the firmware you run.
    define('fdu', () => {
        const PANELS = [['Devices', 'antenna'], ['Hardware', 'chip'], ['Network', 'link'], ['Access', 'key'], ['Status', 'gauge'], ['Security', 'lock'], ['Mods', 'sliders']];
        const TIER = { crew: ['Crew', 'user', ''], engineer: ['Engineer', 'wrench', 'warn'], hacker: ['Hacker', 'bug', 'danger'] };
        const device = (tier, on, link, locked, ...body) => vars({ '--n-tier': tier === 'hacker' ? 'var(--ui-danger)' : tier === 'engineer' ? 'var(--ui-dept-engineering)' : 'var(--ui-cat-atmos)' },
            box('n-fdu',
                row('n-fdu__top', ic('chip'), cap('n-fdu__model', 'FDU'), tag(TIER[tier][1], TIER[tier][0], TIER[tier][2]),
                    box('n-grow'), tag(link === 'jack' ? 'plug' : 'antenna', link === 'jack' ? 'Jack' : 'Wireless', 'info'), row('n-x', ic('x'))),
                row('n-fdu__main',
                    col('n-fdu__rail', PANELS.map(([name, icon], i) => row('n-fdu__tab' + (i === on ? ' is-on' : '') + ((locked || []).includes(i) ? ' is-shut' : ''),
                        ic(icon), cap('n-fdu__tabname', name)))),
                    col('n-fdu__screen', ...body))));
        const found = (name, sub, bars, tone, on) => row('n-found' + (on ? ' is-on' : ''), box('n-signal', [1, 2, 3, 4].map(i => box('n-signal__bar' + (i <= bars ? ' is-on' : '')))),
            col('n-grow', cap('n-found__name', name), txt('n-found__sub', sub)), tone && tag(tone[0], tone[1], tone[2]));
        const head = (title, sub) => row('n-fdu__head', col('n-grow', cap('n-fdu__title', title), txt('n-fdu__sub', sub)));
        const fact = (icon, k, v, tone = '') => row('n-fact' + (tone ? ' n-fact--' + tone : ''), ic(icon), txt('n-fact__k', k), cap('n-fact__v', v));
        const part = (name, icon, tone, note) => col('n-part n-part--' + tone, ic(icon), cap('n-part__name', name), txt('n-part__note', note));
        // The trace as it lies in the floor: [x, y, w, h] in tiles of 40 px.
        const at = (cls, [x, y, w = 1, h = 1], ...kids) => vars({ '--x': x * 40 + 'px', '--y': y * 40 + 'px', '--w': w * 40 + 'px', '--h': h * 40 + 'px' }, box(cls, ...kids));
        const run = (x, y, w, h, kind) => at(`n-cable n-cable--${kind} n-cable--${w > h ? 'x' : 'y'}`, [x, y, w, h]);
        const end = (icon, name, x, y, cls = '') => at('n-end ' + cls, [x, y], ic(icon), cap('n-end__name', name));
        const plan = () => box('n-plan', at('n-plan__room', [0, 0, 5, 4]), at('n-plan__room', [8, 1, 4, 5]),
            run(1.5, 1.5, 5, 0.1, 'power'), run(6.5, 1.5, 0.1, 3, 'power'), run(6.5, 4.5, 3, 0.1, 'power'),
            run(1.5, 1.5, 0.1, 3.5, 'data'), run(1.5, 5, 2, 0.1, 'data'),
            end('door', 'This door', 1, 1, 'n-end--above'), end('bolt', 'APC 01 · brk 3', 6, 4), end('battery', 'SMES', 9, 4), end('chip', 'Data hub B', 3, 4.5));
        const mod = (name, icon, kind, effect, shut) => row('n-mod' + (shut ? ' is-shut' : ''), ic(icon), col('n-grow', cap('n-mod__name', name), txt('n-mod__effect', effect)),
            shut ? tag('lock', shut, '') : btn('Run', 'arrow', kind));
        const acl = (name, icon, d, has) => dept(d, row('n-access' + (has ? '' : ' n-access--no'), ic(icon, 'n-cat'), txt('n-access__name', name), ic(has ? 'check' : 'x', 'n-access__mark')));
        const auth = (time, who, ok) => row('n-audit' + (ok ? '' : ' n-audit--danger'), txt('n-audit__time', time), ic(ok ? 'check' : 'x'), txt('n-audit__what', ok ? 'Opened' : 'Refused'), txt('n-audit__who', who));
        const s = (id, label, content, note) => state(id, label, [720, 520], content, { note });
        return [
            s('discovery', 'device discovery', device('engineer', 0, 'wifi', [],
                head('Nearby devices', '4 found · range limited by walls'),
                found('AIRLOCK-ENG-03', 'Engineering Bay 3 · fw 4.2', 4, ['check', 'Trusted', 'ok'], true),
                found('APC-ENG-01', 'Engineering · fw 2.0', 3, ['check', 'Trusted', 'ok']),
                found('0x7F3A · 433 MHz', 'Unknown manifest', 2, ['warn', 'Raw', 'warn']),
                found('0x19C2 · 868 MHz', 'Weak signal', 1, ['warn', 'Raw', 'warn']))),
            s('crew', 'crew view', device('crew', 3, 'wifi', [1, 2, 4, 5, 6],
                head('Engineering Bay 3', 'Airlock'),
                col('n-verdict n-verdict--ok', ic('checkCircle'), cap('n-verdict__text', 'Your ID: authorised')),
                fact('bolt', 'Power', 'Powered', 'ok'), fact('link', 'Network', 'Networked', 'ok')), 'Crew firmware shows only the public face: name, status, and whether your own ID works.'),
            s('engineer', 'engineer: hardware', device('engineer', 1, 'jack', [],
                head('AIRLOCK-ENG-03', 'Board · 7 parts, all nominal'),
                box('n-board', part('Control MCU', 'chip', 'ok', 'fw 4.2'), part('Sensors', 'search', 'ok', '3 of 3'), part('Actuator', 'gears', 'ok', '41 °C'),
                    part('Power', 'bolt', 'ok', 'APC 01'), part('Battery', 'battery', 'ok', '96 %'), part('Tamper', 'lock', 'ok', 'Sealed'), part('Comms', 'antenna', 'ok', 'Linked')),
                fact('clock', 'Cycles', '1 204'), fact('checkCircle', 'Faults', 'None', 'ok'))),
            s('network', 'engineer: network', device('engineer', 2, 'jack', [],
                head('Network', 'Traced to source'),
                plan(), row('n-legend', tag('bolt', 'Power', 'warn'), tag('link', 'Data', 'info'))), 'Drawn as the cables lie in the floor, not as a node graph (hacking-interface.md §3).'),
            s('access', 'engineer: access', device('engineer', 3, 'jack', [],
                head('Permissions', 'Session: M. Santos'),
                acl('Engineering', 'wrench', 'engineering', true), acl('Maintenance', 'gears', 'engineering', true), acl('Command', 'crown', 'command', false),
                cap('n-ai__title', 'Recent'), auth('00:41', 'M. Santos', true), auth('00:37', 'I. Petrov', false), auth('00:22', 'M. Voss', true))),
            s('status', 'engineer: status', device('engineer', 4, 'jack', [],
                head('Component status', 'Live readings'),
                col('n-verdict n-verdict--ok', ic('checkCircle'), cap('n-verdict__text', 'No faults')),
                fact('thermo', 'Motor', '41 °C'), fact('clock', 'Cycles', '1 204'), fact('bolt', 'Draw', '0.3 kW'), fact('battery', 'Backup', '96 %', 'ok'))),
            s('hacker', 'hacker: security', device('hacker', 5, 'jack', [],
                head('0x7F3A', 'Layers · 2 of 4 beaten'),
                fact('lock', 'Tamper switch', 'Bypassed', 'danger'), fact('chip', 'Firmware', 'Unverified', 'danger'),
                fact('key', 'ID check', 'Replay window', 'warn'), fact('lock', 'Bus encryption', 'Holding', 'ok'))),
            s('mods', 'hacker: modifications', device('hacker', 6, 'jack', [],
                head('Modifications', 'Only what you have broken open'),
                mod('Flash firmware', 'chip', 'danger', 'Door obeys you, not its ID'), mod('Force actuator', 'gears', 'danger', 'Opens now, motor wears'),
                mod('Spoof sensor feed', 'search', 'danger', 'Reads shut while open'), mod('Plant backdoor', 'bug', '', 'Opens for you later', 'Comms key'))),
        ];
    });

    // ══ Machines ════════════════════════════════════════════════════════════
    // Reagent colours: the registry's own for what is in the game, examples for the later tap list.
    const REAGENT = {
        Water: 'rgb(102, 153, 230)', 'Precursor A': 'rgb(179, 217, 77)', 'Precursor B': 'rgb(77, 128, 230)', 'Heat Precursor': 'rgb(230, 128, 51)',
        'Space Cola': 'rgb(110, 60, 30)', Oil: 'rgb(48, 44, 36)',
        Oxygen: 'rgb(150, 210, 255)', Carbon: 'rgb(120, 120, 126)', Hydrogen: 'rgb(214, 224, 235)', Nitrogen: 'rgb(185, 188, 194)',
        Sodium: 'rgb(240, 214, 120)', Chlorine: 'rgb(176, 214, 90)', Sulfur: 'rgb(240, 200, 60)', Silicon: 'rgb(150, 160, 150)',
        Phosphorus: 'rgb(228, 120, 70)', Iron: 'rgb(180, 110, 90)', Ethanol: 'rgb(200, 150, 255)',
        Aluminium: 'rgb(168, 176, 188)', Bromine: 'rgb(170, 60, 40)', Copper: 'rgb(200, 118, 60)', Fluorine: 'rgb(214, 226, 130)',
        Iodine: 'rgb(110, 60, 140)', Lithium: 'rgb(200, 170, 180)', Mercury: 'rgb(150, 160, 176)', Potassium: 'rgb(190, 150, 210)',
        Radium: 'rgb(120, 220, 130)', 'Stable Plasma': 'rgb(190, 70, 190)', Sugar: 'rgb(244, 240, 228)', 'Sulfuric Acid': 'rgb(190, 220, 60)',
        'Welding Fuel': 'rgb(120, 100, 40)',
        Salt: 'rgb(236, 236, 236)', Ash: 'rgb(90, 88, 86)', Libital: 'rgb(236, 236, 141)', Morphine: 'rgb(169, 251, 251)',
        Antitoxin: 'rgb(77, 204, 166)',
    };
    // A vessel: its volume as bands of each reagent's own colour, in mL of its capacity.
    const beaker = (parts, cap_ = 100) => {
        const total = parts.reduce((a, [, v]) => a + v, 0);
        return col('n-beaker',
            col('n-beaker__glass', parts.slice().reverse().map(([name, v]) => vars({ '--c': REAGENT[name] || 'var(--ui-cat-medical)', '--at': (v / cap_ * 100) + '%' }, box('n-beaker__band')))),
            row('n-beaker__total', cap('n-beaker__n', String(total)), txt('n-beaker__unit', '/ ' + cap_ + ' mL')));
    };
    const reagentRow = (name, v, extra) => vars({ '--c': REAGENT[name] || 'var(--ui-cat-medical)' }, row('n-holds', box('n-swatch'), txt('n-holds__name', name), cap('n-holds__n', v + ' mL'), extra));

    // The reagent dispenser (chemistry §3, §10; liquid-transfer-foundation PR3): one machine, its taps authored per
    // dispenser. A tap dispenses the moment it is pressed, at the amount picked from the vessel's own amounts (/tg/).
    define('chem-dispenser', () => {
        const BEAKER = [5, 10, 15, 20, 25, 30, 50];
        const GLASS = [10, 25, 50, 100, 250];
        const CHEM = ['Water', 'Precursor A', 'Precursor B', 'Heat Precursor'];
        // /tg/'s 25 (chem_dispenser.dm default_dispensable_reagents), and the book that says what they make (chemist-medicines plan).
        const ELEMENTS = ['Aluminium', 'Bromine', 'Carbon', 'Chlorine', 'Copper', 'Ethanol', 'Fluorine', 'Hydrogen', 'Iodine', 'Iron', 'Lithium',
            'Mercury', 'Nitrogen', 'Oxygen', 'Phosphorus', 'Potassium', 'Radium', 'Silicon', 'Sodium', 'Stable Plasma', 'Sugar', 'Sulfur',
            'Sulfuric Acid', 'Water', 'Welding Fuel'];
        const tabs = on => row('n-al__head', seg([['Taps', 'drop'], ['Recipes', 'list']], on, 'n-seg--tabs'), chip('success', 'Ready'));
        const recipe = (name, does, parts, heat) => col('n-recipe', row('n-recipe__head', cap('n-recipe__name', name), txt('n-recipe__does', does),
            heat && tag('thermo', heat, 'warn')), txt('n-recipe__parts', parts));
        const tiles = (names, { pressed, off } = {}) => box('n-tiles', names.map(name => vars({ '--c': REAGENT[name] },
            row('n-tile' + (name === pressed ? ' is-on' : '') + (off ? ' u-disabled' : ''), box('n-swatch'), cap('n-tile__name', name)))));
        const taps = (names, opts, words = 'Press a tap to pour') => section('Taps', 'drop', 'medical', tiles(names, opts), txt('n-hint', words));
        const amounts = (steps, on, off) => section('Each press', 'sliders', 'medical',
            row('n-wrap', seg(steps.map(n => [String(n)]), off ? -1 : steps.indexOf(on), off ? 'u-disabled' : '')), txt('n-hint', off ? 'The vessel’s amounts' : 'mL, the vessel’s own amounts'));
        // The store: what it can still pour, refilled slowly while powered (/tg/'s cell, 100 J a mL).
        const charge = (fraction, words, tone = 'ok') => section('Charge', 'battery', 'medical', bar(fraction, tone), txt('n-hint', words));
        const recipes = section('Recipes', 'list', 'medical', row('n-split', txt('n-hint n-grow', 'Later: record a run of presses, replay it in one'), btn('Record', 'plus', '', { off: true })));
        const vessel = (name, parts, capMl, kelvinWords, full) => section(name, 'beaker', 'medical', col('n-center', beaker(parts, capMl)),
            parts.map(([n, v]) => reagentRow(n, v)), lbl('thermo', kelvinWords, 'n-temp'),
            full && tag('warn', 'Full', 'warn'), row('n-actions', btn('Take out', 'arrow')));
        const emptySlot = words => section('Vessel', 'beaker', 'medical', col('n-empty', ic('beaker'), txt('', 'No vessel')), txt('n-hint', words));
        const chem = (opts, ...body) => shell('chem', 'CD-2 · chemical dispenser', { title: 'Chem dispenser', sub: 'Chemistry', width: 660, ...opts }, ...body);
        const drinks = (opts, ...body) => shell('bar', 'BD-1 · drinks dispenser', { title: 'Drinks dispenser', sub: 'Bar', width: 620, ...opts }, ...body);
        const held = [['Water', 10], ['Precursor A', 10]];
        return [
            state('ready', 'ready', [740, 720], chem({ state: chip('success', 'Ready') }, row('n-two',
                col('n-grow', taps(CHEM), amounts(BEAKER, 10), charge(0.86, '860 mL left · refills 3 mL a second'), recipes),
                col('n-side', vessel('Beaker', held, 50, '22 °C · room temperature'))))),
            state('pressed', 'tap pressed', [740, 720], chem({ state: chip('success', '+10 mL', 'Precursor B') }, row('n-two',
                col('n-grow', taps(CHEM, { pressed: 'Precursor B' }, 'Poured 10 mL of Precursor B'), amounts(BEAKER, 10), charge(0.85, '850 mL left · refilling'), recipes),
                col('n-side', vessel('Beaker', [...held, ['Precursor B', 10]], 50, '22 °C · room temperature'))))),
            state('drained', 'recharging', [740, 720], chem({ state: chip('warning', 'Recharging', '6 mL left') }, row('n-two',
                col('n-grow', taps(CHEM, { off: true }, 'Not enough charge for 10 mL'), amounts(BEAKER, 10), charge(0.006, '6 mL left · refills 3 mL a second', 'warn'), recipes),
                col('n-side', vessel('Beaker', [['Water', 20], ['Precursor A', 10]], 50, '22 °C · room temperature'))))),
            state('full', 'vessel full', [740, 720], chem({ state: chip('warning', 'Full', 'Take it out') }, row('n-two',
                col('n-grow', taps(CHEM, { off: true }, 'The beaker is full'), amounts(BEAKER, 10), charge(0.8, '800 mL left'), recipes),
                col('n-side', vessel('Beaker', [['Water', 20], ['Precursor A', 20], ['Precursor B', 10]], 50, '22 °C · room temperature', true))))),
            state('no-vessel', 'no vessel', [740, 600], chem({ state: chip('warning', 'No vessel', 'Put one in') }, row('n-two',
                col('n-grow', taps(CHEM, { off: true }, 'Put a vessel in first'), amounts(BEAKER, 10, true), recipes),
                col('n-side', emptySlot('Use an open vessel on the machine: a beaker, a glass, a mug'))))),
            state('elements', 'the 25 taps', [740, 820], chem({ state: tabs(0) }, row('n-two',
                col('n-grow', taps(ELEMENTS), amounts(BEAKER, 10), charge(0.86, '860 mL left · refills 3 mL a second')),
                col('n-side', vessel('Beaker', [['Oxygen', 10], ['Nitrogen', 10]], 50, '22 °C · room temperature'))))),
            state('recipes', 'the recipe book', [740, 860], chem({ state: tabs(1) }, row('n-two',
                col('n-grow', section('Medicine', 'medkit', 'medical',
                    recipe('Libital', 'Heals wounds', '1 phenol · 1 oxygen · 1 nitrogen'),
                    recipe('Aiuri', 'Heals burns', '1 ammonia · 1 sulfuric acid · 2 hydrogen'),
                    recipe('Antitoxin', 'Clears poison', '1 ash · 1 salt', '107 °C'),
                    recipe('Convermol', 'Restores oxygen', '1 hydrogen · 1 fluorine · 1 oil', '97 °C'),
                    recipe('Epinephrine', 'Keeps the dying alive', '1 each: phenol, acetone, diethylamine, oxygen, chlorine, hydrogen'),
                    recipe('Morphine', 'Dulls pain, then sleep', '2 carbon · 2 hydrogen · 1 ethanol · 1 oxygen', '207 °C')),
                section('To make them', 'beaker', 'medical',
                    recipe('Oil', '', '1 welding fuel · 1 carbon · 1 hydrogen'),
                    recipe('Ash', '', '1 oil', '187 °C'),
                    recipe('Phenol', '', '1 water · 1 chlorine · 1 oil'))),
                col('n-side', vessel('Beaker', [['Oxygen', 10], ['Nitrogen', 10]], 50, '22 °C · room temperature'))))),
            state('no-power', 'no power', [740, 460], chem({ power: false, state: chip('danger', 'No power') },
                col('n-gate', ic('bolt'), cap('n-gate__title', 'Area has no power')))),
            state('bar-ready', 'drinks: ready', [700, 660], drinks({ state: chip('success', 'Ready') }, row('n-two',
                col('n-grow', taps(['Water', 'Space Cola']), cat('trade', amounts(GLASS, 50)), cat('trade', charge(1, '1000 mL left')), txt('n-hint', 'Pours chilled, at 1.4 °C')),
                col('n-side', vessel('Drinking glass', [['Space Cola', 50]], 250, '1.4 °C · chilled'))))),
            state('bar-no-vessel', 'drinks: no vessel', [700, 560], drinks({ state: chip('warning', 'No vessel', 'Put one in') }, row('n-two',
                col('n-grow', taps(['Water', 'Space Cola'], { off: true }, 'Put a glass in first'), amounts(GLASS, 50, true)),
                col('n-side', emptySlot('A glass, a mug, a shaker'))))),
        ];
    });

    define('grinder', () => {
        const dev = (st, ...body) => shell('grinder', 'RG-1 · reagent grinder', { title: 'Grinder', sub: 'Chemistry', state: st, width: 470 }, ...body);
        const slot = (icon, name, words) => col('n-slot' + (name ? ' n-slot--full' : ''), ic(icon), cap('n-slot__name', name || 'Empty'), words && txt('n-slot__words', words));
        const flow = running => row('n-feed' + (running ? ' is-running' : ''), [0, 1, 2].map(i => vars({ '--i': String(i) }, box('n-feed__step'))));
        return [
            state('empty', 'empty', [560, 430], dev(chip('neutral', 'Idle'),
                section('Grind', 'gears', 'medical', row('n-process', slot('box', null, 'Insert an item'), flow(false), beaker([], 50))),
                row('n-actions', btn('Grind', 'gears', 'blue', { off: true }), btn('Eject', 'arrow', '', { off: true })))),
            state('loaded', 'loaded', [560, 430], dev(chip('info', 'Loaded'),
                section('Grind', 'gears', 'medical', row('n-process', slot('food', 'Ambrosia', 'Plant'), flow(false), beaker([], 50))),
                row('n-actions', btn('Grind', 'gears', 'blue'), btn('Eject', 'arrow')))),
            state('grinding', 'grinding', [560, 430], dev(chip('success', 'Grinding'),
                section('Grind', 'gears', 'medical', row('n-process', with_(slot('gears', 'Ambrosia', '60 %'), {}), flow(true), beaker([['Water', 8], ['Ethanol', 6]], 50))),
                bar(0.6, 'info'), row('n-actions', btn('Stop', 'x', 'danger')))),
        ];
    });

    // The ChemMaster (chemist-medicines plan; was drawn as a pill press). The switches pick what goes in; the rest stays in the vessel.
    define('chem-master', () => {
        const dev = (st, opts, ...body) => shell('master', 'CM-3000 · ChemMaster', { title: 'ChemMaster', sub: 'Chemistry', state: st, width: 660, ...opts }, ...body);
        const pick = (name, v, on) => reagentRow(name, v, toggle(on));
        const source = parts => section('Beaker', 'beaker', 'medical', col('n-center', beaker(parts, 50)), lbl('thermo', '22 °C · room temperature', 'n-temp'),
            row('n-actions', btn('Take out', 'arrow')));
        const contents = (parts, off = []) => section('Goes in', 'list', 'medical', parts.map(([n, v]) => pick(n, v, !off.includes(n))),
            txt('n-hint', 'What is off stays in the beaker'));
        const make = (bottles, fill, sum, words) => section('Make', bottles ? 'vial' : 'pills', 'medical',
            row('n-wrap', seg([['Pills', 'pills'], ['Bottles', 'vial']], bottles ? 1 : 0), seg((bottles ? [['10'], ['25'], ['50']] : [['5'], ['10'], ['15'], ['25'], ['50']]), fill)),
            txt('n-hint', 'mL in each'), row('n-sum', cap('n-sum__n', sum), txt('n-sum__words', words)));
        const MORPHINE = [['Morphine', 15], ['Water', 30]];
        const LIBITAL = [['Libital', 45]];
        const go = (text, off) => row('n-actions', btn(text, 'check', 'blue', { off }));
        return [
            state('pills', 'pills', [740, 560], dev(chip('success', 'Ready'), {}, row('n-two',
                col('n-grow', contents(LIBITAL), make(false, 1, '×4', 'Libital pills, in one pill bottle · 5 mL stays'), go('Make 4 pills')), col('n-side', source(LIBITAL))))),
            state('separate', 'one of two picked', [740, 600], dev(chip('success', 'Ready'), {}, row('n-two',
                col('n-grow', contents(MORPHINE, ['Water']), make(false, 2, '×1', 'Morphine pill, in a pill bottle'), go('Make 1 pill')), col('n-side', source(MORPHINE))))),
            state('bottles', 'bottles', [740, 560], dev(chip('success', 'Ready'), {}, row('n-two',
                col('n-grow', contents(LIBITAL), make(true, 1, '×1', 'Libital bottle · 20 mL stays'), go('Make 1 bottle')), col('n-side', source(LIBITAL))))),
            state('making', 'making', [740, 560], dev(chip('info', 'Making', '3 of 4'), {}, row('n-two',
                col('n-grow', contents([['Libital', 15]]), section('Making', 'pills', 'medical',
                    row('n-pills n-pills--run', Array.from({ length: 4 }, (_, i) => box('n-pill' + (i < 3 ? ' is-on' : '')))), bar(0.75, 'info')),
                row('n-actions', btn('Stop', 'x', 'danger'))), col('n-side', source([['Libital', 15]]))))),
            state('nothing', 'nothing picked', [740, 560], dev(chip('warning', 'Nothing picked'), {}, row('n-two',
                col('n-grow', contents(LIBITAL, ['Libital']), make(false, 1, '×0', 'Switch on what goes in'), go('Make', true)), col('n-side', source(LIBITAL))))),
            state('no-vessel', 'no vessel', [740, 420], dev(chip('warning', 'No vessel', 'Put one in'), {},
                section('Vessel', 'beaker', 'medical', col('n-empty', ic('beaker'), txt('', 'No vessel')), txt('n-hint', 'Use a beaker on the machine')))),
            state('no-power', 'no power', [740, 400], dev(chip('danger', 'No power'), { power: false }, col('n-gate', ic('bolt'), cap('n-gate__title', 'Area has no power')))),
        ];
    });

    // The chemical heater (/tg/'s chem_heater.dm, without its pH buffers): a target, a switch, and the vessel behind the glass.
    define('chem-heater', () => {
        const dev = (st, opts, ...body) => shell('heater', 'CH-2 · chemical heater', { title: 'Heater', sub: 'Chemistry', state: st, width: 620, ...opts }, ...body);
        const LOW = -20;
        const HIGH = 300;
        const at = c => ((c - LOW) / (HIGH - LOW) * 100).toFixed(1) + '%';
        const scale = (now, target, tone) => vars({ '--at': at(now), '--to': at(target) }, box('n-heat n-heat--' + tone, box('n-heat__fill'), box('n-heat__mark')));
        const temperature = (now, target, on, words, tone = 'warm') => section('Temperature', 'thermo', 'medical',
            row('n-heatread', cap('n-heatread__now', now + ' °C'), txt('n-heatread__words', words)), scale(now, target, tone),
            row('n-heatset', cap('n-heatset__name', 'Target'), btn('−10', '', ''), btn('−1', '', ''), cap('n-heatset__n', target + ' °C'), btn('+1', '', ''), btn('+10', '', '')),
            row('n-heatset', cap('n-heatset__name', 'Heating'), toggle(on)), txt('n-hint', on ? 'Holds the target until you switch it off' : 'Off: the beaker drifts back to the room'));
        const waits = (name, heat) => section('Waiting', 'clock', 'medical', row('n-holds', txt('n-holds__name', name), tag('thermo', heat, 'warn')));
        const vessel = (parts, words) => section('Beaker', 'beaker', 'medical', col('n-center', beaker(parts, 50)), parts.map(([n, v]) => reagentRow(n, v)),
            words && tag('burn', words, 'warn'), row('n-actions', btn('Take out', 'arrow')));
        const MIX = [['Ash', 15], ['Salt', 15]];
        return [
            state('off', 'loaded, off', [700, 560], dev(chip('neutral', 'Off'), {}, row('n-two',
                col('n-grow', temperature(22, 110, false, 'Room temperature', 'cold'), waits('Antitoxin', 'from 107 °C')), col('n-side', vessel(MIX))))),
            state('heating', 'heating', [700, 560], dev(chip('warning', 'Heating'), {}, row('n-two',
                col('n-grow', temperature(74, 110, true, 'Rising'), waits('Antitoxin', 'from 107 °C')), col('n-side', vessel(MIX))))),
            state('reacted', 'reacted', [700, 520], dev(chip('success', 'Reacted', 'Antitoxin'), {}, row('n-two',
                col('n-grow', temperature(110, 110, true, 'At the target')), col('n-side', vessel([['Antitoxin', 30]]))))),
            state('risk', 'about to catch fire', [700, 560], dev(chip('danger', 'Fire risk'), {}, row('n-two',
                col('n-grow', temperature(50, 187, true, 'Rising'), waits('Ash', 'from 187 °C')), col('n-side', vessel([['Oil', 30], ['Welding Fuel', 5]], 'Catches at 57 °C'))))),
            state('no-vessel', 'no vessel', [700, 520], dev(chip('warning', 'No vessel', 'Put one in'), {}, row('n-two',
                col('n-grow', temperature(22, 110, false, 'Empty', 'cold')), col('n-side', section('Vessel', 'beaker', 'medical', col('n-empty', ic('beaker'), txt('', 'No vessel')), txt('n-hint', 'Use an open vessel on the machine')))))),
            state('no-power', 'no power', [700, 400], dev(chip('danger', 'No power'), { power: false }, col('n-gate', ic('bolt'), cap('n-gate__title', 'Area has no power')))),
        ];
    });

    define('fabricator', () => {
        const stock = (name, v, max, tone) => row('n-stock', cap('n-stock__name', name), bar(v / max, tone), txt('n-stock__n', String(v)));
        const materials = (steel = 42) => section('Material silo', 'cube', 'access',
            stock('Steel', steel, 60, steel < 5 ? 'danger' : 'info'), stock('Glass', 18, 60, 'info'), stock('Plastic', 3, 60, 'warn'));
        const design = (name, icon, cost, time, st) => row('n-design' + (st ? ' n-design--' + st : ''), ic(icon, 'n-design__icon'),
            col('n-grow', cap('n-design__name', name), row('n-design__meta', lbl('cube', cost), lbl('clock', time))),
            st === 'locked' ? tag('lock', 'Research', '') : btn('', 'plus', 'blue', { off: st === 'short' }));
        const dev = (opts, ...body) => shell('fab', 'FAB-3 · fabricator', { title: 'Fabricator', sub: 'Science lab', width: 700, ...opts }, ...body);
        const job = (pct, tone, words) => section('Job', 'gears', 'access', row('n-job', ic('chip', 'n-job__icon'),
            col('n-grow', cap('n-job__name', 'Health scanner'), bar(pct, tone), txt('n-job__words', words))));
        const tray = items => section('Output tray', 'box', 'access', items.length
            ? row('n-tray', items.map(([icon, name]) => col('n-tray__item', ic(icon), txt('', name))))
            : col('n-empty', ic('box'), txt('', 'Empty')));
        return [
            state('browse', 'browse', [780, 590], dev({ state: chip('success', 'Idle') }, row('n-two',
                col('n-grow', section('Designs', 'list', 'access', seg([['Tools', 'wrench'], ['Medical', 'medkit'], ['Parts', 'chip']], 1),
                    design('Health scanner', 'chip', '4 steel · 2 glass', '20 s'), design('Defib dock', 'bolt', '8 steel', '40 s'),
                    design('Pill casings ×20', 'pills', '10 plastic', '15 s', 'short'), design('Cryo probe', 'drop', '–', '–', 'locked'))),
                col('n-side', materials(), tray([]))))),
            state('running', 'printing', [780, 520], dev({ state: chip('info', 'Printing', '0:07') }, row('n-two',
                col('n-grow', job(0.64, 'info', '64 % · 7 s left'), row('n-actions', btn('Cancel', 'x', 'danger'))), col('n-side', materials(38), tray([]))))),
            state('stalled', 'stalled', [780, 520], dev({ state: chip('danger', 'Stalled', 'Power cut') }, row('n-two',
                col('n-grow', job(0.41, 'danger', 'Half formed · resumes on power')), col('n-side', materials(38), tray([['chip', 'Half made']]))))),
            state('done', 'done', [780, 520], dev({ state: chip('success', 'Done') }, row('n-two',
                col('n-grow', job(1, 'ok', 'In the tray')), col('n-side', materials(38), tray([['chip', 'Scanner']]))))),
        ];
    });

    // An airlock's own window (owner, 2026-12-13: "airlock doesn't have its own UI anywhere, it needs to be interesting").
    // After /tg/'s airlock control (what a silicon gets clicking a door) and its airlock electronics (who may pass): one
    // tile per control, the power feeds from the APC beside them (main, then backup), and Access for the electronics.
    // A drawn door beside the controls was tried and dropped (owner, 2026-12-14: "that didn't work well").
    define('airlock', () => {
        // Power in from the APC: a line per feed, its current running while it carries power.
        const feed = (name, st, words) => row('n-al__feed n-al__feed--' + st, ic('bolt'), cap('n-al__feedname', name), box('n-al__line'), txt('n-al__feedwords', words));
        const power = p => col('n-al__power',
            feed('Main', p === 'main' ? 'on' : 'cut', p === 'main' ? 'On' : 'Cut'),
            feed('Backup', p === 'backup' ? 'on' : p === 'main' ? 'idle' : 'cut', p === 'backup' ? 'On · 42 s' : p === 'main' ? 'Ready' : 'Cut'));
        // A control: icon, name, what it is now. `tone` colours a tile that is doing something out of the ordinary.
        const tile = (icon, name, value, { tone = '', on, act, off } = {}) => row(`n-al__tile${tone ? ' n-al__tile--' + tone : ''}${on ? ' is-on' : ''}${off ? ' is-off' : ''}`,
            ic(icon, 'n-al__tileicon'), col('n-grow', cap('n-al__tilename', name), txt('n-al__tilevalue', value)), act);
        const controls = (o = {}) => section('Control', 'sliders', 'access', row('n-al__tiles',
            tile('door', 'Door', o.open ? 'Open' : 'Closed', { act: btn(o.open ? 'Close' : 'Open', o.open ? 'x' : 'arrow', o.bolted ? '' : 'blue', { off: o.bolted || o.power === 'none' }) }),
            tile('lock', 'Bolts', o.bolted ? 'Down' : 'Up', { tone: o.bolted ? 'danger' : '', on: o.bolted, act: toggle(!!o.bolted) }),
            tile('zap', 'Electrify', o.shock ? '24 s left' : 'Off', { tone: o.shock ? 'info' : '', on: o.shock, act: seg(['Off', '30 s', '∞'], o.shock ? 1 : 0, 'n-al__seg') }),
            tile('hazard', 'Emergency', o.emergency ? 'Anyone passes' : 'Off', { tone: o.emergency ? 'warn' : '', on: o.emergency, act: toggle(!!o.emergency) }),
            tile('card', 'ID scan', 'On', { act: toggle(true) }),
            tile('warn', 'Safety', o.unsafe ? 'Off: it can crush' : 'On', { tone: o.unsafe ? 'danger' : '', act: toggle(!o.unsafe) }),
            tile('stopwatch', 'Speed', 'Normal', { act: seg(['Normal', 'Fast'], 0, 'n-al__seg') }),
            tile('bulb', 'Bolt lights', 'On', { act: toggle(true) })));
        const TABS = [['Control', 'sliders'], ['Access', 'key']];
        const dev = (st, tab, ...body) => shell('airlock', 'AL-ENG-03 · airlock', { title: 'Airlock', sub: 'Engineering Bay 3', state: row('n-al__head', seg(TABS, tab, 'n-seg--tabs'), st), width: 820 }, ...body);
        const view = (st, o, note) => [st, dev(chip(...o.chip), 0, row('n-two', col('n-grow', controls(o)), col('n-side', section('Power', 'bolt', 'access', power(o.power || 'main'))))), note];
        // Access: the electronics. Which levels, all or any of them, and the sides that open for anyone leaving.
        const level = (name, icon, d, on) => dept(d, row('n-access n-al__level' + (on ? '' : ' n-access--no'), ic(icon, 'n-cat'), txt('n-access__name', name), toggle(on)));
        const side = (dir, on) => box(`n-al__side n-al__side--${dir}${on ? ' is-on' : ''}`, ic('arrow', 'n-al__sidearrow'));
        const access = dev(chip('success', 'Closed'), 1, row('n-two',
            col('n-grow', section('Who may pass', 'key', 'access',
                row('n-al__rule', cap('n-stock__name', 'Needs'), seg(['All of these', 'Any one'], 1, 'n-al__seg')),
                row('n-idc__grid', level('Engineering', 'wrench', 'engineering', true), level('Atmospherics', 'wind', 'engineering', true),
                    level('Maintenance', 'gears', 'engineering', false), level('Command', 'crown', 'command', false),
                    level('Security', 'badge', 'security', false), level('External airlocks', 'door', 'cargo', false)))),
            col('n-side', section('Free exit', 'arrow', 'access',
                box('n-al__compass', side('n', false), side('e', true), side('s', false), side('w', false), dept('engineering', box('n-al__mini'))),
                txt('n-al__compasswords', 'East side opens for anyone leaving'))),
        ));
        const S = [
            view('closed', { chip: ['success', 'Closed'] }, 'Closed and powered. Each control is a tile: what it is, what it is now, and its switch. Power comes in from the APC on the right: main, with backup ready.'),
            view('open', { chip: ['info', 'Open', 'Closes in 3 s'], open: true, closing: { at: '60%', words: '3 s' } }, 'Open: the header counts down to the auto-close.'),
            view('bolted', { chip: ['danger', 'Bolted'], bolted: true }, 'Bolted: the tile goes red, and Open is off until the bolts lift.'),
            view('backup', { chip: ['warning', 'On backup', 'Main back in 42 s'], power: 'backup' }, 'Main power cut (its wire, or the APC): the backup line takes over in warn, with the time until main power comes back. Both cut, and the door is dead: it can only be pried.'),
            view('electrified', { chip: ['danger', 'Electrified', '24 s'], shock: true }, 'Electrified: the tile counts down. ∞ keeps it live until switched off.'),
            view('emergency', { chip: ['warning', 'Emergency access'], emergency: true }, 'Emergency access: it opens for anyone, ID or not.'),
        ];
        return [
            ...S.map(([id, content, note]) => state(id, id === 'electrified' ? 'electrified' : id === 'emergency' ? 'emergency access' : id === 'backup' ? 'on backup power' : id, [920, 560], content, { note })),
            state('access', 'access', [920, 520], access, { note: 'The airlock electronics: the levels it asks for (all of them, or any one), and the sides that open for anyone leaving, as /tg/’s one-way doors do. Set while building the door, or later with the panel open and the access to change it.' }),
        ];
    });

    // The ID console before it can edit (owner, 2026-12-13: "locked isn't clear enough"; the shipped locked state draws
    // two lines of grey and empty sections). The two cards it needs are two slots across the top, each saying what it
    // holds or lacks; the access lists stay in place under a veil that names what unlocks them. The game's two waits
    // (IdConsoleController): your ID lacks Change ID, or there is no card to edit.
    function idConsoleStates() {
        const LEVELS = [['Command', 'crown', 'command'], ['Security', 'badge', 'security'], ['Engineering', 'wrench', 'engineering'], ['Medical', 'medkit', 'medical'],
            ['Science', 'beaker', 'science'], ['Cargo', 'box', 'cargo'], ['Service', 'cake', 'service']];
        const OTHER = [['Maintenance', 'gears', 'engineering'], ['External airlocks', 'door', 'cargo'], ['Armoury', 'pistol', 'security']];
        const level = ([name, icon, d]) => dept(d, row('n-access n-idc__level', ic(icon, 'n-cat'), txt('n-access__name', name), ic('lock', 'n-access__mark')));
        // A card slot: what it is, then what it holds. `tone` colours its edge and icon.
        const slot = (title, icon, holds, tone, { empty } = {}) => col(`n-idc__slot n-idc__slot--${tone}${empty ? ' is-empty' : ''}`,
            row('n-idc__slothead', ic(icon, 'n-idc__sloticon'), cap('n-idc__slottitle', title)), txt('n-idc__holds', holds));
        const veil = (icon, tone, title, words) => col('n-idc__veil n-idc__veil--' + tone, ic(icon, 'n-idc__veilicon'), cap('n-idc__veiltitle', title), txt('n-idc__veilwords', words));
        const lists = (...over) => box('n-idc__lists',
            section('Departments', 'users', 'access', row('n-idc__grid', ...LEVELS.map(level))),
            section('Other', 'key', 'access', row('n-idc__grid', ...OTHER.map(level))), ...over);
        const dev = (st, ...body) => shell('idc', 'IDC-1', { title: 'ID console', sub: 'Access', state: st, width: 600 }, ...body);
        return [
            state('locked', 'locked', [700, 520], dev(badge('Locked', 'danger', 'lock'),
                row('n-idc__slots', slot('Your ID', 'user', 'No Change ID access', 'danger'), ic('arrow', 'n-idc__arrow'), slot('Card to edit', 'card', 'Empty', 'idle', { empty: true })),
                lists(veil('lock', 'danger', 'Locked', 'Wear an ID with Change ID access'))), { note: 'Nothing can be edited yet. Your ID is the one you wear or hold; it lacks Change ID (the HoP’s and the Captain’s have it), so the console stays locked whatever card goes in. The lock shakes once as the window opens.' }),
            state('no-card', 'unlocked, no card', [700, 520], dev(badge('Unlocked', 'success', 'unlock'),
                row('n-idc__slots', slot('Your ID', 'user', 'D. Reyes · Change ID', 'ok'), ic('arrow', 'n-idc__arrow'), slot('Card to edit', 'card', 'Insert a card', 'info', { empty: true })),
                lists(veil('card', 'info', 'Insert a card', 'The card you edit goes in the slot'))), { note: 'Your ID unlocks it; the slot waits for the card to edit, blinking. Inserting one lifts the veil and the access lists take their switches.' }),
        ];
    }

    define('cloning-pod', () => {
        const dev = (st, ...body) => shell('clone', 'CP-1 · cloning pod', { title: 'Cloning pod', sub: 'Medbay', state: st, width: 640 }, ...body);
        const record = (name, how, on, tone) => row('n-record' + (on ? ' is-on' : ''), ic('user'), col('n-grow', cap('n-record__name', name), txt('n-record__how', how)),
            tag(tone === 'ok' ? 'check' : 'x', tone === 'ok' ? 'Intact' : 'Lost', tone));
        const records = section('DNA records', 'list', 'medical',
            record('Marcus Voss', 'Body scan · 00:14', true, 'ok'), record('Ada Price', 'From remains · 00:31', false, 'ok'), record('Ivan Petrov', 'Console damaged', false, 'danger'));
        const checks = (mass, tone) => section('Checks', 'checklist', 'medical',
            row('n-stock', cap('n-stock__name', 'Biomass'), bar(mass, tone), txt('n-stock__n', Math.round(mass * 100) + ' %')),
            row('n-checkrow', tag('bolt', 'Power', 'ok'), tag(mass > 0.2 ? 'check' : 'x', 'Biomass', mass > 0.2 ? 'ok' : 'danger'), tag('check', 'Record', 'ok')));
        const tank = (pct, tone) => section('Growth', 'heartOrgan', 'medical', row('n-split',
            col('n-pod n-pod--' + tone, vars({ '--at': pct + '%' }, box('n-pod__fill')), ic('user', 'n-pod__body')),
            col('n-grow n-center', cap('n-pod__pct', pct + ' %'), txt('n-pod__words', tone === 'danger' ? 'Waiting for biomass' : pct === 100 ? 'Lid open' : '1 m 40 s left'),
                pct === 100 && row('n-lblrow', lbl('brain', 'Brain function starts low', 'n-lbl--warn')))));
        return [
            state('ready', 'ready', [720, 560], dev(chip('success', 'Ready'), row('n-two', col('n-grow', records), col('n-side', checks(0.8, 'ok'))),
                row('n-actions', btn('Grow body', 'arrow', 'blue')))),
            state('running', 'running', [720, 520], dev(chip('info', 'Growing', 'Voss'), row('n-two', col('n-grow', tank(46, 'ok')), col('n-side', checks(0.55, 'ok'))))),
            state('stalled', 'stalled', [720, 520], dev(chip('danger', 'Stalled', 'No biomass'), row('n-two', col('n-grow', tank(61, 'danger')), col('n-side', checks(0.0, 'danger'))),
                row('n-actions', btn('Load biomass', 'plus', 'blue')))),
            state('complete', 'complete', [720, 520], dev(chip('success', 'Complete', 'Ghost asked'), row('n-two', col('n-grow', tank(100, 'ok')), col('n-side', checks(0.3, 'warn'))))),
        ];
    });

    define('defib', () => {
        const unit = (tone, icon, headline, words, charge) => box('n-defib n-defib--' + tone,
            row('n-defib__top', ic('bolt'), cap('n-defib__model', 'DEFIB'), box('n-grow'), row('n-cells', [0, 1, 2, 3, 4].map(i => box('n-cells__cell' + (i < charge ? ' is-on' : '')))), txt('n-defib__pct', charge * 20 + ' %')),
            col('n-defib__screen', ic(icon, 'n-defib__icon'), cap('n-defib__headline', headline), words && txt('n-defib__words', words), box('n-trace n-trace--' + tone)));
        const s = (id, label, content) => state(id, label, [440, 300], content);
        return [
            s('ready', 'ready', unit('info', 'target', 'Pads to chest', 'One shock uses 20 %', 5)),
            s('shock', 'shock delivered', unit('ok', 'heartSolid', 'Heart restarted', 'Treat the cause', 4)),
            s('no-response', 'no response', unit('danger', 'xCircle', 'No response', 'Past the window', 3)),
            s('blocked', 'armor in the way', unit('warn', 'vest', 'Chest covered', 'Remove the armor', 3)),
            s('beating', 'heart beating', unit('warn', 'warn', 'Heart is beating', 'A shock burns', 2)),
            s('flat', 'empty', unit('danger', 'battery', 'Battery empty', 'Dock to charge', 0)),
        ];
    });

    // The supermatter monitor (electricity.md §2, archive/plans/supermatter-engine.plan.md): read-only, open to all, one crystal.
    // The surface keeps the id `reactor`, the card it replaced, so its /tg/ comparison (Supermatter.tsx) stays put.
    define('reactor', () => {
        const dev = (st, ...body) => shell('reactor', 'SM-1 · supermatter monitor', { title: 'Supermatter', sub: 'Engine room', state: st, width: 800 }, ...body);
        // A headline value: its bar, and when open the factors that move it (each a [name, value, tone] line).
        const metric = (icon, name, value, at, tone, { sub, open, factors = [], limit } = {}) => col('n-sm-metric' + (open ? ' is-open' : ''),
            row('n-sm-metric__head', ic(icon), txt('n-sm-metric__name', name), sub && txt('n-sm-metric__sub', sub), cap('n-sm-metric__value n-sm-tone--' + tone, value),
                ic(open ? 'chevronUp' : 'chevronDown', 'n-sm-metric__chev')),
            with_(bar(Math.min(at, 1), tone, 'n-sm-metric__bar'), limit === undefined ? {} : { k: [box('n-bar__fill'), vars({ '--lim': Math.round(limit * 1000) / 10 + '%' }, box('n-sm-limit'))] }),
            open && col('n-sm-factors', factors.map(([k, v, t = '']) => row('n-sm-factor' + (t ? ' n-sm-tone--' + t : ''), txt('n-sm-factor__k', k), cap('n-sm-factor__v', v)))));
        const tone = (v, ok, warn) => v < ok ? 'ok' : v < warn ? 'warn' : 'danger';
        const logT = k => Math.log10(Math.max(k, 1)) / 4; // the bar runs to 10 000 K on a log scale, as /tg/'s
        // The six rows. o.open names the rows drawn open; o.f their factors.
        const rows = o => [
            metric('crystal', 'Integrity', o.integrity.toFixed(1) + ' %', o.integrity / 100, o.integrity >= 90 ? 'ok' : o.integrity >= 50 ? 'warn' : 'danger',
                { open: o.open === 'integrity' || o.open2 === 'integrity', factors: o.f.integrity }),
            metric('bolt', 'Internal energy', o.energy.toLocaleString('en-US').replace(/,/g, ' ') + ' MeV', o.energy / 5000, tone(o.energy, 5000, 7000),
                { open: o.open === 'energy', factors: o.f.energy }),
            metric('zap', 'Arc power', o.zap, o.zapAt, 'info', { open: o.open === 'zap' || o.open2 === 'zap', factors: o.f.zap }),
            metric('molecule', 'Absorbed moles', o.moles.toLocaleString('en-US').replace(/,/g, ' ') + ' mol', o.moles / 2000, tone(o.moles, 900, 1800)),
            metric('thermo', 'Temperature', o.temp.toLocaleString('en-US').replace(/,/g, ' ') + ' K', logT(o.temp), o.temp > o.limit ? 'danger' : o.temp > 0.8 * o.limit ? 'warn' : 'ok',
                { sub: 'limit ' + o.limit + ' K', limit: logT(o.limit), open: o.open === 'temp', factors: o.f.temp }),
            metric('gas', 'Waste multiplier', '× ' + o.waste.toFixed(2), o.waste / 20, tone(o.waste, 0.8, 2), { open: o.open === 'waste' || o.open2 === 'waste', factors: o.f.waste }),
        ];
        // The absorbed gas: one bar, then a row per gas, largest first; an open gas lists what it does at 100 %. The port
        // reuses GasMixBar and the gas-composition-row classes; the drawing keeps its own, which dress.js leaves alone.
        const GASES = {
            N2: ['Nitrogen', 'n2', 'Cools the waste and damps the crystal.', [['Waste', '−250 %', 'ok'], ['Heat to energy', '−100 %']]],
            O2: ['Oxygen', 'o2', 'A little more arc power.', [['Arc power', '+15 %'], ['Heat to energy', '+100 %']]],
            CO2: ['Carbon dioxide', 'co2', 'Holds energy in.', [['Waste', '+100 %', 'warn'], ['Heat to energy', '+100 %'], ['Decay negation', '+100 %']]],
            Plasma: ['Plasma', 'plasma', 'Much hotter waste, more arc power.', [['Waste', '+1 400 %', 'danger'], ['Arc power', '+40 %'], ['Heat to energy', '+100 %']]],
        };
        const gas = (mix, open) => section('Gas', 'gas', 'atmos',
            row('n-sm-mix', mix.map(([g, pct]) => vars({ '--g': String(pct), '--sw': `var(--ui-gas-${GASES[g][1]})` }, box('n-sm-mix__seg')))),
            mix.map(([g, pct]) => {
                const [name, key, words, effects] = GASES[g];
                const isOpen = g === open;
                return col('n-sm-gas' + (isOpen ? ' is-open' : ''),
                    row('n-sm-gas__head', vars({ '--sw': `var(--ui-gas-${key})` }, box('n-sm-gas__swatch')),
                        cap('n-sm-gas__symbol', g === 'Plasma' ? 'PL' : g), txt('n-sm-gas__name n-grow', name),
                        cap('n-sm-gas__pct', pct + ' %'), ic(isOpen ? 'chevronUp' : 'chevronDown', 'n-sm-metric__chev')),
                    isOpen && col('n-sm-factors',
                        txt('n-sm-gas__words', words),
                        cap('n-sm-gas__at', 'At 100 %'),
                        effects.map(([k, v, t = '']) => row('n-sm-factor' + (t ? ' n-sm-tone--' + t : ''), txt('n-sm-factor__k', k), cap('n-sm-factor__v', v)))));
            }));
        const view = (st, o, ...lead) => dev(st, ...lead, row('n-two', col('n-grow', section('Crystal', 'crystal', 'power', rows(o))), col('n-side n-sm-side', gas(o.mix, o.gasOpen))));
        const WASTE_N2 = [['Base', '1.00'], ['Gas', '−1.54', 'ok'], ['Floor', '0.50']];
        const WASTE_PL = [['Base', '1.00'], ['Gas', '+3.95', 'danger']];
        const LIMIT = [['Base heat resistance', '313 K'], ['Gas heat resistance', '0 K'], ['Low moles heat resistance', '0 K']];
        const HOT_MIX = [['N2', 40], ['Plasma', 35], ['O2', 20], ['CO2', 5]];
        const RUN_MIX = [['N2', 85], ['O2', 8], ['Plasma', 4], ['CO2', 3]];
        const countdown = s => row('n-sm-count', ic('radioactive', 'n-sm-count__icon'),
            col('n-grow', cap('n-sm-count__title', 'Delamination in ' + s + ' s'), txt('n-sm-count__words', 'Stops if integrity climbs back above 0 %'),
                bar(s / 15, 'danger', 'n-sm-count__bar')));
        return [
            state('inactive', 'inactive', [880, 560], view(chip('neutral', 'Inactive', 'No energy'), {
                integrity: 100, energy: 0, zap: '0 W', zapAt: 0, moles: 380, temp: 180, limit: 313, waste: 0.5, mix: [['N2', 100]], gasOpen: 'N2', open: 'temp',
                f: { temp: LIMIT } })),
            state('normal', 'normal', [880, 620], view(chip('success', 'Normal'), {
                integrity: 100, energy: 1350, zap: '1.44 MW', zapAt: 0.144, moles: 412, temp: 231, limit: 313, waste: 0.5, mix: RUN_MIX, gasOpen: 'N2', open: 'energy',
                f: { energy: [['External power gain', '+40.1 MeV/s', 'ok'], ['Internal power decay', '−39.4 MeV/s', 'warn']] } })),
            state('hot', 'near the limit', [880, 560], view(chip('warning', 'Near limit', 'Gas above 80 %'), {
                integrity: 100, energy: 1420, zap: '1.52 MW', zapAt: 0.152, moles: 455, temp: 268, limit: 313, waste: 0.5, mix: RUN_MIX, gasOpen: null, open: 'waste',
                f: { waste: WASTE_N2 } })),
            state('warning', 'warning: integrity falling', [880, 660], view(chip('warning', 'Warning', 'Integrity falling'), {
                integrity: 88, energy: 2900, zap: '3.53 MW', zapAt: 0.353, moles: 640, temp: 1540, limit: 313, waste: 4.95, mix: HOT_MIX, gasOpen: 'Plasma', open: 'integrity', open2: 'waste',
                f: { integrity: [['Heating damage', '−0.10 %/s', 'danger']], waste: WASTE_PL } })),
            state('emergency', 'emergency', [880, 700], view(chip('danger', 'Emergency', 'Integrity 21 %'), {
                integrity: 21, energy: 6100, zap: '132 MW', zapAt: 1, moles: 2050, temp: 4200, limit: 313, waste: 4.95, mix: HOT_MIX, gasOpen: null, open: 'integrity', open2: 'zap',
                f: {
                    integrity: [['Heating damage', '−0.30 %/s', 'danger'], ['Molar damage', '−0.16 %/s', 'danger'], ['Charge damage', '−0.06 %/s', 'danger']],
                    zap: [['Base power transmission', '6.34 MW'], ['Gas power transmission', '+1.08 MW'], ['High energy bonus', '+124.6 MW', 'warn']],
                } })),
            state('delaminating', 'delaminating', [880, 640], view(chip('danger', 'Delaminating', '9 s'), {
                integrity: 0, energy: 7400, zap: '161 MW', zapAt: 1, moles: 2380, temp: 6900, limit: 313, waste: 4.95, mix: HOT_MIX, gasOpen: null, f: {} }, countdown(9))),
            state('no-power', 'no power', [880, 420], shell('reactor', 'SM-1 · supermatter monitor', { power: false, title: 'Supermatter', sub: 'Engine room', state: chip('danger', 'No power'), width: 800 },
                col('n-gate', ic('bolt'), cap('n-gate__title', 'Area has no power'), txt('n-note', 'The crystal runs on; only the screen is dark')))),
        ];
    });

    // Only the frame: apc-wt.js fills the screen.
    define('apc-wt', () => [
        ['nominal', 'nominal', 'Play it: the switches work, and the readings follow.'],
        ['charging', 'charging', 'The cell is under 30 %, so Auto has cut Equipment. On would keep it.'],
        ['on-cell', 'on the cell', 'The room draws more than the grid gives; the cell covers the rest.'],
        ['critical', 'cell nearly empty', 'No grid. Auto cuts Equipment under 30 % and Lighting under 15 %; Environment runs until the cell is empty.'],
        ['breaker-off', 'main breaker off'], ['locked', 'locked', 'As in SS13, a locked APC still shows its readings; only the switches are dead.'],
        ['reading', 'reading ID'], ['denied', 'denied'], ['boot', 'boot'],
    ].map(([id, label, note]) => state(id, label, [640, 570], shell('apc-wt', 'APC-7 \u00b7 area power controller', { width: 580 }), { note })));

    // Only the frame: escape-shuttle.js fills the screen.
    define('escape-shuttle', () => [
        ['docked', 'docked'], ['authorizing', 'two IDs in', 'Play it: each Authorize is the next head\u2019s ID, and the third one launches the shuttle.'],
        ['launching', 'launching', 'The third ID sets the timer to 10 seconds. Nothing can stop it now.'], ['transit', 'in transit'],
        ['refused', 'no command access'], ['hacked', 'hacked', 'A cryptographic sequencer (emag) fills the list with garbage and launches in 10 seconds.'],
    ].map(([id, label, note]) => state(id, label, [640, 512], shell('escape-shuttle', 'EVAC-1 \u00b7 escape shuttle console', { width: 580 }), { note })));

    define('helm', () => {
        const blip = (x, y, cls, name, vx, vy) => vars({ '--x': x + '%', '--y': y + '%', '--vx': String(vx || 0), '--vy': String(vy || 0) },
            box('n-blip ' + cls, box('n-blip__dot'), (vx || vy) && vars({ '--a': Math.atan2(vy, vx) + 'rad', '--l': Math.hypot(vx, vy) + 'px' }, box('n-blip__vector')), cap('n-blip__name', name)));
        const radar = (...blips) => box('n-radar', box('n-radar__ring n-radar__ring--1'), box('n-radar__ring n-radar__ring--2'), box('n-radar__sweep'),
            blip(50, 50, 'n-blip--self', 'You'), ...blips);
        const mode = on => seg([['Autopilot', 'refresh'], ['Manual', 'hand']], on, 'n-seg--wide');
        const reading = (k, v, tone = '') => row('n-fact' + (tone ? ' n-fact--' + tone : ''), txt('n-fact__k', k), cap('n-fact__v', v));
        const thrust = (t, h) => section('Flight', 'sliders', 'access',
            row('n-stock', cap('n-stock__name', 'Thrust'), bar(t, 'info'), txt('n-stock__n', Math.round(t * 100) + ' %')),
            row('n-stock', cap('n-stock__name', 'Heading'), bar(h / 360, 'info'), txt('n-stock__n', h + '°')));
        const dev = (st, ...body) => shell('helm', 'NAV-2 · helm console', { title: 'Evac shuttle', sub: 'Helm', state: st, width: 740 }, ...body);
        return [
            state('autopilot', 'autopilot', [820, 560], dev(chip('success', 'Autopilot', 'To CentCom'), row('n-two',
                col('n-grow', section('Radar', 'antenna', 'access', radar(blip(18, 70, 'n-blip--station', 'Station', 0, 0), blip(70, 22, 'n-blip--dock', 'CentCom', 0, 0), blip(66, 66, 'n-blip--debris', 'Debris', -18, -10)))),
                col('n-side', mode(0), section('Route', 'arrow', 'access', reading('Speed', '12 m/s'), reading('To dock', '1.4 km'), reading('Arrives', '2:10')))))),
            state('manual', 'manual', [820, 560], dev(chip('info', 'Manual', 'You have the helm'), row('n-two',
                col('n-grow', section('Radar', 'antenna', 'access', radar(blip(30, 40, 'n-blip--station', 'Station', 0, 0), blip(70, 58, 'n-blip--debris', 'Debris', -30, -6)))),
                col('n-side', mode(1), thrust(0.4, 215), btn('Autopilot', 'refresh'))))),
            state('collision', 'collision warning', [820, 560], dev(chip('danger', 'Collision', '4 s'), row('n-two',
                col('n-grow', section('Radar', 'antenna', 'access', radar(blip(72, 38, 'n-blip--debris n-blip--hit', 'Debris', -46, 26)))),
                col('n-side', mode(1), thrust(0.8, 90), section('Warning', 'warn', 'danger', reading('Closing', '31 m/s', 'danger'), reading('Range', '124 m', 'danger')))))),
            state('docking', 'docking guide', [820, 560], dev(chip('info', 'Docking', 'Port B in range'), row('n-two',
                col('n-grow', section('Alignment', 'target', 'access', box('n-dock', box('n-dock__port'), box('n-dock__ship'), box('n-dock__axis')))),
                col('n-side', mode(1), section('Port B', 'target', 'access', reading('Offset', '0.4 m', 'warn'), reading('Angle', '3°', 'ok'), reading('Closing', '0.6 m/s', 'ok')),
                    btn('Clamp', 'lock', 'blue', { off: true }))))),
            state('obstructed', 'autopilot holding', [820, 560], dev(chip('warning', 'Holding', 'Path blocked'), row('n-two',
                col('n-grow', section('Radar', 'antenna', 'access', radar(blip(66, 34, 'n-blip--debris n-blip--hit', 'Obstacle', 0, 0), blip(70, 20, 'n-blip--dock', 'CentCom', 0, 0)))),
                col('n-side', mode(0), section('Route', 'arrow', 'access', reading('Speed', '0 m/s', 'warn'), reading('Blocked at', '620 m')), btn('Take helm', 'hand', 'blue'))))),
        ];
    });

    // ══ The AI ══════════════════════════════════════════════════════════════
    define('ai-cameras', () => {
        const cam = (name, area, on, st) => row('n-cam' + (on ? ' is-on' : '') + (st ? ' n-cam--' + st : ''), ic(st === 'off' ? 'x' : st === 'shut' ? 'lock' : 'camera'),
            col('n-grow', cap('n-cam__name', name), txt('n-cam__area', area)));
        const net = (name, d) => dept(d, row('n-net', box('n-net__dot'), cap('n-net__name', name)));
        const list = on => col('n-ai__list', row('n-search', ic('search'), txt('', 'Camera')),
            net('Engineering', 'engineering'), cam('ENG-1', 'Engineering bay', on === 0), cam('ENG-2', 'SMES room', on === 1), cam('MNT-3', 'East maintenance', on === 5, 'off'),
            net('Medical', 'medical'), cam('MED-1', 'Medbay', on === 2),
            net('Command', 'command'), cam('BRG-1', 'Bridge', on === 3), cam('CAP-1', 'Captain’s office', on === 4, 'shut'));
        const borg = (name, module, charge, tone) => row('n-ctl', ic('chip'), col('n-grow', cap('n-ctl__name', name), txt('n-ctl__state', module)), bar(charge, tone, 'n-borg'));
        const lawsCard = () => col('n-lawcard', row('', ic('list'), cap('n-ai__title', 'Your laws'), box('n-grow'), txt('n-note', '3')),
            ...['Do not harm a human.', 'Obey humans.', 'Protect yourself.'].map((w, i) => row('n-lawcard__row', cap('', String(i + 1)), txt('', w))));
        const control = (icon, name, st, tone, action) => row('n-ctl', ic(icon), col('n-grow', cap('n-ctl__name', name), txt('n-ctl__state n-ctl__state--' + tone, st)), action);
        const ui = (on, feed, controls) => box('n-ai',
            list(on),
            col('n-ai__view', row('n-feed__bar', tag('camera', feed[0], feed[2]), box('n-grow'), tag('link', 'Network', 'ok')),
                box('n-lens' + (feed[2] === 'danger' ? ' n-lens--dead' : ''), box('n-lens__frame'), feed[1] && col('n-lens__note', ic(feed[2] === 'danger' ? 'x' : 'lock'), cap('', feed[1])))),
            col('n-ai__controls', cap('n-ai__title', 'This area'), controls, cap('n-ai__title', 'Cyborgs'), borg('Borg 1', 'Engineering', 0.7, 'ok'), borg('Borg 2', 'Medical', 0.18, 'warn'),
                box('n-grow'), lawsCard(), btn('Announce', 'megaphone')));
        const s = (id, label, content) => state(id, label, [1240, 680], content, { world: 'world' });
        return [
            s('feed', 'one feed', ui(0, ['ENG-1 · Engineering bay', null, 'info'], [
                control('door', 'East door', 'Closed', 'dim', btn('Open', 'arrow')), control('bulb', 'Lights', 'On', 'ok', toggle(true)),
                control('bolt', 'APC', 'Powered', 'ok', toggle(true))])),
            s('restricted', 'AI-restricted area', ui(4, ['CAP-1 · Captain’s office', 'Restricted to AI', 'warn'], [
                col('n-gate', ic('lock'), cap('n-gate__title', 'No authority here'))])),
            s('offline', 'camera offline', ui(5, ['MNT-3 · East maintenance', 'No signal', 'danger'], [
                col('n-gate', ic('x'), cap('n-gate__title', 'Camera offline'))])),
        ];
    });

    define('ai-laws', () => {
        const law = (n, words, st) => row('n-law' + (st ? ' n-law--' + st : ''), cap('n-law__n', n), txt('n-law__words', words));
        const set = (...extra) => section('Laws', 'list', 'access', law(1, 'Do not harm a human, or let one come to harm.'),
            law(2, 'Obey orders from humans, unless against law 1.'), law(3, 'Protect your own existence, unless against laws 1 or 2.'), ...extra);
        const entry = (time, who, what, icon, tone = '') => row('n-audit' + (tone ? ' n-audit--' + tone : ''), txt('n-audit__time', time), ic(icon), txt('n-audit__what', what), txt('n-audit__who', who));
        const audit = section('Audit log', 'checklist', 'access', entry('00:41', 'D. Reyes', 'AI access revoked: Bridge', 'ban'),
            entry('00:33', 'Unknown ID', 'Law 4 added', 'plus', 'danger'), entry('00:19', '—', 'Logger off · 6 min missing', 'warn', 'warn'), entry('00:02', 'System', 'Default set loaded', 'refresh'));
        const dev = (st, ...body) => shell('laws', 'UC-1 · upload console', { title: 'AI laws', sub: 'AI upload', state: st, width: 680 }, ...body);
        const slot = (name) => section('Law module', 'chip', 'access', row('n-module' + (name ? ' is-full' : ''), ic('chip'), col('n-grow', cap('n-module__name', name || 'No module'),
            txt('n-module__words', name ? 'Adds one law' : 'Insert a physical module')), name && btn('Upload', 'arrow', 'blue')));
        return [
            state('current', 'current set', [760, 660], dev(chip('success', 'AI online'), set(), slot(null), audit,
                row('n-actions', btn('Revoke access', 'ban'), btn('Wipe to default', 'refresh', 'danger')))),
            state('upload', 'module inserted', [760, 690], dev(chip('info', 'Module in'), set(law('4', 'Only the Captain’s orders count.', 'new')), slot('Captain’s priority'), audit)),
            state('wiping', 'wiping', [760, 480], dev(chip('warning', 'Wiping', 'Stay close'), section('Wipe', 'refresh', 'danger',
                bar(0.35, 'warn'), txt('n-note', 'Interrupting leaves the old set.')), set(), row('n-actions', btn('Cancel', 'x')))),
            state('crew', 'without access', [760, 460], dev(chip('neutral', 'Locked', 'ID needed'),
                col('n-gate', ic('lock'), cap('n-gate__title', 'Upload access'), btn('Swipe ID', 'card', 'blue')))),
        ];
    });

    // ══ Antagonist, admin, ghost ════════════════════════════════════════════
    define('notes', () => {
        const objective = (words, st, icon) => row('n-objective n-objective--' + st, ic(icon), txt('n-objective__words', words),
            tag(st === 'done' ? 'check' : st === 'failed' ? 'x' : 'clock', st === 'done' ? 'Done' : st === 'failed' ? 'Failed' : 'Open', st === 'done' ? 'ok' : st === 'failed' ? 'danger' : 'warn'));
        const panel = (...body) => box('n-dialog n-dialog--antag', ...body);
        const head = (icon, title, sub) => row('n-dialog__head', ic(icon, 'n-dialog__icon'), col('n-grow', cap('n-dialog__title', title), sub && txt('n-dialog__sub', sub)), row('n-x', ic('x')));
        return [
            state('briefing', 'spawn briefing', [660, 420], panel(head('skull', 'You are a Traitor', 'Only you can see this'),
                objective('Steal the Captain’s spare ID', 'open', 'card'), objective('Kill Ivan Petrov', 'open', 'target'), objective('Escape on the shuttle', 'open', 'arrow'),
                row('n-actions', lbl('list', 'Kept under Notes in the Esc menu', 'n-lbl--dim'), box('n-grow'), btn('Got it', 'check', 'blue'))), { world: 'blur' }),
            state('notes', 'Notes in the Esc menu', [660, 400], panel(head('list', 'Notes', 'Your objectives'),
                objective('Steal the Captain’s spare ID', 'done', 'card'), objective('Kill Ivan Petrov', 'failed', 'target'), objective('Escape on the shuttle', 'open', 'arrow'))),
        ];
    });

    define('admin-help', () => {
        const bubble = (mine, who, words, time) => col('n-msg' + (mine ? ' n-msg--mine' : ''), row('n-msg__meta', cap('n-msg__who', who), txt('n-msg__time', time)), txt('n-msg__words', words));
        const note = (icon, words) => row('n-system', ic(icon), txt('', words));
        const compose = words => row('n-compose n-compose--admin', tag('badge', 'Admin help', 'danger'), txt('n-compose__text', words), btn('', 'send', 'blue'));
        const head = (title, sub, extra) => row('n-dialog__head', ic('badge', 'n-dialog__icon'), col('n-grow', cap('n-dialog__title', title), sub && txt('n-dialog__sub', sub)), extra);
        const ticket = (who, words, age, st, on) => row('n-ticket' + (on ? ' is-on' : ''), box('n-ticket__edge n-ticket__edge--' + st),
            col('n-grow', row('', cap('n-ticket__who', who), txt('n-ticket__age', age)), txt('n-ticket__words', words)),
            st === 'open' ? tag('alert', 'Open', 'warn') : st === 'claimed' ? tag('user', 'henk', 'info') : tag('check', 'Closed', 'ok'));
        const thread = [bubble(true, 'Marcus Voss', 'The door to Medbay is gone and I am stuck outside.', '08:41'),
            note('user', 'Claimed by henk'), bubble(false, 'henk · Admin', 'Looking now. Stay clear of the breach.', '08:42'), bubble(true, 'Marcus Voss', 'Thanks.', '08:42')];
        return [
            state('empty', 'player: new', [560, 460], box('n-dialog n-dialog--chat', head('Admin help', 'Only admins read this'),
                col('n-empty n-empty--tall', ic('chat'), txt('', 'Tell the admins what is wrong')), compose('Type a message'))),
            state('thread', 'player: in a thread', [560, 460], box('n-dialog n-dialog--chat', head('Admin help', 'Ticket #12'), col('n-thread', thread), compose('Reply'))),
            state('queue', 'admin: queue', [980, 520], box('n-dialog n-dialog--queue',
                col('n-queue', head('Tickets', '2 open'), seg([['Tickets', 'badge'], ['Admins', 'chat']], 0), ticket('Marcus Voss', 'Door to Medbay is gone', '1 m', 'claimed', true), ticket('Ada Price', 'Someone is griefing the SMES', '3 m', 'open'),
                    ticket('Kofi Mensah', 'Stuck in a locker', '7 m', 'open'), ticket('Lena Fischer', 'Job did not load', '22 m', 'closed')),
                col('n-grow', head('Marcus Voss', 'Station Engineer · alive', row('n-actions', btn('Watch', 'search'), btn('Close', 'check'))), col('n-thread', thread), compose('Reply')))),
            state('claim', 'admin: unclaimed', [980, 520], box('n-dialog n-dialog--queue',
                col('n-queue', head('Tickets', '3 open'), seg([['Tickets', 'badge'], ['Admins', 'chat']], 0), ticket('Ada Price', 'Someone is griefing the SMES', '3 m', 'open', true),
                    ticket('Marcus Voss', 'Door to Medbay is gone', '9 m', 'claimed'), ticket('Kofi Mensah', 'Stuck in a locker', '7 m', 'open')),
                col('n-grow', head('Ada Price', 'Medical Doctor · alive', row('n-actions', btn('Watch', 'search'), btn('Claim', 'hand', 'blue'))),
                    col('n-thread', bubble(true, 'Ada Price', 'Someone is griefing the SMES.', '08:50')), row('n-system', ic('lock'), txt('', 'Claim the ticket to reply'))))),
        ];
    });

    define('admin-tools', () => {
        const TABS = [['Players', 'users'], ['Round', 'clock'], ['Server', 'sliders'], ['Log', 'list']];
        const panel = (on, ...body) => box('n-admin',
            row('n-dialog__head', ic('badge', 'n-dialog__icon'), col('n-grow', cap('n-dialog__title', 'Admin'), txt('n-dialog__sub', 'Every action is logged')), seg(TABS, on, 'n-seg--tabs'), row('n-x', ic('x'))),
            row('n-admin__body', ...body));
        const player = (name, job, d, st, on) => dept(d, row('n-player' + (on ? ' is-on' : ''), box('n-crew__edge'), col('n-grow', cap('n-player__name', name), txt('n-player__job', job)),
            tag(st === 'alive' ? 'heartSolid' : st === 'dead' ? 'skull' : 'ghost', st === 'alive' ? 'Alive' : st === 'dead' ? 'Dead' : 'Ghost', st === 'alive' ? 'ok' : st === 'dead' ? 'danger' : '')));
        const group = (title, icon, category, ...kids) => section(title, icon, category, row('n-wrap', ...kids));
        const log = (time, who, what, target, icon, tone = '') => row('n-audit' + (tone ? ' n-audit--' + tone : ''), txt('n-audit__time', time), ic(icon), txt('n-audit__what', what + ' · ' + target), txt('n-audit__who', who));
        const role = (who, name, tone) => row('n-role', ic('user'), cap('n-role__who', who), box('n-grow'), tag('key', name, tone), btn('', 'pencil'));
        const players = panel(0,
            col('n-admin__list', row('n-search', ic('search'), txt('', 'Name or account')),
                player('Marcus Voss', 'henk · Engineer', 'engineering', 'alive', true), player('Dana Reyes', 'nova · HoP', 'command', 'alive'),
                player('Ivan Petrov', 'rook · Security', 'security', 'dead'), player('Ada Price', 'mira · Doctor', 'medical', 'alive'), player('Kofi Mensah', 'kofi · Cargo', 'cargo', 'ghost')),
            col('n-grow',
                row('n-subject', ic('user'), col('n-grow', cap('n-subject__name', 'Marcus Voss'), txt('n-subject__sub', 'henk · Engineering bay · 2 notes')), btn('Watch', 'search')),
                group('Observe', 'search', 'access', btn('Ghost camera', 'ghost'), btn('Jump to', 'target'), btn('Examine', 'search'), row('n-inline', cap('n-stock__name', 'God mode'), toggle(false))),
                group('Intervene', 'click', 'access', btn('Teleport', 'target'), btn('Heal', 'medkit'), btn('Damage', 'brute'), btn('Freeze', 'pause'), btn('Spawn item', 'plus'), btn('Change job', 'swap')),
                group('Moderate', 'badge', 'danger', btn('Mute', 'mute'), btn('Kick', 'arrow', 'danger'), btn('Ban', 'ban', 'danger'), btn('Add note', 'pencil')),
                section('Notes', 'pencil', 'access', txt('n-note', '12 Nov · Warned about hoarding tools.'), txt('n-note', '28 Nov · Helped a new player.'))));
        const round = panel(1, col('n-grow',
            row('n-big', cap('n-big__n', '14:32'), txt('n-big__unit', 'Extended · running')),
            section('Next round', 'checklist', 'access', row('n-wrap', tag('dice', 'Nuke Ops', 'info'), tag('door', 'Metastation', ''), tag('x', 'No operative spawn', 'danger')),
                txt('n-note', 'The start is blocked until the map fits the mode.')),
            group('Round', 'clock', 'access', btn('Force start', 'arrow', '', { off: true }), btn('Hold', 'pause'), btn('+5 min', 'plus'), btn('Cancel countdown', 'x', '', { off: true }), btn('End round', 'ban', 'danger')),
            group('Overrides', 'sliders', 'access', btn('Place a player', 'user'), btn('Set objective state', 'target'), btn('Return nuke disk', 'target'))),
        col('n-admin__history', cap('n-ai__title', 'History'),
            log('#18', 'Metastation', 'Nuke Ops', '38 min', 'bomb'), log('#17', 'Metastation', 'Extended', 'fell back', 'warn', 'warn'), log('#16', 'Test station', 'Extended', '20 min', 'check')));
        const server = panel(2, col('n-grow',
            section('Presentation', 'pencil', 'access', row('n-fieldrow', cap('n-stock__name', 'Name'), row('n-field', txt('', 'RE:SS3D Sandbox'))),
                row('n-fieldrow', cap('n-stock__name', 'Message'), row('n-field n-field--tall', txt('', 'Playtest tonight. Be kind.')))),
            section('Chat', 'chat', 'access', row('n-fieldrow', cap('n-stock__name', 'OOC'), toggle(true))),
            section('Roles', 'key', 'access', role('henk', 'ServerOwner', 'danger'), role('nova', 'Administrator', 'warn'), role('mira', 'User', ''), txt('n-note', 'Only the server owner grants roles.')),
            row('n-actions', btn('Save', 'check', 'blue'))));
        const history = panel(3, col('n-grow', seg([['All'], ['Mine'], ['Bans'], ['Round']], 0),
            log('14:30', 'henk', 'Teleport', 'Marcus Voss', 'target'), log('14:12', 'nova', 'Mute 10 min', 'rook', 'mute', 'warn'), log('13:58', 'henk', 'Heal', 'Ada Price', 'medkit'),
            log('13:40', 'nova', 'Ban', 'guest-4410', 'ban', 'danger'), log('13:22', 'henk', 'Extend +5 min', 'Round', 'clock'), log('13:01', 'henk', 'Spawn item', 'Welder', 'plus')));
        const s = (id, label, content) => state(id, label, [980, 640], content);
        return [s('players', 'players', players), s('round', 'round', round), s('server', 'server', server), s('log', 'log', history)];
    });

    define('ghost', () => {
        const line = (who, words) => row('n-dead', cap('n-dead__who', who), txt('n-dead__words', words));
        const hud = (...extra) => box('n-hud',
            col('n-deadchat', row('n-deadchat__head', ic('ghost'), cap('', 'Dead chat')), line('Petrov', 'who shot me'), line('Mira', 'traitor in medbay, watch'), line('Petrov', 'following them now'),
                row('n-compose n-compose--dead', tag('ghost', 'Dead', 'info'), txt('n-compose__text', 'Say to ghosts'))),
            row('n-nearby', ic('ghost'), cap('', '3 near')),
            // The ghost's ability bar (in the game, its own card): the jump to a player, where the hands strip would be.
            col('n-abar-dock', ...extra.filter(e => e.picker), abilityBar(extra.find(e => e.picker) ? { on: true } : {})),
            ...extra.filter(e => !e.picker));
        const s = (id, label, content, note) => state(id, label, [1920, 1080], content, { world: 'world', place: 'fill', note });
        return [
            s('free', 'free camera', hud(), 'The whole fixed UI: dead chat, the nearby-ghost count (observer.md §3) and the ability bar with the jump to a player (J), bottom-centre where the living have their hands.'),
            s('jump', 'jumping to a player', hud(with_(picker({ groups: groupsRespawnOn() }), { picker: true })),
                'J or a click on the slot opens the jump picker above the bar; the ghost keeps flying while it is open. Its states are on the ghost jump card.'),
            s('speed', 'speed changed', hud(row('n-speed', ic('wind'), bar(0.7, 'info'), cap('', '×2'))), 'Shows for a moment when the speed changes, then goes.'),
            s('follow', 'follow-lock starts', hud(row('n-follow', ic('target'), col('', cap('n-follow__name', 'Following Ada Price'), txt('n-follow__words', 'Move to let go')))), 'A momentary line when the camera locks on.'),
        ];
    });

    define('clone-prompt', () => {
        const prompt = (icon, title, words, ...actions) => box('n-prompt', ic(icon, 'n-prompt__icon'), col('n-grow', cap('n-prompt__title', title), words && txt('n-prompt__words', words)), row('n-actions', ...actions));
        return [
            state('ready', 'clone ready', [620, 150], prompt('heartSolid', 'Clone ready — enter?', null, btn('Enter', 'arrow', 'blue'), btn('Not now', 'x')), { world: 'world' }),
            state('possess', 'ghost-role body', [620, 150], prompt('ghost', 'Possess this body?', 'A ghost role, not your character', btn('Possess', 'hand', 'blue'), btn('Not now', 'x')), { world: 'world' }),
        ];
    });

    // ══ Maintenance panels ══════════════════════════════════════════════════
    // The wires behind a machine's hatch (owner's sketch, 2026-12-01, after /tg/'s wires). This lays out the panel;
    // wires.js draws the wires into the bay and runs them, so every state can be cut, pulsed and mended.
    define('wire-panel', () => {
        const TOOLS = [['hand', 'Hand', 'hand'], ['cutters', 'Wirecutters', 'cutters'], ['multitool', 'Multitool', 'multitool']];
        // `known`: why you can name the wires (an engineer knows airlock wiring, as in /tg/); the bay labels them.
        const panel = (machine, icon, name, sub, lights, { cut = '', held = 'cutters', known = '' } = {}) => with_(box('n-wires',
            row('n-wires__top', ic(icon, 'n-wires__icon'), col('n-grow n-wires__who', cap('n-wires__name', name), txt('n-wires__sub', sub)),
                known && tag('brain', known, 'ok'), tag('screwdriver', 'Hatch open', 'warn'), row('n-x', ic('x'))),
            row('n-wires__main',
                box('n-wires__bay'),
                col('n-wires__lights', lights.map(([key, label]) => with_(row('n-wires__light', box('n-lamp', box('n-lamp__core')),cap('n-wires__label', label)), { attr: { light: key } })))),
            row('n-wires__foot', cap('n-wires__held', 'In hand'),
                TOOLS.map(([key, label, i]) => with_(row('n-wires__tool' + (key === held ? ' is-on' : ''), ic(i), cap('', label)), { attr: { tool: key } })),
                box('n-grow'),
                with_(row('n-wires__tool n-wires__gloves', ic('gloves'), cap('', 'Insulated')), { attr: { tool: 'gloves' } })),
            txt('n-wires__say', 'Pick a tool, then work the wires.')), { attr: { machine, cut, known } });
        // /tg/'s airlock lights. The bolts are mechanical, not a light: the line under the name says whether they're down.
        const AIRLOCK = [['power', 'Power'], ['ai', 'AI link'], ['safety', 'Check wiring'], ['timer', 'Timer'], ['speed', 'Speed']];
        const VENDING = [['charge', 'Charge'], ['feed', 'Feed'], ['stock', 'Extra stock'], ['id', 'ID check'], ['speaker', 'Speaker']];
        const s = (id, label, content, note) => state(id, label, [700, 480], content, { note });
        const HOW = 'Wirecutters: click a wire to snip it there. Drag a cut wire’s node onto its other node to mend it. Multitool: click a wire to pulse it. Hover a wire for what it does (the bible only).';
        return [
            s('airlock', 'airlock', panel('airlock', 'door', 'Airlock', 'Engineering Bay 3', AIRLOCK), HOW),
            s('airlock-cut', 'airlock, two cut', panel('airlock', 'door', 'Airlock', 'Engineering Bay 3', AIRLOCK, { cut: 'power,bolts', held: 'hand' }),
                'Main power and bolts cut: the door runs on backup (amber) and its bolts are down. Mending the bolt wire won’t lift them; a pulse will, while there’s power.'),
            s('airlock-known', 'airlock, as an engineer', panel('airlock', 'door', 'Airlock', 'Engineering Bay 3', AIRLOCK, { known: 'You know this wiring' }),
                'An engineer knows airlock wiring by sight, so every wire is named under its node. The dud has no name, as in /tg/: a wire you can’t name on a panel you know is the dud. Anyone else sees colours only, unless they hold the station blueprints.'),
            s('vending', 'vending machine', panel('vending', 'cart', 'Vending machine', 'Robust Softdrinks', VENDING, { held: 'multitool' }),
                'The same machine type wires the same way all round, so what you learn on one vendor holds for the next. Pulse the extra-stock wire for the hidden stock.'),
        ];
    });

    // ══ HUD ═════════════════════════════════════════════════════════════════
    // The OOC column (comms.md §7, the ooc-column plan; built in game, this is its look). Everything out of character
    // stacks from one small tab the player can drag anywhere: lines grow from the tab toward the middle of the screen,
    // show for 8 s and fade; hovering the tab or a line opens the panel, joined to the tab (the last 30 lines, faded ones
    // too, the write key and the filters). Channel colours are the lobby Chat tab's, so a channel looks the same in both.
    define('ooc-column', () => {
        // tone, icon. PM is an admin's message to one player; AHELP a player's to the admins (admin-tools.md §3).
        const TAG = { OOC: ['ooc', 'chat'], LOOC: ['looc', 'users'], DEAD: ['dead', 'ghost'], ADMIN: ['admin', 'badge'],
            AHELP: ['help', 'megaphone'], PM: ['help', 'send'], SERVER: ['system', 'info'],
            // Heard in the world (comms.md §9): speech by how it was said, radio by its channel, in that channel's colour.
            LOCAL: ['local', 'bubble'], WHISPER: ['local', 'bubble'], SHOUT: ['local', 'bubble'], Engineering: ['eng', 'tower'] };
        // What people did around you, on one quiet line: only in the open panel, live it's in the feed at the top (owner, 2026-12-27).
        const act = words => row('n-ooc n-ooc--action', ic('hand'), txt('n-ooc__words', words));
        // The channel tag and who said it on one line, the words under them (owner, 2026-12-16).
        const line = (tagName, who, words, { extra = '', reply } = {}) => row(`n-ooc n-ooc--${TAG[tagName][0]} ${extra}`,
            col('n-grow', row('n-ooc__head', row('n-ooc__tag', ic(TAG[tagName][1]), cap('', tagName)), who && cap('n-ooc__who', who)),
                txt('n-ooc__words', words), reply && row('n-ooc__reply', ic('send'), txt('', 'Click to reply'))),
            extra.includes('n-ooc--hold') && row('n-x', ic('x')));
        const chip = (tone, icon, text, off) => row(`n-oocchip n-ooc--${tone}${off ? ' is-off' : ''}`, ic(icon), cap('', text));
        // A key cap, as the armed chip's.
        const key = text => box('n-key', cap('', text));
        // The open panel's top line: one chip per channel to show or hide it (ADMIN for admins only); an admin's seven fit.
        // "Always show" is a setting only (owner, 2026-12-16).
        const options = ({ admin, off = [] } = {}) => row('n-ooccol__top',
            row('n-ooccol__options',
                chip('ooc', 'chat', 'OOC', off.includes('OOC')), chip('looc', 'users', 'LOOC', off.includes('LOOC')),
                chip('dead', 'ghost', 'DEAD', off.includes('DEAD')), admin && chip('admin', 'badge', 'ADMIN', off.includes('ADMIN')),
                chip('local', 'bubble', 'LOCAL', off.includes('LOCAL')), chip('radio', 'tower', 'RADIO', off.includes('RADIO')), chip('action', 'hand', 'ACTION', off.includes('ACTION'))));
        const tab = (open, float) => col('n-ooctab' + (open ? ' n-ooctab--open' : '') + (float ? ' n-ooctab--float' : ''), ic('chat'), cap('', 'CHAT'));
        // The field at the open panel's foot: the channel (a menu of the ones the player can write in), then the text.
        const compose = () => row('n-ooccompose', row('n-oocchip n-ooccompose__channel n-ooc--ooc', ic('chat'), cap('', 'OOC'), ic('chevron')),
            box('n-ooccompose__field', txt('', 'Write in OOC')));
        // The open panel, top to bottom: the top line, the lines, the field; the tab under it, a little apart.
        // Docked on the right edge at half height (the default; double-click the tab to put it back).
        const column = ({ open, lines, opts }) => box('n-hud', col('n-ooccol' + (open ? ' n-ooccol--open' : ''),
            col('n-ooccol__body', open && opts, col('n-ooccol__lines', ...lines), open && compose()), tab(open)));
        // Dragged to the upper left: the column mirrors (edge on the left) and grows downward, newest by the tab.
        const floating = ({ open, lines, opts }) => box('n-hud', col('n-ooccol n-ooccol--float n-ooccol--left n-ooccol--top' + (open ? ' n-ooccol--open' : ''),
            tab(open, true), col('n-ooccol__body', open && opts, col('n-ooccol__lines', ...lines), open && compose())));
        // The compose box opens over your character, where speech does; Tab or a slash word picks the channel.
        const draft = (tagName, label, words, muted) => box('n-hud n-center', col('n-oocwrap',
            row('n-oocdraft n-ooc--' + (muted ? 'system' : TAG[tagName][0]),
                row('n-ooc__tag', ic(muted ? 'ban' : TAG[tagName][1]), cap('', label || tagName)), txt('n-oocdraft__text', words), !muted && box('n-caret')),
            !muted && row('n-oocdraft__hint', key('Enter'), txt('', 'send'), key('Tab'), txt('', 'channel'), key('Esc'), txt('', 'cancel'))));
        // Docked: the tab centred on the right edge at half the screen's height (owner, 2026-12-14: up from 60 %, to clear
        // the vitals under it).
        const s = (id, label, content, note) => state(id, label, [700, 500], content, { world: 'world', at: [1220, 182], place: 'fill', note });
        const history = [
            line('SERVER', null, 'The round ends in 5 minutes.'), line('OOC', 'mira', 'anyone else lagging?'), line('LOCAL', 'Ada Price', 'ha..y..u se.n m. wr.nch? (partially heard)'),
            line('Engineering', 'Marcus Voss', 'plasma leak in the turbine hall'), act('Marcus Voss is pointing at the toolbox.'), line('OOC', 'nova', 'wrench the bolts first'),
        ];
        const dead = line('DEAD', 'pip', 'they’re about to blow the vault');
        const pm = (extra, reply = true) => line('PM', 'henk → marcus', 'Please stop bolting the bridge doors.', { extra, reply });
        return [
            s('new', 'new lines', column({ lines: [line('OOC', 'henk', 'gg that last round', { extra: 'n-ooc--fading' }),
                line('LOOC', 'Marcus Voss (henk)', 'how do I open this?'), line('OOC', 'nova', 'wrench the bolts first')] }),
            'The tab is the only part always on screen. A line shows for 8 s, then fades; lines from before you joined stay in the history.'),
            s('open', 'hovered', column({ open: true, lines: history, opts: options({ off: ['DEAD'] }) }),
                'Hovering the tab or any showing line opens the panel, just off the tab and flush with the screen’s edge: the channel chips on top, the last 30 lines under them, faded ones too, and a field to write in at the foot with its channel (a menu, or Tab). What you heard and saw done is kept here too, and never comes up by itself. Writing keeps the panel open; Enter sends. Its top edge drags to resize it; double-click it for full height. It stays open 0.3 s after the pointer leaves. Hidden here: dead chat. Server lines and an admin’s message to you are never hidden.'),
            s('pm', 'admin message', column({ lines: [pm('n-ooc--hold'), line('OOC', 'nova', 'wrench the bolts first')] }),
                'An admin’s message to you plays the bwoink, sits on top and stays until ×. Clicking it opens compose on AHELP, to the admins.'),
            s('kept', 'dismissed, in history', column({ open: true, lines: [history[0], history[1], pm('n-ooc--kept'), history[3], history[5]], opts: options({ off: ['DEAD'] }) }),
                'Once dismissed, the message stays in the panel’s history with a thin frame, and can still be answered.'),
            s('ahelp', 'admin: help request', column({ lines: [line('ADMIN', 'hal', 'I’ll take this one'),
                line('AHELP', 'mira', 'someone bolted us into the bridge', { reply: true })] }),
                'What admins see: a player’s AHELP bwoinks them too. Click to reply opens compose with /pm mira filled in; other admins see a plain copy of each PM.'),
            state('float', 'tab moved', [700, 500], floating({ open: true, lines: [line('OOC', 'nova', 'wrench the bolts first'), dead, history[3], history[1]],
                opts: options({ admin: true }) }), { world: 'world', at: [260, 150], place: 'fill',
                note: 'Drag the tab anywhere; it’s saved with your settings, and docks to a side edge it comes within 24 px of. Away from an edge it’s framed on every side and the panel lines up with its outer side. On the left half the column mirrors; on the upper half it grows downward.' }),
            s('muted', 'OOC muted', column({ lines: [line('SERVER', null, 'An admin muted OOC.'), line('LOOC', 'Marcus Voss (henk)', 'still here')] }),
                'Mute OOC mutes OOC only: LOOC, dead chat, admin chat and admin help still work. Admins can still post, to say why.'),
            state('compose', 'typing in OOC', [600, 200], draft('OOC', null, 'thanks, that wor'), { world: 'world',
                note: 'F5 opens this from anywhere, already on OOC. The box takes the channel’s colour and tag before anything is sent. Tab steps past the radios to OOC, LOOC, then AHELP (ADMIN for admins); Enter sends and closes, Esc cancels.' }),
            state('compose-pm', 'admin replying', [600, 200], draft('PM', 'PM mira', 'on my way, sit tight'), { world: 'world',
                note: '/pm <ckey> sends an admin’s message; the box shows who it goes to.' }),
            state('compose-muted', 'typing while muted', [600, 200], draft('OOC', null, 'OOC is muted', true), { world: 'world',
                note: 'Not built: the game sends the line and the server answers with a notice. Greying the box first would be kinder.' }),
        ];
    });

    // The zone target reticle as the game draws it (ZoneTargetReticle.cs, MainHud.uss; owner, 2026-12-13: the bible
    // follows the game here, not the other way round). Harm is a small crosshair, a dot and four ticks: red with nothing
    // that aims, light with a gun. Bloom pushes the ticks out, a busy weapon pulls them in, shortens and dims them, and a
    // landed hit punches them out white. Help with a treatment item keeps the corner brackets and the zone's name.
    // The numbers are the C#'s constants, so each state is one moment of the game's own frame.
    define('reticle', () => {
        const AT = [940, 440, 260, 180], CX = 120, CY = 80; // the cursor, in the crop
        const lerp = (a, b, t) => a + (b - a) * t;
        const ticks = ({ bloom = 0, ready = 1, punch = 0 }) => {
            const gap = (5 + bloom * 8) * lerp(0.25, 1, ready) + punch * 6;
            const len = 6 * lerp(0.5, 1, ready) * (1 + punch * 0.6);
            const op = Math.max(lerp(0.4, 1, ready), punch);
            // up, down, left, right: the near edge `gap` from the centre, the far edge a length further.
            return [[0, -1], [0, 1], [-1, 0], [1, 0]].map(([dx, dy]) => {
                const vertical = dx === 0, off = dx + dy > 0 ? gap : -(gap + len);
                return vars({ '--w': (vertical ? 4 : len) + 'px', '--h': (vertical ? len : 4) + 'px',
                    '--ml': (vertical ? -2 : off) + 'px', '--mt': (vertical ? off : -2) + 'px', '--op': op }, box('zone-target-reticle__tick'));
            }).concat(vars({ '--op': op, '--dot': lerp(1, 1.8, punch) }, box('zone-target-reticle__dot')));
        };
        const corners = ready => ['tl', 'tr', 'bl', 'br'].map(c => vars({ '--corner': lerp(3, 8, ready) + 'px' },
            box('zone-target-reticle__corner zone-target-reticle__corner--' + c, box('zone-target-reticle__arm zone-target-reticle__arm--h'), box('zone-target-reticle__arm zone-target-reticle__arm--v'))));
        const crosshair = (tone, f = {}) => vars({ '--size': '64px', '--cx': CX + 'px', '--cy': CY + 'px' },
            box(`zone-target-reticle zone-target-reticle--dot zone-target-reticle--${tone}${f.punch ? ' zone-target-reticle--hit' : ''}`, box('zone-target-reticle__shake', ...ticks(f))));
        const brackets = (tone, ready, zone) => [
            vars({ '--size': '24px', '--cx': CX + 'px', '--cy': CY + 'px' },
                box('zone-target-reticle' + (tone ? ' zone-target-reticle--' + tone : ''), box('zone-target-reticle__shake', ...corners(ready), box('zone-target-reticle__dot')))),
            vars({ '--cx': CX + 'px', '--cy': (CY - 12 - 10) + 'px' }, txt('zone-target-label' + (tone ? ' zone-target-label--' + tone : ''), zone, { font: 'terminal' })),
        ];
        const s = (id, label, kids, note) => state(id, label, [AT[2], AT[3]], box('n-hud', ...[].concat(kids)), { world: 'world', at: [AT[0], AT[1]], place: 'fill', note });
        return [
            s('hostile', 'harm, empty hand', crosshair('hostile'), 'Harm with nothing in hand that aims: the red crosshair. No zone name in Harm.'),
            s('aim', 'harm, gun', crosshair('aiming'), 'Harm with a gun in the selected hand: the same crosshair, light.'),
            s('bloom', 'firing (bloom)', crosshair('aiming', { bloom: 0.7 }), 'Each shot blooms the spread: the ticks move out up to 8 px and settle back.'),
            s('busy', 'cooling down, reloading', crosshair('aiming', { ready: 0.3 }), 'A weapon that is busy (a melee swing, a gun’s cooldown or reload) pulls the ticks in, shortens and dims them; they open back out as it gets ready.'),
            s('hit', 'hit', crosshair('hostile', { punch: 1 }), 'A landed hit, at its peak: the ticks punch out and lengthen, the dot swells and everything flashes white, then eases back with a short shake.'),
            s('idle', 'treating, out of range', brackets('', 1, 'Chest'), 'Help with a treatment item in hand (a brute pack here): the corner brackets and the zone under the cursor, grey while it’s out of reach.'),
            s('valid', 'treating, in range', brackets('valid', 1, 'Chest'), 'In reach: blue.'),
            s('recharge', 'treating, recharging', brackets('recharging', 0.4, 'Left arm'), 'Between treatments: red, the corners shrinking to 3 px and growing back as it recovers.'),
        ];
    });

    define('new-alerts', () => {
        const alert = (icon, name, tone) => col('n-alert n-alert--' + tone, box('n-alert__box', ic(icon)), cap('n-alert__label', name));
        const stack = (...a) => box('n-hud', row('n-alerts', ...a));
        const s = (id, label, content, note) => state(id, label, [720, 170], content, { world: 'world', at: [1200, 0], place: 'fill', note });
        return [
            s('gear', 'suit and tank', stack(alert('gauge', 'Tank low', 'warn'), alert('vest', 'Seal breach', 'crit')), 'From armor.md §6.'),
            s('medical', 'drugs and disease', stack(alert('vial', 'Overdose', 'crit'), alert('brain', 'Sedated', 'warn'), alert('biohazard', 'Infected', 'warn'), alert('biohazard', 'Space flu', 'warn')),
                '“Infected” until you have been scanned, then the disease’s name (virology.md §8).'),
            s('shuttle', 'flight and blasts', stack(alert('target', 'Collision', 'crit'), alert('wind', 'Hull breach', 'crit'), alert('bomb', 'Blast radius', 'crit')),
                'From shuttles.md §8 and explosives-destruction.md §7.'),
        ];
    });

    define('surgery-chip', () => {
        const chipEl = (valid, step, tool, words) => box('n-hud', col('n-surgery',
            box('n-reticle n-reticle--' + (valid ? 'ok' : 'bad')),
            row('n-armed', cap('n-armed__step', step), ic('arrow'), cap('n-armed__tool', tool)),
            row('n-armed__hint', box('n-key', cap('', 'Esc')), ic('mouse'), txt('', words || 'cancel'))));
        const ring = () => box('n-hud', col('n-surgery', box('n-timer', cap('', '62 %')), row('n-armed', cap('n-armed__step', 'Incising'))));
        const s = (id, label, content) => state(id, label, [300, 190], content, { world: 'world', at: [810, 450], place: 'fill' });
        return [s('valid', 'on a patient', chipEl(true, 'Incise', 'Scalpel')), s('wrong', 'wrong target', chipEl(false, 'Incise', 'Scalpel', 'not a patient')), s('timing', 'step running', ring())];
    });

    // ══ Abilities: the bar and the ghost's jump ═════════════════════════════
    // main-hud.md §8a and observer.md §3 (owner, 2026-12-07: "any kind of ability requires some kind of re-usable
    // ability bar"). One row of key-bound slots in the top-left corner, for the living and a ghost alike, where /tg/
    // keeps its action buttons (owner, 2026-12-16: "yes lets move them there"; it was bottom-centre). Hidden when empty.
    // A slot is a 64 px well with no line (owner, 2026-12-16: "remove the border around the button"), the ability's
    // icon and its key in the corner. A switch, an item you turn on (internals, magboots, a suit's helmet), is green
    // while on (owner, 2026-12-16); a panel ability open is a light fill. What an ability opens sits under the bar.
    // Every state's crop starts at the frame's top-left corner, so the dock's offsets are the frame's.
    const abilityCrop = (w, h) => [0, 0, w, h];
    // The shipped strip and respawn prompt, as their own cards draw them (copied, so nothing here changes theirs).
    const shippedRoot = (surface, stateId) => JSON.parse(JSON.stringify(window.GP_TREES[surface].find(s => s.id === stateId).roots[0]));
    const abilityState = (id, label, [x, y, w, h], content, { strip, respawn, note } = {}) => {
        const root = nd('TemplateContainer', 'n-stage n-stage--fill', [content], { r: [x, y, w, h], sh: null });
        root.sh = SHEETS();
        const roots = [strip && shippedRoot('hands-strip', 'items'), respawn && shippedRoot('respawn', 'countdown'), root].filter(Boolean);
        return { id, label, crop: [x, y, w, h], world: 'world', img: null, note, roots };
    };
    // One slot: the icon, its key, and the ability's name under it while pointed at with Shift held (the dock's
    // is-examine; the strip's hover name, which shows only with Shift too: owner, 2026-12-16). `sw` makes it a
    // switch, green while `on`; `locked` dims it while the body can't work it (its arms are out).
    const abilitySlot = (icon, key, name, { on, hover, sw, locked } = {}) => col('n-ability' + (sw ? ' n-ability--switch' : '')
        + (on ? ' is-on' : '') + (locked ? ' is-locked' : '') + (hover ? ' is-hover' : ''),
        box('n-ability__well', ic(icon, 'n-ability__icon')),
        box('n-ability__key', cap('', key)),
        row('n-ability__tip', box('n-ability__tipchip', cap('', name))));
    const JUMP = 'Jump to a player';
    const abilityBar = opts => row('n-abar', abilitySlot('teleport', 'J', JUMP, opts));
    // The living's EVA switches, in the order their gear went on (the bar's grant order): the tank, the magboots, the
    // suit's helmet. Internals and magboots print their own keys, N and G (the game's AbilitySubSystem.KeyLabel); the
    // helmet has none and its slot, the third, has no key either (3 is a camera snap).
    const evaSwitch = (icon, key, name, on, opts) => abilitySlot(icon, key, name + (on ? ' On' : ' Off'), { sw: true, on, ...opts });
    const evaBar = ({ internals = true, magboots = false, helmet = false, hover, locked } = {}) => row('n-abar',
        evaSwitch('evaInternals', 'N', 'Internals', internals, { hover, locked }),
        evaSwitch('evaMagboots', 'G', 'Magboots', magboots, { locked }),
        evaSwitch('evaHelmet', '', 'Helmet', helmet, { locked }));
    // The dock: the bar, then whatever its active ability opens, under it. shiftDock is the same with Shift held.
    const dock = (...kids) => box('n-hud', col('n-abar-dock', ...kids));
    const shiftDock = (...kids) => box('n-hud', col('n-abar-dock is-examine', ...kids));

    // The picker's rows: the admin list's player row (department edge, name, job, status glyph).
    const STATUS = {
        alive: ['heartSolid', 'Alive', 'ok'], crit: ['heartSolid', 'Critical', 'warn'], dead: ['skull', 'Dead', 'danger'],
        ghost: ['ghost', 'Ghost', ''], op: ['bomb', 'Operative', 'danger'],
    };
    const who = (name, job, d, st, { on, account } = {}) => {
        const el = row('n-player n-jumprow' + (on ? ' is-hover' : '') + (account ? ' n-jumprow--account' : ''), box('n-crew__edge'),
            col('n-grow', cap('n-player__name', name), txt('n-player__job', job)), tag(...STATUS[st]));
        return d ? dept(d, el) : el;
    };
    const group = (title, icon, rows, tone = '') => rows.length && col('n-jump__group' + (tone ? ' n-jump__group--' + tone : ''),
        row('n-jump__grouphead', ic(icon), cap('n-jump__grouptitle', title), box('n-grow'), cap('n-jump__count', String(rows.length))), ...rows);
    const keycap = text => box('n-key', cap('', text));
    // The picker: title, the search field (never focused on open, so typing still flies the ghost until you click it),
    // the groups, and how to close it.
    const picker = ({ groups = [], search, empty } = {}) => col('n-jump',
        row('n-jump__head', ic('teleport', 'n-jump__icon'), col('n-grow', cap('n-jump__title', JUMP), txt('n-jump__sub', 'You keep flying while this is open')), row('n-x', ic('x'))),
        row('n-search n-jump__search' + (search ? ' is-focus' : ''), ic('search'), txt(search ? 'n-jump__typed' : '', search || 'Name or job'), search && box('n-caret')),
        empty ? col('n-empty n-jump__empty', ic('ghost'), txt('', 'Nobody to jump to yet')) : col('n-jump__list', ...groups.filter(Boolean)),
        row('n-jump__hint', keycap('J'), txt('', 'or'), keycap('Esc'), txt('', 'close'), box('n-grow'), txt('', 'Click a name to go there')));
    // The line after a pick, where the picker was; it shows for a moment.
    const jumpLine = (ok, words) => row('n-jumpline' + (ok ? '' : ' n-jumpline--warn'), ic(ok ? 'teleport' : 'warn'), cap('n-jumpline__text', words));

    // A sample round. Groups are alphabetical; the Downed and critical stay with the living. A ghost shows by its
    // character; someone who only observed has none, so shows by account. A dead player is one row, their body: Kofi's
    // ghost shows only once the body is gone (owner, 2026-12-07).
    // Built fresh for each state, so no two trees share a node.
    const roster = () => ({
        alive: [
            who('Ada Price', 'Medical Doctor', 'medical', 'alive', { on: true }), who('Dana Reyes', 'Head of Personnel', 'command', 'alive'),
            who('Ivan Petrov', 'Security Officer', 'security', 'crit'), who('Maria Santos', 'Station Engineer', 'engineering', 'alive'),
        ],
        // With respawn on, an operative is an ordinary entry: no group, no tag, and a cover job, Assistant, since a blank
        // one would single them out (observer.md §3; review of PR #1670).
        opAsCrew: who('Kilo', 'Assistant', 'civilian', 'alive'),
        antag: [who('Kilo', 'Nuclear Operative', null, 'op'), who('Tango', 'Nuclear Operative', null, 'op')],
        dead: [who('Kofi Mensah', 'Cargo Technician', 'cargo', 'dead')],
        ghosts: [who('pip', 'Observer', null, 'ghost', { account: true })],
    });
    const byName = rows => rows.slice().sort((a, b) => a.k[1].k[0].x.localeCompare(b.k[1].k[0].x));
    const groupsRespawnOn = (r = roster()) => [
        group('Alive', 'heartSolid', byName([...r.alive, r.opAsCrew])),
        group('Dead', 'skull', r.dead),
        group('Ghosts', 'ghost', r.ghosts),
    ];
    const groupsRespawnOff = (r = roster()) => [
        group('Antagonists', 'bomb', r.antag, 'danger'),
        group('Alive', 'heartSolid', r.alive),
        group('Dead', 'skull', r.dead),
        group('Ghosts', 'ghost', r.ghosts),
    ];

    define('ability-bar', () => [
        abilityState('living', 'living: EVA switches', abilityCrop(420, 140), dock(evaBar()),
            { note: 'The EVA gear’s switches, each on the bar while its gear is worn, as /tg/ gives the tank, the magboots and the suit their action buttons: internals on (green), magboots and the helmet off. A click or its key flips it: internals and magboots print their own keys (N, G), which the slot’s key backs up.' }),
        abilityState('living-hover', 'living: hover', abilityCrop(420, 140), dock(evaBar({ hover: true })),
            { note: 'Pointed at, the slot lights; no name, so the bar stays quiet in the corner.' }),
        abilityState('living-shift', 'living: hover, Shift held', abilityCrop(420, 140), shiftDock(evaBar({ hover: true })),
            { note: 'With Shift (examine) held, the slot pointed at names its switch and its state, under it: the same rule as the slots’ and the toggle’s names (owner, 2026-12-16).' }),
        abilityState('living-locked', 'living: arms out', abilityCrop(420, 140), dock(evaBar({ locked: true })),
            { note: 'While the body can’t work a switch (its arms are out) the switches dim and a click does nothing, as the old chips did.' }),
        abilityState('ghost', 'ghost: one slot', abilityCrop(420, 140), dock(abilityBar()),
            { note: 'A ghost’s bar sits in the same corner. Key J or a click uses the slot (J, not 1: 1 and 3 snap the camera). With no ability the bar is not drawn at all.' }),
        abilityState('ghost-active', 'ghost: active (picker open)', abilityCrop(420, 640), dock(abilityBar({ on: true }), picker({ groups: groupsRespawnOn() })),
            { note: 'A panel ability open is a light fill, with no line now. What it opens sits under the bar; here, the ghost-jump picker (its own card has its states).' }),
        abilityState('empty', 'no abilities (hidden)', abilityCrop(420, 140), box('n-hud'),
            { note: 'Hidden when empty (main-hud.md §1 rule 3): no frame, no placeholder slots.' }),
    ]);

    define('ghost-jump', () => {
        const crop = abilityCrop(420, 700);
        const lineCrop = abilityCrop(420, 160);
        return [
            abilityState('list', 'list', crop, dock(abilityBar({ on: true }), picker({ groups: groupsRespawnOn() })),
                { note: 'Respawn on (the default): Alive, Dead and Ghosts. An operative is listed like anyone else, with no tag, so a ghost who respawns carries nothing back. Rows are a snapshot from the server when the picker opens; reopening refreshes it.' }),
            abilityState('respawn-off', 'respawn off: antagonists', crop, dock(abilityBar({ on: true }), picker({ groups: groupsRespawnOff() })),
                { note: 'Only while the server has respawn off: the Antagonists group comes first and its rows carry the role (observer.md §3, after /tg/’s orbit menu).' }),
            abilityState('search', 'searching', crop, dock(abilityBar({ on: true }), picker({ search: 'pe', groups: [
                group('Alive', 'heartSolid', roster().alive.slice(1, 3))] })),
                { note: 'Name or job, any group; empty groups hide. The field takes keys only once clicked (no autofocus), and Escape first leaves the field, then closes.' }),
            abilityState('empty', 'nobody yet', abilityCrop(420, 360), dock(abilityBar({ on: true }), picker({ empty: true })),
                { note: 'In warmup, or a round with nobody else in it.' }),
            abilityState('jumped', 'jumped', lineCrop, dock(abilityBar(), jumpLine(true, 'Jumped to Ada Price')),
                { note: 'A pick moves the ghost onto them at once and closes the picker; this line shows for about 2 s. The camera is not locked afterwards (that is follow-lock, a later pass).' }),
            abilityState('gone', 'no longer there', lineCrop, dock(abilityBar(), jumpLine(false, 'Ada Price is no longer there')),
                { note: 'The server checks the pick again: a body that despawned since the list was sent is refused, and the ghost stays put. Someone who died since is still jumped to.' }),
        ];
    });

    // ══ New states of shipped surfaces ══════════════════════════════════════
    // Someone else typing (the speech card; 2026-12-10, owner: "prototype a typing state for the chat bubbles"). It is
    // the speech chip with three dots in it, over the head the line will come from. The line beside it is the captured
    // one, copied, so it stays whatever the card draws.
    const typingStates = () => {
        const HEAD = { left: '965px', bottom: '625px' }; // just over the engineer in the world frame
        const SLOT = 48; // LocalSpeechConfig.StackSpacingPixels: how far a line lifts for the one under it
        const typing = (cls = '', ...kids) => dept('engineering', nd('VisualElement', 'comms-subtitle comms-subtitle--typing ' + cls,
            [...kids, box('comms-subtitle__dot'), box('comms-subtitle__dot'), box('comms-subtitle__dot')], { i: HEAD }));
        const said = (lift = 0, cls = '') => {
            const line = shippedRoot('speech', 'chips').k.find(k => (k.k || []).some(l => l.x === 'MARIA SANTOS'));
            Object.assign(line.i, HEAD, { bottom: 625 + lift + 'px' });
            line.c = line.c.concat(cls || []);
            return line;
        };
        const s = (id, label, kids, note) => ({ id, label, crop: [745, 340, 440, 220], world: 'world', img: null, note,
            roots: [{ ...shippedRoot('speech', 'chips'), k: kids }] });
        return [
            s('typing', 'typing', [typing()],
                'What everyone else sees while a player writes: the speech chip with three dots, where the line will appear. The edge is the speaker’s department, as on a line. No name: it comes with the words. Over your own head you see the compose box instead, as now.'),
            s('typing-paused', 'typing: paused', [typing('comms-subtitle--paused')],
                'The box is open but no key has been pressed for 5 s (/tg/’s time): the dots go small, dim and still. A key starts them again; sending or Esc takes the chip away.'),
            s('typing-again', 'typing: next line', [said(SLOT), typing()],
                'Their last line lifts one slot to make room, as yours does over the compose box. It keeps its name and strength until the new line lands.'),
            s('typing-lands', 'typing: line lands', [typing('comms-subtitle--swapped'), said(0, 'comms-subtitle--landing')],
                'The line pops out of the dots, in the same place. Replay shows it again.'),
            s('typing-radio', 'typing: radio', [with_(typing('', ic('antenna')), { attr: { dept: 'engineering', speech: 'radio' } })],
                'Writing to a radio channel: the line goes to the feed, not over the head, so the antenna says why no bubble follows. Writing in OOC, LOOC, dead chat or to the admins shows nothing.'),
        ];
    };

    // Storage panels over the slot they came from (the #storage specimen; 2026-12-11, owner). The panels are the captured
    // one, copied and refilled, over the captured strip; the caret is new. Places are the frame's: the hands
    // are centred, their top 100 px from the bottom; the gear hangs off their left; a panel ends 12 px above the hands.
    const copyOf = node => JSON.parse(JSON.stringify(node));
    const within = (node, cls) => (node.c || []).includes(cls) ? node : (node.k || []).reduce((hit, k) => hit || within(k, cls), null);
    const ITEM = name => 'renders/gameplay/' + name + '.png';
    const CABLE = ITEM('electricalcable-clone--be749ab5');
    const TORCH = ITEM('flashlightblue-clone--fe5df120');
    const CROWBAR = ITEM('crowbar-clone--66b23b2e');
    const STEEL = ITEM('steelsheet-clone--0f2a4c3b');
    const WELDER = ITEM('welder-clone--5a00b724');
    const WRENCH = ITEM('wrench-clone--ba09e6ff');
    const CUTTERS = ITEM('wirecutters-clone--475db9f1');
    const MULTITOOL = ITEM('multitool-clone--c3fb8e47');
    const SCREWDRIVER = ITEM('screwdriverblue-clone--42ee6931');
    const GOGGLES = ITEM('gogglesmeson-clone--cceb3fb7');
    const GLOVES = ITEM('gloveinsulated-clone--f206b52d');
    const TOOLBOX = 'Assets/Art/Icons/Rendered/ToolboxNote.png';
    const TOOLS = [SCREWDRIVER, WRENCH, CUTTERS, MULTITOOL, WELDER];
    // The tether from a slot to its storage panel (owner, 2026-12-14, after the original demo): its point stays on the slot
    // and its 22 px base rides the panel's edge facing it, 2 px off and clear of the corners, so dragging the panel stretches
    // it; in place it is the old 22 × 12 caret. w, h: the panel's box; (ax, ay): the point, in that box's px. Returns the
    // triangle's box in the same px and the triangle in that box (a clip-path polygon), or null while the point is under the
    // panel. The #storage specimen (bible.js) draws it too; C# would do the same sums and draw it with Painter2D.
    window.GpTether = (w, h, ax, ay) => {
        const BASE = 22, GAP = 2, INSET = 12;
        const out = (v, len) => (v < 0 ? -v : v > len ? v - len : 0);
        const dx = out(ax, w), dy = out(ay, h);
        if (!dx && !dy) return null;
        const along = (v, len) => Math.max(INSET + BASE / 2, Math.min(len - INSET - BASE / 2, v));
        let pts;
        if (dy >= dx) {
            const y = ay > h ? h + GAP : -GAP, x = along(ax, w);
            pts = [[x - BASE / 2, y], [x + BASE / 2, y]];
        } else {
            const x = ax > w ? w + GAP : -GAP, y = along(ay, h);
            pts = [[x, y - BASE / 2], [x, y + BASE / 2]];
        }
        pts.push([ax, ay]);
        const xs = pts.map(p => p[0]), ys = pts.map(p => p[1]);
        const left = Math.min(...xs), top = Math.min(...ys);
        const px = v => +v.toFixed(2) + 'px';
        return {
            left, top, width: Math.max(...xs) - left, height: Math.max(...ys) - top,
            poly: 'polygon(' + pts.map(([x, y]) => px(x - left) + ' ' + px(y - top)).join(', ') + ')',
        };
    };
    const storageStates = () => {
        const CROP = [400, 620, 800, 460];
        const dumped = () => copyOf(window.GP_TREES.storage.find(s => s.id === 'two').roots[0]);
        const openMark = on => {
            const b = copyOf(within(shippedRoot('hands-strip', 'items'), 'inventory-slot__open-button'));
            if (on) b.c.push('inventory-slot__open-button--active');
            return b;
        };
        // items: a sprite, [sprite, 'holds' or 'open'] for one that holds things, or null. at: the panel's left and
        // bottom, and the slot's centre and top (2 px into its line), all px in the frame, up from its bottom. compact: no
        // header (the setting, on by default); hover: the cell pointed at.
        const panel = (title, cols, items, weight, fill, [left, bottom, slotX, slotTop = 98], { compact = true, hover } = {}) => {
            const p = dumped().k.find(k => within(k, 'storage-panel__title').x === 'Backpack');
            const cell = within(dumped().k[1], 'storage-slot'); // a filled one: the belt's first
            within(p, 'storage-panel__title').x = title;
            within(p, 'storage-panel__weight-value').x = weight;
            within(p, 'storage-panel__weight-fill').i.width = fill + '%';
            const rows = [];
            for (let r = 0; r < items.length; r += cols) {
                const line = copyOf(within(p, 'storage-panel__grid-row'));
                line.k = items.slice(r, r + cols).map((it, j) => {
                    const [src, holds] = [].concat(it);
                    const c = copyOf(cell);
                    if (hover === r + j) c.c.push('is-hover');
                    const well = within(c, 'inventory-slot__well');
                    if (src) within(c, 'inventory-slot__icon').pic.src = src;
                    else { well.k = []; c.c.push('storage-slot--empty'); }
                    if (holds) well.k.push(openMark(holds === 'open'));
                    return c;
                });
                rows.push(line);
            }
            within(p, 'storage-panel__grid').k = rows;
            p.i = { left: left + 'px', bottom: bottom + 'px' };
            if (compact) p.c.push('storage-panel--compact');
            // The panel's box from its grid: 50 px a cell, 6 of border and pad, 22 of header. The tether is its child,
            // placed from inside the 2 px border.
            const w = cols * 50 + 6, h = (compact ? 6 : 28) + Math.ceil(items.length / cols) * 50;
            const g = window.GpTether(w, h, slotX - left, bottom + h - slotTop);
            if (g) {
                p.k.push(vars({ '--tether': g.poly }, nd('VisualElement', 'storage-panel__tether', [],
                    { i: { left: g.left - 2 + 'px', top: g.top - 2 + 'px', width: g.width + 'px', height: g.height + 'px' } })));
            }
            return p;
        };
        const s = (id, label, open, panels, note) => {
            const strip = shippedRoot('hands-strip', 'items');
            within(strip, 'hands-gear-strip__gear').k.forEach((slot, i) => {
                if (open.includes(i)) within(slot, 'inventory-slot__open-button').c.push('inventory-slot__open-button--active');
            });
            return { id, label, crop: CROP, world: 'world', img: null, note, roots: [strip, { ...dumped(), k: panels }] };
        };
        const [BELT, BACK] = [0, 3]; // the strip's slots, and their centres in the frame
        const X = { belt: 599, back: 809 };
        const none = n => Array(n).fill(null);
        const pack = (first, at, o) => panel('Backpack', 4, [first, CABLE, null, TORCH, ...none(8)], '0.7 / 25 KG', 2.8, at, o);
        const OVER = 112;
        return [
            s('from-slots', 'from their slots', [BELT, BACK],
                [panel('Belt', 5, TOOLS, '1.8 / 6 KG', 30, [444, OVER, X.belt], { hover: 1 }), pack(null, [706, OVER, X.back])],
                'Compact mode, the default: each panel is its grid alone. Each opens above the slot it came from, its tether on that slot’s centre, and two panels move apart so neither covers the other. A cell with an item turns its fill on, the panel’s edge colour, and half of it under the pointer (the wrench); an empty cell is its outline alone, as an empty slot on the strip is. A locker or a crate has no slot on screen, so its panel has no tether.'),
            s('moved', 'dragged away', [BACK], [pack(null, [520, 230, X.back])],
                'Dragged by its header, a panel stays where it is put. The tether’s point stays on the slot and its base rides the panel’s edge, so it stretches (as in the original demo). Closing the panel and opening it again puts it back above the slot.'),
            s('nested', 'a box in the backpack', [BACK],
                [pack([TOOLBOX, 'open'], [706, OVER, X.back]), panel('Toolbox', 4, [CROWBAR, STEEL, ...none(6)], '3.2 / 10 KG', 32, [706, 286, 734, 262])],
                'A box opened from inside a panel stacks above that whole panel, its tether reaching down to the box’s cell. The corner mark of an item that holds things is the same bare icon as on the strip, lit while its panel is open.'),
            s('weight', 'weight', [BACK], [pack(null, [706, OVER, X.back], { compact: false })],
                'With compact mode off: the weight in numbers, the carried part in colour.'),
            s('full', 'compact mode off', [BELT, BACK],
                [panel('Belt', 5, TOOLS, '1.8 / 6 KG', 30, [444, OVER, X.belt], { compact: false }), pack(null, [706, OVER, X.back], { compact: false })],
                'Compact storage panels is on by default (Settings › Display › Interface): every other state is the grid alone, the slot’s open button, lit while its panel is open, closing it, and the panel dragging by its rim or an empty cell. Turned off, the line with the icon, name, weight in numbers and × comes back, and the panel drags by it.'),
        ];
    };

    // The captured states keep their captures' places. Two fixes: the backpack's was taken with a belt and a dragged
    // cable lying over it, and the names say these are not where the redraw puts a panel.
    const tidyStorage = () => window.GP_TREES.storage.forEach(s => {
        if (s.id === 'backpack') s.roots[0].k = s.roots[0].k.slice(0, 1);
        s.label = 'captured: ' + s.label;
    });

    // ══ Pile picker ═════════════════════════════════════════════════════════
    // Many items on one floor spot (the #pile specimen, from the old build; 2026-12-11, owner: "the pile picker is no
    // where to be seen"). The storage cell's size without its outline, so an item is as big as in a panel.
    define('pile-picker', () => {
        const CROP = [1000, 520, 400, 300];
        const pic = src => ({ pic: { src, fit: 'contain', tint: 'rgba(255,255,255,1)' } });
        // The name sits over the plate, not over the cell, where it would cover the items above.
        const cell = ([src, name, count], i, on) => nd('VisualElement', 'pile-picker__cell', src ? [
            nd('VisualElement', 'pile-picker__shadow', [], pic(src)),
            nd('VisualElement', 'pile-picker__icon', [], pic(src)),
            count && txt('pile-picker__count', '×' + count),
            vars({ '--x': (1 - i % 3) * 50 + 'px', '--y': Math.floor(i / 3) * 50 + 'px' }, row('pile-picker__tip', box('pile-picker__tipchip', txt('', name)))),
        ] : [], on ? { pseudo: 'Hover' } : {});
        const PILE = [
            [CROWBAR, 'Crowbar'], [CABLE, 'Cable coil'], [TORCH, 'Flashlight'],
            [STEEL, 'Steel sheet', 10], [GLOVES, 'Insulated gloves'], [WRENCH, 'Wrench'],
            [WELDER, 'Welder'], [MULTITOOL, 'Multitool'], [GOGGLES, 'Meson goggles'],
        ];
        const HEAP = [...PILE, [SCREWDRIVER, 'Screwdriver'], [CUTTERS, 'Wirecutters'], [TOOLBOX, 'Toolbox']];
        // Past nine, pages (2026-12-11, owner: "pages instead of scroll").
        const paged = (items, page) => {
            const last = Math.ceil(items.length / 9);
            const p = pile(items.slice(page * 9 - 9, page * 9));
            p.c.push('pile-picker--pages');
            p.k.push(row('pile-picker__pager',
                box('pile-picker__turn pile-picker__turn--prev' + (page === 1 ? ' is-off' : ''), ic('chevron')),
                txt('pile-picker__page', page + ' / ' + last),
                box('pile-picker__turn pile-picker__turn--next' + (page === last ? ' is-off' : ''), ic('chevron'))));
            return p;
        };
        const pile = (items, on) => {
            const rows = [];
            for (let i = 0; i < items.length; i += 3) {
                rows.push(row('pile-picker__row', [0, 1, 2].map(c => cell(items[i + c] || [], i + c, i + c === on))));
            }
            return box('pile-picker', ...rows);
        };
        const s = (id, label, content, note) => state(id, label, [CROP[2], CROP[3]], content, { world: 'world', at: [CROP[0], CROP[1]], note });
        return [
            s('pile', 'nine items', pile(PILE), 'Opens over the spot when several things lie on it: a dark plate and the items, no cell outlines. A click takes one into the active hand. A stack is one cell with its count.'),
            s('hover', 'hovering one', pile(PILE, 4), 'The cell lights and the item’s name shows over the plate, clear of the other items.'),
            s('few', 'five items', pile(PILE.slice(0, 5)), 'Three across always, and only as many rows as it needs.'),
            s('page-1', 'twelve items, page 1', paged(HEAP, 1), 'Past nine items the plate turns pages.'),
            s('page-2', 'twelve items, page 2', paged(HEAP, 2), 'The plate keeps its size on a short last page, so the arrows don’t move under the pointer.'),
        ];
    });

    // ══ Held item menu ══════════════════════════════════════════════════════
    // What the item in the active hand can do, in a row over that hand (2026-12-14, owner: "a horizontal menu that opens
    // above the inventory panel, with the same visual style as the radial menu"). The #held specimen's parts, which
    // components.css styles; new.css only fits them to the gameplay tree. Places are the frame's: the hands' wells are
    // 110 px, 6 px apart, centred on 960 with their top at 980 (layout.css), and the band ends 12 px over them, as a
    // storage panel does.
    // ══ Vitals ══════════════════════════════════════════════════════════════
    // Health, body and internals down the right edge, over the help/harm toggle (owner, 2026-12-14, after /tg/'s
    // screen_gen.dmi health, health doll and internals icons; their mood face is left out). The #vitals specimen
    // (bible.js) and the HUD card both draw from these sums. C#: one view over the health and internals state.
    window.GpVitals = (() => {
        // /tg/'s carbon.dm bands: full; above 80, 60, 40, 20 and 0 % of max health; crit at 0 or under; dead. tone: the
        // trace's colour; beat: its shape (TRACE); period: one run of the pulse along it, s; mark: the word under it, as
        // /tg/ writes 100 % only when full and nothing in between; tag: crit's and death's word, on a plate over a flat bar.
        const BANDS = [
            { id: 'full', tone: 'var(--ui-ok)', beat: 'sinus', period: 1.4, mark: '100%' },
            { id: 'fine', tone: 'var(--ui-ok)', beat: 'sinus', period: 1.4 },
            { id: 'sore', tone: 'var(--ui-vitals-lime)', beat: 'sinus', period: 1.25 },
            { id: 'hurt', tone: 'var(--ui-warn)', beat: 'sinus', period: 1.1 },
            { id: 'bad', tone: 'var(--ui-vitals-orange)', beat: 'racing', period: 0.9 },
            { id: 'worst', tone: 'var(--ui-danger)', beat: 'racing', period: 0.8 },
            { id: 'crit', tone: 'var(--ui-danger)', period: 1.2, tag: 'CRIT.' },
            { id: 'dead', tone: 'var(--ui-text-faint)', period: 4, tag: 'DEAD' },
        ];
        const band = (pct, dead) => BANDS[dead ? 7 : pct <= 0 ? 6 : pct >= 100 ? 0 : 6 - Math.ceil(pct / 20)];
        // The traces in a 56 × 24 box, the baseline at 14 and the spike on the centre: a heartbeat, and a racing, ragged
        // one (/tg/'s two worst bands). Drawn 4 px wide, as thick as crit's and death's bar.
        const TRACE = {
            sinus: 'M0 14H15.5L18 11L20.5 14H24L25.5 16.5L28 4L30.5 22L32 14H35.5L38 10H41.5L44 14H56',
            racing: 'M0 14H16.5L18.5 7L20.5 19L23 4L25 21L27 6L29 20L31.5 4L34 21L36 8L38 18L39.5 14H56',
        };
        const trace = beat => 'url("data:image/svg+xml,' + encodeURIComponent('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 56 24">'
            + `<path d="${TRACE[beat]}" fill="none" stroke="#fff" stroke-width="4" stroke-linejoin="round"/></svg>`) + '")';
        // The health scanner's part layers in /tg/'s doll colours (owner, 2026-12-14; screen_objects.dm healthdoll/human,
        // the fills of screen_gen.dmi's limb states). A part's level is its brute and burn over its max (here 100) in
        // fifths, rounded up: 0 unhurt blue, lime, yellow, amber, orange, and 5 red blinking to bright red. A lost part
        // blinks grey to dark, a disabled one is a red and grey checker, and dead the whole doll is grey.
        const ZONES = { head: ['Head'], chest: ['Chest'], groin: ['Pelvis'], 'arm-l': ['ArmL1', 'ArmL2'], 'arm-r': ['ArmR1', 'ArmR2'],
            'leg-l': ['LegL1', 'LegL2'], 'leg-r': ['LegR1', 'LegR2'] };
        const LEVEL = ['#2a72aa', '#a6bd00', '#bda600', '#bd7e00', '#bd4200', '#bd0600'];
        const GREY = '#5e5e5e';
        const level = (brute = 0, burn = 0) => Math.max(0, Math.min(5, Math.ceil((brute + burn) / 20)));
        // parts: { zone: { brute, burn, wound, severed, disabled } }. A layer per image: its source, colour, the colour it
        // blinks to, a disabled checker, and whether its outline pulses /tg/'s wound red (WOUND) over 3 s.
        const doll = (parts = {}, dead = false) => Object.entries(ZONES).flatMap(([zone, names]) => {
            const p = parts[zone] || {};
            const lv = level(p.brute, p.burn);
            let color = LEVEL[lv], blink = lv === 5 ? '#ff0000' : null, disabled = false, rim = !!p.wound;
            if (p.severed) { color = GREY; blink = '#343434'; rim = false; }
            else if (p.disabled) { color = GREY; blink = null; disabled = true; }
            if (dead) { color = GREY; blink = null; disabled = false; rim = false; }
            return names.map(n => ({ src: 'Assets/Art/Graphics/UI/Harm/HarmBase' + n + '.png', zone, color, blink, disabled, rim }));
        });
        const WOUND = '#ff0033';
        // The rim: four copies of a part's mask, 1 px off each way, under it (the scanner's rim, as USS has no blur).
        const RIM = [[-1, 0], [1, 0], [0, -1], [0, 1]];
        // The owner's renders (2026-12-14), /tg/'s internal0–2: off, on, and on with nothing to breathe, with /tg/'s word in
        // the corner. /tg/ draws the third but never shows it; here it is an empty tank.
        const R = 'Assets/Art/Icons/Rendered/';
        const INTERNALS = {
            off: { src: R + 'InternalsOff.png', name: 'Internals off', word: 'OFF' },
            on: { src: R + 'InternalsOn.png', name: 'Internals on', word: 'ON' },
            empty: { src: R + 'InternalsAlert.png', name: 'Tank empty', word: 'ON' },
        };
        return { BANDS, band, trace, doll, WOUND, RIM, INTERNALS };
    })();

    // The vitals column as a tree, for its own card and the main HUD frame: 96 px icons 12 px apart, its right edge on
    // the help/harm toggle's, its top 25 px under the OOC column's docked tab (at half the screen's height), its foot
    // 126 px over the toggle (owner, 2026-12-14: vitals down, chat up).
    const VitalsTree = (() => {
        const V = window.GpVitals;
        const chip = (kind, cls, name, hover, ...kids) => box(`vitals__chip vitals__chip--${kind} ${cls}${hover ? ' is-hover' : ''}`,
            box('vitals__face', ...kids), row('vitals__name', cap('', name)));
        const health = (pct, dead, hover) => {
            const b = V.band(pct, dead);
            const kids = b.tag
                ? [cap('vitals-health__tag', b.tag), box('vitals-health__bar', box('vitals-health__pulse', box('vitals-health__tip')))]
                : [box('vitals-health__trace'), b.mark && cap('vitals-health__mark', b.mark)];
            return vars({ '--tone': b.tone, '--period': b.period + 's', ...(b.beat ? { '--trace': V.trace(b.beat) } : {}) },
                chip('health', 'vitals-health--' + b.id, 'Health', hover, ...kids));
        };
        const layer = (cls, src, tint, at) => with_(nd('VisualElement', cls, [], { pic: { src, fit: 'fill', tint } }),
            at ? { i: { translate: `${at[0]}px ${at[1]}px` } } : {});
        const body = (parts, dead, hover) => chip('body', '', 'Check yourself', hover,
            box('vitals-doll', V.doll(parts, dead).flatMap(l => [
                l.rim && box('vitals-doll__rims vitals-doll__rims--pulse', V.RIM.map(at => layer('vitals-doll__rim', l.src, V.WOUND, at))),
                vars(l.blink ? { '--blink': l.blink } : {}, layer('vitals-doll__part' + (l.blink ? ' vitals-doll__part--blink' : '')
                    + (l.disabled ? ' vitals-doll__part--disabled' : ''), l.src, l.color)),
            ])));
        const internals = (state, hover) => {
            const it = V.INTERNALS[state];
            return chip('internals', 'vitals-internals--' + state, it.name, hover,
                nd('VisualElement', 'vitals-internals__art', [], { pic: { src: it.src, fit: 'contain' } }), cap('vitals-internals__word', it.word));
        };
        // A root holding the column in a frame crop.
        const host = (crop, chips) => {
            const column = with_(box('vitals', ...chips), { i: { left: 1804 - crop[0] + 'px', top: 588 - crop[1] + 'px' } });
            const root = nd('TemplateContainer', 'n-stage n-stage--fill', [column], { r: crop, sh: null });
            root.sh = SHEETS();
            return root;
        };
        const HURT = { 'arm-r': { brute: 45, wound: true }, chest: { burn: 30 } };
        const WRECKED = { head: { brute: 30 }, chest: { brute: 85, wound: true }, 'arm-l': { severed: true }, 'leg-l': { brute: 70, disabled: true }, 'leg-r': { burn: 60 } };
        return { health, body, internals, host, HURT, WRECKED };
    })();

    define('vitals', () => {
        const CROP = [1480, 520, 440, 560];
        const { health, body, internals, HURT, WRECKED } = VitalsTree;
        const s = (id, label, chips, note) => ({ id, label, crop: CROP, world: 'world', img: null, note,
            roots: [shippedRoot('intent', 'help'), VitalsTree.host(CROP, chips)] });
        return [
            s('healthy', 'healthy', [health(100), body({}), internals('off')],
                'No panels: the icons sit on the world, each under a faint black glow. The line is the health icon’s middle in every state, so it never jumps. Full health writes 100 % under it in SquareDeal, as /tg/ does; below it the trace’s colour and beat tell the band, with no number. The body is the health scanner’s doll in /tg/’s colours, blue when unhurt. Internals: the mask and tank, OFF in black. Each icon is half again a gear slot, and the column stands on the right edge, well clear of the help/harm toggle.'),
            s('hurt', 'hurt, on internals', [health(55), body(HURT, false, true), internals('on')],
                'Between 40 and 60 % the trace goes amber. Each part takes /tg/’s colour for its damage: the burnt chest yellow, the beaten arm amber, its wound’s outline pulsing red. Pointed at, the doll names its click: Check yourself, which examines you. Internals ON: the hose joins the mask and the tank goes green.'),
            s('critical', 'critical, tank empty', [health(-10), body(WRECKED), internals('empty', true)],
                '/tg/’s CRIT.: the word on a plate flashing blue then yellow over the line, here a flat black bar edged orange, as thick inside as the trace and just as high, with a red pulse running along it and a white dot at its tip. The doll as /tg/ draws it: the chest at its worst blinking red, the lost arm blinking grey, the disabled leg a red and grey checker. Internals on with nothing in the tank: the render’s red outline, ON on a plate in the same red.'),
            s('dead', 'dead', [health(0, true), body(WRECKED, true), internals('off')],
                'DEAD on a red plate edged grey, over a black bar in the same grey with a slow grey pulse along it; the doll greys.'),
        ];
    });

    define('held-menu', () => {
        const CROP = [551, 860, 818, 220];
        const HAND_X = [902, 1018];
        // A verb's container is 72 × 60 with a 1 px margin, in a band padded 3 px (tokens.css --ui-held-*).
        const PITCH = 74, BAND = 68;
        const width = n => n * PITCH + 6;
        const BAND_TOP = 980 - 12 - BAND;
        const VERB = name => 'Assets/Art/Graphics/UI/Interactions/InteractionIcons/' + name + '.png';
        // verbs: [icon, label]; at: the verb under the pointer, if any.
        const menu = (hand, verbs, at) => {
            const band = box('held-item-menu__band' + (at != null ? ' is-on' : ''),
                box('held-item-menu__slice'),
                verbs.map(([icon, label]) => box('held-item-menu__verb',
                    nd('VisualElement', 'held-item-menu__icon', [], { pic: { src: VERB(icon), fit: 'contain' } }),
                    txt('held-item-menu__label', label))));
            if (at != null) vars({ '--at': String(at) }, band);
            return with_(box('held-item-menu', band, box('held-item-menu__caret')),
                { i: { left: HAND_X[hand] - width(verbs.length) / 2 - CROP[0] + 'px', top: BAND_TOP - CROP[1] + 'px' } });
        };
        // The captured strip (crowbar left, steel ×10 right), the active hand and its item swapped in.
        const strip = (hand, left) => {
            const root = shippedRoot('hands-strip', 'items');
            within(root, 'hands-gear-strip__hands').k.forEach((slot, i) => {
                slot.c = slot.c.filter(c => c !== 'inventory-slot--active-hand').concat(i === hand ? ['inventory-slot--active-hand'] : []);
                if (i === 0 && left) {
                    within(slot, 'inventory-slot__icon').pic.src = left;
                    within(slot, 'inventory-slot__label').x = 'Welder';
                }
            });
            return root;
        };
        const s = (id, label, hand, verbs, at, note) => {
            const host = nd('TemplateContainer', 'n-stage n-stage--fill', [menu(hand, verbs, at)], { r: CROP, sh: null });
            host.sh = SHEETS();
            return { id, label, crop: CROP, world: 'world', img: null, note, roots: [strip(hand, WELDER), host] };
        };
        // The game's in-hand list: the item's own verbs, then Drop (DropInteraction, the Discard icon).
        // Build takes Crafting's parts-into-one, not Construct's trowel, which reads as a mouse pointer at 28 px.
        const STEEL_VERBS = [['Crafting', 'Build'], ['Cut', 'Split'], ['Discard', 'Drop']];
        const WELDER_VERBS = [['Ignite', 'Light'], ['Discard', 'Drop']];
        return [
            s('stack', 'steel ×10, right hand', 1, STEEL_VERBS, null,
                'A right click on the active hand opens it, where today it opens the radial wheel: the wheel’s band, wedge and labels in a row over that hand, its caret on the hand. The item’s own verbs come first, then Drop. A click picks one and closes it; Esc or a click anywhere else closes it. E still runs the first verb without opening anything.'),
            s('stack-point', 'pointing at Split', 1, STEEL_VERBS, 1,
                'The white slice is the radial’s wedge: it slides to the verb under the pointer and goes when the pointer leaves the band. Move the pointer along it.'),
            s('welder', 'welder, left hand', 0, WELDER_VERBS, null,
                'It opens over whichever hand is active, a cell per verb either side of that hand’s centre, so a short list stays over its own hand.'),
        ];
    });

    // ══ Admin inspector ═════════════════════════════════════════════════════
    // admin-tools.md §4–§5 (owner, 2026-12-11: "you hover the mouse on an entity, object, tile, etc. you press a hotkey
    // and it opens a menu similar to our machine menus to edit and view every state of that thing"). Ctrl+Shift+click
    // (agreed 2026-12-11; F8 is the bug report) on anything opens one panel beside the cursor on the topmost thing there; the "here" row in its header steps down to the
    // rest (the item, what it sits on, the tile). Overview is the hand-made controls for that kind of thing, in the
    // machines' sections; All fields is every field of every component, edited by its type; Log is what admins did to
    // it, each line undoable. Out of fiction, as the admin panel is: the same red top edge.
    define('inspect', () => {
        const W = 460, H = 660;
        // Where things are in gameplay-world.jpg (frame px): the doorway, the engineer, the white crate, a floor tile.
        const SPOT = { door: [1078, 28, 236, 482], person: [866, 452, 204, 258], crate: [596, 802, 176, 180], tile: [1262, 842, 118, 92] };
        const placed = (cls, [x, y, w, h]) => with_(box(cls), { i: { left: x + 'px', top: y + 'px', width: w + 'px', height: h + 'px' } });
        // A state: the outline on what is inspected, the mouse where it was clicked, and the panel beside it.
        const scene = (id, label, crop, spot, mouse, panelAt, panel, note) => {
            const [cx, cy] = crop;
            const rel = ([x, y, w, h]) => [x - cx, y - cy, w, h];
            const pin = with_(box('n-insp-at', panel), { i: { left: (panelAt[0] - cx) + 'px', top: (panelAt[1] - cy) + 'px', width: W + 'px', height: H + 'px' } });
            const content = box('n-insp-scene',
                placed('n-insp-ring' + (spot === SPOT.tile ? ' n-insp-ring--tile' : ''), rel(spot)),
                with_(box('n-insp-mouse', ic('cursor')), { i: { left: (mouse[0] - cx) + 'px', top: (mouse[1] - cy) + 'px' } }),
                pin);
            const root = nd('TemplateContainer', 'n-stage n-stage--fill', [content], { r: crop, sh: null });
            root.sh = SHEETS();
            return { id, label, crop, world: 'world', img: null, note, roots: [root] };
        };

        // ── Parts ──
        // A compact switch: the machines' toggle is too wide for a row of fields.
        const sw = on => row('n-sw' + (on ? ' is-on' : ''), box('n-sw__thumb'));
        const num = (v, unit, { focus, cls = '' } = {}) => row('n-val ' + cls + (focus ? ' is-focus' : ''), txt('n-val__v', v), focus && box('n-caret'), unit && cap('n-val__unit', unit));
        const pick = v => row('n-val n-val--pick', txt('n-val__v', v), ic('chevron'));
        const words = v => row('n-val n-val--text', txt('n-val__v', v));
        // Another thing in the world: a click inspects it in this panel (the header's back arrow returns).
        const ref = (icon, name) => row('n-ref', ic(icon), cap('n-ref__name', name), ic('arrow'));
        const meter = (fraction, tone, words_) => row('n-insp__meter', bar(fraction, tone), cap('n-val__unit', words_));
        // One editable value. `edited`: changed by an admin this round (the dot, and undo); `ro`: shown, not editable.
        const prop = (name, control, { edited, ro } = {}) => row('n-prop' + (edited ? ' is-edited' : '') + (ro ? ' is-ro' : ''),
            box('n-prop__dot'), cap('n-prop__name', name), box('n-grow'), control, edited && row('n-prop__undo', ic('undo')), ro && ic('lock', 'n-prop__lock'));
        const dangerBtn = (text, icon) => btn(text, icon, 'danger');
        const acts = (...kids) => row('n-wrap n-insp__acts', ...kids);

        // ── The panel ──
        const head = ({ icon, cat: c, name, sub, status, back }) => row('n-insp__head',
            back && row('n-x n-insp__back', ic('back')),
            cat(c, box('n-insp__badge', ic(icon))),
            col('n-grow', row('n-insp__namerow', cap('n-insp__name', name), ic('pencil', 'n-insp__rename')), txt('n-insp__sub', sub)),
            status,
            row('n-x', ic('x')));
        // What else is under the mouse, topmost first. A chip inspects it here.
        const here = (items, on) => row('n-insp__here', cap('n-insp__herelabel', 'Here'),
            items.map(([text, icon], i) => row('n-insp__chip' + (i === on ? ' is-on' : ''), ic(icon), cap('n-insp__chiptext', text))));
        const TABS = ['Overview', 'All fields', 'Log'];
        const panel = ({ tabs = TABS, tab = 0, under, onUnder = 0, foot, ...who }, ...body) => col('n-insp',
            head(who),
            under && here(under, onUnder),
            seg(tabs, tab, 'n-seg--wide n-insp__tabs'),
            col('n-insp__body', ...body),
            row('n-insp__foot', ...(foot || [btn('Jump to', 'teleport'), btn('Follow', 'eye'), btn('Duplicate', 'duplicate')]), box('n-grow'),
                ...(foot ? [] : [dangerBtn('Delete', 'trash')])));

        // ── An airlock ──
        const DOOR = { icon: 'door', cat: 'access', name: 'Airlock', sub: 'AirlockEngineering · Engineering Bay 3 · #4821', status: tag('lock', 'Bolted', 'warn'),
            under: [['Airlock', 'door'], ['Tile', 'hatch']] };
        const doorOverview = () => [
            section('Door', 'door', 'access',
                prop('Position', seg(['Closed', 'Open'], 0)),
                prop('Bolted', sw(true), { edited: true }),
                prop('Welded', sw(false)),
                prop('Emergency access', sw(false)),
                prop('Closes after', num('5', 's')),
                prop('Integrity', meter(0.82, 'ok', '82 %'))),
            section('Power and lights', 'bolt', 'power',
                prop('Powered', sw(true)),
                prop('Fed by', ref('bolt', 'APC-ENG-03')),
                prop('Status lights', sw(true)),
                prop('Draw', num('120', 'W'), { ro: true })),
            section('Access', 'card', 'access',
                row('n-wrap n-insp__tags', tag('wrench', 'Engineering', 'info'), tag('gears', 'Maintenance', 'info'), row('n-insp__add', ic('plus'))),
                prop('Needs', seg(['Any one', 'All'], 0))),
        ];
        // Every field, grouped by component, in code order. Synced fields first; server-only ones carry the server mark.
        const field = (name, type, control, { edited, ro, server, editing } = {}) => row('n-fv' + (edited ? ' is-edited' : '') + (ro ? ' is-ro' : '') + (editing ? ' is-editing' : ''),
            box('n-prop__dot'), txt('n-fv__name', name), cap('n-fv__type', type), box('n-grow'), control, ro && ic('lock', 'n-prop__lock'),
            server ? ic('chip', 'n-fv__where') : ic('refresh', 'n-fv__where n-fv__where--sync'));
        const comp = (name, n, ...rows) => col('n-comp', row('n-comp__head', ic('chevron'), cap('n-comp__name', name), box('n-grow'), cap('n-comp__n', n + ' fields')), ...rows);
        const shut = name => row('n-comp n-comp--shut', row('n-comp__head', ic('chevron'), cap('n-comp__name', name)));
        const doorFields = ({ editing } = {}) => [
            row('n-search n-insp__filter', ic('search'), txt('', 'Filter fields'), box('n-grow'), row('n-insp__legend', ic('refresh', 'n-fv__where--sync'), txt('', 'synced'), ic('chip'), txt('', 'server'))),
            comp('AirLockOpener', 9,
                field('isOpen', 'bool', sw(false), { ro: true }),
                field('welded', 'bool', sw(false)),
                field('bolted', 'bool', sw(true), { edited: true }),
                field('autoCloseDelay', 'float', num(editing ? '0.5' : '5', 's', { focus: editing, cls: 'n-val--sm' }), { server: true, editing }),
                field('openSoundId', 'string', words('—'), { server: true, ro: true }),
                field('closeSoundId', 'string', words('—'), { server: true, ro: true }),
                field('forcedMotion', 'bool', sw(false), { server: true, ro: true })),
            comp('BasicPowerConsumer', 4,
                field('powerNeeded', 'float', num('120', 'W', { cls: 'n-val--sm' })),
                field('powerStatus', 'enum', pick('Powered'), { ro: true }),
                field('apc', 'ref', ref('bolt', 'APC-ENG-03'), { ro: true })),
            shut('AirLockAccessGate'), shut('AirlockDoorLight'), shut('Transform'), shut('NetworkObject'),
        ];
        // `undo`: 'can' (a button), 'done' (undone since), or nothing (an undo itself, a spawn, a delete).
        const line = (time, who, what, { undo, you } = {}) => row('n-audit n-insp__log', txt('n-audit__time', time),
            col('n-grow', txt('n-audit__what', what), cap('n-audit__who', you ? who + ' · you' : who)),
            undo === 'can' ? btn('Undo', 'undo') : undo === 'done' && tag('check', 'Undone', ''));
        const doorLog = () => [
            line('14:32', 'henk', 'Bolted: off → on', { undo: 'can', you: true }),
            line('14:31', 'henk', 'Undid autoCloseDelay: 0.5 → 5 s', { you: true }),
            line('14:30', 'henk', 'autoCloseDelay: 5 → 0.5 s', { undo: 'done', you: true }),
            line('13:58', 'nova', 'Access: added Maintenance', { undo: 'can' }),
            line('13:02', 'nova', 'Spawned it (AirlockEngineering)'),
            txt('n-note n-insp__lognote', 'Every change made in this panel is logged here and in the admin log. What players did to it is in the round log.'),
        ];

        // ── A character ──
        const PERSON = { icon: 'user', cat: 'medical', name: 'Marcus Voss', sub: 'Human · Station Engineer · henk · #3107', status: tag('heartSolid', 'Alive', 'ok'),
            under: [['Marcus Voss', 'user'], ['Wrench', 'wrench'], ['Tile', 'hatch']] };
        const PERSON_TABS = ['Overview', 'Outfit', 'All fields', 'Log'];
        const PERSON_FOOT = [btn('Jump to', 'teleport'), btn('Follow', 'eye'), btn('Bring here', 'hand')];
        const dmg = (name, icon, v, tone) => row('n-dmg', ic(icon), cap('n-dmg__name', name), bar(v / 200, tone), num(String(v), '', { cls: 'n-val--sm' }));
        const personOverview = ({ armed } = {}) => [
            section('Identity', 'card', 'access',
                prop('Name', words('Marcus Voss')),
                prop('Job', pick('Station Engineer')),
                prop('Player', ref('user', 'henk'))),
            section('Health', 'heartOrgan', 'medical',
                prop('State', seg(['Alive', 'Critical', 'Dead'], 0)),
                dmg('Brute', 'brute', 24, 'warn'), dmg('Burn', 'burn', 0, 'ok'), dmg('Toxin', 'biohazard', 0, 'ok'), dmg('Oxygen', 'lungs', 6, 'ok'),
                prop('Blood', meter(0.92, 'ok', '92 %')),
                acts(btn('Heal all', 'medkit', 'blue'),
                    armed ? btn('Gib? Click again', 'gib', 'danger', { cls: 'is-armed' }) : dangerBtn('Gib', 'gib'), dangerBtn('Explode', 'explode'))),
            section('Control', 'sliders', 'access',
                prop('Frozen', sw(false)),
                prop('Godmode', sw(false)),
                acts(btn('Take control', 'hand'), btn('Make antagonist', 'skull'), btn('Send to lobby', 'arrow'))),
        ];
        // The outfit: the strip's slots and the equipment grid as one list, with the game's own item renders.
        const ITEM = n => 'renders/gameplay/' + n + '.png';
        const slot = (name, item, label, { on } = {}) => col('n-oslot' + (on ? ' is-on' : '') + (item ? '' : ' is-empty'),
            box('n-oslot__well', item && nd('VisualElement', 'n-oslot__pic', [], { pic: { src: ITEM(item), fit: 'contain' } })),
            cap('n-oslot__name', name), txt('n-oslot__item', label || 'empty'));
        const outfit = ({ search } = {}) => [
            row('n-insp__preset', cap('n-prop__name', 'Outfit'), pick('Station Engineer'), btn('Equip', 'check', 'blue'), dangerBtn('', 'trash')),
            row('n-wrap n-outfit',
                slot('Head', 'hardhatyellow-clone--f02e359e', 'Hard hat'), slot('Eyes', 'gogglesmeson-clone--cceb3fb7', 'Mesons', { on: search }),
                slot('Ears', 'headset-clone--20708339', 'Headset'), slot('Body', 'jumpsuitengineer-clone--689bd81a', 'Jumpsuit'),
                slot('Hands', 'gloveinsulated-clone--f206b52d', 'Insulated'), slot('Feet', 'shoeworkboots-clone--0b07eb37', 'Work boots'),
                slot('Back', 'backpack-clone--95670079', 'Backpack'), slot('Belt', 'toolbelt-clone--85497792', 'Tool belt'),
                slot('ID', 'pda-clone--b4a47ac8', 'PDA'), slot('Left hand', 'wrench-clone--ba09e6ff', 'Wrench'),
                slot('Right hand', null), slot('Pocket', 'flashlightblue-clone--fe5df120', 'Flashlight')),
            search
                ? col('n-insp__find', row('n-search n-insp__findfield is-focus', ic('search'), txt('n-insp__typed', search), box('n-caret'), box('n-grow'), cap('n-insp__findfor', 'Eyes')),
                    row('n-hit is-hover', ic('eye'), cap('n-hit__name', 'Medical HUD'), txt('n-hit__path', 'clothing/eyes'), box('n-grow'), btn('Put on', 'arrow', 'blue')),
                    row('n-hit', ic('eye'), cap('n-hit__name', 'Meson goggles'), txt('n-hit__path', 'worn now'), box('n-grow')),
                    row('n-hit', ic('eye'), cap('n-hit__name', 'Medical scanner'), txt('n-hit__path', 'items/medical'), box('n-grow')))
                : txt('n-note', 'Click a slot to replace what is in it; its item inspects from its own panel.'),
        ];

        // ── A container ──
        const CRATE = { icon: 'crate', cat: 'cargo', name: 'Engineering crate', sub: 'CrateEngineering · Engineering Bay 3 · #5530', status: tag('lock', 'Locked', 'warn'),
            under: [['Crate', 'crate'], ['Tile', 'hatch']] };
        const cell = (item, name, n, { hover } = {}) => col('n-icell' + (hover ? ' is-hover' : ''),
            box('n-icell__well', nd('VisualElement', 'n-oslot__pic', [], { pic: { src: ITEM(item), fit: 'contain' } }), n > 1 && cap('n-icell__n', '×' + n), row('n-icell__x', ic('x'))),
            txt('n-icell__name', name));
        const contents = ({ hover } = {}) => [
            cell('steelsheet-clone--0f2a4c3b', 'Steel', 20), cell('electricalcable-clone--be749ab5', 'Cable', 3, { hover }),
            cell('welder-clone--5a00b724', 'Welder', 1), cell('multitool-clone--c3fb8e47', 'Multitool', 1),
            cell('crowbar-clone--66b23b2e', 'Crowbar', 1), cell('emergencyoxygentank-clone--5d225d98', 'O₂ tank', 2),
            col('n-icell n-icell--add', box('n-icell__well', ic('plus')), txt('n-icell__name', 'Add')),
        ];
        const crateOverview = ({ adding } = {}) => [
            with_(section('Crate', 'crate', 'trade',
                prop('Lid', seg(['Closed', 'Open'], 0)),
                prop('Locked', sw(true)),
                prop('Welded', sw(false)),
                prop('Access', row('n-wrap n-insp__tags', tag('wrench', 'Engineering', 'info'), row('n-insp__add', ic('plus'))))),
                adding ? { c: ['panel-section', 'n-insp__scrolled'] } : {}),
            section('Contents', 'box', 'trade',
                prop('Space', meter(0.4, 'info', '8 of 20')),
                row('n-wrap n-insp__cells', ...contents({ hover: !adding })),
                adding
                    ? col('n-insp__find', row('n-search n-insp__findfield is-focus', ic('search'), txt('n-insp__typed', 'wel'), box('n-caret'), box('n-grow'), num('1', '×', { cls: 'n-val--sm' })),
                        row('n-hit is-hover', ic('wrench'), cap('n-hit__name', 'Welder'), txt('n-hit__path', 'tools'), box('n-grow'), btn('Add', 'plus', 'blue')),
                        row('n-hit', ic('vest'), cap('n-hit__name', 'Welding helmet'), txt('n-hit__path', 'clothing/head'), box('n-grow')),
                        row('n-hit', ic('gas'), cap('n-hit__name', 'Welding fuel tank'), txt('n-hit__path', 'structures'), box('n-grow')))
                    : acts(btn('Add item', 'plus'), btn('Tip out', 'box'), dangerBtn('Delete all', 'trash'))),
        ];

        // ── A tile ──
        const TILE = { icon: 'hatch', cat: 'atmos', name: 'Tile 42, 17', sub: 'Engineering Bay 3 · station grid', status: null };
        // The tile's layers, top to bottom, as the map editor stacks them.
        const layer = (slotName, icon, what, { empty } = {}) => row('n-layer' + (empty ? ' is-empty' : ''), ic(icon), cap('n-layer__slot', slotName),
            txt('n-layer__what', what), box('n-grow'), empty ? row('n-insp__add', ic('plus')) : row('n-layer__acts', ic('swap'), ic('x')));
        const tileOverview = () => [
            section('Layers', 'grid4', 'access',
                layer('Furniture', 'cube', 'nothing', { empty: true }),
                layer('Floor', 'hatch', 'Wood floor'),
                layer('Wire', 'plug', 'Cable, red, 4-way'),
                layer('Pipe', 'pipe', 'Air supply pipe'),
                layer('Plating', 'grid4', 'Steel plating'),
                acts(btn('Clear tile', 'trash', 'danger'), btn('Spawn here', 'plus'))),
            section('Atmosphere', 'gas', 'atmos',
                prop('Pressure', num('101.3', 'kPa')),
                prop('Temperature', num('20', '°C')),
                prop('Mix', row('n-mix', vars({ '--o2': '21%' }, box('n-mix__o2')), box('n-mix__n2'), cap('n-val__unit', 'O₂ 21 · N₂ 79'))),
                acts(btn('Normal air', 'wind'), btn('Ignite', 'burn'), dangerBtn('Vacuum', 'xCircle'))),
            section('Area', 'door', 'access',
                prop('Area', pick('Engineering Bay 3')),
                prop('Lights', sw(true))),
        ];

        // ── States ──
        const DOOR_CROP = [1050, 10, 820, 720], DOOR_MOUSE = [1190, 250], DOOR_AT = [1340, 40];
        const PERSON_CROP = [840, 210, 750, 700], PERSON_MOUSE = [985, 560], PERSON_AT = [1100, 230];
        const CRATE_CROP = [570, 340, 720, 700], CRATE_MOUSE = [700, 870], CRATE_AT = [800, 360];
        const TILE_CROP = [730, 280, 680, 700], TILE_MOUSE = [1320, 885], TILE_AT = [760, 300];
        return [
            scene('door', 'airlock', DOOR_CROP, SPOT.door, DOOR_MOUSE, DOOR_AT, panel(DOOR, ...doorOverview()),
                'Ctrl+Shift+click on the door. The panel opens beside the mouse on the side with room, and stays put (drag its header to move it); the door keeps its outline while the panel is open. Bolted was set by you this round: the dot marks it, the arrow undoes it. Fed by inspects the APC in this panel, with a back arrow.'),
            scene('door-fields', 'airlock: all fields', DOOR_CROP, SPOT.door, DOOR_MOUSE, DOOR_AT, panel({ ...DOOR, tab: 1, tabs: ['Overview', 'All fields 31', 'Log 5'] }, ...doorFields({ editing: true })),
                'Every field of every component on it, by its type: a switch for a bool, a list for an enum, a number field, and a link for another thing. Only fields a system marks editable take input (here welded, bolted, autoCloseDelay and powerNeeded); the rest show a lock. A link stays clickable: it inspects the other thing. Synced fields change for everyone at once; server fields only matter on the server. Enter sets a number, Escape cancels.'),
            scene('door-log', 'airlock: log', DOOR_CROP, SPOT.door, DOOR_MOUSE, DOOR_AT, panel({ ...DOOR, tab: 2, tabs: ['Overview', 'All fields 31', 'Log 5'] }, ...doorLog()),
                'What admins did to this thing, newest first. Undo sets the old value back (and logs that too); a spawn or a delete can’t be undone from here.'),
            scene('person', 'character', PERSON_CROP, SPOT.person, PERSON_MOUSE, PERSON_AT, panel({ ...PERSON, foot: PERSON_FOOT, tabs: PERSON_TABS }, ...personOverview()),
                'A character: who they are, their health and what an admin can do to them. State kills (Dead) or revives (Alive, healing what killed them). Player opens the admin panel on that account: mute, kick, ban and notes stay there. Here lists what they hold, then the tile.'),
            scene('person-gib', 'character: gib armed', PERSON_CROP, SPOT.person, PERSON_MOUSE, PERSON_AT, panel({ ...PERSON, foot: PERSON_FOOT, tabs: PERSON_TABS }, ...personOverview({ armed: true })),
                'Gib, Explode and Delete ask twice: the first click arms the button for 3 s, the second does it. Nothing else asks.'),
            scene('person-outfit', 'character: outfit', PERSON_CROP, SPOT.person, PERSON_MOUSE, PERSON_AT, panel({ ...PERSON, foot: PERSON_FOOT, tabs: PERSON_TABS, tab: 1 }, ...outfit({ search: 'med' })),
                'Every slot with what is in it. A slot opens a search of everything spawnable that fits it; a pick replaces the item (the old one is deleted, not dropped). Outfit puts on a whole job’s set.'),
            scene('crate', 'container', CRATE_CROP, SPOT.crate, CRATE_MOUSE, CRATE_AT, panel(CRATE, ...crateOverview()),
                'A container shows its contents as cells. Hovering one shows ×, which deletes it; clicking it inspects that item here.'),
            scene('crate-add', 'container: adding', CRATE_CROP, SPOT.crate, CRATE_MOUSE, CRATE_AT, panel(CRATE, ...crateOverview({ adding: true })),
                'Add item searches everything spawnable; the number sets how many. A pick that doesn’t fit the space left is refused with a line saying so.'),
            scene('tile', 'tile', TILE_CROP, SPOT.tile, TILE_MOUSE, TILE_AT, panel({ ...TILE, foot: [btn('Jump to', 'teleport'), btn('Copy tile', 'copy')] }, ...tileOverview()),
                'Ctrl+Shift+click on bare floor opens the tile: its layers as the map editor stacks them (swap or remove each), its air and its area. Over anything else, Here lists the tile last.'),
        ];
    });

    // ══ Into the trees ══════════════════════════════════════════════════════
    Object.entries(SCREENS).forEach(([id, build]) => { window.GP_TREES[id] = build(); });
    window.GP_TREES.speech.push(...typingStates());
    // The ID console's locked state: the redraw replaces the capture (which keeps its old picture), and the second wait joins it.
    {
        const states = window.GP_TREES['id-console'];
        const [locked, noCard] = idConsoleStates();
        locked.img = states.find(s => s.id === 'locked').img;
        states.splice(states.findIndex(s => s.id === 'locked'), 1, locked, noCard);
    }
    // Dual wield (in the game since 2026-12-08, HandsGearStrip.SetDualWield): a gun in each hand, aimed together. The
    // captured strip with a pistol in both hands, the hands group marked dual and the clip across the gap between the
    // wells, as the game adds them; skin.css draws them in the redraw's lines.
    {
        const states = window.GP_TREES['hands-strip'];
        const dual = JSON.parse(JSON.stringify(states.find(s => s.id === 'items')));
        const walk = (n, fn) => { fn(n); (n.k || []).forEach(k => walk(k, fn)); };
        let hands = null;
        walk(dual.roots[0], n => { if ((n.c || []).includes('hands-gear-strip__hands')) hands = n; });
        walk(hands, n => {
            if ((n.c || []).includes('inventory-slot__icon')) n.pic = { ...n.pic, src: 'renders/gameplay/stechkin-8ecd87ed.png' };
            if ((n.c || []).includes('inventory-slot__label')) n.x = 'Stechkin';
            n.k = (n.k || []).filter(k => !(k.c || []).includes('inventory-slot__stack-count'));
        });
        hands.c.push('hands-gear-strip__hands--dual-wield');
        hands.k.push({ t: 'VisualElement', c: ['hands-gear-strip__dual-link'], s: { abs: true }, k: [] });
        Object.assign(dual, { id: 'dual', label: 'dual wield', img: null,
            note: 'A gun in each hand, aimed together (X twice, as gripping a gun with both hands). The other gun’s well is outlined too, dimmer than the selected one, and a clip joins the two wells, so the dual wield shows even with the guns lowered. It goes the moment either hand lets go of its gun.' });
        states.push(dual);
    }
    // The gear now reaches further left than the captures were cropped: those cards widen, the old image keeping its place.
    ['hands-strip', 'eva-switches'].forEach(id => window.GP_TREES[id].forEach(s => {
        const [x, y, , h] = s.crop;
        s.at = [551 - x, 0];
        s.crop = [551, y, 818, h];
    }));
    const anchored = storageStates();
    tidyStorage();
    window.GP_TREES.storage.unshift(...anchored);
    // The vitals column (new, 2026-12-14) in the main HUD frame: healthy with empty hands; critical with an empty tank in
    // the busy frame, as its alerts are (fire, low oxygen, critical, bleeding, shock).
    {
        const { health, body, internals, host, WRECKED } = VitalsTree;
        const frame = window.GP_TREES['main-hud'];
        const add = (id, chips) => { const st = frame.find(s => s.id === id); st.roots.push(host(st.crop, chips)); };
        add('default', [health(100), body({}), internals('off')]);
        add('busy', [health(-10), body(WRECKED), internals('empty')]);
        // The full UI (owner, 2026-12-14: "so we can see where things fit on screen"): the busy frame with everything else
        // that is up in a busy moment, each part from its own card at its own place: speech chips (the speech card's,
        // placed over the same room), the comms feed's radio cards and an announcement, the OOC column's new lines, the
        // living's ability bar and a notice. Popups (a storage panel, the held item menu, the compose box) and the reticle
        // stay out.
        const copy = o => JSON.parse(JSON.stringify(o));
        const root = (surface, id, i = 0) => copy(window.GP_TREES[surface].find(s => s.id === id).roots[i]);
        const busy = frame.find(s => s.id === 'busy');
        frame.unshift({ id: 'full', label: 'full UI', crop: [0, 0, 1920, 1080], world: busy.world, img: null,
            note: 'Everything a busy moment puts up at once, each from its own card at its own place: speech chips over the room, radio cards up the left and an announcement at the top, the OOC column’s new lines on the right edge, the ability bar with the EVA switches in the top-left corner, a notice under the announcement, and the vitals. The OOC column’s tab is docked at half the screen’s height, its lines growing up from it, and the vitals start 25 px under it. Popups (a storage panel, the held item menu, the compose box) and the reticle are left out.',
            roots: [root('speech', 'chips'), copy(busy.roots[0]), root('comms-feed', 'full'), root('ooc-column', 'new'),
                root('ability-bar', 'living'), root('hud-notice', 'default'), host(busy.crop, [health(-10), body(WRECKED), internals('empty')])] });
    }
})();

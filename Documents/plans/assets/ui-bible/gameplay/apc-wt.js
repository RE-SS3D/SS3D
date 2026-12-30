/*
 * SS3D UI bible: the APC as a Ward-Takahashi terminal, the SMES's kind of screen (gameplay/wt.js has the shared parts).
 *
 * The layout is /tg/'s Apc: the lock, the breaker, cell and charge mode, then three channels with Auto, On and Off. It is
 * clickable, and everything it says follows from the switches, the supply and the cell, by the game's own rules
 * (ApcLoadShedding, ApcStatusDeriver).
 */
(() => {
    'use strict';

    const ID = 'apc-wt';
    const { el, add, button, icon, withIcon, frame, linger, typeIn, boot, applyLook, value, bar } = window.WtParts;
    const CHANNELS = [['equipment', 'EQUIPMENT', 'equipment', 2.9, 0.3], ['lighting', 'LIGHTING', 'distro', 0.6, 0.15], ['environment', 'ENVIRONMENT', 'fan', 1.3, 0]]
        .map(([key, name, glyph, load, cutBelow]) => ({ key, name, glyph, load, cutBelow }));
    const BASE = { supply: 6.2, charge: 1, breaker: true, charging: true, access: 'granted',
        set: { equipment: 'auto', lighting: 'auto', environment: 'auto' } };
    const PRESETS = {
        nominal: {},
        charging: { supply: 14, charge: 0.22 },
        'on-cell': { supply: 3, charge: 0.41 },
        critical: { supply: 0, charge: 0.06 },
        'breaker-off': { breaker: false, charge: 0.98 },
        locked: { access: 'locked' },
        reading: { access: 'reading' },
        denied: { access: 'denied' },
        boot: { boot: true },
    };

    // What the switches, the supply and the cell come to.
    function read(s) {
        const channels = CHANNELS.map(c => {
            const set = s.set[c.key];
            const cut = s.charge <= 0 || (set === 'auto' && s.charge < c.cutBelow);
            const fed = s.breaker && set !== 'off' && !cut;
            return { ...c, set, fed, kw: fed ? c.load : 0, cut: s.breaker && set !== 'off' && cut };
        });
        const load = channels.reduce((sum, c) => sum + c.kw, 0);
        const short = load > s.supply;
        const low = s.charge <= 0.15;
        const cut = channels.filter(c => c.cut).map(c => c.name);
        const charge = !s.breaker || !s.charging ? ['NOT CHARGING', 'warn'] : s.charge >= 0.999 ? ['FULLY CHARGED', '']
            : short || !s.supply ? ['DISCHARGING', low ? 'danger' : 'warn'] : ['CHARGING', ''];
        const external = !s.supply ? ['NO EXTERNAL POWER', 'danger'] : short ? ['LOW EXTERNAL POWER', 'warn'] : ['EXTERNAL POWER', ''];
        const status = !s.breaker ? ['BREAKER OFF', 'warn', 'ROOM CUT OFF']
            : !channels.some(c => c.fed) ? cut.length && s.charge <= 0 ? ['POWER FAILURE', 'danger', 'CELL EMPTY'] : ['ROOM OFF', 'warn', cut.length ? 'LOW CELL' : 'ALL CHANNELS OFF']
                : short && low ? ['POWER FAILURE', 'danger', 'CELL NEARLY EMPTY']
                    : short ? ['ON CELL', 'warn', s.supply ? 'LOAD > SUPPLY' : 'NO GRID POWER']
                        : ['ROOM POWERED', '', cut.length ? 'LOW CELL' : ''];
        return { channels, load, charge, external, status, cell: low ? 'danger' : s.charge < 0.3 ? 'warn' : '', filling: charge[0] === 'CHARGING' };
    }

    const label = (glyph, text) => withIcon(glyph, el('span', 'apc-label', text));
    const row = (cls, ...kids) => add(el('div', 'apc-row ' + cls), ...kids);
    const word = ([text, tone]) => el('span', 'apc-word ' + tone, text);

    function terminal(stateId) {
        const s = JSON.parse(JSON.stringify({ ...BASE, ...PRESETS[stateId] }));
        const root = el('div', 'wt wt--apc' + (s.boot ? ' wt--boot-only' : ''));
        const body = el('div', 'wt-body');
        const LIVE = '.wt-value__number, .apc-word';
        let access = null;

        const act = change => () => { change(); redraw(); };
        const control = (glyph, text, cls, on, change) => {
            const b = withIcon(glyph, button('apc-switch ' + cls + (on ? ' is-on' : ''), text, act(change)));
            b.disabled = s.access !== 'granted';
            return b;
        };
        const swipe = () => {
            s.access = 'reading';
            redraw();
            setTimeout(() => { s.access = 'granted'; redraw(); }, 800);
        };
        // /tg/'s notice above everything: locked, the readings stay and the switches go dead.
        function lock() {
            const open = s.access === 'granted';
            const reading = s.access === 'reading';
            const denied = s.access === 'denied';
            const text = open ? 'UNLOCKED' : reading ? 'READING ID...' : denied ? 'CLEARANCE DENIED' : 'LOCKED: ENGINEERING ID';
            const b = withIcon(open ? 'lock' : 'card', button('apc-lock__button', open ? 'LOCK' : reading ? 'WAIT' : 'SWIPE ID CARD',
                open ? act(() => { s.access = 'locked'; }) : swipe));
            b.disabled = reading;
            return add(el('div', 'apc-lock' + (denied ? ' danger' : '') + (open ? ' is-open' : '')),
                icon(open ? 'unlock' : denied ? 'danger' : reading ? 'card' : 'lock'), el('span', 'apc-lock__text', text), b);
        }
        function channel(c) {
            const set = (glyph, text, to) => control(glyph, text, 'apc-switch--third', c.set === to, () => { s.set[c.key] = to; });
            return row('apc-channel' + (c.fed ? ' is-fed' : ''), label(c.glyph, c.name), value(c.kw.toFixed(1), 'kW', c.cut ? 'danger' : ''),
                word([c.fed ? 'ON' : c.cut ? 'CUT' : 'OFF', c.fed ? '' : c.cut ? 'danger' : 'is-off']),
                add(el('div', 'apc-set'), set('auto', 'AUTO', 'auto'), set('power', 'ON', 'on'), set('off', 'OFF', 'off')));
        }
        const readings = () => [...body.querySelectorAll(LIVE)];
        function redraw() {
            const r = read(s);
            const before = readings().map(e => e.firstChild.nodeValue);
            const [status, tone, note] = r.status;
            body.replaceChildren(
                add(el('div', 'wt-top'), window.WtParts.logo('wt-top__logo'), el('span', 'wt-top__brand', 'WARD-TAKAHASHI'),
                    el('span', 'wt-top__version', 'PWR-OS 2.1'), el('span', 'wt-top__unit', 'ENGINEERING LOBBY')),
                add(el('div', 'wt-status ' + tone), icon(tone || 'ok'), el('span', 'wt-status__label', 'STATUS'), el('span', 'wt-status__text', status),
                    el('span', 'wt-status__cursor', '_'), el('span', 'wt-status__note', note)),
                lock(),
                frame('POWER STATUS', 'bolt', 'apc-frame',
                    row('', label('power', 'MAIN BREAKER'), value(s.supply.toFixed(1), 'kW', r.external[1]), word(r.external),
                        control(s.breaker ? 'power' : 'off', s.breaker ? 'ON' : 'OFF', '', s.breaker, () => { s.breaker = !s.breaker; })),
                    row(r.cell, label('cells', 'POWER CELL'), value(Math.round(s.charge * 100), '%', r.cell), bar(s.charge, r.cell)),
                    row('', label('charge', 'CHARGE MODE'), word(r.charge),
                        control(s.charging ? 'auto' : 'off', s.charging ? 'AUTO' : 'OFF', '', s.charging, () => { s.charging = !s.charging; }))),
                frame('POWER CHANNELS', 'target', 'apc-frame', ...r.channels.map(channel),
                    row('apc-total', label('grid', 'TOTAL LOAD'), value(r.load.toFixed(1), 'kW', ''))));
            body.querySelector('.wt-bar').classList.toggle('is-filling', r.filling);
            const now = readings();
            if (now.length === before.length) now.forEach((e, i) => linger(e, before[i]));
            // Opening types the whole screen once the start-up is over; a lock or unlock types its own line.
            if (access === null) typeIn(body, 0.4, LINES);
            else if (access !== s.access) typeIn(body.querySelector('.apc-lock'), 0, ':scope > *');
            access = s.access;
        }

        redraw();
        root.redraw = redraw;
        applyLook(root);
        const start = boot(window.WtParts.logo('wt-boot__logo'), 'WARD-TAKAHASHI', ['PWR-OS 2.1', 'ROM CHECK .......... OK', 'POWER CELL ......... OK', 'CHANNELS ........... OK']);
        start.addEventListener('click', () => typeIn(body, 0, LINES));
        return add(root, body, start);
    }
    const LINES = '.wt-top > *, .wt-status > *:not(.wt-status__cursor), .apc-lock > *, .wt-frame__title, .apc-row > *';

    // The frame is a plain machine frame (new.js); this fills its screen.
    const render = window.GpRender.render;
    window.GpRender.render = (canvas, state, surface) => {
        const out = render(canvas, state, surface);
        const screen = surface.id === ID && canvas.querySelector('.diegetic-device-shell__screen');
        if (screen) {
            screen.classList.add('wt-host');
            screen.replaceChildren(terminal(state.id));
        }
        return out;
    };
})();

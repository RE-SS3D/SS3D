/*
 * SS3D UI bible: the SMES as a Ward-Takahashi terminal (a prototype).
 *
 * The frame and header are the SMES's own (GP_TREES.smes); only the screen is drawn here, as HTML, and it is clickable.
 * The UI Toolkit build of it is Scripts/SS3D/UI/MachineInterface/WardTakahashi/ with WardTakahashi.uss.
 */
(() => {
    'use strict';

    const ID = 'smes-wt';
    const STEP = 10;
    const BASE = { charge: 0.72, trend: 'STEADY', status: 'NOMINAL', tone: '', note: '',
        in: { on: true, live: true, kw: 3.2, max: 10, tone: '' }, out: { on: true, live: true, kw: 4.1, max: 10, tone: '' },
        access: 'granted' };
    const link = (from, extra) => ({ ...from, ...extra });
    const PRESETS = {
        nominal: {},
        degraded: { charge: 0.54, trend: 'DRAINING', status: 'ON RESERVE', tone: 'warn', note: 'INPUT DOWN',
            in: link(BASE.in, { live: false, kw: 0, tone: 'danger' }), out: link(BASE.out, { kw: 3.8 }) },
        overload: { charge: 0.38, trend: 'DRAINING FAST', status: 'OVERLOAD RISK', tone: 'warn', note: 'DRAW > INPUT',
            in: link(BASE.in, { kw: 2.4 }), out: link(BASE.out, { kw: 5.8, tone: 'warn' }) },
        fault: { charge: 0.04, trend: 'CRITICAL', status: 'OFFLINE', tone: 'danger', note: 'SHUT DOWN',
            in: { on: false, live: false, kw: 0, max: 10, tone: 'danger' }, out: { on: false, live: false, kw: 0, max: 10, tone: 'danger' } },
        locked: { access: 'locked' },
        reading: { access: 'reading' },
        denied: { access: 'denied' },
        boot: { boot: true },
    };

    const el = (tag, cls, text) => {
        const e = document.createElement(tag);
        if (cls) e.className = cls;
        if (text !== undefined) e.textContent = text;
        return e;
    };
    const add = (parent, ...kids) => { parent.append(...kids); return parent; };
    const button = (cls, text, click) => {
        const b = el('button', 'wt-button ' + cls, text);
        b.type = 'button';
        b.addEventListener('click', click);
        return b;
    };
    const chargeTone = c => (c <= 0.15 ? 'danger' : c <= 0.4 ? 'warn' : '');

    // The project's own icons, tinted by the text colour.
    const ICONS = {
        cells: 'External/priorblue/battery-75.svg', grid: 'External/delapouite/power-generator.svg', distro: 'External/lorc/light-bulb.svg',
        power: 'External/lord-berandas/power-button.svg', in: 'Heroicons/Outline/ArrowCircleDown.png', out: 'Heroicons/Outline/ArrowCircleUp.png',
        ok: 'Heroicons/Outline/CheckCircle.png', warn: 'Heroicons/Outline/ExclamationCircle.png', danger: 'Heroicons/Outline/XCircle.png',
        steady: 'Heroicons/Outline/MinusCircle.png', down: 'Heroicons/Outline/ArrowSmDown.png', bolt: 'Heroicons/Outline/LightningBolt.png',
        target: 'Heroicons/Outline/Adjustments.png', lock: 'Heroicons/Outline/LockClosed.png', card: 'Heroicons/Outline/Identification.png',
        shuttle: 'External/lorc/rocket.svg', engine: 'Heroicons/Outline/Fire.png',
        equipment: 'Heroicons/Outline/Chip.png', fan: 'External/delapouite/computer-fan.svg', auto: 'Heroicons/Outline/Refresh.png',
        off: 'Heroicons/Outline/X.png', unlock: 'Heroicons/Outline/LockOpen.png', charge: 'Heroicons/Outline/LightningBolt.png',
    };
    const icon = (name, cls = '') => {
        const e = el('span', 'wt-ic ' + cls);
        e.style.maskImage = e.style.webkitMaskImage = `url("../../../../Assets/Art/Icons/${ICONS[name]}")`;
        return e;
    };
    const withIcon = (name, e) => { e.prepend(icon(name)); return e; };

    const LOGO = '<svg viewBox="0 0 40 40" fill="none" stroke="currentColor" stroke-linejoin="miter">'
        + '<path stroke-width="2.2" d="M20 1 39 10.4V29.6L20 39 1 29.6V10.4Z"/>'
        + '<path stroke-width="3.3" d="M8.8 12.8 14.4 23.2 20 15.2 25.6 23.2 31.2 12.8M20 20.8V32.8"/></svg>';
    const logo = cls => {
        const e = el('span', cls);
        e.innerHTML = LOGO;
        return e;
    };

    function bar(fraction, tone) {
        const e = el('span', 'wt-bar ' + tone);
        e.style.setProperty('--fill', Math.max(0, Math.min(1, fraction)));
        return add(e, el('i'));
    }

    function cells(charge, moving) {
        const bank = el('div', 'wt-cells ' + chargeTone(charge));
        const lit = Math.ceil(charge * 100);
        for (let c = 0; c < 10; c++) {
            const cell = el('div', 'wt-cell');
            for (let r = 0; r < 10; r++) {
                const i = c * 10 + r;
                cell.append(el('i', i >= lit ? '' : moving && i === lit - 1 ? 'on pulse' : 'on'));
            }
            bank.append(cell);
        }
        return bank;
    }

    function frame(title, glyph, cls, ...kids) {
        return add(el('div', 'wt-frame ' + cls), withIcon(glyph, el('span', 'wt-frame__title', title)), ...kids);
    }

    // One side of the unit, as SS13 stacks them: the link, what flows through it, and its limit.
    function port(title, key, s, redraw) {
        const input = key === 'in';
        const l = s[key];
        const step = by => () => { l.max = Math.max(0, Math.min(200, l.max + by)); l.kw = Math.min(l.kw, l.max); redraw(); };
        const flip = () => {
            l.on = !l.on;
            l.live = l.on;
            l.kw = l.on ? Math.min(3.5, l.max) : 0;
            l.tone = '';
            redraw();
        };
        const state = !l.on ? 'OFF' : l.live ? (input ? 'CHARGING' : l.tone === 'warn' ? 'OVERDRAWN' : 'SUPPLYING')
            : l.tone === 'danger' && input ? 'NO SOURCE' : 'IDLE';
        return frame(title, key, 'wt-frame--port wt-frame--' + key,
            add(el('div', 'wt-live'), value(l.kw.toFixed(1), 'kW', l.tone), flow(input ? 'GRID' : 'UNIT', input ? 'UNIT' : 'DISTRO', l),
                el('span', 'wt-live__state ' + (l.on ? l.tone || 'is-good' : l.tone || 'is-off'), state)),
            bar(l.max ? l.kw / l.max : 0, l.tone),
            add(el('div', 'wt-rate'), withIcon('power', button('wt-rate__switch' + (l.on ? '' : ' is-off'), l.on ? 'ON' : 'OFF', flip)),
                withIcon('target', el('span', 'wt-rate__max', 'TARGET')), button('wt-rate__step', '-', step(-STEP)),
                el('span', 'wt-rate__limit', l.max + ' kW'), button('wt-rate__step', '+', step(STEP))));
    }

    // A live number, the largest thing in its box, with its unit small beside it.
    const value = (number, unit, tone) => add(el('span', 'wt-value ' + tone), el('span', 'wt-value__number', number), el('span', 'wt-value__unit', unit));

    // Where the power comes from and goes: chevrons between the two, lit in a travelling wave.
    function flow(from, to, l) {
        const line = el('div', 'wt-flow ' + l.tone + (l.live ? ' is-live' : ''));
        const run = el('span', 'wt-flow__run');
        for (let i = 0; i < 6; i++) {
            const c = el('i');
            c.style.animationDelay = (i * 0.18 - 1.8) + 's';
            run.append(c);
        }
        const end = (name, cls) => withIcon(name === 'GRID' ? 'grid' : name === 'UNIT' ? 'cells' : 'distro', el('span', 'wt-flow__end ' + cls, name));
        return add(line, end(from, ''), run, end(to, 'wt-flow__end--to'));
    }

    function consoleArea(s, redraw, swipe) {
        const box = el('div', 'wt-console');
        if (s.access !== 'granted') {
            const denied = s.access === 'denied';
            const reading = s.access === 'reading';
            const read = withIcon('card', button('wt-console__swipe', reading ? 'PLEASE WAIT' : 'SWIPE ID CARD', swipe));
            read.disabled = reading;
            return add(box, add(el('div', 'wt-prompt' + (denied ? ' danger' : '')),
                icon(denied ? 'danger' : reading ? 'card' : 'lock', 'wt-prompt__icon'), el('span', 'wt-prompt__headline', reading ? 'READING ID...' : denied ? 'CLEARANCE DENIED' : 'ENGINEERING CLEARANCE REQUIRED'), read));
        }
        return add(box, port('INPUT', 'in', s, redraw), port('OUTPUT', 'out', s, redraw), add(el('div', 'wt-footer'),
            el('span', 'wt-footer__granted', '> ENGINEERING CLEARANCE ACCEPTED'),
            withIcon('lock', button('wt-footer__lock', 'LOCK TERMINAL', () => { s.access = 'locked'; redraw(); }))));
    }

    function boot(mark = logo('wt-boot__logo'), brand = 'WARD-TAKAHASHI',
        lines = ['PWR-OS 2.1', 'ROM CHECK .......... OK', 'CELL BANK .......... OK', 'POWER BUS .......... OK']) {
        const screen = el('div', 'wt-boot');
        add(screen, mark, el('span', 'wt-boot__brand', brand));
        lines.forEach((line, i) => {
            const l = el('span', 'wt-boot__line', line);
            l.style.animationDelay = (0.04 + i * 0.07) + 's';
            screen.append(l);
        });
        screen.append(bar(1, 'wt-boot__bar'));
        // A click skips it.
        screen.addEventListener('click', () => screen.remove());
        // Once faded out it must not take the clicks meant for the terminal (a replay brings it back).
        const clicks = value => e => { if (e.target === screen) screen.style.pointerEvents = value; };
        screen.addEventListener('animationstart', clicks(''));
        screen.addEventListener('animationend', clicks('none'));
        return screen;
    }

    // The old reading lingers behind the new one, as slow phosphor does.
    const LIVE = '.wt-value__number, .wt-rate__limit';
    const readings = body => [...body.querySelectorAll(LIVE)].map(e => e.firstChild.nodeValue); // not a ghost still fading
    function linger(e, old) {
        if (e.textContent === old) return;
        const ghost = el('span', 'wt-ghost', old);
        ghost.addEventListener('animationend', () => ghost.remove());
        e.append(ghost);
    }

    // Each line writes itself in, top to bottom.
    const LINES = '.wt-top > *, .wt-status > *:not(.wt-status__cursor), .wt-frame__title, .wt-reading > *, .wt-live > *, .wt-bar, .wt-rate > *, .wt-footer > *, .wt-prompt > *, .es-time > *, .es-slot, .es-left, .es-buttons > *';
    function typeIn(root, delay, lines = LINES) {
        root.querySelectorAll(lines).forEach((e, i) => { e.style.animation = `wt-type 0.26s ${(delay + i * 0.016).toFixed(3)}s steps(9) both`; });
    }

    function terminal(stateId) {
        const s = JSON.parse(JSON.stringify({ ...BASE, ...PRESETS[stateId] }));
        const root = el('div', 'wt' + (s.boot ? ' wt--boot-only' : ''));
        const body = el('div', 'wt-body');
        let access = null;
        const redraw = () => {
            const before = readings(body);
            const moving = s.in.live || s.out.live;
            body.replaceChildren(
                add(el('div', 'wt-top'), logo('wt-top__logo'), el('span', 'wt-top__brand', 'WARD-TAKAHASHI'),
                    el('span', 'wt-top__version', 'PWR-OS 2.1'), el('span', 'wt-top__unit', 'SUBSTATION STORAGE BANK')),
                add(el('div', 'wt-status ' + s.tone), icon(s.tone || 'ok'), el('span', 'wt-status__label', 'STATUS'), el('span', 'wt-status__text', s.status),
                    el('span', 'wt-status__cursor', '_'), el('span', 'wt-status__note', s.note)),
                frame('CELL BANK', 'cells', 'wt-frame--cells ' + chargeTone(s.charge), cells(s.charge, moving), add(el('div', 'wt-reading ' + chargeTone(s.charge)),
                    value(Math.round(s.charge * 100), '%', chargeTone(s.charge)), el('span', 'wt-reading__label', 'CHARGE'),
                    withIcon(s.trend === 'STEADY' ? 'steady' : 'down', el('span', 'wt-reading__trend', s.trend)))),
                consoleArea(s, redraw, swipe));
            const now = [...body.querySelectorAll(LIVE)];
            if (now.length === before.length) now.forEach((e, i) => linger(e, before[i]));
            // Opening types the whole screen once the start-up is over; a lock or unlock types what it swapped in.
            if (access === null) typeIn(body, 0.4);
            else if (access !== s.access) typeIn(body.querySelector('.wt-console'), 0);
            access = s.access;
        };
        // The live powers waver a little, as real ones do.
        const waver = setInterval(() => {
            if (!root.isConnected) { clearInterval(waver); return; }
            if (s.access !== 'granted' || document.documentElement.dataset.motion === 'off') return;
            ['in', 'out'].forEach(key => {
                const l = s[key];
                const box = body.querySelector('.wt-frame--' + key);
                if (!l.live || !box || !l.max) return;
                l.kw = Math.max(0.3, Math.min(l.max, l.kw + (Math.random() - 0.5) * 0.5));
                const number = box.querySelector('.wt-value__number');
                const old = number.firstChild.nodeValue;
                number.textContent = l.kw.toFixed(1);
                linger(number, old);
                box.querySelector('.wt-bar').style.setProperty('--fill', l.kw / l.max);
            });
        }, 1800);
        const swipe = () => {
            s.access = 'reading';
            redraw();
            setTimeout(() => { s.access = 'granted'; redraw(); }, 800);
        };
        redraw();
        root.redraw = redraw;
        applyLook(root);
        const start = boot(logo('wt-boot__logo'), 'WARD-TAKAHASHI', ['PWR-OS 2.1', 'ROM CHECK .......... OK', 'CELL BANK .......... OK', 'POWER BUS .......... OK']);
        start.addEventListener('click', () => typeIn(body, 0));
        return add(root, body, start);
    }

    // ── On trial: the face, remembered per browser ──
    // Settled (owner, 2026-12-22): all green, with the glow, afterglow, typed lines, title bars, double frames and boxed numbers.
    // A bitmap face's `sizes` (small labels, words, numbers) are multiples of its own grid, so it stays sharp at 1:1.
    // All but the first come from Google Fonts (OFL). Tried and dropped: a pixel filter over the screen, blocky icons,
    // a dot background.
    const FONTS = [
        { id: 'now', name: 'Disket + Kode', note: 'The UI\u2019s own two faces.' },
        { id: 'sharetech', name: 'Share Tech Mono', stack: '"Share Tech Mono"', note: 'Clean and technical.' },
        { id: 'plex', name: 'IBM Plex Mono', stack: '"IBM Plex Mono"', note: 'From the mainframe family.' },
        { id: 'vt323', name: 'VT323', stack: '"VT323"', sizes: [12.5, 25, 37.5], note: 'A real DEC terminal\u2019s face.' },
        { id: 'jersey', name: 'Jersey 10', stack: '"Jersey 10"', sizes: [18.7, 18.7, 37.4], note: 'Thick, compact bitmap.' },
    ];
    const recall = key => { try { return localStorage.getItem('wt-' + key); } catch (e) { return null; } };
    const keep = (key, value) => { try { localStorage.setItem('wt-' + key, value); } catch (e) { /* private window */ } };
    const look = { font: FONTS.find(f => f.id === recall('type')) || FONTS[0] };

    function applyLook(root) {
        const { stack, sizes } = look.font;
        const set = (name, value) => (value ? root.style.setProperty(name, value) : root.style.removeProperty(name));
        set('--wt-font', stack);
        set('--wt-head', stack);
        ['s', 'm', 'l'].forEach((k, i) => set('--wt-' + k, sizes && sizes[i] + 'px'));
        root.classList.toggle('wt--bitmap', !!sizes);
    }
    const repaint = () => document.querySelectorAll('.wt-host .wt').forEach(root => { applyLook(root); root.redraw(); });

    // The stage's row of chips (bible.js, gpStage).
    window.WtLook = {
        pickers: () => {
            const chip = (text, click) => {
                const b = el('button', 'chip-btn', text);
                b.type = 'button';
                b.addEventListener('click', () => { click(); repaint(); mark(); });
                return b;
            };
            const note = el('span', 'cmp-bar__note');
            const fonts = FONTS.map(f => chip(f.name, () => { look.font = f; keep('type', f.id); }));
            fonts.forEach((b, i) => { b.style.fontFamily = FONTS[i].stack || ''; });
            function mark() {
                note.textContent = look.font.note;
                fonts.forEach((b, i) => b.classList.toggle('is-on', FONTS[i] === look.font));
            }
            mark();
            return [add(el('div', 'cmp-bar'), el('span', 'cmp-bar__label', 'font'), add(el('div', 'cmp-bar__group'), ...fonts), note)];
        },
    };

    // The start-up, the writing-in and the afterglow, for other devices' screens (gameplay/pda-os.js).
    window.WtFx = { el, add, button, boot, typeIn, linger };
    // For the other terminals (apc-wt.js, escape-shuttle.js).
    window.WtParts = { el, add, button, icon, withIcon, frame, linger, typeIn, boot, applyLook, value, bar, logo };

    // The SMES's frame in every state; the screen says what differs.
    const nominal = window.GP_TREES.smes.find(x => x.id === 'nominal');
    window.GP_TREES[ID] = Object.keys(PRESETS).map(id => ({
        ...JSON.parse(JSON.stringify(nominal)), id, label: id === 'reading' ? 'reading ID' : id, img: null, note: '',
        crop: [660, 200, 600, 640],
    }));

    const render = window.GpRender.render;
    window.GpRender.render = (canvas, state, surface) => {
        if (surface.id !== ID) return render(canvas, state, surface);
        // Drawn as the SMES, so the dressing gives it that header; then its screen is swapped.
        render(canvas, { ...state, id: 'nominal' }, { id: 'smes' });
        const screen = canvas.querySelector('.diegetic-device-shell__screen');
        if (!screen) return undefined;
        screen.classList.add('wt-host');
        screen.replaceChildren(terminal(state.id));
        if (state.id === 'fault') {
            screen.closest('.diegetic-device-shell').classList.add('diegetic-device-shell--unpowered');
            const power = canvas.querySelector('.diegetic-device-shell__power-label');
            if (power) power.textContent = 'No power';
        }
        return undefined;
    };
})();

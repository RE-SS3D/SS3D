/*
 * SS3D UI bible: the escape shuttle's console, on the SMES's kind of terminal (gameplay/wt.js has the shared parts).
 *
 * What it does is /tg/'s EmergencyShuttleConsole and no more: a timer, the engines, and three command IDs to leave early.
 * It is clickable. Each press of Authorize stands for the next head's ID, so one person can play it through.
 */
(() => {
    'use strict';

    const ID = 'escape-shuttle';
    const { el, add, button, icon, withIcon, frame, linger, typeIn, boot, applyLook } = window.WtParts;
    const NEEDED = 3;
    const LAUNCH = 10; // seconds from the third ID to departure
    const TRANSIT = 120;
    const HEADS = [['ADA PRICE', 'CAPTAIN'], ['MARCUS VOSS', 'CHIEF ENGINEER'], ['ELENA SANTOS', 'HEAD OF SECURITY']];
    const GARBLED = [['J#N% D@E', 'C&PT!!N'], ['?R1C W%%D', 'B#TAN*ST'], ['L$$A K0#H', '?ANIT@R']];
    const BASE = { mode: 'docked', time: 164, ids: [] };
    const PRESETS = {
        docked: {},
        authorizing: { time: 131, ids: HEADS.slice(0, 2) },
        launching: { mode: 'launching', time: LAUNCH, ids: HEADS },
        transit: { mode: 'transit', time: 108, ids: HEADS },
        refused: { time: 142, refused: true },
        hacked: { mode: 'launching', time: LAUNCH, ids: GARBLED, hacked: true },
    };
    const MODES = {
        docked: { status: 'BOARDING', counts: 'LEAVES IN', engines: false },
        launching: { status: 'LAUNCHING', counts: 'LEAVES IN', engines: true },
        transit: { status: 'IN TRANSIT', counts: 'ARRIVES IN', engines: true },
    };
    const GLYPHS = { docked: 'ok', launching: 'warn', transit: 'shuttle', refused: 'lock', hacked: 'danger' };
    // Chevrons lit in a travelling wave, as on the SMES's flow; the state sets how fast.
    const run = () => {
        const e = el('span', 'es-run');
        for (let i = 0; i < 8; i++) {
            const c = el('i');
            c.style.setProperty('--i', i);
            e.append(c);
        }
        return e;
    };
    const clock = s => String(Math.floor(s / 60)).padStart(2, '0') + ':' + String(s % 60).padStart(2, '0');

    // One of the three places an ID goes.
    function slot(id, i, hacked) {
        const e = el('div', 'es-slot' + (id ? ' is-on' : '') + (hacked ? ' danger' : ''));
        return add(e, el('span', 'es-slot__n', String(i + 1)), icon('card'), el('span', 'es-slot__name', id ? id[0] : '- - -'), el('span', 'es-slot__job', id ? id[1] : ''));
    }

    function terminal(stateId) {
        const s = { ...BASE, ...PRESETS[stateId] };
        s.ids = [...s.ids];
        const root = el('div', 'wt wt--escape');
        const body = el('div', 'wt-body');

        const press = (glyph, text, cls, usable, act) => {
            const b = withIcon(glyph, button('es-button ' + cls, text, () => { s.refused = false; act(); redraw(); }));
            b.disabled = !usable;
            return b;
        };
        function redraw() {
            const mode = MODES[s.mode];
            const look = s.hacked ? 'hacked' : s.refused ? 'refused' : s.mode;
            const open = s.mode === 'docked';
            const left = NEEDED - s.ids.length;
            const old = body.querySelector('.es-left__n');
            const before = old && old.firstChild.nodeValue;
            const count = el('span', 'es-left__n', s.hacked ? 'ERROR' : String(left));
            body.replaceChildren(
                add(el('div', 'wt-top'), icon('shuttle', 'es-logo'), el('span', 'wt-top__brand', 'NANOTRASEN'),
                    el('span', 'wt-top__version', 'EVAC-OS 1.3'), el('span', 'wt-top__unit', 'EMERGENCY SHUTTLE')),
                add(el('div', 'wt-status es-status es-status--' + look), icon(GLYPHS[look]), el('span', 'wt-status__label', 'STATUS'),
                    el('span', 'wt-status__text', s.hacked ? 'SYSTEM ERROR' : s.refused ? 'ACCESS DENIED' : mode.status), el('span', 'wt-status__cursor', '_'),
                    s.refused || s.hacked ? el('span', 'wt-status__note', s.hacked ? '' : 'COMMAND ID REQUIRED') : run()),
                add(el('div', 'es-time' + (s.hacked ? ' danger' : '')),
                    add(el('div', 'es-time__side'), el('span', 'es-label', mode.counts)),
                    el('span', 'es-time__clock', clock(s.time)),
                    add(el('div', 'es-time__side es-time__side--end'), withIcon('engine', el('span', 'es-label', 'ENGINES')),
                        el('span', 'es-engines' + (mode.engines ? ' is-on' : ''), mode.engines ? 'ONLINE' : 'IDLE'))),
                frame('EARLY LAUNCH', 'card', 'es-launch',
                    ...Array.from({ length: NEEDED }, (_, i) => slot(s.ids[i], i, s.hacked)),
                    add(el('div', 'es-left' + (s.hacked ? ' danger' : '')), el('span', 'es-label', 'IDS NEEDED'), count),
                    add(el('div', 'es-buttons'),
                        press('ok', 'AUTHORIZE', 'es-button--main', open, () => {
                            s.ids.push(HEADS.find(h => !s.ids.includes(h)));
                            if (s.ids.length === NEEDED) { s.mode = 'launching'; s.time = LAUNCH; }
                        }),
                        press('steady', 'REPEAL', '', open && s.ids.length, () => s.ids.pop()),
                        press('danger', 'REPEAL ALL', '', open && s.ids.length, () => { s.ids = []; }))));
            if (before && before !== count.textContent) linger(count, before);
        }

        const tick = setInterval(() => {
            if (!root.isConnected) { clearInterval(tick); return; }
            if (document.documentElement.dataset.motion === 'off') return;
            if (s.time > 0) s.time--;
            else if (s.mode === 'docked') { s.mode = 'launching'; s.time = LAUNCH; redraw(); return; }
            else if (s.mode === 'launching') { s.mode = 'transit'; s.time = TRANSIT; redraw(); return; }
            else return;
            const face = body.querySelector('.es-time__clock');
            const was = face.firstChild.nodeValue;
            face.textContent = clock(s.time);
            linger(face, was);
        }, 1000);

        redraw();
        root.redraw = redraw;
        applyLook(root);
        typeIn(body, 0.4);
        const start = boot(icon('shuttle', 'wt-boot__logo'), 'NANOTRASEN', ['EVAC-OS 1.3', 'ROM CHECK .......... OK', 'ENGINES ............ OK', 'DOCKING CLAMPS ..... OK']);
        start.addEventListener('click', () => typeIn(body, 0));
        return add(root, body, start);
    }

    // The frame is a plain machine frame (new.js); this fills its screen.
    const render = window.GpRender.render;
    window.GpRender.render = (canvas, state, surface) => {
        const out = render(canvas, state, surface);
        const screen = surface.id === ID && canvas.querySelector('.diegetic-device-shell__screen');
        if (screen) {
            screen.classList.add('wt-host', 'wt-host--escape');
            screen.replaceChildren(terminal(state.id));
        }
        return out;
    };
})();

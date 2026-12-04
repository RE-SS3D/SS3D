/*
 * SS3D UI bible: the wire panel's wires (new.js 'wire-panel').
 *
 * new.js lays the panel out; this draws the wires into its bay and runs them. Wirecutters snip a wire where you click
 * and both halves pull back into their nodes; dragging a cut wire's node onto its other node mends it with a twang; a
 * multitool pulses a wire. What each wire does follows /tg/'s airlock and vending wires (code/datums/wires), and the
 * machine's lights follow the wires. A machine type wires the same way all round, as in /tg/, but not on every round:
 * its colours, and where each wire's top and bottom nodes sit, so wires cross.
 * Web-only: the port draws the bay with Painter2D and runs this in C#.
 */
(() => {
    'use strict';

    const NS = 'http://www.w3.org/2000/svg';
    const COLOURS = {
        red: '#e0453a', pink: '#ea78b8', yellow: '#ecc94b', blue: '#3f8fe6', purple: '#9d58e8',
        green: '#4fbf5a', orange: '#ee8a36', cyan: '#46c8d4', white: '#e6e6e0', brown: '#a2703f',
    };
    const COPPER = '#d89a5c';
    const PITCH = 40;       // between wires
    const TOP = 22;         // top nodes
    const BOT = 290;        // bottom nodes
    const HEIGHT = 334;     // room under the bottom nodes for the wires' names
    const NODE = 8;         // node radius
    const STUB = 13;        // what's left of a cut wire at its node
    const PULSE_MS = 340;
    const RECEDE_MS = 110;  // the halves whip back
    const ARC_MS = 90;      // a live wire holds its ends a moment and arcs before they whip back

    // ══ Machines ════════════════════════════════════════════════════════════
    // Per wire: what cutting, mending and pulsing it does. `p` is the panel: p.m its state, p.say, p.zap, p.later.
    const powered = p => (!p.cut.has('power') && !p.m.mainOff ? 'main' : !p.cut.has('backup') && !p.m.backupOff ? 'backup' : null);
    const live = p => (p.cut.has('shock') || p.m.shockPulse > 0) && !!p.powered(p);
    const shockWire = {
        cut: p => p.zap(true),
        mend: () => '',
        pulse: p => { if (!p.powered(p)) return ''; p.m.shockPulse++; p.later(3000, () => p.m.shockPulse--); p.zap(true); return 'It hums.'; },
    };

    const AIRLOCK = {
        // reference colour (each round deals real ones: layout()), job, its name on the panel when you know the wiring
        // (a dud has none, as in /tg/), what it does
        wires: [['red', 'power', 'Power', 'Main power: cut it, or pulse to drop it for a minute (backup too, for the first 10 s)'], ['pink', 'backup', 'Backup', 'Backup power: pulse drops it for a minute'],
            ['yellow', 'bolts', 'Bolts', 'Bolts: cut drops them, pulse toggles'], ['blue', 'shock', 'Shock', 'Electrify'],
            ['purple', 'safety', 'Safety', 'Safeties: lights Check wiring when off; a pulse also shuts the door'], ['green', 'timer', 'Timer', 'Timer: cut stops the auto-close, pulse toggles the speed'],
            ['orange', 'ai', 'AI', 'AI control'], ['cyan', 'open', 'Open', 'Open: pulse opens or closes'], ['white', 'dud', '', 'Does nothing']],
        start: () => ({ bolted: false, open: false, safe: true, timer: true, fast: false, ai: true, aiBlink: 0, mainOff: 0, backupOff: 0, shockPulse: 0 }),
        powered,
        live,
        does: {
            power: {
                cut: p => { p.zap(true); return 'The lights dip.'; },
                mend: p => (powered(p) === 'main' ? 'The lights steady.' : ''),
                // /tg/ loseMainPower: main out for a minute, backup for the first 10 s of it, so the door goes dark first.
                pulse: p => {
                    if (p.m.mainOff) return '';
                    const lit = powered(p);
                    p.m.mainOff++; p.later(60000, () => p.m.mainOff--);
                    p.m.backupOff++; p.later(10000, () => p.m.backupOff--);
                    return lit ? 'The lights go out.' : '';
                },
            },
            backup: {
                cut: p => { p.zap(true); return ''; },
                mend: () => '',
                pulse: p => { p.m.backupOff++; p.later(60000, () => p.m.backupOff--); return ''; },
            },
            bolts: {
                cut: p => { if (p.m.bolted) return ''; p.m.bolted = true; return 'Clunk: the bolts drop.'; },
                mend: p => (p.m.bolted ? 'The bolts stay down.' : ''),
                pulse: p => {
                    if (!p.m.bolted) { p.m.bolted = true; return 'Clunk: the bolts drop.'; }
                    if (!powered(p)) return 'The bolts won’t rise without power.';
                    p.m.bolted = false;
                    return 'The bolts rise.';
                },
            },
            shock: shockWire,
            safety: {
                cut: p => { p.m.safe = false; return ''; },
                mend: p => { p.m.safe = true; return ''; },
                pulse: p => {
                    p.m.safe = !p.m.safe;
                    if (!p.m.open || !powered(p) || p.m.bolted) return '';
                    p.m.open = false;
                    return 'The door slides shut.';
                },
            },
            timer: {
                cut: p => { p.m.timer = false; return ''; },
                mend: p => { p.m.timer = true; return ''; },
                pulse: p => { p.m.fast = !p.m.fast; return ''; },
            },
            ai: {
                cut: p => { p.m.ai = false; return ''; },
                mend: p => { p.m.ai = true; return ''; },
                pulse: p => { p.m.aiBlink++; p.later(1200, () => p.m.aiBlink--); return ''; },
            },
            open: {
                cut: () => '',
                mend: () => '',
                pulse: p => {
                    if (!powered(p)) return '';
                    if (p.m.bolted) return 'The door strains against its bolts.';
                    p.m.open = !p.m.open;
                    if (p.m.open) p.later(p.m.fast ? 400 : 5000, () => {
                        if (!p.m.open || !p.m.timer || !powered(p) || p.m.bolted) return;
                        p.m.open = false;
                        p.say('The door slides shut on its own.');
                    });
                    return p.m.open ? 'The door slides open.' : 'The door slides shut.';
                },
            },
        },
        lights: p => {
            const power = powered(p);
            if (!power) return {};
            return {
                power: power === 'main' ? 'ok' : 'warn',
                ai: p.m.ai && !p.m.aiBlink ? 'ok' : '',
                safety: p.m.safe ? '' : 'warn',
                timer: p.m.timer ? 'ok' : '',
                speed: p.m.fast ? '' : 'ok',
            };
        },
        sub: p => [p.m.open ? 'open' : 'closed', p.m.bolted && 'bolted', !powered(p) && 'dead', live(p) && 'sparking'],
    };

    const VENDING = {
        wires: [['green', 'throw', 'Feed', 'Feed: cut or pulse to fling stock'], ['red', 'shock', 'Shock', 'Electrify'], ['white', 'speaker', 'Speaker', 'Speaker'],
            ['yellow', 'contraband', 'Stock', 'Extra stock: pulse shows it'], ['blue', 'idscan', 'ID', 'ID check'], ['brown', 'dud', '', 'Does nothing']],
        start: () => ({ throwing: false, extra: false, id: true, mute: false, shockPulse: 0 }),
        powered: () => 'main',
        live: p => p.cut.has('shock') || p.m.shockPulse > 0,
        does: {
            throw: {
                cut: p => { p.m.throwing = true; return 'A can flies out of the slot at you.'; },
                mend: p => { p.m.throwing = false; return 'It stops flinging cans.'; },
                pulse: p => { p.m.throwing = !p.m.throwing; return p.m.throwing ? 'A can flies out of the slot at you.' : 'It stops flinging cans.'; },
            },
            shock: shockWire,
            speaker: {
                cut: p => { p.m.mute = true; return 'The jingle cuts out.'; },
                mend: p => { p.m.mute = false; return '“Thirsty? Try Space Cola!”'; },
                pulse: p => (p.m.mute ? '' : 'The speaker crackles something in another language.'),
            },
            contraband: {
                cut: p => { p.m.extra = false; return ''; },
                mend: () => '',
                pulse: p => { p.m.extra = !p.m.extra; return p.m.extra ? 'New items light up on the menu.' : 'Some items go dark on the menu.'; },
            },
            idscan: {
                cut: p => { p.m.id = false; return ''; },
                mend: p => { p.m.id = true; return ''; },
                pulse: p => { p.m.id = !p.m.id; return ''; },
            },
        },
        lights: p => ({
            charge: VENDING.live(p) ? 'warn' : '',
            feed: p.m.throwing ? 'danger' : '',
            stock: p.m.extra ? 'ok' : '',
            id: p.m.id ? 'ok' : '',
            speaker: p.m.mute ? '' : 'ok',
        }),
        sub: p => [p.m.throwing && 'flinging cans', p.m.extra && 'extra stock showing', VENDING.live(p) && 'sparking'],
    };

    const MACHINES = { airlock: AIRLOCK, vending: VENDING };

    // ══ Drawing ═════════════════════════════════════════════════════════════
    const el = (tag, attrs, parent) => {
        const e = document.createElementNS(NS, tag);
        Object.entries(attrs || {}).forEach(([k, v]) => e.setAttribute(k, v));
        if (parent) parent.append(e);
        return e;
    };
    const easeOut = t => 1 - (1 - t) ** 3;
    const animate = (ms, step, done) => {
        const t0 = performance.now();
        const tick = now => {
            const t = Math.min(1, (now - t0) / ms);
            step(t);
            if (t < 1) requestAnimationFrame(tick); else if (done) done();
        };
        requestAnimationFrame(tick);
    };
    // Each machine type's wiring for the round (here, one page load), as in /tg/: every wire gets a colour dealt from the
    // whole palette, and the top and bottom rows are shuffled apart so wires cross the bay. Every airlock matches.
    const LAYOUT = {};
    const shuffled = n => {
        const a = [...Array(n).keys()];
        for (let k = n - 1; k > 0; k--) {
            const j = Math.floor(Math.random() * (k + 1));
            [a[k], a[j]] = [a[j], a[k]];
        }
        return a;
    };
    const layout = (machine, n) => (LAYOUT[machine] ??= {
        colours: shuffled(Object.keys(COLOURS).length).slice(0, n).map(k => Object.keys(COLOURS)[k]),
        top: shuffled(n),
        bot: shuffled(n),
    });
    const slotX = slot => 20 + PITCH * slot + PITCH / 2 - 10;

    // A wire leaves each node straight up or down and swings across in between. Each sags a little its own way, so
    // even an uncrossed bay doesn't read as a ruled grid. `bend` pushes it sideways around `at` (0 top, 1 bottom).
    const SWAY = [5, -4, 3, -6, 4, -3, 6, -5, 3, -4];
    const REACH = 110;  // how far the curve runs straight out of a node
    const controls = (w, bend, at) => {
        const s = SWAY[w.i % SWAY.length];
        return [w.xt + s + bend * 2.6 * (1 - at), w.xb - s + bend * 2.6 * at];
    };
    const wirePath = (w, bend = 0, at = 0.5) => {
        const [c1, c2] = controls(w, bend, at);
        return `M ${w.xt} ${TOP} C ${c1} ${TOP + REACH} ${c2} ${BOT - REACH} ${w.xb} ${BOT}`;
    };
    const reversed = w => {
        const [c1, c2] = controls(w, 0, 0.5);
        return `M ${w.xb} ${BOT} C ${c2} ${BOT - REACH} ${c1} ${TOP + REACH} ${w.xt} ${TOP}`;
    };
    const textRun = e => (e && (e.querySelector('.u-text__run') || e));

    // ══ A panel ═════════════════════════════════════════════════════════════
    function wire(root) {
        const spec = MACHINES[root.dataset.machine];
        const bay = root.querySelector('.n-wires__bay');
        if (!spec || !bay) return;
        bay.replaceChildren();
        const count = spec.wires.length;
        const width = PITCH * count + 20;
        const svg = el('svg', { viewBox: `0 0 ${width} ${HEIGHT}`, class: 'n-wires__svg', preserveAspectRatio: 'xMidYMid meet' }, bay);
        el('rect', { x: 6, y: TOP + 12, width: width - 12, height: BOT - TOP - 24, rx: 6, class: 'n-wires__frame' }, svg);
        const layer = el('g', {}, svg);
        const fx = el('g', { class: 'n-wires__fx' }, svg);
        const nodes = el('g', {}, svg);

        const subEl = root.querySelector('.n-wires__sub');
        const baseSub = textRun(subEl).textContent;
        const sayEl = root.querySelector('.n-wires__say');
        let sayTimer = 0;
        const timers = new Set();
        const p = {
            m: spec.start(),
            cut: new Set(),
            powered: spec.powered,
            say(text) {
                if (!text) return;
                textRun(sayEl).textContent = text;
                sayEl.classList.remove('is-fresh');
                void sayEl.offsetWidth;
                sayEl.classList.add('is-fresh');
                clearTimeout(sayTimer);
            },
            later(ms, fn) {
                const id = setTimeout(() => { timers.delete(id); if (!root.isConnected) return; fn(); refresh(); }, ms);
                timers.add(id);
            },
            // A shock from the wire you touched (`always`: that wire shocks on its own), or from a live machine.
            zap(always) { if (always || spec.live(p)) p.zapped = true; },
            // Says what happened, and the shock last. True if it shocked, gloves or not (the sparks still fly).
            report(text) {
                const zapped = !!p.zapped;
                if (p.zapped) {
                    p.zapped = false;
                    if (gloves()) text += ' Sparks spit at your gloves; they take it.';
                    else {
                        root.classList.remove('is-zap');
                        void root.offsetWidth;
                        root.classList.add('is-zap');
                        text += ' Zap! The shock throws your hand back.';
                    }
                }
                p.say(text);
                return zapped;
            },
        };
        const tool = () => (root.querySelector('.n-wires__tool.is-on:not(.n-wires__gloves)') || {}).dataset?.tool || 'hand';
        const gloves = () => !!root.querySelector('.n-wires__gloves.is-on');

        // ── wires ──
        // Who knows the wiring by sight is the card's call (data-known); /tg/: engineers, borgs and drones for airlocks,
        // anyone holding the station blueprints for a machine whose wires aren't shuffled.
        const known = !!root.dataset.known;
        const names = el('g', { class: 'n-wires__names' }, svg);
        const slots = layout(root.dataset.machine, count);
        const W = spec.wires.map(([, job, name, title], i) => {
            const colour = slots.colours[i];
            const at = { i, xt: slotX(slots.top[i]), xb: slotX(slots.bot[i]) };
            const g = el('g', { class: 'n-wire', 'data-wire': job, style: `--wire:${COLOURS[colour]}` }, layer);
            el('title', {}, g).textContent = `${colour}: ${title}`;
            const hit = el('path', { d: wirePath(at), class: 'n-wire__hit' }, g);
            const under = el('path', { d: wirePath(at), class: 'n-wire__under' }, g);
            const core = el('path', { d: wirePath(at), class: 'n-wire__core' }, g);
            const shine = el('path', { d: wirePath(at), class: 'n-wire__shine' }, g);
            const stubs = el('g', { class: 'n-wire__stubs' }, g);
            [[TOP, 1, at.xt], [BOT, -1, at.xb]].forEach(([y, dir, x]) => {
                el('line', { x1: x, y1: y, x2: x, y2: y + dir * STUB, class: 'n-wire__stub-under' }, stubs);
                el('line', { x1: x, y1: y, x2: x, y2: y + dir * STUB, class: 'n-wire__stub' }, stubs);
                el('line', { x1: x, y1: y + dir * STUB, x2: x, y2: y + dir * (STUB + 4), class: 'n-wire__copper', stroke: COPPER }, stubs);
            });
            const top = el('circle', { cx: at.xt, cy: TOP, r: NODE, class: 'n-node', fill: COLOURS[colour], 'data-end': 'top' }, nodes);
            const bot = el('circle', { cx: at.xb, cy: BOT, r: NODE, class: 'n-node', fill: COLOURS[colour], 'data-end': 'bot' }, nodes);
            if (known && name) el('text', { x: at.xb, y: BOT + NODE + 14, class: 'n-wire__name' }, names).textContent = name;
            return { ...at, colour, job, g, hit, under, core, shine, top, bot, paths: [under, core, shine, hit] };
        });

        const setPath = (w, d) => w.paths.forEach(path => path.setAttribute('d', d));
        const show = w => {
            const cut = p.cut.has(w.job);
            w.g.classList.toggle('is-cut', cut);
            w.top.classList.toggle('is-loose', cut);
            w.bot.classList.toggle('is-loose', cut);
        };

        function refresh() {
            const lit = spec.lights(p);
            root.querySelectorAll('.n-wires__light').forEach(light => {
                const tone = lit[light.dataset.light] || '';
                if (light.dataset.tone !== tone) {
                    light.dataset.tone = tone;
                    light.classList.remove('is-flick');
                    void light.offsetWidth;
                    light.classList.add('is-flick');
                }
            });
            const extra = spec.sub(p).filter(Boolean);
            textRun(subEl).textContent = [baseSub, ...extra].join(' · ');
            root.classList.toggle('is-live', spec.live(p));
        }

        // Where along a wire the pointer is, 0 at the top node (a fraction of its length).
        const pointer = e => {
            const pt = svg.createSVGPoint();
            pt.x = e.clientX;
            pt.y = e.clientY;
            return pt.matrixTransform(svg.getScreenCTM().inverse());
        };
        const along = (w, at) => {
            const len = w.core.getTotalLength();
            let best = 0;
            let bestD = Infinity;
            for (let k = 0; k <= 80; k++) {
                const q = w.core.getPointAtLength(len * k / 80);
                const d = (q.x - at.x) ** 2 + (q.y - at.y) ** 2;
                if (d < bestD) { bestD = d; best = k / 80; }
            }
            return Math.min(0.94, Math.max(0.06, best));
        };

        // Snip: the wire parts where you clicked and both halves whip back into their nodes. A live wire holds its ends
        // a moment first while a spark arcs across the gap.
        const rot = (q, o, deg) => {
            const r = deg * Math.PI / 180;
            const dx = q.x - o.x;
            const dy = q.y - o.y;
            return { x: o.x + dx * Math.cos(r) - dy * Math.sin(r), y: o.y + dx * Math.sin(r) + dy * Math.cos(r) };
        };
        function snip(w, f) {
            const len = w.core.getTotalLength();
            const at = w.core.getPointAtLength(len * f);
            const halves = [[wirePath(w), f, { x: w.xt, y: TOP }, 1], [reversed(w), 1 - f, { x: w.xb, y: BOT }, -1]].map(([d, part, pivot, turn]) => {
                const g = el('g', { class: 'n-wire n-wire--half', style: `--wire:${COLOURS[w.colour]}` }, fx);
                const parts = ['n-wire__under', 'n-wire__core', 'n-wire__shine'].map(cls => el('path', { d, class: cls }, g));
                const tip = el('circle', { r: 2.6, fill: COPPER }, g);
                return { g, parts, part, tip, path: parts[1], pivot, turn, end: at };
            });
            p.cut.add(w.job);
            show(w);
            const sparked = act(w, 'cut');

            // No mark where it parts: the snip sound carries that.
            const arc = sparked && [el('polyline', { class: 'n-wires__arc' }, fx), el('polyline', { class: 'n-wires__arc-core' }, fx)];
            if (sparked) spit(at);
            const hold = sparked ? ARC_MS : 0;
            animate(hold + RECEDE_MS, t => {
                const ms = t * (hold + RECEDE_MS);
                const r = ms < hold ? 0 : (ms - hold) / RECEDE_MS;
                // A live wire's ends jerk apart and hold while the arc crackles across; a dead one just goes.
                const gap = hold ? 3 + 11 * easeOut(Math.min(1, ms / hold)) : 3;
                const k = 1 - easeOut(r);
                halves.forEach(h => {
                    const shown = Math.max(STUB, (len * h.part - gap) * k);
                    h.parts.forEach(path => path.setAttribute('stroke-dasharray', `${shown} ${len}`));
                    // The whip: each half swings off to its side as it goes, and is straight again by the time it's home.
                    const deg = h.turn * 9 * Math.sin(Math.PI * r);
                    h.g.setAttribute('transform', `rotate(${deg} ${h.pivot.x} ${h.pivot.y})`);
                    const q = h.path.getPointAtLength(shown);
                    h.tip.setAttribute('cx', q.x);
                    h.tip.setAttribute('cy', q.y);
                    h.end = rot(q, h.pivot, deg);
                });
                if (arc) {
                    const fade = r < 0.45 ? 1 - r / 0.45 : 0;
                    arc.forEach(line => { line.setAttribute('points', jag(halves[0].end, halves[1].end)); line.setAttribute('opacity', fade); });
                }
            }, () => { halves.forEach(h => h.g.remove()); if (arc) arc.forEach(line => line.remove()); });
        }
        // A jagged line from a to b, new every frame so it crackles.
        const jag = (a, b) => {
            const n = 6;
            const span = Math.hypot(b.x - a.x, b.y - a.y);
            const nx = -(b.y - a.y) / (span || 1);
            const ny = (b.x - a.x) / (span || 1);
            const pts = [];
            for (let k = 0; k <= n; k++) {
                const j = k === 0 || k === n ? 0 : (Math.random() - 0.5) * (8 + span * 0.08);
                pts.push(`${a.x + (b.x - a.x) * k / n + nx * j},${a.y + (b.y - a.y) * k / n + ny * j}`);
            }
            return pts.join(' ');
        };
        // A few sparks spit sideways from a cut.
        function spit(at) {
            const flecks = [-1, -1, 1, 1].map((side, n) => {
                const a = (side > 0 ? 0 : Math.PI) + (Math.random() - 0.5) * 1.6;
                return { line: el('line', { class: 'n-wires__fleck' }, fx), dx: Math.cos(a), dy: Math.sin(a), reach: 14 + Math.random() * 14 + n };
            });
            animate(220, t => flecks.forEach(fl => {
                const head = fl.reach * easeOut(t);
                const tail = Math.max(0, head - 6);
                fl.line.setAttribute('x1', at.x + fl.dx * tail); fl.line.setAttribute('y1', at.y + fl.dy * tail);
                fl.line.setAttribute('x2', at.x + fl.dx * head); fl.line.setAttribute('y2', at.y + fl.dy * head);
                fl.line.setAttribute('opacity', 1 - t);
            }), () => flecks.forEach(fl => fl.line.remove()));
        }

        // Mend: the wire springs back into place and rings for a moment.
        function twang(w, amp = 14, at = 0.5, ms = 620) {
            w.g.classList.add('is-ringing');
            animate(ms, t => {
                const bend = amp * Math.exp(-t * 5) * Math.sin(t * Math.PI * 9);
                setPath(w, t < 1 ? wirePath(w, bend, at) : wirePath(w));
            }, () => { setPath(w, wirePath(w)); w.g.classList.remove('is-ringing'); });
        }

        // Pulse: from where the multitool touched (`f`, 0 top to 1 bottom) a spark runs each way to the nodes, at the same
        // speed whatever the wire, and when the last one lands the machine does what that wire does.
        function pulse(w, f, then) {
            const len = w.core.getTotalLength();
            const sparks = [0, 1].map(to => ({ to, dot: el('circle', { r: 5, class: 'n-wires__spark' }, fx) }));
            animate(Math.max(90, PULSE_MS * Math.max(f, 1 - f)), t => sparks.forEach(({ to, dot }) => {
                // Both set off together; the one with less wire to cover gets home first and waits there.
                const leg = Math.abs(to - f);
                const go = Math.min(1, t * Math.max(f, 1 - f) / (leg || 1));
                const q = w.core.getPointAtLength(len * (f + (to - f) * go));
                dot.setAttribute('cx', q.x);
                dot.setAttribute('cy', q.y);
                dot.setAttribute('opacity', go < 1 ? 1 : 0);
            }), () => { sparks.forEach(s => s.dot.remove()); then(); });
        }

        const act = (w, verb) => {
            const said = spec.does[w.job]?.[verb]?.(p) || '';
            const did = { cut: 'You snip', mend: 'You splice', pulse: 'You pulse' }[verb];
            if (verb !== 'mend') p.zap();
            const zapped = p.report(`${did} the ${w.colour} wire.${said ? ' ' + said : ''}`);
            refresh();
            return zapped;
        };

        // ── input ──
        let drag = null;
        svg.addEventListener('pointerdown', e => {
            const target = e.target;
            const w = W.find(x => x.g.contains(target) || x.top === target || x.bot === target);
            if (!w) return;
            e.preventDefault();
            const cut = p.cut.has(w.job);
            if (target.classList.contains('n-node')) {
                if (!cut) return;
                const from = target.dataset.end;
                const origin = from === 'top' ? { x: w.xt, y: TOP } : { x: w.xb, y: BOT };
                const g = el('g', { class: 'n-wire n-wire--drag', style: `--wire:${COLOURS[w.colour]}` }, fx);
                const parts = ['n-wire__under', 'n-wire__core', 'n-wire__shine'].map(cls => el('path', { class: cls }, g));
                drag = { w, from, origin, g, parts, at: origin, on: false, pid: e.pointerId };
                svg.setPointerCapture(e.pointerId);
                drawDrag(pointer(e));
                return;
            }
            if (cut) return;
            const verb = { cutters: 'cut', multitool: 'pulse' }[tool()];
            if (verb === 'cut') { snip(w, along(w, pointer(e))); return; }
            if (verb === 'pulse') { pulse(w, along(w, pointer(e)), () => act(w, 'pulse')); return; }
            twang(w, 7, along(w, pointer(e)), 420);
            p.zap();
            p.report(`You pluck the ${w.colour} wire.`);
        });

        function drawDrag(at) {
            const { origin, w, from } = drag;
            const target = from === 'top' ? { x: w.xb, y: BOT } : { x: w.xt, y: TOP };
            drag.on = Math.hypot(at.x - target.x, at.y - target.y) < NODE * 2.4;
            const end = drag.on ? target : at;
            drag.at = end;
            const d = `M ${origin.x} ${origin.y} L ${end.x} ${end.y}`;
            drag.parts.forEach(path => path.setAttribute('d', d));
            (from === 'top' ? w.bot : w.top).classList.toggle('is-target', drag.on);
        }

        svg.addEventListener('pointermove', e => {
            if (drag && e.pointerId === drag.pid) drawDrag(pointer(e));
        });
        const drop = e => {
            if (!drag || e.pointerId !== drag.pid) return;
            const { w, g, parts, origin, at, on } = drag;
            w.top.classList.remove('is-target');
            w.bot.classList.remove('is-target');
            drag = null;
            if (on) {
                g.remove();
                p.cut.delete(w.job);
                show(w);
                twang(w);
                act(w, 'mend');
                return;
            }
            // Anything but its own other end: the loose end springs back into its node.
            const other = W.find(x => x !== w && [x.top, x.bot].some(n => Math.hypot(+n.getAttribute('cx') - at.x, +n.getAttribute('cy') - at.y) < NODE * 2.4));
            if (other) p.say(`That’s the ${other.colour} wire’s node.`);
            animate(160, t => {
                const k = 1 - t;
                const end = { x: origin.x + (at.x - origin.x) * k, y: origin.y + (at.y - origin.y) * k };
                const d = `M ${origin.x} ${origin.y} L ${end.x} ${end.y}`;
                parts.forEach(path => path.setAttribute('d', d));
            }, () => g.remove());
        };
        svg.addEventListener('pointerup', drop);
        svg.addEventListener('pointercancel', drop);

        root.querySelectorAll('.n-wires__tool').forEach(chip => chip.addEventListener('click', () => {
            if (chip.dataset.tool === 'gloves') { chip.classList.toggle('is-on'); return; }
            root.querySelectorAll('.n-wires__tool:not(.n-wires__gloves)').forEach(c => c.classList.toggle('is-on', c === chip));
            root.dataset.held = chip.dataset.tool;
        }));
        root.dataset.held = tool();

        // A state can start with wires already cut; that takes effect without the fuss.
        // Named by job, not colour: the colours are dealt afresh each round.
        (root.dataset.cut || '').split(',').filter(Boolean).forEach(job => {
            const w = W.find(x => x.job === job);
            if (!w) return;
            p.cut.add(w.job);
            spec.does[w.job]?.cut?.({ ...p, zap() {} });
            show(w);
        });
        W.forEach(show);
        refresh();
    }

    // The cards draw their states whenever they're shown; wire each panel as it appears.
    const done = new WeakSet();
    const scan = () => document.querySelectorAll('.n-wires').forEach(root => {
        if (done.has(root)) return;
        done.add(root);
        wire(root);
    });
    new MutationObserver(scan).observe(document.documentElement, { childList: true, subtree: true });
    document.addEventListener('DOMContentLoaded', scan);
})();

/*
 * SS3D UI bible: the gameplay parts drawn from scratch rather than restyled. The health scanner's blood bag, toxin
 * meter, heart monitor and organ rings, and the radial menu as the bible's specimen draws it (petals on a wheel, not
 * round buttons). Each builder takes plain values, so the kit shows any state of it. In game these are
 * generateVisualContent painters (Painter2D) and a few VisualElements; the shapes below are the ones to draw.
 */
window.GpWidgets = (() => {
    'use strict';

    const SVG = 'http://www.w3.org/2000/svg';
    const el = (tag, cls, text) => {
        const e = document.createElement(tag);
        if (cls) e.className = cls;
        if (text != null) e.textContent = text;
        return e;
    };
    const svg = (tag, attrs, parent) => {
        const e = document.createElementNS(SVG, tag);
        Object.entries(attrs || {}).forEach(([k, v]) => e.setAttribute(k, v));
        if (parent) parent.append(e);
        return e;
    };
    const icon = (name, cls) => window.GpDress.icon(name, cls);
    let uid = 0;

    const polar = (cx, cy, r, deg) => [cx + r * Math.sin(deg * Math.PI / 180), cy - r * Math.cos(deg * Math.PI / 180)];

    // A band between radii r0 and r1, from angle a to b (degrees, clockwise from the top).
    function sector(cx, cy, r0, r1, a, b) {
        const large = b - a > 180 ? 1 : 0;
        const p = (r, d) => polar(cx, cy, r, d).map(v => v.toFixed(2)).join(' ');
        return `M ${p(r1, a)} A ${r1} ${r1} 0 ${large} 1 ${p(r1, b)} L ${p(r0, b)} A ${r0} ${r0} 0 ${large} 0 ${p(r0, a)} Z`;
    }

    function card(cls, iconName, title, tone) {
        const c = el('div', 'gv-card ' + cls);
        if (tone) c.dataset.tone = tone;
        if (title) {
            const head = el('div', 'gv-head');
            head.append(icon(iconName), el('span', '', title));
            c.append(head);
        }
        return c;
    }

    // ── Blood: a bag that empties, its surface rolling; the bleed rate under it ──
    function bloodBag(pct, tone) {
        const id = 'gv-bag-' + (++uid);
        const s = svg('svg', { class: 'gv-bag', viewBox: '0 0 84 128', width: 84, height: 128 });
        const body = 'M16 16 H68 Q76 16 76 24 V92 Q76 104 62 108 L48 112 V120 H36 V112 L22 108 Q8 104 8 92 V24 Q8 16 16 16 Z';
        svg('path', { d: body }, svg('clipPath', { id }, svg('defs', {}, s)));
        svg('path', { d: 'M32 16 V10 Q32 4 42 4 Q52 4 52 10 V16', class: 'gv-bag__hanger' }, s);
        svg('path', { d: body, class: 'gv-bag__body' }, s);
        const inside = svg('g', { 'clip-path': `url(#${id})` }, s);
        const top = 20;
        const bottom = 112;
        const level = bottom - (bottom - top) * Math.max(0, Math.min(100, pct)) / 100;
        const liquid = svg('g', { class: 'gv-bag__liquid', style: `--from:${bottom - level}px` }, inside);
        // Two waves a half period apart; each slides one period and repeats.
        [['gv-bag__wave gv-bag__wave--back', -2], ['gv-bag__wave', 0]].forEach(([cls, lift]) => {
            let d = `M -84 ${level + lift}`;
            for (let x = -84; x < 168; x += 42) d += ` q 10.5 -4 21 0 t 21 0`;
            d += ` V 128 H -84 Z`;
            svg('path', { d, class: cls }, liquid);
        });
        [25, 50, 75].forEach(mark => {
            const y = bottom - (bottom - top) * mark / 100;
            svg('line', { x1: 62, x2: 76, y1: y, y2: y, class: 'gv-bag__tick' + (mark === 50 ? ' gv-bag__tick--line' : '') }, inside);
        });
        svg('rect', { x: 15, y: 24, width: 5, height: 72, rx: 2.5, class: 'gv-bag__shine' }, inside);
        svg('path', { d: body, class: 'gv-bag__rim' }, s);
        return s;
    }

    function blood(pct, tone, bleed) {
        const c = card('gv-blood', 'blood', 'Blood', tone);
        const stage = el('div', 'gv-blood__stage');
        stage.append(bloodBag(pct, tone), el('b', 'gv-blood__value', Math.round(pct) + '%'));
        c.append(stage);
        const bleeding = bleed && !/none/i.test(bleed);
        const row = el('div', 'gv-bleed' + (bleeding ? ' gv-bleed--on' : ''));
        if (bleeding) {
            const drops = el('span', 'gv-drops');
            [0, 1, 2].forEach(i => {
                const d = icon('drop');
                d.style.setProperty('--i', i);
                drops.append(d);
            });
            row.append(drops, el('span', '', bleed.toLowerCase().replace('/min', ' /min')));
        } else row.append(icon('check'), el('span', '', 'No bleed'));
        c.append(row);
        return c;
    }

    // ── Toxin: a three-quarter ring of segments, lit up to the level, each coloured by where it sits ──
    function toxinRing(pct) {
        const s = svg('svg', { class: 'gv-ring', viewBox: '0 0 108 108', width: 108, height: 108 });
        const count = 20;
        const span = 270 / count;
        const lit = pct <= 0 ? 0 : Math.max(1, Math.round(pct / 100 * count));
        for (let i = 0; i < count; i++) {
            const a = 225 + i * span;
            const zone = (i + 0.5) / count < 0.15 ? 'ok' : (i + 0.5) / count < 0.75 ? 'warn' : 'danger';
            svg('path', {
                d: sector(54, 54, 40, 51, a + 1.4, a + span - 1.4),
                class: `gv-ring__seg gv-ring__seg--${zone}` + (i < lit ? ' is-lit' : ''), style: `--i:${i}`,
            }, s);
        }
        return s;
    }

    function toxin(pct) {
        const tone = pct >= 75 ? 'danger' : pct >= 15 ? 'warn' : 'ok';
        const c = card('gv-toxin', 'biohazard', 'Toxin', tone);
        const stage = el('div', 'gv-toxin__stage');
        const center = el('div', 'gv-toxin__center');
        center.append(icon('biohazard'), el('b', '', Math.round(pct) + '%'));
        stage.append(toxinRing(pct), center);
        c.append(stage);
        return c;
    }

    // ── Heart: a monitor with a fine grid; a bright head runs along the trace and leaves it glowing ──
    function beat(kind, w, h) {
        const mid = h * 0.6;
        if (kind === 'flat') return `M 0 ${mid} H ${w}`;
        // P, QRS and T of one beat, as [x in beat widths, y in amplitudes] from the baseline.
        const shape = [[0.1, 0], [0.16, -0.1], [0.22, 0], [0.3, 0], [0.34, 0.14], [0.39, -1], [0.45, 0.34], [0.49, 0],
            [0.6, -0.06], [0.68, -0.24], [0.77, 0], [1, 0]];
        const beats = kind === 'weak' ? [[0, 0.95, 0.44], [0.95, 1.35, 0.3], [2.3, 0.9, 0.5], [3.2, 0.8, 0.36]]
            : [[0, 1, 1], [1, 1, 1], [2, 1, 1], [3, 1, 1]];
        const unit = w / 4;
        const amp = h * 0.48;
        let d = `M 0 ${mid}`;
        beats.forEach(([at, len, a]) => shape.forEach(([x, y]) => {
            d += ` L ${((at + x * len) * unit).toFixed(1)} ${(mid + y * a * amp).toFixed(1)}`;
        }));
        return d;
    }

    function heartMonitor(kind, w = 262, h = 74) {
        const id = 'gv-grid-' + (++uid);
        const s = svg('svg', { class: 'gv-ecg__screen', viewBox: `0 0 ${w} ${h}`, width: w, height: h });
        const pattern = svg('pattern', { id, width: 12, height: 12, patternUnits: 'userSpaceOnUse' }, svg('defs', {}, s));
        svg('path', { d: 'M 12 0 H 0 V 12', class: 'gv-ecg__grid' }, pattern);
        svg('rect', { x: 0, y: 0, width: w, height: h, fill: `url(#${id})` }, s);
        const d = beat(kind, w, h);
        svg('path', { d, class: 'gv-ecg__trace', pathLength: 1000 }, s);
        svg('path', { d, class: 'gv-ecg__glow', pathLength: 1000 }, s);
        const head = svg('circle', { r: 3, class: 'gv-ecg__head' }, s);
        head.style.offsetPath = `path('${d}')`;
        return s;
    }

    function heart(rhythm, tone, spo2, spo2Tone) {
        const kind = /steady|normal/i.test(rhythm) ? 'steady' : /weak|irregular|fast/i.test(rhythm) ? 'weak' : 'flat';
        const c = card('gv-ecg gv-ecg--' + kind, null, null, tone);
        const head = el('div', 'gv-ecg__head-row');
        const name = el('span', 'gv-ecg__rhythm');
        name.append(icon('heartSolid', 'gv-beat'), el('b', '', rhythm.charAt(0) + rhythm.slice(1).toLowerCase()));
        const o2 = el('span', 'gv-ecg__spo2');
        o2.dataset.tone = spo2Tone || tone;
        o2.append(icon('lungs'), el('small', '', 'SpO₂'), el('b', '', spo2));
        head.append(name, o2);
        c.append(head, heartMonitor(kind));
        return c;
    }

    // ── Organs: a ring per organ, its fill the function left ──
    function organ(name, iconName, pct, tone) {
        const o = el('div', 'gv-organ');
        o.dataset.tone = tone;
        o.title = name;
        const stage = el('div', 'gv-organ__stage');
        const s = svg('svg', { viewBox: '0 0 44 44', width: 44, height: 44 });
        svg('circle', { cx: 22, cy: 22, r: 19, class: 'gv-organ__track' }, s);
        svg('circle', { cx: 22, cy: 22, r: 19, class: 'gv-organ__fill', pathLength: 100, style: `--to:${pct}`, 'stroke-dasharray': `${pct} 100` }, s);
        stage.append(s, icon(iconName));
        o.append(stage, el('b', '', Math.round(pct) + '%'), el('small', '', name));
        return o;
    }

    // ── The scanner's monitor, rebuilt around the doll from the values the shipped labels carry ──
    const TONE = { '127,191,107': 'ok', '230,173,83': 'warn', '194,91,91': 'danger' };
    function toneOf(node, fallback = 'ok') {
        const m = /(\d+),\s*(\d+),\s*(\d+)/.exec((node && node.dataset.iColor) || '');
        return (m && TONE[`${m[1]},${m[2]},${m[3]}`]) || fallback;
    }

    const ORGAN_ICON = { Brain: 'brain', Heart: 'heartOrgan', 'Lung L': 'lungs', 'Lung R': 'lungs', Liver: 'liver' };

    function monitor(host) {
        const named = n => host.querySelector(`[data-name="${n}"]`);
        const read = n => {
            const node = named(n);
            return node ? node.textContent.trim() : '';
        };
        const num = t => parseFloat(String(t).replace(/[^\d.]/g, '')) || 0;
        const centre = host.querySelector('.health-scan-column--centre');
        if (!centre) return;
        const organs = [['Brain', read('brain-value'), toneOf(named('brain-value'))]];
        host.querySelectorAll('.health-scan-organ-row').forEach(row => {
            const label = row.querySelector('.health-scan-organ-row__label');
            const value = row.querySelector('.health-scan-organ-row__value');
            if (label && value) organs.push([label.textContent.trim(), value.textContent.trim(), toneOf(value)]);
        });

        const grid = el('div', 'gv');
        const body = el('div', 'gv-body');
        body.append(centre);
        const side = el('div', 'gv-side');
        const top = el('div', 'gv-row');
        top.append(toxin(num(read('toxin-value'))), heart(read('rhythm-value'), toneOf(named('rhythm-value')), read('spo2-value'), toneOf(named('spo2-value'))));
        const set = card('gv-organs', 'heartOrgan', 'Organs');
        const row = el('div', 'gv-organs__row');
        organs.forEach(([name, value, tone], i) => {
            const o = organ(name, ORGAN_ICON[name] || 'heartOrgan', num(value), tone);
            o.style.setProperty('--i', i);
            row.append(o);
        });
        set.append(row);
        side.append(top, set);
        grid.append(blood(num(read('blood-value')), toneOf(named('blood-value')), read('bleed-value')), body, side);
        host.replaceChildren(grid);
    }

    // ── Radial menu: the #radial specimen (disc, see-through hub with the item, wedge, icon over name) ──
    // A copy of components.css .radial-interaction-menu and bible.js buildRadial, under classes the shipped
    // stylesheets don't reach: change both together. It takes any number of verbs; the specimen shows three.
    const SIZE = 290;
    const HUB = 54.5;
    const ORBIT = SIZE * 0.345;

    function radialMenu(verbs, active, hubImage) {
        const m = el('div', 'gr-menu');
        const c = SIZE / 2;
        const n = verbs.length;
        const spread = Math.min(360 / n, 60);
        const disc = el('div', 'gr-disc');
        const wedge = svg('svg', { class: 'gr-wedge', viewBox: `0 0 ${SIZE} ${SIZE}`, width: SIZE, height: SIZE });
        // The wedge starts 1 px under the hole's edge, like the disc's band, so no seam shows between them.
        svg('path', { d: sector(c, c, HUB - 1, c, -spread / 2, spread / 2) }, wedge);
        m.append(disc, wedge);

        if (hubImage) {
            const hub = el('div', 'gr-hub');
            const item = el('i', 'gr-hub__item');
            item.style.backgroundImage = `url("${hubImage}")`;
            hub.append(item);
            m.append(hub);
        }

        verbs.forEach((v, i) => {
            const [x, y] = polar(c, c, ORBIT, i * 360 / n);
            const p = el('div', 'gr-petal');
            p.style.left = x + 'px';
            p.style.top = y + 'px';
            const glyph = el('i', 'gp-icon gr-petal__icon');
            glyph.style.webkitMaskImage = glyph.style.maskImage = v.mask;
            p.append(glyph, el('span', 'gr-petal__label', v.label));
            m.append(p);
        });
        m.dataset.count = n;
        if (active >= 0) point(m, active);
        wire(m);
        return m;
    }

    function point(m, index) {
        const wedge = m.querySelector('.gr-wedge');
        const target = index * 360 / Number(m.dataset.count);
        const from = Number(wedge.dataset.angle || target);
        const turn = from + ((target - from) % 360 + 540) % 360 - 180;
        wedge.dataset.angle = turn;
        wedge.style.rotate = turn + 'deg';
        wedge.classList.add('is-on');
    }

    // The wedge follows the pointer round the wheel, as in game.
    function wire(m) {
        m.addEventListener('pointermove', e => {
            const r = m.getBoundingClientRect();
            const dx = e.clientX - (r.left + r.width / 2);
            const dy = e.clientY - (r.top + r.height / 2);
            if (Math.hypot(dx, dy) < r.width * 0.19) return; // over the hub
            const n = Number(m.dataset.count);
            const angle = (Math.atan2(dx, -dy) * 180 / Math.PI + 360) % 360;
            point(m, Math.round(angle / (360 / n)) % n);
        });
    }

    // The shipped radial's tree becomes the wheel: its petals give the verbs, icons and the hovered one.
    function radial(root) {
        const menu = root.querySelector('.radial-interaction-menu');
        if (!menu || menu.querySelector('.gr-menu')) return;
        const petals = [...menu.querySelectorAll('.radial-interaction-petal')];
        let active = -1;
        const verbs = petals.map((p, i) => {
            if (p.classList.contains('is-hover')) active = i;
            const pic = p.querySelector('.radial-interaction-petal__icon .u-pic');
            const label = p.querySelector('.radial-interaction-petal__label');
            return {
                label: label ? label.textContent.trim() : '',
                mask: pic ? pic.style.maskImage || pic.style.backgroundImage : 'none',
            };
        });
        const wheel = radialMenu(verbs, active, 'renders/gameplay/crowbar-clone--66b23b2e.png');
        // The shipped menu is 240 px; the specimen's wheel is 290, on the same centre.
        const left = parseFloat(menu.style.left) || 0;
        const top = parseFloat(menu.style.top) || 0;
        Object.assign(menu.style, { left: left + 120 - SIZE / 2 + 'px', top: top + 120 - SIZE / 2 + 'px', width: SIZE + 'px', height: SIZE + 'px' });
        menu.replaceChildren(wheel);
    }

    return { blood, toxin, heart, organ, monitor, radialMenu, radial, wire, point };
})();

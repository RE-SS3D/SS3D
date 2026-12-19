/*
 * SS3D UI bible: builders and demo behaviour.
 * This stands in for the C# views (slot templates, panel anchoring, radial pointing). Nothing here ports as code;
 * the structure it builds is what the UXML should match, and the "uxml" button prints that structure.
 */
(() => {
    'use strict';

    // ── Asset paths ────────────────────────────────────────────────────────
    const REPO = '../../../../';
    const DIRS = {
        Inventory: 'Assets/Art/Icons/Inventory/',
        Rendered: 'Assets/Art/Icons/Rendered/',
        Interactions: 'Assets/Art/Graphics/UI/Interactions/InteractionIcons/',
        Heroicons: 'Assets/Art/Icons/Heroicons/',
        Chrome: 'Assets/Art/Graphics/UI/Chrome/',
        Harm: 'Assets/Art/Graphics/UI/Harm/',
        UI: 'Assets/Art/Graphics/UI/',
        MapEditor: 'Assets/Art/Icons/map-editor/',
        External: 'Assets/Art/Icons/External/',
        Wallpapers: 'Assets/Art/Textures/UI/Wallpapers/',
        Logos: 'Assets/Art/Textures/UI/Logos/',
        Renders: 'Assets/Art/Textures/UI/Renders/',
        Banners: 'Assets/Art/Textures/Lobby/Banners/',
        Styles: 'Assets/Art/Icons/Lobby/Styles/',
        Jobs: 'Assets/Art/Icons/Lobby/Jobs/',
    };
    // A key names a PNG unless it gives its own extension (the map editor's icons are SVGs).
    const assetPath = key => {
        const i = key.indexOf('/');
        const rest = key.slice(i + 1);
        return DIRS[key.slice(0, i)] + rest + (/\.\w+$/.test(rest) ? '' : '.png');
    };
    const cssUrl = key => `url("${REPO}${encodeURI(assetPath(key))}")`;

    // ── Tiny element helper ────────────────────────────────────────────────
    function h(tag, cls, opts) {
        const e = document.createElement(tag);
        if (cls) e.className = cls;
        if (opts) {
            if (opts.text != null) e.textContent = opts.text;
            if (opts.icon) setIcon(e, opts.icon);
            if (opts.style) Object.assign(e.style, opts.style);
        }
        return e;
    }

    function setIcon(el, key) {
        el.classList.add('sprite');
        el.style.backgroundImage = cssUrl(key);
        el.dataset.iconKey = key;
    }

    const $ = (sel, root = document) => root.querySelector(sel);
    const $$ = (sel, root = document) => Array.from(root.querySelectorAll(sel));

    const store = {
        get(k) { try { return JSON.parse(localStorage.getItem('ss3d-ui-bible:' + k)); } catch { return null; } },
        set(k, v) { try { localStorage.setItem('ss3d-ui-bible:' + k, JSON.stringify(v)); } catch { /* private mode */ } },
    };

    const toastEl = $('#toast');
    let toastTimer = 0;
    function toast(msg) {
        toastEl.textContent = msg;
        toastEl.classList.add('is-shown');
        clearTimeout(toastTimer);
        toastTimer = setTimeout(() => toastEl.classList.remove('is-shown'), 1600);
    }

    async function copy(text, label) {
        try {
            await navigator.clipboard.writeText(text);
            toast(label || 'copied');
        } catch {
            window.prompt('Copy:', text);
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    // Inventory slot
    // data-slot="Rendered/Radio | active | L | glyph | frame | sm | wide | frameless"
    // The first token is the sprite: Rendered/* draws as an item, anything else as a placeholder unless `glyph`
    // says it stands in for an item render.
    // ══════════════════════════════════════════════════════════════════════
    const SLOT_MODS = new Set(['active', 'frame', 'frameless', 'sm', 'wide']);

    function parseSlot(str) {
        const o = { mods: [] };
        str.split('|').map(s => s.trim()).filter(Boolean).forEach((t, i) => {
            if (i === 0 && t.includes('/')) {
                o.icon = t;
                o.kind = t.startsWith('Rendered/') ? 'item' : 'placeholder';
                return;
            }
            if (SLOT_MODS.has(t)) o.mods.push(t);
            else if (t === 'glyph' || t === 'item' || t === 'placeholder') o.kind = t;
            else if (t === 'L') o.hand = 'left';
            else if (t === 'R') o.hand = 'right';
        });
        return o;
    }

    function buildSlot(o) {
        const root = h('div', 'inventory-slot' + (o.icon && o.kind === 'item' ? ' inventory-slot--filled' : ''));
        o.mods.forEach(m => root.classList.add('inventory-slot--' + m));
        const well = h('div', 'inventory-slot__well');
        root.append(well);
        if (o.icon) {
            const kindCls = o.kind === 'glyph' ? ' inventory-slot__icon--glyph'
                : o.kind === 'placeholder' ? ' inventory-slot__icon--placeholder' : '';
            well.append(h('div', 'inventory-slot__icon' + kindCls, { icon: o.icon }));
        }
        if (o.hand) well.append(h('div', `inventory-slot__hand-mark inventory-slot__hand-mark--${o.hand}`, { text: o.hand === 'left' ? 'L' : 'R' }));
        return root;
    }

    function expandSlots(scope = document) {
        $$('[data-slot]', scope).forEach(el => {
            const s = buildSlot(parseSlot(el.dataset.slot));
            el.classList.forEach(c => s.classList.add(c));
            if (el.id) s.id = el.id;
            el.replaceWith(s);
        });
    }

    // ══════════════════════════════════════════════════════════════════════
    // Storage panel
    // data-items="Rendered/Pen; Rendered/ToolboxNote id=inner; ; …"   (id= names a cell other panels anchor to)
    // ══════════════════════════════════════════════════════════════════════
    function buildCell(spec) {
        const t = spec.trim().split(/\s+/).filter(Boolean);
        const c = h('div', 'storage-slot');
        t.forEach(f => {
            if (f.startsWith('id=')) c.id = f.slice(3);
            else if (f.includes('/')) c.append(h('div', 'storage-slot__icon', { icon: f }));
        });
        if (!$('.storage-slot__icon', c)) c.classList.add('storage-slot--empty');
        return c;
    }

    function buildStorage(el) {
        const cols = Number(el.dataset.cols || 4);
        const items = (el.dataset.items || '').split(';');
        const p = h('div', 'storage-panel' + (el.dataset.anchor ? ' anchored' : ''));
        p.dataset.panel = el.dataset.storage;
        if (el.dataset.anchor) p.dataset.anchor = el.dataset.anchor;

        const grid = h('div', 'storage-panel__grid');
        const rows = Math.ceil(items.length / cols);
        for (let r = 0; r < rows; r++) {
            const row = h('div', 'storage-panel__row');
            for (let c = 0; c < cols; c++) row.append(buildCell(items[r * cols + c] || ''));
            grid.append(row);
        }
        p.append(grid, h('div', 'storage-panel__tether'));
        el.replaceWith(p);
    }

    // ── Anchoring: place a panel above its source, caret on the source's centre ──
    // Measures through a 100 px probe so it holds under CSS zoom and transform: scale alike.
    function probe(root) {
        let p = root.querySelector(':scope > .k-probe');
        if (!p) {
            p = document.createElement('div');
            p.className = 'k-probe';
            p.style.cssText = 'position:absolute;left:0;top:0;width:100px;height:1px;visibility:hidden;pointer-events:none';
            root.prepend(p);
        }
        return p;
    }

    function local(el, root) {
        const pr = probe(root).getBoundingClientRect();
        const k = pr.width / 100;
        const r = el.getBoundingClientRect();
        return { x: (r.left - pr.left) / k, y: (r.top - pr.top) / k, w: r.width / k, h: r.height / k, k };
    }

    // Two passes: a panel anchored inside another panel needs its parent placed first, whatever the DOM order.
    function anchorAll(root) {
        anchorPass(root);
        anchorPass(root);
    }

    function anchorPass(root) {
        $$('.storage-panel[data-anchor]', root).forEach(panel => {
            const src = $(panel.dataset.anchor, root);
            if (!src || panel.offsetParent === null || src.offsetParent === null) return;
            const s = local(src, root);
            const pw = local(panel, root);
            const rootW = root.getBoundingClientRect().width / s.k;
            // A source inside another panel: clear that whole panel, keep the caret on the cell.
            const host = src.closest('.storage-panel');
            const top = host ? local(host, root).y : s.y;
            let left = s.x + s.w / 2 - pw.w / 2;
            left = Math.max(6, Math.min(left, rootW - pw.w - 6));
            // A panel dragged off its place stays where it was put; its tether still ends on the slot.
            if (panel.dataset.moved !== '1') {
                panel.style.left = left + 'px';
                panel.style.top = (top - pw.h - 18) + 'px';
            }
            const at = local(panel, root);
            drawTether(panel, s.x + s.w / 2 - at.x, s.y + 2 - at.y);
        });
        // A held item menu: centred on its hand, the band 12 px over it. Its own size from offset*, which its pop-in
        // scale doesn't change (C#: the same sums on the hand's worldBound).
        $$('.held-item-menu[data-anchor]', root).forEach(menu => {
            const src = $(menu.dataset.anchor, root);
            if (!src || menu.offsetParent === null || src.offsetParent === null) return;
            const s = local(src, root);
            menu.style.left = (s.x + s.w / 2 - menu.offsetWidth / 2) + 'px';
            menu.style.top = (s.y - 12 - $('.held-item-menu__band', menu).offsetHeight) + 'px';
        });
    }

    // The tether's triangle (GpTether, gameplay/new.js) to a point in the panel's box, 2 px into the slot's top edge. The
    // tether is the panel's child, so its box is measured from inside the border.
    function drawTether(panel, ax, ay) {
        const t = $(':scope > .storage-panel__tether', panel);
        if (!t) return;
        const g = window.GpTether(panel.offsetWidth, panel.offsetHeight, ax, ay);
        t.style.display = g ? '' : 'none';
        if (!g) return;
        const cs = getComputedStyle(panel);
        Object.assign(t.style, {
            left: g.left - parseFloat(cs.borderLeftWidth) + 'px', top: g.top - parseFloat(cs.borderTopWidth) + 'px',
            width: g.width + 'px', height: g.height + 'px',
        });
        t.style.setProperty('--tether', g.poly);
    }

    // An element in a hidden tab has no boxes, so nothing in it can be measured or placed yet.
    const shown = el => el.getClientRects().length > 0;
    const anchorRoots = () => $$('.anchor-root');
    const reanchor = () => {
        $$('[data-cmp]').forEach(fitSide);
        $$('.spec').forEach(fitSpec);
        $$('.stage').filter(shown).forEach(fitStage);
        anchorRoots().forEach(anchorAll);
        // A specimen panel on its own points down from its middle, as an anchored one in place does (the gameplay cards'
        // panels carry their own).
        $$('.storage-panel[data-panel]:not([data-anchor])').filter(shown).forEach(p => drawTether(p, p.offsetWidth / 2, p.offsetHeight + 14));
        $$('[data-cmp]').forEach(placeRef);
        if ($('#kit.is-active')) $$('.kit-stage').forEach(st => st.classList.toggle('is-wide', st.firstChild.offsetWidth > st.clientWidth));
        const parts = $('#parts-table');
        if (parts && shown(parts)) refreshParts(parts);
    };

    // A specimen wider than its card zooms out until it fits (side by side does its own fitting).
    function fitSpec(spec) {
        const stage = $('.spec__stage', spec);
        if (!stage || !shown(stage) || (spec._cmp && spec._cmp.mode === 'side')) return;
        spec.style.removeProperty('--spec-zoom');
        let zoom = parseFloat(getComputedStyle(spec).getPropertyValue('--spec-zoom')) || 1;
        for (let i = 0; i < 3 && stage.scrollWidth > stage.clientWidth + 1 && zoom > 0.6; i++) {
            zoom = Math.max(0.6, zoom * stage.clientWidth / stage.scrollWidth * 0.98);
            spec.style.setProperty('--spec-zoom', zoom.toFixed(3));
        }
    }

    // Clicking a container toggles its panel (a stand-in for the radial's Open); closing a panel closes the chain above it.
    function wireContainers(root) {
        root.addEventListener('click', e => {
            const src = e.target.closest('.inventory-slot, .storage-slot');
            const panel = src && $$('.storage-panel[data-anchor]', root).find(p => $(p.dataset.anchor, root) === src);
            if (panel) setPanel(root, panel, panel.classList.contains('is-hidden'));
        });
        // Dragging a panel moves it off its place: by its header, or with none (this one is the compact panel) by its rim
        // or an empty cell, since a cell with an item drags the item. Its tether keeps its point on the slot and stretches;
        // a panel opened from inside it follows.
        root.addEventListener('pointerdown', e => {
            const panel = e.target.closest('.storage-panel[data-anchor]');
            if (!panel || e.button !== 0 || e.target.closest('.storage-slot:not(.storage-slot--empty)')) return;
            const k = local(panel, root).k;
            const from = { x: e.clientX, y: e.clientY, left: parseFloat(panel.style.left) || 0, top: parseFloat(panel.style.top) || 0 };
            const move = m => {
                panel.dataset.moved = '1';
                panel.style.left = from.left + (m.clientX - from.x) / k + 'px';
                panel.style.top = from.top + (m.clientY - from.y) / k + 'px';
                anchorAll(root);
            };
            const stop = () => {
                panel.removeEventListener('pointermove', move);
                panel.removeEventListener('pointerup', stop);
                panel.removeEventListener('pointercancel', stop);
            };
            panel.setPointerCapture(e.pointerId);
            panel.addEventListener('pointermove', move);
            panel.addEventListener('pointerup', stop);
            panel.addEventListener('pointercancel', stop);
            e.preventDefault();
        });
    }

    function setPanel(root, panel, open) {
        panel.classList.toggle('is-hidden', !open);
        if (open) panel.dataset.moved = ''; // reopened in its place
        if (!open) {
            // Close anything opened from inside this panel.
            $$('.storage-panel[data-anchor]', root).forEach(child => {
                const s = $(child.dataset.anchor, root);
                if (s && panel.contains(s) && !child.classList.contains('is-hidden')) setPanel(root, child, false);
            });
        }
        anchorAll(root);
    }

    // ══════════════════════════════════════════════════════════════════════
    // Equipment grid, paperdoll, pile picker, radial
    // ══════════════════════════════════════════════════════════════════════
    // Both references draw every equipment glyph at the same dim alpha, and the pocket with no frame.
    const EQUIPMENT = [
        ['Inventory/BeepBack', 'Inventory/BeepHead', 'Inventory/BeepPocket|frameless'],
        ['Inventory/Eyes', 'Inventory/Face', 'Inventory/Ears'],
        ['Inventory/Shirt', 'Inventory/Suit', 'Inventory/Hands'],
        ['UI/Card', 'Inventory/Feet', 'Inventory/Waist'],
    ];

    // A slot spec without its sprite: what `data-empty` builders draw. A frameless slot (the pocket) is nothing but its
    // glyph, so it keeps it.
    const bare = spec => spec.includes('frameless') ? spec : spec.split('|').filter(t => !t.includes('/')).join('|');

    function buildEquipment(el) {
        const empty = 'empty' in el.dataset;
        const g = h('div', 'equipment-grid');
        EQUIPMENT.forEach(row => {
            const r = h('div', 'equipment-grid__row');
            row.forEach(s => r.append(buildSlot(parseSlot((empty ? bare(s) : s) + '|frame'))));
            g.append(r);
        });
        el.replaceWith(g);
    }

    // Slots by body part, seen from the front: their right hand (R) on your left. Positions live in components.css
    // (.character-paperdoll__slot--<part>).
    const PAPERDOLL = [
        ['eyes', 'Inventory/Eyes'],
        ['head', 'Inventory/BeepHead'],
        ['mask', 'Inventory/Face'],
        ['ears', 'Inventory/Ears'],
        ['uniform', 'Inventory/Shirt'],
        ['suit', 'Inventory/Suit'],
        ['pocket', 'Inventory/BeepPocket|frameless'],
        ['hand-right', 'Rendered/Pen|R'],
        ['belt', 'Inventory/Waist'],
        ['hand-left', 'Inventory/HandLeft|L'],
        ['gloves', 'Inventory/Hands'],
        ['id', 'UI/Card'],
        ['back', 'Inventory/BeepBack'],
        ['shoes', 'Inventory/Feet'],
    ];

    function buildPaperdoll(el) {
        const empty = 'empty' in el.dataset;
        const sheet = h('div', 'character-paperdoll');
        if (!empty) sheet.append(h('div', 'character-paperdoll__silhouette sprite'));
        PAPERDOLL.forEach(([part, spec]) => {
            const slot = buildSlot(parseSlot((empty ? bare(spec) : spec) + '|frame|sm'));
            slot.classList.add('character-paperdoll__slot--' + part);
            sheet.append(slot);
        });
        el.replaceWith(sheet);
    }

    // The reference pile is nine soda cans. There is no can render, so the CD stands in for it here and in storage.
    const CAN = 'Rendered/CD';

    function buildPile(el) {
        const empty = 'empty' in el.dataset;
        const p = h('div', 'pile-picker');
        for (let r = 0; r < 3; r++) {
            const row = h('div', 'pile-picker__row');
            for (let c = 0; c < 3; c++) {
                const cell = h('div', 'pile-picker__cell');
                if (!empty) cell.append(h('div', 'pile-picker__shadow', { icon: CAN }), h('div', 'pile-picker__icon', { icon: CAN }));
                row.append(cell);
            }
            p.append(row);
        }
        el.replaceWith(p);
    }

    // The reference's verbs. dir: 0 = up, then clockwise in 60° steps (six directions).
    const RADIAL_STEP = 60;
    const RADIAL = [
        // size: the icon box that makes each sprite's drawing look ~24 px (they fill 0.79-0.86 of their box).
        { dir: 0, icon: 'Interactions/Open', label: 'Open', size: 28 },
        { dir: 1, icon: 'Interactions/Power', label: 'Turn on', size: 28 },
        { dir: 2, icon: 'Heroicons/Outline/Logout', label: 'Enter', mirrored: true, size: 30 },
    ];

    // The wedge: a band `spread` degrees wide from the hub's edge (hubR) to the rim,
    // pointing up. The same two arcs fill it with Painter2D in Unity (see components.css).
    const SVG_NS = 'http://www.w3.org/2000/svg';

    function radialWedge(size, hubR, spread = RADIAL_STEP) {
        const c = size / 2;
        const half = spread / 2 * Math.PI / 180;
        const pt = (r, side) => `${(c + r * Math.sin(side * half)).toFixed(2)} ${(c - r * Math.cos(side * half)).toFixed(2)}`;
        const svg = document.createElementNS(SVG_NS, 'svg');
        svg.setAttribute('class', 'radial-interaction-menu__wedge');
        svg.setAttribute('viewBox', `0 0 ${size} ${size}`);
        const path = document.createElementNS(SVG_NS, 'path');
        path.setAttribute('d', `M ${pt(hubR, -1)} L ${pt(c, -1)} A ${c} ${c} 0 0 1 ${pt(c, 1)} L ${pt(hubR, 1)} A ${hubR} ${hubR} 0 0 0 ${pt(hubR, -1)} Z`);
        svg.append(path);
        return svg;
    }

    function buildRadial(el) {
        const m = h('div', 'radial-interaction-menu');
        m.append(h('div', 'radial-interaction-menu__disc'));
        const cs = getComputedStyle(document.documentElement);
        // The wedge starts 1 px under the hub's edge, like the disc's band, so no seam shows between them.
        const wedge = radialWedge(parseFloat(cs.getPropertyValue('--ui-radial-size')), parseFloat(cs.getPropertyValue('--ui-radial-hub-size')) / 2 - 1);
        m.append(wedge);
        const hub = h('div', 'radial-interaction-menu__hub');
        const empty = 'empty' in el.dataset;
        if (!empty) hub.append(h('div', 'radial-interaction-menu__hub-item', { icon: 'Rendered/Radio' }));
        m.append(hub);
        if (!empty) RADIAL.forEach(o => {
            const a = o.dir * RADIAL_STEP * Math.PI / 180;
            const p = h('div', 'radial-interaction-petal',
                { style: { left: (50 + Math.sin(a) * 34.5) + '%', top: (50 - Math.cos(a) * 34.5) + '%' } });
            const icon = h('div', 'radial-interaction-petal__icon' + (o.mirrored ? ' radial-interaction-petal__icon--mirrored' : ''), { icon: o.icon });
            // Keep a 32 px slot whatever the icon's size, so labels line up.
            if (o.size) Object.assign(icon.style, { width: o.size + 'px', height: o.size + 'px', margin: (32 - o.size) / 2 + 'px' });
            p.append(icon);
            p.append(h('div', 'radial-interaction-petal__label', { text: o.label }));
            m.append(p);
        });

        let cur = 0;
        const point = deg => {
            const d = ((deg - cur) % 360 + 540) % 360 - 180;
            cur += d;
            wedge.style.rotate = cur + 'deg';
        };
        const enabled = RADIAL.map(o => o.dir * RADIAL_STEP);
        m.addEventListener('pointermove', e => {
            const r = m.getBoundingClientRect();
            const dx = e.clientX - (r.left + r.width / 2);
            const dy = e.clientY - (r.top + r.height / 2);
            if (Math.hypot(dx, dy) < r.width * 0.19) return; // over the hub
            const ang = (Math.atan2(dx, -dy) * 180 / Math.PI + 360) % 360;
            const best = enabled.reduce((b, d) => {
                const diff = Math.abs(((ang - d) % 360 + 540) % 360 - 180);
                return diff < b.diff ? { d, diff } : b;
            }, { d: enabled[0], diff: 999 });
            if (best.diff <= 30) point(best.d);
        });
        const start = RADIAL.find(o => o.label === el.dataset.point);
        if (start) point(start.dir * RADIAL_STEP);
        el.replaceWith(m);
    }

    // ── Held item menu: the radial's band, wedge and petals unrolled into a row over the active hand ──
    // The verbs of what each specimen hand holds: the item's own, then Drop. The radio is the radial's hub item; a
    // pen's only use in hand is clicking its point in or out.
    const HELD = {
        'held-left': [['Interactions/Power', 'Turn on'], ['Interactions/Configure', 'Channel'], ['Interactions/Listen', 'Speaker'], ['Interactions/Discard', 'Drop']],
        'held-right': [['Interactions/Retract', 'Click'], ['Interactions/Discard', 'Drop']],
    };

    function heldMenu(verbs, anchor) {
        const m = h('div', 'held-item-menu');
        m.dataset.anchor = anchor;
        const band = h('div', 'held-item-menu__band');
        band.append(h('div', 'held-item-menu__slice'));
        verbs.forEach(([icon, label]) => {
            const v = h('div', 'held-item-menu__verb');
            v.append(h('div', 'held-item-menu__icon', { icon }), h('div', 'held-item-menu__label', { text: label }));
            band.append(v);
        });
        m.append(band, h('div', 'held-item-menu__caret'));
        return m;
    }

    // Over the active hand; clicking the other hand makes it active (wireHands) and opens its item's menu instead.
    function buildHeld(el) {
        const root = el.closest('.anchor-root');
        const open = id => {
            const m = heldMenu(HELD[id], '#' + id);
            const old = $('.held-item-menu', root);
            if (old) old.replaceWith(m);
            else el.replaceWith(m);
            anchorAll(root);
        };
        open(el.dataset.hand);
        root.addEventListener('click', e => {
            const hand = e.target.closest('[data-hands] > .inventory-slot');
            if (hand && HELD[hand.id] && !hand.classList.contains('inventory-slot--active')) open(hand.id);
        });
    }

    // The slice follows the pointer along any held item menu on the page, the gameplay cards' too, and goes when the
    // pointer leaves the band. Coming back, it appears on the verb instead of sliding from the last one.
    function wireHeldMenus() {
        document.addEventListener('pointerover', e => {
            const verb = e.target.closest('.held-item-menu__verb');
            if (!verb) return;
            const band = verb.parentElement;
            const slice = $('.held-item-menu__slice', band);
            // The containers grow with a long name, so the slice takes the hovered one's left and width, not an index.
            const put = () => {
                band.style.setProperty('--x', verb.offsetLeft - 4 + 'px');
                band.style.setProperty('--w', verb.offsetWidth + 'px');
            };
            if (!band.classList.contains('is-on') && slice) {
                slice.style.transitionProperty = 'opacity';
                put();
                void slice.offsetWidth;
                slice.style.transitionProperty = '';
            }
            put();
            band.classList.add('is-on');
        });
        document.addEventListener('pointerout', e => {
            const band = e.target.closest('.held-item-menu__band');
            if (band && !band.contains(e.relatedTarget)) band.classList.remove('is-on');
        });
    }

    // ══ Vitals: every state of the three chips. GpVitals (gameplay/new.js) has the bands, traces, doll and renders, so
    // the HUD card draws the same. ══
    const vitalsUrl = src => `url("${REPO}${encodeURI(src)}")`;
    function vitalsChip(kind, cls, name, ...kids) {
        const c = h('div', `vitals__chip vitals__chip--${kind}` + (cls ? ' ' + cls : ''));
        const face = h('div', 'vitals__face');
        face.append(...kids.filter(Boolean));
        c.append(face, h('div', 'vitals__name', { text: name }));
        return c;
    }

    function vitalsHealth(pct, dead) {
        const b = window.GpVitals.band(pct, dead);
        let kids;
        if (b.tag) {
            const pulse = h('div', 'vitals-health__pulse');
            pulse.append(h('div', 'vitals-health__tip'));
            const bar = h('div', 'vitals-health__bar');
            bar.append(pulse);
            kids = [h('div', 'vitals-health__tag', { text: b.tag }), bar];
        } else {
            kids = [h('div', 'vitals-health__trace'), b.mark && h('div', 'vitals-health__mark', { text: b.mark })];
        }
        const c = vitalsChip('health', 'vitals-health--' + b.id, 'Health', ...kids);
        c.style.setProperty('--tone', b.tone);
        c.style.setProperty('--period', b.period + 's');
        if (b.beat) c.style.setProperty('--trace', window.GpVitals.trace(b.beat));
        return c;
    }

    function vitalsBody(parts, dead) {
        const V = window.GpVitals;
        const doll = h('div', 'vitals-doll');
        const masked = (cls, src) => {
            const e = h('div', cls);
            e.style.webkitMaskImage = e.style.maskImage = vitalsUrl(src);
            return e;
        };
        V.doll(parts, dead).forEach(l => {
            if (l.rim) {
                const rims = h('div', 'vitals-doll__rims vitals-doll__rims--pulse');
                V.RIM.forEach(([x, y]) => {
                    const r = masked('vitals-doll__rim', l.src);
                    r.style.translate = `${x}px ${y}px`;
                    rims.append(r);
                });
                doll.append(rims);
            }
            const p = masked('vitals-doll__part' + (l.blink ? ' vitals-doll__part--blink' : '') + (l.disabled ? ' vitals-doll__part--disabled' : ''), l.src);
            p.style.backgroundColor = l.color;
            if (l.blink) p.style.setProperty('--blink', l.blink);
            doll.append(p);
        });
        return vitalsChip('body', '', 'Check yourself', doll);
    }

    function vitalsInternals(state) {
        const it = window.GpVitals.INTERNALS[state];
        const art = h('div', 'vitals-internals__art');
        art.style.backgroundImage = vitalsUrl(it.src);
        return vitalsChip('internals', 'vitals-internals--' + state, it.name, art, h('div', 'vitals-internals__word', { text: it.word }));
    }

    // A row per chip, a cell per state under its caption.
    function buildVitals(el) {
        const grid = h('div', 'vitals-spec');
        const line = (title, cells) => {
            const r = h('div', 'vitals-spec__row');
            r.append(h('div', 'vitals-spec__title', { text: title }));
            cells.forEach(([chip, caption]) => {
                const cell = h('div', 'vitals-spec__cell');
                cell.append(chip, h('div', 'vitals-spec__cap', { text: caption }));
                r.append(cell);
            });
            grid.append(r);
        };
        line('Health', [[vitalsHealth(100), '100 %'], [vitalsHealth(90), 'over 80'], [vitalsHealth(70), 'over 60'], [vitalsHealth(50), 'over 40'],
            [vitalsHealth(30), 'over 20'], [vitalsHealth(10), 'over 0'], [vitalsHealth(-20), 'crit'], [vitalsHealth(0, true), 'dead']]);
        // Every /tg/ level once: the arm 1, the chest 2, the leg 3, 4 and 5.
        line('Body', [[vitalsBody({}), 'unhurt'], [vitalsBody({ 'arm-r': { brute: 15 }, chest: { burn: 35 } }), 'scratched'],
            [vitalsBody({ 'leg-l': { brute: 50, wound: true } }), 'bleeding leg'], [vitalsBody({ chest: { burn: 75 } }), 'burnt chest'],
            [vitalsBody({ chest: { brute: 95 } }), 'mangled chest'], [vitalsBody({ 'arm-l': { severed: true } }), 'arm lost'],
            [vitalsBody({ 'leg-r': { brute: 70, disabled: true } }), 'leg disabled'], [vitalsBody({ chest: { brute: 60 } }, true), 'dead']]);
        line('Internals', [[vitalsInternals('off'), 'off'], [vitalsInternals('on'), 'on'], [vitalsInternals('empty'), 'tank empty']]);
        el.replaceWith(grid);
    }

    // ══════════════════════════════════════════════════════════════════════
    // UXML printer: the element tree as UXML, for the port
    // ══════════════════════════════════════════════════════════════════════
    function toUxml(el, d = 0) {
        const pad = '    '.repeat(d);
        const cls = Array.from(el.classList).filter(c => c !== 'sprite' && c !== 'anchored' && c !== 'is-hidden' && !c.startsWith('demo') && !c.startsWith('spec__')).join(' ');
        const kids = el.namespaceURI === SVG_NS ? []
            : Array.from(el.children).filter(k => !k.classList.contains('k-probe') && !k.classList.contains('cap'));
        const text = kids.length === 0 ? el.textContent.trim() : '';
        const tag = text ? 'ui:Label' : 'ui:VisualElement';
        let attrs = cls ? ` class="${cls}"` : '';
        if (text) attrs += ` text="${text.replace(/"/g, '&quot;')}"`;
        const style = [];
        if (el.dataset.iconKey) style.push(`background-image: url('project://database/${assetPath(el.dataset.iconKey)}')`);
        if (el.style.width && !el.dataset.iconKey) style.push(`width: ${el.style.width}`);
        if (el.style.rotate) style.push(`rotate: ${el.style.rotate}`);
        if (el.style.left && el.classList.contains('storage-panel__caret')) style.push(`left: ${el.style.left.endsWith('%') ? el.style.left : Math.round(parseFloat(el.style.left)) + 'px'}`);
        if (style.length) attrs += ` style="${style.join('; ')};"`;
        if (!kids.length) return `${pad}<${tag}${attrs} />`;
        return `${pad}<${tag}${attrs}>\n${kids.map(k => toUxml(k, d + 1)).join('\n')}\n${pad}</${tag}>`;
    }

    // ══════════════════════════════════════════════════════════════════════
    // Specimen chrome: backdrop switcher + uxml copy
    // ══════════════════════════════════════════════════════════════════════
    const BACKDROPS = [['floor', 'light floor'], ['floor-green', 'green floor'], ['dark', 'dark'], ['menu', 'menu blur']];

    function wireSpecs() {
        $$('.spec').forEach(spec => {
            const tools = $('.spec__tools', spec);
            const stage = $('.spec__stage', spec);
            if (!tools || !stage) return;
            const dots = h('div', 'bd-dots');
            dots.setAttribute('role', 'group');
            dots.setAttribute('aria-label', 'Background');
            BACKDROPS.forEach(([b, label]) => {
                const btn = h('button', 'bd-dot bd-dot--' + b);
                btn.type = 'button';
                btn.title = 'Background: ' + label;
                btn.setAttribute('aria-label', btn.title);
                btn.setAttribute('aria-pressed', stage.classList.contains('bd-' + b));
                btn.addEventListener('click', () => {
                    BACKDROPS.forEach(([x]) => stage.classList.remove('bd-' + x));
                    stage.classList.add('bd-' + b);
                    $$('.bd-dot', dots).forEach(x => x.setAttribute('aria-pressed', x === btn));
                });
                dots.append(btn);
            });
            tools.append(dots);
            const ux = h('button', 'chip-btn', { text: 'copy UXML' });
            ux.type = 'button';
            ux.title = 'Copy this specimen as UXML';
            ux.addEventListener('click', () => {
                const zoom = $('.spec__zoom', spec);
                const body = Array.from(zoom.children).filter(c => !c.classList.contains('k-probe')).map(c => toUxml(c, 1)).join('\n');
                copy(`<ui:UXML xmlns:ui="UnityEngine.UIElements">\n${body}\n</ui:UXML>\n`, 'UXML copied');
            });
            tools.append(ux);
        });
    }

    // ══════════════════════════════════════════════════════════════════════
    // Stages: 1200 × 675 canvases scaled to their column (or the screen)
    // ══════════════════════════════════════════════════════════════════════
    // A stage's canvas is 1200 × 675 unless it says otherwise (data-w / data-h: the gameplay cards, drawn in screen px).
    const stageSize = stage => [Number(stage.dataset.w) || 1200, Number(stage.dataset.h) || 675];

    // Side by side puts the reference layer (same size, same scale) to the right of the canvas.
    // data-max-scale caps the zoom (a small surface isn't blown up to the column's width); the stage is then centred.
    // The room a stage may take: the window's height less its own bars and the page's heading.
    const stageRoom = (stage, vp) => {
        const under = $$(':scope > .cmp-caps, :scope > .cmp-tune', stage).reduce((sum, e) => sum + e.offsetHeight, 0);
        return Math.max(300, window.innerHeight - (vp.getBoundingClientRect().top - stage.getBoundingClientRect().top) - under - 140);
    };

    function fitStage(stage) {
        const vp = $('.stage__viewport', stage);
        const cv = $('.stage__canvas', stage);
        const ref = $('.stage__ref', stage);
        const mode = stage.dataset.cmpMode;
        const side = mode === 'side';
        const beside = mode === 'ss13'; // their screen in a column of its own (gameplay cards)
        const [cw, ch] = stageSize(stage);
        const wide = cw * (side ? 2 : 1);
        const tall = ch + (mode && mode !== 'ui' && !beside && stage._cmp ? stage._cmp.extra || 0 : 0);
        const fs = document.fullscreenElement === stage;
        if (fs) vp.style.height = '100%'; // the bars keep their height, the drawing takes the rest
        const w = vp.clientWidth;
        const cap = Number(stage.dataset.maxScale) || Infinity;
        const theirs = beside ? $('.gp-beside__live', stage) : null;
        let s;
        let x = 0;
        let y = 0;
        let match = false; // both sides at one scale
        if (fs) {
            const hh = vp.clientHeight;
            s = Math.min(w / wide, hh / tall);
            x = (w - wide * s) / 2;
            y = (hh - tall * s) / 2;
        } else {
            const actual = stage.dataset.zoom === '1' && !beside;
            s = actual ? 1 : Math.min(w / wide, stageRoom(stage, vp) / tall, cap);
            // A screen of theirs drawn from their own code, beside ours at about game size, shares one scale, so the two
            // sizes compare. A zoomed-out frame or a HUD scene put together from sprites fits its own column instead.
            const column = beside && w < stage.clientWidth - 5;
            match = column && !!theirs && !!theirs.dataset.match && s >= 0.75;
            if (match) s = Math.min(s, roomFor(theirs) / theirs.dataset.w);
            x = Math.max(0, (w - wide * s) / 2);
            // A short surface still gets a row tall enough to read theirs in.
            const room = column ? Math.max(tall * s, 560) : tall * s;
            y = (room - tall * s) / 2;
            vp.style.height = room + 'px';
        }
        if (theirs) sizeLive(theirs, match ? s : Math.min(1, roomFor(theirs) / theirs.dataset.w));
        const pct = $('.stage__scale', stage);
        if (pct) pct.textContent = Math.round(s * 100) + ' %';
        const put = (el, left) => Object.assign(el.style, { transform: `scale(${s})`, left: left + 'px', top: y + 'px' });
        put(cv, x);
        cv.style.width = cw + 'px';
        cv.style.height = ch + 'px';
        if (ref) {
            put(ref, x + (side ? cw * s : 0));
            ref.style.width = cw + 'px';
            ref.style.height = tall + 'px';
        }
    }

    function wireStage(stage) {
        if (stage._wired) return;
        stage._wired = true;
        const vp = $('.stage__viewport', stage);
        // fitStage sets the viewport's height, which this also watches: only a new width needs a refit.
        let lastW = -1;
        new ResizeObserver(() => {
            if (vp.clientWidth === lastW) return;
            lastW = vp.clientWidth;
            fitStage(stage);
            placeRef(stage);
        }).observe(vp);
        const fsBtn = $('[data-fullscreen]', stage);
        if (fsBtn) fsBtn.addEventListener('click', () => {
            if (document.fullscreenElement) document.exitFullscreen();
            else stage.requestFullscreen().catch(() => toast('full screen is blocked here'));
        });
    }

    function wireStages() {
        $$('.stage').forEach(wireStage);
        document.addEventListener('fullscreenchange', () => {
            $$('.stage').forEach(stage => {
                fitStage(stage);
                placeRef(stage);
                const b = $('[data-fullscreen]', stage);
                if (b) b.textContent = document.fullscreenElement === stage ? 'leave full screen' : 'full screen';
            });
        });
        // A drawing fits the window's height too, which its own width doesn't show.
        window.addEventListener('resize', () => $$('.stage').filter(shown).forEach(stage => {
            fitStage(stage);
            placeRef(stage);
        }));
    }

    // ══════════════════════════════════════════════════════════════════════
    // Controls: hands, tabs, segmented, dropdowns, sliders
    // ══════════════════════════════════════════════════════════════════════
    function wireHands() {
        document.addEventListener('click', e => {
            const s = e.target.closest('[data-hands] > .inventory-slot');
            if (!s) return;
            $$(':scope > .inventory-slot', s.parentElement).forEach(x => x.classList.toggle('inventory-slot--active', x === s));
        });
    }

    function wireMenus() {
        document.addEventListener('click', e => {
            // The states page shows fixed states: its controls don't change on click.
            if (e.target.closest('[data-states]')) return;
            const tab = e.target.closest('[data-tabs] > .menu-tab');
            if (tab && !tab.classList.contains('menu-tab--disabled')) {
                const tabs = tab.parentElement;
                $$(':scope > .menu-tab', tabs).forEach(t => t.classList.toggle('menu-tab--selected', t === tab));
                const screen = tabs.closest('.cs');
                if (screen && tab.dataset.tab) {
                    $$('.cs-pane', screen).forEach(p => p.classList.toggle('is-hidden', p.dataset.pane !== tab.dataset.tab));
                    // The reference follows the tab when there is a screenshot of it.
                    const host = screen.closest('[data-cmp]');
                    const i = host && host._cmp ? host._cmp.refs.findIndex(r => r.tab === tab.dataset.tab) : -1;
                    if (i >= 0) setRef(host, i);
                }
            }

            const seg = e.target.closest('.menu-segmented__option');
            if (seg) {
                $$(':scope > .menu-segmented__option', seg.parentElement).forEach(o => o.classList.toggle('menu-segmented__option--selected', o === seg));
                updateCode();
            }

            const item = e.target.closest('.menu-dropdown__item');
            const dd = e.target.closest('.menu-dropdown');
            $$('.menu-dropdown--open').forEach(o => { if (o !== dd && !o.closest('[data-states]')) o.classList.remove('menu-dropdown--open'); });
            if (item && dd) {
                $('.menu-dropdown__value', dd).textContent = item.textContent;
                dd.classList.remove('menu-dropdown--open');
            } else if (dd) {
                dd.classList.toggle('menu-dropdown--open');
            }

            const tile = e.target.closest('.style-tile');
            if (tile) $$(':scope > .style-tile', tile.parentElement).forEach(t => t.classList.toggle('style-tile--selected', t === tile));
        });
    }

    function setSlider(sl, v) {
        v = Math.max(0, Math.min(1, v));
        sl.dataset.value = v.toFixed(3);
        $('.menu-slider__fill', sl).style.width = v * 100 + '%';
        $('.menu-slider__dragger', sl).style.left = v * 100 + '%';
        if (sl.dataset.bind) onBind(sl.dataset.bind, v);
    }

    function wireSliders() {
        $$('.menu-slider').forEach(sl => {
            setSlider(sl, Number(sl.dataset.value || 0.5));
            if (sl.closest('[data-states]')) return; // the states page shows fixed states
            const fromEvent = e => {
                const r = sl.getBoundingClientRect();
                setSlider(sl, (e.clientX - r.left) / r.width);
            };
            sl.addEventListener('pointerdown', e => {
                sl.setPointerCapture(e.pointerId);
                sl.classList.add('menu-slider--dragging');
                fromEvent(e);
            });
            sl.addEventListener('pointermove', e => { if (sl.hasPointerCapture(e.pointerId)) fromEvent(e); });
            sl.addEventListener('pointerup', () => sl.classList.remove('menu-slider--dragging'));
        });
    }

    // ── Character setup bindings ───────────────────────────────────────────
    // Hair starts where the reference's marks sit: orange hue, picked low on the dark side of the triangle.
    const cs = { skintone: 0.36, height: 0.84, fat: 0.04, breasts: 0.62, turn: 0.5, hue: 24, mix: 0.82, light: 0.14 };

    function onBind(key, v) {
        cs[key] = v;
        const root = $('#cs-canvas');
        if (!root) return;
        root.style.setProperty('--cs-skin', (1.05 - cs.skintone * 0.7).toFixed(3));
        root.style.setProperty('--cs-h', (0.86 + cs.height * 0.18).toFixed(3));
        root.style.setProperty('--cs-w', (0.92 + cs.fat * 0.3).toFixed(3));
        root.style.setProperty('--cs-turn', Math.cos((cs.turn - 0.5) * Math.PI).toFixed(3));
        updateCode();
    }

    function updateCode() {
        const code = $('#cs-code');
        if (!code) return;
        const sex = $$('#cs-canvas [data-bind="sex"] .menu-segmented__option').findIndex(o => o.classList.contains('menu-segmented__option--selected'));
        const name = ($('#cs-canvas [data-bind="name"]') || {}).value || '';
        code.textContent = JSON.stringify({ name, sex: Math.max(0, sex), race: 0, skintone: +cs.skintone.toFixed(2), height: +cs.height.toFixed(2), fat: +cs.fat.toFixed(2), hair: hairHex() });
    }

    // Hair colour: hue from the ring, then mix toward a grey picked across the triangle.
    function hsv(hue) {
        const f = n => {
            const k = (n + hue / 60) % 6;
            return 255 * (1 - Math.max(0, Math.min(k, 4 - k, 1)));
        };
        return [f(5), f(3), f(1)];
    }

    function hairRgb() {
        const base = hsv(cs.hue);
        const grey = 255 * cs.light;
        return base.map(c => Math.round(c * (1 - cs.mix) + grey * cs.mix));
    }

    const hairHex = () => '#' + hairRgb().map(c => c.toString(16).padStart(2, '0')).join('');

    function wireColorPicker() {
        const pk = $('#cs-color');
        if (!pk) return;
        const root = $('#cs-canvas');
        const mark = $('.color-picker__mark', pk);
        const hueMark = $('.color-picker__hue-mark', pk);
        const apply = () => {
            pk.style.setProperty('--picker-hue', `rgb(${hsv(cs.hue).join(',')})`);
            root.style.setProperty('--hair', hairHex());
            // The style tiles show the pure hue, as in the reference; the character wears the picked colour.
            root.style.setProperty('--hair-tile', `rgb(${hsv(cs.hue).map(Math.round).join(',')})`);
            // Hue marker on the ring (cyan at the top, clockwise).
            const a = ((cs.hue - 180) * Math.PI) / 180;
            hueMark.style.left = 50 + Math.sin(a) * 46 + '%';
            hueMark.style.top = 50 - Math.cos(a) * 46 + '%';
            // Mark inside the triangle: top = pure hue, bottom edge = black → white.
            const y = cs.mix;
            const half = y / 2;
            const x = 0.5 - half + (cs.light * y);
            mark.style.left = 19.7 + x * 62.5 + '%';
            mark.style.top = 12.3 + y * 55.2 + '%';
            updateCode();
        };
        const pick = e => {
            const r = pk.getBoundingClientRect();
            const px = (e.clientX - r.left) / r.width;
            const py = (e.clientY - r.top) / r.height;
            const dx = px - 0.5;
            const dy = py - 0.5;
            if (Math.hypot(dx, dy) > 0.41) {
                const ang = (Math.atan2(dx, -dy) * 180 / Math.PI + 360) % 360;
                cs.hue = (180 + ang) % 360;
            } else {
                const ty = Math.max(0.001, Math.min(1, (py - 0.123) / 0.552));
                const tx = (px - 0.197) / 0.625;
                cs.mix = ty;
                cs.light = Math.max(0, Math.min(1, (tx - (0.5 - ty / 2)) / ty));
            }
            apply();
        };
        pk.addEventListener('pointerdown', e => { pk.setPointerCapture(e.pointerId); pick(e); });
        pk.addEventListener('pointermove', e => { if (pk.hasPointerCapture(e.pointerId)) pick(e); });
        apply();
    }

    const HAIR_STYLES = [
        [],
        ['pony', 'pony-tail'],
        ['bob'],
        ['afro'],
    ];

    function buildStyles() {
        const grid = $('#cs-styles');
        if (!grid) return;
        HAIR_STYLES.forEach((parts, i) => {
            const t = h('div', 'style-tile' + (i === 1 ? ' style-tile--selected' : ''));
            const sil = h('div', 'sil');
            const behind = parts.filter(p => p === 'afro');
            behind.forEach(p => sil.append(h('div', 'sil-hair sil-hair--' + p)));
            sil.append(h('div', 'sil-shoulders'));
            sil.append(h('div', 'sil-head'));
            parts.filter(p => !behind.includes(p)).forEach(p => sil.append(h('div', 'sil-hair sil-front sil-hair--' + p)));
            t.append(sil);
            grid.append(t);
        });
    }

    // ══════════════════════════════════════════════════════════════════════
    // Foundations: swatches, sizes, icons
    // ══════════════════════════════════════════════════════════════════════
    const TOKEN_GROUPS = [
        ['Surfaces over the world', [['--ui-well', 'slot fill'], ['--ui-well-hover', 'slot hover'], ['--ui-well-faint', 'equipment slot fill'], ['--ui-panel', 'container panel'], ['--ui-panel-edge', 'panel border'], ['--ui-cell-edge', 'container cell outline'], ['--ui-sheet', 'search sheet'], ['--ui-plate', 'pile picker'], ['--ui-radial-hub', 'radial hub'], ['--ui-float', 'dropdown list, popover, hint, device'], ['--ui-hud-panel', 'gameplay container'], ['--ui-hud-well', 'gameplay slot'], ['--ui-hud-well-hover', 'gameplay slot, hover'], ['--ui-section', 'section on a plate']]],
        ['Lines', [['--ui-line-active', 'active hand'], ['--ui-line-frame', 'slot outline'], ['--ui-sheet-line', 'search sheet slot'], ['--ui-line-frame-hover', 'slot outline, hover']]],
        ['Text', [['--ui-text', 'primary, active hand mark'], ['--ui-mark', 'idle hand mark'], ['--ui-text-dim', 'secondary'], ['--ui-text-faint', 'placeholder'], ['--ui-text-on-light', 'on white plates']]],
        ['Menus', [['--ui-menu-tab', 'idle tab, segmented'], ['--ui-menu-field', 'inputs'], ['--ui-menu-selected', 'selected, primary button'], ['--ui-menu-rule', 'title rule'], ['--ui-frame-outer', 'preview frame line'], ['--ui-frame-mat', 'preview frame mat']]],
        ['State', [['--ui-ok', 'fine, on'], ['--ui-warn', 'warning'], ['--ui-danger', 'error, danger'], ['--ui-info', 'news: an update, a countdown']]],
        ['Departments', ['command', 'security', 'engineering', 'medical', 'science', 'cargo', 'service', 'civilian'].map(d => ['--ui-dept-' + d, d])],
        ['Machine categories', [['--ui-cat-power', 'power'], ['--ui-cat-atmos', 'atmos'], ['--ui-cat-access', 'access'], ['--ui-cat-medical', 'medical'], ['--ui-cat-trade', 'goods'], ['--ui-cat-sweet', 'sweet']]],
        ['Gases and blood', [['--ui-gas-o2', 'O2'], ['--ui-gas-n2', 'N2'], ['--ui-gas-co2', 'CO2'], ['--ui-gas-plasma', 'plasma'], ['--ui-gas-toxins', 'toxins'], ['--ui-blood', 'blood']]],
    ];

    function buildSwatches() {
        const host = $('#swatches');
        TOKEN_GROUPS.forEach(([title, toks]) => {
            host.append(h('h3', '', { text: title }));
            const grid = h('div', 'swatches');
            toks.forEach(([name, use]) => {
                const sw = h('div', 'sw');
                const chip = h('div', 'sw__chip');
                chip.style.backgroundImage = `linear-gradient(var(${name}), var(${name})), linear-gradient(90deg, #c3bfb5 0 50%, #0a0a0a 50%)`;
                const meta = h('div', 'sw__meta');
                meta.append(h('div', 'sw__name', { text: name }));
                const val = h('div', 'sw__val');
                val.dataset.token = name;
                meta.append(val);
                meta.append(h('div', 'sw__use', { text: use }));
                sw.append(chip, meta);
                grid.append(sw);
            });
            host.append(grid);
        });
        refreshSwatchValues();
    }

    function refreshSwatchValues() {
        const cs = getComputedStyle(document.documentElement);
        $$('.sw__val').forEach(v => { v.textContent = cs.getPropertyValue(v.dataset.token).trim(); });
    }

    function buildSizes() {
        const host = $('#sizes-list');
        if (!host) return;
        const cs = getComputedStyle(document.documentElement);
        const px = n => parseFloat(cs.getPropertyValue(n));
        const rad = px('--ui-slot-radius');
        [
            ['slot', px('--ui-slot'), px('--ui-slot'), rad],
            ['hand, wide', px('--ui-slot-hand-wide'), px('--ui-slot'), px('--ui-frame-radius')],
            ['frame', px('--ui-slot'), px('--ui-slot'), px('--ui-frame-radius')],
            ['paperdoll', px('--ui-slot-sm'), px('--ui-slot-sm'), px('--ui-slot-sm-radius')],
            ['container cell', px('--ui-cell'), px('--ui-cell'), px('--ui-cell-radius')],
            ['pile cell', px('--ui-pile-cell'), px('--ui-pile-cell'), px('--ui-cell-radius')],
            ['tab', 141, 40, 0],
            ['radial', px('--ui-radial-size') / 3, px('--ui-radial-size') / 3, 999],
        ].forEach(([name, w, hh, r]) => {
            const s = h('div', 'size');
            s.append(h('div', 'size__box', { style: { width: w + 'px', height: hh + 'px', borderRadius: r + 'px' } }));
            const label = name === 'radial' ? `radial ${px('--ui-radial-size')} (⅓ scale)` : `${name} ${w}×${hh}`;
            s.append(h('div', '', { text: label }));
            host.append(s);
        });
        const sp = h('div', 'size');
        const bars = h('div', '', { style: { display: 'flex', gap: '6px', alignItems: 'flex-end', marginBottom: '6px', height: '40px' } });
        [1, 2, 3, 4, 6].forEach(n => bars.append(h('div', '', { style: { width: px('--ui-space-' + n) + 'px', height: px('--ui-space-' + n) + 'px', background: 'rgba(255,255,255,.35)' } })));
        sp.append(bars, h('div', '', { text: 'space 4 · 8 · 12 · 16 · 24' }));
        host.append(sp);
    }

    // The library lists only the sprites this page draws: every icon the builders set, plus the ones CSS loads.
    const CSS_SPRITES = ['Chrome/DropdownArrow', 'Harm/HarmBase'];
    const ICON_GROUP_TITLES = [
        ['Inventory', 'Inventory · Assets/Art/Icons/Inventory'],
        ['UI', 'Only in Graphics/UI'],
        ['Interactions', 'Interactions · Graphics/UI/Interactions/InteractionIcons'],
        ['Heroicons', 'Heroicons · Assets/Art/Icons/Heroicons'],
        ['Rendered', 'Rendered items · Assets/Art/Icons/Rendered'],
        ['Chrome Harm', 'Chrome sprites · Assets/Art/Graphics/UI'],
    ];

    function buildIcons() {
        const host = $('#icon-groups');
        const used = new Set($$('[data-icon-key]').map(e => e.dataset.iconKey).concat(CSS_SPRITES));
        ICON_GROUP_TITLES.forEach(([prefixes, title]) => {
            const keys = [...used].filter(k => prefixes.split(' ').includes(k.slice(0, k.indexOf('/')))).sort();
            if (!keys.length) return;
            host.append(h('h3', '', { text: title }));
            const grid = h('div', 'icon-grid');
            keys.forEach(key => {
                const t = h('div', 'icon-tile');
                const img = h('div', 'icon-tile__img');
                img.style.backgroundImage = cssUrl(key);
                t.append(img, h('div', 'icon-tile__name', { text: key.split('/').pop() }));
                t.title = assetPath(key);
                t.addEventListener('click', () => {
                    copy(assetPath(key), assetPath(key));
                    t.classList.add('is-copied');
                    setTimeout(() => t.classList.remove('is-copied'), 900);
                });
                grid.append(t);
            });
            host.append(grid);
        });
        host.append(h('h3', '', { text: 'Machines and HUD · Heroicons and game-icons.net (CC BY 3.0: credit them)' }));
        const hud = h('div', 'ui gp kit-icons');
        Object.entries(window.GpDress.ICONS).forEach(([name, file]) => {
            const cell = h('figure', 'kit-icon');
            cell.append(window.GpDress.icon(name), h('figcaption', '', { text: name }));
            cell.title = file;
            cell.addEventListener('click', () => copy(file, file));
            hud.append(cell);
        });
        host.append(hud);
    }

    // ══════════════════════════════════════════════════════════════════════
    // Compare with the reference screenshots: side by side, or the UI laid over the reference
    // ══════════════════════════════════════════════════════════════════════
    // Each entry pins one point of its screenshot (`at`, image px) to a corner of an element in the specimen (`to`;
    // top-left, or the centre with corner 'c') at the screenshot's own scale (`scale`, image px per reference px).
    // Sizes are never fitted, so a size difference shows. Most screenshots are ~1.87 (a 64 px slot is ~119 screenshot
    // px), the character setup ones included; `scale` is set per screenshot.
    const REF_DIR = 'references/';
    // `blur` is the screenshot's own softness (Gaussian sigma, screenshot px), used by "low res". `floor` is the
    // world tone around the UI in the screenshot: side by side puts the specimen on it, so both halves share a surround.
    const CMP = {
        frame: [{ img: 'equipment-open-and-hands', scale: 1.86, blur: 2, floor: '#000000', at: [960, 391], to: '.inventory-slot--wide' }],
        strip: [
            { img: 'quick-inventory-full', scale: 1.83, blur: 2, floor: '#6b604e', at: [160, 76], to: '.inventory-slot' },
            { img: 'box-container-and-quick-inventory', scale: 1.77, blur: 3, floor: '#645a50', at: [323, 207], to: '.inventory-slot' },
            { img: 'quick-inventory-hands', scale: 1.17, blur: 2, floor: '#201a28', at: [178, 95], to: '[data-hands] > .inventory-slot' },
        ],
        equipment: [{ img: 'equipment-open-and-hands', scale: 1.86, blur: 2, floor: '#000000', at: [16, 25], to: '.equipment-grid .inventory-slot' }],
        storage: [{ img: 'box-container-inside-box-container', scale: 1.87, blur: 2.1, floor: '#998f86', at: [180, 286], to: '[data-panel=toolbox]' }],
        pile: [{ img: 'many-items-on-same-spot', scale: 1.87, blur: 2.4, floor: '#968c83', at: [292, 307], to: '.pile-picker' }],
        search: [{ img: 'other-player-full-inventory', scale: 1.87, blur: 1.5, floor: '#9a8e82', at: [154, 167], to: '.character-paperdoll' }],
        radial: [{ img: 'item-interactions-wheel', scale: 1.87, blur: 0.8, floor: '#b0aa92', at: [681.5, 348], to: '.radial-interaction-menu', corner: 'c' }],
        // Same capture scale as the in-game shots; pinned at the selected tab's top-left.
        setup: [
            { img: 'character-setup-profile', tab: 'settings', scale: 1.87, blur: 1.35, at: [79, 274], to: '[data-tab=settings]' },
            { img: 'character-setup-appearance', tab: 'appearance', scale: 1.87, blur: 1.35, at: [72, 320], to: '[data-tab=appearance]' },
            { img: 'character-setup-hair', tab: 'hair', scale: 1.87, blur: 1.35, at: [177, 416], to: '[data-tab=hair]' },
        ],
        // The shipped screens ("old"), captured in the Editor at 1920 × 1080: the main menu from MainMenuPreviewWindow's
        // sample states (at 1600 × 900), the lobby from a local host session. The shell panel is 1920 px wide there
        // (constant pixel size), so each capture spans the whole stage and the old UI keeps its true share of the screen.
        // The preview leaves Settings' panel empty (it needs the running game), so Settings shows the same panel as
        // shipped in the lobby.
        mainmenu: ['home', 'first-launch', 'no-name', 'update', 'join', 'details', 'refused', 'settings', 'connecting',
            'failed', 'connection-lost', 'hosting', 'updating']
            .map(n => (n === 'settings'
                ? { img: 'old/lobby-settings', tab: 'settings (lobby)', scale: 1920 / 1200, blur: 0.5, at: [0, 0], to: '.main-menu', old: true }
                : { img: 'old/main-menu-' + n, tab: n.replace(/-/g, ' '), scale: 1600 / 1200, blur: 0.5, at: [0, 0], to: '.main-menu', old: true })),
        // The shipped character window, captured in the Editor at 1920 × 1080 (one per tab).
        charwin: ['appearance', 'jobs', 'antags']
            .map(n => ({ img: 'old/charwin-' + n, tab: n, scale: 1920 / 1200, blur: 0.5, at: [0, 0], to: '.cw', old: true })),
        lobby: ['pre-round', 'ready', 'in-progress', 'join', 'switcher', 'chat', 'settings', 'round-over', 'server-settings']
            .map(n => ({ img: 'old/lobby-' + n, tab: n.replace(/-/g, ' '), scale: 1920 / 1200, blur: 0.5, at: [0, 0], to: '.lobby', old: true })),
    };

    // The gameplay surfaces ("old" too), one entry per state, keyed gp-<surface>. Each is a crop of the Game view at
    // 1920 × 1080, UI Scale 1, 96 dpi, where the gameplay panels draw 1 USS px as 1 screen px, so a capture's scale is
    // 1 image px per canvas px unless its dump says otherwise (a 2× capture of a small piece, say). The crop rects and
    // scales are recorded beside each state's visual tree in gameplay/trees.js, written when the capture was taken.
    const GP_TREES = window.GP_TREES || {};
    Object.entries(GP_TREES).forEach(([surface, states]) => {
        CMP['gp-' + surface] = states.map(s => ({
            img: s.img ? 'old/gameplay/' + s.img : null, tab: s.label || s.id, scale: s.scale || 1, blur: 0.5,
            at: (s.at || [0, 0]).map(v => v * (s.scale || 1)), to: '.gp-origin', old: true,
        }));
    });

    // Hand nudges (drag, scale) per specimen and screenshot, in the specimen's own units; per browser only.
    const nudges = store.get('ref-nudges') || {};
    const nudgeKey = st => st.key + ':' + st.refs[st.i].img;
    const nudgeOf = st => nudges[nudgeKey(st)] || (nudges[nudgeKey(st)] = { dx: 0, dy: 0, s: 1 });
    const saveNudges = () => store.set('ref-nudges', nudges);
    let cmpAlpha = store.get('cmp-alpha');
    if (typeof cmpAlpha !== 'number') cmpAlpha = 0.6;
    let cmpLowRes = store.get('cmp-lowres') === true;

    // The low-res blur, in the UI's own units: reference px inside a specimen's zoom, canvas px on a stage.
    // (A filter length on an element is scaled by that element's zoom and transform, like any other length.)
    function setBlur(host) {
        const st = host._cmp;
        const ref = st.refs[st.i];
        host.style.setProperty('--cmp-blur', (ref.blur / ref.scale).toFixed(2) + 'px');
        if (ref.floor) host.style.setProperty('--cmp-floor', ref.floor);
        host.toggleAttribute('data-cmp-floor', !!ref.floor);
    }

    function cmpControl(cls, label, min, max, step, value, onInput) {
        const wrap = h('label', 'cmp-bar__ctl ' + cls);
        const inp = document.createElement('input');
        Object.assign(inp, { type: 'range', min, max, step, value });
        inp.addEventListener('input', () => onInput(Number(inp.value)));
        wrap.append(h('span', '', { text: label }), inp);
        return wrap;
    }

    function wireCompare() {
        $$('[data-cmp]').forEach(wireCompareHost);
    }

    // One specimen or stage. The gameplay cards call this again for each surface they build.
    function wireCompareHost(host) {
        const refs = CMP[host.dataset.cmp];
        if (!refs || host._cmp) return;
        const isStage = host.classList.contains('stage');
        const st = { key: host.dataset.cmp, refs, i: 0, mode: 'ui', want: 'ui', isStage };
        host._cmp = st;
        host.dataset.cmpMode = 'ui';
        host.style.setProperty('--cmp-alpha', cmpAlpha);

        st.layer = h('div', isStage ? 'stage__ref' : 'cmp-ref');
        st.img = document.createElement('img');
        st.img.alt = '';
        st.img.draggable = false;
        st.img.addEventListener('load', () => {
            st.img.style.visibility = '';
            placeRef(host);
        });
        st.layer.append(st.img);
        (isStage ? $('.stage__viewport', host) : $('.spec__stage', host)).append(st.layer);

        // Three places: how to look at it (top left), its states (a row of their own), and under the drawing the controls
        // that only a comparison has, so nothing above moves when they come and go.
        const old = refs[0].old;
        const captured = refs.some(r => r.img);
        const theirs = !!$('.gp-beside', host);
        const modeList = [['ui', 'new', 'The drawing alone']];
        if (captured && old) modeList.push(['old', 'old', 'The UI as it was before the redraw']);
        if (captured) modeList.push(['side', 'side by side', old ? 'New on the left, old on the right' : 'Beside the reference screenshot'], ['overlay', 'overlay', old ? 'New over old' : 'Over the reference screenshot']);
        if (theirs) modeList.push(['ss13', 'vs SS13', 'Beside the same thing in SS13']);
        const modes = h('div', 'seg');
        modes.setAttribute('role', 'group');
        modes.setAttribute('aria-label', 'View');
        st.modes = modes;
        modeList.forEach(([m, text, title]) => {
            const b = h('button', 'seg__btn', { text });
            b.type = 'button';
            b.title = b.dataset.title = title;
            b.dataset.cmpModeChip = m;
            b.addEventListener('click', () => {
                st.want = m;
                if (host.onRef) gp.view = m; // the next screen opens the same way
                pickMode(host, m);
            });
            modes.append(b);
        });
        const head = $('.spec__bar', host);
        if (modeList.length > 1) head.insertBefore(modes, isStage ? head.firstChild : $('.spec__tools', head));

        const pick = label => {
            const row = h('div', 'cmp-bar');
            st.refChips = h('div', 'cmp-bar__group');
            refs.forEach((r, i) => {
                const b = h('button', 'chip-btn', { text: r.tab || r.img.replace(/-/g, ' ') });
                b.type = 'button';
                b.addEventListener('click', () => setRef(host, i));
                st.refChips.append(b);
            });
            row.append(h('span', 'cmp-bar__label', { text: label }), st.refChips);
            return row;
        };
        // The menus have their own state chips, which pick the old capture (syncOld).
        if (refs.length > 1 && host.onRef) head.after(pick('state'));

        const tune = h('div', 'cmp-tune');
        if (refs.length > 1 && !old) tune.append(...pick('screenshot').childNodes);
        const alpha = cmpControl('cmp-tune__overlay', old ? 'old' : 'reference', 0, 1, 0.05, cmpAlpha, v => {
            cmpAlpha = v;
            store.set('cmp-alpha', v);
            $$('[data-cmp]').forEach(x => x.style.setProperty('--cmp-alpha', v));
            $$('.cmp-tune__overlay input').forEach(x => { x.value = v; });
        });
        alpha.append(h('span', '', { text: 'new' }));
        const scale = cmpControl('', 'size', 0.8, 1.2, 0.005, 1, v => {
            nudgeOf(st).s = v;
            saveNudges();
            placeRef(host);
        });
        st.scaleInput = $('input', scale);
        st.reset = h('button', 'chip-btn', { text: 'reset position' });
        st.reset.type = 'button';
        st.reset.addEventListener('click', () => resetNudge(host));
        // Low res: blur the UI by the screenshot's own softness, so both sides are judged at the same resolution.
        const low = h('button', 'chip-btn' + (cmpLowRes ? ' is-on' : ''), { text: 'low res' });
        low.type = 'button';
        low.title = "Blur the new one by the screenshot's own softness";
        low.dataset.lowres = '';
        low.addEventListener('click', () => {
            cmpLowRes = !cmpLowRes;
            store.set('cmp-lowres', cmpLowRes);
            $$('[data-cmp]').forEach(x => x.toggleAttribute('data-cmp-lowres', cmpLowRes));
            $$('[data-lowres]').forEach(b => b.classList.toggle('is-on', cmpLowRes));
        });
        host.toggleAttribute('data-cmp-lowres', cmpLowRes);
        tune.append(alpha, scale, low, h('span', 'cmp-tune__hint', { text: `drag the ${old ? 'old one' : 'screenshot'} to line it up` }), st.reset);
        if (captured) ($('.stage__panes', host) || $('.stage__viewport', host) || $('.spec__stage', host)).after(tune);

        // Which side is which, under each.
        const caps = h('div', 'cmp-caps');
        st.tags = [h('span'), h('span')];
        caps.append(...st.tags);
        ($('.stage__panes', host) || $('.stage__viewport', host) || $('.spec__stage', host)).after(caps);

        st.want = host.onRef && modeList.some(([m]) => m === gp.view) ? gp.view : 'ui';
        wireRefDrag(host);
        setRef(host, 0);
    }

    function pickMode(host, mode) {
        const st = host._cmp;
        const ref = st.refs[st.i];
        $$('[data-cmp-mode-chip]', st.modes).forEach(x => {
            x.classList.toggle('is-on', x.dataset.cmpModeChip === mode);
            x.setAttribute('aria-pressed', x.dataset.cmpModeChip === mode);
        });
        const old = ref.old ? 'old' : 'reference';
        // A menu's capture is the nearest one there is, so it says which.
        const which = ref.old && !host.onRef && ref.tab ? old + ': ' + ref.tab : old;
        const lost = mode !== st.want;
        const [a, b] = { old: [which], side: ['new', which], ss13: [''] }[mode] || [lost ? 'new (no old capture of this state)' : ''];
        st.tags[0].textContent = a;
        st.tags[1].textContent = b || '';
        st.tags[1].hidden = !b;
        st.tags[0].parentElement.hidden = !a;
        setMode(host, mode);
    }

    function setMode(host, mode) {
        const st = host._cmp;
        st.mode = mode;
        host.dataset.cmpMode = mode;
        if (st.isStage) fitStage(host);
        // Measuring forces layout, so this runs straight away (no frame wait; frames pause in hidden tabs).
        layoutCompare(host);
    }

    function layoutCompare(host) {
        fitSide(host);
        anchorRoots().forEach(anchorAll);
        placeRef(host);
    }

    // Side by side gives the specimen half the stage; when it doesn't fit at the current zoom, both halves zoom out
    // together (the reference follows the specimen's zoom, so they stay comparable).
    function fitSide(host) {
        const st = host._cmp;
        if (!st || st.isStage || !shown(host)) return;
        host.style.removeProperty('--spec-zoom');
        if (st.mode !== 'side') return;
        const zoom = $('.spec__zoom', host);
        const stage = $('.spec__stage', host);
        host.dataset.cmpMode = 'fit'; // measure the specimen's own width: unconstrained, captions hidden
        const kz = cmpUnit(host);
        const left = zoom.getBoundingClientRect().left;
        const inFlow = Array.from(zoom.children).filter(c => getComputedStyle(c).position !== 'absolute');
        const natural = (Math.max(...inFlow.map(c => c.getBoundingClientRect().right)) - left) / kz;
        host.dataset.cmpMode = 'side';
        const room = stage.clientWidth / 2 - parseFloat(getComputedStyle(stage).paddingLeft) - 10;
        const global = parseFloat(getComputedStyle(document.documentElement).getPropertyValue('--spec-zoom')) || 1;
        if (natural * global > room) host.style.setProperty('--spec-zoom', (room / natural).toFixed(3));
    }

    function setRef(host, i) {
        const st = host._cmp;
        st.i = i;
        if (st.refChips) $$('.chip-btn', st.refChips).forEach((b, j) => b.classList.toggle('is-on', j === i));
        st.scaleInput.value = (nudges[nudgeKey(st)] || {}).s || 1;
        if (host.onRef) host.onRef(i);
        setBlur(host);
        // A state that couldn't be captured has no old image: only the new one shows, until a state that has one.
        const missing = !st.refs[i].img;
        const needs = m => !['ui', 'ss13'].includes(m);
        $$('[data-cmp-mode-chip]', st.modes).forEach(b => {
            b.disabled = missing && needs(b.dataset.cmpModeChip);
            b.title = b.disabled ? 'This state has no old capture' : b.dataset.title;
        });
        if (missing) st.img.removeAttribute('src');
        else {
            const src = REF_DIR + st.refs[i].img + '.jpg';
            if (!st.img.src.endsWith(src)) {
                st.img.style.visibility = 'hidden'; // not the last state's picture while this one loads
                st.img.src = src;
            }
        }
        pickMode(host, missing && needs(st.want) ? 'ui' : st.want);
    }

    function resetNudge(host) {
        const st = host._cmp;
        delete nudges[nudgeKey(st)];
        saveNudges();
        st.scaleInput.value = 1;
        placeRef(host);
    }

    // CSS px per nudge unit: reference px for a specimen, canvas px for a stage.
    const cmpUnit = host => {
        const root = host._cmp.isStage ? $('.stage__canvas', host) : $('.spec__zoom', host);
        return probe(root).getBoundingClientRect().width / 100;
    };

    function placeRef(host) {
        const st = host._cmp;
        if (!st || st.mode === 'ui' || st.mode === 'ss13' || !st.img.complete || !st.img.naturalWidth || !shown(host)) return;
        const ref = st.refs[st.i];
        const none = { dx: 0, dy: 0, s: 1 };
        const moved = nudges[nudgeKey(st)] || none;
        st.reset.hidden = !moved.dx && !moved.dy && moved.s === 1;
        const n = st.mode === 'old' ? none : moved;
        const put = (k, x, y) => Object.assign(st.img.style, { width: st.img.naturalWidth * k + 'px', left: x + 'px', top: y + 'px' });
        if (st.isStage) {
            // Canvas px; the reference layer carries the same scale transform as the canvas.
            const cv = $('.stage__canvas', host);
            const p = local($(ref.to, cv) || cv, cv); // the character window is the canvas itself
            const k = 1 / ref.scale * n.s;
            const top = p.y - ref.at[1] * k + n.dy;
            put(k, p.x - ref.at[0] * k + n.dx, top);
            // A screenshot that runs past the canvas: grow the reference layer and the viewport to show it all.
            const extra = Math.max(0, Math.ceil(top + st.img.naturalHeight * k - stageSize(host)[1]));
            if (extra !== st.extra) {
                st.extra = extra;
                fitStage(host);
            }
            return;
        }
        // CSS px relative to the stage; in side-by-side the reference pane mirrors the stage's left half.
        const S = $('.spec__stage', host).getBoundingClientRect();
        const kz = cmpUnit(host);
        const r = $(ref.to, $('.spec__zoom', host)).getBoundingClientRect();
        const c = ref.corner === 'c' ? 0.5 : 0;
        const k = kz / ref.scale * n.s;
        put(k, r.left - S.left + r.width * c - ref.at[0] * k + n.dx * kz, r.top - S.top + r.height * c - ref.at[1] * k + n.dy * kz);
    }

    function wireRefDrag(host) {
        const st = host._cmp;
        let drag = null;
        st.layer.addEventListener('pointerdown', e => {
            if (st.mode === 'old') return;
            drag = { x: e.clientX, y: e.clientY, dx: nudgeOf(st).dx, dy: nudgeOf(st).dy, u: cmpUnit(host) };
            st.layer.setPointerCapture(e.pointerId);
            st.layer.style.cursor = 'grabbing';
            e.preventDefault();
        });
        st.layer.addEventListener('pointermove', e => {
            if (!drag) return;
            const n = nudgeOf(st);
            n.dx = drag.dx + (e.clientX - drag.x) / drag.u;
            n.dy = drag.dy + (e.clientY - drag.y) / drag.u;
            placeRef(host);
        });
        const end = () => {
            if (!drag) return;
            drag = null;
            st.layer.style.cursor = '';
            saveNudges();
        };
        st.layer.addEventListener('pointerup', end);
        st.layer.addEventListener('pointercancel', end);
        st.layer.addEventListener('dblclick', () => { if (st.mode !== 'old') resetNudge(host); });
    }

    // ══════════════════════════════════════════════════════════════════════
    // All elements: what each one is made of, read off the page
    // ══════════════════════════════════════════════════════════════════════
    // [family, [label, selector of the element that paints, class shown]]
    const PARTS = [
        ['slots and cells', [
            ['gear slot', '#el-slot .inventory-slot__well', '.inventory-slot'],
            ['hand, active', '#el-wide .inventory-slot--active .inventory-slot__well', '--wide --active'],
            ['hand', '#el-wide .inventory-slot:not(.inventory-slot--active) .inventory-slot__well', '--wide'],
            ['frame', '#el-frame .inventory-slot__well', '--frame'],
            ['frame, small', '#el-frame-sm .inventory-slot__well', '--frame --sm'],
            ['equipment frame', '#el-equipment .inventory-slot--frame:not(.inventory-slot--frameless) .inventory-slot__well', '--frame in .equipment-grid'],
            ['frame on the sheet', '#el-sheet .character-paperdoll__slot--belt .inventory-slot__well', '--frame --sm (sheet)'],
            ['storage cell', '#el-cell .storage-slot', '.storage-slot'],
            ['pile cell', '#el-pile .pile-picker__cell', '.pile-picker__cell'],
        ]],
        ['surfaces', [
            ['storage panel', '#el-panel .storage-panel', '.storage-panel'],
            ['search sheet', '#el-sheet .character-paperdoll', '.character-paperdoll'],
            ['pile plate', '#el-pile .pile-picker', '.pile-picker'],
        ]],
        ['radial', [
            ['disc', '#el-radial .radial-interaction-menu__disc', '__disc'],
            ['wedge', '#el-radial .radial-interaction-menu__wedge', '__wedge'],
        ]],
        ['menu controls', [
            ['tab', '#el-tabs .menu-tab:not(.menu-tab--selected):not(.menu-tab--disabled)', '.menu-tab'],
            ['tab, selected', '#el-tabs .menu-tab--selected', '--selected'],
            ['tab, disabled', '#el-tabs .menu-tab--disabled', '--disabled'],
            ['segmented option', '#el-fields .menu-segmented__option:not(.menu-segmented__option--selected)', '.menu-segmented__option'],
            ['segmented, selected', '#el-fields .menu-segmented__option--selected', '--selected'],
            ['text field', '#el-fields .menu-text-field', '.menu-text-field'],
            ['dropdown', '#el-fields .menu-dropdown', '.menu-dropdown'],
            ['export code', '#el-fields .menu-code', '.menu-code'],
            ['slider track', '#el-fields .menu-slider__tracker', '.menu-slider__tracker'],
            ['slider handle', '#el-fields .menu-slider__dragger', '.menu-slider__dragger'],
            ['rule', '#el-title .screen-rule', '.screen-rule'],
            ['button', '#el-buttons .menu-button:not(.menu-button--secondary)', '.menu-button'],
            ['button, secondary', '#el-buttons .menu-button--secondary', '--secondary'],
            ['style tile', '#el-picks .style-tile:not(.style-tile--selected)', '.style-tile'],
            ['style tile, selected', '#el-picks .style-tile--selected', '--selected'],
            ['scroller', '#el-picks .menu-scroller', '.menu-scroller'],
            ['preview frame', '#el-buttons .preview-frame', '.preview-frame'],
        ]],
    ];

    // Every --ui-* colour token by its computed colour, so a painted colour can be named.
    function tokenColours() {
        const names = new Set();
        const take = st => { for (let i = 0; i < st.length; i++) if (st[i].startsWith('--ui-')) names.add(st[i]); };
        for (const sheet of document.styleSheets) {
            let rules;
            try { rules = sheet.cssRules; } catch { continue; }
            for (const r of rules) if (r.selectorText === ':root') take(r.style);
        }
        const root = getComputedStyle(document.documentElement);
        const tmp = document.createElement('div');
        document.body.append(tmp);
        const map = new Map();
        [...names].sort().forEach(n => {
            tmp.style.color = '';
            tmp.style.color = root.getPropertyValue(n).trim();
            if (!tmp.style.color) return;
            const c = getComputedStyle(tmp).color;
            if (!map.has(c)) map.set(c, n);
        });
        tmp.remove();
        return map;
    }

    function refreshParts(table) {
        const tokens = tokenColours();
        // Browsers snap borders to whole device pixels at the specimen zoom (a 3 px border reads 2.5). Measure at a zoom
        // where one reference px is exactly 4 device px, then put the zoom back; nothing paints in between.
        const zooms = $$('#elements .spec__zoom').map(z => [z, z.style.zoom]);
        zooms.forEach(([z]) => { z.style.zoom = String(4 / (window.devicePixelRatio || 1)); });
        const num = v => Math.round(parseFloat(v) * 2) / 2;
        const clear = c => !c || c === 'none' || c === 'transparent' || /rgba\([^)]*,\s*0\)$/.test(c);
        const colour = c => {
            const cell = h('span', 'parts__colour');
            const sw = h('span', 'parts__sw');
            sw.style.background = `linear-gradient(${c}, ${c}), #8a8782`;
            cell.append(sw, h('span', '', { text: tokens.get(c) || '' }), h('span', 'parts__raw', { text: c.replace(/\s+/g, '') }));
            return cell;
        };
        table.textContent = '';
        const head = h('tr');
        ['element', 'class', 'size', 'fill', 'edge', 'radius', 'opacity'].forEach(t => head.append(h('th', '', { text: t })));
        table.append(head);
        PARTS.forEach(([family, rows]) => {
            const g = h('tr', 'parts__group');
            const th = h('th', '', { text: family });
            th.colSpan = 7;
            g.append(th);
            table.append(g);
            rows.forEach(([label, sel, cls]) => {
                const el = $(sel);
                const tr = h('tr');
                const td = (content, c) => {
                    const cell = h('td', c || '');
                    if (content instanceof Node) cell.append(content);
                    else cell.textContent = content;
                    tr.append(cell);
                };
                td(label);
                td(cls, 'parts__cls');
                if (!el) { td('—'); table.append(tr); return; }
                const s = getComputedStyle(el);
                const w = num(s.width);
                const hh = num(s.height);
                td(`${w} × ${hh}`);
                const svg = el.namespaceURI === SVG_NS;
                const fill = svg ? s.fill : s.backgroundColor;
                td(!svg && s.backgroundImage.includes('gradient') ? 'gradient' : clear(fill) ? '—' : colour(fill));
                const bw = num(s.borderTopWidth);
                if (bw > 0 && !clear(s.borderTopColor)) {
                    const e = h('span');
                    e.append(h('span', 'parts__bw', { text: bw + ' px' }), colour(s.borderTopColor));
                    td(e);
                } else td('—');
                const r = Math.round(parseFloat(s.borderTopLeftRadius) * 100) / 100;
                td(s.borderTopLeftRadius.includes('%') || (r > 0 && r >= Math.min(w, hh) / 2 - 0.5) ? 'round' : String(r));
                const op = parseFloat(s.opacity);
                td(op < 1 ? String(op) : '');
                table.append(tr);
            });
        });
        zooms.forEach(([z, v]) => { z.style.zoom = v; });
    }

    // ══════════════════════════════════════════════════════════════════════
    // Map editor (B): MapEditorView's tree, drawn with the bible's parts
    // The palette is the real one (MapEditorCatalog.asset, MapEditorSubTabs); tile thumbnails are stand-ins (.me-thumb),
    // since most tiles have no icon sprite yet. The world behind is a drawn stand-in for the station.
    // ══════════════════════════════════════════════════════════════════════
    const DEPT = {
        command: '#1652b7', security: '#b20500', engineering: '#ffd200', medical: '#34e2ec',
        science: '#831fc5', cargo: '#d68739', service: '#4dd465', civilian: '#b9b9b9',
    };
    const meIcon = n => 'MapEditor/' + n + '.svg';
    const words = s => s.replace(/([a-z])([A-Z0-9])/g, '$1 $2').replace(/([A-Z])([A-Z][a-z])/g, '$1 $2').toLowerCase();

    // Tools: id, glyph, hint label, hotkey (drawn in the cell's corner) or key chips (hint only), popover it opens.
    const ME_TOOLS = [
        [{ id: 'construct', icon: 'construct', label: 'construct', key: '1' }, { id: 'select', icon: 'select', label: 'select', key: '2' },
            { id: 'dropper', icon: 'dropper', label: 'dropper', key: '3' }, { id: 'delete', icon: 'trash', label: 'delete', key: '4' },
            { id: 'room', icon: 'room', label: 'room', key: '5' }],
        [{ id: 'undo', icon: 'undo', label: 'undo', keys: ['CTRL', 'Z'] }, { id: 'redo', icon: 'redo', label: 'redo', keys: ['CTRL', 'Y'] }],
        [{ id: 'save', icon: 'saveAs', label: 'save map', keys: ['CTRL', 'S'], pop: 'save' },
            { id: 'load', icon: 'openMap', label: 'load map', keys: ['CTRL', 'SHIFT', 'O'], pop: 'maps' }],
    ];
    // The view bar, top left: what's shown and how.
    const ME_VIEW_TOOLS = [
        [{ id: 'layers', icon: 'layers', label: 'layers', pop: 'layers' }, { id: 'settings', icon: 'settings', label: 'settings', pop: 'settings' }],
        [{ id: 'atmos', icon: 'pipe', label: 'atmos view' }, { id: 'power', icon: 'bolt', label: 'power view' }],
        [{ id: 'check', iconKey: 'Heroicons/Outline/Exclamation', label: 'map check', pop: 'check' }],
    ];
    // Under the camera dial: the camera's own reset.
    const ME_CAMERA_TOOLS = [[{ id: 'reset', icon: 'resetPosition', label: 'reset view' }]];
    const ME_TOOL_TABS = { construct: 1, room: 1 };

    // Palette: [mode, [sub-tab, its glyph, entries]]. An entry is Name, Family>Variant,Variant, and =thumb:arg for a
    // stand-in thumbnail; underscores are spaces. Entries without a thumb show the sub-tab's glyph.
    const ME_MODES = [
        ['upper', [
            ['floors', 'grid', 'TileGrey=floor:#8b8e92 TileGreyDark=floor:#55585d TileWhite=floor:#c6c8ca TileWood=floor:#8a5b3a TileKitchen=checker TileBar=floor:#5b2b30 TileReinforced=floor:#6c6f74 TilePlating=plating TileGrass=floor:#4e8a3c TileDirt1=floor:#6d5139 FancyCarpetRed=floor:#8c2626'],
            ['walls & windows', 'bracket', 'SteelWall=wall:#4a4e55 SteelWallReinforced=wall:#383c42 SteelWindow=window SteelWindowReinforced=window SteelGirder=girder SteelGirderPlated=girder'],
            ['doors', 'door', 'Airlock>Standard,Glass=door:#9aa0a6 Command_Airlock>Standard,Glass=door:#1652b7 Security_Airlock>Standard,Glass=door:#b20500 Engineering_Airlock>Standard,Glass=door:#ffd200 Medical_Airlock>Standard,Glass=door:#34e2ec Science_Airlock>Standard,Glass=door:#831fc5 Supply_Airlock>Standard,Glass=door:#d68739 Atmospherics_Airlock>Standard,Glass=door:#3fb8b0 Maintenance_Airlock>Standard,Glass=door:#6e6e6e Chemistry_Airlock>Standard,Glass=door:#e0812a Civilian_Airlock>Standard,Glass=door:#b9b9b9 Genetics_Airlock>Standard,Glass=door:#5a8de0 Surgery_Airlock>Standard,Glass=door:#9fd8dc Virology_Airlock>Standard,Glass=door:#6fbf5a ExternalAirlock=door:#c0392b'],
            ['wall mounts', 'pin', 'APC AirAlarm FireAlarm LightBulbFixture LightSwitch=render:Rendered/LightSwitch LightTubeFixture Mirror PosterHorizontal PosterVertical'],
            ['furniture', 'cube', 'DinnerBooth JukeboxBlueGreen Locker LockerSecure Office_Chair>Standard,Blue,Grey Plant>Earth,Exotic Plastic_Chair>Standard,Blue,Grey SecurityLocker Sink TableFrameSteel TableFrameWood TableGlass TablePoker TableSteel TableWood WaterCooler'],
            ['machines', 'settings', 'AtmosInjector AtmosMeter Blender ChemicalDispenser Cryotube DisposalBin DisposalOutlet FuelTank Gibber MachineFrame Microwave NukeCart PacManGenerator PowerCellCharger SMES Scrubber ScrubberIntake SleeperBed SlotMachine SolarPanel SolarTrackingBeacon TableBoozeDispenser VendorHotDrinks VendorRobustSoftdrinks VendorSecTech VendorYouTool Vent WaterTank'],
            ['decals', 'layers', 'DepartmentCorner'],
            ['floor paint', 'grid', 'Unpainted=paint:none Command=paint:command Security=paint:security Engineering=paint:engineering Medical=paint:medical Science=paint:science Cargo=paint:cargo Service=paint:service Civilian=paint:civilian'],
        ]],
        ['lower', [
            ['subfloor', 'dots9', 'Plenum=plating Catwalk=catwalk Lattice=lattice'],
            ['cables', 'bolt', 'Cables=cable'],
            ['gas pipes', 'pipe', 'AtmosPipesSupply=pipe:#3d7fd6 AtmosPipesWaste=pipe:#d64a3d AtmosPipesMixed=pipe:#9b6fd6 Surface_Pipe>Standard,Blue,Cyan,Green,Orange,Purple,Red,Yellow=pipe:#9aa0a6 AtmosManifold3 AtmosManifold4 Filter>Left,Right Inline_Filter>Left,Right Mixer>Left,Right AtmosPumpVolume AtmosValveDigital AtmosValveManual GasPump'],
            ['disposal pipes', 'trash', 'DisposalPipes=pipe:#8a7a52'],
        ]],
        ['items', [
            ['tools', 'settings', 'Crowbar Hatchet KitchenKnife Multitool ScrewdriverBlue ToolboxBlue=render:Rendered/ToolboxNote Welder Wirecutters Wrench'],
            ['materials & parts', 'cube', 'ElectricalCable ElectricalWire FloorTile FloorTileBar FloorTileGreyDark FloorTileKitchen FloorTileWhite FloorTileWood GlassReinforcedSheet GlassShard GlassSheet LightBulb LightBulbBroken LightTube LightTubeBroken MatterBin MicroLaser PowerCell PowerCellAdmin SteelGirderUnbolted SteelReinforcedSheet SteelRod SteelSheet WoodLog WoodPlank'],
            ['clothing', 'box', 'Backpack FacewearGasMask GloveInsulated JumpsuitBotany JumpsuitEngineer JumpsuitGrey JumpsuitSecurity ShoeHiTops ShoeJackboots Sunglasses SyndicateHardsuit SyndicateHardsuitHelmet SyndicateMagboots Toolbelt TruckerCap'],
            ['medical', 'cube', 'BrutePatch BurnPatch Gauze HealthScanner MedicalPatch Medkit PortableDefibrillator'],
            ['food & drink', 'box', 'DonkPocket Mug Soda_Can>Beeps_Soda,Beepy_Lime,Canned_Air,Canned_Laughter,Cola,Duke_Purple_Tea,Tonic'],
            ['devices', 'bolt', 'Boombox FlashlightBlue Headset HeadsetSecurity IDCard NuclearAuthenticationDisk PDA SecurityIDCard SecurityPDA'],
            ['weapons', 'bolt', 'C20R C4 Flamethrower IonRifle LaserRifle M4 SecurityPistol Stechkin StunBaton SyndicateBomb SyndicateBombBeacon SyndicateMiniBomb Taser X4'],
            ['misc', 'dots9', 'BikeHorn Doodad EmergencyOxygenTank OxygenTank PlasmaTank Poster'],
        ]],
        ['scripts', [
            ['spawn points', 'pin', 'Assistant=marker:External/delapouite/person.svg:#40bfff Security_Officer=marker:External/delapouite/police-officer-head.svg:#40bfff Nuclear_Operatives=marker:External/lorc/radioactive.svg:#ff5940'],
            ['rooms', 'grid', 'Medbay=area:#34e2ec Bridge=area:#1652b7 Hallway=area:#b9b9b9 Engineering=area:#ffd200 Brig=area:#b20500'],
            ['starting air', 'pipe', 'Gas_Source=marker:MapEditor/pipe.svg:#4de673 Line_Fill=marker:MapEditor/pipe.svg:#ffbf40 Room_Air=marker:MapEditor/pipe.svg:#b380ff'],
        ]],
    ].map(([mode, tabs]) => ({
        mode,
        tabs: tabs.map(([label, glyph, list]) => ({
            label, glyph,
            entries: list.split(' ').map(tok => {
                const [head, thumb = ''] = tok.split('=');
                const [name, vars] = head.split('>');
                return {
                    // Floors drop their asset names' "Tile" prefix: "TileGreyDark" reads "grey dark".
                    label: name.includes('_') ? name.replace(/_/g, ' ').toLowerCase() : words(name).replace(/^tile /, ''),
                    variants: vars ? vars.split(',').map(v => v.replace(/_/g, ' ').toLowerCase()) : null,
                    thumb,
                };
            }),
        })),
    }));

    const ME_LAYERS = ['subfloor', 'turfs', 'furniture', 'wall mounts', 'cables', 'gas pipes', 'disposals', 'floor decals', 'items', 'scripts', 'areas'];
    const ME_SETTINGS = [['auto subfloor', true], ['always power lights', false], ['player invincible', true], ['debug overlay', false]];
    const ME_CAMERA = [['field of view', 0.42, 50, 110, '°'], ['zoom speed', 0.45, 1, 10, ''], ['rotation speed', 0.34, 1, 10, '']];
    const ME_MAPS = [['classic-ministation', 'autosave'], ['metastation', ''], ['box-station', ''], ['test-atmos', '']];
    const ME_ISSUES = [
        { sev: 'error', title: 'offered jobs missing spawn markers', path: 'jobs', body: 'every offered job needs an authored spawn marker. add them under scripts → spawn points.', acts: ['show in palette'] },
        { sev: 'warning', title: 'air alarm at (14, 9) faces no room', path: 'rooms', body: 'so it controls nothing. check which way it faces.', acts: ['locate', 'ignore'] },
        { sev: 'warning', title: 'no apc powers this space', path: 'power', body: 'add an apc to that space, or paint it into a room under scripts → rooms.', acts: ['locate', 'ignore'] },
    ];
    // The camera dial's four verbs, clockwise from the top.
    const DIAL = [
        { id: 'zoom-in', icon: 'zoomIn', label: 'zoom in' }, { id: 'rotate-right', icon: 'rotateRight', label: 'rotate right' },
        { id: 'zoom-out', icon: 'zoomOut', label: 'zoom out' }, { id: 'rotate-left', icon: 'rotateLeft', label: 'rotate left' },
    ];

    const me = {
        mode: 0, tabs: [0, 0, 0, 0], tool: 'construct', picked: '0/0/0', variants: {}, search: '',
        size: 'normal', undo: 3, redo: 0, pop: null, view: null, rot: 0, zoom: 0,
        layers: Object.fromEntries(ME_LAYERS.map(l => [l, l !== 'scripts' && l !== 'areas'])),
        settings: Object.fromEntries(ME_SETTINGS), check: { filter: 'all', open: -1, ignored: new Set() },
    };

    // ── The camera dial: the radial menu's disc, hub and wedge at 80 px. Also built by the states page (data-point). ──
    function buildCameraDial(el) {
        const d = h('div', 'map-editor-camera-dial');
        d.append(h('div', 'map-editor-camera-dial__ring'));
        const cs = getComputedStyle(document.documentElement);
        const size = parseFloat(cs.getPropertyValue('--ui-dial'));
        const hub = parseFloat(cs.getPropertyValue('--ui-dial-hub'));
        const wedge = radialWedge(size, hub / 2 - 1, 90);
        wedge.setAttribute('class', 'map-editor-camera-dial__wedge');
        d.append(wedge);
        const r = (hub / 2 + size / 2) / 2 / size * 100; // the middle of the band, as % of the dial
        DIAL.forEach((v, i) => {
            const a = i * Math.PI / 2;
            const b = h('div', 'map-editor-camera-dial__btn', { style: { left: 50 + Math.sin(a) * r + '%', top: 50 - Math.cos(a) * r + '%' } });
            b.title = v.label;
            b.append(h('div', 'map-editor-camera-dial__btn-icon', { icon: meIcon(v.icon) }));
            d.append(b);
        });
        const open = h('div', 'map-editor-camera-dial__open');
        open.title = 'camera options';
        open.append(h('div', 'map-editor-camera-dial__open-icon', { icon: meIcon('camera') }));
        d.append(open);
        const point = i => {
            d.classList.toggle('map-editor-camera-dial--pointing', i >= 0);
            d.dataset.pointing = i >= 0 ? DIAL[i].id : '';
            if (i >= 0) wedge.style.rotate = i * 90 + 'deg';
        };
        const fixed = DIAL.findIndex(v => v.label === el.dataset.point);
        if (el.dataset.point) point(fixed);
        else {
            // The quadrant under the pointer, on the band (not the hub): the whole band is the button, as on the radial.
            d.addEventListener('pointermove', e => {
                const b = d.getBoundingClientRect();
                const dx = e.clientX - b.left - b.width / 2;
                const dy = e.clientY - b.top - b.height / 2;
                const rr = Math.hypot(dx, dy) / (b.width / 2);
                point(rr < hub / size || rr > 1 ? -1 : Math.round(Math.atan2(dx, -dy) / (Math.PI / 2) + 4) % 4);
            });
            d.addEventListener('pointerleave', () => point(-1));
        }
        el.replaceWith(d);
        return d;
    }

    const ME_CARET = { right: 'left', left: 'right', down: 'up' }; // which edge of the plate the caret sits on

    function meStrip(group, opens) {
        const s = h('div', 'storage-panel map-editor-toolbar-strip' + (opens === 'down' ? ' map-editor-toolbar-strip--horizontal' : ''));
        group.forEach(t => {
            const wrap = h('div', 'map-editor-toolbar-btn-wrap');
            const btn = h('div', 'storage-slot map-editor-icon-btn');
            btn.dataset.tool = t.id;
            btn.append(h('div', 'map-editor-icon-btn__icon', { icon: t.iconKey || meIcon(t.icon) }));
            if (t.key) {
                btn.append(h('div', 'map-editor-icon-btn__key', { text: t.key }));
                btn.classList.add('map-editor-icon-btn--tool-' + t.id); // colour coding
            }
            const hint = h('div', 'map-editor-toolbar-hint map-editor-toolbar-hint--opens-' + opens);
            hint.append(h('div', 'map-editor-caret map-editor-caret--' + ME_CARET[opens]));
            hint.append(h('div', 'map-editor-toolbar-hint__label', { text: t.label }));
            (t.keys || (t.key ? [t.key] : [])).forEach(k => hint.append(h('div', 'map-editor-key', { text: k })));
            wrap.append(btn, hint);
            s.append(wrap);
        });
        return s;
    }

    function meEntry(key) {
        const [m, t, i] = key.split('/').map(Number);
        const tab = ME_MODES[m].tabs[t];
        return { m, t, i, tab, e: tab.entries[i] };
    }

    // The slot's icon: a real render, a department colour, a tinted marker glyph, a stand-in thumbnail, or the
    // sub-tab's glyph at the empty-slot alpha.
    function meIconOf(e, tab, variant) {
        const [kind, a, b] = e.thumb.split(':');
        if (kind === 'render') return h('div', 'map-editor-slot__icon', { icon: a });
        if (kind === 'paint') {
            const p = h('div', 'map-editor-slot__icon map-editor-slot__icon--paint');
            if (a === 'none') p.classList.add('me-unpainted');
            else p.style.backgroundColor = DEPT[a];
            return p;
        }
        if (kind === 'marker') {
            // web-only tint (mask). USS: the glyph as background-image, -unity-background-image-tint-color: <colour>.
            const p = h('div', 'map-editor-slot__icon map-editor-slot__icon--marker me-tint');
            p.style.backgroundColor = b;
            p.style.webkitMaskImage = p.style.maskImage = cssUrl(a);
            return p;
        }
        if (kind) {
            const p = h('div', 'me-thumb me-thumb--' + kind);
            if (a) p.style.setProperty('--c', a);
            if (kind === 'pipe' && variant && variant !== 'standard') p.style.setProperty('--c', variant);
            if (kind === 'door' && variant === 'glass') p.classList.add('me-thumb--glass');
            return p;
        }
        return h('div', 'map-editor-slot__icon map-editor-slot__icon--glyph', { icon: meIcon(tab.glyph) });
    }

    function meSlot(key) {
        const { tab, e } = meEntry(key);
        const vi = me.variants[key] || 0;
        const variant = e.variants ? e.variants[vi] : null;
        const s = h('div', 'map-editor-slot');
        s.dataset.entry = key;
        s.title = variant ? `${e.label}: ${variant} (V / Shift+V for the next variant)` : e.label;
        s.classList.toggle('map-editor-slot--active', me.picked === key);
        const frame = h('div', 'map-editor-slot__icon-frame');
        frame.append(meIconOf(e, tab, variant));
        s.append(frame);
        const label = h('div', 'map-editor-slot__label', { text: e.label });
        if (variant) {
            s.classList.add('map-editor-slot--family');
            frame.append(h('div', 'map-editor-slot__variant', { text: variant }));
            frame.append(h('div', 'map-editor-slot__badge', { text: `${vi + 1}/${e.variants.length}` }));
            [['previous', '‹', -1], ['next', '›', 1]].forEach(([cls, glyph, step]) => {
                const c = h('div', 'map-editor-slot__cycle map-editor-slot__cycle--' + cls, { text: glyph });
                c.dataset.cycle = step;
                c.title = step < 0 ? 'previous variant (Shift+V)' : 'next variant (V)';
                frame.append(c);
            });
        }
        s.append(label);
        return s;
    }

    function meRenderLibrary(root) {
        const mode = ME_MODES[me.mode];
        const bottom = $('.map-editor-bottom-row', root);
        bottom.classList.toggle('map-editor-bottom-row--min', me.size === 'min');
        bottom.classList.toggle('map-editor-bottom-row--max', me.size === 'max');
        // Colour coding: the open category colours the library's lines.
        ME_MODES.forEach((m, i) => bottom.classList.toggle('map-editor-bottom-row--' + m.mode, i === me.mode));
        $$('.map-editor-mode-tab', root).forEach((t, i) => t.classList.toggle('menu-tab--selected', i === me.mode));
        $$('[data-size]', root).forEach(b => b.classList.toggle('map-editor-header-icon-btn--active', b.dataset.size === me.size));
        const row = $('.map-editor-subcat-row', root);
        row.replaceChildren(...mode.tabs.map((t, i) => {
            const tab = h('div', 'map-editor-subcat-tab', { text: t.label });
            tab.dataset.subtab = i;
            tab.classList.toggle('map-editor-subcat-tab--active', !me.search && i === me.tabs[me.mode]);
            return tab;
        }));
        const grid = $('.map-editor-grid', root);
        const q = me.search.trim().toLowerCase();
        let keys;
        if (q) {
            keys = [];
            ME_MODES.forEach((m, mi) => m.tabs.forEach((t, ti) => t.entries.forEach((e, ei) => {
                if ((e.label + ' ' + (e.variants || []).join(' ')).includes(q)) keys.push(`${mi}/${ti}/${ei}`);
            })));
        } else {
            const ti = me.tabs[me.mode];
            keys = mode.tabs[ti].entries.map((_, ei) => `${me.mode}/${ti}/${ei}`);
        }
        grid.replaceChildren(...(keys.length ? keys.map(meSlot)
            : [h('div', 'map-editor-stub-message', { text: q ? `no matches for "${q}" in any tab.` : 'nothing here yet.' })]));
    }

    // The hint bar's text, as MapEditorViewModel.UpdateHint words it; [KEY] draws as a key chip.
    function meHintText() {
        const { tab, e } = meEntry(me.picked);
        const variant = e.variants ? ' · [V] variant' : '';
        // Shorter than the shipped strings, so they fit the bar beside Map Check.
        if (me.tool === 'select') return 'select: click a tile to inspect it';
        if (me.tool === 'dropper') return 'dropper: click a placed object to copy it';
        if (me.tool === 'delete') return `delete ${ME_MODES[me.mode].tabs[me.tabs[me.mode]].label}: drag a line, [SHIFT] drag a rectangle`;
        if (me.tool === 'room') return 'room: steel wall and grey floor · drag a rectangle';
        if (tab.label === 'floor paint') return `${e.label}: click a square, [SHIFT] drag a rectangle, [CTRL] erases`;
        if (tab.label === 'wall mounts') return 'point at a wall face to place it · [R] turns it' + variant;
        if (tab.label === 'doors') return 'click a wall or a gap in one · [R] turns the door' + variant;
        if (ME_MODES[meEntry(me.picked).m].mode === 'items') return 'click to place the item' + variant;
        if (['floors', 'subfloor'].includes(tab.label)) return 'drag places a line · [SHIFT] drag fills a rectangle' + variant;
        return 'drag places a line · [SHIFT] drag fills a rectangle · [R] turns' + variant;
    }

    function meRenderHint(root) {
        const bar = $('.map-editor-hint', root);
        bar.replaceChildren(...meHintText().split(/(\[[A-Z]+\])/).filter(Boolean).map(part => /^\[[A-Z]+\]$/.test(part)
            ? h('div', 'map-editor-key', { text: part.slice(1, -1) })
            : h('span', 'map-editor-hint__text', { text: part.replace(/^ | $/g, ' ') })));
    }

    function meRenderTools(root) {
        $$('[data-tool]', root).forEach(b => {
            const id = b.dataset.tool;
            b.classList.toggle('map-editor-icon-btn--active', id === me.tool || id === me.view || (!!me.pop && id === meTools[me.pop]));
            b.classList.toggle('map-editor-icon-btn--disabled', (id === 'undo' && !me.undo) || (id === 'redo' && !me.redo));
        });
        $('.map-editor-camera-dial__open', root).classList.toggle('map-editor-camera-dial__open--active', me.pop === 'camera');
        // Colour coding: the tool colours the hint bar's edge.
        ME_TOOLS[0].forEach(t => root.classList.toggle('map-editor-root--tool-' + t.id, t.id === me.tool));
        const live = meLiveIssues();
        const worst = live.some(x => x.sev === 'error') ? 'map-check__danger' : live.length ? 'map-check__warning' : '';
        const cell = $('[data-tool="check"]', root);
        let dot = $('.map-editor-icon-btn__alert', cell);
        if (!dot) cell.append(dot = h('div', 'map-editor-icon-btn__alert'));
        dot.className = 'map-editor-icon-btn__alert ' + worst;
        dot.style.display = worst ? '' : 'none';
    }
    const meTools = { save: 'save', maps: 'load', layers: 'layers', settings: 'settings', check: 'check' };

    const meLiveIssues = () => ME_ISSUES.map((x, i) => ({ ...x, i })).filter(x => !me.check.ignored.has(x.i));

    function meRenderCheck(root) {
        const panel = $('.map-check', root);
        if (!panel) return; // closed
        const live = meLiveIssues();
        const errors = live.filter(x => x.sev === 'error').length;
        const warnings = live.length - errors;
        const c = me.check;
        const badge = (n, cls, text) => {
            const b = h('div', 'map-check__badge');
            b.append(h('div', 'map-check__dot ' + cls), document.createTextNode(text));
            return n ? b : null;
        };
        const head = h('div', 'map-check__header');
        head.append(h('div', 'map-check__title', { text: 'map check' }));
        [badge(errors, 'map-check__danger', `${errors} ${errors === 1 ? 'error' : 'errors'}`),
            badge(warnings, 'map-check__warning', String(warnings)),
            badge(!live.length, 'map-check__success', 'clear')].forEach(b => b && head.append(b));
        const close = h('div', 'map-editor-popover-close', { text: '×' });
        close.dataset.close = '';
        head.append(close);
        const filters = h('div', 'menu-segmented map-check__filters');
        [['all', 'all', live.length], ['error', 'errors', errors], ['warning', 'warnings', warnings]].forEach(([k, label, n]) => {
            const o = h('div', 'menu-segmented__option', { text: `${label} ${n}` });
            o.dataset.filter = k;
            o.classList.toggle('menu-segmented__option--selected', c.filter === k);
            filters.append(o);
        });
        const list = h('div', 'map-check__issues');
        live.filter(x => c.filter === 'all' || x.sev === c.filter).forEach(x => {
            const row = h('div', 'map-check__issue' + (c.open === x.i ? ' map-check__issue--open' : ''));
            row.dataset.issue = x.i;
            row.append(h('div', 'map-check__dot ' + (x.sev === 'error' ? 'map-check__danger' : 'map-check__warning')));
            const body = h('div', 'map-check__issue-body');
            body.append(h('div', 'map-check__issue-text', { text: x.title }));
            body.append(h('div', 'map-check__issue-path', { text: c.open === x.i ? x.body : x.path }));
            const acts = h('div', 'map-check__actions');
            x.acts.forEach(a => {
                const b = h('div', 'map-check__action', { text: a });
                b.dataset.act = a;
                acts.append(b);
            });
            body.append(acts);
            row.append(body);
            list.append(row);
        });
        if (!list.children.length) list.append(h('div', 'map-check__issue-path', { text: 'no issues.', style: { padding: '8px 12px' } }));
        const foot = h('div', 'map-check__footer' + (errors ? ' map-check__footer--danger' : ''),
            { text: errors ? 'errors block round start.' : 'map is playable.' });
        panel.replaceChildren(head, filters, list, foot);
    }

    // ── Popovers ──
    const ME_POP_TITLES = { layers: 'layer view mode', settings: 'map editor settings', camera: 'camera options', maps: 'map selection', save: 'save map' };

    function meSwitchRow(label, on, data) {
        const row = h('div', 'map-editor-switch-row');
        row.append(h('div', 'map-editor-switch-row__label', { text: label }));
        const sw = h('div', 'map-editor-switch' + (on ? ' map-editor-switch--on' : ''));
        Object.assign(sw.dataset, data);
        sw.append(h('div', 'map-editor-switch__thumb'));
        row.append(sw);
        return row;
    }

    function meSliderValue([, , lo, hi, unit], v) {
        return Math.round(lo + (hi - lo) * v) + unit;
    }

    function meBuildPopover(key) {
        if (key === 'check') {
            // Map Check's panel is the popover's window; meRenderCheck fills it.
            const pop = h('div', 'map-editor-popover map-editor-popover--check');
            pop.dataset.pop = key;
            pop.append(h('div', 'storage-panel map-editor-popover-window map-check'));
            return pop;
        }
        const pop = h('div', 'map-editor-popover' + (key === 'maps' || key === 'save' ? ' map-editor-popover--wide' : ''));
        pop.dataset.pop = key;
        const win = h('div', 'storage-panel map-editor-popover-window');
        const head = h('div', 'map-editor-popover-window__header');
        head.append(h('div', 'map-editor-window__title', { text: ME_POP_TITLES[key] }));
        const close = h('div', 'map-editor-popover-close', { text: '×' });
        close.dataset.close = '';
        head.append(close);
        const body = h('div', 'map-editor-popover-window__body');
        if (key === 'layers') ME_LAYERS.forEach(l => body.append(meSwitchRow(l, me.layers[l], { layer: l })));
        if (key === 'settings') ME_SETTINGS.forEach(([l]) => body.append(meSwitchRow(l, me.settings[l], { setting: l })));
        if (key === 'camera') ME_CAMERA.forEach(row => {
            const r = h('div', 'map-editor-slider-row');
            const top = h('div', 'map-editor-slider-row__header');
            const value = h('div', 'map-editor-slider-row__value', { text: meSliderValue(row, row[1]) });
            top.append(h('div', 'map-editor-slider-row__label', { text: row[0] }), value);
            const sl = h('div', 'menu-slider');
            sl.dataset.value = row[1];
            sl.append(h('div', 'menu-slider__tracker'), h('div', 'menu-slider__fill'), h('div', 'menu-slider__dragger'));
            // wireSliders moves the dragger; this keeps the value label in step.
            const sync = () => { row[1] = Number(sl.dataset.value); value.textContent = meSliderValue(row, row[1]); };
            sl.addEventListener('pointerdown', sync);
            sl.addEventListener('pointermove', sync);
            r.append(top, sl);
            body.append(r);
        });
        if (key === 'maps' || key === 'save') {
            if (key === 'save') {
                const field = h('div', 'menu-field');
                field.style.marginBottom = '10px';
                const input = h('input', 'menu-text-field');
                input.placeholder = 'Map name';
                input.value = 'classic-ministation';
                input.spellcheck = false;
                field.append(input);
                body.append(field);
                body.append(h('div', 'map-editor-map-badge', { text: 'or save over:', style: { marginBottom: '2px' } }));
            }
            ME_MAPS.forEach(([name, badge]) => {
                const row = h('div', 'map-editor-map-row');
                row.dataset.map = name;
                row.append(h('div', 'map-editor-map-name', { text: name }), h('div', 'map-editor-map-badge', { text: badge }));
                body.append(row);
            });
            // The popover's one action, so the primary plate: the secondary one is lost on the dark floating surface.
            const btn = h('div', 'menu-button');
            btn.dataset.popAct = key === 'maps' ? 'new map' : 'save';
            btn.style.alignSelf = 'flex-end';
            btn.append(h('div', 'menu-button__tip'), h('div', 'menu-button__text', { text: key === 'maps' ? 'new map' : 'save' }));
            body.append(btn);
        }
        win.append(head, body);
        pop.append(win);
        return pop;
    }

    // Beside its button, top-aligned to it, with a caret on the button's centre: left-column popovers open to the
    // right, the rest to the left (MapEditorView.PlacePopover). Kept inside the screen.
    function mePlacePopover(root, pop, anchor, side) {
        const cv = $('#me-canvas');
        const a = local(anchor, cv);
        const edge = local(anchor.closest('.map-editor-toolbar-strip') || anchor, cv);
        const w = pop.offsetWidth;
        const hgt = pop.offsetHeight;
        const caret = h('div', 'map-editor-caret map-editor-caret--' + ME_CARET[side]);
        if (side === 'down') {
            // Under the bar, centred on the button where it fits; the caret stays on the button's centre.
            const left = Math.max(16, Math.min(a.x + a.w / 2 - w / 2, 1200 - 16 - w));
            pop.style.top = edge.y + edge.h + 22.5 + 'px';
            pop.style.left = left + 'px';
            caret.style.left = a.x + a.w / 2 - left + 'px';
        } else {
            const top = Math.max(16, Math.min(a.y - 6, 675 - 16 - hgt));
            pop.style.top = top + 'px';
            pop.style.left = (side === 'right' ? edge.x + edge.w + 22.5 : edge.x - 22.5 - w) + 'px';
            caret.style.top = a.y + a.h / 2 - top + 'px';
        }
        pop.append(caret);
    }

    function meOpenPopover(root, key, anchor) {
        $$('.map-editor-popover', root).forEach(p => p.remove());
        me.pop = me.pop === key ? null : key;
        if (me.pop) {
            const pop = meBuildPopover(key);
            $('.me-popover-layer', root).append(pop);
            if (key === 'check') meRenderCheck(root);
            $$('.menu-slider', pop).forEach(sl => {
                setSlider(sl, Number(sl.dataset.value));
                const fromEvent = e => {
                    const r = sl.getBoundingClientRect();
                    setSlider(sl, (e.clientX - r.left) / r.width);
                };
                sl.addEventListener('pointerdown', e => { sl.setPointerCapture(e.pointerId); sl.classList.add('menu-slider--dragging'); fromEvent(e); }, true);
                sl.addEventListener('pointermove', e => { if (sl.hasPointerCapture(e.pointerId)) fromEvent(e); }, true);
                sl.addEventListener('pointerup', () => sl.classList.remove('menu-slider--dragging'));
            });
            mePlacePopover(root, pop, anchor, { camera: 'left', layers: 'right', settings: 'right', check: 'right' }[key] || 'down');
        }
        meRenderTools(root);
    }

    // ── Toast ──
    let meToastTimer = 0;
    function meToast(root, text) {
        const t = $('.map-editor-toast', root);
        t.textContent = text;
        t.classList.add('map-editor-toast--shown');
        clearTimeout(meToastTimer);
        meToastTimer = setTimeout(() => t.classList.remove('map-editor-toast--shown'), 2200);
    }

    // ══ The world: a drawn stand-in for the station under the free camera ══
    // ' ' space, '.' floor, '#' wall, 'W' window, 'D' airlock, 'p' plating, '+' lattice; m c e s = floor painted
    // medical, command, engineering, security (every square of the tile).
    const ME_MAP = [
        '',
        '   ##W#W###    ###W#W#W###',
        '   #mm.mmm#    #ccc...ccc#',
        '   #m.....#    #c.......c#',
        '   W......#    W.........W',
        '   #m.....#    #c.......c#',
        '   #mm.mmm#    #ccc...ccc#',
        '   ####D#########D####D###',
        '   #.....................#',
        '   W.....................W',
        '   ####D#####D########D###',
        '   #eeeeee#  ppppppp #sss#',
        '   #e....e#  ppppppp #s.s#',
        '   #eeeeee#  +++++++ #sss#',
        '   ########          #####',
    ];
    const ME_T = 40;
    const ME_AREAS = [['medbay', 4, 2, 6, 5, DEPT.medical], ['bridge', 16, 2, 9, 5, DEPT.command], ['hallway', 4, 8, 21, 2, DEPT.civilian],
        ['engineering', 4, 11, 6, 3, DEPT.engineering], ['brig', 22, 11, 3, 3, DEPT.security]];
    const ME_PAINT = { m: DEPT.medical, c: DEPT.command, e: DEPT.engineering, s: DEPT.security };
    // Ghosts per tool, in tiles: [x, y, w, h]. The construct ghost is a Shift-drag fill on the plating.
    const ME_GHOST = [13, 11, 7, 3];

    function meWorldSvg() {
        const at = (r, c) => (ME_MAP[r] || '')[c] || ' ';
        const isWall = ch => ch === '#' || ch === 'W';
        const out = { space: [], subfloor: [], cables: [], pipes: [], turfs: [], decals: [], mounts: [], areas: [], scripts: [] };
        // Stars, from a fixed seed so the sky doesn't change between loads.
        let seed = 7;
        const rnd = () => (seed = (seed * 16807) % 2147483647) / 2147483647;
        for (let i = 0; i < 140; i++) out.space.push(`<circle cx="${(rnd() * 1200).toFixed(1)}" cy="${(rnd() * 675).toFixed(1)}" r="${(0.4 + rnd() * 0.9).toFixed(2)}" fill="#fff" opacity="${(0.15 + rnd() * 0.5).toFixed(2)}"/>`);
        ME_MAP.forEach((line, r) => [...line].forEach((ch, c) => {
            const x = c * ME_T;
            const y = r * ME_T;
            if (ch === ' ') return;
            if (ch === '+') {
                out.subfloor.push(`<path d="M${x} ${y}L${x + ME_T} ${y + ME_T}M${x + ME_T} ${y}L${x} ${y + ME_T}M${x} ${y + 20}H${x + ME_T}" stroke="#6b7078" stroke-width="2" opacity="0.7"/>`);
                return;
            }
            // Plating under everything that stands on the grid.
            out.subfloor.push(`<rect x="${x}" y="${y}" width="${ME_T}" height="${ME_T}" fill="#3d4147"/><rect x="${x + 1}" y="${y + 1}" width="${ME_T - 2}" height="${ME_T - 2}" fill="none" stroke="#2c2f34" stroke-width="2"/>`
                + [[6, 6], [34, 6], [6, 34], [34, 34]].map(([dx, dy]) => `<circle cx="${x + dx}" cy="${y + dy}" r="1.6" fill="#596068"/>`).join(''));
            if (ch === 'p') return;
            if (isWall(ch)) {
                out.turfs.push(`<rect x="${x}" y="${y}" width="${ME_T}" height="${ME_T}" fill="#30343a"/><rect x="${x + 3}" y="${y + 3}" width="${ME_T - 6}" height="${ME_T - 6}" fill="#4d525a"/>`);
                if (ch === 'W') {
                    const across = isWall(at(r, c - 1)) || isWall(at(r, c + 1));
                    out.turfs.push(across ? `<rect x="${x}" y="${y + 14}" width="${ME_T}" height="12" fill="#6fb6d6" opacity="0.75"/>`
                        : `<rect x="${x + 14}" y="${y}" width="12" height="${ME_T}" fill="#6fb6d6" opacity="0.75"/>`);
                }
                return;
            }
            // A floor tile: 2 × 2 squares, as the floor shader draws it; painted tiles take a department colour.
            const paint = ME_PAINT[ch];
            for (let q = 0; q < 4; q++) {
                const sx = x + (q % 2) * 20;
                const sy = y + (q >> 1) * 20;
                out.turfs.push(`<rect x="${sx}" y="${sy}" width="20" height="20" fill="${paint ? 'url(#me-paint-' + ch + ')' : '#7f8287'}"/><path d="M${sx + 1} ${sy + 19}V${sy + 1}H${sx + 19}" stroke="#fff" stroke-opacity="0.13" fill="none"/><path d="M${sx + 1} ${sy + 19}H${sx + 19}V${sy + 1}" stroke="#000" stroke-opacity="0.2" fill="none"/>`);
            }
            if (ch === 'D') {
                const across = isWall(at(r, c - 1)) && isWall(at(r, c + 1));
                out.turfs.push(across
                    ? `<rect x="${x}" y="${y + 9}" width="${ME_T}" height="22" fill="#8e949b"/><rect x="${x}" y="${y + 9}" width="${ME_T}" height="4" fill="#d9b23a"/><path d="M${x + 20} ${y + 9}V${y + 31}" stroke="#3a3e44" stroke-width="2"/>`
                    : `<rect x="${x + 9}" y="${y}" width="22" height="${ME_T}" fill="#8e949b"/><rect x="${x + 9}" y="${y}" width="4" height="${ME_T}" fill="#d9b23a"/><path d="M${x + 9} ${y + 20}H${x + 31}" stroke="#3a3e44" stroke-width="2"/>`);
            }
        }));
        // Cables and pipes, under the floors: they show on the plating, or everywhere with turfs off.
        out.cables.push('<path d="M170 328H990M540 328V500H780M290 328V110M900 328V500" stroke="#e8c547" stroke-width="3" fill="none"/>');
        out.pipes.push('<path d="M170 344H990M780 344V110" stroke="#3d7fd6" stroke-width="5" fill="none"/><path d="M170 360H990M250 360V110M620 360V470" stroke="#d64a3d" stroke-width="5" fill="none"/>');
        // Wall mounts: light fixtures on the inner faces, an APC in the hallway.
        [[6, 1, 's'], [20, 1, 's'], [10, 8, 'n'], [18, 8, 'n'], [6, 14, 'n']].forEach(([c, r, face]) => {
            const x = c * ME_T + 10;
            const y = face === 's' ? (r + 1) * ME_T - 1 : r * ME_T - 5;
            out.mounts.push(`<rect x="${x}" y="${y}" width="20" height="6" rx="1" fill="#f3ead2"/>`);
        });
        out.mounts.push('<rect x="560" y="315" width="16" height="10" fill="#2b2f35" stroke="#15171a"/><circle cx="572" cy="320" r="2" fill="#7ee07a"/>');
        // Areas: each room's tint and name.
        ME_AREAS.forEach(([name, c, r, w, hh, col]) => out.areas.push(`<rect x="${c * ME_T}" y="${r * ME_T}" width="${w * ME_T}" height="${hh * ME_T}" fill="${col}" fill-opacity="0.22" stroke="${col}" stroke-width="2"/><text x="${c * ME_T + 8}" y="${r * ME_T + 18}" fill="#fff" font-family="Kode Mono, monospace" font-size="12">${name}</text>`));
        // Scripts: job spawn pins (blue) and an operative pin (red).
        [[8, 8, '#40bfff'], [13, 9, '#40bfff'], [21, 8, '#ff5940']].forEach(([c, r, col]) => out.scripts.push(`<circle cx="${c * ME_T + 20}" cy="${r * ME_T + 20}" r="11" fill="${col}" fill-opacity="0.35" stroke="${col}" stroke-width="2"/><circle cx="${c * ME_T + 20}" cy="${r * ME_T + 16}" r="3" fill="${col}"/><path d="M${c * ME_T + 14} ${r * ME_T + 27}a6 6 0 0 1 12 0" fill="${col}"/>`));
        const paints = Object.entries(ME_PAINT).map(([k, col]) => `<pattern id="me-paint-${k}" width="20" height="20" patternUnits="userSpaceOnUse"><rect width="20" height="20" fill="#7f8287"/><rect width="20" height="20" fill="${col}" opacity="0.45"/></pattern>`).join('');
        const g = (layer, items) => `<g data-layer="${layer}">${items.join('')}</g>`;
        return `<defs>${paints}<radialGradient id="me-vignette" cx="50%" cy="45%" r="75%"><stop offset="55%" stop-color="#000" stop-opacity="0"/><stop offset="100%" stop-color="#000" stop-opacity="0.55"/></radialGradient></defs>`
            + `<rect width="1200" height="675" fill="#05060a"/>${g('space', out.space)}`
            + `<g class="me-world__station">${g('subfloor', out.subfloor)}${g('cables', out.cables)}${g('gas pipes', out.pipes)}${g('turfs', out.turfs)}${g('wall mounts', out.mounts)}${g('areas', out.areas)}${g('scripts', out.scripts)}<g class="me-ghost"></g></g>`
            + '<rect width="1200" height="675" fill="url(#me-vignette)" pointer-events="none"/>';
    }

    // The ghost follows the tool: a floor fill for construct, walls round a floor for room, red cells for delete, an
    // outline on one object for select and dropper. The cursor badge (UI) gives a drag's size.
    function meRenderWorld(root) {
        const cv = root.parentElement; // the world and the cursor badge sit under the UI layer
        const svg = $('.me-world', cv);
        const station = $('.me-world__station', svg);
        const s = Math.pow(1.18, me.zoom);
        station.style.transform = `rotate(${me.rot * 90}deg) scale(${s})`;
        const lower = ME_MODES[me.mode].mode === 'lower' && me.tabs[me.mode] > 0; // cables, gas pipes, disposals hide turfs
        $$('[data-layer]', svg).forEach(gl => {
            const l = gl.dataset.layer;
            const on = l === 'space' || (l === 'turfs' ? me.layers.turfs && !lower : me.layers[l] !== false);
            gl.style.display = on ? '' : 'none';
        });
        svg.classList.toggle('me-world--atmos', me.view === 'atmos');
        svg.classList.toggle('me-world--power', me.view === 'power');
        const [gx, gy, gw, gh] = ME_GHOST;
        const cell = (c, r, kind) => {
            const fill = kind === 'del' ? 'rgb(235,98,82)' : '#fff';
            const fo = kind === 'wall' ? 0.34 : kind === 'del' ? 0.3 : 0.16;
            return `<rect x="${c * ME_T + 2}" y="${r * ME_T + 2}" width="${ME_T - 4}" height="${ME_T - 4}" rx="3" fill="${fill}" fill-opacity="${fo}" stroke="${fill}" stroke-opacity="0.75" stroke-width="1.5"/>`;
        };
        let ghost = '';
        let size = '';
        if (me.tool === 'construct' || me.tool === 'delete' || me.tool === 'room') {
            const rows = me.tool === 'room' ? gh : 2;
            for (let r = gy; r < gy + rows; r++) for (let c = gx; c < gx + gw; c++) {
                const border = r === gy || r === gy + rows - 1 || c === gx || c === gx + gw - 1;
                ghost += cell(c, r, me.tool === 'delete' ? 'del' : me.tool === 'room' && border ? 'wall' : 'floor');
            }
            size = `${gw} × ${rows}`;
        } else ghost = `<rect x="${13 * ME_T - 2}" y="${10 * ME_T - 2}" width="${ME_T + 4}" height="${ME_T + 4}" rx="4" fill="none" stroke="#fff" stroke-width="2"/>`;
        $('.me-ghost', svg).innerHTML = ghost;
        // The badge rides at the cursor, the drag's top-right corner here, through the camera's turn and zoom.
        const badge = $('.map-editor-cursor-badge', cv);
        badge.style.display = size ? '' : 'none';
        badge.textContent = size;
        const px = (gx + gw) * ME_T - 600;
        const py = gy * ME_T - 337.5;
        const a = me.rot * Math.PI / 2;
        badge.style.left = 600 + s * (px * Math.cos(a) - py * Math.sin(a)) + 4 + 'px';
        badge.style.top = 337.5 + s * (px * Math.sin(a) + py * Math.cos(a)) - 24 + 'px';
    }

    function meRender(root) {
        meRenderTools(root);
        meRenderLibrary(root);
        // The toast sits 12 px above the library, whatever its size.
        $('.map-editor-toast', root).style.bottom = 16 + $('.map-editor-bottom-row', root).offsetHeight + 12 + 'px';
        meRenderHint(root);
        meRenderCheck(root);
        meRenderWorld(root);
    }

    function buildMapEditor() {
        const cv = $('#me-canvas');
        if (!cv) return;
        const svg = document.createElementNS(SVG_NS, 'svg');
        svg.setAttribute('class', 'me-world');
        svg.setAttribute('viewBox', '0 0 1200 675');
        svg.innerHTML = meWorldSvg();
        cv.append(svg);
        cv.append(h('div', 'map-editor-cursor-badge'));

        const root = h('div', 'layer map-editor-root');
        const top = h('div', 'map-editor-region map-editor-region--top');
        ME_TOOLS.forEach(g => top.append(meStrip(g, 'down')));

        const right = h('div', 'map-editor-region map-editor-region--top-right');
        const col = h('div', 'map-editor-right-column');
        const dial = h('div');
        col.append(dial);
        ME_CAMERA_TOOLS.forEach(g => col.append(meStrip(g, 'left')));
        const views = h('div', 'map-editor-region map-editor-region--top-left');
        ME_VIEW_TOOLS.forEach(g => views.append(meStrip(g, 'right')));
        right.append(col);

        const bottom = h('div', 'map-editor-region map-editor-region--bottom map-editor-bottom-row');
        const rail = h('div', 'map-editor-mode-rail');
        ME_MODES.forEach((m, i) => {
            const t = h('div', 'menu-tab map-editor-mode-tab map-editor-mode-tab--' + m.mode, { text: m.mode });
            t.dataset.mode = i;
            rail.append(t);
        });
        const lib = h('div', 'storage-panel map-editor-library');
        const head = h('div', 'map-editor-library-header');
        const search = h('div', 'map-editor-search');
        search.append(h('div', 'map-editor-search-icon', { icon: meIcon('search') }));
        const input = h('input', 'map-editor-search-field');
        input.placeholder = 'search every tab';
        input.spellcheck = false;
        search.append(input);
        const btns = h('div', 'map-editor-library-header__buttons');
        [['min', 'chevronDown', 'minimize panel'], ['max', 'chevronUp', 'expand panel']].forEach(([k, icon, tip]) => {
            const b = h('div', 'map-editor-header-icon-btn');
            b.dataset.size = k;
            b.title = tip;
            b.append(h('div', 'map-editor-header-icon-btn__icon', { icon: meIcon(icon) }));
            btns.append(b);
        });
        head.append(h('div', 'map-editor-subcat-row'), search, btns);
        const scroll = h('div', 'map-editor-grid-scroll');
        scroll.append(h('div', 'map-editor-grid'));
        lib.append(head, scroll);
        bottom.append(rail, lib);

        root.append(h('div', 'map-editor-hint'), views, top, right, bottom, h('div', 'map-editor-toast'), h('div', 'me-popover-layer'));
        cv.append(root);
        buildCameraDial(dial);
        meRender(root);

        input.addEventListener('input', () => { me.search = input.value; meRenderLibrary(root); });
        input.addEventListener('focus', () => search.classList.add('map-editor-search--focus'));
        input.addEventListener('blur', () => search.classList.remove('map-editor-search--focus'));

        root.addEventListener('click', e => {
            const t = e.target;
            const tool = t.closest('[data-tool]');
            if (tool) {
                const id = tool.dataset.tool;
                const spec = [...ME_TOOLS, ...ME_VIEW_TOOLS, ...ME_CAMERA_TOOLS].flat().find(x => x.id === id);
                if (spec.pop) return meOpenPopover(root, spec.pop, tool);
                if (id === 'undo' || id === 'redo') {
                    const from = id === 'undo' ? 'undo' : 'redo';
                    if (!me[from]) return;
                    me[from]--;
                    me[from === 'undo' ? 'redo' : 'undo']++;
                    meToast(root, id === 'undo' ? 'undid: place grey floor × 14' : 'redid: place grey floor × 14');
                } else if (id === 'reset') {
                    me.rot = 0;
                    me.zoom = 0;
                } else if (id === 'atmos' || id === 'power') me.view = me.view === id ? null : id;
                else me.tool = id;
                return meRender(root);
            }
            const dialEl = t.closest('.map-editor-camera-dial');
            if (dialEl) {
                if (t.closest('.map-editor-camera-dial__open')) return meOpenPopover(root, 'camera', dialEl);
                const verb = dialEl.dataset.pointing;
                if (verb === 'zoom-in') me.zoom = Math.min(me.zoom + 1, 3);
                if (verb === 'zoom-out') me.zoom = Math.max(me.zoom - 1, -2);
                if (verb === 'rotate-left') me.rot--;
                if (verb === 'rotate-right') me.rot++;
                return meRenderWorld(root);
            }
            if (t.closest('[data-close]')) return meOpenPopover(root, me.pop);
            const sw = t.closest('.map-editor-switch');
            if (sw) {
                const on = !sw.classList.contains('map-editor-switch--on');
                sw.classList.toggle('map-editor-switch--on', on);
                if (sw.dataset.layer) me.layers[sw.dataset.layer] = on;
                if (sw.dataset.setting) me.settings[sw.dataset.setting] = on;
                return meRenderWorld(root);
            }
            const mapRow = t.closest('[data-map]');
            if (mapRow) {
                meToast(root, me.pop === 'save' ? `saved over ${mapRow.dataset.map}` : `loading ${mapRow.dataset.map}…`);
                return meOpenPopover(root, me.pop);
            }
            const popAct = t.closest('[data-pop-act]');
            if (popAct) {
                const name = $('.map-editor-popover input', root);
                meToast(root, popAct.dataset.popAct === 'save' ? `saved ${name ? name.value : 'map'}` : 'new map: an empty station');
                return meOpenPopover(root, me.pop);
            }
            const mode = t.closest('[data-mode]');
            if (mode) {
                me.mode = Number(mode.dataset.mode);
                me.search = input.value = '';
                return meRender(root);
            }
            const sub = t.closest('[data-subtab]');
            if (sub) {
                me.tabs[me.mode] = Number(sub.dataset.subtab);
                me.search = input.value = ''; // a tab click clears the search
                return meRender(root);
            }
            const size = t.closest('[data-size]');
            if (size) {
                me.size = me.size === size.dataset.size ? 'normal' : size.dataset.size;
                return meRender(root);
            }
            const slot = t.closest('[data-entry]');
            if (slot) {
                const key = slot.dataset.entry;
                const cyc = t.closest('[data-cycle]');
                const { m, t: ti, e: entry } = meEntry(key);
                if (cyc) me.variants[key] = ((me.variants[key] || 0) + Number(cyc.dataset.cycle) + entry.variants.length) % entry.variants.length;
                me.picked = key;
                // A pick opens the entry's own tab, and from select, dropper or delete switches to construct.
                me.mode = m;
                me.tabs[m] = ti;
                if (!ME_TOOL_TABS[me.tool]) me.tool = 'construct';
                return meRender(root);
            }
            const issue = t.closest('[data-issue]');
            const act = t.closest('[data-act]');
            if (act && issue) {
                const i = Number(issue.dataset.issue);
                if (act.dataset.act === 'ignore') me.check.ignored.add(i);
                if (act.dataset.act === 'show in palette') {
                    me.mode = 3;
                    me.tabs[3] = 0;
                    me.picked = '3/0/0';
                }
                if (act.dataset.act === 'locate') meToast(root, 'camera moved to (14, 9)');
                return meRender(root);
            }
            if (issue) {
                me.check.open = me.check.open === Number(issue.dataset.issue) ? -1 : Number(issue.dataset.issue);
                return meRenderCheck(root);
            }
            const filter = t.closest('[data-filter]');
            if (filter) {
                me.check.filter = filter.dataset.filter;
                return meRenderCheck(root);
            }
        });

        // The editor's hotkeys while the pointer is over it: 1-5 pick a tool, V / Shift+V cycle the held family.
        let over = false;
        cv.addEventListener('pointerenter', () => { over = true; });
        cv.addEventListener('pointerleave', () => { over = false; });
        document.addEventListener('keydown', e => {
            if (!over || e.target.closest('input') || e.ctrlKey || e.metaKey || e.altKey) return;
            const n = Number(e.key);
            if (n >= 1 && n <= 5) {
                me.tool = ME_TOOLS[0][n - 1].id;
                meRender(root);
            } else if (e.key.toLowerCase() === 'v') {
                const { e: entry } = meEntry(me.picked);
                if (!entry.variants) return;
                me.variants[me.picked] = ((me.variants[me.picked] || 0) + (e.shiftKey ? -1 : 1) + entry.variants.length) % entry.variants.length;
                meRender(root);
            } else if (e.key === 'Escape' && me.pop) meOpenPopover(root, me.pop);
        });
    }

    // ══════════════════════════════════════════════════════════════════════
    // Main menu: MainMenuView's tree (and PlayerSettingsPanel's) in the map editor's look
    // ══════════════════════════════════════════════════════════════════════
    // The menu's only wallpaper (owner, 2026-11-21): no random pick, rotation or video.
    const MM_WALLPAPER = 'Clownin';
    const MM_TRACKS = ['Breach', 'Gateway to the Forest', 'Space Theme', "Spaceman's Lullaby", 'Title 1', 'Title 2', 'Title 3'];
    // Sample servers. The addresses are documentation ranges; the LAN one is main-menu.md's example C.
    const MM_SERVERS = [
        { id: 'sandbox', name: 'RE:SS3D Sandbox', address: 'sandbox.ss3d.space:1151', state: 'ok', players: '12/32', ping: '38 ms' },
        { id: 'night', name: 'Night shift', address: '203.0.113.24:1151', state: 'full', players: '16/16', ping: '64 ms' },
        { id: 'friday', name: 'Friday build test', address: '198.51.100.7:7777', state: 'update', players: '3/16', ping: '112 ms' },
        { id: 'lan', name: 'LAN party', address: '192.168.1.20:1151', state: 'offline', players: '—', ping: '—' },
    ];
    const MM_STATUS = {
        ok: ['Online', 'ok', ''],
        full: ['Full', 'warn', 'warn'],
        update: ['Needs v0.5.0 — update', 'info', ''],
        offline: ['Offline', 'danger', 'danger'],
    };
    // One chip per state MainMenuView can show (MainMenuPreviewWindow's sample states, roughly).
    const MM_STATES = {
        'home': {},
        'first launch': { first: true },
        'no name': { name: '' },
        'update': { update: true },
        'join': { screen: 'servers' },
        'details': { screen: 'servers', expanded: 'sandbox' },
        'refused': { screen: 'servers', refused: true },
        'settings': { screen: 'settings' },
        'connecting': { overlay: 'connect', step: 1 },
        'failed': { overlay: 'connect', step: 1, failed: true },
        'connection lost': { overlay: 'connect', lost: true },
        'hosting': { overlay: 'host', step: 0 },
        'updating': { overlay: 'update', step: 0 },
    };
    const MM_STEPS = {
        connect: ['Contacting server', 'Checking version', 'Loading world', 'Logging in'],
        host: ['Starting host', 'Loading world', 'Opening lobby'],
        update: ['Downloading update', 'Keeping maps and settings', 'Restarting'],
    };
    const MM_OFF_ON = ['Off', 'On'];
    const MM_SETTINGS = {
        display: {
            intro: 'Changes apply right away. Resolution and window mode ask before they stick, and revert after 15 s if not kept.',
            groups: [
                ['Screen', [
                    { key: 'resolution', label: 'Resolution', select: ['2560 × 1440', '1920 × 1080', '1600 × 900', '1280 × 720'] },
                    { key: 'windowMode', label: 'Window mode', seg: ['Fullscreen', 'Borderless', 'Windowed'] },
                    { key: 'vsync', label: 'VSync', seg: MM_OFF_ON },
                    { key: 'frameCap', label: 'Frame cap', seg: ['Off', '30', '60', '120', '144', '240'],
                        locked: s => s.vsync === 1, note: s => (s.vsync === 1 ? 'Not used while VSync is on.' : '') },
                ]],
                ['Rendering', [
                    { key: 'quality', label: 'Quality preset', seg: ['Low', 'Medium', 'High', 'Ultra'],
                        note: () => 'Shadow distance, shadow resolution and similar.' },
                    { key: 'renderScale', label: 'Render scale', seg: ['100 %', '77 %', '67 %', '50 %'] },
                    { key: 'upscaler', label: 'Upscaler', seg: ['STP', 'FSR 1', 'Bilinear'],
                        note: s => (s.renderScale === 0 ? 'Only upscales below 100 % render scale.' : '') },
                    { key: 'aa', label: 'Anti-aliasing', seg: ['Off', 'FXAA', 'SMAA', 'TAA'] },
                ]],
                ['Interface', [
                    { key: 'uiScale', label: 'UI scale', slider: [75, 150, ' %'], note: () => 'Applies when you let go.' },
                    { key: 'showFps', label: 'Show FPS counter', seg: MM_OFF_ON },
                    { key: 'showLog', label: 'Show log indicator', seg: MM_OFF_ON,
                        note: () => 'On-screen error and warning count, for bug reports.' },
                    { key: 'compactStorage', label: 'Compact storage panels', seg: MM_OFF_ON,
                        note: () => 'On by default. The grid alone: no name, weight or close button; a slot’s open button opens and closes its panel.' },
                ]],
            ],
        },
        audio: {
            intro: 'Changes apply right away.',
            groups: [
                ['Volume', ['Master', 'Music', 'SFX', 'Ambience', 'Personal'].map(l => ({ key: 'vol' + l, label: l, slider: [0, 100, ' %'] }))],
                ['Muting', [
                    { key: 'muteAll', label: 'Mute all', seg: MM_OFF_ON, note: () => 'Silences output. Levels stay as set.' },
                    { key: 'muteUnfocused', label: 'Mute when window unfocused', seg: MM_OFF_ON },
                ]],
                ['Main menu', [
                    { key: 'menuMusic', label: 'Menu music', seg: MM_OFF_ON, note: () => 'Plays on the main menu and in the lobby.' },
                ]],
            ],
        },
        controls: {
            intro: 'Click an action, then press a key or mouse button 3–5. Esc or a second click cancels. Taking a key another action uses swaps the two.',
            binds: [
                ['Movement', [['Move up', 'W'], ['Move left', 'A'], ['Move down', 'S'], ['Move right', 'D'], ['Run', 'Shift']]],
                ['Hands', [['Swap hands', 'X'], ['Drop', 'Q'], ['Throw', 'R'], ['Use in hand', 'Z']]],
                ['Communication', [['Talk', 'T'], ['Radio', 'Y'], ['Emote', 'M']]],
                ['Map Editor', [['Open the editor', 'B'], ['Rotate', 'R'], ['Undo', 'Ctrl + Z']]],
            ],
        },
    };
    const MM_SETTING_DEFAULTS = {
        resolution: '1920 × 1080', windowMode: 1, vsync: 1, frameCap: 0, quality: 2, renderScale: 0, upscaler: 0, aa: 3,
        uiScale: 100, showFps: 0, showLog: 0, compactStorage: 1, volMaster: 80, volMusic: 50, volSFX: 80, volAmbience: 70, volPersonal: 80,
        muteAll: 0, muteUnfocused: 0, menuMusic: 1,
    };
    const MM_BASE = {
        screen: 'home', overlay: null, step: 0, failed: false, lost: false, first: false, update: false, refused: false,
        expanded: null, name: 'Spessman', port: '1151', advanced: false, address: '', music: true, track: 0, volume: 0.5,
        tab: 'display', listening: null,
    };
    const mm = { ...MM_BASE, chip: 'home', settings: { ...MM_SETTING_DEFAULTS, windowMode: 0, quality: 3 } };
    let mmTimer = 0;

    function mmText(parent, text, cls) {
        const e = h('div', 'main-menu__text' + (cls ? ' ' + cls : ''), { text });
        parent.append(e);
        return e;
    }

    function mmEl(parent, cls) {
        const e = h('div', cls);
        parent.append(e);
        return e;
    }

    // A white glyph tinted by its CSS background colour (web-only mask; USS: background-image and
    // -unity-background-image-tint-color).
    function mmGlyph(parent, cls, key) {
        const e = mmEl(parent, cls);
        const u = cssUrl('Heroicons/Outline/' + key);
        e.style.webkitMaskImage = u;
        e.style.maskImage = u;
        return e;
    }

    const MM_NAV_ICONS = { join: 'GlobeAlt', local: 'Server', settings: 'Cog', quit: 'Logout' };
    // A server's state as its icon (main-menu__state-icon--*); the Checking one spins in game.
    const MM_STATE_ICONS = { ok: ['online', 'StatusOnline'], full: ['full', 'UserGroup'], update: ['update', 'CloudDownload'],
        offline: ['offline', 'StatusOffline'] };
    // The dialog's kind sets its colour (--op): hosting ok, joining info, updating warn, lost or failed danger.
    const MM_OP_ICONS = { host: 'Server', join: 'GlobeAlt', update: 'CloudDownload', lost: 'StatusOffline', failed: 'Exclamation' };
    const MM_STEP_ICONS = { active: 'Refresh', done: 'Check', failed: 'X' };
    let mmOverlayShown = false;
    let mmLastShare = 0;

    function mmButton(parent, text, cls, action, arg) {
        const b = mmText(parent, text, 'main-menu__button' + (cls ? ' ' + cls : ''));
        if (action) b.dataset.mm = action;
        if (arg) b.dataset.arg = arg;
        return b;
    }

    function mmInput(parent, field, value, cls, placeholder, password) {
        const i = h('input', 'main-menu__input' + (cls ? ' ' + cls : ''));
        i.value = value;
        i.spellcheck = false;
        i.dataset.field = field;
        if (placeholder) i.placeholder = placeholder;
        if (password) i.type = 'password';
        parent.append(i);
        return i;
    }

    function mmSlider(parent, value, cls, key) {
        const s = h('div', 'menu-slider ' + cls);
        s.append(h('div', 'menu-slider__tracker'), h('div', 'menu-slider__fill'), h('div', 'menu-slider__dragger'));
        s.dataset.mmSlider = key;
        parent.append(s);
        setSlider(s, value);
        return s;
    }

    function mmSidebar(root) {
        const hasName = mm.name.trim() !== '';
        const side = mmEl(root, 'main-menu__sidebar');
        side.id = 'sidebar';
        const logo = mmEl(side, 'main-menu__logo');
        logo.style.backgroundImage = cssUrl('Logos/SS3DLogo');

        if (mm.update) {
            const up = mmEl(side, 'main-menu__update');
            const head = mmEl(up, 'main-menu__row');
            mmEl(head, 'main-menu__dot main-menu__dot--info');
            mmText(head, 'New version available', 'main-menu__update-title');
            mmText(up, 'v0.5.0 is out; this is v0.4.2. 1 server in your list needs it.', 'main-menu__banner-copy');
            const row = mmEl(up, 'main-menu__row');
            mmButton(row, 'Update and restart', 'main-menu__button--accent', 'overlay', 'update');
            mmText(row, 'Keeps maps and settings', 'main-menu__hint main-menu__beside');
        }

        const id = mmEl(side, 'main-menu__identity');
        mmText(id, 'Name', 'main-menu__eyebrow');
        mmInput(id, 'name', mm.name, '', 'Your name');
        if (!hasName) mmText(id, 'Enter a name to join or play.', 'main-menu__hint main-menu__hint--warning');
        else if (mm.first) mmText(id, "Taken from this computer's user name. Change it any time.", 'main-menu__hint');

        const nav = mmEl(side, 'main-menu__navigation');
        let joinSub = 'Recent, public or direct connect';
        if (!hasName) joinSub = 'Needs a name';
        else if (mm.first) joinSub = 'Paste an address from Discord';
        else joinSub = 'Last played: ' + MM_SERVERS[0].name;
        const selected = mm.screen === 'servers' ? 'join' : mm.screen === 'settings' ? 'settings' : null;
        const row = (parent, name, title, sub, extra) => {
            const r = mmEl(parent, 'main-menu__nav main-menu__nav--' + name + (extra ? ' ' + extra : ''));
            r.dataset.mm = name;
            mmGlyph(r, 'main-menu__nav-icon', MM_NAV_ICONS[name]);
            if (sub == null) {
                r.classList.add('main-menu__title');
                mmText(r, title, '');
            } else {
                const text = mmEl(r, 'main-menu__nav-text');
                mmText(text, title, 'main-menu__title');
                mmText(text, sub, 'main-menu__nav-subtitle');
            }
            if (selected === name) r.classList.add('main-menu__nav--selected');
            r.append(h('div', 'main-menu__nav-tip'));
            return r;
        };
        const join = row(nav, 'join', 'Join a server', joinSub, selected ? '' : 'main-menu__button--accent');
        const localRow = mmEl(nav, 'main-menu__local-row');
        const local = row(localRow, 'local', 'Play locally', hasName ? 'Host on this computer' : 'Needs a name');
        if (!hasName) [join, local].forEach(r => r.classList.add('main-menu__nav--disabled'));
        const adv = mmEl(localRow, 'main-menu__advanced');
        adv.dataset.mm = 'advanced';
        if (mm.advanced) adv.classList.add('main-menu__advanced--open');
        mmText(adv, 'Port', 'main-menu__advanced-label');
        mmText(adv, mm.port || '—', 'main-menu__advanced-port');
        if (mm.advanced) {
            const port = mmEl(nav, 'main-menu__port');
            mmText(port, 'Port', 'main-menu__eyebrow');
            mmInput(port, 'port', mm.port, 'main-menu__port-input');
            mmText(port, 'Friends on your network join on this port.', 'main-menu__hint');
        }
        row(nav, 'settings', 'Settings');
        row(nav, 'quit', 'Quit');

        mmEl(side, 'main-menu__spacer');
        const music = mmEl(side, 'main-menu__music' + (mm.music ? '' : ' main-menu__music--off'));
        const toggle = mmEl(music, 'main-menu__music-toggle' + (mm.music ? ' main-menu__music-toggle--on' : ''));
        toggle.dataset.mm = 'music';
        toggle.title = mm.music ? 'Turn music off' : 'Turn music on';
        toggle.append(h('div', 'main-menu__music-icon', { icon: 'Heroicons/Solid/MusicNote' }));
        const text = mmEl(music, 'main-menu__music-text');
        mmText(text, 'Music', 'main-menu__music-eyebrow');
        mmText(text, mm.music ? MM_TRACKS[mm.track] : 'Off', 'main-menu__music-title');
        const next = mmEl(music, 'main-menu__music-next');
        next.dataset.mm = 'next';
        next.title = 'Next track';
        next.append(h('div', 'main-menu__music-icon', { icon: 'Heroicons/Solid/FastForward' }));
        mmSlider(music, mm.volume, 'main-menu__music-volume', 'volume');

        const foot = mmEl(side, 'main-menu__footer');
        const a = mmEl(foot, 'main-menu__row main-menu__spread');
        mmText(a, 'v0.4.2 pre-alpha', 'main-menu__fine');
        mmText(a, 'Discord', 'main-menu__link').dataset.mm = 'discord';
        const b = mmEl(foot, 'main-menu__row');
        mmText(b, 'Wallpapers:', 'main-menu__fine');
        mmText(b, 'RE:SS3D art contributors', 'main-menu__link').dataset.mm = 'credits';
    }

    function mmServer(parent, s, primary) {
        const hasName = mm.name.trim() !== '';
        const [status, , tone] = MM_STATUS[s.state];
        const card = mmEl(parent, 'main-menu__server');
        const row = mmEl(card, 'main-menu__server-row');
        const [stateIcon, stateKey] = MM_STATE_ICONS[s.state];
        mmGlyph(row, 'main-menu__state-icon main-menu__state-icon--' + stateIcon, stateKey);
        const id = mmEl(row, 'main-menu__server-identity');
        mmText(id, s.name, 'main-menu__server-name');
        mmText(id, s.address, 'main-menu__server-address');
        mmText(row, status, 'main-menu__status' + (tone ? ' main-menu__status--' + tone : ''));
        mmText(row, s.players, 'main-menu__players' + (s.state === 'full' ? ' main-menu__players--warn' : ''));
        mmText(row, s.ping, 'main-menu__ping');
        const actions = mmEl(row, 'main-menu__actions');
        const open = mm.expanded === s.id;
        mmText(actions, open ? 'Hide' : 'Details', 'main-menu__details-button').dataset.mm = 'details';
        actions.lastChild.dataset.arg = s.id;
        const update = s.state === 'update';
        let cls = update ? 'main-menu__button--blue' : primary ? 'main-menu__button--accent' : '';
        if (!hasName || s.state === 'full' || s.state === 'offline') cls += ' main-menu__button--disabled';
        mmButton(actions, update ? 'Update' : 'Join', cls, update ? 'overlay' : 'join-server', update ? 'update' : s.id);
        if (mm.refused && s.state === 'full') {
            const r = mmEl(card, 'main-menu__refusal');
            mmText(r, 'The server is full. You can try again when a slot opens.', '');
            mmText(r, '2 min ago', 'main-menu__fine');
        }
        if (open) {
            const d = mmEl(card, 'main-menu__details');
            const line = key => {
                const l = mmEl(d, 'main-menu__detail-row');
                mmText(l, key, 'main-menu__detail-key');
                return l;
            };
            mmInput(line('Name'), 'server-name', s.name, 'main-menu__detail-value');
            mmText(line('Address'), s.address, 'main-menu__detail-text');
            const tok = line('Admin token');
            mmInput(tok, 'token', '', 'main-menu__detail-value', 'Optional', true);
            mmText(tok, 'Show', 'main-menu__details-button').dataset.mm = 'show-token';
            const foot = mmEl(d, 'main-menu__details-footer');
            mmText(foot, 'Saved automatically. The token is sent when joining; admins join like everyone else.', 'main-menu__hint');
            mmButton(foot, 'Remove', 'main-menu__button--danger', 'toast', 'In game: the server leaves your recent list');
        }
    }

    function mmServers(panel) {
        const hasName = mm.name.trim() !== '';
        const head = mmEl(panel, 'main-menu__header');
        mmText(head, 'Join a server', 'main-menu__title');
        mmEl(head, 'main-menu__header-spacer');
        mmText(head, 'Checked 12 s ago', 'main-menu__fine');
        const refresh = mmEl(head, 'main-menu__icon-btn');
        refresh.title = 'Refresh';
        refresh.dataset.mm = 'toast';
        refresh.dataset.arg = 'In game: every server is asked again';
        refresh.append(h('div', 'main-menu__icon-btn__icon', { icon: 'Heroicons/Solid/Refresh' }));
        mmText(head, 'Esc', 'main-menu__key');
        const close = mmText(head, '×', 'main-menu__icon-btn');
        close.dataset.mm = 'back';
        close.title = 'Back';

        const scroll = mmEl(panel, 'main-menu__server-scroll');
        const content = mmEl(scroll, 'main-menu__server-content');
        const direct = mmEl(content, 'main-menu__section');
        if (mm.first) {
            direct.classList.add('main-menu__first');
            mmText(direct, 'Paste a server address', 'main-menu__first-title');
            mmText(direct, 'Server addresses are shared in the SS3D Discord. Copy one there and paste it here; the menu remembers it after the first join.', 'main-menu__first-copy');
        } else {
            mmText(direct, 'Direct connect', 'main-menu__eyebrow');
        }
        const dr = mmEl(direct, 'main-menu__direct-row');
        mmInput(dr, 'address', mm.address, 'main-menu__address', mm.first ? 'address or address:port' : 'Paste address or address:port');
        const can = hasName && mm.address.trim() !== '';
        mmButton(dr, 'Connect', 'main-menu__button--accent' + (can ? '' : ' main-menu__button--disabled'), 'connect');
        if (mm.first) mmText(direct, 'Open the SS3D Discord', 'main-menu__link').dataset.mm = 'discord';

        const recent = mm.first ? [] : MM_SERVERS;
        const section = (title, list, count, empty) => {
            const sec = mmEl(content, 'main-menu__section');
            const hd = mmEl(sec, 'main-menu__row main-menu__spread main-menu__section-heading');
            mmText(hd, title, 'main-menu__eyebrow');
            mmText(hd, count, 'main-menu__fine');
            if (!list.length) {
                const e = mmEl(sec, 'main-menu__empty');
                mmText(e, empty[0], 'main-menu__empty-title');
                mmText(e, empty[1], 'main-menu__hint');
                return;
            }
            const cols = mmEl(sec, 'main-menu__server-heading');
            [['Server', 'main-menu__server-identity'], ['Status', 'main-menu__status'], ['Players', 'main-menu__players'],
                ['Ping', 'main-menu__ping'], ['', 'main-menu__actions']].forEach(([t, c]) => mmText(cols, t, c));
            let primary = true;
            list.forEach(s => {
                mmServer(sec, s, primary && s.state === 'ok');
                if (s.state === 'ok') primary = false;
            });
        };
        section('Recent', recent, recent.length + ' / 5', ['No recent servers', 'Servers you join show up here, newest first. The last five are kept.']);
        section('Public', [], '0', ['No public servers yet', 'The project lists servers here once they go public. Until then, addresses are shared on Discord.']);
    }

    // PlayerSettingsPanel: the main menu mounts it with its header; the lobby's Settings tab without (showHeader).
    function mmSettings(panel, opts = {}) {
        const sp = mmEl(panel, 'settings-theme settings-panel');
        if (opts.header !== false) {
            const head = mmEl(sp, 'settings-panel__header');
            mmText(head, 'Settings', 'settings-panel__title');
            mmText(head, opts.context || 'Main menu', 'settings-panel__context');
            mmEl(head, 'settings-panel__spacer');
            mmText(head, 'Esc', 'main-menu__key');
            mmButton(head, 'Back', '', 'back');
        }

        const tabs = mmEl(sp, 'settings-panel__tabs');
        Object.keys(MM_SETTINGS).forEach(k => {
            const t = mmText(tabs, k, 'settings-panel__tab' + (mm.tab === k ? ' settings-panel__tab--active' : ''));
            t.dataset.mm = 'tab';
            t.dataset.arg = k;
        });
        const scroll = mmEl(sp, 'settings-panel__scroll');
        const content = mmEl(scroll, 'settings-panel__content');
        const def = MM_SETTINGS[mm.tab];
        const intro = mmEl(content, 'settings-panel__intro-row');
        mmText(intro, def.intro, 'settings-panel__intro');
        mmButton(intro, 'Reset ' + mm.tab, '', 'reset');
        const s = mm.settings;

        if (def.binds) {
            const grid = mmEl(content, 'settings-panel__bind-grid');
            def.binds.forEach(([title, rows]) => {
                const g = mmEl(grid, 'settings-panel__bind-group');
                mmText(g, title, 'settings-panel__group-title');
                rows.forEach(([label, key]) => {
                    const r = mmEl(g, 'settings-panel__row');
                    const copy = mmEl(r, 'settings-panel__row-copy');
                    mmText(copy, label, 'settings-panel__row-label');
                    const listening = mm.listening === label;
                    if (listening) mmText(copy, 'Esc or click again to cancel', 'settings-panel__note-text');
                    const cap = mmText(r, listening ? 'Press a key' : key, 'settings-panel__keycap' + (listening ? ' settings-panel__keycap--listening' : ''));
                    cap.dataset.mm = 'listen';
                    cap.dataset.arg = label;
                });
            });
            return;
        }

        def.groups.forEach(([title, rows]) => {
            const g = mmEl(content, 'settings-panel__group');
            mmText(g, title, 'settings-panel__group-title');
            rows.forEach(d => {
                const r = mmEl(g, 'settings-panel__row');
                const copy = mmEl(r, 'settings-panel__row-copy');
                const line = mmEl(copy, 'settings-panel__row-line');
                mmText(line, d.label, 'settings-panel__row-label');
                if (s[d.key] !== MM_SETTING_DEFAULTS[d.key]) mmEl(line, 'settings-panel__changed').title = 'Changed from default';
                const note = d.note && d.note(s);
                if (note) mmText(copy, note, 'settings-panel__note-text');
                const ctl = mmEl(r, 'settings-panel__control');
                if (d.seg) {
                    const segs = mmEl(ctl, 'settings-panel__segments' + (d.locked && d.locked(s) ? ' settings-panel__segments--locked' : ''));
                    d.seg.forEach((label, i) => {
                        const on = (d.locked && d.locked(s) ? 0 : s[d.key]) === i;
                        const o = mmText(segs, label, 'settings-panel__segment' + (on ? ' settings-panel__segment--on' : ''));
                        if (!(d.locked && d.locked(s))) {
                            o.dataset.mm = 'seg';
                            o.dataset.arg = d.key + ':' + i;
                        }
                    });
                } else if (d.select) {
                    const dd = mmEl(ctl, 'menu-dropdown settings-panel__select');
                    mmText(dd, s[d.key], 'menu-dropdown__value');
                    mmEl(dd, 'menu-dropdown__arrow');
                    const list = mmEl(dd, 'menu-dropdown__list');
                    d.select.forEach(v => mmText(list, v, 'menu-dropdown__item'));
                } else if (d.slider) {
                    const [lo, hi, unit] = d.slider;
                    mmSlider(ctl, (s[d.key] - lo) / (hi - lo), 'settings-panel__slider', d.key);
                    const v = mmText(ctl, s[d.key] + unit, 'settings-panel__slider-value');
                    v.dataset.valueFor = d.key;
                }
            });
        });
    }

    function mmOverlay(root) {
        let kind = mm.overlay === 'connect' ? 'join' : mm.overlay;
        if (mm.lost) kind = 'lost';
        else if (mm.failed) kind = 'failed';
        // In game the dialog stays and its classes change; here it is rebuilt each step, so it eases in only when it
        // first shows (--in a frame later, as MainMenuView does).
        const ov = mmEl(root, 'main-menu__overlay main-menu__overlay--' + kind + (mmOverlayShown ? ' main-menu__overlay--in' : ''));
        ov.id = 'overlay';
        if (!mmOverlayShown) {
            mmOverlayShown = true;
            requestAnimationFrame(() => requestAnimationFrame(() => ov.classList.add('main-menu__overlay--in')));
        }
        const dlg = mmEl(ov, 'main-menu__dialog');
        const head = mmEl(dlg, 'main-menu__header');
        let title = 'Connecting';
        if (mm.overlay === 'update') title = 'Update and restart';
        else if (mm.overlay === 'host') title = 'Starting local session';
        else if (mm.lost) title = 'Connection lost';
        mmGlyph(head, 'main-menu__op-icon', MM_OP_ICONS[kind]);
        mmText(head, title, 'main-menu__title');
        const labels = MM_STEPS[mm.overlay];
        const working = !mm.lost && !mm.failed && mm.step < labels.length;
        const progress = mmEl(dlg, 'main-menu__progress' + (mm.lost ? ' main-menu__progress--hidden' : '')
            + (working ? ' main-menu__progress--working' : ''));
        const fill = mmEl(progress, 'main-menu__progress-fill');
        mmEl(fill, 'main-menu__progress-glint');
        // Done steps and half the working one; a failure fills up to the step that failed. From the last share, eased.
        const share = Math.min(1, (mm.step + (mm.failed ? 1 : 0.5)) / labels.length) * 100;
        fill.style.width = mmLastShare + '%';
        requestAnimationFrame(() => requestAnimationFrame(() => { fill.style.width = share + '%'; }));
        mmLastShare = share;
        const body = mmEl(dlg, 'main-menu__dialog-body');
        const local = mm.overlay === 'host';
        mmText(body, local ? 'Your session' : mm.overlay === 'update' ? 'SS3D v0.5.0' : MM_SERVERS[0].name, 'main-menu__overlay-name');
        mmText(body, local ? `127.0.0.1:${mm.port}` : mm.overlay === 'update' ? 'github.com/RE-SS3D/SS3D/releases' : MM_SERVERS[0].address, 'main-menu__overlay-address');
        const steps = mmEl(body, 'main-menu__steps');
        steps.id = 'progress-steps';
        if (mm.lost) {
            mmText(steps, 'The server stopped responding. It may have restarted or gone offline.', 'main-menu__step-reason');
        } else {
            MM_STEPS[mm.overlay].forEach((label, i) => {
                const failed = mm.failed && i === mm.step;
                const done = i < mm.step;
                const active = !mm.failed && i === mm.step;
                const state = failed ? 'failed' : done ? 'done' : active ? 'active' : 'pending';
                const row = mmEl(steps, 'main-menu__step' + (i > mm.step ? ' main-menu__step--pending' : '')
                    + (active ? ' main-menu__step--active' : '') + (failed ? ' main-menu__step--failed' : ''));
                const icon = MM_STEP_ICONS[state]
                    ? mmGlyph(row, 'main-menu__step-icon main-menu__step-icon--' + state, MM_STEP_ICONS[state])
                    : mmEl(row, 'main-menu__step-icon main-menu__step-icon--pending');
                // The check that just appeared pops (in game: a scale transition from the spinner's size).
                if (done && i === mm.step - 1) icon.classList.add('is-new');
                mmText(row, label, 'main-menu__step-label');
                let mark = '';
                let cls = '';
                if (done) { mark = 'OK'; cls = ' main-menu__step-mark--ok'; }
                else if (failed) { mark = 'Failed'; cls = ' main-menu__step-mark--failed'; }
                mmText(row, mark, 'main-menu__step-mark' + cls);
                if (failed) mmText(steps, 'The server runs v0.5.0; this is v0.4.2. Update to join it.', 'main-menu__step-reason');
            });
        }
        const actions = mmEl(body, 'main-menu__row main-menu__end');
        const done = mm.failed || mm.lost;
        if (!done && mm.overlay !== 'update') mmButton(actions, 'Cancel', '', 'cancel');
        if (done) {
            mmButton(actions, 'Back to servers', '', 'back-to-servers');
            mmButton(actions, 'Retry', 'main-menu__button--accent main-menu__dialog-action', 'retry');
        }
    }

    function mmRender() {
        const cv = $('#mm-canvas');
        if (!cv) return;
        const focus = document.activeElement && cv.contains(document.activeElement) ? document.activeElement : null;
        const field = focus && focus.dataset.field;
        const caret = focus && focus.selectionStart;
        clearInterval(mmTimer);

        if (!mm.overlay) {
            mmOverlayShown = false;
            mmLastShare = 0;
        }
        let root = $('.main-menu', cv);
        if (!root) {
            root = h('div', 'main-menu');
            cv.append(root);
        }
        // The wallpaper stays across renders, so it doesn't reload; everything else is rebuilt from the state.
        let wall = $('.main-menu__wallpaper', root);
        if (!wall) {
            wall = h('div', 'main-menu__wallpaper');
            root.append(wall);
        }
        wall.style.backgroundImage = cssUrl('Wallpapers/' + MM_WALLPAPER);
        wall.classList.toggle('main-menu__wallpaper--blurred', !!mm.overlay);
        $$(':scope > :not(.main-menu__wallpaper)', root).forEach(e => e.remove());

        if (mm.overlay) {
            mmOverlay(root);
        } else {
            mmSidebar(root);
            if (mm.screen !== 'home') {
                const panel = mmEl(root, 'main-menu__panel');
                panel.id = mm.screen === 'settings' ? 'settings-host' : 'side-panel';
                if (mm.screen === 'servers') mmServers(panel);
                else mmSettings(panel);
            }
        }
        $$('[data-mm-chip]').forEach(c => c.classList.toggle('is-on', c.dataset.mmChip === mm.chip));

        if (field) {
            const again = $(`[data-field="${field}"]`, cv);
            if (again) {
                again.focus();
                if (caret != null) again.setSelectionRange(caret, caret);
            }
        }
        // A running operation steps on by itself; at the end the lobby would open.
        if (mm.overlay && !mm.failed && !mm.lost && mm.chip === null) {
            mmTimer = setInterval(() => {
                mm.step++;
                if (mm.step >= MM_STEPS[mm.overlay].length) {
                    clearInterval(mmTimer);
                    toast(mm.overlay === 'update' ? 'In game: the new version starts, on the menu' : 'In game: the lobby opens');
                    Object.assign(mm, { overlay: null, step: 0, screen: 'home' });
                }
                mmRender();
            }, 650);
        }
    }

    function mmState(name) {
        Object.assign(mm, MM_BASE, MM_STATES[name], { chip: name });
        mmRender();
        syncOld('#mm-stage', name === 'settings' ? 'lobby-settings' : 'main-menu-' + name.replace(/ /g, '-'));
    }

    // While comparing, a state chip shows the old design's capture of the same state, or its nearest.
    function syncOld(stageSel, img) {
        const host = $(stageSel);
        const st = host && host._cmp;
        if (!st) return;
        const i = st.refs.findIndex(r => r.img === 'old/' + img);
        if (i >= 0 && i !== st.i) setRef(host, i);
    }

    // The settings panel's own actions (tabs, options, reset, key capture), shared by the main menu and the lobby.
    function settingsAct(action, arg) {
        switch (action) {
            case 'tab':
                mm.tab = arg;
                mm.listening = null;
                return true;
            case 'seg': {
                const [k, i] = arg.split(':');
                mm.settings[k] = Number(i);
                return true;
            }
            case 'reset':
                Object.keys(mm.settings).forEach(k => {
                    const inTab = MM_SETTINGS[mm.tab].groups && MM_SETTINGS[mm.tab].groups.some(([, rows]) => rows.some(r => r.key === k));
                    if (inTab) mm.settings[k] = MM_SETTING_DEFAULTS[k];
                });
                if (mm.tab === 'controls') toast('In game: every binding goes back to its default');
                return true;
            case 'listen':
                mm.listening = mm.listening === arg ? null : arg;
                return true;
            default:
                return false;
        }
    }

    // A menu slider under the pointer. Sliders are rebuilt on each render, so their canvas drives them.
    function dragMenuSlider(e, apply, done) {
        const sl = e.target.closest('[data-mm-slider]');
        if (!sl) return;
        const move = ev => {
            const r = sl.getBoundingClientRect();
            const v = Math.max(0, Math.min(1, (ev.clientX - r.left) / r.width));
            setSlider(sl, v);
            apply(sl.dataset.mmSlider, v);
        };
        sl.setPointerCapture(e.pointerId);
        sl.classList.add('menu-slider--dragging');
        move(e);
        const up = () => {
            sl.classList.remove('menu-slider--dragging');
            sl.removeEventListener('pointermove', move);
            sl.removeEventListener('pointerup', up);
            if (done) done(sl.dataset.mmSlider);
        };
        sl.addEventListener('pointermove', move);
        sl.addEventListener('pointerup', up);
    }

    // A settings slider sets its value in steps of 5 and updates its label in place.
    function settingFromSlider(cv, key, v) {
        const d = Object.values(MM_SETTINGS).flatMap(t => (t.groups || []).flatMap(([, rows]) => rows)).find(x => x.key === key);
        if (!d) return;
        const [lo, hi, unit] = d.slider;
        mm.settings[key] = Math.round((lo + v * (hi - lo)) / 5) * 5;
        const label = $(`[data-value-for="${key}"]`, cv);
        if (label) label.textContent = mm.settings[key] + unit;
    }

    function mmAct(action, arg) {
        mm.chip = null;
        if (settingsAct(action, arg)) {
            mmRender();
            return;
        }
        const hasName = mm.name.trim() !== '';
        switch (action) {
            case 'join':
                if (!hasName) return;
                mm.screen = mm.screen === 'servers' ? 'home' : 'servers';
                break;
            case 'settings':
                mm.screen = mm.screen === 'settings' ? 'home' : 'settings';
                break;
            case 'back':
                mm.screen = 'home';
                break;
            case 'local':
                if (!hasName) return;
                Object.assign(mm, { overlay: 'host', step: 0, failed: false, lost: false });
                break;
            case 'quit':
                toast('In game: the game closes at once (no confirm)');
                return;
            case 'advanced':
                mm.advanced = !mm.advanced;
                break;
            case 'music':
                mm.music = !mm.music;
                break;
            case 'next':
                mm.track = (mm.track + 1) % MM_TRACKS.length;
                mm.music = true;
                break;
            case 'discord':
            case 'credits':
                toast(action === 'discord' ? 'In game: opens the SS3D Discord' : 'In game: opens the SS3D-Art repository');
                return;
            case 'details':
                mm.expanded = mm.expanded === arg ? null : arg;
                break;
            case 'show-token': {
                const t = $('#mm-canvas [data-field="token"]');
                if (t) t.type = t.type === 'password' ? 'text' : 'password';
                return;
            }
            case 'join-server':
            case 'connect':
            case 'retry':
                Object.assign(mm, { overlay: 'connect', step: 0, failed: false, lost: false });
                break;
            case 'overlay':
                Object.assign(mm, { overlay: arg, step: 0, failed: false, lost: false });
                break;
            case 'cancel':
            case 'back-to-servers':
                Object.assign(mm, { overlay: null, step: 0, failed: false, lost: false, screen: action === 'cancel' && mm.overlay === 'host' ? 'home' : 'servers' });
                break;
            case 'toast':
                toast(arg);
                return;
            default:
                return;
        }
        mmRender();
    }

    function buildMainMenu() {
        const cv = $('#mm-canvas');
        if (!cv) return;
        const chips = $('[data-mm-chips]');
        Object.keys(MM_STATES).forEach(name => {
            const b = h('button', 'chip-btn', { text: name });
            b.dataset.mmChip = name;
            b.addEventListener('click', () => mmState(name));
            chips.append(b);
        });

        cv.addEventListener('click', e => {
            const t = e.target.closest('[data-mm]');
            if (!t || t.classList.contains('main-menu__button--disabled')) return;
            mmAct(t.dataset.mm, t.dataset.arg);
        });
        cv.addEventListener('input', e => {
            const f = e.target.dataset.field;
            if (!f) return;
            if (f === 'name' || f === 'port' || f === 'address') {
                mm[f] = e.target.value;
                mm.chip = null;
                mmRender();
            }
        });
        cv.addEventListener('keydown', e => {
            if (e.key === 'Enter' && e.target.dataset.field === 'address' && mm.address.trim() && mm.name.trim()) mmAct('connect');
        });
        cv.addEventListener('pointerdown', e => dragMenuSlider(e, (key, v) => {
            if (key === 'volume') mm.volume = v;
            else settingFromSlider(cv, key, v);
        }, key => {
            if (key !== 'volume') mmRender(); // the changed-from-default dot
        }));
        // Resolution: the dropdown is wired page-wide (wireMenus); keep its pick in the state.
        cv.addEventListener('click', e => {
            const item = e.target.closest('.settings-panel__select .menu-dropdown__item');
            if (item) mm.settings.resolution = item.textContent;
        });

        // Esc is Back while the pointer is over the screen, as in game.
        let over = false;
        cv.addEventListener('pointerenter', () => { over = true; });
        cv.addEventListener('pointerleave', () => { over = false; });
        document.addEventListener('keydown', e => {
            if (!over || e.key !== 'Escape') return;
            if (mm.listening) mmAct('listen', mm.listening);
            else if (mm.overlay && !mm.failed && !mm.lost && mm.overlay !== 'update') mmAct('cancel');
            else if (mm.screen !== 'home') mmAct('back');
        });
        mmState('home');
    }

    // ══════════════════════════════════════════════════════════════════════
    // Lobby: LobbyView's tree (with the tab views, the Join picker and the switcher) in the main menu's look
    // ══════════════════════════════════════════════════════════════════════
    const LB_ICON = {
        lock: 'Heroicons/Outline/LockClosed', info: 'Heroicons/Outline/InformationCircle', warning: 'Heroicons/Outline/Exclamation',
        chevron: 'Heroicons/Outline/ChevronRight', down: 'Heroicons/Outline/ChevronDown', up: 'Heroicons/Outline/ChevronUp', users: 'Heroicons/Outline/Users',
        check: 'Heroicons/Outline/Check', tick: 'Heroicons/Solid/Check', user: 'Heroicons/Solid/User',
        ghost: 'External/lorc/ghost.svg', bug: 'External/lorc/long-antennae-bug.svg', logout: 'Heroicons/Outline/Logout',
        music: 'Heroicons/Solid/MusicNote', next: 'Heroicons/Solid/FastForward', external: 'Heroicons/Outline/ExternalLink',
        send: 'Heroicons/Outline/PaperAirplane', duplicate: 'Heroicons/Outline/Duplicate', trash: 'Heroicons/Outline/Trash',
        plus: 'Heroicons/Outline/Plus', x: 'Heroicons/Outline/X',
        host: 'Heroicons/Solid/Server', shield: 'Heroicons/Solid/ShieldCheck', eye: 'Heroicons/Outline/Eye', moon: 'Heroicons/Solid/Moon',
        clock: 'Heroicons/Outline/Clock', refresh: 'Heroicons/Outline/Refresh', arrowDown: 'Heroicons/Solid/ArrowDown',
    };
    // Department symbols (game-icons.net, CC BY 3.0), as Lobby.uss's lobby__icon--dept-*.
    const LB_DEPT_ICON = {
        command: 'External/delapouite/captain-hat-profile.svg', security: 'External/delapouite/police-target.svg',
        engineering: 'External/lorc/cog.svg', medical: 'External/lorc/hospital-cross.svg', science: 'External/skoll/atom.svg',
        cargo: 'External/delapouite/cargo-crate.svg', service: 'External/lorc/beer-stein.svg', civilian: 'External/delapouite/bed.svg',
    };
    const LB_DEPTS = Object.keys(LB_DEPT_ICON);
    const LB_JOBS = {
        Captain: 'command', 'Head of Personnel': 'command', 'Head of Security': 'security', 'Security Officer': 'security',
        Detective: 'security', 'Chief Engineer': 'engineering', Engineer: 'engineering', 'Atmospheric Technician': 'engineering',
        Doctor: 'medical', Chemist: 'medical', Scientist: 'science', Quartermaster: 'cargo', 'Cargo Technician': 'cargo',
        Bartender: 'service', Chef: 'service', Janitor: 'service', Assistant: 'civilian',
    };
    const LB_CHARS = [
        { name: 'Rory Lindqvist', high: 'Security Officer' },
        { name: 'Ada Brandt', high: 'Doctor' },
        { name: 'Mags Okafor', high: null },
    ];
    const LB_NAMES = ['Tamsin Reyes', 'Ezra Holm', 'Noor Vance', 'Felix Adeyemi', 'Wren Castillo', 'Idris Kowal', 'Petra Lund'];
    // Open jobs during a round: open / total slots ('' is uncapped), and the description the picked one shows.
    const LB_OPEN = [
        ['Doctor', '2/2', 'Treats the injured and the sick in medbay: bandages, pills, surgery. Brings the dead back while it still can.'],
        ['Engineer', '1/4', 'Keeps the station powered and airtight: the engine, the wiring, the breaches. Has access to most maintenance.'],
        ['Cargo Technician', '1/2', 'Orders, moves and delivers the station\'s supplies from the cargo bay.'],
        ['Assistant', '', 'No department and no special access. Helps out wherever someone will have them.'],
    ];
    const LB_CREW = [
        ['Hal Mercer', 'Captain'], ['Juno Park', 'Head of Personnel'], ['Ines Duarte', 'Head of Security'],
        ['Theo Brandt', 'Security Officer'], ['Sam Achebe', 'Detective'], ['Oskar Vale', 'Chief Engineer'], ['Lia Moreau', 'Engineer'],
        ['Pip Hollis', 'Atmospheric Technician'], ['Ana Sousa', 'Chemist'], ['Remy Laine', 'Scientist'], ['Bo Kessler', 'Quartermaster'],
        ['Nell Ortiz', 'Bartender'], ['Ike Brandvold', 'Chef'], ['Dot Pruitt', 'Assistant'],
    ];
    // Enough history to scroll (the game keeps the last 200 lines), so "stay at the bottom" has something to prove.
    const LB_CHAT = [
        { t: '20:41', ch: 'ooc', sys: 'Ines Duarte connected.' },
        { t: '20:42', ch: 'ooc', who: 'Ines', text: 'evening all' },
        { t: '20:43', ch: 'ooc', who: 'Sam', text: 'hey! is this the secret server?' },
        { t: '20:43', ch: 'ooc', who: 'Hal', admin: true, text: 'yes, the round starts when four of you are in' },
        { t: '20:45', ch: 'ooc', sys: 'Lia Moreau connected.' },
        { t: '20:46', ch: 'ooc', who: 'Lia', text: 'did the engine change since last time?' },
        { t: '20:46', ch: 'ooc', who: 'Oskar', text: 'new SMES layout, the loop is the same' },
        { t: '20:48', ch: 'ooc', who: 'Bo', text: 'who is playing cargo? I need a second pair of hands' },
        { t: '20:49', ch: 'ooc', who: 'Nell', text: 'bar is mine, come get a drink' },
        { t: '20:50', ch: 'looc', who: 'Pip', text: 'wait, can you all hear me?' },
        { t: '20:50', ch: 'looc', who: 'Ana', text: 'loud and clear' },
        { t: '20:52', ch: 'ooc', sys: 'Remy Laine connected.' },
        { t: '20:53', ch: 'ooc', who: 'Remy', text: 'science please, I want to try the new scanner' },
        { t: '20:54', ch: 'ooc', who: 'Ike', text: 'I will cook anything for anyone, just say it' },
        { t: '20:55', ch: 'ooc', who: 'Dot', text: 'assistant gang' },
        { t: '20:55', ch: 'ooc', who: 'Sam', text: 'detective, so nobody tell me who did it' },
        { t: '20:57', ch: 'ooc', who: 'Ada', text: 'o7' },
        { t: '20:58', ch: 'ooc', sys: 'Theo Brandt connected.' },
        { t: '20:59', ch: 'ooc', who: 'Juno', text: 'anyone up for engineering this round?' },
        { t: '21:00', ch: 'ooc', who: 'Oskar', text: "I'll take Chief Engineer if two of you come along" },
        { t: '21:01', ch: 'looc', who: 'Pip', text: 'spare toolbox is by the lockers, grab it on your way' },
        { t: '21:02', ch: 'ooc', who: 'Hal', admin: true, text: 'Secret tonight. We start when the timer runs out, play nice.' },
        { t: '21:02', ch: 'admin', who: 'Hal', admin: true, text: 'holding a minute if Lia is still loading' },
        { t: '21:03', ch: 'ooc', who: 'Ada', text: 'o7' },
    ];
    // What "incoming line" in the lobby's chat bar sends, one after another: someone else speaking while you read.
    const LB_INCOMING = [
        { ch: 'ooc', who: 'Mira', text: 'ready when you are' },
        { ch: 'ooc', who: 'Nova', text: 'does anyone have the wrench?' },
        { ch: 'looc', who: 'Pip', text: 'by the lockers, east side' },
        { ch: 'ooc', who: 'Henk', admin: true, text: 'two minutes, get your characters set' },
        { ch: 'ooc', sys: 'Mira disconnected.' },
        { ch: 'ooc', who: 'Ana', text: 'ok ok ok' },
    ];
    // The lobby's Players tab: accounts, not characters (OOC names are accounts too), so it spoils nothing about the round.
    // `host` is the one running the server; `away` has been idle for minutes; `lag` is a connection worth a warning.
    // Ping is the round trip to the server in ms; the host's is local.
    const LB_PLAYERS = [
        { name: 'henk', host: true, admin: true, ping: 0, pre: 'ready' },
        { name: 'hal', admin: true, ping: 24, pre: 'ready' },
        { name: 'Spessman', you: true, ping: 38, pre: 'self' },
        { name: 'ana', ping: 41, pre: 'ready' },
        { name: 'mira', ping: 47, pre: 'ready' },
        { name: 'nova', ping: 52, pre: 'notready' },
        { name: 'pip', ping: 58, pre: 'observing' },
        { name: 'ada', ping: 66, pre: 'away', idle: '6 min' },
        { name: 'sam', ping: 74, pre: 'ready' },
        { name: 'juno', ping: 91, pre: 'ready' },
        { name: 'oskar', ping: 118, pre: 'notready' },
        { name: 'lia', ping: 143, pre: 'loading' },
        { name: 'theo', ping: 176, pre: 'notready', lag: true },
        { name: 'ines', ping: 212, pre: 'notready', lag: true },
    ];
    const LB_MOTD = 'Welcome to the RE:SS3D sandbox.\n\nRounds start on their own once four players are connected. Secret is on: anyone could be an operative, so lock your doors.\n\nFound a bug? F8 files it with your log attached. Be kind in OOC; the admins are on the Discord.';
    // Sample entries: the change log is the client build's merged PR titles under the release that shipped them.
    const LB_CHANGES = [
        ['v0.4.2', '12 Nov 2026', [['Station lighting is flat and even, no dark corners', '#1551'], ['Department colours: darker Command, Security and Science', '#1550'], ['Map editor: Map Check opens from the warning cell', '#1547']]],
        ['v0.4.1', '30 Oct 2026', [['Late joiners pick a job beside the crew manifest', '#1532'], ['Observe goes in as a ghost at once', '#1524'], ['Lobby chat keeps the last 200 lines', '#1519']]],
    ];
    const LB_LAST_CREW = [
        { name: 'Hal Mercer', job: 'Captain', alive: false }, { name: 'Rory Lindqvist', job: 'Security Officer', alive: false, you: true },
        { name: 'Ines Duarte', job: 'Head of Security', alive: true }, { name: 'Oskar Vale', job: 'Chief Engineer', alive: true },
        { name: 'Lia Moreau', job: 'Engineer', alive: false }, { name: 'Ana Sousa', job: 'Chemist', alive: true },
        { name: 'Remy Laine', job: 'Scientist', alive: true }, { name: 'Bo Kessler', job: 'Quartermaster', alive: false },
        { name: 'Nell Ortiz', job: 'Bartender', alive: true }, { name: 'Ike Brandvold', job: 'Chef', alive: true },
        { name: 'Dot Pruitt', job: 'Assistant', alive: true },
    ];
    // The clock each round state starts from, in seconds.
    const LB_SECS = { countdown: 161, held: 72, starting: 45, ongoing: 2832, ending: 24 };
    const LB_BASE = {
        round: 'countdown', ready: false, spawned: false, lateJoin: true, autoStart: true, endHeld: false, tab: 'info',
        adminOn: false, join: false, picked: null, onlyFallback: false, filled: null, switcher: false, confirmDelete: null,
        prompt: false, quitArmed: false, channel: 'ooc', noLast: false, mapName: 'Box Station (edited)',
    };
    // One chip per state LobbyView shows (the lobby canvas's sidebar states and boards, roughly).
    const LB_STATES = {
        'pre-round': {},
        'ready': { ready: true },
        'waiting for players': { round: 'waiting' },
        'countdown held': { round: 'held' },
        'loading': { round: 'loading' },
        'starting': { round: 'starting', ready: true },
        'in progress': { round: 'ongoing' },
        'late join off': { round: 'ongoing', lateJoin: false },
        'escape menu': { round: 'ongoing', spawned: true },
        'round over': { round: 'ending', tab: 'last' },
        'join': { round: 'ongoing', join: true, picked: 'Doctor' },
        'join: job filled': { round: 'ongoing', join: true, filled: 'Doctor' },
        'join: only assistant': { round: 'ongoing', join: true, onlyFallback: true },
        'switch character': { switcher: true },
        'delete character': { switcher: true, confirmDelete: 2 },
        'chat': { tab: 'chat' },
        'players': { tab: 'players' },
        'players in round': { round: 'ongoing', spawned: true, tab: 'players' },
        'settings': { tab: 'settings' },
        'last round': { tab: 'last' },
        'server settings': { tab: 'admin', adminOn: true },
        'unsaved map': { round: 'ongoing', spawned: true, tab: 'admin', adminOn: true, prompt: true },
    };
    // chatSeen: how many lines the log has shown; unread: lines that came in while you were reading further up; chatJump:
    // the next render goes to the bottom whatever (you sent a line, or pressed the "new messages" pill).
    const lb = { ...LB_BASE, chip: 'pre-round', secs: LB_SECS.countdown, chars: [], selected: 0, chat: [], draft: '',
        music: true, track: 0, volume: 0.5, fields: {}, layout: 'b', chatSeen: 0, unread: 0, chatJump: false, incoming: 0 };
    // Layout B (the character stage): these tabs need the room, so the panel widens over the stage while they're open.
    const LB_WIDE_TABS = ['settings', 'last', 'admin'];
    const lbStageLayout = () => lb.layout === 'b';
    let lbQuitTimer = 0;

    const lbClock = s => `${String(Math.floor(Math.max(0, s) / 60)).padStart(2, '0')}:${String(Math.max(0, s) % 60).padStart(2, '0')}`;
    const lbLong = s => `${String(Math.floor(s / 3600)).padStart(2, '0')}:${lbClock(s % 3600)}`;
    const lbCap = s => s[0].toUpperCase() + s.slice(1);
    const lbIdle = () => ['countdown', 'held', 'waiting', 'manual'].includes(lb.round);

    function lbText(parent, text, cls) {
        const e = h('div', 'lobby__text' + (cls ? ' ' + cls : ''), { text });
        parent.append(e);
        return e;
    }

    function lbEl(parent, cls) {
        const e = h('div', cls);
        parent.append(e);
        return e;
    }

    // A white glyph, tinted by its rule's background colour (web-only mask; USS: background-image and tint).
    function lbIcon(parent, key, cls) {
        const e = h('div', 'lobby__icon' + (cls ? ' ' + cls : ''));
        const u = cssUrl(LB_ICON[key] || key);
        e.style.webkitMaskImage = u;
        e.style.maskImage = u;
        parent.append(e);
        return e;
    }

    function lbOn(el, action, arg) {
        el.dataset.lb = action;
        if (arg != null) el.dataset.arg = arg;
        return el;
    }

    // LobbySidebarModel.Round: the round section's words, readout and note.
    function lbRound() {
        const s = lb.secs;
        const base = { status: 'Pre-round', tone: 'info', caption: 'Round starts in', timer: lbClock(s), held: false, note: '', warn: false };
        switch (lb.round) {
            case 'loading': return { ...base, status: 'Loading', tone: 'warning', caption: 'Loading the station', timer: '' };
            case 'starting': return { ...base, status: 'Starting', tone: 'warning' };
            case 'ongoing': return { ...base, status: 'In progress', tone: 'live', caption: 'Round time', timer: lbLong(s) };
            case 'ending': return { ...base, status: 'Round over', tone: 'warning', caption: 'Back to the lobby in',
                timer: lb.endHeld ? '' : lbClock(s), note: lb.endHeld ? 'The summary is held by an admin' : '', warn: true };
            case 'held': return { ...base, tone: 'warning', held: true, note: 'Countdown held by an admin', warn: true };
            case 'waiting': return { ...base, tone: '', caption: 'Waiting for players', timer: '', note: '3/4 connected. The countdown starts at 4.' };
            case 'manual': return { ...base, tone: '', caption: 'Waiting for an admin', timer: '', note: 'An admin starts the round on this server.' };
            default: return base;
        }
    }

    // LobbySidebarModel.Entry and .Observe.
    function lbEntry() {
        const first = lb.chars[lb.selected].name.trim().split(' ')[0] || 'your character';
        const off = (title, subtitle, note) => ({ title, subtitle, look: 'disabled', note });
        if (lb.round === 'ongoing') {
            if (lb.spawned) return off('In round', 'You already have a body this round');
            if (!lb.lateJoin) return off('Join', 'Late joining is off', 'An admin has turned off late joining for this round. You can still observe.');
            return { title: 'Join', subtitle: 'Pick an open job and spawn now', look: 'accent', action: 'join' };
        }
        if (lb.round === 'ending') return off('Ready up', 'The round is ending');
        if (lb.spawned) return off('In round', 'You already have a body this round');
        if (lb.ready) return { title: 'Ready', subtitle: "You'll spawn at round start. Click to cancel", look: 'confirmed', action: 'ready' };
        return { title: 'Ready up', subtitle: `Spawn as ${first} when the round starts`, look: 'accent', action: 'ready' };
    }

    function lbObserve() {
        if (lb.spawned) return { subtitle: "You're already in the round" };
        if (lb.round === 'starting' || lb.round === 'ongoing') return { subtitle: 'Go in now as a ghost, no body', enabled: true };
        return { subtitle: 'Opens once the station has loaded' };
    }

    function lbNote(parent, text, warn, cls) {
        const n = lbEl(parent, 'lobby__row lobby__note' + (warn ? ' lobby__note--warning' : '') + (cls ? ' ' + cls : ''));
        lbIcon(n, warn ? 'lock' : 'info', 'lobby__note-icon');
        lbText(n, text, 'lobby__note-text');
    }

    function lbSidebar(root) {
        const side = lbEl(root, 'lobby__sidebar');
        side.id = 'lobby-sidebar';
        const mark = lbEl(lbEl(side, 'lobby__wordmark-block'), 'lobby__wordmark');
        mark.style.backgroundImage = cssUrl('Logos/SS3DLogo');
        mark.title = 'Space Station 3D';

        const r = lbRound();
        const tone = base => (r.tone ? ` ${base}--${r.tone}` : '');
        const round = lbEl(side, 'lobby__section lobby__round lb-tone--' + (r.tone || 'neutral') + (r.timer ? '' : ' lobby__round--waiting'));
        round.id = 'lobby-round';
        const head = lbEl(round, 'lobby__row');
        lbText(head, 'Round', 'lobby__eyebrow');
        lbEl(head, 'lobby__grow');
        lbEl(head, 'lobby__dot' + tone('lobby__dot'));
        lbText(head, r.status, 'lobby__status' + tone('lobby__status'));
        lbText(round, r.caption, 'lobby__round-caption');
        if (r.timer) {
            const wrap = lbEl(round, 'lobby__timer-wrap' + (r.held ? ' lobby__timer-wrap--held' : ''));
            const t = lbText(wrap, r.timer, 'lobby__timer');
            if (!r.held) t.dataset.lbTimer = '';
            lbEl(wrap, 'lobby__timer-strike');
        }
        if (r.note) lbNote(round, r.note, r.warn);
        if (lb.round === 'loading') lbText(round, 'Loading map: Box Station…', 'lobby__map-load lobby__map-load--loading');

        if (!lbStageLayout()) lbCharacterCard(side);

        const e = lbEntry();
        const entry = lbEl(side, 'lobby__section lobby__entry');
        const ready = lbEl(entry, 'lobby__ready' + (e.look === 'accent' ? '' : ' lobby__ready--' + e.look));
        ready.id = 'lobby-ready';
        if (e.action) lbOn(ready, e.action);
        lbIcon(ready, 'check', 'lobby__ready-check');
        const rt = lbEl(ready, 'lobby__ready-text');
        lbText(rt, e.title, 'lobby__ready-title');
        lbText(rt, e.subtitle, 'lobby__ready-subtitle');
        if (e.note) lbNote(entry, e.note, false, 'lobby__entry-note lobby__entry-note--shown');
        const o = lbObserve();
        const obs = lbEl(entry, 'lobby__observe' + (o.enabled ? '' : ' lobby__observe--disabled'));
        if (o.enabled) lbOn(obs, 'observe');
        lbIcon(obs, 'ghost', 'lobby__observe-icon');
        const ot = lbEl(obs, 'lobby__observe-text');
        lbText(ot, 'Observe', 'lobby__observe-title');
        lbText(ot, o.subtitle, 'lobby__observe-subtitle');

        lbEl(side, 'lobby__spacer');
        lbMusic(side);
        lbFooter(side);
    }

    // Layout A: the character card under the round, with Switch character under it.
    function lbCharacterCard(side) {
        const c = lb.chars[lb.selected];
        const who = lbEl(side, 'lobby__section lobby__character');
        const card = lbOn(lbEl(who, 'lobby__card' + (c.high ? ' lobby__card--dept lb-dept--' + LB_JOBS[c.high] : '')), 'card');
        card.title = 'Open the character window';
        lbIcon(lbEl(card, 'lobby__preview-frame'), 'user', 'lobby__preview-image');
        const text = lbEl(card, 'lobby__card-text');
        lbText(text, 'Playing as', 'lobby__eyebrow');
        lbText(text, c.name, 'lobby__character-name');
        const high = lbEl(text, 'lobby__row lobby__high');
        if (c.high) {
            lbEl(high, 'lb-swatch lb-dept--' + LB_JOBS[c.high]);
            lbText(high, 'High:', 'lobby__high-prefix');
            lbText(high, c.high, 'lobby__high-job lb-dept-text');
        } else {
            lbText(high, 'No job preferences', 'lobby__high-prefix');
        }
        lbEl(text, 'lobby__grow');
        const edit = lbEl(text, 'lobby__row lobby__card-edit');
        lbText(edit, 'Edit character', 'lobby__card-edit-label');
        lbIcon(edit, 'chevron');
        lbSwitchRow(who);
    }

    function lbSwitchRow(parent) {
        const open = lb.switcher && !lb.join;
        const sw = lbOn(lbEl(parent, 'lobby__switch' + (open ? ' lobby__switch--open' : '')), 'switcher');
        sw.id = 'lobby-switch-character';
        sw.title = 'Switch to another of your characters';
        lbIcon(sw, 'users');
        lbText(sw, 'Switch character', 'lobby__switch-label');
        lbEl(sw, 'lobby__grow');
        lbText(sw, `${lb.chars.length}/10`, 'lobby__switch-count');
        lbIcon(sw, open && lbStageLayout() ? 'up' : 'down', 'lobby__icon--chevron');
        lbEl(sw, 'lobby__switch-tip');
        return sw;
    }

    function lbMusic(side) {
        const music = lbEl(side, 'lobby__music' + (lb.music ? '' : ' lobby__music--off'));
        const toggle = lbOn(lbEl(music, 'lobby__music-toggle' + (lb.music ? ' lobby__music-toggle--on' : '')), 'music');
        toggle.title = lb.music ? 'Turn music off' : 'Turn music on';
        lbIcon(toggle, 'music');
        const mt = lbEl(music, 'lobby__music-text');
        lbText(mt, 'Music', 'lobby__eyebrow');
        lbText(mt, lb.music ? MM_TRACKS[lb.track] : 'Off', 'lobby__music-title');
        const next = lbOn(lbEl(music, 'lobby__music-next'), 'next');
        next.title = 'Next track';
        lbIcon(next, 'next');
        mmSlider(music, lb.volume, 'lobby__music-volume', 'volume');
    }

    function lbFooter(side) {
        const foot = lbEl(side, 'lobby__footer');
        const bug = lbOn(lbEl(foot, 'lobby__quiet-button lobby__footer-button'), 'bug');
        bug.title = 'Report a bug (F8)';
        lbIcon(bug, 'bug');
        lbText(bug, 'Report a bug', 'lobby__footer-label');
        lbText(bug, 'F8', 'lobby__keycap');
        const quit = lbOn(lbEl(foot, 'lobby__quiet-button lobby__footer-button lobby__quit' + (lb.quitArmed ? ' lobby__quit--armed' : '')), 'quit');
        lbIcon(quit, 'logout');
        lbText(quit, lb.quitArmed ? 'Click again to quit' : 'Quit to menu', 'lobby__footer-label');
    }

    // Layout B: the character you play, large, between the narrow sidebar and the narrow panel. In game the booth's
    // live render texture (CharacterPreviewBooth); here a still of it, taken in the Editor, for every character.
    function lbStage(root) {
        const c = lb.chars[lb.selected];
        const dept = c.high ? LB_JOBS[c.high] : null;
        const covered = LB_WIDE_TABS.includes(lb.tab) ? ' lobby__stage--covered' : '';
        const st = lbEl(root, 'lobby__stage' + (dept ? ' lb-dept--' + dept : ' lobby__stage--neutral') + covered);
        st.id = 'lobby-character-stage';

        const plate = lbEl(st, 'lobby__stage-plate');
        lbText(plate, 'Playing as', 'lobby__eyebrow');
        lbText(plate, c.name, 'lobby__stage-name');
        const high = lbEl(plate, 'lobby__row lobby__stage-high');
        if (c.high) {
            lbIcon(high, LB_DEPT_ICON[dept], 'lobby__stage-dept-icon lb-tint');
            lbText(high, 'High:', 'lobby__high-prefix');
            lbText(high, c.high, 'lobby__high-job lb-dept-text');
        } else {
            lbText(high, 'No job preferences', 'lobby__high-prefix');
        }
        lbEl(plate, 'lobby__stage-accent');

        const fig = lbOn(lbEl(st, 'lobby__stage-figure'), 'card');
        fig.id = 'lobby-preview-image';
        fig.title = 'Open the character window';
        lbEl(fig, 'lobby__stage-floor');
        lbEl(fig, 'lobby__stage-shadow');
        lbEl(fig, 'lobby__stage-model').style.backgroundImage = 'url(renders/lobby-character.png)'; /* web-only stand-in */

        const bar = lbEl(st, 'lobby__stage-bar');
        lbSwitchRow(bar);
        const edit = lbOn(lbEl(bar, 'lobby__stage-edit'), 'card');
        edit.title = 'Open the character window';
        lbText(edit, 'Edit character', 'lobby__card-edit-label');
        lbIcon(edit, 'chevron');
    }

    function lbMain(root) {
        const stage = lbStageLayout();
        const main = lbEl(root, 'lobby__main' + (stage && LB_WIDE_TABS.includes(lb.tab) ? ' lobby__main--wide' : ''));
        main.id = 'lobby-shell-window';
        if (stage) lbStackedHeader(main);
        else lbHeader(main);

        const tabs = lbEl(main, 'lobby__tabs');
        tabs.id = 'lobby-tabs';
        const names = stage
            ? [['info', 'Info'], ['chat', 'Chat'], ['players', 'Players'], ['settings', 'Settings'], ['last', 'Last'], ['admin', 'Server']]
            : [['info', 'Server info'], ['chat', 'Chat'], ['players', 'Players'], ['settings', 'Settings'], ['last', 'Last round'], ['admin', 'Server settings']];
        names.forEach(([id, label]) => {
            let cls = 'lobby__tab' + (lb.tab === id ? ' lobby__tab--active' : '');
            if (id === 'admin' && !lb.adminOn) cls += ' lobby__tab--hidden';
            const t = lbOn(lbText(tabs, id === 'admin' ? '' : label, cls), 'tab', id);
            if (id === 'admin') {
                lbText(t, label, 'lobby__tab-label');
                lbText(t, 'Admin', 'lobby__tab-badge');
            }
            if (stage && id === 'last') t.title = 'Last round'; // the narrow panel's strip has no room for the full name
        });
        if (!stage) {
            lbEl(tabs, 'lobby__grow');
            lbAdminSwitch(tabs);
        }

        const content = lbEl(main, 'lobby__tab-content');
        content.id = 'lobby-tab-content';
        if (lb.tab === 'info') lbInfo(content);
        else if (lb.tab === 'chat') lbChat(content);
        else if (lb.tab === 'players') lbPlayers(content);
        else if (lb.tab === 'settings') mmSettings(lbEl(content, 'lobby__settings-host'), { header: false });
        else if (lb.tab === 'last') lbLast(content);
        else lbAdmin(content);
    }

    function lbAdminSwitch(parent) {
        const admin = lbEl(parent, 'lobby__admin');
        lbText(admin, 'Admin', 'lobby__admin-label');
        const sw = lbOn(lbEl(admin, 'lobby__switch-toggle' + (lb.adminOn ? ' lobby__switch-toggle--on' : '')), 'admin');
        sw.title = lb.adminOn ? 'Hide Server Settings' : 'Show Server Settings';
        lbEl(sw, 'lobby__switch-knob');
    }

    function lbBack(parent) {
        const back = lbOn(lbEl(parent, 'lobby__quiet-button lobby__back' + (lb.spawned ? ' lobby__back--shown' : '')), 'back');
        back.title = 'Close this menu (Esc)';
        lbText(back, 'Back to round', 'lobby__back-label');
        lbText(back, 'Esc', 'lobby__keycap');
    }

    function lbRoundMeta(meta) {
        const r = lbRound();
        lbEl(meta, 'lobby__dot' + (r.tone ? ' lobby__dot--' + r.tone : ''));
        lbText(meta, r.status, 'lobby__meta-value' + (r.tone ? ' lobby__status--' + r.tone : ''));
    }

    // Layout B: map and mode live in Info's server table; the header keeps players and the round.
    function lbStackedHeader(main) {
        const head = lbEl(main, 'lobby__header lobby__header--stacked');
        const top = lbEl(head, 'lobby__header-row');
        lbText(top, 'RE:SS3D Sandbox', 'lobby__server-name');
        lbEl(top, 'lobby__grow');
        lbBack(top);
        const bottom = lbEl(head, 'lobby__header-row');
        const meta = lbEl(bottom, 'lobby__header-meta');
        lbText(meta, 'Players', 'lobby__meta-key');
        // The count opens the Players tab (who is here, who hosts, everyone's ping).
        const count = lbOn(lbText(meta, lb.round === 'waiting' ? '3/40' : '14/40', 'lobby__meta-value lobby__meta-link'), 'tab', 'players');
        count.title = 'Who is here';
        lbEl(meta, 'lobby__meta-sep');
        lbText(meta, 'Round', 'lobby__meta-key');
        lbRoundMeta(meta);
        lbEl(bottom, 'lobby__grow');
        lbAdminSwitch(bottom);
    }

    function lbHeader(main) {
        const head = lbEl(main, 'lobby__header');
        lbText(head, 'RE:SS3D Sandbox', 'lobby__server-name');
        const meta = lbEl(head, 'lobby__header-meta');
        const pair = (k, v, sep = true) => {
            if (sep) lbEl(meta, 'lobby__meta-sep');
            lbText(meta, k, 'lobby__meta-key');
            if (v != null) lbText(meta, v, 'lobby__meta-value');
        };
        pair('Map', 'Box Station', false);
        pair('Mode', 'Secret');
        pair('Players', lb.round === 'waiting' ? '3/40' : '14/40');
        pair('Round');
        lbRoundMeta(meta);
        lbEl(head, 'lobby__grow');
        lbBack(head);
    }

    function lbLink(parent, text, message) {
        const l = lbOn(lbEl(parent, 'lobby-info__link'), 'toast', message);
        lbText(l, text, 'lobby-info__link-label');
        lbIcon(l, 'external');
        return l;
    }

    function lbInfo(parent) {
        const info = lbEl(parent, 'lobby-info');
        info.id = 'server-info';
        const left = lbEl(info, 'lobby-info__left');
        lbEl(left, 'lobby-info__banner').style.backgroundImage = cssUrl('Banners/LobbyBannerBreach');
        lbText(left, 'Message of the day', 'lobby__eyebrow');
        lbText(lbEl(left, 'lobby-info__motd-scroll'), LB_MOTD, 'lobby-info__motd');

        const right = lbEl(info, 'lobby-info__right');
        lbText(right, 'Server', 'lobby__eyebrow');
        [['Map', 'Box Station'], ['Mode', 'Secret'], ['Build', 'v0.4.2 · bd2ba80'], ['Uptime', '2d 06:14']].forEach(([k, v]) => {
            const row = lbEl(right, 'lobby-info__kv');
            lbText(row, k, 'lobby-info__key');
            lbText(row, v, 'lobby-info__value');
        });
        const gap = lbEl(right, 'lobby-info__section-gap');
        const links = lbEl(gap, 'lobby-info__links');
        lbText(links, 'Change log', 'lobby__eyebrow');
        lbLink(links, 'All releases', 'In game: opens the releases page');
        const log = lbEl(gap, 'lobby-info__log');
        LB_CHANGES.forEach(([version, date, entries]) => {
            const group = lbEl(log, 'lobby-info__release');
            const hd = lbEl(group, 'lobby-info__release-head');
            lbText(hd, version, 'lobby-info__release-version');
            lbText(hd, date, 'lobby-info__release-date');
            lbLink(hd, 'Release notes', `In game: opens the ${version} release notes`);
            entries.forEach(([subject, ref]) => {
                const row = lbOn(lbEl(group, 'lobby-info__entry lobby-info__entry--link'), 'toast', `In game: opens ${ref} on GitHub`);
                lbEl(row, 'lobby-info__bullet');
                lbText(row, subject, 'lobby-info__entry-text');
                lbText(row, ref, 'lobby-info__entry-ref');
            });
        });
    }

    // Compact since 2026-12-04 (owner: "too big, can be way smaller, it barely fits a few messages"): no channel column
    // (OOC, the default, goes unlabelled and the others carry their colour as an edge and a tag), no hint line, one slim
    // composer, and the send button is an icon. The log follows new lines only while you're at its bottom; read further
    // up and a pill says how many came in (lbRender keeps the scroll).
    function lbChat(parent) {
        const chat = lbEl(parent, 'lobby-chat');
        chat.id = 'chat';
        const frame = lbEl(chat, 'lobby-chat__frame'); // the log and the pill that floats over its bottom edge
        const log = lbEl(frame, 'lobby-chat__log');
        log.id = 'chat-log';
        lb.chat.forEach(m => {
            const row = lbEl(log, `lobby-chat__line lobby-chat__line--${m.ch}` + (m.sys ? ' lobby-chat__line--system' : ''));
            lbText(row, m.t, 'lobby-chat__time');
            const body = lbEl(row, 'lobby-chat__body');
            if (m.sys) {
                lbText(body, m.sys, 'lobby-chat__system');
                return;
            }
            if (m.ch !== 'ooc') lbText(body, m.ch === 'admin' ? 'ADMIN' : m.ch.toUpperCase(), 'lobby-chat__channel lobby-chat__channel--' + m.ch);
            lbText(body, m.who + ':', 'lobby-chat__name' + (m.admin ? ' lobby-chat__name--admin' : ''));
            lbText(body, m.text, 'lobby-chat__text');
        });
        const pill = lbOn(lbEl(frame, 'lobby-chat__new'), 'jump');
        pill.title = 'Jump to the newest line';
        lbIcon(pill, 'arrowDown');
        lbText(pill, '', 'lobby-chat__new-label');

        const stacked = lbStageLayout();
        const composer = lbEl(chat, 'lobby-chat__composer lobby-chat__composer--' + lb.channel + (stacked ? ' lobby-chat__composer--stacked' : ''));
        const channels = stacked ? lbEl(composer, 'lobby-chat__composer-row') : composer;
        [['ooc', 'OOC', 'Everyone on the server'], ['looc', 'LOOC', 'Players near your character'], ['admin', 'Admin', 'The other admins']].forEach(([id, label, tip]) => {
            const b = lbOn(lbText(channels, label, `lobby-chat__channel-button lobby-chat__channel-button--${id}` + (lb.channel === id ? ' lobby-chat__channel-button--active' : '')), 'channel', id);
            b.title = tip;
        });
        const line = stacked ? lbEl(composer, 'lobby-chat__composer-row lobby-chat__composer-row--field') : composer;
        const input = h('input', 'lobby-chat__input');
        input.value = lb.draft;
        input.spellcheck = false;
        input.dataset.field = 'chat';
        input.placeholder = { ooc: 'Say something out of character', looc: 'Say something to players near you', admin: 'Message the other admins' }[lb.channel];
        line.append(input);
        const send = lbOn(lbEl(line, 'lobby-chat__send'), 'send');
        send.title = 'Send (Enter)';
        lbIcon(send, 'send');
    }

    // Players: who is here, who hosts, how each connection is. Accounts, not characters, so in a round it says who is
    // playing and not as whom (a job would give the station away). The host's ping is local; a slow connection says so.
    const LB_PING_TIERS = [[70, 'good', 3], [130, 'fair', 2], [Infinity, 'poor', 1]];

    function lbPlayerState(p, inRound) {
        if (p.pre === 'loading') return { key: 'loading', label: 'Loading', icon: 'refresh' };
        if (p.pre === 'away') return { key: 'away', label: 'Away ' + p.idle, icon: 'moon' };
        const spawned = p.you ? lb.spawned : p.pre !== 'notready';
        if (inRound) {
            if (p.pre === 'observing') return { key: 'ghost', label: 'Ghost', icon: 'ghost' };
            return spawned ? { key: 'round', label: 'In round', icon: 'user' } : { key: 'lobby', label: 'In lobby', icon: 'clock' };
        }
        if (p.pre === 'observing') return { key: 'observing', label: 'Observing', icon: 'eye' };
        const ready = p.you ? lb.ready : p.pre === 'ready';
        return ready ? { key: 'ready', label: 'Ready', icon: 'check' } : { key: 'notready', label: 'Not ready', icon: 'clock' };
    }

    function lbPlayers(parent) {
        const root = lbEl(parent, 'lobby-players');
        root.id = 'players';
        const inRound = lb.round === 'ongoing' || lb.round === 'ending';
        const list = lb.round === 'waiting' ? LB_PLAYERS.filter(p => ['henk', 'Spessman', 'ana'].includes(p.name)) : LB_PLAYERS;
        const host = list.find(p => p.host);
        const you = list.find(p => p.you);
        const tier = ms => LB_PING_TIERS.find(([max]) => ms < max);

        const stats = lbEl(root, 'lobby-players__stats');
        const stat = (label, build) => {
            const cell = lbEl(stats, 'lobby-players__stat');
            lbText(cell, label, 'lobby__eyebrow');
            build(lbEl(cell, 'lobby-players__stat-value'));
        };
        stat('Players', v => lbText(v, `${list.length} / 40`, 'lobby-players__big'));
        stat('Host', v => { lbIcon(v, 'host', 'lobby-players__host-icon'); lbText(v, host.name, 'lobby-players__big'); });
        stat('Your ping', v => {
            const [, name] = tier(you.ping);
            lbSignal(v, you.ping);
            lbText(v, you.ping + ' ms', 'lobby-players__big lobby-players__ms--' + name);
        });

        const head = lbEl(root, 'lobby-players__head');
        lbText(head, 'Player', 'lobby-players__col-name');
        lbEl(head, 'lobby__grow');
        lbText(head, 'Status', 'lobby-players__col-state');
        const pingCol = lbText(head, 'Ping', 'lobby-players__col-ping');
        pingCol.title = 'Round trip to the server, refreshed every few seconds';

        const rows = lbEl(root, 'lobby-players__list');
        list.forEach(p => {
            const [, tierName] = tier(p.ping);
            const row = lbEl(rows, 'lobby-players__row' + (p.you ? ' lobby-players__row--you' : '') + (p.host ? ' lobby-players__row--host' : ''));
            lbText(row, p.name, 'lobby-players__name' + (p.admin ? ' lobby-players__name--admin' : ''));
            if (p.host) lbText(row, 'Host', 'lobby-players__tag lobby-players__tag--host');
            if (p.admin) lbText(row, 'Admin', 'lobby-players__tag lobby-players__tag--admin');
            if (p.you) lbText(row, 'You', 'lobby-players__tag lobby-players__tag--you');
            lbEl(row, 'lobby__grow');
            const st = lbPlayerState(p, inRound);
            const state = lbEl(row, 'lobby-players__state lobby-players__state--' + st.key);
            lbIcon(state, st.icon, 'lobby-players__state-icon');
            lbText(state, st.label, 'lobby-players__state-label');
            const ping = lbEl(row, `lobby-players__ping lobby-players__ping--${tierName}`);
            if (p.lag) ping.title = 'A slow connection: its owner may lag';
            if (p.host) {
                lbText(ping, 'local', 'lobby-players__ms lobby-players__ms--local');
            } else {
                lbSignal(ping, p.ping);
                lbText(ping, p.ping + ' ms', 'lobby-players__ms lobby-players__ms--' + tierName);
            }
        });
    }

    // Three bars, lit by how good the round trip is: under 70 ms all, under 130 two, otherwise one.
    function lbSignal(parent, ms) {
        const [, name, lit] = LB_PING_TIERS.find(([max]) => ms < max);
        const sig = lbEl(parent, 'lobby-players__signal lobby-players__signal--' + name);
        for (let i = 1; i <= 3; i++) lbEl(sig, 'lobby-players__bar' + (i <= lit ? ' lobby-players__bar--on' : ''));
    }

    function lbLast(parent) {
        const root = lbEl(parent, 'round-end round-end--tab ' + (lb.noLast ? 'round-end--none' : 'round-end--ops'));
        root.id = 'last-round';
        const head = lbEl(root, 'round-end__header');
        lbText(head, 'Last round', 'lobby__eyebrow');
        lbText(head, 'Round 13 · 52 min', '');
        lbEl(head, 'round-end__spacer');
        lbText(head, 'Kept until the next round ends.', 'round-end__tab-note');

        const result = lbEl(root, 'round-end__result');
        result.id = 'round-end-result';
        lbText(result, 'Round result', 'lobby__eyebrow');
        const rr = lbEl(result, 'round-end__result-row');
        lbText(rr, 'Operatives win', 'round-end__title');
        lbText(rr, 'Station destroyed', 'round-end__destroyed');
        lbText(result, 'The nuclear device went off in the vault, three minutes before the shuttle docked.', 'round-end__reason');

        const facts = lbEl(root, 'round-end__facts');
        const fact = (label, divided) => {
            const f = lbEl(facts, 'round-end__fact' + (divided ? ' round-end__fact--divided' : ''));
            lbText(f, label, 'lobby__eyebrow');
            return lbEl(f, 'round-end__fact-value');
        };
        const mode = fact('Gamemode');
        lbText(mode, 'Secret', 'round-end__mode-configured round-end__struck');
        lbText(mode, '→', 'round-end__mode-configured');
        lbText(mode, 'Nuclear Emergency', 'round-end__mode round-end__ellipsis');
        const fate = fact('Your fate', true);
        lbText(fate, 'Died', 'round-end__fate round-end__dead');
        lbText(fate, 'Rory Lindqvist, Security Officer', 'round-end__fate-who round-end__ellipsis');

        const row = (parent, r, half) => {
            const dept = half ? ' round-end__row--antag' : ' lb-dept--' + LB_JOBS[r.job];
            const e = lbEl(parent, 'round-end__row' + dept + (half ? ' round-end__row--half' : '') + (r.you ? ' round-end__row--you' : ''));
            lbText(e, r.name, 'round-end__row-name round-end__ellipsis' + (r.alive ? '' : ' round-end__row-name--dead'));
            if (r.you) lbText(e, 'You', 'round-end__you');
            if (!half) lbText(e, r.job, 'round-end__row-job round-end__ellipsis lb-dept-text');
            lbText(e, r.alive ? 'Alive' : 'Dead', 'round-end__row-status ' + (r.alive ? 'round-end__alive' : 'round-end__dead'));
        };
        const ops = lbEl(root, 'round-end__section');
        ops.id = 'round-end-antagonists';
        const oh = lbEl(ops, 'round-end__section-head');
        lbText(oh, 'Operatives', 'round-end__section-label round-end__section-label--antag');
        lbText(oh, '3', '');
        const obj = lbEl(ops, 'round-end__objective');
        lbText(obj, 'Objective', 'round-end__objective-label');
        lbText(obj, 'Detonate the nuclear device on the station', 'round-end__objective-text');
        lbText(obj, 'Met', 'round-end__objective-result round-end__objective-result--met');
        const grid = lbEl(ops, 'round-end__ops-grid');
        [{ name: 'Vex Arden', alive: true }, { name: 'Kai Moreno', alive: true }, { name: 'Lu Petrov', alive: false }].forEach(r => row(grid, r, true));

        const crew = lbEl(root, 'round-end__crew');
        crew.id = 'round-end-crew';
        const ch = lbEl(crew, 'round-end__section-head');
        lbText(ch, 'Crew', 'round-end__section-label');
        lbText(ch, String(LB_LAST_CREW.length), '');
        const roster = lbEl(crew, 'round-end__roster');
        LB_LAST_CREW.forEach(r => row(roster, r, false));
    }

    // LobbyServerSettingsView's Refresh: the round's state in words, and which controls it offers.
    function lbAdmin(parent) {
        const scroll = lbEl(parent, 'lobby-admin__scroll');
        const form = lbEl(scroll, 'lobby-admin');
        form.id = 'server-settings';
        const idle = lbIdle();
        const warming = lb.round === 'starting';
        const card = lbEl(form, 'lobby-admin__card lb-tone--' + (lbRound().tone || 'neutral'));
        lbText(card, 'Round state', 'lobby__eyebrow');
        const body = lbEl(card, 'lobby-admin__card-body');
        const state = lbEl(body, '');
        const title = warming ? 'Starting in' : ({ loading: 'Loading station', ongoing: 'Round in progress', ending: 'Ending round' }[lb.round] || 'Waiting for players');
        let detail = 'Please wait…';
        if (warming) detail = lbClock(lb.secs);
        else if (lb.round === 'countdown') detail = 'Auto start in ' + lbClock(lb.secs);
        else if (lb.round === 'manual') detail = 'Manual start';
        else if (lb.round === 'held') detail = 'Auto start held. Start resumes it.';
        else if (idle) detail = 'Auto start at 4 connected';
        else if (lb.round === 'ongoing') detail = lbLong(lb.secs) + ' elapsed';
        else if (lb.round === 'ending') detail = lb.endHeld ? 'Summary held' : 'Lobby in ' + lbClock(lb.secs);
        lbText(state, title, 'lobby-admin__round-state');
        lbText(state, detail, 'lobby-admin__round-detail');
        const ready = lbEl(body, '');
        lbText(ready, 'Ready', 'lobby-admin__ready-label');
        lbText(ready, lb.round === 'waiting' ? '1/3' : `${lb.ready ? 7 : 6}/14`, 'lobby-admin__ready-ratio');

        lbText(form, 'Round controls', 'lobby-admin__section-title');
        const controls = lbEl(form, 'lobby-admin__controls');
        const button = (label, show, enabled, cls) => {
            if (!show) return;
            const b = lbText(controls, label, 'lobby-admin__button' + (cls ? ' ' + cls : '') + (enabled ? '' : ' lobby-admin__button--disabled'));
            if (enabled) lbOn(b, 'round-admin', label);
        };
        button('Start Round', idle, true, 'lobby-admin__button--start');
        button('Force Start', idle || warming, warming, 'lobby-admin__button--warn');
        button('Extend Timer', idle || warming, warming);
        button('Cancel Countdown', idle || warming, warming || lb.round === 'countdown', 'lobby-admin__button--warn');
        button('Stop Round', lb.round === 'ongoing', true, 'lobby-admin__button--danger');
        button('Hold Summary', lb.round === 'ending' && !lb.endHeld, true, 'lobby-admin__button--warn');
        button('Resume Summary', lb.round === 'ending' && lb.endHeld, true);

        lbText(form, 'Server info', 'lobby-admin__section-title');
        lbField(form, 'Server Name', 'RE:SS3D Sandbox');
        lbField(form, 'Message of the Day', LB_MOTD, true);

        lbText(form, 'Map and mode', 'lobby-admin__section-title');
        lbSelect(form, 'Map', 'Box Station', ['Box Station', 'Delta Station', 'Untitled map']);
        if (lb.round === 'loading') lbText(form, 'Loading map: Box Station…', 'lobby-admin__map-load lobby-admin__map-load--loading');
        else lbText(form, 'Map ready: Box Station', 'lobby-admin__map-load lobby-admin__map-load--ready');
        lbSelect(form, 'Game Mode', 'Secret', ['Secret', 'Extended', 'Nuclear Emergency']);
        const numbers = lbEl(form, 'lobby-admin__numbers');
        [['Player Cap', 40], ['Round Length (min)', 60], ['Minimum Connected', 4], ['Countdown (s)', 180], ['Minimum Operatives', 2]].forEach(([label, v]) => {
            const col = lbEl(numbers, 'lobby-admin__number');
            lbText(col, label, 'lobby-admin__label');
            lbInput(col, label, String(v));
        });

        lbText(form, 'Round rules', 'lobby-admin__section-title');
        lbRule(form, 'Allow Late Join', 'lateJoin', lb.lateJoin, '');
        lbRule(form, 'Auto Start Rounds', 'autoStart', lb.autoStart, 'Counts down on its own at 4 connected');
        lbText(form, 'Saved. Players see changes at once.', 'lobby-admin__status');
    }

    function lbInput(parent, key, value, multiline) {
        const i = h(multiline ? 'textarea' : 'input', 'lobby-admin__input');
        i.value = lb.fields[key] != null ? lb.fields[key] : value;
        i.spellcheck = false;
        i.dataset.field = 'admin:' + key;
        parent.append(i);
        return i;
    }

    function lbField(parent, label, value, multiline) {
        const f = lbEl(parent, 'lobby-admin__text' + (multiline ? ' lobby-admin__text--multiline' : ''));
        lbText(f, label, 'lobby-admin__label');
        lbInput(f, label, value, multiline);
    }

    function lbSelect(parent, label, value, items) {
        const f = lbEl(parent, 'lobby-admin__select');
        lbText(f, label, 'lobby-admin__label');
        const dd = lbEl(f, 'menu-dropdown');
        lbText(dd, lb.fields[label] || value, 'menu-dropdown__value');
        lbEl(dd, 'menu-dropdown__arrow');
        const list = lbEl(dd, 'menu-dropdown__list');
        items.forEach(v => lbText(list, v, 'menu-dropdown__item'));
        dd.dataset.select = label;
    }

    function lbRule(parent, label, key, on, reason) {
        const t = lbOn(lbEl(parent, 'lobby-admin__toggle' + (on ? ' lobby-admin__toggle--on' : '')), 'rule', key);
        if (reason) t.title = reason;
        lbIcon(lbEl(t, 'lobby-admin__checkmark'), 'tick');
        lbText(t, label, 'lobby-admin__toggle-text');
        if (reason) lbText(t, reason, 'lobby-admin__toggle-reason');
    }

    function lbJoin(root) {
        const overlay = lbEl(root, 'lobby-join lobby-join--open');
        overlay.id = 'lobby-join';
        const card = lbEl(overlay, 'lobby-join__card');
        const head = lbEl(card, 'lobby-join__header');
        lbText(head, 'Join the round', 'lobby-join__title');
        lbText(head, 'Round time', 'lobby-join__meta-key');
        lbText(head, lbLong(lb.secs), 'lobby-join__clock').dataset.lbClock = '';
        lbEl(head, 'lobby__grow');
        lbText(head, 'Esc', 'lobby__keycap');
        const close = lbOn(lbEl(head, 'lobby-join__close'), 'join-close');
        close.title = 'Close (Esc)';
        lbIcon(close, 'x');

        const body = lbEl(card, 'lobby-join__body');
        const jobs = lbEl(body, 'lobby-join__jobs');
        const open = lb.onlyFallback ? LB_OPEN.filter(([job]) => job === 'Assistant') : LB_OPEN.filter(([job]) => job !== lb.filled);
        const sh = lbEl(jobs, 'lobby-join__section-head');
        lbText(sh, 'Open jobs', 'lobby-join__section-title');
        lbText(sh, open.length + ' open', 'lobby-join__section-count');
        lbEl(sh, 'lobby__grow');
        lbText(sh, 'Pick a job to see what it does', 'lobby-join__hint');
        if (lb.filled || lb.onlyFallback) {
            const n = lbEl(jobs, 'lobby-join__notice' + (lb.filled ? ' lobby-join__notice--warning' : ''));
            lbIcon(n, lb.filled ? 'warning' : 'info');
            lbText(n, lb.filled ? `${lb.filled} filled up while you were choosing. Pick another job.`
                : 'Every other job is full right now. Assistant is always open, or you can observe instead.', 'lobby-join__notice-text');
        }
        const list = lbEl(jobs, 'lobby-join__job-list');
        open.forEach(([job, count, description]) => {
            const dept = LB_JOBS[job];
            const on = lb.picked === job;
            const item = lbEl(list, 'lobby-join__job-item lb-dept--' + dept + (on ? ' lobby-join__job-item--on' : ''));
            const row = lbOn(lbEl(item, 'lobby-join__job'), 'pick', job);
            lbEl(lbEl(row, 'lobby-join__ring'), 'lobby-join__ring-dot');
            lbIcon(lbEl(row, 'lobby-join__job-frame lb-dept--' + dept), LB_DEPT_ICON[dept], 'lb-tint');
            const text = lbEl(row, 'lobby-join__job-text');
            lbText(text, job, 'lobby-join__job-name');
            lbText(text, lbCap(dept), 'lobby-join__job-dept lb-dept-text lb-dept--' + dept);
            lbEl(row, 'lobby__grow');
            if (count) {
                lbText(row, count, 'lobby-join__job-count');
                lbText(row, 'open', 'lobby-join__job-count-word');
            } else {
                lbText(row, 'unlimited', 'lobby-join__job-count-word');
            }
            if (on) lbText(item, description, 'lobby-join__description');
        });
        const as = lbEl(jobs, 'lobby-join__as');
        lbIcon(lbEl(as, 'lobby-join__portrait-frame'), 'user', 'lobby-join__portrait');
        const at = lbEl(as, 'lobby-join__as-text');
        lbText(at, 'Joining as', 'lobby__eyebrow');
        lbText(at, lb.chars[lb.selected].name, 'lobby-join__character');
        const change = lbOn(lbEl(as, 'lobby-join__change'), 'switcher');
        change.id = 'lobby-join-change';
        change.title = 'Join as another of your characters';
        lbIcon(change, 'users');
        lbText(change, 'Change', 'lobby-join__change-label');
        const ok = lbEl(jobs, 'lobby-join__confirm' + (lb.picked ? ' lobby-join__confirm--dept lb-dept--' + LB_JOBS[lb.picked] : ' lobby-join__confirm--disabled'));
        if (lb.picked) lbOn(ok, 'join-confirm');
        const ct = lbEl(ok, 'lobby-join__confirm-text');
        lbText(ct, lb.picked ? 'Join as ' + lb.picked : 'Join', 'lobby-join__confirm-title');
        lbText(ct, 'Spawns you on the station straight away', 'lobby-join__confirm-subtitle');
        lbText(ok, 'Enter', 'lobby__keycap');

        // The manifest: who is aboard, by department; an open job nobody holds shows as a gap.
        const man = lbEl(body, 'lobby-join__manifest-section');
        const mh = lbEl(man, 'lobby-join__section-head');
        lbText(mh, 'Crew manifest', 'lobby-join__section-title');
        lbText(mh, LB_CREW.length + ' aboard', 'lobby-join__section-count');
        const grid = lbEl(lbEl(man, 'lobby-join__manifest-scroll'), 'lobby-join__manifest');
        const cols = [lbEl(grid, 'lobby-join__column lobby-join__column--left'), lbEl(grid, 'lobby-join__column')];
        LB_DEPTS.forEach((dept, i) => {
            const crew = LB_CREW.filter(([, job]) => LB_JOBS[job] === dept);
            const gaps = open.filter(([job]) => LB_JOBS[job] === dept && !LB_CREW.some(([, j]) => j === job));
            if (!crew.length && !gaps.length) return;
            const g = lbEl(cols[i < 4 ? 0 : 1], 'lobby-join__group lb-dept--' + dept);
            const gh = lbEl(g, 'lobby-join__group-head');
            lbIcon(gh, LB_DEPT_ICON[dept], 'lobby-join__group-icon lb-tint');
            lbText(gh, lbCap(dept), 'lobby-join__group-name');
            lbEl(gh, 'lobby__grow');
            lbText(gh, String(crew.length), 'lobby-join__group-count');
            crew.forEach(([name, job]) => {
                const r = lbEl(g, 'lobby-join__crew');
                lbText(r, name, 'lobby-join__crew-name');
                lbText(r, job, 'lobby-join__crew-job');
            });
            gaps.forEach(([job]) => lbText(g, `No ${job} aboard`, 'lobby-join__crew-missing'));
        });
    }

    function lbSwitcher(root) {
        const sw = lbEl(root, 'switcher switcher--open');
        sw.id = 'switcher';
        const head = lbEl(sw, 'switcher__head');
        lbText(head, 'Characters', 'switcher__title');
        lbText(head, `${lb.chars.length}/10`, 'switcher__count');
        lbEl(head, 'lobby__grow');
        lbText(head, 'Pick who you play', 'switcher__hint');
        const list = lbEl(sw, 'switcher__list');
        const full = lb.chars.length >= 10;
        lb.chars.forEach((c, i) => {
            const selected = i === lb.selected;
            const dept = c.high ? ' switcher__row--dept lb-dept--' + LB_JOBS[c.high] : '';
            const row = lbOn(lbEl(list, 'switcher__row' + dept + (selected ? ' switcher__row--selected' : '')), 'select-char', i);
            lbIcon(lbEl(row, 'switcher__portrait'), 'user', 'switcher__silhouette');
            const text = lbEl(row, 'switcher__text');
            lbText(text, c.name, 'switcher__name');
            const high = lbEl(text, 'switcher__high');
            if (c.high) {
                lbEl(high, 'lb-swatch lb-dept--' + LB_JOBS[c.high]);
                lbText(high, 'High:', 'switcher__high-prefix');
                lbText(high, c.high, 'switcher__high-job lb-dept-text');
            } else {
                lbText(high, 'No job preferences', 'switcher__high-prefix');
            }
            if (selected) {
                const s = lbEl(row, 'switcher__selected');
                lbIcon(s, 'check');
                lbText(s, 'Selected', 'switcher__selected-label');
            }
            const dup = lbEl(row, 'switcher__action' + (full ? ' switcher__action--disabled' : ''));
            dup.title = 'Duplicate';
            if (!full) lbOn(dup, 'duplicate', i);
            lbIcon(dup, 'duplicate');
            const only = lb.chars.length <= 1;
            const del = lbEl(row, 'switcher__action' + (only ? ' switcher__action--disabled' : ''));
            del.title = 'Delete';
            if (!only) lbOn(del, 'delete', i);
            lbIcon(del, 'trash');
            if (lb.confirmDelete === i) {
                const cf = lbEl(list, 'switcher__confirm');
                lbText(cf, `Delete ${c.name}? Their look, jobs and antag choices go with them. This can't be undone.`, 'switcher__confirm-text');
                const bs = lbEl(cf, 'switcher__confirm-buttons');
                const yes = lbOn(lbEl(bs, 'switcher__confirm-button switcher__confirm-button--danger'), 'delete-yes', i);
                lbIcon(yes, 'trash');
                lbText(yes, 'Delete', 'switcher__confirm-label');
                lbText(lbOn(lbEl(bs, 'switcher__confirm-button'), 'delete-no'), 'Keep', 'switcher__confirm-label');
            }
        });
        const foot = lbEl(sw, 'switcher__foot');
        const add = lbEl(foot, 'switcher__new' + (full ? ' switcher__new--disabled' : ''));
        if (!full) lbOn(add, 'new-char');
        lbIcon(add, 'plus');
        lbText(add, 'New character', 'switcher__new-label');
        lbText(foot, 'Ten characters is the most you can keep. Delete one to make room.', 'switcher__full' + (full ? '' : ' switcher__full--hidden'));
        return sw;
    }

    // Beside the button that opened it, vertically centred on it and kept on screen (LobbyView places it in C#).
    function lbPlaceSwitcher(root, sw) {
        const anchor = $(lb.join ? '#lobby-join-change' : '#lobby-switch-character', root);
        if (!anchor) return;
        const box = root.getBoundingClientRect();
        const scale = box.width / root.offsetWidth || 1;
        const a = anchor.getBoundingClientRect();
        if (lbStageLayout() && !lb.join) {
            const centre = (a.left + a.width / 2 - box.left) / scale;
            sw.style.left = Math.max(16, Math.min(root.offsetWidth - sw.offsetWidth - 16, centre - sw.offsetWidth / 2)) + 'px';
            sw.style.top = Math.max(16, (a.top - box.top) / scale - sw.offsetHeight - 14) + 'px';
            return;
        }
        const left = (a.right - box.left) / scale + 14;
        const mid = (a.top + a.height / 2 - box.top) / scale;
        const top = Math.max(16, Math.min(root.offsetHeight - sw.offsetHeight - 16, mid - 70));
        sw.style.left = left + 'px';
        sw.style.top = top + 'px';
    }

    function lbPrompt(root) {
        const p = lbEl(root, 'lobby-prompt');
        p.id = 'map-stop-prompt';
        const card = lbEl(p, 'lobby-prompt__card');
        lbText(card, 'Unsaved map changes', 'lobby-prompt__title');
        lbText(card, 'This new map has unsaved changes. Stopping the round unloads the station. Save and stop saves it under a new name first; Discard loses these edits.', 'lobby-prompt__text');
        const f = lbEl(card, 'lobby-admin__text');
        lbText(f, 'New map name', 'lobby-admin__label');
        const i = h('input', 'lobby-admin__input');
        i.value = lb.mapName;
        i.spellcheck = false;
        i.dataset.field = 'mapName';
        f.append(i);
        const named = lb.mapName.trim() !== '';
        if (!named) lbText(card, 'Give the map a name to save it.', 'lobby-prompt__error');
        const bs = lbEl(card, 'lobby-prompt__buttons');
        lbOn(lbText(bs, 'Cancel', 'lobby-admin__button'), 'prompt', 'cancel');
        lbOn(lbText(bs, 'Discard and stop', 'lobby-admin__button lobby-admin__button--danger'), 'prompt', 'discard');
        const save = lbText(bs, 'Save and stop', 'lobby-admin__button lobby-admin__button--start' + (named ? '' : ' lobby-admin__button--disabled'));
        if (named) lbOn(save, 'prompt', 'save');
    }

    function lbRender() {
        const chatRow = $('[data-lb-chat]');
        if (chatRow) chatRow.hidden = lb.tab !== 'chat';
        const cv = $('#lb-canvas');
        if (!cv) return;
        const focus = document.activeElement && cv.contains(document.activeElement) ? document.activeElement : null;
        const field = focus && focus.dataset.field;
        const caret = focus && focus.selectionStart;
        // Where the chat log was scrolled, read before the render replaces it (see the end of this function).
        const was = $('#chat-log', cv);
        const prev = was && { top: was.scrollTop, bottom: was.scrollTop + was.clientHeight >= was.scrollHeight - 4 };
        let root = $('.lobby', cv);
        if (!root) {
            root = h('div', 'lobby');
            const station = h('div', 'lobby__station');
            station.style.backgroundImage = cssUrl('Renders/PnCampfire');
            root.append(station, h('div', 'lobby__veil'));
            cv.append(root);
        }
        $$(':scope > :not(.lobby__station):not(.lobby__veil)', root).forEach(e => e.remove());
        root.classList.toggle('lobby--stage', lbStageLayout());
        lbSidebar(root);
        if (lbStageLayout()) lbStage(root);
        lbMain(root);
        if (lb.join) lbJoin(root);
        if (lb.switcher) lbPlaceSwitcher(root, lbSwitcher(root));
        if (lb.prompt) lbPrompt(root);
        $$('[data-lb-chip]').forEach(c => c.classList.toggle('is-on', c.dataset.lbChip === lb.chip));
        // The log follows new lines only if you were at its bottom (or opened it, or sent a line, or pressed the pill);
        // read further up, it stays where you were and the pill counts what came in below.
        const log = $('#chat-log', root);
        if (log) {
            const pill = $('.lobby-chat__new', root);
            const showPill = () => {
                pill.classList.toggle('lobby-chat__new--shown', lb.unread > 0);
                $('.lobby-chat__new-label', pill).textContent = lb.unread === 1 ? '1 new message' : lb.unread + ' new messages';
            };
            if (!prev || prev.bottom || lb.chatJump) {
                log.scrollTop = log.scrollHeight;
                lb.unread = 0;
            } else {
                log.scrollTop = prev.top;
                lb.unread += Math.max(0, lb.chat.length - lb.chatSeen);
            }
            lb.chatSeen = lb.chat.length;
            lb.chatJump = false;
            showPill();
            log.addEventListener('scroll', () => {
                // A log the next render has replaced can still fire a queued scroll; it must not clear the new pill's count.
                if (log.isConnected && lb.unread && log.scrollTop + log.clientHeight >= log.scrollHeight - 4) {
                    lb.unread = 0;
                    showPill();
                }
            });
        }
        if (field) {
            const again = $(`[data-field="${field}"]`, cv);
            if (again) {
                again.focus();
                if (caret != null) again.setSelectionRange(caret, caret);
            }
        }
    }

    // The shipped lobby's capture nearest each state (the local session showed "waiting for an admin", no countdown).
    const LB_OLD = {
        'pre-round': 'pre-round', 'ready': 'ready', 'waiting for players': 'pre-round', 'countdown held': 'pre-round',
        'loading': 'pre-round', 'starting': 'in-progress', 'in progress': 'in-progress', 'late join off': 'in-progress',
        'escape menu': 'in-progress', 'round over': 'round-over', 'join': 'join', 'join: job filled': 'join',
        'join: only assistant': 'join', 'switch character': 'switcher', 'delete character': 'switcher', 'chat': 'chat',
        'players': 'pre-round', 'players in round': 'in-progress', // no shipped Players tab: the nearest capture shows the panel
        'settings': 'settings', 'last round': 'round-over', 'server settings': 'server-settings', 'unsaved map': 'server-settings',
    };

    function lbState(name) {
        Object.assign(lb, LB_BASE, LB_STATES[name], { chip: name, chars: LB_CHARS.map(c => ({ ...c })), selected: 0, fields: {}, chatJump: true });
        lb.secs = LB_SECS[lb.round] || 0;
        lbRender();
        syncOld('#lb-stage', 'lobby-' + LB_OLD[name]);
    }

    function lbSetRound(round) {
        lb.round = round;
        lb.secs = LB_SECS[round] || 0;
    }

    function lbSend() {
        const text = lb.draft.trim();
        if (!text) return;
        const now = new Date();
        const t = `${String(now.getHours()).padStart(2, '0')}:${String(now.getMinutes()).padStart(2, '0')}`;
        lb.chat.push({ t, ch: lb.channel, who: mm.name.trim() || 'Spessman', admin: true, text });
        lb.draft = '';
        lb.chatJump = true; // your own line always brings you to the bottom
    }

    // Someone else speaks: n lines arrive at the end of the log (the bar above the lobby has the buttons).
    function lbIncoming(n) {
        const now = new Date();
        const t = `${String(now.getHours()).padStart(2, '0')}:${String(now.getMinutes()).padStart(2, '0')}`;
        for (let i = 0; i < n; i++) lb.chat.push({ ...LB_INCOMING[lb.incoming++ % LB_INCOMING.length], t });
        lbRender();
    }

    function lbDo(action, arg) {
        lb.chip = null;
        const c = lb.chars[lb.selected];
        switch (action) {
            case 'ready':
                lb.ready = !lb.ready;
                break;
            case 'join':
                Object.assign(lb, { join: true, picked: null, filled: null, onlyFallback: false, switcher: false });
                break;
            case 'join-close':
                Object.assign(lb, { join: false, switcher: false });
                break;
            case 'pick':
                lb.picked = arg;
                break;
            case 'join-confirm':
                toast(`In game: the lobby closes and ${c.name} spawns as ${lb.picked}`);
                Object.assign(lb, { join: false, switcher: false, picked: null, spawned: true });
                break;
            case 'observe':
                toast('In game: the lobby closes and you go in as a ghost');
                return;
            case 'card':
                toast('In game: the character window opens (the character setup tab)');
                return;
            case 'switcher':
                lb.switcher = !lb.switcher;
                lb.confirmDelete = null;
                break;
            case 'select-char':
                lb.selected = Number(arg);
                lb.switcher = false;
                break;
            case 'duplicate': {
                const i = Number(arg);
                lb.chars.splice(i + 1, 0, { ...lb.chars[i], name: lb.chars[i].name + ' (copy)' });
                if (i < lb.selected) lb.selected++;
                break;
            }
            case 'delete':
                lb.confirmDelete = Number(arg);
                break;
            case 'delete-no':
                lb.confirmDelete = null;
                break;
            case 'delete-yes': {
                const i = Number(arg);
                lb.chars.splice(i, 1);
                if (i < lb.selected || lb.selected >= lb.chars.length) lb.selected = Math.max(0, lb.selected - 1);
                lb.confirmDelete = null;
                break;
            }
            case 'new-char':
                lb.chars.push({ name: LB_NAMES[lb.chars.length % LB_NAMES.length], high: null });
                break;
            case 'music':
                lb.music = !lb.music;
                break;
            case 'next':
                lb.track = (lb.track + 1) % MM_TRACKS.length;
                lb.music = true;
                break;
            case 'bug':
                toast('In game: the bug report opens, with your log attached');
                return;
            case 'quit':
                clearTimeout(lbQuitTimer);
                if (lb.quitArmed) {
                    toast('In game: you leave the server, back to the main menu');
                    lb.quitArmed = false;
                } else {
                    lb.quitArmed = true;
                    lbQuitTimer = setTimeout(() => {
                        lb.quitArmed = false;
                        lbRender();
                    }, 3000);
                }
                break;
            case 'quit-disarm':
                clearTimeout(lbQuitTimer);
                lb.quitArmed = false;
                break;
            case 'back':
                toast('In game: the menu closes, back to your body');
                return;
            case 'tab':
                lb.tab = arg;
                break;
            case 'admin':
                lb.adminOn = !lb.adminOn;
                if (!lb.adminOn && lb.tab === 'admin') lb.tab = 'info';
                break;
            case 'channel':
                lb.channel = arg;
                break;
            case 'send':
                lbSend();
                break;
            case 'jump':
                lb.chatJump = true;
                break;
            case 'rule':
                if (arg === 'lateJoin') {
                    lb.lateJoin = !lb.lateJoin;
                } else {
                    lb.autoStart = !lb.autoStart;
                    if (lbIdle()) lbSetRound(lb.autoStart ? 'countdown' : 'manual');
                }
                break;
            case 'round-admin':
                if (arg === 'Start Round') lbSetRound('starting');
                else if (arg === 'Force Start') lbSetRound('ongoing');
                else if (arg === 'Extend Timer') lb.secs += 60;
                else if (arg === 'Cancel Countdown') lb.round === 'starting' ? lbSetRound('countdown') : lbSetRound('held');
                else if (arg === 'Stop Round') lb.prompt = true;
                else lb.endHeld = arg === 'Hold Summary';
                break;
            case 'prompt':
                lb.prompt = false;
                if (arg !== 'cancel') {
                    toast(arg === 'save' ? `In game: "${lb.mapName.trim()}" is saved, the station unloads` : 'In game: the edits are dropped, the station unloads');
                    Object.assign(lb, { spawned: false, ready: false });
                    lbSetRound('countdown');
                }
                break;
            case 'toast':
                toast(arg);
                return;
            default:
                return;
        }
        lbRender();
    }

    // The clock runs: a countdown to the start (then the warm-up, then the round), round time up, the summary down.
    function lbTick() {
        if (!$('#lb-canvas')) return;
        const r = lb.round;
        if (r === 'ongoing') {
            lb.secs++;
        } else if (r === 'countdown' || r === 'starting' || (r === 'ending' && !lb.endHeld)) {
            lb.secs--;
            if (lb.secs <= 0) {
                if (r === 'countdown') {
                    toast('In game: the station loads, then a short warm-up');
                    lbSetRound('starting');
                } else if (r === 'starting') {
                    toast(lb.ready ? 'In game: the round starts and you spawn' : 'In game: the round starts; you can still join');
                    if (lb.ready) lb.spawned = true;
                    lbSetRound('ongoing');
                } else {
                    toast('In game: everyone is back in the lobby');
                    Object.assign(lb, { spawned: false, ready: false });
                    lbSetRound('countdown');
                }
                lb.chip = null;
                lbRender();
                return;
            }
        } else {
            return;
        }
        $$('[data-lb-timer]').forEach(e => { e.textContent = r === 'ongoing' ? lbLong(lb.secs) : lbClock(lb.secs); });
        $$('[data-lb-clock]').forEach(e => { e.textContent = lbLong(lb.secs); });
    }

    // ══════════════════════════════════════════════════════════════════════
    // Character window: the shipped window's content in the character setup reference's look
    // ══════════════════════════════════════════════════════════════════════
    const CW_SKIN = ['#f6c6a6', '#f0d3bf', '#e2b48f', '#d6a079', '#b77a52', '#8f5a3c', '#6f432e', '#4a2c22'];
    const CW_EYES = ['#3a2a20', '#4d7fb0', '#4d8f5e', '#8a7d34', '#7d8a8a', '#b8862f', '#6a3f2a', '#2c2c30'];
    const CW_HAIR_COLOURS = ['#141414', '#3b2416', '#6e4126', '#8a3a1c', '#9a6a3e', '#b8923c', '#e3c77a', '#f1ead6', '#8d8d8d',
        '#f4f4f4', '#c0281c', '#e0601c', '#f2a183', '#ef8fb8', '#8a3ec6', '#2f5fe0', '#2f9e4a', '#1aa3a0'];
    // Names as the shipped window shows them, keyed to the baked pictures (Art/Icons/Lobby/Styles).
    const CW_STYLES = {
        hair: [['None', 'hair-none'], ['Anime', 'anime'], ['Beep', 'beep'], ['Fry', 'fry'], ['Afro', 'afro'], ['Afro 2', 'afro2'],
            ['Balding 1', 'balding1'], ['Balding 2', 'balding2'], ['Big CEO', 'bigceo'], ['Clown', 'clown'], ['Crew Cut', 'crewcut'],
            ['Dyhr', 'dyhr'], ['Emo', 'emo'], ['Fancy Kid', 'fancykid'], ['Grizzly Outlaw', 'grizzlyoutlaw'],
            ['Hipster Ponytail', 'hipsterponytail2'], ['Long Hair Long', 'longhairlong'], ['Long Hair Medium', 'longhairmedium'],
            ['Long Hair Short', 'longhairshort'], ['Mane', 'mane'], ['Mohawk', 'mohawk'], ['Mohawk Alt', 'mohawkalternative'],
            ['Mullet', 'mullet'], ['Poofy Bangs', 'poofybangsshort'], ['Short Hair', 'shorthair'], ['Short Messy', 'shortmessy'],
            ['Simple 1', 'simple1'], ['Simple 2', 'simple2'], ['Simple 3', 'simple3'], ['Simple Hime', 'simplehime']]
            .map(([name, key]) => [name, key === 'hair-none' ? key : 'hair-humanhair' + key]),
        beard: [['None', 'beard-none'], ['Danish Full', 'danishfull'], ['Amish', 'amish'], ['Cabron', 'cabron'], ['Chaplin', 'chaplin'],
            ['Dali', 'dali'], ['Danish Mustache', 'danishmustache'], ['Freeman', 'freeman'], ['Frenchie', 'frenchie'], ['Full', 'full'],
            ['Fuller', 'fuller'], ['Fu Manchu', 'fumanchu'], ['Goatee', 'goatee'], ['Mayor', 'mayor'], ['Mustache', 'mustache'],
            ['Mutton Chops', 'muttonchops'], ['Plumber', 'plumber'], ['Rancher', 'rancher'], ['Saxon', 'saxonthegnsstache'],
            ['Shadow', 'shadow'], ['Usual Mike', 'usualmike']]
            .map(([name, key]) => [name, key === 'beard-none' ? key : 'beard-humanfacehair' + key]),
        eyebrows: [['None', 'eyebrows-none'], ['Default', 'default'], ['Bold', 'bold'], ['Circle', 'circle'], ['Classic', 'classic'],
            ['Dainty', 'dainty']].map(([name, key]) => [name, key === 'eyebrows-none' ? key : 'eyebrows-humaneyebrows' + key]),
    };
    // Departments and jobs as the shipped Jobs tab lists them; null slots = not in the game yet.
    const CW_JOBS = [
        ['command', [['Captain', 'Captain', '1 slot'], ['Head of Personnel', null, null]]],
        ['science', [['Research Director', null, null], ['Scientist', null, null]]],
        ['security', [['Head of Security', null, null], ['Security', 'SecurityOfficer', '1 slot'], ['Detective', null, null]]],
        ['cargo', [['Quartermaster', null, null], ['Cargo Technician', 'CargoTechnician', null]]],
        ['engineering', [['Chief Engineer', 'ChiefEngineer', null], ['Engineer', 'Engineer', 'unlimited'], ['Atmospheric Technician', null, null]]],
        ['service', [['Bartender', 'Bartender', null], ['Chef', 'Chef', null], ['Janitor', 'Janitor', null]]],
        ['medical', [['Chief Medical Officer', null, null], ['Doctor', 'Doctor', 'unlimited'], ['Chemist', 'Chemist', null]]],
        ['civilian', [['Assistant', 'Assistant', 'unlimited']]],
    ];
    const CW_LEVELS = ['high', 'medium', 'low', 'never'];
    const CW_WIDE = ['jobs', 'antags'];
    // The shipped window's capture behind each tab of the design switch.
    const CW_OLD = { profile: 'appearance', body: 'appearance', skin: 'appearance', hair: 'appearance', beard: 'appearance', jobs: 'jobs', antags: 'antags' };
    const cw = {
        swatch: { skin: 1, eyes: 3, hair: 1 },
        style: { hair: 'Long Hair Medium', beard: 'None', eyebrows: 'Default' },
        jobs: {},
        dirty: false,
    };

    function cwMarkDirty(dirty = true) {
        cw.dirty = dirty;
        const save = $('[data-cw-save]');
        if (!save) return;
        save.classList.toggle('cw-save--dirty', dirty);
        $('[data-cw-state]', save).textContent = dirty ? 'unsaved changes' : 'saved';
        $$('.cw-small-button', save).forEach(b => b.classList.toggle('cw-small-button--disabled', !dirty));
    }

    function cwSwatches() {
        const sets = { skin: CW_SKIN, eyes: CW_EYES, hair: CW_HAIR_COLOURS };
        $$('[data-cw-swatches]').forEach(host => {
            const kind = host.dataset.cwSwatches;
            host.textContent = '';
            sets[kind].forEach((colour, i) => {
                const s = h('div', 'cw-swatch' + (cw.swatch[kind] === i ? ' cw-swatch--selected' : ''));
                s.style.backgroundColor = colour;
                s.dataset.cwSwatch = kind + ':' + i;
                host.append(s);
            });
        });
    }

    function cwStyles() {
        $$('[data-cw-styles]').forEach(host => {
            const kind = host.dataset.cwStyles;
            host.textContent = '';
            CW_STYLES[kind].forEach(([name, file]) => {
                const t = h('div', 'cw-style' + (cw.style[kind] === name ? ' cw-style--selected' : ''));
                t.style.backgroundImage = cssUrl('Styles/' + file);
                t.title = name;
                t.dataset.cwStyle = kind + ':' + name;
                host.append(t);
            });
            const label = $(`[data-cw-style-name="${kind}"]`);
            if (label) label.textContent = cw.style[kind].toLowerCase();
        });
    }

    function cwJobs() {
        const host = $('[data-cw-jobs]');
        if (!host) return;
        host.textContent = '';
        CW_JOBS.forEach(([dept, jobs]) => {
            const box = h('div', 'cw-dept lb-dept--' + dept);
            const head = h('div', 'cw-dept__head');
            const glyph = h('div', 'cw-dept__glyph');
            const u = cssUrl(LB_DEPT_ICON[dept]);
            glyph.style.webkitMaskImage = u;
            glyph.style.maskImage = u;
            head.append(glyph, h('div', 'cw-dept__name', { text: dept }));
            box.append(head);
            jobs.forEach(([name, icon, slots]) => {
                const open = slots != null;
                const row = h('div', 'cw-job' + (open ? '' : ' cw-job--locked'));
                const ic = h('div', 'cw-job__icon');
                if (icon) ic.style.backgroundImage = cssUrl('Jobs/' + icon);
                else {
                    ic.classList.add('cw-dept__glyph');
                    ic.style.webkitMaskImage = u;
                    ic.style.maskImage = u;
                }
                row.append(ic, h('div', 'cw-job__name', { text: name }));
                if (open) {
                    row.append(h('div', 'cw-job__slots', { text: slots }));
                    const seg = h('div', 'menu-segmented cw-seg');
                    const level = cw.jobs[name] || 'never';
                    CW_LEVELS.forEach(l => {
                        const o = h('div', 'menu-segmented__option cw-level--' + l + (l === level ? ' menu-segmented__option--selected' : ''),
                            { text: l === 'medium' ? 'med' : l });
                        o.dataset.cwJob = name + ':' + l;
                        seg.append(o);
                    });
                    row.append(seg);
                } else {
                    row.append(h('div', 'cw-job__locked', { text: 'not in the game yet' }));
                }
                box.append(row);
            });
            host.append(box);
        });
    }

    function cwPicker() {
        const list = $('[data-cw-chars]');
        if (!list) return;
        ['Omar Maddox', 'Ada Brandt', 'Mags Okafor'].forEach(n => list.append(h('div', 'menu-dropdown__item', { text: n })));
        list.append(h('div', 'menu-dropdown__item', { text: '+ new character' }));
    }

    function cwSetHigh(name, level) {
        // One job can be High: setting another demotes the old one to Medium, as the shipped window does.
        if (level === 'high') Object.keys(cw.jobs).forEach(k => { if (cw.jobs[k] === 'high' && k !== name) cw.jobs[k] = 'medium'; });
        cw.jobs[name] = level;
        const high = Object.keys(cw.jobs).find(k => cw.jobs[k] === 'high');
        const outfit = $('[data-cw-outfit] .menu-dropdown__value');
        if (outfit && outfit.textContent.startsWith('high job')) outfit.textContent = `high job (${high ? high.toLowerCase() : 'none: assistant'})`;
        cwJobs();
    }

    function buildCharwin() {
        const cv = $('#cw-canvas');
        if (!cv) return;
        $('[data-cw-model]', cv).style.backgroundImage = 'url(renders/lobby-character.png)';
        cwSwatches();
        cwStyles();
        cwJobs();
        cwPicker();
        cwMarkDirty(false);

        cv.addEventListener('click', e => {
            const tab = e.target.closest('[data-cw-tabs] > .menu-tab');
            if (tab) {
                cv.classList.toggle('cw--wide', CW_WIDE.includes(tab.dataset.tab));
                syncOld('#cw-stage', 'charwin-' + CW_OLD[tab.dataset.tab]);
                return;
            }
            const sw = e.target.closest('[data-cw-swatch]');
            if (sw) {
                const [kind, i] = sw.dataset.cwSwatch.split(':');
                cw.swatch[kind] = Number(i);
                cwSwatches();
                cwMarkDirty();
                return;
            }
            const st = e.target.closest('[data-cw-style]');
            if (st) {
                const [kind, name] = st.dataset.cwStyle.split(':');
                cw.style[kind] = name;
                cwStyles();
                cwMarkDirty();
                return;
            }
            const job = e.target.closest('[data-cw-job]');
            if (job) {
                const [name, level] = job.dataset.cwJob.split(':');
                cwSetHigh(name, level);
                cwMarkDirty();
                return;
            }
            const picked = e.target.closest('[data-cw-chars] > .menu-dropdown__item');
            if (picked) {
                toast(picked.textContent.startsWith('+') ? 'In game: a new random character, saved at once'
                    : `In game: switches to ${picked.textContent}${cw.dirty ? ', asking to save or discard first' : ''}`);
                return;
            }
            if (e.target.closest('[data-cw-angle] .menu-segmented__option')) {
                toast('In game: the booth turns the character to that side; dragging turns it freely');
                return;
            }
            if (e.target.closest('[data-cw-antag] .menu-segmented__option, [data-cw-fallback] .menu-segmented__option, [data-cw-outfit] .menu-dropdown__item')) {
                cwMarkDirty();
                return;
            }
            const act = e.target.closest('[data-cw]');
            if (!act) return;
            switch (act.dataset.cw) {
                case 'random-name': {
                    const input = $('[data-cw-name]', cv);
                    input.value = LB_NAMES[Math.floor(Math.random() * LB_NAMES.length)];
                    cwMarkDirty();
                    break;
                }
                case 'random-look':
                    cw.swatch.skin = Math.floor(Math.random() * CW_SKIN.length);
                    cw.swatch.eyes = Math.floor(Math.random() * CW_EYES.length);
                    cw.swatch.hair = Math.floor(Math.random() * CW_HAIR_COLOURS.length);
                    ['hair', 'beard', 'eyebrows'].forEach(k => { cw.style[k] = CW_STYLES[k][Math.floor(Math.random() * CW_STYLES[k].length)][0]; });
                    cwSwatches();
                    cwStyles();
                    cwMarkDirty();
                    toast('In game: body, colours and styles roll; the name and jobs stay');
                    break;
                case 'save':
                    if (cw.dirty) toast('In game: saved to your profile');
                    cwMarkDirty(false);
                    break;
                case 'discard':
                    if (cw.dirty) toast('In game: back to the last save');
                    cwMarkDirty(false);
                    break;
                case 'lobby':
                    toast(cw.dirty ? 'In game: asks to save or discard, then back to the lobby' : 'In game: back to the lobby');
                    break;
                default:
                    break;
            }
        });
        cv.addEventListener('input', e => { if (e.target.matches('[data-cw-name]')) cwMarkDirty(); });
        cv.addEventListener('pointerup', e => { if (e.target.closest('.menu-slider')) cwMarkDirty(); });
        $('[data-cw-viewport]', cv).addEventListener('pointerdown', () => toast('In game: drag turns the character (the lobby stage does the same)'));
    }

    function buildLobby() {
        const cv = $('#lb-canvas');
        if (!cv) return;
        const chips = $('[data-lb-chips]');
        Object.keys(LB_STATES).forEach(name => {
            const b = h('button', 'chip-btn', { text: name });
            b.dataset.lbChip = name;
            b.addEventListener('click', () => lbState(name));
            chips.append(b);
        });
        lb.layout = 'b';
        lb.chat = LB_CHAT.slice();
        lb.chatSeen = lb.chat.length;
        $$('[data-lb-incoming]').forEach(b => b.addEventListener('click', () => lbIncoming(Number(b.dataset.lbIncoming) || 1)));
        cv.addEventListener('click', e => {
            const t = e.target.closest('[data-lb], [data-mm]');
            if (!t || !cv.contains(t)) return;
            if (t.dataset.lb) {
                lbDo(t.dataset.lb, t.dataset.arg);
            } else if (settingsAct(t.dataset.mm, t.dataset.arg)) {
                lb.chip = null;
                lbRender();
            }
        });
        cv.addEventListener('input', e => {
            const f = e.target.dataset.field;
            if (!f) return;
            if (f === 'chat') lb.draft = e.target.value;
            else if (f.startsWith('admin:')) lb.fields[f.slice(6)] = e.target.value;
            else if (f === 'mapName') {
                lb.mapName = e.target.value;
                lbRender();
            }
        });
        cv.addEventListener('keydown', e => {
            if (e.key === 'Enter' && e.target.dataset.field === 'chat') lbDo('send');
        });
        cv.addEventListener('pointerdown', e => dragMenuSlider(e, (key, v) => {
            if (key === 'volume') lb.volume = v;
            else settingFromSlider(cv, key, v);
        }, key => {
            if (key !== 'volume') lbRender(); // the changed-from-default dot
        }));
        // Dropdowns are wired page-wide (wireMenus); keep their picks in the state.
        cv.addEventListener('click', e => {
            const item = e.target.closest('.menu-dropdown__item');
            if (!item) return;
            if (item.closest('.settings-panel__select')) mm.settings.resolution = item.textContent;
            const dd = item.closest('[data-select]');
            if (dd) lb.fields[dd.dataset.select] = item.textContent;
        });

        // Esc closes the top thing while the pointer is over the screen, as in game.
        let over = false;
        cv.addEventListener('pointerenter', () => { over = true; });
        cv.addEventListener('pointerleave', () => { over = false; });
        document.addEventListener('keydown', e => {
            if (!over || e.key !== 'Escape') return;
            if (mm.listening && lb.tab === 'settings') {
                settingsAct('listen', mm.listening);
                lbRender();
            }
            else if (lb.prompt) lbDo('prompt', 'cancel');
            else if (lb.switcher) lbDo('switcher');
            else if (lb.join) lbDo('join-close');
            else if (lb.quitArmed) lbDo('quit-disarm');
            else if (lb.spawned) lbDo('back');
        });
        setInterval(lbTick, 1000);
        lbState('pre-round');
    }

    // ══════════════════════════════════════════════════════════════════════
    // States: every element in each of its states
    // ══════════════════════════════════════════════════════════════════════
    // Hover, pressed and focus are pseudo-classes. To show them side by side, each :hover / :active / :focus rule in
    // components.css gets a twin right after it with .is-hover / .is-pressed / .is-focus instead: same specificity, same
    // place in the cascade, so a forced state draws exactly like the real one.
    function addForcedStates() {
        const sheet = [...document.styleSheets].find(s => s.href && s.href.endsWith('/components.css'));
        if (!sheet) return;
        let rules;
        try { rules = sheet.cssRules; } catch { return; } // opened from disk: the file banner says so
        const rx = /:hover|:active|:focus(?![-\w])/;
        const swap = s => s.replace(/:hover/g, '.is-hover').replace(/:active/g, '.is-pressed').replace(/:focus(?![-\w])/g, '.is-focus');
        for (let i = rules.length - 1; i >= 0; i--) {
            const r = rules[i];
            if (!(r instanceof CSSStyleRule) || !rx.test(r.selectorText)) continue;
            const sel = r.selectorText.split(',').map(s => s.trim()).filter(s => rx.test(s)).map(swap).join(', ');
            sheet.insertRule(`${sel} { ${r.style.cssText} }`, i + 1);
        }
    }

    // One row per element: [name, markup, the element in it that takes the state, { state: classes, or attributes }].
    // The markup goes through the normal builders (data-slot, data-build, data-icon), so a state is the real component.
    const HOVER = { rest: '', hover: 'is-hover' };
    const PRESS = { idle: '', hover: 'is-hover', pressed: 'is-hover is-pressed' };
    const STATES = {
        hud: [
            ['gear slot', '<div data-slot="UI/Card|glyph"></div>', '[data-slot]', HOVER],
            ['hand', '<div data-slot="Rendered/Radio|wide|L"></div>', '[data-slot]',
                { rest: '', hover: 'is-hover', active: 'inventory-slot--active', 'active, hover': 'inventory-slot--active is-hover' }],
            ['equipment frame', '<div class="equipment-grid"><div data-slot="Inventory/BeepHead|frame"></div></div>', '[data-slot]', HOVER],
            ['equipment pocket', '<div class="equipment-grid"><div data-slot="Inventory/BeepPocket|frameless|frame"></div></div>', '[data-slot]', HOVER],
            ['sheet frame', '<div class="character-paperdoll state-sheet"><div><div data-slot="Inventory/Waist|frame|sm"></div></div></div>', '[data-slot]', HOVER],
            ['storage cell', '<div class="storage-panel"><div class="storage-slot"><div class="storage-slot__icon" data-icon="Rendered/CD"></div></div></div>', '.storage-slot', HOVER],
            ['pile cell', '<div class="pile-picker"><div class="pile-picker__cell"><div class="pile-picker__shadow" data-icon="Rendered/CD"></div><div class="pile-picker__icon" data-icon="Rendered/CD"></div></div></div>', '.pile-picker__cell', HOVER],
            ['radial', '<div class="state-radial"><div data-build="radial"></div></div>', '[data-build]',
                Object.fromEntries(RADIAL.map(o => [o.label, { 'data-point': o.label }]))],
        ],
        menu: [
            ['tab', '<div class="menu-tabs"><div class="menu-tab">tab</div></div>', '.menu-tab',
                { idle: '', hover: 'is-hover', selected: 'menu-tab--selected', disabled: 'menu-tab--disabled' }],
            ['segmented option', '<div class="menu-segmented"><div class="menu-segmented__option">option</div></div>', '.menu-segmented__option',
                { idle: '', hover: 'is-hover', selected: 'menu-segmented__option--selected' }],
            ['text field', '<div class="state-field"><input class="menu-text-field" placeholder="Enter name" spellcheck="false"></div>', 'input',
                { empty: '', focus: 'is-focus', filled: { value: 'Ezra Hale' } }],
            ['dropdown', '<div class="state-field"><div class="menu-dropdown"><div class="menu-dropdown__value">value</div><div class="menu-dropdown__arrow"></div><div class="menu-dropdown__list"><div class="menu-dropdown__item">value</div><div class="menu-dropdown__item">another</div><div class="menu-dropdown__item">third</div></div></div></div>', '.menu-dropdown',
                { closed: '', hover: 'is-hover', open: 'menu-dropdown--open' }],
            ['slider', '<div class="state-field"><div class="menu-slider" data-value="0.6"><div class="menu-slider__tracker"></div><div class="menu-slider__fill"></div><div class="menu-slider__dragger"></div></div></div>', '.menu-slider',
                { idle: '', hover: 'is-hover', dragging: 'menu-slider--dragging' }],
            ['button', '<div class="menu-button"><div class="menu-button__tip"></div><div class="menu-button__text">continue</div></div>', '.menu-button', PRESS],
            ['secondary button', '<div class="menu-button menu-button--secondary"><div class="menu-button__tip"></div><div class="menu-button__text">back</div></div>', '.menu-button', PRESS],
            ['style tile', '<div class="style-tile"></div>', '.style-tile', { idle: '', hover: 'is-hover', selected: 'style-tile--selected' }],
        ],
        editor: [
            ['tool', '<div class="storage-panel"><div class="storage-slot map-editor-icon-btn"><div class="map-editor-icon-btn__icon" data-icon="MapEditor/construct.svg"></div><div class="map-editor-icon-btn__key">1</div></div></div>', '.map-editor-icon-btn',
                { rest: '', hover: 'is-hover', active: 'map-editor-icon-btn--active', disabled: 'map-editor-icon-btn--disabled' }],
            ['palette slot', '<div class="storage-panel state-pad"><div class="map-editor-slot"><div class="map-editor-slot__icon-frame"><div class="me-thumb me-thumb--floor" style="--c:#8b8e92"></div></div><div class="map-editor-slot__label">grey</div></div></div>', '.map-editor-slot',
                { rest: '', hover: 'is-hover', picked: 'map-editor-slot--active' }],
            ['slot, no render', '<div class="storage-panel state-pad"><div class="map-editor-slot"><div class="map-editor-slot__icon-frame"><div class="map-editor-slot__icon map-editor-slot__icon--glyph" data-icon="MapEditor/settings.svg"></div></div><div class="map-editor-slot__label">smes</div></div></div>', '.map-editor-slot',
                { rest: '', hover: 'is-hover', picked: 'map-editor-slot--active' }],
            ['family slot', '<div class="storage-panel state-pad"><div class="map-editor-slot map-editor-slot--family"><div class="map-editor-slot__icon-frame"><div class="me-thumb me-thumb--door" style="--c:#34e2ec"></div><div class="map-editor-slot__variant">standard</div><div class="map-editor-slot__badge">1/2</div><div class="map-editor-slot__cycle map-editor-slot__cycle--previous">‹</div><div class="map-editor-slot__cycle map-editor-slot__cycle--next">›</div></div><div class="map-editor-slot__label">medical airlock</div></div></div>', '.map-editor-slot',
                { rest: '', hover: 'is-hover', picked: 'map-editor-slot--active' }],
            ['sub-tab', '<div class="storage-panel state-pad"><div class="map-editor-subcat-row"><div class="map-editor-subcat-tab">floors</div></div></div>', '.map-editor-subcat-tab',
                { idle: '', hover: 'is-hover', selected: 'map-editor-subcat-tab--active' }],
            ['mode tab', '<div class="map-editor-mode-rail"><div class="menu-tab map-editor-mode-tab">upper</div></div>', '.menu-tab',
                { idle: '', hover: 'is-hover', selected: 'menu-tab--selected' }],
            ['switch', '<div class="map-editor-switch"><div class="map-editor-switch__thumb"></div></div>', '.map-editor-switch',
                { off: '', hover: 'is-hover', on: 'map-editor-switch--on' }],
            ['camera dial', '<div class="state-dial"><div data-build="camera-dial"></div></div>', '[data-build]',
                { rest: '', ...Object.fromEntries(DIAL.map(v => [v.label, { 'data-point': v.label }])) }],
        ],
    };

    // Runs before the builders, so each copy is then built like any other placeholder on the page.
    function buildStates() {
        $$('[data-states]').forEach(host => {
            (STATES[host.dataset.states] || []).forEach(([name, markup, target, states]) => {
                const row = h('div', 'state-row');
                row.append(h('div', 'state-row__name', { text: name }));
                Object.entries(states).forEach(([label, set]) => {
                    const item = h('div', 'demo-item');
                    item.innerHTML = markup;
                    const t = $(target, item);
                    if (typeof set === 'string') set.split(' ').filter(Boolean).forEach(c => t.classList.add(c));
                    else Object.entries(set).forEach(([k, v]) => t.setAttribute(k, v));
                    item.append(h('div', 'cap', { text: label }));
                    row.append(item);
                });
                host.append(row);
            });
        });
    }

    // ══════════════════════════════════════════════════════════════════════
    // Gameplay: the tracker and one card per surface (#gameplay/<id>)
    // ══════════════════════════════════════════════════════════════════════
    // Shown on both panels that use the readout.
    const PRESSURE_BUG = 'Shipped bug: `PressureFlowReadout` adds both of the pipe node’s class names as one string, so neither matches and the node has no style in game. The redraw shows it fixed.';

    const GP_STATUS = [
        ['not-started', 'not started'], ['captured', 'captured'], ['redrawn', 'redrawn, not ported'],
        ['drawn', 'new, not built'], ['approved', 'approved'], ['ported', 'in the game'], ['verified', 'checked in the game'],
        ['not-porting', 'won’t port'],
    ];
    const GP_STATUS_LABEL = Object.fromEntries(GP_STATUS);
    const gpInGame = s => ['ported', 'verified'].includes(s.status);

    // One row per surface: this array draws the tracker and the cards. A status change is a one-line edit here.
    // files: uxml and uss under Assets/Content/Systems/UI/, view under Assets/Scripts/SS3D/. The card's states come
    // from gameplay/trees.js; changed rows are [part, now, restyled]; calls are its notes (the decisions page links to
    // them); ingame names a capture in references/in-game/gameplay/ once the port lands.
    const MI = 'MachineInterface/';
    const MI_DOC = 'Machine document (own, order 100)';
    const HUD_DOC = 'Main HUD document (own, order −10)';
    const OVERLAY = 'Shell · Overlay';
    // Rows most machine panels share with the shell card.
    const AS_SHELL = ['Shell, identity, sections, buttons, switches, bars', 'see shell and shared parts', 'see [shell and shared parts](#gameplay/machine-shell)'];
    const GAMEPLAY_SURFACES = [
        // ── Machines ──
        { id: 'machine-shell', group: 'Control and shared parts', name: 'Shell and shared parts', layer: MI_DOC, status: 'redrawn',
            files: { uxml: MI + 'Components/MachineWindow.uxml', uss: [MI + 'MachineInterfaceTheme.uss', MI + 'Tokens/diegetic-*.uss', MI + 'Components/*.uss'], view: 'UI/MachineInterface/Components/*.cs, MachineInterfaceHost.cs' },
            summary: 'The device every panel draws in (`DiegeticDeviceShell`, on a dimmed and blurred world) and the parts the panels share. The states show the shipped component preview template; each panel card shows the parts in use.',
            changed: [
                ['Machine palette', '`diegetic-tokens.uss`: chassis #37383b, screen #0f1114, raised #23262b, body #171a1e, inset #0a0b0d, success #35a02c, warning #ee9037, danger #b94848, accent rust', 'The shared tokens only: plates `--ui-float`, sections `--ui-section`, tints `--ui-editor-button` / `--ui-editor-field`, wells `--ui-menu-field`, state `--ui-ok` / `--ui-warn` / `--ui-danger` / `--ui-info`; no accent'],
                ['Host scrim', 'Dark overlay over the blurred world', 'Black at 45 % (the blur is unchanged)'],
                ['Chassis', 'Grey #37383b, 20 px corner, 1 px border', 'The storage panel grown into a device: near-black at 96 %, its dark 2 px edge and 9.55 px corner'],
                ['Header', 'Model name, a PWR OK word, ×', 'The device’s icon in its category colour, the code alone, the connection line as a pill, a power icon (words only when it’s wrong), ×; the category colour edges the chassis'],
                ['Bezel and screen', '#0a0a0a bezel around a #0f1114 screen', 'Black bezel, the near-black plate on it'],
                ['Identity', 'Gurajada 32 px title, grey subtitle', 'Disket title, Kode subtitle (dim) and metadata (faint)'],
                ['Connection row', 'Its own row under the header', 'A pill in the header, its dot a plug icon that pings'],
                ['Sections', '#171a1e body, #23262b header band', 'One light tint with a rule under the title: no header band, as on the main menu'],
                ['Buttons', '#23262b, rust when pressed; blue for swipe and buy; red tint for danger', 'Light tint with a Disket label; the panel’s main action (blue in code) is the white plate; danger is an outline over its soft fill'],
                ['Switches, toggle pills', 'Rust thumb and border when on', 'The map editor’s switch: outline track; on is an `--ui-ok` line, thumb and soft fill'],
                ['Steppers', 'Inset squares', 'Storage cells'],
                ['Status dot, badges', 'Tone colours on tinted boxes', 'Same roles on `--ui-*` tones; the status chip’s badge is dropped (the headline says it)'],
                ['Status chip, banners', 'Tinted box with a full 1 px tone border, a headline, a badge and a sentence', 'Beside the machine’s name: a state icon and a short headline, with a few words under it only when there is something to do'],
                ['ID gate and strip', 'Rust press, a 4 px 3D lip, a blue swipe button', 'Flat; swipe is the white plate; scanning overlay info, denied danger; the open strip takes the ok soft fill'],
                ['Inline ID reader', 'Lock glyph grey / green / red, 3D button', 'The same lock on tokens; flat button'],
                ['Bars and scroller', 'Inset tracks; grey scroll tracker', 'Near-black tracks; a thin scroller with a white-line thumb'],
                ['Type', 'Gurajada, Liberation Sans, Spessman', 'Disket Mono Bold labels, Kode Mono text, sized to the new faces; line boxes follow them'],
            ],
            calls: [
                'The machines’ own palette maps onto the shared tokens: no machine-only colour or token remains. The port retires `diegetic-tokens.uss` and `diegetic-tones.uss`.',
                'The device framing (chassis, bezel, screen) is layout, so it stays and only takes the bible’s plate, edge and corner.',
                'A switched-on control is `--ui-ok`, not the editor’s white: on/off is a machine’s state, as the lobby’s Ready.',
                'Code’s blue buttons (swipe ID, buy) are the panel’s main action: the white plate, as Join on the menu.',
                'The shipped rust (accent, picked tabs, gas bars) goes: selection is a white line or plate, a highlighted gas is info.',
                'Colours that are data stay as code sets them: gas swatches and mix segments, the scanner doll’s wound tints.',
            ] },
        { id: 'apc', group: 'Power and wiring', name: 'APC', layer: MI_DOC, status: 'redrawn',
            files: { uxml: MI + 'Templates/ApcPowerController.uxml', uss: MI + 'Templates/ApcPowerController.uss', view: 'UI/MachineInterface/Bindings/ApcPowerControllerBinder.cs' },
            summary: 'Grid and load, battery and diagnostics on the left; the ID-gated connected systems on the right. Sample view models through `MachineInterfaceSubSystem`, as the dev harness does.',
            changed: [AS_SHELL,
                ['Status chip', 'Tinted box, Gurajada headline', 'Soft state fill, 3 px state edge, Disket headline, outlined badge'],
                ['Power flow', 'Two inset metrics around an arrow', 'Two near-black tiles, a faint arrow'],
                ['Battery', 'Green / amber / red bar, Spessman state', 'State fill on a near-black track; the state word in its colour'],
                ['Diagnostics', 'Spessman lines in tone colours', 'Kode Mono in the same tones'],
                ['Connected systems', 'Rust left edge when on, green dot', 'An ok edge and dot when on, faint when off; names in Disket'],
                ['Gated column', '#171a1e box with a raised border', 'A tint, so the gate and the unlocked list share one plate'],
            ] },
        { id: 'smes', group: 'Power and wiring', name: 'SMES', layer: MI_DOC, status: 'redrawn',
            files: { uxml: MI + 'Templates/SmesUnitInterface.uxml', uss: MI + 'Templates/SmesUnitInterface.uss', view: 'UI/MachineInterface/Bindings/SmesUnitBinder.cs' },
            summary: 'Status banner, storage cells and power flow, input and output rates.',
            changed: [AS_SHELL,
                ['Status banner', 'Tinted, bordered banner', 'Soft fill with a 3 px state edge; Disket headline'],
                ['Storage cells', 'Inset cells filled green / amber / red', 'Outlined cells filled in the state’s colour'],
                ['Power flow', 'Inset node boxes, glyph arrows', 'Near-black tiles; the core one tinted and outlined; arrows in state colour'],
                ['Rate controls', 'Bar, stepper, rust toggle', 'The shared bar, stepper cells and switch'],
            ] },
        { id: 'air-alarm', group: 'Atmospherics', name: 'Air alarm', layer: MI_DOC, status: 'redrawn',
            files: { uxml: MI + 'Templates/AirAlarmInterface.uxml', uss: MI + 'Templates/AirAlarmInterface.uss', view: 'UI/MachineInterface/Bindings/AirAlarmInterfaceBinder.cs' },
            summary: 'ID reader, zone readings and gas bars, preset modes, connected devices with a detail panel.',
            changed: [AS_SHELL,
                ['Metric tiles', 'Inset, bordered', 'Near-black tiles, Disket captions'],
                ['Gas bars', 'Grey, rust for the highlighted gas, amber, red', 'Dim, info, warn, danger on near-black tracks'],
                ['Preset modes', 'Raised tiles; active is rust (or red, blue, grey)', 'Tinted rows; the running mode is the white plate (danger or info fill for those variants)'],
                ['Device list', 'Selected row inset with a border', 'Selected row outlined white over near-black'],
                ['Device detail', 'Inset box, rust toggles and filters', 'Near-black box, ok switches'],
            ],
            calls: ['The running preset is the white plate (active is the plate, as a picked tab); Panic keeps its red and Fill its blue as filled plates.'] },
        { id: 'scrubber', group: 'Atmospherics', name: 'Scrubber', layer: MI_DOC, status: 'redrawn',
            files: { uxml: MI + 'Templates/ScrubberUnitInterface.uxml', uss: MI + 'Templates/ScrubberUnitInterface.uss', view: 'UI/MachineInterface/Bindings/ScrubberInterfaceBinder.cs' },
            summary: 'ID reader, status chip, input mix, power and the per-gas filter toggles.',
            changed: [AS_SHELL,
                ['Gas bars', 'Grey and rust', 'Dim and info'],
                ['Filter toggles', 'Inset toggle, rust thumb', 'The compact switch: ok when filtering'],
                ['Section rules', 'Grey hairlines', '`--ui-cell-edge`'],
            ] },
        { id: 'vent', group: 'Atmospherics', name: 'Vent', layer: MI_DOC, status: 'redrawn', notes: 'Shipped bug: the pipe node has no style.',
            files: { uxml: MI + 'Templates/VentUnitInterface.uxml', uss: MI + 'Templates/VentUnitInterface.uss', view: 'UI/MachineInterface/Bindings/VentInterfaceBinder.cs' },
            summary: 'ID reader, status chip, pressure readout, power and the target pressure.',
            changed: [AS_SHELL,
                ['Pressure readout', 'The room node inset; the pipe node bare (shipped bug, see the call)', 'Two equal tiles; the pipe node takes its raised style'],
                ['Target', 'Stepper in inset squares', 'Stepper cells'],
            ],
            calls: [PRESSURE_BUG] },
        { id: 'filter', group: 'Atmospherics', name: 'Gas filter', layer: MI_DOC, status: 'redrawn',
            files: { uxml: MI + 'Templates/FilterUnitInterface.uxml', uss: MI + 'Templates/FilterUnitInterface.uss', view: 'UI/MachineInterface/Bindings/FilterInterfaceBinder.cs' },
            summary: 'ID reader, status chip, the three ports with their mixes, flow controls and the gas filter list.',
            changed: [AS_SHELL,
                ['Port cards', 'Inset bordered cards; raised core', 'Near-black cards; the core tinted and outlined; a full or warning port outlined warn'],
                ['Gas filter rows', 'Rust border, thumb and percent when filtering', 'Ok border, switch and percent'],
                ['Mix bars', 'Coloured segments on an inset track', 'The same segment colours on near-black'],
            ] },
        { id: 'mixer', group: 'Atmospherics', name: 'Gas mixer', layer: MI_DOC, status: 'redrawn',
            files: { uxml: MI + 'Templates/MixerUnitInterface.uxml', uss: MI + 'Templates/MixerUnitInterface.uss', view: 'UI/MachineInterface/Bindings/MixerInterfaceBinder.cs' },
            summary: 'ID reader, status chip, two inputs and the outlet, flow controls and the mix ratio.',
            changed: [AS_SHELL,
                ['Port cards', 'Inset bordered cards', 'Near-black cards; warnings outlined warn'],
                ['Ratio bar', 'Inset bar with a strong border', 'Near-black track; the segments keep their gas colours'],
            ] },
        { id: 'pump', group: 'Atmospherics', name: 'Gas pump, volume pump, digital valve', layer: MI_DOC, status: 'redrawn', notes: 'Shipped bug: the pipe node has no style.',
            files: { uxml: MI + 'Templates/PumpUnitInterface.uxml', uss: MI + 'Templates/PumpUnitInterface.uss', view: 'UI/MachineInterface/Bindings/PumpInterfaceBinder.cs' },
            summary: 'The same panel drives gas pumps, volume pumps and digital valves (the valve hides the set point). Sample pump states.',
            changed: [AS_SHELL,
                ['Flow line', 'The room node inset, the pipe node bare (shipped bug, see the call); grey status', 'Two equal tiles, the outlet’s raised (the bug fixed); Disket caption, Kode value'],
                ['Set point', 'Stepper in inset squares', 'Stepper cells'],
            ],
            calls: [PRESSURE_BUG] },
        { id: 'meter', group: 'Atmospherics', name: 'Gas meter', layer: MI_DOC, status: 'redrawn',
            files: { uxml: MI + 'Templates/GasMeterInterface.uxml', uss: MI + 'Templates/GasMeterInterface.uss', view: 'UI/MachineInterface/Bindings/MeterInterfaceBinder.cs' },
            summary: 'No ID gate: pressure with its safe band, history, stats, the gas composition and Next line.',
            changed: [AS_SHELL,
                ['Pressure box', 'Inset, red border when over', 'Near-black; danger outline when over'],
                ['Track and safe band', 'Tinted green band, state fill', 'Ok soft band, state fill'],
                ['History bars', 'Grey, the newest in tone', 'Faint, the newest in tone'],
                ['Stats', 'Raised boxes', 'Near-black tiles'],
                ['Composition rows', 'Hairlines, amber hazard percent', 'Rules in `--ui-cell-edge`, warn hazard'],
            ],
            calls: ['Shipped bug, not fixed: `MeterInterfaceBinder` sets the chassis power light from the line’s state, so a line over pressure or contaminated reads “NO PWR”. Drawn as shipped.'] },
        { id: 'canister', group: 'Atmospherics', name: 'Gas canister', layer: MI_DOC, status: 'not-started', notes: 'In the game since 2026-12-09 (PR #1702) in the old machine look; never captured or redrawn here.',
            files: { uxml: MI + 'Templates/GasCanisterInterface.uxml', uss: MI + 'Templates/GasCanisterInterface.uss', view: 'UI/MachineInterface/Bindings/CanisterInterfaceBinder.cs' },
            summary: 'Tank pressure and contents, a release valve and its pressure. Added to the game after this page was drawn.' },
        { id: 'vending', group: 'Supply', name: 'Vending machine', layer: MI_DOC, status: 'ported', since: '2026-12-16',
            files: { uxml: MI + 'Templates/VendingMachineInterface.uxml', uss: MI + 'Templates/VendingMachineInterface.uss', view: 'UI/MachineInterface/Bindings/VendingMachineBinder.cs' },
            summary: 'Products with stock and the dispense tray. Nothing sells until the viewer reads their ID.',
            changed: [AS_SHELL,
                ['Product cards', 'Inset #0a0b0d squares', 'Near-black cards, white line on hover; out of stock in danger, faded as now'],
                ['Lock badge, vending', 'Raised round badge; blue dot on a dim overlay', 'The same on tokens: info dot'],
                ['Tray', '#050505 box, raised rows', 'Near-black well, tinted rows'],
            ],
            calls: [
                'A locked card shows its stock count where the drawing says “ID”.',
                'Every good takes the trade orange: the colour per product on this page is sample data.',
                'The shell’s redrawn parts are styled under this panel only; the shared shell isn’t ported.'] },
        { id: 'id-console', group: 'Control and shared parts', name: 'ID console', layer: MI_DOC, status: 'redrawn', notes: 'Shipped bug: its sections draw empty.',
            files: { uxml: MI + 'Templates/IdConsoleInterface.uxml', uss: MI + 'Templates/IdConsoleInterface.uss', view: 'UI/MachineInterface/Bindings/IdConsoleBinder.cs' },
            summary: 'The debug ID console: prompt and target card, access levels with toggle pills, the edit log.',
            changed: [AS_SHELL,
                ['Level rows', 'Bare rows', 'Rows split by a rule in `--ui-cell-edge`'],
                ['Toggle pills', 'Inset; blue tint when granted', 'Tinted; granted outlined and filled ok'],
                ['Status and log lines', 'Green Spessman terminal text', 'Kode Mono: the prompt dim, the target white, the log faint (colour is kept for state)'],
                ['Locked', 'Two grey lines (“Present Change ID clearance…”, “No target card inserted.”) over empty sections', 'Two card slots across the top (your ID, the card to edit), each saying what it holds or lacks in state colour; a Locked or Unlocked badge; the access lists dimmed under a veil naming what unlocks them'],
            ],
            calls: [
                'Locked is redrawn from scratch (owner, 2026-12-13: not clear enough). Two states, the game’s two waits: your ID lacks Change ID (red, a lock that shakes once), or it has it and there is no card to edit (blue, the empty slot blinking). The veil goes when both are met.',
                'Level rows get a hairline between them (new skin, no layout change) so a long list scans.',
                'The console’s green terminal text goes neutral (prompt dim, target white, log faint): colour is kept for state.',
                'Shipped bug, not fixed (the task is the bible only): `PanelSection` calls `Add` for its own tree, which goes to its content container, so every `ss3d:PanelSection` draws empty (this console and the component preview). Both are shown: as shipped, and patched at runtime.',
            ] },
        { id: 'health-scanner', group: 'Medical and chemistry', name: 'Health scanner', layer: MI_DOC, status: 'redrawn',
            files: { uxml: MI + 'Templates/HealthScannerInterface.uxml', uss: MI + 'Templates/HealthScannerInterface.uss', view: 'UI/MachineInterface/Bindings/HealthScanBinder.cs, Components/HealthScan*.cs' },
            summary: 'The handheld scanner: vitals monitor, body doll and organs, shock and wounds. `HealthScanViewModel.CreatePreview` samples.',
            changed: [AS_SHELL,
                ['Columns, hover card', 'Hairline boxes; raised card', 'Cell-edge boxes; a floating card with a white line'],
                ['Blood', 'A thin tube and bulb', 'A blood bag that empties, its surface rolling, the level on it and the bleed rate with falling drops (new drawing)'],
                ['Toxin', 'A half-circle needle gauge', 'A three-quarter ring of 20 segments, lit to the level and coloured by zone, the figure in the middle (new drawing)'],
                ['Heart', 'A grey trace with spikes, labels apart', 'A monitor: fine grid, a glowing trace with a running head, rhythm and SpO₂ on top, the heart beating (new drawing; the beats come from the rhythm word)'],
                ['Organs', 'A list under the gauge, brain under the vial', 'Five rings with organ icons, three over two'],
                ['Shock track', 'Void black, grey border', 'Black with `--ui-cell-edge`'],
                ['Wound rows', 'Inset, BRUTE n BURN n BLEEDING in words; pinned with a rust border', 'Near-black; a fist and a flame with numbers, a blinking drop for bleeding; pinned with a white line'],
                ['Doll', 'Harm masks tinted in code', 'Unchanged: the tints are the reading (data)'],
            ] },
        { id: 'uplink', group: 'Supply', name: 'Operative uplink', layer: MI_DOC, status: 'redrawn',
            files: { uxml: MI + 'Templates/OperativeUplinkInterface.uxml', uss: MI + 'Templates/OperativeUplinkInterface.uss', view: 'UI/MachineInterface/Bindings/OperativeUplinkBinder.cs' },
            summary: 'The telecrystal shop on a held item: category tabs, listings, detail and balance, delivery line, ledger. Sample squad balance on the shipped catalog.',
            changed: [AS_SHELL,
                ['Chassis', 'Warm grey rgb(47, 40, 38)', 'The shared plate with a 3 px danger top edge'],
                ['Tabs', 'Raised tabs, rust underline and active', 'Menu tabs; the open one white'],
                ['Listing rows', 'Dim rows grey; selected with a rust edge', 'Tinted rows; selected with a white edge'],
                ['Prices, shortfall', 'Amber', '`--ui-warn`'],
                ['Badges', 'Grey, red, amber outlines', 'Tint, danger, warn and dim chips'],
                ['Banners', 'Red and blue tints with a left edge', 'Danger and info soft fills with the same edge'],
                ['Facts, balance, delivery', 'Near-black boxes', 'Black wells; delivery to hand ok, to feet warn'],
            ],
            calls: ['The uplink’s warm chassis becomes the shared plate with a danger top edge: operatives are danger, as on the lobby’s Last Round.'] },
        { id: 'cargo-console', group: 'Supply', name: 'Cargo console', layer: MI_DOC, status: 'redrawn',
            files: { uxml: MI + 'Templates/CargoConsoleInterface.uxml', uss: MI + 'Templates/CargoConsoleInterface.uss', view: 'UI/MachineInterface/Bindings/CargoConsoleBinder.cs' },
            summary: 'The supply ordering console: station budget, catalog by category, orders awaiting approval and the credit ledger. Sample snapshot on the shipped catalog. In game since 2026-11-28; the first redraw pass missed it.',
            changed: [AS_SHELL,
                ['Chassis', 'Grey, 860 px', 'The shared plate with a cargo-orange top edge, 700 px'],
                ['Tabs and categories', 'Rust active tab and chip', 'Menu tabs with icons, the open one white; category chips with their department’s icon'],
                ['Pack cards', 'Manifest in blue; “350 CR”', 'A department edge, a box on the manifest, coins on the price in warn'],
                ['Order states', 'Outlined words', 'Chips with a state icon: pending warn, approved info, denied danger, delivered ok'],
                ['Ledger', 'Tone colours on figures', 'The same roles on `--ui-*` tones'],
            ],
            calls: ['Cargo has no shared category colour, so the console takes the cargo department’s orange.'] },

        // ── Inventory and HUD ──
        { id: 'main-hud', group: 'Inventory and HUD', name: 'Main HUD in frame', layer: HUD_DOC, status: 'redrawn',
            files: { uss: 'MainHud/MainHud.uss', view: 'UI/MainHud/MainHudView.cs' },
            summary: 'The whole HUD on the 1920 × 1080 frame, for the zones’ positions. Each part has its own card.',
            changed: [['Zones', 'Alerts top right, equipment bottom left, hands + gear bottom centre, intent bottom right, notice top centre', 'Unchanged, and the [vitals](#gameplay/vitals) column (new) on the right edge: healthy with empty hands, critical with an empty tank in the busy frame, as its alerts are'],
                ['Full UI', '–', 'A frame with everything a busy moment puts up, each part from its own card: speech chips, the comms feed, the OOC column, the ability bar, a notice and the vitals, to see where things fit (owner, 2026-12-14)'],
                ['Parts', 'Opaque #161616 chrome, rust accent', 'See-through wells and panels, white for active: each part’s card']] },
        { id: 'hands-strip', group: 'Inventory and HUD', name: 'Hands + gear strip', layer: HUD_DOC, status: 'ported', since: '2026-12-14', specimen: ['strip', 'slot'],
            files: { uss: ['MainHud/Components/HandsGearStrip.uss', 'MainHud/MainHud.uss', MI + 'Components/InventorySlot.uss'], view: 'UI/MainHud/Components/HandsGearStrip.cs, UI/MachineInterface/Components/InventorySlot.cs' },
            needs: 'Nothing on the strip (`HandsGearStrip`, its USS and `MainHud.uss`). The EVA switches (now on the ability bar) and the equipment grid have their own entries.',
            summary: 'The two hands on the middle of the screen, a quarter bigger than the rest; belt, ID and back on their left, the two pockets on their right.',
            changed: [
                ['Wells', 'Opaque #161616, 10 px corner, 1 px grey', 'The specimen’s `--ui-well` (50 %), 2 px line at 0.38, 15 % corner (hands 6 px)'],
                ['Place', 'The whole strip centred', 'The hands centred; belt, ID and back hang off their left, and the two pockets side by side off their right, so none moves the hands (owner, 2026-12-11, 2026-12-15 and 2026-12-16); the EVA switches moved beside the equipment toggle (owner, 2026-12-16)'],
                ['Hands', '96 × 96 px', 'The specimen’s wide slot a quarter bigger, 110 × 80 px beside 64 px gear (owner, 2026-12-11), with L and R in the inner top corners (C#: `InventorySlot.ShowHandMark`, a label in the well; `HandsGearStrip` sizes the hands 110 × 80)'],
                ['Item size', '38 px in a gear slot, 72 px in a hand', '50 px in a gear slot, 61 px in a hand'],
                ['Active hand', '2 px rust', 'The same line in `--ui-line-active`, with the halo held on outside it: 4 px of white at 0.22 (owner, 2026-12-15: the pulse “always on”; C#: `InventorySlot`’s halo element, shown by `MainHud.uss`)'],
                ['Shadow', 'None', 'A soft dark shadow under every slot’s line and item, here and in every container (owner, 2026-12-15: more contrast over the world). C#: blurred black copies, a ring on the line under the well and the sprite under the icon (`InventorySlot`, a USS `filter`)'],
                ['Hover', 'Border brightens (slot label shows)', 'Well and line brighten'],
                ['Divider', '1 px #2a2d35', 'Gone: one 6 px gap all along; the bigger slots tell the hands apart'],
                ['Hand glyphs', 'At 65 %', 'At the placeholder alpha 0.48'],
                ['Hover name', 'Grey chip', 'A floating plate, white Kode, only while Shift (examine) is held; the reserved hand’s “Reserved” and the Expand toggle’s name too (owner, 2026-12-15: no names otherwise)'],
                ['Open button', 'A black box at 55 %; rust when open', 'The icon alone, no box or outline, 11.5 px (was 14, then 10.5; owner, 2026-12-11 and 2026-12-15), at 0.7; full white under the pointer and while open'],
                ['ID and pockets', '`Neck` and `Pocket` glyphs, framed', 'The ID slot takes `BeepCard`, turned 45° left. Two pockets, /tg/’s left and right: each holds one small item, shown in it like the belt’s (owner, 2026-12-16: “two pocket slots, side by side. the item sits in them as normal slots would do, no container panel”). A pocket has no line, line shadow or fill, and its `BeepPocket` glyph stays under the item (owner, 2026-12-16: “remove the slot borders. keep the background icon on when theres items”). It was one frameless glyph that opened a pocket panel (2026-12-15)'],
                ['Moving item', 'Half opacity, grey border', 'Half opacity, dim-white line'],
                ['Reserved off hand', 'Rust ring and slash', 'Faded, a dim-white ring and slash'],
                ['Stack count', 'Black chip, styled inline in code', 'Bare Kode with a soft shadow, no chip (owner, 2026-12-11; C#: `InventorySlot`’s inline styles move to USS)'],
                ['Dual wield', 'Both wells outlined, the other gun’s in dim rust; a 24 × 12 rust clip across the gap', 'The other well’s line at 0.38, the active one white; the clip in the active line on a dark well, snapping open as the guns pair'],
            ],
            calls: [
                'Five gear slots: belt, ID and back, and the two pockets (2026-12-16); the specimen shows two.',
                'With the hands centred, three gear wells hang off the left and the two pockets off the right.',
                'A reserved off hand is faded with a neutral ban badge, not a warning colour: it is unavailable, not wrong.',
                'Dual wield (in the game since 2026-12-08) is drawn from the game’s classes on the captured strip, as there was no capture of it: the hands group gets `--dual-wield` and the clip element `HandsGearStrip` adds.',
            ] },
        { id: 'eva-switches', group: 'Inventory and HUD', name: 'EVA switches (internals, magboots)', layer: HUD_DOC, status: 'ported', since: '2026-12-16', link: '#gameplay/ability-bar',
            files: { uss: 'MainHud/Abilities/AbilityBar.uss', view: 'Systems/Health/EvaGearAbilities.cs' },
            needs: 'Nothing (`EvaGearAbilities`, `AbilityBarView`, `AbilityBar.uss`).',
            summary: 'On the ability bar, in the top-left corner, while their gear is worn: green while on (owner, 2026-12-16). They were chips on the equipment toggle’s row.',
            changed: [
                ['Place', 'Off the hands’ right, after the pocket', 'On the equipment toggle’s row, on its bottom edge, 2 px off it and each other (owner, 2026-12-16: “can be moved to the side of the equipment open button”)'],
                ['Size', '64 px wells, 38 px glyphs', '32 px wells, 20 px glyphs, a cell’s corner: half the toggle (owner, 2026-12-16)'],
                ['Well', '#161616, 2 px grey', '`--ui-well`, 2 px line at 0.38'],
                ['Off', 'Grey glyph', 'Dim glyph'],
                ['On', 'Green border and glyph', '`--ui-ok` line, soft fill and glyph, the fill glowing slowly'],
                ['Locked', 'At 45 %', 'Unchanged'],
                ['Hover name', 'Grey caps chip', 'Floating plate, Disket'],
            ] },
        { id: 'pinpointer', group: 'Inventory and HUD', name: 'Disk pinpointer chip', layer: HUD_DOC, status: 'not-started', notes: 'In the game since 2026-12-01 (PR #1582) in the old HUD look; never captured or redrawn here.',
            files: { uss: 'MainHud/Components/HandsGearStrip.uss', view: 'UI/MainHud/Components/PinpointerChip.cs' },
            summary: 'Above the hands while one holds a pinpointer: an arrow toward the disk and how near it is. Added to the game after this page was drawn.' },
        { id: 'equipment', group: 'Inventory and HUD', name: 'Equipment grid', layer: HUD_DOC, status: 'ported', since: '2026-12-16', specimen: ['equipment'],
            files: { uss: 'MainHud/Components/EquipmentGrid.uss', view: 'UI/MainHud/Components/EquipmentGrid.cs' },
            summary: 'The worn-gear doll behind its toggle, bottom left.',
            changed: [
                ['Panel', '#171a1e at 75 %, 1 px edge', 'None: the frames sit straight over the world, as the specimen’s'],
                ['Slots', 'Inset #0a0b0d wells', 'The specimen’s frames: a 2 px line, 6 px corner, 2 px apart, on the strip’s `--ui-well`'],
                ['Item and glyph size', '38 px', '50 px, 48 px for an empty slot’s glyph'],
                ['Empty glyphs', 'At 65 %', 'At 0.48'],
                ['Toggle', '#161616; rust line when open', 'A well; white line when open'],
            ],
            calls: [
                'The specimen’s fill is faint (15 %). The slots take the strip’s 50 % instead, so every slot of the inventory has one fill.',
                'Back, pockets, ID and belt are in the specimen’s grid but stay on the strip, where they are always in view, so those places are empty here. Suit storage takes the belt’s.',
            ] },
        { id: 'intent', group: 'Inventory and HUD', name: 'Intent module', layer: HUD_DOC, status: 'ported', since: '2026-12-15',
            files: { uss: 'MainHud/Components/IntentModule.uss', view: 'UI/MainHud/Components/IntentModule.cs' },
            summary: 'Help or Harm as one square, bottom right; a change morphs one icon into the other.',
            changed: [
                ['Shape', 'Two segments, #23262b, Gurajada 17 px', 'One 55 px square (owner, 2026-12-15: “one square only”, then a quarter bigger), docked on the right edge like the OOC tab so it comes in from outside the screen: only its inner corners round, 6 px'],
                ['Plate', 'Green or red fill on the chosen side, light text', 'The whole square is the intent’s plate, `--ui-ok` or `--ui-danger`, with the icon dark on it at 35 px'],
                ['Change', 'The chosen side pops in', 'A morph (owner, 2026-12-15): the old icon shrinks to 0.55, turns 25° and blurs 3 px away while the new one comes back from that look, and the plate eases to its colour; 220 ms, ease-out. Click the square to try it. C#: both icons stay in the square, and USS transitions opacity, scale, rotate and filter'],
                ['Key hint', 'Spessman key box', 'None (owner, 2026-12-12): the keys are on the Controls tab'],
            ],
            calls: ['Intent is state, so Help keeps green and Harm red as plates, rather than the white “picked” plate. `main-hud.md` §1 reserves status colours for alerts; the shipped module already colours intent, so this keeps it.'] },
        { id: 'alerts', group: 'Inventory and HUD', name: 'Alert icon stack', layer: HUD_DOC, status: 'redrawn',
            files: { uss: 'MainHud/Components/AlertIconStack.uss', view: 'UI/MainHud/Components/AlertIconStack.cs' },
            summary: 'Hazard chips, top right; critical ones pulse.',
            changed: [
                ['Place', '48 px from the top and right', '20 px from the top, as far in as the HUD’s other edges (owner, 2026-12-16: “closer to the top”); in the game too (`MainHud.uss`)'],
                ['Chip', '#0a0b0d, 2 px amber, 4 px corner', 'Near-black plate, 2 px `--ui-warn`, panel corner'],
                ['Critical', 'Red border and glyph, pulsing', '`--ui-danger`, still pulsing (C#: the tween’s two colours become tokens)'],
                ['Label', 'Raised grey chip, caps', 'Floating plate, Disket'],
            ],
            calls: ['The warning and critical colours are the bible’s clearer `--ui-warn` / `--ui-danger`, not the muted ones `main-hud.md` §1 describes.'] },
        { id: 'reticle', group: 'Inventory and HUD', name: 'Zone target reticle', layer: HUD_DOC, status: 'ported', since: '2026-12-05, with the game cursor', fresh: true,
            files: { uss: 'MainHud/MainHud.uss', view: 'UI/MainHud/Components/ZoneTargetReticle.cs, ZoneReticleDriver.cs, ZoneReticleMode.cs' },
            summary: 'In Harm a small crosshair at the cursor, red empty-handed and light with a gun; in Help with a treatment item, corner brackets and the zone’s name.',
            calls: [
                'Drawn as the game draws it, not restyled (owner, 2026-12-13): the colours are the game’s (grey, blue, red, light), the label its Spessman caps, the sizes the C#’s constants. The earlier redraw (white lines, Disket label) is gone.',
                'Harm never shows the zone’s name; only treating does.',
                'A throw or an aimed drop hides the reticle: the placing cross marks that spot instead.'] },
        { id: 'hud-notice', group: 'Inventory and HUD', name: 'HUD notice line', layer: HUD_DOC, status: 'redrawn',
            files: { uss: 'MainHud/MainHud.uss', view: 'UI/MainHud/MainHudView.cs' },
            summary: 'A refusal the player should hear about, top centre (added to the list: it ships in `MainHud.uss`).',
            changed: [['Plate', 'Amber-tinted box and border', 'Near-black plate with a 2 px warn edge; Kode']] },
        { id: 'storage', group: 'Inventory and HUD', name: 'Storage panels', layer: 'Storage document (own, order 0)', status: 'ported', since: '2026-12-14', specimen: ['storage'], pending: true,
            files: { uss: ['StoragePanel/StoragePanel.uss', MI + 'Components/InventorySlot.uss', 'MainHud/MainHud.uss'], view: 'UI/StoragePanel/StoragePanelView.cs, StoragePanelHost.cs, StoragePanelLayout.cs, StoragePanelPlacement.cs, StoragePanelTether.cs, UI/MachineInterface/Components/InventorySlot.cs' },
            needs: 'Nothing (`StoragePanelView`, `StoragePanel.uss`). The HUD’s hand and gear wells take the empty outline and the lit fill with it, and the [strip’s redraw](#gameplay/hands-strip) is in the game too.',
            summary: 'One panel per open container, above the slot it came from with a tether to it: by default (compact mode) the grid alone, its occupied cells lit; with compact mode off, a line with the icon, name, weight bar and × on top.',
            changed: [
                ['Panel', 'Opaque #171a1e, a raised header band', 'The specimen’s fill (`--ui-panel`, 55 %) and darker edge, hugging its grid: a backpack goes from 344 × 372 to 206 × 178 px'],
                ['Header', 'Three lines: name, count and ×; “Weight” and the number; the bar', 'None by default: compact mode, a setting on by default, is the grid alone and the slot’s open button closes the panel (owner, 2026-12-14). Off, one 22 px line: icon, name, weight bar, × (owner, 2026-12-11)'],
                ['Weight numbers', 'Always shown', 'In the bar’s place while it is pointed at'],
                ['Slot count, breadcrumb', '“12 slots”, the origin’s name', 'Gone: the grid shows the count, the tether the origin'],
                ['Weight bar', 'Blue, amber, red', '`--ui-info`, `--ui-warn`, `--ui-danger` on a light track, 5 px'],
                ['Slots', '72 px raised wells, 8 px apart', 'The specimen’s cells, 2 px apart, at 48 px: an item stays 42 px, only the room around it goes. Empty: the outline alone; occupied: lit with the panel’s edge colour, half of it under the pointer (owner, 2026-12-14, after the original demo; the HUD’s slots too)'],
                ['Place', 'Left edge at the slot that opened it', 'Centred over that slot, a tether in the panel’s edge colour from the slot to the panel; neighbours move apart; a nested box stacks above its parent. Dragged by its header, the panel stays put and the tether stretches (owner, 2026-12-14)'],
                ['Drag ghost', 'Raised square', 'Only the item’s icon under the pointer, no cell around it (owner, 2026-12-15; was a floating square with a white line); from the HUD’s wells too'],
            ],
            calls: [
                'Cells are 48 px, not the specimen’s 37: gameplay UI draws at screen size, and 37 px would shrink the items.',
                'The tether is the panel’s edge colour, its alpha and all (owner, 2026-12-14; the caret before it was the panel’s colour drawn solid). Its point stays on the slot (2 px into its line) and its 22 px base rides the panel’s edge facing the slot, 2 px off and clear of the corners; in place it is the old 22 × 12 caret.',
                'Every corner is a fixed px radius (the panel’s 11.2, a cell’s 7.2), so a wider or taller panel keeps the same corner.',
                'The states marked “captured” keep the places the panels had in the old screenshots, for comparing; the others show where the redraw puts them.',
            ] },
        { id: 'examine-hover', group: 'Inventory and HUD', name: 'Examine: hover name and detail', layer: OVERLAY, status: 'redrawn',
            files: { uss: 'Examine/Examine.uss', view: 'UI/Examine/GenericExamineHoverView.cs' },
            summary: 'The name at the cursor; Shift opens the detail text or image.',
            changed: [
                ['Plates', '#171a1e, 1 px grey', 'Floating plates with the dark 2 px edge'],
                ['Name', 'Liberation / Gurajada', 'Kode on hover; Disket on the detail panel'],
                ['Keywords', 'The formatter’s greens, ambers, reds', '`--ui-ok` / `--ui-warn` / `--ui-danger` (C#: `ExamineKeywordFormatter`’s colours)'],
            ] },
        { id: 'examine-window', group: 'Inventory and HUD', name: 'Examine window (search sheet)', layer: OVERLAY, status: 'redrawn', specimen: ['search'],
            files: { uss: ['Examine/Examine.uss', MI + 'Components/MachineWindow.uss'], view: 'UI/Examine/CharacterExamineWindowView.cs, Components/CharacterPaperdollGrid.cs' },
            summary: 'Search: another character’s gear. Hidden pockets show “?”, taking shows a spinner.',
            changed: [
                ['Window', 'Grey machine window at 75 %', 'A near-solid plate (`--ui-hud-panel`), the dark edge; Disket title over a rule'],
                ['Slots', 'Inset wells', 'The sheet’s outline frames, 6 px corners'],
                ['Hidden', 'Grey well, “?”', 'A tint, a Disket “?”'],
                ['Taking', 'Rust spinner and rust text', 'Info spinner, slot and text'],
                ['Hint', 'Rust “Click a slot to take”', 'Disket in `--ui-info`'],
            ],
            calls: ['The specimen’s body-shaped sheet loses to the shipped three-column grid.'] },
        { id: 'log-indicator', group: 'Inventory and HUD', name: 'Log indicator', layer: 'In-game console (uGUI)', status: 'not-porting',
            files: { view: 'UI/MainHud/Components/LogIndicatorView.cs' },
            reason: 'Not porting: the counter is the third-party in-game console’s own uGUI popup, which `LogIndicatorView` only turns on and off. It goes with the condemned console (no new uGUI). A UI Toolkit counter would be a new surface.' },
        { id: 'quick-look', group: 'Inventory and HUD', name: 'Character quick look', layer: OVERLAY, status: 'not-porting',
            files: { uss: 'Examine/Examine.uss', view: 'UI/Examine/CharacterQuickLookView.cs' },
            reason: 'Not porting: never shown. `ExamineOverlaySubSystem` only calls its `Hide()` (hovering a character shows the name; the sheet is Search only). Dead code to delete, not restyle.' },
        { id: 'held-menu', group: 'Inventory and HUD', name: 'Held item menu', layer: OVERLAY, status: 'ported', since: '2026-12-14', fresh: true, specimen: ['held'], pending: true,
            design: 'owner, 2026-12-14',
            files: { uss: 'Interactions/HeldItemMenu/HeldItemMenu.uss', view: 'Systems/Interactions/UI/HeldItemMenuView.cs, HeldItemMenuRules.cs' },
            summary: 'What an item on you can do, in a row over the slot you right-clicked it in (a hand, a gear slot, a storage cell): the [radial menu](#radial)’s band, wedge and labels unrolled.',
            calls: [
                'The radial’s own values: the black band at `--ui-radial-disc-alpha`, the white slice at its wedge’s 41 %, a 28 px icon over an 11 px Kode label. In game the slice takes the wheel’s 20 %, for the same linear-blending reason.',
                'Each verb is its own container, at least 72 × 60 with 10 % padding round its icon and label, and wider for a long name, which keeps 7 px either side (owner, 2026-12-14: “View Backpack” ran out of its box); 4 px in from the band’s edge and 2 px apart, as storage cells in their panel. The containers take the hand well’s 6 px corners (owner’s pick over the gear slot’s 9.6), the band 10 px so the two run parallel (kept, owner, 2026-12-14); both fixed, so a long row keeps them.',
                'No hub and no title: the item is in the slot right under it, and the caret points there.',
                'Every inventory slot opens it over itself: the hands, the gear and equipment wells, the pockets, storage cells (owner, 2026-12-14). Only a right click on the world keeps the wheel.',
                'Centred on its slot, a long list reaches over the slots beside it while it is open, and an edge pushes it back on screen; it closes on a pick.',
            ] },
        { id: 'vitals', group: 'Inventory and HUD', name: 'Vitals', layer: HUD_DOC, status: 'ported', since: '2026-12-14', fresh: true, specimen: ['vitals'], pending: true,
            design: 'owner, 2026-12-14, after /tg/’s health, health doll and internals icons',
            files: { uss: 'MainHud/Components/Vitals.uss', view: 'UI/MainHud/Vitals/VitalsColumn.cs, VitalsHud.cs, VitalsRules.cs' },
            needs: 'In the game, not yet looked at in it: the owner’s check of every state on a real body. The health percent is SS3D’s damage summed as /tg/ sums its own (100 less brute and burn on the parts still attached, less oxygen and toxin loss at 100 each on their critical line), to tune if a band reads wrong. The glow is a blurred black copy of the art, built once (layered faint strokes under the health line), so it may read lighter or darker than the drop-shadow here. The internals switch beside the hands stays, so internals have two buttons.',
            summary: 'Health, body and internals down the right edge, half again a gear slot each: a trace in the health band’s colour, the [health scanner](#gameplay/health-scanner)’s doll in /tg/’s damage colours, and the mask and tank. Pointed at, each names itself.',
            calls: [
                'Health keeps /tg/’s bands (full; over 80, 60, 40, 20 and 0 %; crit; dead) and its words: 100 % when full (in SquareDeal), nothing in between. The line is the icon’s middle and 4 px thick in every state, so it never jumps. The trace’s colour runs `--ui-ok` to `--ui-danger` through two in-between tokens, and its beat races in the two worst bands; a bright pulse sweeps it once a beat.',
                'The body is the scanner’s part layers at 31 × 62 in /tg/’s doll colours (owner): each part’s damage over its max in fifths, blue unhurt, then lime, yellow, amber, orange, and red blinking at the worst. A lost part blinks grey, a disabled one is a red and grey checker, dead all grey. A wounded part’s outline pulses /tg/’s #ff0033 over 3 s. Its click checks you over (examine yourself).',
                'Crit and death keep /tg/’s pictures: CRIT. on a plate flashing blue then yellow over a flat black bar edged orange, a red pulse with a white tip running along it; DEAD on a red plate edged grey over a grey-edged bar, a slow grey pulse.',
                'Internals are the owner’s renders of /tg/’s three, with its word in the corner: OFF in black, ON (the hose joined, the tank green), and ON on a plate in the render’s outline red with an empty tank. /tg/ draws the third but never shows it.',
                'No panels behind them (owner): the icons sit on the world under a faint black glow, half again a gear slot (96 px) each, 12 px apart, on the right edge (owner). No mood face (owner).',
            ] },
        { id: 'pile-picker', group: 'Inventory and HUD', name: 'Pile picker', layer: 'Shell · Hud (proposed)', status: 'drawn', fresh: true, specimen: ['pile'], pending: true,
            design: 'the old build’s many-items screenshot; owner, 2026-12-11',
            needs: 'New in game: nothing lists everything under the cursor today (the pick returns the topmost item only), so it needs that query and a small panel.',
            summary: 'Several items on one floor spot, as a 3-wide grid over it: pick the one you meant.',
            calls: [
                'The specimen’s plate and bare cells, at the storage cell’s 48 px so an item is as big as in an open bag.',
                'Only loose items are listed, not people, machines or the floor.',
            ] },
        { id: 'storage-move', group: 'Inventory and HUD', name: 'Storage move view', layer: '3D, not UI', status: 'not-porting',
            files: { view: 'Systems/Inventory/Containers/StorageMoveView.cs' },
            reason: 'Not UI: it is the hand’s reach and the item’s shrink in the 3D world. Its UI side, the dimmed moving slot, is on the strip and storage cards.' },

        // ── Overlays ──
        { id: 'radial', group: 'Overlays', name: 'Radial interaction menu', layer: OVERLAY, status: 'ported', since: '2026-12-08, PR #1699', specimen: ['radial'],
            files: { uss: 'Interactions/RadialInteractionMenu/RadialInteractionMenu.uss', view: 'Systems/Interactions/UI/RadialInteractionMenuView.cs, RadialInteractionPetal.cs' },
            summary: 'The [radial menu](#radial) specimen’s wheel: icon and name for each verb, a white wedge under the pointer, the held item in the see-through hub (click closes). Move the pointer round it.',
            changed: [
                ['Shape', 'Round 52 px buttons on a 240 px disc, a close button in the middle', 'The specimen’s 290 px wheel: a black ring, icon over name on it'],
                ['Disc and hub', '#23262b at 55 %, black close button', 'Black at `--ui-radial-disc-alpha`; the hub is the ring’s hole, with the held item and nothing behind it'],
                ['Verb tiers', 'A rust or green ring badge', 'No mark'],
                ['Hover', 'The button greys and scales', 'The white wedge turns to the verb'],
                ['Motion', 'Scale in', 'Scale in'],
            ],
            calls: [
                'The game’s radial has round buttons; this is the bible’s first specimen instead, which the owner prefers as the simpler one (2026-11-30). In the game since 2026-12-08 (`RadialInteractionMenuView`, with the wedge painted by `RadialWedgeElement`). Its wedge is 20 % white there, not this card’s 41 %: UI Toolkit blends in linear space, where the same value reads far whiter.',
                'Nothing marks a verb that arms the cursor or combines with the held item any more: the specimen has no such mark. Say if one should come back.',
                'The × is gone; clicking the hub still closes the menu. The hub shows the held item (a crowbar here) and is empty with empty hands.',
                'The wedge spans an even share of the wheel (at most 60°, as the specimen), so any number of verbs fits; the game caps at 12.',
            ] },

        { id: 'armed', group: 'Overlays', name: 'Armed interaction overlay', layer: OVERLAY, status: 'redrawn',
            files: { uss: 'Interactions/ArmedInteractionOverlay/ArmedInteractionOverlay.uss', view: 'Systems/Interactions/UI/ArmedInteractionOverlayView.cs' },
            summary: 'The reticle and chip while a targeted verb waits for its target.',
            changed: [
                ['Reticle', 'Rust, green, red', 'White (no target), `--ui-ok`, `--ui-danger`'],
                ['Chip', 'Grey panel', 'Floating plate; Kode label, faint cancel hint'],
                ['CAN’T', 'Red badge, light text', 'Danger plate, dark Disket'],
            ] },
        { id: 'progress-ring', group: 'Overlays', name: 'Delayed progress ring', layer: OVERLAY, status: 'redrawn',
            files: { view: 'Systems/Interactions/DelayedProgressRingSubSystem.cs, UI/ProgressRingElement.cs' },
            summary: 'A ring on the target for every timed step; done or the cancel reason linger briefly.',
            changed: [
                ['Track', 'Black at 45 %', 'A near-black disc under a black-48 % track, so it reads on bright floors'],
                ['Arc', 'Light blue, green, red set in code', '`--ui-info`, `--ui-ok`, `--ui-danger` (C#: the colours and caption styles are inline)'],
                ['Caption', 'White 13 px with a shadow', 'Kode with the same shadow'],
            ],
            calls: ['A dark disc goes under the ring (new part) for contrast; drop it if the ring should stay bare.'] },
        { id: 'speech', group: 'Overlays', name: 'Local speech bubbles and compose', layer: OVERLAY, status: 'ported', since: '2026-12-06, PR #1634', pending: true, picker: 'bubble-font',
            files: { uss: 'Comms/LocalSpeechBubbles/LocalSpeechBubble.uss', view: 'Systems/Comms/UI/LocalSpeechBubbleView.cs' },
            summary: 'Weighted speech chips over heads, action lines, the overflow chip and the compose field. Changed 2026-12-04 (owner: more colour coded, tighter, try another font; then: Chakra Petch, a bit smaller, a little more padding, the name in an action line coloured too): the speaker’s department colours the name and an edge, the line is Chakra Petch, and the picker above the stage keeps the other faces for comparison.',
            changed: [
                ['Chips', 'Black at 42 %, 10 px corner', '`--ui-hud-panel` with the panel corner; aged and whispered ones `--ui-hud-well`'],
                ['Padding', 'Chip 6 / 14 / 7 px', '3 / 9 / 4 px, about half of what ships. A first cut to 2.25 / 7.5 / 3 px (25 % under this card’s old 3 / 10 / 4 px) was too tight, so it is back near that. The compose chip: 3.75 / 9 / 4.5 px'],
                ['Colour code: who', 'A grey name', 'The speaker’s department colours the name and a 2 px edge under the chip (`--ui-dept-*`). A speaker with no job keeps the grey frame line. In an action line (“Maria Santos waves at you.”) the speaker’s name in the line takes the colour too'],
                ['Colour code: how', 'Italic and bold only', 'An icon and an outline say how: shout warn all round (bold, larger), whisper access blue, muffled faint, an action pink, radio info on the left, an announcement warn on top'],
                ['Name and line', 'Gurajada name, Liberation line', 'Disket name in the department’s colour; the line in Chakra Petch (the owner’s pick), 9 % under the size it first had'],
                ['Modes', 'Whisper and emote italic, shout bold and larger, aged smaller', 'The same hierarchy on tokens; shout gains a warn outline'],
                ['Radio, announce', 'Blue left edge; amber top edge', 'Info edge; warn top edge'],
                ['Compose', 'Chip with channel chrome', 'A near-black field with a 3 px edge'],
                ['Someone typing', 'Nothing shows until the line lands', 'Three dots in a small chip over the writer’s head (the typing states above)'],
            ],
            calls: [
                'Font: Chakra Petch, the owner’s pick (2026-12-04), is the default now. The picker keeps Kode Mono, Liberation Sans (the old face), Nunito, Atkinson Hyperlegible, Pixelify Sans, Spessman and SquareDeal, each scaled to the same x-height, for comparison; a pick is kept in this browser. The game uses Chakra Petch too; of the others only Liberation, Spessman and SquareDeal are in the project. The picker goes when you say so, and chat (the side column, the lobby) can follow the face.',
                'Who beats how: the edge and the name are the speaker’s department, and the mode lives in the icon and the outline, so a shout from an engineer is a warn outline with a yellow name. The other way round (mode on the edge, speaker nowhere) loses who is talking in a crowd.',
                'In the game the department is the job on the ID the speaker presents. A ghost or anyone without an ID keeps the grey edge.',
                'Not drawn here: the voice typing chip (hold V, in the game since 2026-12-10), which borrows this look.',
                'The padding went 3 / 10 / 4 → 2.25 / 7.5 / 3 (the 25 % cut) → 3 / 9 / 4 once the face was smaller and the owner asked for more. Next to the shipped chip (6 / 14 / 7 px) it is still about half.',
                'The action line’s name is coloured by the department in the line itself (in the game it is a label of its own).',
            ] },
        { id: 'comms-feed', group: 'Overlays', name: 'Comms feed (radio, announcements)', layer: 'Shell · Hud', status: 'ported', since: '2026-12-16',
            files: { uss: 'Comms/Feed/CommsFeed.uss', view: 'Systems/Comms/UI/CommsFeedView.cs' },
            summary: 'Radio cards middle left, the all-station banner at the top.',
            changed: [
                ['Radio card', 'Navy plate, channel-colour left edge', 'Near-black plate, the same channel colour on edge, header and glyph (from the channel asset)'],
                ['Radio sender', 'Surname in capitals, right of the channel', 'The full name under the channel, in a lighter tone of its colour (owner, 2026-12-16)'],
                ['Radio body', 'Liberation 26 px', 'Kode about 14.5 px, in a 300 px column (a size down again so the stack keeps off the equipment grid, owner 2026-12-16)'],
                ['Banner', 'Brown plate, amber top edge, Gurajada 36 px', 'A warm dark plate framed in `--ui-warn`, the title near-black on an amber band across the top between chevrons that chase in toward it, Kode 19 px stepping down to 17 and 15 px past 70 and 140 characters in a banner up to 1000 px wide, so a 256-character message stays about four lines, never wider than leaves room for the OOC column on either side, a solid amber megaphone badge on each side whose square glows paler and back (owner, 2026-12-16: “needs to stand out”, “flashing details”, “text can be smaller”, “not shake”)'],
                ['Banner sender', 'None', 'Signed with the sender’s name and job, the job in its department’s colour, from the ID they present; a station message is unsigned'],
            ],
            calls: ['Kode Mono is wider than the shipped faces, so radio text drops from 26 to about 14.5 px and the announcement from 36 to 19 (15 for the longest): check readability in game.', 'Channel colours stay the channel assets’ (data); only the announcement uses a state token.'] },
        { id: 'respawn', group: 'Overlays', name: 'Respawn prompt', layer: 'Shell · Hud', status: 'redrawn',
            files: { view: 'Systems/Entities/RespawnPrompt.cs (inline styles)' },
            summary: 'The ghost’s countdown and Respawn button.',
            changed: [
                ['Plate', 'Navy at 85 %, set inline', 'Near-black plate with the dark edge (C#: inline styles move to a stylesheet)'],
                ['Button', 'Default Unity button', 'The white plate; faded while counting down'],
            ] },
        { id: 'round-end', group: 'Overlays', name: 'Round-end summary and banner', layer: OVERLAY, status: 'redrawn', specimen: ['lobby'],
            files: { uss: 'RoundEnd/RoundEnd.uss', view: 'UI/Lobby/RoundEnd/RoundEndOverlay.cs, RoundSummaryView.cs' },
            summary: 'The in-round summary and its collapsed banner. The same view draws the lobby’s Last Round tab, so this settles the lobby tab’s open question: restyle both.',
            changed: [
                ['Panel', 'Solid #353538, dark header', 'The floating surface (opaque in game) with the dark edge'],
                ['Result', 'Team-coloured block, arcade and terminal fonts', 'A tint with the winner as a 3 px edge; Disket title in the winner’s colour (crew info, operatives danger)'],
                ['Facts, objectives, roster', 'Grey rows', 'Tinted rows; met and alive ok, failed and dead danger; operatives a danger edge; you outlined with a white chip'],
                ['Countdown, hold', 'Amber', '`--ui-warn`; progress info, warn when held'],
                ['Banner', 'Grey strip', 'Floating strip, the same result tint'],
            ],
            calls: ['Drawn like the lobby tab’s Last Round (same `RoundSummaryView`), so the arcade look goes from both.'] },
        { id: 'construction-label', group: 'Overlays', name: 'Construction placement label', layer: OVERLAY, status: 'redrawn',
            files: { view: 'Systems/Construction/ConstructionPlacementSubSystem.cs (inline styles)' },
            summary: 'The cost or refusal over the construction ghost: the only construction UI besides the radial and the ring.',
            changed: [['Label', '13 px light green or red, shadow, set in code', 'Kode in `--ui-ok` / `--ui-danger` with the shadow (C#: classes instead of inline colours)']] },

        // ── Modal ──
        { id: 'bug-report', group: 'Overlays', name: 'Bug report dialog and toast', layer: 'Shell · Modal', status: 'redrawn',
            files: { uxml: 'BugReport/BugReport.uxml', uss: 'BugReport/BugReport.uss', view: 'Systems/BugReports/BugReportView.cs' },
            summary: 'F8 or /bug. Captured from SS3D → UI → Preview Bug Report’s states.',
            changed: [
                ['Palette', 'A local warm palette (#353538, rust) and Gurajada', 'The shared tokens, Disket and Kode, as the other dialogs'],
                ['Scrim', '#161616 at 86 %', 'Black at 75 %'],
                ['Window and header', 'Grey window, black header band', 'Near-black plate with the dark edge; title over a rule'],
                ['Inputs', '#2a2a2e squares, rust focus', 'Near-black squares (still square: ui-shell Pitfalls), white focus line'],
                ['Toggles', 'Green checkbox', 'White box when checked'],
                ['Severity', 'Picked: blue, amber or red button', 'The same as plates with dark text'],
                ['Send / GitHub', 'Rust / blue', 'White plate / info outline'],
                ['Attachment, metadata, warning, toast', 'Grey boxes, amber strip', 'Tint and near-black boxes, warn soft strip, floating toast with an ok or danger dot'],
            ],
            calls: ['The scrim is a step lighter than shipped (black at 75 % for #161616 at 86 %), so the near-black window reads against it.'] },

        // ── Done before this tab ──
        // ── Designed, not in the game ──
        // `fresh`: no shipped screen to compare with; drawn from the design (gameplay/new.js). `needs` is what the game
        // lacks before the screen can be built.
        { id: 'paper', group: 'Handhelds', name: 'Paper window', layer: 'Shell · Modal', status: 'captured', fresh: true, notes: 'In the game since 2026-12-01 (PR #1571), styled in C#. Drawn here as it is; not redrawn yet.',
            files: { view: 'Systems/Paper/PaperEditorView.cs, PaperTextZone.cs, PaperUiStyle.cs (inline styles)' },
            summary: 'Read, write, draw on or stamp a page, and turn it over: the sheet on a dark panel, and a toolbar with the utensil’s ink, its tools and the page’s actions.',
            calls: [
                'Drawn from the code as the game has it (inline colours in `PaperEditorView`, Unity’s default font), so it can be compared with the rest before it is redrawn. It uses none of the `--ui-*` tokens: its own near-black panel, a green Done and a warn status line.',
                'The game paints the text box’s dashes (9 px on, 6 off); the bible uses a CSS dashed border.',
                'Redraw candidates: Kode labels for WRITING, TOOLS and PAGE, icons on the tools (pencil, brush, line, stamp), and Done in the machines’ blue.'] },
        { id: 'pda', group: 'Handhelds', name: 'PDA', layer: 'Shell · Overlay (proposed)', status: 'drawn', fresh: true, design: 'pda.md §2–§7',
            needs: 'The PDA itself (design deferred). The combined ID / PDA slot is in game.',
            summary: 'A held device with the ID in it: comms log, ID and access, crew manifest, messages, construction guide, and two tabs only antagonists see. A momentary chip when a message arrives.',
            calls: ['Tabs are icons only; the open tab’s name heads the screen.',
                'All tabs are drawn. `pda.md` calls ID summary, the objectives mirror and feed history a believable first pass: ship those three first?',
                'The admin help slot `pda.md` reserves isn’t drawn; admin help has [its own card](#gameplay/admin-help).'] },
        { id: 'fdu', group: 'Handhelds', name: 'Diagnostic (hacking) unit', layer: 'Shell · Overlay (proposed)', status: 'drawn', fresh: true, design: 'hacking-interface.md §2–§5',
            needs: 'The hacking interface (design deferred, no code).',
            summary: 'One device, seven panels, three firmware tiers (crew, engineer, hacker) on the design’s worked airlock. The network panel is a wiring trace on the floor grid.',
            calls: ['Crew see “nothing else” (§4), yet the rail keeps all seven names dimmed so the device keeps one shape. Hide them instead?',
                'Each tier colours the device: crew blue, engineer yellow, hacker red.',
                'The first pass the design calls believable is crew and engineer only, on the multitool.'] },
        { id: 'chem-dispenser', group: 'Medical and chemistry', name: 'Reagent dispensers', layer: MI_DOC, status: 'ported', fresh: true, design: 'chemistry.md §3, §10; liquid-transfer-foundation.plan.md PR3',
            needs: 'Ported in PR 3b (`ReagentDispenserInterface.uxml`); the recipes spot stays greyed until the chemistry slice.',
            summary: 'One panel for the chem and drinks dispensers: taps that pour the moment they are pressed, the amount from the vessel’s own list, and the vessel drawn as bands of what it holds, in mL, with its temperature.',
            calls: ['`chemistry.md` says the screen is rendered on the machine; `main-hud.md` §4 centres a machine screen and hides the HUD, as every shipped machine does. Drawn as the shipped device. The same holds for the grinder, pill press and fabricator.',
                'Taps are authored per dispenser: the chem one ships water and the three placeholder precursors, the drinks one water and space cola. The longer list state shows /tg/’s elements as an example of the grid filling out.',
                'No Empty or remove buttons: what is in the vessel leaves it by pouring, as everywhere else.'] },
        { id: 'grinder', group: 'Medical and chemistry', name: 'Reagent grinder', layer: MI_DOC, status: 'drawn', fresh: true, design: 'chemistry.md §10',
            needs: 'The grinder machine, and items worth grinding.',
            summary: 'One item in, its reagent out into a beaker.',
            calls: ['SS13 does this with a radial and no window; the design asks for a screen.'] },
        { id: 'pill-press', group: 'Medical and chemistry', name: 'Pill press', layer: MI_DOC, status: 'drawn', fresh: true, design: 'chemistry.md §9–§10',
            needs: 'The press and pill casings.',
            summary: 'A source beaker, a fill per pill, and the batch filling.',
            calls: ['The pill count is worked out from the volume and the fill; there is nothing more to enter.'] },
        { id: 'wire-panel', group: 'Power and wiring', name: 'Wire panel (hacking)', layer: MI_DOC, status: 'ported', since: '2026-12-04, PR #1600', fresh: true, design: 'owner sketch 2026-12-01, after /tg/ wires',
            needs: 'Nothing: hatches, wire sets and the cutter and multitool work are in the game, on airlocks and vending machines (`WirePanelInterface.uss`).',
            summary: 'The wires behind a machine’s hatch, on the airlock and a vending machine. It works: cutters snip a wire where you click and both halves pull back; drag a cut wire’s node onto its other node to mend it; a multitool pulses one. The lights on the right follow what the wires do.',
            calls: ['Mending is a drag between the wire’s own two nodes, with any tool or none. /tg/ mends with the cutters: should mending need them?',
                'A loose end dropped on another wire’s node springs back. Cross-wiring (red top to yellow bottom) isn’t a thing yet.',
                'The multitool pulse is /tg/’s, not in the sketch. Keep it? Without it, bolts that drop can’t be lifted from the panel.',
                'Colours and node positions are fixed per machine type for the round, as in /tg/; a high-security door could shuffle its own. The top and bottom rows are shuffled apart, so wires cross and you trace a colour to find its other end (the bible reshuffles on reload).',
                'Wire jobs follow /tg/: airlock 9 wires (one dud), vending 6 (one dud). Lamp names are plain words, not /tg/’s “the test light”.',
                'Touching a live (electrified) panel, or cutting a power or shock wire, zaps you unless you wear insulated gloves. The sparks fly either way.',
                'Who can name the wires, after /tg/: engineers (and borgs and drones) know airlock and APC wiring; atmos techs know air and fire alarms; anyone holding the station blueprints knows any machine whose wires aren’t shuffled. Nobody knows a vending machine’s by trade. Which SS3D jobs know what?'] },
        { id: 'fabricator', group: 'Supply', name: 'Fabricator', layer: MI_DOC, status: 'drawn', fresh: true, design: 'crafting.md §3–§4',
            needs: 'Fabricators, a material silo and research unlocks (design deferred, crafting purged).',
            summary: 'Designs with cost and time, materials, a running job, a stall that leaves the part in the tray.',
            calls: ['Categories, the silo and locked designs follow §3–§4. The design’s believable first pass is one lathe fed by hand with everything unlocked.'] },
        { id: 'cloning-pod', group: 'Medical and chemistry', name: 'Cloning pod', layer: MI_DOC, status: 'drawn', fresh: true, design: 'death-cloning-respawn.md §4–§5, §7',
            needs: 'DNA records and cloning (no effort yet). The clone prompt also needs ghost possession.',
            summary: 'Records, biomass and power checks, growth, a visible stall, and the reduced brain function a clone wakes with.',
            calls: ['DNA records are listed on the pod. §4 puts them on a genetics console or the crew records: does the pod show them, or a console of their own?'] },
        { id: 'defib', group: 'Medical and chemistry', name: 'Defibrillator readout', layer: 'World / on the unit (proposed)', status: 'drawn', fresh: true, design: 'death-cloning-respawn.md §3',
            needs: 'Only the readout: chest-zone defibrillation is in game.',
            summary: 'A small readout on the unit: charge, and why a shock did or didn’t work.',
            calls: ['A readout on the object, not a screen that hides the HUD: you are working on a patient.'] },
        { id: 'reactor', group: 'Power and wiring', name: 'Supermatter monitor', layer: MI_DOC, status: 'ported', since: '2026-12-12, feature/supermatter-plan', fresh: true, design: 'electricity.md §2, §8; supermatter-engine plan', pending: true,
            needs: 'The console prefab (`SupermatterMonitorSetup`, the plan’s prefab recipes). Controller, snapshot and the UITK panel are built on feature/supermatter-plan.',
            summary: 'A console anyone can read: integrity, internal energy, arc power, absorbed moles, temperature against its limit and the waste multiplier, each opening into the factors that move it; the absorbed gas with what each gas does. Replaces the reactor drawn here before decision 13.',
            calls: ['Read-only and open to anyone: the emitters, the loop and the freezer are worked by hand in the room, not from this screen.',
                'Rows open on a click and stay open independently; the drawing opens the one or two that matter in each state.'] },
        { id: 'helm', group: 'Control and shared parts', name: 'Shuttle helm', layer: MI_DOC, status: 'drawn', fresh: true, design: 'shuttles.md §3–§5, §8 (later pass)',
            needs: 'Shuttles; manual flight and the helm are later passes of the shuttle plan.',
            summary: 'A sensor display of real objects with velocity lines, autopilot or manual, a docking guide, and warnings.',
            calls: ['Thrust and heading are readouts: control is direct from the keys (§5), not clicked on screen.'] },
        { id: 'airlock', group: 'Control and shared parts', name: 'Airlock', layer: MI_DOC, status: 'drawn', fresh: true, design: 'id-access.md, ai-cyborgs.md §3; /tg/’s airlock control and airlock electronics',
            needs: 'Remote door control (bolts, electrify, emergency access, safety, speed as door settings) and who opens it: the AI and cyborgs, an admin, or a door remote. The door, its access check, its wires and its open/bolted map setting are in the game.',
            summary: 'A door’s own window: one tile per control, the power feeds from the APC beside them, and an Access tab for who may pass.',
            calls: [
                'Who gets it? /tg/ gives the control window to silicons only (crew use the wires). Drawn for the AI, admins and a later door remote; a crew member with the panel open and the right access would get only the Access tab.',
                'Electrify is a segmented choice (off, 30 s, always), as /tg/’s temporary and permanent shock. Safety off lets the door close on someone.',
                'Its wires stay on [the wire panel](#gameplay/wire-panel): a cut AI-link wire would grey this window out with “No connection”.'] },
        { id: 'ai-cameras', group: 'AI, admin, ghost', name: 'AI cameras and control', layer: 'Shell · Hud (proposed)', status: 'drawn', fresh: true, design: 'ai-cyborgs.md §3, §8',
            needs: 'The AI and cyborgs (no effort yet).',
            summary: 'One feed at a time from a list grouped by network, the area’s doors, lights and APC, cyborgs, and the laws.',
            calls: ['Drawn as one 1200 px console. §8’s permanent panels could instead float over a full-screen feed.'] },
        { id: 'ai-laws', group: 'AI, admin, ghost', name: 'AI law console', layer: MI_DOC, status: 'drawn', fresh: true, design: 'ai-cyborgs.md §4',
            needs: 'The AI, law modules and the upload console.',
            summary: 'The ordered laws, a physical module to insert, an audit log, revoke and wipe.',
            calls: ['Spoken law queries aren’t in the log: the design’s review note overrides §4. A switched-off logger leaves a visible gap.', 'The law texts are examples.'] },
        { id: 'notes', group: 'AI, admin, ghost', name: 'Antagonist briefing and notes', layer: 'Shell · Modal (proposed)', status: 'drawn', fresh: true, design: 'objectives.md §8',
            needs: 'Only the screens: operatives get their briefing as a feed message today, and the old objectives panel is hidden.',
            summary: 'The private spawn briefing, and the Notes list kept in the Escape menu.',
            calls: ['The review (Q29) puts Notes in the Escape menu before the PDA exists.'] },
        { id: 'admin-help', group: 'AI, admin, ghost', name: 'Admin help', layer: 'Shell · Modal (proposed)', status: 'drawn', fresh: true, design: 'admin-tools.md §3',
            needs: 'Tickets: claiming, kept threads, and a channel in the Chat tab. The first pass is in the game, in the side chat: players write to admins (AHELP), admins answer, and the answer is pinned and bwoinks.',
            summary: 'A player’s thread with the admins, and the admins’ queue with claiming.',
            calls: ['Drawn as its own panel. The design puts the channel in the Chat tab of the lobby and Escape menu, so the thread and compose box go there.'] },
        { id: 'admin-tools', group: 'AI, admin, ghost', name: 'Admin tools', layer: 'Shell · Modal (proposed)', status: 'drawn', fresh: true, design: 'admin-tools.md §4–§7, round-config.md §5',
            needs: 'The panel and moderation. Console commands and the lobby’s admin round settings are in game.',
            summary: 'Players with observe, intervene and moderate; round controls and history; presentation and roles; the action log.',
            calls: ['Out of fiction, as the lobby and map editor are.', 'Round settings already live in the lobby; only the map-fits-mode check and the history are added.'] },
        { id: 'ghost', group: 'AI, admin, ghost', name: 'Ghost screen', layer: 'Shell · Hud (proposed)', status: 'drawn', fresh: true, design: 'observer.md §3–§4 (partly later)',
            needs: 'The nearby-ghost count, the speed readout and follow-lock. Dead chat is in the game, in the side chat, and a ghost has the ability bar with its jump.',
            summary: 'Dead chat, a nearby-ghost count and the ability bar with the jump to a player; speed and follow show for a moment.',
            calls: ['`observer.md` §3 gives dead chat its own slim panel; `comms.md` §7 puts it in the out-of-character column. Drawn as the panel: which?',
                'The ability bar and its jump picker are the game’s (cards [ability bar](#gameplay/ability-bar) and [ghost jump](#gameplay/ghost-jump)), shown here so the whole ghost screen reads in one place.'] },
        { id: 'clone-prompt', group: 'AI, admin, ghost', name: 'Clone and possession prompt', layer: 'Shell · Hud (proposed)', status: 'drawn', fresh: true, design: 'death-cloning-respawn.md §5, observer.md §5 (later)',
            needs: 'Cloning and possession.',
            summary: 'The one question a ghost is asked: enter your clone, or possess a ghost-role body.',
            calls: ['It never moves the ghost’s camera; “Not now” closes it.'] },
        { id: 'ghost-jump', group: 'AI, admin, ghost', name: 'Ghost jump to a player', layer: 'Shell · Hud', status: 'ported', since: '2026-12-07, PR #1670', fresh: true, design: 'observer.md §3',
            needs: 'Nothing (`GhostJumpPickerView`, `AbilityBar.uss`). Its fade in is left for later.',
            summary: 'The ghost’s first ability: a list of players by group (Alive, Dead, Ghosts; Antagonists only while respawn is off), searched by name or job; a pick moves the ghost onto them.',
            calls: [
                'Non-modal, under the ability bar: the ghost keeps flying while it is open. It closes on a pick, on Escape or on the key again.',
                'Rows are the admin list’s: department edge, character name, job and the heart, skull or ghost glyph. Critical keeps the heart in warn. An observer has no character, so shows by account name, dimmer.',
                'With respawn on, an operative is listed like crew, with no tag: what is it called in that case? Drawn as its codename and “No job”.',
                'A momentary line answers the pick (“Jumped to X”, or “X is no longer there” when the body despawned since the list was sent). No camera lock afterwards: that is follow-lock, a later pass.',
            ] },
        { id: 'inspect', group: 'AI, admin, ghost', name: 'Admin inspector (Ctrl+Shift+click)', layer: 'Shell · Hud (proposed)', status: 'drawn', fresh: true, design: 'admin-tools.md §4–§5; the admin-inspector effort', pending: true,
            needs: 'The panel itself and the world pick. Its server side (sessions, edits, the log with undo) is written on its own branch, not merged yet (2026-12-11).',
            summary: 'Ctrl+Shift+click on any door, person, container or tile opens one panel beside the mouse: Overview has that kind of thing’s own controls, in the machines’ sections; All fields has every field of every component, edited by its type; Log has what admins did to it, with undo.',
            calls: [
                'Non-modal: the world keeps running and the camera keeps moving. One panel at a time; Ctrl+Shift+click on something else retargets it. It closes on × or Escape.',
                'It opens on the topmost thing under the mouse. The Here row in the header steps down to the rest (an item, the table it is on, the tile), so there is no picker first.',
                'Every change is a logged admin action (admin-tools.md §1). Gib, Explode and Delete ask twice; nothing else does.',
                'Links to other things (the APC a door draws from, a player’s account) open in the same panel, with a back arrow.',
                'Only Administrator and up: for anyone else the chord does nothing special, and the server refuses a forged request.',
            ] },
        { id: 'ooc-column', group: 'Inventory and HUD', name: 'Out-of-character column', layer: 'Shell · Hud', status: 'ported', since: '2026-12-02, PR #1585; the bigger version 2026-12-06, PR #1634', fresh: true, design: 'comms.md §7', pending: true,
            needs: 'The dock moved up in the game with the [vitals](#gameplay/vitals) (2026-12-14): `PlayerSettings.DefaultOocColumnTabPosition` is (1, 0.5), and a tab still saved at the old (1, 0.6) moves with it on load. Otherwise nothing: `OocColumn.uss` has the bigger version drawn here, with F5 and the chips on top. Left for later: its motion (the slide in, the pinned line’s ring) and the compose box’s tag icon.',
            summary: 'OOC, LOOC, dead chat, admin chat, admin help and server lines beside a tab the player can drag anywhere; hovering opens the history and the filters. An admin’s message to you is pinned, bwoinks and can be answered. F5 writes in OOC from anywhere (said once, in the open panel’s last line), and the text is about 40 % bigger.',
            changed: [
                ['Dock', 'The tab centred on the right edge at 60 % of the screen’s height', 'At half, 108 px higher, so the vitals fit under it (owner, 2026-12-14)'],
                ['Room', 'Up to the screen’s top edge, over anything there', 'Up to the alert chips in the top right, and to where the tab is drawn once it has moved off the vitals (720p), so neither the alerts nor the panel’s own top is covered or cut (owner, 2026-12-16)'],
                ['Words', '11 px', '15 px (name 10 → 13, channel tag 9 → 12): the lines were the smallest text on the HUD'],
                ['A line', '380 px wide at most, 5 / 8 px padding, a 2 px channel edge', '500 px, 7 / 11 px, a 3 px edge: a sentence takes one or two lines, not four'],
                ['Tab', '26 × 50 px, the “OOC” caption at 9 px', '40 × 56 px, a 17 px icon and “OOC”. No key cap (owner: keep the UI small, say F5 once)'],
                ['Open panel', 'Lines, then the filters', 'The filter chips on top, the lines under them, then a hint row: F5 write in OOC, Tab switch channel. The same order when the tab is dragged to the top of the screen'],
                ['Filter chips', '9 px', '12 px, 13 px icons'],
                ['Compose box', 'A 420 px box', '520 px, text 17 px, a hint row under it: Enter send, Tab channel, Esc cancel'],
                ['Hotkey', 'The “talk OOC” action exists and is unbound', 'F5 by default: it opens compose already on OOC, from anywhere in the round'],
            ],
            calls: [
                'Size: the words are 15 px, as the bubbles’ lines are, and the tag and name rise with them. A text-size setting (small, medium, large) for the column would be one more row in Display → Interface: wanted, or is the one bigger size enough?',
                'F5 is the original game’s OOC key (owner, 2026-12-04), so it is the default. LOOC and admin help have no key of their own: Tab cycles to them, and `/looc` / `/ahelp` still work. Rebindable like the other actions.','Channel colours are the lobby Chat tab’s (OOC white, LOOC info, admin warn), not this card’s first draft (OOC info, LOOC ok, admin danger), so a channel reads the same in both. Dead chat takes the ghost’s access blue; the lobby’s DEAD colour follows it in the port.',
                'Admin help (AHELP, PM) shares the admin colour; the pinned message is told apart by its frame and the ring as it lands, not by a red.',
                'A tab, not a bare column: it gives the hover something to find and the player something to drag. Open is shown by lines (the tab’s and the panel’s frame), not a fill.',
                'The compose box is drawn where the game opens it, over your character, not under the column.',
                'Dead chat lives in this column, so the ghost card’s own dead-chat panel goes when the two are approved.'] },
        { id: 'new-alerts', group: 'Inventory and HUD', name: 'Planned alerts', layer: HUD_DOC, status: 'drawn', fresh: true, design: 'armor.md §6, chemistry.md §11, virology.md §8, shuttles.md §8',
            needs: 'Each alert’s system: sealed gear, drug overdose, disease, shuttle flight, charges.',
            summary: 'The alerts later systems add to the shipped stack, in its two severities.',
            calls: ['The glyphs are from game-icons.net, as proposals for each alert’s sprite.'] },
        { id: 'surgery-chip', group: 'Inventory and HUD', name: 'Surgery step', layer: OVERLAY, status: 'drawn', fresh: true, design: 'surgery.md §8',
            needs: 'Surgery. The armed cursor and progress ring it reuses are in game.',
            summary: 'The armed cursor naming the pending step and tool, then the step’s timer on the patient.' },
        { id: 'ability-bar', group: 'Inventory and HUD', name: 'Ability bar', layer: 'Shell · Hud', status: 'ported', since: '2026-12-07, PR #1670; top-left with the EVA switches 2026-12-16', fresh: true, design: 'main-hud.md §8a, observer.md §3',
            needs: 'Nothing (`AbilityBarView`, `AbilityBar.uss`, `EvaGearAbilities`). Its abilities are the ghost’s jump and the living’s gear switches (internals, magboots, suit helmet).',
            summary: 'One reusable row of key-bound slots for every ability, in the top-left corner for the living and a ghost alike, where /tg/ keeps its action buttons. Hidden when empty.',
            calls: [
                'A slot is a 64 px well with no line (owner, 2026-12-16), the ability’s icon and its key in the corner. A switch (internals, magboots, a suit’s helmet) is green while on, a dim glyph while off and dimmed while the arms are out; a panel ability open is a light fill.',
                'Keys are per slot (the first is J, the rest the digits from 2; 1 and 3 snap the camera, so the third has none; all rebindable) and do nothing while typing or in the map editor. An ability with a key of its own prints that instead: internals N, magboots G.',
                'Slot order is fixed, by when the ability was granted; no dragging. What an ability opens sits under the bar.',
                'A slot’s name shows under it only while Shift (examine) is held, as the slots’ names do.',
                'The bar hides under a machine screen, the map editor and the Escape menu, as the rest of the HUD does.',
            ] },

        { id: 'mainmenu', group: 'Menus', name: 'Main menu', layer: 'Shell · Modal', status: 'ported', since: '2026-11-21', link: '#mainmenu',
            files: { uxml: 'MainMenu/MainMenu.uxml', uss: 'MainMenu/MainMenu.uss', view: 'UI/Shell/MainMenu/MainMenuView.cs' } },
        { id: 'settings', group: 'Menus', name: 'Settings panel (menu and lobby)', layer: 'Inside the menu and lobby', status: 'ported', since: '2026-11-21', link: '#mainmenu',
            files: { uss: 'SettingsPanel/Resources/PlayerSettingsPanel.uss', view: 'UI/SettingsPanel/PlayerSettingsPanel.cs' } },
        { id: 'lobby', group: 'Menus', name: 'Lobby', layer: 'Shell · Modal', status: 'ported', since: '2026-11-21', link: '#lobby',
            files: { uxml: 'Lobby/Lobby.uxml', uss: ['Lobby/Lobby.uss', 'Lobby/LobbyJoin.uss', 'Lobby/LobbyPlayers.uss', 'Lobby/CharacterSwitcher.uss'], view: 'UI/Lobby/LobbyView.cs' },
            notes: 'Its Last Round tab still draws with RoundEnd.uss, redrawn on the round-end card.' },
        { id: 'charwin', group: 'Menus', name: 'Character window', layer: 'Shell · Modal', status: 'ported', since: '2026-11-21', link: '#charwin',
            files: { uxml: 'Lobby/CharacterWindow.uxml', uss: 'Lobby/CharacterWindow.uss', view: 'UI/Lobby/CharacterWindowView.cs' } },
        { id: 'map-editor', group: 'Menus', name: 'Map editor', layer: 'Map editor document (own)', status: 'ported', since: '2026-11-20', link: '#editor',
            files: { uxml: 'MapEditor/MapEditor.uxml', uss: 'MapEditor/MapEditor.uss', view: 'Systems/Tile/MapEditor/UI/MapEditorView.cs' } },

        // ── Not porting ──
        { id: 'console', group: 'Not porting', name: 'In-game console', layer: 'uGUI (third-party plugin)', status: 'not-porting',
            files: { view: 'Systems/IngameConsoleSystem/ConsolePanelView.cs' },
            reason: 'Not porting: condemned uGUI (the console plugin). A UI Toolkit console, if wanted, is a replacement, not a restyle.' },
        { id: 'screen-effects-debug', group: 'Not porting', name: 'Screen effects debug menu', layer: 'uGUI', status: 'not-porting',
            files: { view: 'Systems/ScreenEffects/ScreenEffectsDebugMenuView.cs' }, reason: 'Not porting: a condemned uGUI debug menu.' },
        { id: 'objectives', group: 'Not porting', name: 'Gamemode objectives panel', layer: 'uGUI', status: 'not-porting',
            files: { view: 'Systems/Gamemodes/UI/GamemodeObjectivesView.cs' }, reason: 'Not porting: condemned uGUI, hidden until the PDA’s objectives tab replaces it.' },
        { id: 'debug-menu', group: 'Not porting', name: 'F1 debug menu and dev windows', layer: 'Own documents', status: 'not-porting',
            files: { view: 'UI/MainHud/Dev/DebugMenuView.cs, AlertStackDebugMenuView.cs' }, reason: 'Not porting: developer tools for the editor and development builds, not player UI.' },
        { id: 'fps', group: 'Not porting', name: 'FPS counter', layer: 'Own document (order 3000)', status: 'not-porting',
            files: { view: 'UI/MainHud/Components/CornerReadoutView.cs' }, reason: 'Not porting: a bare developer readout (Settings → Show FPS / Show ping).' },
        { id: 'intro-ugui', group: 'Not porting', name: 'Old intro and server connection screens', layer: 'uGUI', status: 'not-porting',
            files: { view: 'Networking/ServerConnectionView.cs, Networking/Debug/ApplicationModeView.cs' }, reason: 'Not porting: the old uGUI path the main menu replaced.' },
        { id: 'map-markers', group: 'Not porting', name: 'Map editor marker pins', layer: 'uGUI (world pins)', status: 'not-porting',
            files: { view: 'Systems/Tile/MapEditor/MapMarkerEditorView.cs' }, reason: 'Not porting: uGUI pins over spawn and gas markers, editor-only, part of the map editor’s own work.' },
        { id: 'dev-tools', group: 'Not porting', name: 'IMGUI readouts, animation viewer, component preview', layer: 'IMGUI / editor only', status: 'not-porting',
            files: { uxml: MI + 'Templates/DiegeticComponentsPreview.uxml', view: 'Systems/Atmospherics/AtmosDebugController.cs, Systems/Health/HealthDebugController.cs, …/Procedural/Viewer/ProceduralAnimationViewer.cs' },
            reason: 'Not porting: developer readouts and viewers. The component preview template serves only as the shell card’s parts sample.' },
    ];

    // Rules that cover every in-round screen: [title, text]. A screen's own notes are its `calls` in GAMEPLAY_SURFACES.
    const GP_RULES = [
        ['Colour', 'A white line marks what is active, the white plate what is picked or the main action. Colour says state, news, category or data. The old rust is gone.'],
        ['Surfaces', 'Machines and dialogs are nearly solid (`--ui-float`), containers over the world 93 % (`--ui-hud-panel`). The inventory is see-through: slots 50 %, panels 55 %. UI Toolkit blends dark fills lighter, so the port retunes these.'],
        ['Type', 'Disket Mono Bold for labels, never under 9 px, and Kode Mono for text. Both are wider than the old fonts, so boxes sized by their text change a little.'],
        ['Spacing', 'Padding is about half of the old one, and rows line up. Gear slots and switches keep their size.'],
        ['Wording', 'What an icon, title or header already says is cut. Every string is in `gameplay/dress.js`.'],
        ['Icons', 'Heroicons and game-icons.net. The second needs a credit (CC BY 3.0).'],
        ['Motion', 'Things arrive once; only what is working or wrong keeps moving. The game should offer a reduced-motion setting.'],
        ['Colours set in C#', 'Health, vials and stock text move into classes or read the tokens. Gas, department and body colours stay data.'],
        ['Old bugs', 'Drawn fixed: the machine scrollbar, and the vent and pump pipe node.'],
        ['New screens', 'Their layouts, names and numbers are proposals, not settled designs.'],
        ['SS13', 'Their code is AGPL and their art CC BY-SA, so their screens are built on your machine and never go in git.'],
    ];

    // What moved when the spacing was tightened (gameplay/layout.css): rows added to each card's table.
    const GP_SPACING = {
        'machine-shell': [['Padding', 'Chassis 16 px, bezel 8, screen 18; sections 14 inside and 14 apart; buttons 36–46 px tall', 'Chassis 8, bezel 4, screen 10/12; sections 8/10 inside and 8 apart; buttons 28 px'], ['Alignment', 'Device set below the middle; scrollbar under the view’s bottom-left (a shipped bug); button and pill labels at the top', 'Device centred; scrollbar on the right of what it scrolls; control labels centred'], ['Line boxes', 'Tall shipped boxes (the title’s is 63 px)', 'The new fonts’ own']],
        'apc': [['Spacing and alignment', '72 px breaker rows with On over the switch; hint flush with its box', 'Rows about 41 px with On beside the switch; identity and status chip centred on one line; hint in line with the rows']],
        'smes': [['Spacing and alignment', 'A tinted section inside the tinted access box', 'One tint; tighter nodes and rate rows']],
        'air-alarm': [['Spacing and alignment', '65 px preset buttons; Pwr under its switch in the device detail', 'About 33 px presets; the switch and its target on one line']],
        'scrubber': [['Spacing', 'Gas rows 32 px apart; 16 px between control blocks', 'Gas rows about 16 px apart; 8 px between blocks']],
        'vent': [['Controls', 'Pwr under the switch; the target’s name over its stepper', 'One line, as the filter and mixer: switch left, name and stepper right']],
        'pump': [['Controls', 'Pwr under the switch; the set point’s name over its stepper', 'One line, as the filter and mixer: switch left, name and stepper right']],
        'filter': [['Spacing', 'Port cards 10/12, filter rows 53 px', 'Port cards 5/8, filter rows about 34 px']],
        'mixer': [['Spacing', 'Port cards 10/12, 16 px above the ratio', 'Port cards 5/8, 8 px above the ratio']],
        'meter': [['Alignment', 'The composition column ends short; the pressure’s name sits below its value’s line', 'Both columns end level; name and value share a baseline']],
        'vending': [['Grid', 'Gutters only on the cards’ right, so the grid sits left', 'Three equal columns with even gutters']],
        'id-console': [['Rows', '40 px rows, pill labels at the top', 'About 29 px rows, labels centred, no rule under the last']],
        'uplink': [['Spacing and alignment', '49 px tabs, 59 px rows', 'About 24 px tabs and 46 px rows; the balance’s unit on the number’s baseline']],
        'cargo-console': [['Spacing and size', '860 px wide; tall tabs, cards and rows', '700 px; about half the padding; the tab’s own heading row dropped']],
        'hands-strip': [['Alignment', 'Gear slots end 4 px above the hands', 'Gear, hands and switches share a bottom edge; the hands stand 16 px taller']],
        'eva-switches': [['Alignment', 'Switches end 4 px above the hands', 'On the equipment toggle’s row, 2 px apart']],
        'equipment': [['Alignment', 'The toggle 8 px under the panel', 'The toggle under the left column at the slots’ own 2 px, on the HUD’s bottom line']],
        'intent': [['Size and alignment', 'Segments padded 12/28, widths following the words, 58 px tall', 'One 55 px square on the right edge, 20 px up (owner, 2026-12-15)']],
        'alerts': [['Padding', 'Name chip 4/10', '1/6']],
        'hud-notice': [['Padding', '8/16', '4/10, hugging the line']],
        'examine-hover': [['Padding', 'Cards 12 px, labels padded again inside', 'Cards 6/10, one padding']],
        'examine-window': [['Padding', '61 px header, 16 px around the grid', 'About 30 px header, 8 px around the grid; a slot’s name sits on its top edge']],
        'armed': [['Padding', 'Chip 8/12 with padded labels', '4/10']],
        'speech': [['Size', 'Chips as wide as C# set them, 6/14', 'Chips hug their text, 3/10']],
        'comms-feed': [['Alignment', 'Radio cards each their own width', 'One 300 px column; tighter padding']],
        'respawn': [['Padding', '8/14, a 12 px button padding', '4 px round the button, 12 before the text']],
        'round-end': [['Size', 'A 900 px panel with empty space below the roster; 52 px objectives, 30 px rows', 'The panel takes its content’s height; about 22 px objectives, 24 px rows']],
        'bug-report': [['Padding', 'Body 14, 16 between sections, 40 px buttons', 'Body 10, 8–10 between sections, 28 px buttons']],
    };

    // What the icons, colour, wording and motion round changed (gameplay/dress.js, widgets.js, motion.css).
    const GP_DRESS = {
        'machine-shell': [['Icons and colour', 'Text only', 'Section titles, buttons, readouts and logs carry icons; sections take their category’s colour'], ['Motion', 'A fade and scale on open', 'Sections rise in turn, levels fill from empty, flows run, fans turn, faults pulse'], ['Width', '664–1000 px by panel', '470–780 px']],
        'apc': [['Wording', 'A long shed hint and footer', '“Off sheds load · keep Lighting on”; Breakers'], ['Icons and colour', '–', 'Lighting, Equipment and Environment have icons in their own colours; the fan turns while powered']],
        'smes': [['Wording', 'Energy storage / Power flow captions, Station Grid, Maximum rate', 'Icons and Grid, Distro, Max'], ['Icons', '–', 'Grid, bank and distribution on the flow; input and output on the rates; chevrons run the way power moves']],
        'air-alarm': [['Wording', 'A line under each preset; vent and scrubber type words', 'Icons: a filter, a warning, a wind, a power mark; a fan or filter per device'], ['Colour', 'Gas bars grey', 'Each gas in its colour']],
        'scrubber': [['Colour and icons', 'Grey gas bars; Pwr caption', 'Gases in their colours; a power icon by the switch']],
        'vent': [['Icons and motion', 'An arrow; Pwr caption', 'Running chevrons; a power icon; the vent’s fan turns']],
        'pump': [['Wording and motion', '“Flowing — 12.4 L/s”', 'A flow icon and the rate; running chevrons']],
        'filter': [['Colour', 'Gas names in grey', 'Symbols and a left edge in each gas’s colour; full names dropped']],
        'mixer': [['Wording and motion', 'Inlet ratio, target pressure', 'Ratio, Target; running chevrons']],
        'meter': [['Icons and colour', 'Text captions; full gas names', 'Icons on pressure, temperature, moles and volume; gases in colour']],
        'vending': [['Goods', 'A “?” placeholder per product', 'An icon and colour per product; the tray and log have icons']],
        'id-console': [['Departments', 'Names alone', 'An icon in each department’s colour; On and Off with a tick or cross']],
        'health-scanner': [['Layout', 'Vial column, doll, gauge column', 'Blood, doll, then toxin and heart over the organ rings']],
        'uplink': [['Categories', 'Text tabs', 'An icon and colour per category; a crystal on prices and balance'], ['Wording', 'Two hint sentences, two footers, an explanation under Buy', '“Pick an item · one click buys”']],
        'hands-strip': [['Motion', '–', 'The active hand breathes; a pending slot blinks dashed']],
        'eva-switches': [['Motion', '–', 'A switched-on chip glows']],
        'equipment': [['Motion', 'Fade', 'The slots pop in one after another']],
        'intent': [['Icons only', '“Help”, “Harm” and “F toggle” in words', 'An open palm and a fist with no words (owner, 2026-11-30); no key hint (owner, 2026-12-12)']],
        'alerts': [['Motion', 'Critical border pulse', 'Chips pop in; a critical one pings and its glyph beats']],
        'hud-notice': [['Wording', '“You don’t have permission to open the map editor.”', 'A ban icon, “No map editor access”']],
        'storage': [['Icon and motion', 'The title alone', 'An icon for the kind of container; slots pop in, the drag ghost bobs']],
        'examine-hover': [['Icons', '–', 'A magnifier on the name']],
        'examine-window': [['Wording', '“Click a slot to take”', 'A hand icon, “Take”']],
        'armed': [['Wording and icons', '“Esc or right-click to cancel”', 'An Esc key, a mouse, “cancel”'], ['Motion', '–', 'The reticle turns; an invalid target shakes']],
        'progress-ring': [['Motion', 'Fills', 'The arc draws in; a cancel shakes']],
        'speech': [['Icons', 'Style by type only', 'A megaphone on shouts, a mute on whispers and muffled lines, a hand on actions; “+3” with a chat icon'], ['Motion', 'Fade', 'Chips pop in, a shout shakes, the draft has a caret']],
        'comms-feed': [['Motion', 'Fade', 'Cards slide in from the left; the announcement drops from the top, its frame and band flash three times as it lands, its chevrons chase toward the title and its megaphone squares glow']],
        'respawn': [['Icons and motion', 'Text and a button', 'A skull, a refresh on the button, a halo when it’s ready']],
        'construction-label': [['Wording', '“Wall · 2 / 10 Steel sheet”', 'A box icon, “Wall 2 / 10”']],
        'round-end': [['Wording', 'Round result, Objective, “1 of 2 alive”, “Returning to lobby in”', 'Icons and counts; objectives tick or cross; a heart or skull per person'], ['Icons and motion', '–', 'A big skull or trophy stamps in; rows rise in turn']],
        'bug-report': [['Wording', 'Long labels, a hint under each severity, the file name', 'Short labels, icons on headings and buttons, key caps for the shortcuts']],
        'cargo-console': [['Wording', '“Station budget”, “350 CR”, “Needs approval”, a heading under each tab', '“Budget”, coins and a number, “Approval”; icons on tabs, buttons and states'], ['Motion', '–', 'Cards and rows rise in turn; a banner shakes']],
    };

    const gp = { current: null, host: null, view: 'ui' };

    function gpStatusChip(status) {
        return h('span', 'gp-status gp-status--' + status, { text: GP_STATUS_LABEL[status] || status });
    }

    const gpHref = s => s.link || '#gameplay/' + s.id;

    function gpLink(href, text) {
        const a = h('a', '', { text });
        a.href = href;
        return a;
    }

    // The sidebar's colour code: [group, hue, { page or screen: icon }]. A machine's hue is its category's, as on its screen.
    // The order is the sidebar's and the tracker's.
    const LOOK = [
        ['Start', '#e6e5df', { overview: 'grid4', pending: 'eye', gameplay: 'checklist' }],
        ['Foundations', 'var(--ui-cat-sweet)', { colour: 'drop', type: 'pencil', icons: 'cube' }],
        ['Components', 'var(--ui-cat-scripts)', { inventory: 'backpack', radial: 'pie', menu: 'sliders', states: 'click', kit: 'gears' }],
        ['Menus', 'var(--ui-tool-select)', { mainmenu: 'list', lobby: 'users', charwin: 'user', editor: 'wrench', settings: 'sliders', 'map-editor': 'wrench' }],
        ['Power and wiring', 'var(--ui-cat-power)', { apc: 'bolt', smes: 'battery', reactor: 'reactor', 'wire-panel': 'cutters' }],
        ['Atmospherics', 'var(--ui-cat-atmos)', { 'air-alarm': 'wind', scrubber: 'filter', vent: 'fan', filter: 'molecule', mixer: 'pipe', pump: 'valve', meter: 'gauge', canister: 'gas' }],
        ['Supply', 'var(--ui-cat-trade)', { vending: 'cart', 'cargo-console': 'crate', uplink: 'skull', fabricator: 'gears' }],
        ['Medical and chemistry', 'var(--ui-cat-medical)', { 'health-scanner': 'heartOrgan', 'chem-dispenser': 'beaker', grinder: 'mortar', 'pill-press': 'pills', 'cloning-pod': 'dna', defib: 'zap' }],
        ['Control and shared parts', 'var(--ui-cat-access)', { 'machine-shell': 'chip', 'id-console': 'card', helm: 'wheel', airlock: 'door' }],
        ['Inventory and HUD', 'var(--ui-cat-items)', { 'main-hud': 'grid4', 'hands-strip': 'palm', 'eva-switches': 'mask', pinpointer: 'target', equipment: 'vest', intent: 'fist', alerts: 'warn',
            reticle: 'target', 'hud-notice': 'info', storage: 'backpack', 'examine-hover': 'eye', 'examine-window': 'search', 'held-menu': 'hand', vitals: 'heartOrgan', 'pile-picker': 'box', 'ooc-column': 'chat',
            'new-alerts': 'alert', 'surgery-chip': 'medkit', 'ability-bar': 'teleport', 'log-indicator': 'bug', 'quick-look': 'user', 'storage-move': 'swap' }],
        ['Overlays', 'var(--ui-dept-security)', { radial: 'pie', armed: 'hand','progress-ring': 'clock', speech: 'megaphone', 'comms-feed': 'antenna', respawn: 'refresh',
            'round-end': 'trophy', 'construction-label': 'wrench', 'bug-report': 'bug' }],
        ['Handhelds', 'var(--ui-dept-civilian)', { paper: 'pencil', pda: 'chip', fdu: 'multitool' }],
        ['AI, admin, ghost', 'var(--ui-gas-plasma)', { 'ai-cameras': 'cctv', 'ai-laws': 'robot', notes: 'crown', 'admin-help': 'megaphone', 'admin-tools': 'badge', ghost: 'ghost', 'clone-prompt': 'dna',
            'ghost-jump': 'teleport', inspect: 'search' }],
        ['Reference', '#b9b3a6', { questions: 'check', port: 'swap' }],
        ['Not porting', '#85847e', {}],
    ];
    const gpHue = group => (LOOK.find(l => l[0] === group) || [])[1] || '';
    const gpGroups = () => LOOK.map(l => l[0]).filter(g => GAMEPLAY_SURFACES.some(s => s.group === g));

    // An icon in the hue around it.
    function hueIcon(group, id) {
        const i = window.GpDress.icon((LOOK.find(l => l[0] === group) || [])[2]?.[id] || 'minus', 'hue-icon');
        i.setAttribute('aria-hidden', 'true');
        return i;
    }

    // Port status in the sidebar: the tracker's colour, and a shape that tells it from a group's hue (full in the game,
    // half drawn here, empty not drawn).
    const gpMark = status => ({ ported: 'full', verified: 'full', 'not-started': 'none', captured: 'none' })[status] || 'half';

    // The first sentence of a note; the whole of it is in the card's background.
    function firstSentence(text) {
        const parts = String(text || '').split(/(?<=[.!?])\s+(?=[A-Z`“[])/);
        let out = parts.shift() || '';
        while (parts.length && out.split('`').length % 2 === 0) out += ' ' + parts.shift();
        return out;
    }

    // One row per screen, grouped; the counts above filter it.
    function buildGameplayTracker() {
        const counts = $('#gp-counts');
        const table = $('#gp-tracker');
        const pick = id => {
            $$('button', counts).forEach(b => b.setAttribute('aria-pressed', b.dataset.status === id));
            $$('[data-status]', table).forEach(tr => { tr.hidden = id !== 'all' && tr.dataset.status !== id; });
            $$('tbody', table).forEach(body => { body.hidden = !$$('[data-status]', body).some(tr => !tr.hidden); });
        };
        [['all', 'all'], ...GP_STATUS].forEach(([id, label]) => {
            const n = id === 'all' ? GAMEPLAY_SURFACES.length : GAMEPLAY_SURFACES.filter(s => s.status === id).length;
            if (!n) return;
            const b = h('button', 'gp-count gp-status--' + id);
            b.type = 'button';
            b.dataset.status = id;
            b.append(h('b', '', { text: String(n) }), h('span', '', { text: label }));
            b.addEventListener('click', () => pick(id));
            counts.append(b);
        });
        gpGroups().forEach(group => {
            const body = h('tbody');
            body.style.setProperty('--hue', gpHue(group));
            const title = h('tr', 'gp-table__group');
            const th = h('th', '', { text: group });
            th.colSpan = 3;
            title.append(th);
            body.append(title);
            GAMEPLAY_SURFACES.filter(s => s.group === group).forEach(s => {
                const tr = h('tr');
                tr.dataset.status = s.status;
                const name = h('td', 'gp-cell-name');
                name.append(hueIcon(group, s.id), gpLink(gpHref(s), s.name));
                const st = h('td', 'gp-cell-status');
                st.append(gpStatusChip(s.status));
                tr.append(name, st, gpRich(h('td', 'gp-cell-notes'), gpInGame(s) ? 'Since ' + s.since : firstSentence(s.reason || s.notes || s.needs)));
                body.append(tr);
            });
            table.append(body);
        });
        pick('all');
    }

    // The in-round screens in the sidebar: one folding group each, a mark per screen for its port status. The menus have
    // their own links, and what won't be ported is only in the tracker. Then every group takes its hue and icons.
    function buildGameplayNav() {
        gpGroups().filter(g => g !== 'Menus' && g !== 'Not porting').forEach(group => {
            const box = h('details', 'nav__group');
            box.append(h('summary', '', { text: group }));
            GAMEPLAY_SURFACES.filter(s => s.group === group && s.status !== 'not-porting').forEach(s => {
                const a = gpLink('#gameplay/' + s.id);
                a.dataset.find = s.id + ' ' + group + ' ' + (s.summary || '');
                const dot = h('i', `nav__dot nav__dot--${gpMark(s.status)} gp-status--${s.status}`);
                dot.title = GP_STATUS_LABEL[s.status];
                a.append(h('span', '', { text: s.name }), dot);
                box.append(a);
            });
            $('#nav-screens').append(box);
        });
        $$('.nav__group').forEach(box => {
            const group = ($('summary', box) || { textContent: 'Start' }).textContent;
            box.dataset.group = group;
            box.style.setProperty('--hue', gpHue(group));
            $$('a', box).forEach(a => {
                if (!$('span', a)) a.replaceChildren(h('span', '', { text: a.textContent }));
                a.prepend(hueIcon(group, a.getAttribute('href').split('/').pop().replace('#', '')));
            });
        });
        const key = h('p', 'nav__key');
        GP_STATUS.filter(([id]) => GAMEPLAY_SURFACES.some(s => s.status === id) && id !== 'not-porting').reverse().forEach(([id, label]) => {
            const k = h('span');
            k.append(h('i', `nav__dot nav__dot--${gpMark(id)} gp-status--${id}`), label);
            key.append(k);
        });
        $('#nav-foot').prepend(key);
    }

    // A <code> span for every `backticked` part of a note, and a link for every [text](#hash).
    function gpRich(el, text) {
        String(text).split('`').forEach((part, i) => {
            if (!part) return;
            if (i % 2) { el.append(h('code', '', { text: part })); return; }
            part.split(/\[([^\]]+)\]\((#[^)]+)\)/).forEach((bit, j, bits) => {
                if (j % 3 === 0) el.append(document.createTextNode(bit));
                else if (j % 3 === 1) el.append(gpLink(bits[j + 1], bit));
            });
        });
        return el;
    }

    // How /tg/station does the same job (gameplay/ss13.js).
    const SS13_KIND = { window: 'SS13: window', sprites: 'SS13: sprites', chat: 'SS13: chat', none: 'SS13: nothing like it' };
    const ss13Chip = kind => h('span', 'gp-kind gp-kind--' + kind, { text: SS13_KIND[kind] || kind });

    // Folded, for a card with no drawing to put it beside.
    function gpSS13(s) {
        const c = (window.GP_SS13 || {})[s.id];
        if (!c) return null;
        const block = fold('Next to SS13', 0, ...gpSS13Parts(s, c, 'gp-ss13__live'));
        // Their screen at its own size, smaller only where the card is narrower.
        const live = $('.gp-ss13__live', block);
        if (live) new ResizeObserver(() => block.clientWidth && sizeLive(live, Math.min(1, roomFor(live) / live.dataset.w))).observe(block);
        return block;
    }

    // Their screens as built from their own source by D:\Projects\ss13-render (ss13-live/, not in git: see the README).
    // The width their screen can take in its column, less its border.
    function roomFor(frame) {
        const box = getComputedStyle(frame.parentElement);
        return frame.parentElement.clientWidth - parseFloat(box.paddingLeft) - parseFloat(box.paddingRight) - 2;
    }

    function sizeLive(frame, scale) {
        Object.assign(frame.style, { width: frame.dataset.w * scale + 'px', height: frame.dataset.h * scale + 'px' });
        frame.firstChild.style.transform = `scale(${scale})`;
    }

    function gpLive(s, live, cls, kind) {
        const frame = h('div', 'gp-live ' + cls);
        Object.assign(frame.dataset, { w: live.w, h: live.h, match: live.faithful && kind === 'window' ? '1' : '' });
        const page = document.createElement('iframe');
        page.title = s.name + ' in SS13';
        page.loading = 'lazy';
        page.width = live.w;
        page.height = live.h;
        page.src = 'ss13-live/' + s.id + '.html';
        frame.append(page);
        sizeLive(frame, 1);
        return frame;
    }

    // The column beside the drawing (the compare bar's "vs SS13").
    function gpBeside(s) {
        const c = (window.GP_SS13 || {})[s.id];
        if (!c) return null;
        const pane = h('aside', 'gp-beside');
        pane.setAttribute('aria-label', s.name + ' in SS13');
        const scroll = h('div', 'gp-beside__scroll');
        scroll.append(...gpSS13Parts(s, c, 'gp-beside__live'));
        pane.append(scroll);
        return pane;
    }

    // The "Download required SS13 assets" panel, shown wherever a screen of theirs would be while none are built. Their
    // screens come from /tg/station's source (AGPL code, CC BY-SA art), so they stay out of git: serve.py reports what
    // the ignored ss13-source/ and ss13-live/ folders beside this page hold, and the button has it download and build
    // what is missing (ss13_fetch.py).
    const ss13Get = (() => {
        const panels = new Set();
        let info = null; // the last answer from serve.py, or { offline: true } when no such server answered
        let asking = false;
        let timer = 0;

        async function ask(download) {
            asking = true;
            try {
                const res = await fetch('/__ss13/' + (download ? 'download' : 'status'),
                    download ? { method: 'POST', headers: { 'X-Bible': '1' } } : undefined);
                // A server that answers without these endpoints is one started before the button existed.
                info = res.ok ? await res.json() : { offline: 'old' };
            } catch {
                info = { offline: location.protocol === 'file:' ? 'file' : 'down' };
            }
            asking = false;
            panels.forEach(draw);
            clearTimeout(timer);
            if (info.job && info.job.state === 'running') timer = setTimeout(() => ask(false), 1000);
        }

        function draw(panel) {
            // A card's panel goes when the card is rebuilt.
            if (panel.isConnected) panel.dataset.live = '1';
            else if (panel.dataset.live) return void panels.delete(panel);

            const job = (info && info.job) || { state: 'idle', lines: [] };
            const kids = [];
            const say = (text, cls) => kids.push(h('p', cls || '', { text }));
            const button = (label, onClick) => {
                const b = h('button', 'chip-btn', { text: label });
                b.type = 'button';
                if (onClick) b.addEventListener('click', onClick); else b.disabled = true;
                kids.push(b);
            };
            let title;
            if (!info) {
                title = 'Looking for the SS13 screens…';
            } else if (info.offline) {
                const start = 'Double-click serve.cmd in this folder (it opens the right page), or run python Documents/plans/assets/ui-bible/serve.py --open.';
                if (info.offline === 'file') {
                    title = 'SS13 screens: open this page through its server';
                    say(`A page opened from disk can’t download anything: the button needs the bible’s small local server. ${start}`);
                    const link = h('a', '', { text: 'Server already running? Open the served page.' });
                    link.href = 'http://localhost:8642/Documents/plans/assets/ui-bible/' + location.hash;
                    const line = h('p');
                    line.append(link);
                    kids.push(line);
                } else if (info.offline === 'old') {
                    title = 'SS13 screens: this server can’t download';
                    say(`It was started before the download button existed. Close it, then start it again. ${start}`);
                } else {
                    title = 'SS13 screens: the server stopped';
                    say(`Start it again, then reload this page. ${start}`);
                }
            } else if (job.state === 'running') {
                title = 'SS13 screens: working…';
                button('Working…');
            } else if (job.state === 'failed') {
                title = 'SS13 screens: it didn’t finish';
                say(job.message, 'gp-ss13-get__error');
                button('Try again', () => ask(true));
            } else if (info.built) {
                title = 'SS13 screens: built';
                say('They were built after this page loaded.');
                button('Reload to show them', () => location.reload());
            } else if (!info.downloaded) {
                title = 'SS13 screens: not downloaded';
                say(`/tg/station’s own screens, live with made-up data. It takes about 55 MB, kept out of git.${info.tool ? '' : ' Building them needs the ss13-render tool: put a copy at ss13-source/ss13-render.'}`);
                button('Download required SS13 assets', () => ask(true));
            } else if (!info.tool) {
                title = 'SS13 screens: downloaded, not built';
                say('Building them needs the ss13-render tool: put a copy at ss13-source/ss13-render, then check again.');
                button('Check again', () => ask(false));
            } else {
                title = 'SS13 screens: downloaded, not built';
                say('Everything needed is here.');
                button('Build the SS13 screens', () => ask(true));
            }
            if (info && (job.state === 'running' || job.state === 'failed') && job.lines.length) {
                kids.push(h('pre', 'gp-ss13-get__log', { text: job.lines.slice(-8).join('\n') }));
            }
            panel.replaceChildren(h('b', '', { text: title }), ...kids);
        }

        return {
            panel(card) {
                const panel = h('div', 'gp-ss13-get' + (card ? ' gp-ss13-get--card' : ''));
                panel.setAttribute('aria-live', 'polite');
                panels.add(panel);
                draw(panel);
                if (!asking) ask(false);
                return panel;
            },
        };
    })();

    function gpSS13Parts(s, c, liveClass) {
        const out = [];
        const lede = h('div', 'gp-ss13__lede');
        lede.append(ss13Chip(c.kind), h('p', '', { text: c.summary || '' }));
        out.push(lede);
        const live = (window.GP_SS13_LIVE || {})[s.id];
        if (live) {
            const how = live.faithful ? 'Their own screen, built from their source with made-up data.'
                : 'Put together by hand from their sprites and styles with made-up data: approximate.';
            out.push(gpLive(s, live, liveClass, c.kind), h('p', 'gp-ss13__caption', { text: `${live.caption} ${how}` }));
        } else if (c.kind !== 'none') {
            out.push(window.GP_SS13_LIVE
                ? h('div', 'gp-ss13__empty', { text: 'Not built: ss13-render has no picture of this one' })
                : ss13Get.panel(true));
        }
        if (c.rows && c.rows.length) {
            const table = h('table', 'port gp-changed');
            const head = h('tr');
            ['Part', s.fresh ? 'Our design' : 'Ours', 'SS13'].forEach(t => head.append(h('th', '', { text: t })));
            table.append(head);
            c.rows.forEach(cols => {
                const tr = h('tr');
                cols.forEach(col => tr.append(h('td', '', { text: col })));
                table.append(tr);
            });
            out.push(table);
        }
        if (c.ideas && c.ideas.length) {
            out.push(h('p', 'gp-ss13__ideas-title', { text: s.fresh ? 'Theirs also does, and our design doesn’t say:' : 'Theirs also does:' }));
            const list = h('ul', 'gp-ss13__ideas');
            c.ideas.forEach(idea => list.append(h('li', '', { text: idea })));
            out.push(list);
        }
        if (c.files && c.files.length) out.push(h('p', 'gp-ss13__files', { text: 'Their source: ' + c.files.join(', ') }));
        return out;
    }

    // A folded block: its title, how many things are in it, and the content.
    function fold(title, count, ...content) {
        const box = h('details', 'fold');
        const head = h('summary', '', { text: title });
        if (count) head.append(h('span', '', { text: String(count) }));
        box.append(head, ...content);
        return box;
    }

    const rowsTable = (heads, rows) => {
        const table = h('table', 'port gp-changed');
        const th = h('tr');
        heads.forEach(t => th.append(h('th', '', { text: t })));
        table.append(th);
        rows.forEach(cols => {
            const tr = h('tr');
            cols.forEach(c => tr.append(gpRich(h('td'), c)));
            table.append(tr);
        });
        return table;
    };

    // A screen: its name and status, one line, the live drawing, then the rest folded.
    function gpCard(s) {
        const card = h('div', 'gp-card');
        card.dataset.gpSurface = s.id;
        const head = h('div', 'page-head');
        head.append(h('h2', '', { text: s.name }), gpStatusChip(s.status));
        const pending = PENDING.find(p => [].concat(p.surface).includes(s.id));
        if (pending) {
            const a = gpLink('#pending/' + pending.id, 'to review');
            a.className = 'pend__link';
            head.append(a);
        }
        card.append(head);
        const about = s.reason || s.summary;
        const lede = firstSentence(about);
        if (lede) card.append(gpRich(h('p', 'sec-lede'), lede));

        const states = GP_TREES[s.id];
        const drawn = !s.link && states && states.length;
        if (s.link) {
            const note = h('p', 'sec-lede', { text: 'It has its own page: ' });
            note.append(gpLink(s.link, s.name.toLowerCase()));
            card.append(note);
        } else if (drawn) card.append(gpStage(s, states));
        else if (s.status !== 'not-porting') card.append(h('p', 'gp-empty', { text: 'Not drawn yet.' }));

        if (s.ingame) {
            const img = document.createElement('img');
            img.className = 'gp-ingame';
            img.alt = s.name + ' in the game';
            img.src = 'references/in-game/gameplay/' + s.ingame + '.jpg';
            card.append(fold('In the game', 0, img));
        }
        if (s.calls && s.calls.length) {
            const list = h('ul', 'gp-calls');
            s.calls.forEach(c => list.append(gpRich(h('li'), c)));
            card.append(fold('Notes', s.calls.length, list));
        }
        // Rows that only point at the shared parts say nothing about this screen.
        const changed = (s.changed || []).concat(GP_SPACING[s.id] || [], GP_DRESS[s.id] || []).filter(c => !/^see /.test(c[1]));
        if (changed.length) card.append(fold('What changed', changed.length, rowsTable(['Part', 'Before', 'Now'], changed)));
        const ss13 = drawn ? null : gpSS13(s);
        if (ss13) card.append(ss13);

        const meta = h('dl', 'gp-meta');
        const row = (label, content) => {
            if (!content || (Array.isArray(content) && !content.length)) return;
            const value = h('dd');
            [].concat(content).forEach((c, i) => {
                if (i) value.append(document.createTextNode(', '));
                value.append(typeof c === 'string' ? h('code', '', { text: c }) : c);
            });
            meta.append(h('dt', '', { text: label }), value);
        };
        const text = t => (t ? gpRich(h('span'), t) : null);
        row('about', about && about !== lede ? text(about) : null);
        row('in the game', text(s.since && 'since ' + s.since));
        row('still needs', text(s.needs));
        row('layer', text(s.layer));
        row('design', s.design);
        row('uxml', s.files && s.files.uxml);
        row('uss', s.files && s.files.uss);
        row('view', s.files && s.files.view);
        row('component', (s.specimen || []).map(sp => gpLink('#' + sp, sp)));
        if (meta.children.length) card.append(fold('Files and background', 0, meta));
        return card;
    }

    // The redraw's motion (gameplay/motion.css): one switch for every gameplay card and the kit, and a replay.
    function setMotion(on) {
        document.documentElement.dataset.motion = on ? 'on' : 'off';
        store.set('motion', on ? 'on' : 'off');
        $$('[data-motion-chip]').forEach(b => {
            b.textContent = on ? 'Animations: on' : 'Animations: off';
            b.setAttribute('aria-pressed', on);
        });
    }

    function motionChip() {
        const off = store.get('motion') === 'off';
        const b = h('button', 'chip-btn', { text: off ? 'Animations: off' : 'Animations: on' });
        b.setAttribute('aria-pressed', !off);
        b.type = 'button';
        b.dataset.motionChip = '';
        b.addEventListener('click', () => setMotion(document.documentElement.dataset.motion === 'off'));
        return b;
    }

    // Taking an element out and putting it back starts its animations again.
    function replayChip(canvases) {
        const b = h('button', 'chip-btn', { text: 'replay' });
        b.type = 'button';
        b.addEventListener('click', () => [].concat(canvases()).forEach(canvas => {
            const kids = [...canvas.childNodes];
            canvas.replaceChildren();
            void canvas.offsetWidth;
            canvas.append(...kids);
        }));
        return b;
    }

    // ── The speech bubbles' font picker (2026-12-04, owner: "you can add a font selector with a few options") ──
    // One face for a bubble's line and the compose chip's text, on trial. It sets --ui-font-bubble and --ui-bubble-fk on
    // the page (tokens.css), so every bubble drawn anywhere, the review page's too, follows; the pick is remembered per
    // browser. `fk` scales the dump's 21 px line so each face sits at about the same x-height as Kode Mono at 0.84: faces
    // differ, and equal font-size would favour the tall ones. All but the project's own come from Google Fonts (OFL).
    const BUBBLE_FONTS = [
        { id: 'chakra', name: 'Chakra Petch', stack: '"Chakra Petch", sans-serif', fk: 0.85, note: 'Chosen (owner, 2026-12-04). Squared corners and a sci-fi cut, closest to the UI’s labels.' },
        { id: 'kode', name: 'Kode Mono', stack: '"Kode Mono"', fk: 0.84, note: 'Was the default. Monospaced, so the widest: every letter takes the same room.' },
        { id: 'liberation', name: 'Liberation Sans', stack: '"LiberationSans", sans-serif', fk: 0.92, note: 'The shipped bubble face (project font). Plain, narrow, easy.' },
        { id: 'nunito', name: 'Nunito', stack: '"Nunito", sans-serif', fk: 0.94, note: 'Rounded and friendly; reads as the cartoony side of the game.' },
        { id: 'atkinson', name: 'Atkinson Hyperlegible', stack: '"Atkinson Hyperlegible", sans-serif', fk: 0.92, note: 'Made so similar letters (I l 1, O 0) stay apart. The safest read.' },
        { id: 'pixelify', name: 'Pixelify Sans', stack: '"Pixelify Sans", sans-serif', fk: 0.94, note: 'A pixel face; fits the squared look, costs some legibility at small sizes.' },
        { id: 'spessman', name: 'Spessman', stack: '"SpessmanFont"', fk: 0.84, note: 'The game’s terminal face (project font, used by radio lines today).' },
        { id: 'square', name: 'SquareDeal', stack: '"SquareDeal"', fk: 1, note: 'The references’ squared face (project font): lowercase only.' },
    ];

    function applyBubbleFont(id, save) {
        const f = BUBBLE_FONTS.find(x => x.id === id) || BUBBLE_FONTS[0];
        const root = document.documentElement;
        root.style.setProperty('--ui-font-bubble', f.stack);
        root.style.setProperty('--ui-bubble-fk', String(f.fk));
        if (save) store.set('bubble-font', f.id);
        $$('[data-bubble-font]').forEach(b => b.classList.toggle('is-on', b.dataset.bubbleFont === f.id));
        $$('[data-bubble-font-note]').forEach(n => { n.textContent = f.name + ': ' + f.note; });
        // Faces differ in width, so a stage's fit and a reference's placement are measured again.
        $$('.gp-stage').forEach(st => { if (st.dataset.w) { fitStage(st); placeRef(st); } });
    }

    // A row of one chip per face and the chosen face's note. `bar` makes it a compare-bar row on a card's stage.
    function bubbleFontPicker(bar) {
        const row = h('div', bar ? 'cmp-bar' : 'pend-fonts');
        row.append(h('span', 'cmp-bar__label', { text: 'font' }));
        const group = h('div', 'cmp-bar__group');
        BUBBLE_FONTS.forEach(f => {
            const b = h('button', 'chip-btn', { text: f.name });
            b.type = 'button';
            b.dataset.bubbleFont = f.id;
            b.style.fontFamily = f.stack;
            b.addEventListener('click', () => applyBubbleFont(f.id, true));
            group.append(b);
        });
        row.append(group, h('span', 'cmp-bar__note')); // not cmp-bar__hint: that one shows only beside a reference
        row.lastChild.dataset.bubbleFontNote = '';
        // Built after boot (a card is made when its tab opens), so it starts on the remembered face.
        const now = BUBBLE_FONTS.find(f => f.id === store.get('bubble-font')) || BUBBLE_FONTS[0];
        $$('[data-bubble-font]', row).forEach(b => b.classList.toggle('is-on', b.dataset.bubbleFont === now.id));
        row.lastChild.textContent = now.name + ': ' + now.note;
        return row;
    }

    function gpStage(s, states) {
        const stage = h('div', 'stage gp-stage');
        stage.dataset.cmp = 'gp-' + s.id;
        const bar = h('div', 'spec__bar');
        const tools = h('div', 'spec__tools');
        const zooms = h('div', 'seg gp-zoom');
        zooms.setAttribute('role', 'group');
        zooms.setAttribute('aria-label', 'Size');
        [['fit', ''], ['1:1', '1']].forEach(([label, zoom]) => {
            const b = h('button', 'seg__btn', { text: label });
            b.type = 'button';
            b.title = zoom ? 'One screen pixel per UI pixel, as in the game' : 'The whole drawing in the window';
            b.dataset.gpZoom = zoom;
            b.addEventListener('click', () => {
                stage.dataset.zoom = zoom;
                gpZoom(stage);
                fitStage(stage);
                placeRef(stage);
            });
            zooms.append(b);
        });
        const fsBtn = h('button', 'chip-btn', { text: 'full screen' });
        fsBtn.type = 'button';
        fsBtn.dataset.fullscreen = '';
        tools.append(h('span', 'spec__src stage__scale'), zooms, replayChip(() => $('.stage__canvas', stage)), fsBtn);
        bar.append(tools);
        const vp = h('div', 'stage__viewport');
        vp.append(h('div', 'stage__canvas ui gp'));
        const panes = h('div', 'stage__panes');
        panes.append(vp);
        const note = h('div', 'spec__notes gp-state-note');
        const beside = gpBeside(s);
        if (beside) panes.append(beside);
        stage.append(bar, panes, ...(s.picker === 'bubble-font' ? [bubbleFontPicker(true)] : []), note);
        stage.onRef = i => gpShowState(stage, s, states[i]);
        return stage;
    }

    // Fit shows the whole drawing (a small one up to 2×); 1:1 is a screen pixel per UI px, as in game.
    function gpZoom(stage) {
        stage.dataset.maxScale = stage.dataset.fitMax;
        $$('[data-gp-zoom]', stage).forEach(b => b.classList.toggle('is-on', b.dataset.gpZoom === (stage.dataset.zoom || '')));
    }

    function gpShowState(stage, s, state) {
        const [, , w, hh] = state.crop;
        stage.dataset.w = w;
        stage.dataset.h = hh;
        stage.dataset.fitMax = w < 460 && hh < 340 ? '2' : '1';
        gpZoom(stage);
        $('.stage__scale', stage).title = `${w} × ${hh} px in the game`;
        const cv = $('.stage__canvas', stage);
        cv.replaceChildren();
        window.GpRender.render(cv, state, s);
        const note = $('.gp-state-note', stage);
        note.replaceChildren();
        if (state.note) gpRich(note, state.note);
        note.classList.toggle('is-hidden', !state.note);
        fitStage(stage);
    }

    // One screen, or the tracker (any other id).
    function gpShow(id) {
        const s = GAMEPLAY_SURFACES.find(x => x.id === id);
        const key = s ? s.id : 'overview';
        if (gp.current === key) return;
        gp.current = key;
        $('#gp-overview').hidden = !!s;
        const host = $('#gp-card');
        host.replaceChildren();
        if (!s) return;
        const card = gpCard(s);
        host.append(card);
        const stage = $('.gp-stage', card);
        if (stage) {
            wireCompareHost(stage);
            wireStage(stage);
        }
    }

    // The decisions page: the rules every in-round screen follows, and links to the screens that have notes.
    function buildGameplayRules() {
        GP_RULES.forEach(([title, text]) => $('#gp-rules').append(h('dt', '', { text: title }), gpRich(h('dd'), text)));
        GAMEPLAY_SURFACES.filter(s => (s.calls || []).length).forEach(s => {
            const li = h('li');
            li.append(gpLink('#gameplay/' + s.id, s.name), ` ${s.calls.length}`);
            $('#gp-questions').append(li);
        });
    }

    // The overview's two cards: what waits for a look, and how far the port is.
    function buildHome() {
        const review = gpLink('#pending');
        review.className = 'home__card';
        const left = h('span');
        left.dataset.pendLeft = '';
        review.append(h('b', '', { text: 'To review' }), left);
        const port = gpLink('#gameplay');
        port.className = 'home__card';
        const bar = h('div', 'home__bar');
        const rest = GAMEPLAY_SURFACES.filter(s => s.status !== 'not-porting');
        const key = h('div', 'home__key');
        GP_STATUS.map(([id]) => id).reverse().forEach(id => {
            const n = rest.filter(s => s.status === id).length;
            if (!n) return;
            bar.append(h('i', 'gp-status--' + id, { style: { flexGrow: n } }));
            const k = h('span', 'gp-status--' + id);
            k.append(h('b', '', { text: String(n) }), ' ' + GP_STATUS_LABEL[id]);
            key.append(k);
        });
        port.append(h('b', '', { text: `Port status: ${rest.filter(gpInGame).length} of ${rest.length} screens in the game` }), bar, key);
        $('#home').append(review, port);
    }

    function buildGameplay() {
        buildGameplayTracker();
        buildGameplayNav();
        buildGameplayRules();
        buildHome();
    }

    // ══════════════════════════════════════════════════════════════════════
    // Pending changes: what is drawn here and not in the game, or in the game and not looked at yet (#pending)
    // ══════════════════════════════════════════════════════════════════════
    // One entry per change the owner asked for and has not approved and ported yet. An entry says what was asked (their
    // words), what changed (before and now), where to look (live previews of the gameplay surfaces, links into the lobby),
    // what is still open, and what the code does once approved. `rev` is the date of the entry's last change: the
    // "reviewed" tick is remembered per browser against it, so an entry that changes again goes back to unreviewed.
    // `reviewed: '<rev>'` marks an entry the owner has looked at, for every browser (2026-12-13: all six then).
    // When a change is approved and ported, its entry leaves this list (the system docs keep the record).
    // Text cells take `code` and [text](#link), as the gameplay cards' do.
    const PENDING = [
        {
            id: 'reagent-dispenser', rev: '2026-12-19 (2)', area: 'gameplay', surface: 'chem-dispenser',
            title: 'Reagent dispensers: chem and drinks, redrawn for the liquid transfer',
            asked: 'For number 2 [the dispenser panel], I first would like to see something in the UI Bible for this before building it. And also, of course, making sure that it has all the right functionality.',
            changed: [
                ['Tap', 'Pick a reagent, then press Dispense', 'A press pours at once, as /tg/’s; the tap flashes and the status chip says what went in'],
                ['Amount', 'Fixed 5 / 10 / 20 / 50', 'The vessel’s own amounts (a beaker 5–50, a glass 10–250), picked here; the same setting E steps on the vessel'],
                ['Units', 'u', 'mL, as everywhere in SS3D'],
                ['Taps', 'Twelve /tg/ elements', 'Authored per dispenser: water and the placeholder precursors on the chem one, water and space cola on the drinks one'],
                ['Vessel', 'A beaker, with Eject and Empty', 'Any open vessel you can pour into, named; its contents in mL, its temperature, and Take out. No Empty'],
                ['Drinks dispenser', '–', 'New states: the same panel in the bar’s colour, pours chilled, no access gate'],
                ['Recipes', '–', 'A greyed spot for /tg/’s recorded recipes, built once there are real recipes'],
                ['Full vessel', '–', 'Taps grey out with “Full”, as the pour verbs refuse'],
                ['Charge', '–', 'A bar of what its store still pours, in mL; it refills 3 mL a second while powered, and taps grey out with “Recharging” when a press would overdraw it (owner, 2026-12-19: /tg/’s cell)'],
                ['Access', 'Medical ID on the chem one', 'None: the chemistry door gates it, as /tg/ (owner, 2026-12-19)'],
            ],
            shots: [
                ['chem-dispenser', 'ready', 'chem: ready'],
                ['chem-dispenser', 'pressed', 'a tap pressed'],
                ['chem-dispenser', 'full', 'vessel full'],
                ['chem-dispenser', 'no-vessel', 'no vessel'],
                ['chem-dispenser', 'bar-ready', 'drinks: ready'],
                ['chem-dispenser', 'drained', 'recharging'],
            ],
            look: [['Every state', '#gameplay/chem-dispenser']],
            decide: [],
            then: 'Owner, 2026-12-19: one press pours; nothing removed at the machine; a greyed recipe spot; °C; and, against the first draft, an energy store with a charge bar and no ID gate.',
            code: [
                'PR 3a: `ReagentDispenser` (Substances) holds the vessel and the taps, pours from Supply through the ledger at the tap’s temperature, and offers Put in (swapping) and Take out by hand, never a radial Dispense or amount; each mL costs its store 100 J, refilled at 300 W while powered.',
                'PR 3b: `ReagentDispenserInterfaceController` and its snapshot, mapper, serializer, view model and binder, as vending’s; `substances.reagent-dispenser`; no access gate; the charge bar reads the dispenser’s store. The drinks dispenser wears trade on every section (the drawing left its taps and vessel medical).',
            ],
        },
        {
            id: 'vitals-column', rev: '2026-12-14 (9)', area: 'gameplay', surface: 'vitals',
            title: 'Vitals: health, body and internals down the right edge',
            asked: 'lets add another part of the hud that has been missing. we can create a new entry for it, Vitals its 4 icons on the lower/mid right. icon 1 is mood. but we can ignore that. second is vitals, in screen_gen.dmi we have them under health+number I want to remake them. keep general vibe. third is bodyparts, you can use the same set you have in the medical scanner for the part icons. last one is internals, here’s the files. I’m not sure what the internal 2 is for. you can try to find it in the ss13 codebase',
            then: '[look] could be worse, remove the slot panel from these, they don’t have one. make the 100% a bit bigger, make the pulse line thicker. the crit one is bad. the crit text needs to be above the line, keep it as “CRIT.”, needs a background panel that flashes blue with a lighter outline, and then flashes yellow with the text being red and the outline orange, with the line totally flat, black with orange outline, with the blood pulse animation as usual, red with a small white dot where the tip of the signal is. dead is also bad, needs to be on top, black bar with grey outline, and the text inside a red panel with grey outline too. with a very slow greyscale pulse. the internals part doesn’t have the OFF and ON texts. [line] the 100% isn’t centralized correctly with the pulse, and lets try using another font for it try squaredeal. can you add a little faint glow behind all the vitals elements? super subtle. the pulse line should be what defined the center of that panel, I don’t want the pulse indicator jumping around, the pulse line should be the same thickness in all states, now its too thick on critical/dead but not thick enough on healthy and hurt. the crit and dead text panels are also too big, they should be 30% smaller. the red on the oxigen tank empty also doesn’t matches the icon outline. [look] can we try a black glow instead. internals off text should be black, crit pulse line now is too thin, both crit and dead text panels are too big, the background panel should be smaller, keep the text size samey. make them a bit more rounded. [look] for bodyparts, can we keep the SS13 color scheme, and make the bodyparts container like 15% bigger. this whole menu can go 35% up too, its not glued to the intent menu at all. [frame] that vitals HUD can be 30% upwards of where it is. and be 2x bigger. [frame] ok a bit too much. [clash] both, lets move vitals down and chat up a bit',
            changed: [
                ['Health', 'Nothing on the HUD', 'A 4 px line at the icon’s middle in every state: the band’s trace with a pulse sweeping it, 100 % under it in SquareDeal when full; in crit a flat bar, 4 px inside a 1 px orange edge, with a red pulse and white tip under CRIT. on a small round plate flashing blue then yellow; dead the same bar edged grey, a slow grey pulse, under DEAD on a red plate'],
                ['Body', 'Nothing on the HUD (the scanner’s doll only)', 'The scanner’s part layers at 31 × 62 in /tg/’s doll colours, blue to blinking red by fifths; lost parts blink grey, disabled ones a red and grey checker; a wound’s outline pulses red; a click checks you over'],
                ['Internals', 'An EVA switch beside the hands while a mask is worn', 'The owner’s renders of /tg/’s three states with OFF in black, ON, or ON on the render’s outline red for an empty tank; a click toggles'],
                ['OOC column', 'Its tab docked at 60 % of the screen’s height', 'At half, 108 px higher, so its lines clear the vitals under it (owner)'],
                ['Place', 'The design’s top-left card of four bars, never built', 'Right edge, from 25 px under the OOC column’s tab to 126 px over the help/harm toggle, its right edge on the toggle’s; 96 px each (half again a gear slot), 12 px apart, no panel, a faint black glow behind each'],
            ],
            shots: [
                ['main-hud', 'full', 'full UI'],
                ['vitals', 'healthy', 'healthy'],
                ['vitals', 'hurt', 'hurt, on internals'],
                ['vitals', 'critical', 'critical, tank empty'],
                ['vitals', 'dead', 'dead'],
            ],
            look: [['Every state', '#vitals'], ['On the HUD', '#gameplay/vitals'], ['The scanner’s doll', '#gameplay/health-scanner'], ['EVA switches', '#gameplay/hands-strip']],
            decide: [
                'In /tg/, internal2 (the red outline) is in the icon file since 2014 but no code ever sets it; only off and on are used. Here it means on with an empty tank. Keep that, or a different warning (no mask, the tank running low)?',
                'The internals switch on the ability bar (EVA switches) does the same job. Drop it there and keep magboots alone, or keep both?',
                'Internals always shows, as /tg/’s does, even with no mask or tank on you. Hide it until you wear a mask?',
            ],
            code: [
                'In the game (2026-12-14), not yet looked at in it: `VitalsColumn` (`UI/MainHud/Vitals/`) in the main HUD document, in its own zone 20 px from the right and 180 px from the bottom (`MainHud.uss`), styled by `MainHud/Components/Vitals.uss`. `MainHudView` owns `VitalsHud`, which reads the local body each frame; `MainHudSubSystem` only passes the body in.',
                'Health: `VitalsRules.Band`, crit for Critical and CardiacArrest and dead from the body’s state, otherwise /tg/’s fifths of `HealthPercent`: 100 less brute and burn on every part still attached, less oxygen and toxin loss, each counting 100 at its critical line (`health.md` §7). `VitalsHealthGraphic` (Painter2D) strokes the `VitalsTrace` path in the band’s tone (the band class’s USS `color`), the sweep as a gradient stroke over the stretch around its peak, and crit’s and death’s bar, pulse and tip; CRIT. and DEAD are Labels, the crit plate swapping a class every 0.4 s.',
                'Body: `VitalsBodyIcon`, the scanner’s Harm layers at 31 × 62 with its rim technique, tinted by `VitalsRules.Part`: brute and burn over the scanner’s full scale (100) in fifths; disabled from the snapshot’s `DisabledZoneMask`, so a splinted limb is not; wounded when bleeding or at an open wound or worse. The checker is a texture built from the part’s mask (`VitalsTextures.Checker`). Its click pins your own detailed examine (`ExamineSubSystem.ShowDetailedExamine`).',
                'Internals: `VitalsInternalsIcon`, the three renders and a Label; empty is internals on while the last breath came from a tank at 0. Its click is the EVA chip’s internals toggle (`MainHudView.InternalsToggleRequested`), so it does nothing while the body can’t switch. The EVA switch beside the hands stays for now.',
                'The glow: `VitalsTextures.Glow`, each art read back from the GPU once, blurred and kept; layered faint strokes and plates under the health graphic.',
                'The OOC column moved with it: `PlayerSettings.DefaultOocColumnTabPosition` is (1, 0.5); a tab saved at the old (1, 0.6) follows the dock on load, a dragged one keeps its place.',
                'Tests: `VitalsRulesTests`, and `PlayerSettingsStoreTests` for the dock (written, not run yet). Design: `main-hud.md` §4 and §5, `health.md` §7.',
            ],
        },
        {
            id: 'storage-slots-tether', rev: '2026-12-14 (6)', area: 'gameplay', surface: 'storage',
            title: 'Storage panels: a compact mode, lit slots, a tether that stretches',
            asked: 'lets make the container name hideable, will be on the game settings default off. I was checking the original videos and when a slot gets occupied the slot activates its background on. seems to then match the panel outer border color with the added opacity. hovering the slot makes that 50% opacity considering the new slot opacity at full value. these should be for the HUD stuff too. in the original demo when you moved the container panel you opened the point of the arrow that starts from the slot that item is at stays still while the other two points that snap to the container panel adjust to the container position, stretching it.',
            then: '[compact] not just names. the icons and weight shouldn’t be there too, in “compact mode” the whole top bar goes away, including the X. that’s because you can always click on the open/close container button. [tether] make the arrow the same color as the container panel border. [default] ok good, compact mode is default on note that somewhere [border] back to storage panels, the slot border seem to also change colors when an item is in that slot, I never asked for that. only the background color changes',
            changed: [
                ['Header', 'Always: icon, name, weight bar, ×', 'Gone whole in compact mode, a setting on by default (Settings › Display › Interface, Compact storage panels): the grid alone. The slot’s open button, lit while the panel is open, closes it. Off, the line comes back'],
                ['Slot fill', 'Storage: none, outlines only. HUD: the well’s fill, empty or not', 'An occupied cell or slot turns its fill on, the panel’s edge colour with its own alpha (`--ui-cell-filled`), inside the outline so the outline looks the same full or empty (C#: an inner fill inset by the border, as USS paints a fill under its border); an empty one is the outline alone, on the HUD too'],
                ['Slot pointed at', 'A brighter outline (the HUD’s fill darker too)', 'Half the fill (`--ui-cell-filled-hover`), the occupied fill taken as full; the outline still brightens'],
                ['Caret', 'A 22 × 12 arrow under the panel', 'A tether: its point stays on the slot, its 22 px base rides the panel’s edge, so dragging the panel stretches it; in place it is the old arrow; in the panel’s edge colour, not solid (owner, 2026-12-14)'],
            ],
            shots: [
                ['storage', 'from-slots', 'lit cells, the wrench pointed at'],
                ['storage', 'moved', 'the backpack dragged away'],
                ['storage', 'full', 'compact mode off'],
            ],
            look: [['Storage panels', '#gameplay/storage'], ['The specimen: drag a panel', '#storage'], ['Hands + gear strip', '#gameplay/hands-strip'], ['Settings', '#mainmenu']],
            decide: [
                'The fill is the panel’s edge colour at its own 42 %, and half that (21 %) under the pointer: my reading of “with the added opacity” and “at full value”. If the videos show the edge colour solid, it is one token.',
                'An empty slot under the pointer only brightens its outline. Give it the half fill too?',
                'Dragged beside the slot rather than above it, the tether’s base moves to the panel’s side edge; dragged over the slot, the tether goes.',
                'A compact panel has no header to drag by, so it drags by its rim (the 4 px round its cells) or an empty cell; a cell with an item still drags the item. Enough of a handle?',
                'A locker or a crate has no slot button, so its compact panel closes when its door shuts or you walk away. Keep a × on those?',
            ],
            code: [
                'In the game (2026-12-14). `StoragePanelView` is the panel: no set width, so it hugs its grid (or its header, when wider); 48 px cells 2 px apart, the header line (icon by the container’s name, Disket name, weight bar with the numbers in its place under the pointer, ×) and the `storage-panel--compact` class. USS: `StoragePanel.uss`, with `--ui-cell-filled` and `--ui-cell-filled-hover` added to `ui-tokens.uss`.',
                'The fill: `InventorySlot` keeps an inner `inventory-slot__fill` element, absolute in the well and so inside its 2 px border, and toggles `inventory-slot--filled` beside its icon’s placeholder class; `StorageSlot` sets it by the bound item. `StoragePanel.uss` colours the cells’ fill, `MainHud.uss` the hand and gear wells’ (their empty wells now the 2 px `--ui-line-frame` outline alone).',
                'The place and the tether: `StoragePanelLayout` places a panel when it first has a size, and again as the slot moves or compact mode changes its size, until the player drags it; `StoragePanelPlacement` has the sums (centred over the slot 12 px up, a box from a cell 18 px over its whole panel, moved 6 px clear of panels already open, kept on screen; `GpTether`’s base), tested in `StoragePanelPlacementTests`. `StoragePanelTether` is a child of the panel filled by Painter2D in `--tether-color` (the panel’s edge). `StoragePanelHost.RequestOpenNear` and `ToggleNear` take the slot element instead of a point; a locker’s panel, with no slot, cascades with no tether.',
                'The drag: the panel captures a left press on its header or rim; an empty cell hands its press to the panel once it moves 6 px (`StorageSlot.PanelDragRequested`); a cell with an item drags the item. The ghost is a 48 px `--ui-float` square with a 2 px `--ui-line-active` line.',
                'The setting: `PlayerDisplaySettings.CompactStoragePanels`, on by default, beside Show FPS (Settings › Display › Interface); `StoragePanelHost` reads it each frame. Design: `inventory-storage.md` §6.',
            ],
        },
        {
            id: 'held-item-menu', rev: '2026-12-14 (8)', area: 'gameplay', surface: 'held-menu',
            title: 'A menu for what you carry: the radial, unrolled into a row over the slot',
            asked: 'I want an interaction menu for things you’re holding, prototype a horizontal menu that opens above the inventory panel, with the same visual style as the radial menu.',
            then: 'kinda works, can the corner roundness be more like the inventory slots? add an option to see with hand corner size and one with inventory slot corner size. [corners] Hand corners. the individual interaction containers could have like 10% padding on them. [band corner] Keep 10 px. [port] port the UI in that branch. [in game] interaction name overflows, interacting with items on the slots still opens the old menu. [M4] I don’t see the M4 interactions there',
            changed: [
                ['Right click on an inventory slot', 'The radial wheel, centred on the slot', 'A row over the slot (a hand, a gear or equipment well, a pocket, a storage cell): the wheel’s black band as a bar of verb containers, each with 10 % padding and the hand well’s 6 px corners, wider for a long name; its wedge as the lit container, sliding to the one under the pointer; the same icon over label per verb; a caret on the slot'],
                ['Hub', 'The item in the middle of the wheel', 'None: the item is in the slot under the caret'],
                ['Place', 'The wheel kept on screen around the pointer', 'Centred on the slot, 12 px above it, as a storage panel'],
                ['The world', 'The wheel', 'The wheel, unchanged'],
            ],
            shots: [
                ['held-menu', 'stack', 'steel in the right hand'],
                ['held-menu', 'stack-point', 'pointing at Split'],
                ['held-menu', 'welder', 'a welder in the left hand'],
            ],
            look: [['Held item menu', '#held'], ['On the HUD', '#gameplay/held-menu'], ['Radial menu', '#radial']],
            decide: [
                'For the held item, what the hand does with it and the item’s own verbs, as a world right click lists them (a gun’s grip, fire mode and reload); Drop and Hit stay off, as they need a spot or a target in the world. Add Throw and the other hand-wide keys so the held item’s row shows them too?',
                'A caret on the slot, as the storage panels have. Keep it, or let the band sit alone?',
            ],
            code: [
                'In the game (2026-12-14): `MainHudSubSystem` and `StoragePanelHost` pass the right-clicked slot’s `worldBound` through `InteractionController.ShowInventoryItemInteractions`; a right click on the world passes none and gets the wheel. On the held item the row adds the item’s own verbs with the item as their source (`InteractionDiscovery.HeldItemEvent`, `InHandEntries`; the server resolves it by `SourceOn`), so the M4 lists its grip, fire mode and reload.',
                '`RadialInteractionSubSystem` opens `HeldItemMenuView` in place of the wheel and shares the wheel’s rules: it stays up after a click, a second right click cancels it, a held right press closes it on release, the left button is suppressed while it is up. A click off the row closes it.',
                '`HeldItemMenuRules`: the placement and the picking (from the containers’ laid-out rects; a pointer in a gap picks the nearer one), tested in `HeldItemMenuRulesTests`. A container’s width comes from the layout (`min-width` and 7 px padding), so the view places the bar again on its `GeometryChangedEvent`. USS: `HeldItemMenu.uss`, `--ui-held-*` in `ui-tokens.uss`; the lit container slides by `translate` and `width` (DOTween, 160 ms), and fades in at the wheel’s 20 % white.',
            ],
        },
        {
            id: 'airlock', rev: '2026-12-14', area: 'gameplay', surface: 'airlock',
            title: 'Airlock: a window of its own',
            asked: 'airlock doesn’t have its own UI anywhere, it needs to be interesting',
            changed: [
                ['Airlock window', 'None: an airlock has only its wire panel', 'A new card after /tg/’s airlock control and airlock electronics: one tile per control, the power feeds beside them, and an Access tab. A drawn door beside the controls was tried and dropped (2026-12-14)'],
                ['Power', '–', 'Main and backup lines from the APC, current running along the one in use; a cut line turns red and the backup takes over in warn, with the time until main power returns'],
                ['Controls', '–', 'Door (open / close), bolts, electrify (off, 30 s, ∞), emergency access, ID scan, safety, speed and bolt lights. A tile doing something unusual takes its state colour'],
                ['Access tab', '–', 'The levels it asks for (all of them, or any one) and the sides that open for anyone leaving, on a little compass'],
            ],
            shots: [
                ['airlock', 'closed', 'closed and powered'],
                ['airlock', 'open', 'open, closing in 3 s'],
                ['airlock', 'bolted', 'bolted'],
                ['airlock', 'backup', 'on backup power'],
                ['airlock', 'electrified', 'electrified'],
                ['airlock', 'emergency', 'emergency access'],
                ['airlock', 'access', 'the Access tab'],
            ],
            look: [['The airlock card', '#gameplay/airlock'], ['Its wires: the wire panel', '#gameplay/wire-panel']],
            decide: [
                'Who gets this window? /tg/ gives it to silicons only (crew use the wires). Drawn for the AI, admins and a later door remote, with crew who have the panel open and the access getting only the Access tab.',
                'Electrify as off / 30 s / ∞ (/tg/’s temporary and permanent shock), or just on and off?',
            ],
            code: [
                'A new `AirlockInterface.uxml` / `.uss` on `ui-tokens.uss` in the machine shell.',
                'Bolts, electrify, emergency access, safety and speed become door settings the server owns; the window sends requests and the server checks the user’s authority (AI, admin, or access for the Access tab).',
                'A cut AI-link wire greys the window out with “No connection”.',
            ],
        },
        {
            id: 'id-console-locked', rev: '2026-12-13', area: 'gameplay', surface: 'id-console',
            title: 'ID console: what locks it is said plainly',
            asked: 'ID console locked isn’t clear enough',
            changed: [
                ['Locked', 'Two grey lines (“Present Change ID clearance to unlock editing.”, “No target card inserted.”) over empty sections', 'Two card slots across the top, Your ID and Card to edit, each saying what it holds or lacks in red, green or blue; a Locked badge; the access lists dimmed under a box saying what unlocks them; its lock shakes once'],
                ['Unlocked, no card', 'The same two grey lines', 'An Unlocked badge, your ID in green, the empty slot blinking blue, and “Insert a card” over the lists'],
            ],
            shots: [
                ['id-console', 'locked', 'your ID lacks Change ID'],
                ['id-console', 'no-card', 'unlocked, no card to edit'],
            ],
            look: [['The ID console card', '#gameplay/id-console']],
            decide: ['Should the access lists show at all while locked (dimmed, as drawn), or hide until it can edit?'],
            code: [
                '`IdConsoleInterface.uxml` gains the two slots and the veil; `IdConsoleBinder` sets their text and tone from `EditorUnlocked` and `HasTargetCard` instead of the prompt line.',
                'The shipped `PanelSection` bug (its sections draw empty) is fixed with it, or the lists stay empty under the veil.',
            ],
        },
        {
            id: 'reticle-as-game', rev: '2026-12-13', area: 'gameplay', surface: 'reticle', ported: '2026-12-05',
            title: 'Zone target reticle drawn as the game draws it',
            asked: 'zone target reticle should match whats ingame not whats on the bible',
            changed: [
                ['Harm', 'Brackets in white lines (the bible’s restyle)', 'The game’s small crosshair, a dot and four ticks: red with nothing that aims, light with a gun. States for firing (the ticks spread), busy (pulled in and dimmed) and a hit (white, punched out)'],
                ['Treating', 'White and faint lines, a Disket label', 'The game’s grey, blue and red brackets at 24 px with the zone in Spessman caps; the corners shrink while it recharges'],
                ['Earlier restyle', 'In skin.css', 'Gone, with the old 52 px screenshots'],
            ],
            shots: [
                ['reticle', 'hostile', 'harm, empty hand'],
                ['reticle', 'aim', 'harm, gun'],
                ['reticle', 'busy', 'reloading'],
                ['reticle', 'valid', 'treating, in range'],
            ],
            look: [['The reticle card', '#gameplay/reticle'], ['The parts page', '#kit']],
            decide: [],
            code: ['Nothing: the bible now follows `ZoneTargetReticle.cs` and `MainHud.uss`.'],
        },
        {
            id: 'paper-window', rev: '2026-12-13', area: 'gameplay', surface: 'paper', ported: '2026-12-01',
            title: 'Paper window added, as the game has it',
            asked: 'paper window is on the game but not on the UI bible',
            changed: [
                ['Paper window', 'A “not started” row with no drawing', 'Drawn from `PaperEditorView.cs`: the sheet on its dark panel and the toolbar with the utensil’s ink, its tools and the page’s actions, in the game’s own colours and font'],
                ['States', '–', 'Writing with a pen (the dashed text box, its move tab and resize grip), reading, stamping (the APPROVED stamp following the mouse in green) and a refused save'],
            ],
            shots: [
                ['paper', 'write', 'writing with a pen'],
                ['paper', 'stamp', 'stamping'],
                ['paper', 'refused', 'a refused save'],
            ],
            look: [['The paper window card', '#gameplay/paper']],
            decide: ['Redraw it in the bible’s look (Kode labels, icons on the tools, Done in the machines’ blue), or leave it as it is?'],
            code: ['Nothing yet: a redraw, if wanted, moves `PaperEditorView`’s inline styles into a stylesheet on `ui-tokens.uss`.'],
        },
        {
            id: 'ghost-ability', rev: '2026-12-13', area: 'gameplay', surface: 'ghost',
            title: 'Ghost screen shows its ability',
            asked: 'ghost screen doesnt show the ghost ability',
            changed: [
                ['Ghost screen', 'Dead chat and the nearby-ghost count only', 'The ability bar too, with the jump to a player (J), in the top-left corner as the living’s (2026-12-16; it was bottom-centre)'],
                ['Jumping', '–', 'A new state with the jump picker open above the bar'],
            ],
            shots: [
                ['ghost', 'free', 'free camera'],
                ['ghost', 'jump', 'jumping to a player'],
            ],
            look: [['The ghost screen card', '#gameplay/ghost'], ['The ability bar card', '#gameplay/ability-bar']],
            decide: [],
            code: ['Nothing: the bar and picker are the game’s; only the ghost card was missing them.'],
        },
        {
            id: 'dual-wield', rev: '2026-12-13', area: 'gameplay', surface: 'hands-strip', ported: '2026-12-08',
            title: 'Dual wield shown on the hands strip',
            asked: 'add dual wielding indicators',
            changed: [
                ['Dual wield', 'Not drawn', 'A pistol in each hand: the other gun’s slot outlined too, fainter than the active one, and a clip joining the two slots, as the game does, in the redraw’s lines'],
            ],
            shots: [['hands-strip', 'dual', 'dual wield']],
            look: [['The hands + gear strip card', '#gameplay/hands-strip']],
            decide: ['Is the clip enough, or should the pair read louder (both slots in the active line, or a ×2 mark)?'],
            code: ['`HandsGearStrip.uss` and `MainHud.uss`: the dual-wield outline and clip take the redraw’s line colours when the strip is ported.'],
        },
        {
            id: 'bible-trims', rev: '2026-12-13', area: 'gameplay', surface: 'clone-prompt',
            title: 'Clone prompt shortened; area name and throw overlay removed',
            asked: 'clone possession prompt = remove the "will wake weakened" part, keep only the clone ready - enter part · area name can be deleted, it doesnt exist in the game · throw mode overlay can be deleted, we removed that',
            changed: [
                ['Clone prompt', '“Clone ready — enter?” over “You will wake weakened”', '“Clone ready — enter?” alone, with Enter and Not now'],
                ['Area name', 'A card drawn from area.md', 'Gone'],
                ['Throw-mode overlay', 'A redrawn card with its arc and landing ring', 'Gone, with its captured screens and SS13 comparison'],
            ],
            shots: [['clone-prompt', 'ready', 'the clone prompt']],
            look: [['The clone prompt card', '#gameplay/clone-prompt']],
            decide: [],
            code: ['Nothing in the game.'],
        },
        {
            id: 'slots-and-storage', rev: '2026-12-11 (2)', reviewed: '2026-12-11 (2)', area: 'gameplay', surface: ['hands-strip', 'equipment', 'storage', 'pile-picker'],
            then: 'for the main inventory panel, the hands should be the center of that panel, centralized on the middle of the screen on the bottom, and the slots on its left. the hand slots should be a bit bigger than the other slots like 25%. the holds item icon can be 25% smaller. the stacked item counter doesnt need that black background to it. the storage panel arrow should be the black panel background color that we have on the panel not white. on the storage panel, the border, background and slot border don’t match the reference, opacity on the background need to be a bit weaker, on all slots on the whole inventory. [pile picker controls] not worried about controls now. [more than nine items] pages instead of scroll',
            title: 'Hands, equipment grid and storage match their component tabs; the pile picker is drawn',
            asked: '[gameplay/hands-strip] doesn’t match the wide hands slot on [slot], please fix that. The indicator that we currently have to show that an item you have has an inventory also can just not have that outline on it, the icon works fine. the pile picker is no where to be seen too. the equipment grid is also a bit different. [gameplay/storage] doesn’t match [storage], its very different. I’m ok with adding the icon, name and weight bar but they can all be on the same line to be very compact. adapt these please, they don’t need to match 100% but the direction is that.',
            changed: [
                ['Hands', '96 px squares beside 64 px gear, behind a divider', 'The wide slot a quarter bigger than the gear: 110 × 80 px, L and R marks, on the middle of the screen; the gear on their left, one 6 px gap, no divider'],
                ['Fill of every inventory slot and panel', 'Near-solid, 86 to 93 %', 'The component tabs’ 50 % for slots and 55 % for panels, so the dark panel edge and the light cell lines read as on the reference'],
                ['Stack count', 'On a black chip', 'The number alone, with a soft shadow'],
                ['Holds-things mark', 'An icon in an outlined box', 'The icon alone, a quarter smaller; it lights under the pointer and while its panel is open'],
                ['Equipment grid', 'Cells on a plate', 'Frames straight over the world, 2 px apart, no plate; items and glyphs fill them'],
                ['Storage panel', 'A header, a weight row and 72 px cells, 344 × 372 px for a backpack', 'One line (icon, name, weight bar, ×) over bare 48 px cells, 206 × 178 px, with a caret in the panel’s colour on the slot it came from'],
                ['Weight numbers', 'Always shown', 'Shown in the bar’s place while you point at it'],
                ['Box in a bag', 'A panel anywhere, naming its origin', 'A panel above the bag’s, its caret on the box’s cell'],
                ['Pile picker', 'A “not porting” note', 'Drawn: a 3-wide grid of bare cells over the spot, the hovered item’s name above it; past nine items it turns pages'],
            ],
            shots: [
                ['hands-strip', 'items', 'the strip with the wide hands'],
                ['equipment', 'open', 'the equipment grid'],
                ['storage', 'from-slots', 'belt and backpack, over their slots'],
                ['storage', 'nested', 'a box opened inside the backpack'],
                ['pile-picker', 'hover', 'the pile picker'],
                ['pile-picker', 'page-1', 'more than nine items'],
            ],
            look: [['Hands + gear strip', '#gameplay/hands-strip'], ['Equipment grid', '#gameplay/equipment'], ['Storage panels', '#gameplay/storage'], ['Pile picker', '#gameplay/pile-picker']],
            decide: [],
            code: [
                '`HandsGearStrip.cs` and `.uss`: a 110 × 80 well for the hands, an L / R label in it, no divider; the gear group absolute at `right: 100%`, as `gear-toggles` is at `left: 100%`. `AbilityBar.uss`: the bar over the living strip drops 16 px, as the hands are shorter.',
                '`InventorySlot.uss`: the 50 % fill; the open button loses its border and fill; the stack count loses its chip; items and empty glyphs grow.',
                '`EquipmentGrid.uss`: no panel fill, border or padding.',
                '`StoragePanelView.cs` and `StoragePanel.uss`: the one-line header, 48 px cells and the caret. `StoragePanelHost.ChoosePanelPosition`: centre on the source slot, keep panels from overlapping, stack a nested one above its parent.',
                '`AbilityBar.uss` and the EVA switches take the 50 % fill too.',
                'The pile picker is new: a query for every loose item at the cursor (the pick returns only the topmost) and a small panel. What opens it is left for later (owner, 2026-12-11).',
            ],
        },
        {
            id: 'speech-bubbles', rev: '2026-12-04 (2)', reviewed: '2026-12-04 (2)', area: 'gameplay', surface: 'speech', picker: true,
            title: 'Chat bubbles: tighter, colour coded, in Chakra Petch',
            asked: 'those were fairly fine. could be more color coded and a bit more compact (like 25% less padding between text and background), and we could try another font for the text too. you can add a font selector with a few options for me to see.',
            then: 'I like the Chakra Petch font I think it works the best, could be a bit smaller and have more padding on the message text, the verb should highlight the name in the correct color too.',
            changed: [
                ['Font', 'Kode Mono', 'Chakra Petch, your pick, about 9 % smaller than it first showed (18 px against 20). The other faces stay in the picker for comparison until you say to drop them'],
                ['Padding', '3 px top, 10 px sides, 4 px bottom', '3 / 9 / 4 px. The 25 % cut (2.25 / 7.5 / 3) was too tight once the text got smaller, so it is back close to where it was. The compose chip is 3.75 / 9 / 4.5'],
                ['Who speaks', 'The name in dim grey', 'The speaker’s department colours the name and a 2 px edge under the bubble. A speaker with no job keeps the grey'],
                ['Action line', 'Grey, the name inside it plain', 'The speaker’s name in “Maria Santos waves at you.” takes the department colour too. I read “the verb” as this line, the one that has a verb and a name; say if you meant another'],
                ['How it is said', 'The icon alone, and a hairline frame on a shout', 'Shout: a warn outline all round. Whisper: access-blue icon. Muffled: faint icon. Action: pink icon. Radio: an info edge on the left. Announcement: a warn edge on top'],
            ],
            shots: [['speech', 'chips', 'speech chips in Chakra Petch: department colours in names and edges, and in the action line’s name'], ['speech', 'compose', 'the compose chip']],
            look: [['The whole card, with its reference and SS13 beside it', '#gameplay/speech']],
            decide: [
                'Padding 3 / 9 / 4 px with the smaller text: right, or still more (or less) room?',
                'A speaker with no job (a ghost, an unnamed NPC) keeps the grey name and edge. Give them a colour of their own?',
            ],
            ported: '2026-12-06',
            code: [
                '`LocalSpeechBubble.uss` and `LocalSpeechBubbleView.cs` (with `LocalSpeechBubbleChip`, `LocalSpeechBubbleComposeHint` and `LocalSpeechSpeakerLooks`): the padding, the 2 px department edge, the outlines and icon colours, and the sizes at 0.85. The department comes from the job on the ID the speaker presents; no ID keeps the grey.',
                'An action line’s name is its own label (chat labels have rich text off, so no `<color>` span).',
                'Font: Chakra Petch’s TTFs and licence are in `Assets/Art/Font/Fonts/`, and its Regular and SemiBold SDF assets are baked (`ChakraPetchRegularSDF`, `ChakraPetchSemiBoldSDF`). The line and the compose text use Regular; a shout uses SemiBold. The face is one declaration under “THE BUBBLE FACE” in the USS. The picker is web-only and stays until you say it goes.',
            ],
        },
        {
            id: 'lobby-follow', rev: '2026-12-04', reviewed: '2026-12-04', area: 'lobby',
            title: 'Lobby chat follows new lines at the bottom',
            asked: 'lobby chat doesn’t auto-scroll to new message if you’re on the bottom, not sure about the others.',
            changed: [
                ['At the bottom', 'Reported: a new line does not scroll into view', 'It does'],
                ['Reading further up', 'Nothing drawn', 'The log stays where you are. A pill at its bottom counts what came in (“3 new messages”); pressing it, or scrolling down, clears it'],
                ['Your own line', 'Nothing drawn', 'Always takes you to the bottom'],
                ['Opening the tab', 'Nothing drawn', 'Starts at the newest line'],
            ],
            look: [['Chat tab: scroll the log up, then press “incoming line” under the lobby', '#lobby/chat']],
            decide: [
                'You weren’t sure about the other chats. This fixes the lobby’s, and any other log that scrolls gets the same rule (follow only at the bottom, count what came in otherwise).',
            ],
            ported: '2026-12-06',
            code: [
                '`LobbyChatFollow` (pure state) and `LobbyChatView`: following is what the reader did (scrolled to the end, sent a line, opened the tab), never a measurement after a line was added; a following log re-pins on the layout pass and a tick later. Nine EditMode cases in `LobbyChatFollowTests`, not run.',
                'The cause is a guess from the code, not reproduced: `FollowEnd` set `scrollOffset` to `float.MaxValue` 1 ms after the row was added, before the new row had a layout, so the next 4 px `AtBottom()` check said no. Please check in the game that the log follows now.',
                'The “N new messages” pill (`lobby-chat__new`) counts lines added while the reader is further up and clears on press or at the bottom.',
            ],
        },
        {
            id: 'lobby-chat-compact', rev: '2026-12-04', reviewed: '2026-12-04', area: 'lobby',
            title: 'Lobby chat: much smaller, many more lines',
            asked: 'chat in the lobby tab is also too big, can be way smaller, it barely fits a few messages because the text and its components are too large.',
            changed: [
                ['A line', '12 px text, 3 px padding, about 22 px tall', '11 px text, 1 px padding, about 16 px tall'],
                ['Channel column', 'A 46 px column on every line', 'OOC, the default, has none. LOOC and Admin carry a small tag and a 2 px edge in their colour'],
                ['Time', '44 px wide, 10.5 px', '30 px wide, 9 px'],
                ['Help line', 'A line of help under the field', 'Gone: the field’s placeholder and the Send tooltip say it'],
                ['Composer', 'Channel chips 26 px, field 32 px, Send with a label', 'Chips 20 px, field 26 px, Send an icon'],
                ['Panel padding', '14 / 16 px', '8 / 12 px'],
                ['Lines in view', '9 of the 24 sample lines, without scrolling', '17 of the 24 (measured in layout B, the old sizes and structure rebuilt for the count)'],
            ],
            look: [['Chat tab, layout B (the one you chose)', '#lobby/chat']],
            decide: [
                'LOOC and Admin are told apart by tag and edge only. Enough, or does OOC want a tag too?',
                'Tab to switch channel (the side column has it) in the lobby field as well, or keep the three chips?',
            ],
            ported: '2026-12-06',
            code: [
                '`Lobby.uss` (`lobby-chat__*`) has the compact sizes; `LobbyChatView.cs` lost the help line and the Send label (an icon button with a tooltip).',
                'Only LOOC, Admin and help lines carry a tag (inside the body) and a 2 px edge in the channel’s colour; OOC is bare.',
            ],
        },
        {
            id: 'ability-bar', rev: '2026-12-16', reviewed: '2026-12-07', area: 'gameplay', surface: 'ability-bar', ported: '2026-12-16',
            title: 'The ability bar in the top-left corner, with the EVA switches on it',
            asked: 'yes lets move them there. lets also remove the border around the button. if the item is an item you activate make the bakground green when on.',
            then: 'make the ability names show only while Shift is held',
            changed: [
                ['Where', 'Bottom-centre: over the hands + gear strip for the living, at the strip’s height for a ghost', 'The top-left corner, 20 px in, for both: where /tg/ keeps its action buttons (owner, 2026-12-16)'],
                ['EVA switches', 'Half-size chips on the equipment toggle’s row, off its right', 'Slots on the bar, each while its gear is worn, in the order it went on: internals, magboots, the suit’s helmet (main-hud.md §8a: an item’s switch goes on the bar)'],
                ['Slot', 'The strip’s well with its 2 px line', 'The well with no line (owner, 2026-12-16: “remove the border around the button”)'],
                ['Switch on', 'Green line, soft fill and glyph, glowing', 'A green slot, the glyph and key dark on it (owner, 2026-12-16: “make the bakground green when on”); off, a dim glyph'],
                ['Panel open', 'The active hand’s white line', 'A light fill and a white key (the ghost’s jump, while its picker is open)'],
                ['What it opens', 'Above the bar', 'Under the bar'],
                ['Hover name', 'Over the slot, on any hover', 'Under the slot, only while Shift is held, like the slots’ and the toggle’s names (owner, 2026-12-16)'],
                ['Arms out', 'The chips at 45 %', 'The switches at 45 %, and a click does nothing'],
            ],
            shots: [
                ['ability-bar', 'living', 'living: the EVA switches'],
                ['ability-bar', 'living-shift', 'living: hover with Shift held'],
                ['ability-bar', 'living-locked', 'living: arms out'],
                ['ability-bar', 'ghost-active', 'ghost: the picker under the bar'],
            ],
            look: [['The ability bar card, with its other states', '#gameplay/ability-bar'], ['The ghost-jump card: the picker’s states and /tg/’s orbit menu beside it', '#gameplay/ghost-jump']],
            decide: [
                'The slot is the strip’s full 64 px. Smaller (45 px, the search sheet’s slot) to keep the bar quieter in the corner?',
                'The vitals column’s internals icon also turns internals on and off. Keep both, or make that icon a readout only?',
            ],
            code: [
                'The switches are develop’s `EvaGearAbilities` (RE-SS3D/SS3D#1850: a source per worn piece of EVA gear, `IsLocked`, its own `Hotkey`); each is an `IAbilitySwitch`, a marker the bar draws green while on.',
                '`AbilityBarView`: the dock top-left (`HudPush.Down`, scaled from its top-left corner), the bar then `Below`; `AbilityBar.uss`: no line, `ability-slot--switch` and `--locked`. `GearToggleChip` and `EquipmentGrid.ToggleSide` are gone.',
            ],
        },
        {
            id: 'inspect', partly: 'the server side only, on its branch', rev: '2026-12-11b', reviewed: '2026-12-11b', area: 'gameplay', surface: 'inspect',
            title: 'Admin inspector: Ctrl+Shift+click anything to see and change it',
            asked: 'I want to prototype an admin/debug UI panel. You hover the mouse on an entity, object, tile, etc. you press a hotkey and it opens a menu similar to our machine menus to edit and view every state of that thing. If it’s a door, you can edit the power, lights, open state etc. If it’s a character you can edit outfit, name, gib them, heal them, everything. If it’s a container I can see the inventory, add things, remove things, etc.',
            changed: [
                ['Opening', 'Console commands, the F1 debug menu', 'Hold Ctrl+Shift and click anything, for Administrator and up (agreed 2026-12-11: F8 is the bug report). One panel, beside the mouse, on the topmost thing there'],
                ['Under the mouse', '–', 'A Here row in the header: the thing, then what it holds or sits on, then the tile. A chip inspects that one instead'],
                ['Tabs', '–', 'Overview (that kind of thing’s controls, in the machines’ sections), All fields (every field of every component, by type: switch, list, number, link; synced or server-only), Log (admin changes to it, each with undo)'],
                ['Door', '–', 'Open or closed, bolted, welded, emergency access, close delay, integrity; power and status lights, with a link to its APC; access tags'],
                ['Character', '–', 'Name, job, player; each damage type; a State switch that kills or revives; heal all, gib, explode; freeze, godmode, take control, make antagonist, bring here. An Outfit tab: every slot, a job’s set in one go, and a search to replace a slot'],
                ['Container', '–', 'Lid, lock, weld and access; contents as cells (× deletes one), add any spawnable item with a count, tip out, delete all'],
                ['Tile', '–', 'Its layers as the map editor stacks them (swap or remove each), pressure, temperature and mix, its area'],
                ['Edited', '–', 'A value an admin changed this round has a dot and an undo arrow'],
                ['Danger', '–', 'Gib, Explode and Delete arm on the first click and act on the second (3 s)'],
            ],
            shots: [
                ['inspect', 'door', 'an airlock'],
                ['inspect', 'door-fields', 'all fields, editing a number'],
                ['inspect', 'person', 'a character'],
                ['inspect', 'person-outfit', 'replacing a slot'],
                ['inspect', 'crate', 'a container'],
                ['inspect', 'tile', 'a tile'],
            ],
            look: [['The inspector card, with every state', '#gameplay/inspect']],
            decide: [
                                'One panel that retargets, or several pinned at once (to watch a door and its APC side by side)?',
                'Should an admin’s edits show in the world while the panel is open (a small mark on the thing), so other admins watching see it was changed?',
            ],
            code: [
                'The plan is `Documents/architecture/2026-12_admin-inspector.md`: a server core (one session per admin on the network hub, edits by row key, one admin log with undo), then this panel, then Character, Container, Tile and Door in that order (owner, 2026-12-11).',
                'The server describes Overview as typed rows; one client renderer draws them from the machine controls (`PanelSection`, `SteelButton`, `NumericStepper`, `UiSelect`), so a new kind of thing is server work only.',
                'All fields reflects over every synced and serialized field and shows them read-only; a field marked `[AdminEditable(setter)]` is edited through that setter, which runs the real logic (owner, 2026-12-11).',
                'Every call is an admin-checked, rate-limited ServerRpc; the Here row is built on the client from the pick and the camera ray, and the server re-checks every target.',
            ],
        },
        {
            id: 'sm-monitor', rev: '2026-12-12 (2)', area: 'gameplay', surface: 'reactor',
            title: 'Supermatter monitor (replaces the reactor card)',
            asked: '(paraphrased from the supermatter plan, 2026-12-12) Draft the monitor in the UI bible first, reworking the old reactor card, before any Unity UI.',
            changed: [
                ['Machine', 'A fuel-rod reactor with a throttle dial (the design before decision 13)', 'The supermatter monitor: a console in the engine’s control room, read-only, open to anyone, on the area’s Equipment power'],
                ['Rows', 'Throttle, fuel rods, output and core heat', 'Integrity, internal energy, arc power, absorbed moles, temperature (with the limit as a tick on its bar), waste multiplier. /tg/’s absorption-ratio row is left out (decision 42)'],
                ['Why a value moves', '–', 'Each row opens into the factors behind it, with the same names as the code (Heating damage, Internal power decay, Gas power transmission, …), per second'],
                ['Gas', '–', 'The absorbed mix as one bar, then a row per gas, largest first; a gas opens into a line on what it does and its effects at 100 %'],
                ['States', 'Nominal, hot, near breach, out of fuel', 'Inactive, normal, near the limit, warning, emergency, delaminating (a banner with the seconds left), no power'],
                ['Colours', '–', 'Bars toned by /tg/’s ranges (integrity, energy, moles, waste); temperature by its own limit: amber above 80 %, red above it'],
                ['Temperature and limit', '/tg/: two rows', 'One row, the limit a white tick on its bar (owner, 2026-12-12)'],
                ['Arc power colour', '/tg/: red below 1 MW', 'Always neutral blue: a healthy engine sits near 1 MW (owner, 2026-12-12)'],
                ['Factor rates', '/tg/: per 0.5 s tick', 'Per second (owner, 2026-12-12)'],
                ['Status with no energy', '/tg/: Near limit wins over Inactive', 'Inactive wins while the crystal has no energy, so a room-temperature loop doesn’t start amber (owner, 2026-12-12)'],
                ['Above 5 000 MeV', '–', 'Arc power adds /tg/’s High energy bonus row, as theirs does (owner, 2026-12-12)'],
            ],
            shots: [
                ['reactor', 'normal', 'normal: energy open, nitrogen open'],
                ['reactor', 'warning', 'warning: integrity and waste open, plasma open'],
                ['reactor', 'emergency', 'emergency: three damage factors, the high-energy bonus'],
                ['reactor', 'delaminating', 'delaminating: the countdown banner'],
                ['reactor', 'inactive', 'inactive: the temperature limit’s factors'],
                ['reactor', 'no-power', 'no power'],
            ],
            look: [['The monitor card, every state, with /tg/’s Supermatter window beside it (vs SS13)', '#gameplay/reactor']],
            decide: [],
            code: [
                '`SupermatterMonitorController` (a `MachineInterfaceBehaviour`, an Equipment consumer on the area APC, no ID gate) builds a snapshot from `SupermatterModel`: the six headline values, each factor list (`DamageFactors` shown as integrity, per second) and the absorbed gas; sent only while a panel is open, registered in `MachineInterfaceNetworkRegistry`.',
                'The UITK panel comes through `MachineUiAssetCatalog` (the card was approved on 2026-12-12), reusing `GasMixBar` and the `gas-composition-row` classes; rows open independently on click. This card’s status then goes to built.',
                'Status words follow `SupermatterStatus`; the countdown banner reads the synced countdown deadline, so a late joiner sees the same seconds.',
            ],
        },
    ];

    // A live look at one state of a gameplay surface, scaled to its column (the same render as the surface’s own card).
    function pendShot(surfaceId, stateId, caption) {
        const s = GAMEPLAY_SURFACES.find(x => x.id === surfaceId);
        const state = ((window.GP_TREES || {})[surfaceId] || []).find(x => x.id === stateId);
        if (!s || !state) return null;
        const [, , w, hh] = state.crop;
        const scale = Math.min(w < 460 && hh < 340 ? 2 : 1, 320 / hh);
        const fig = h('figure', 'pend-shot');
        fig.style.width = Math.round(w * scale) + 'px';
        const stage = h('div', 'stage pend-stage');
        stage.dataset.w = w;
        stage.dataset.h = hh;
        stage.dataset.maxScale = String(scale);
        const vp = h('div', 'stage__viewport');
        const cv = h('div', 'stage__canvas ui gp');
        vp.append(cv);
        stage.append(vp);
        window.GpRender.render(cv, state, s);
        fig.append(stage, h('figcaption', '', { text: caption }));
        return fig;
    }

    // Reviewed is this browser's tick, or `reviewed` in the entry (the owner's, kept in the page so every browser shows
    // it) unless this browser unticked it ('!' + rev). Either goes stale when `rev` moves on.
    const pendDone = p => {
        const local = (store.get('pending-reviewed') || {})[p.id];
        return local === p.rev || (p.reviewed === p.rev && local !== '!' + p.rev);
    };

    function pendSync() {
        const left = PENDING.filter(p => !pendDone(p)).length;
        $('.nav a[href="#pending"]').dataset.count = String(left);
        $$('[data-pend-left]').forEach(el => { el.textContent = left ? `${left} of ${PENDING.length} changes wait for your look` : 'Nothing waits for your look'; });
        $('#pend-left').textContent = left ? `${left} of ${PENDING.length} left` : 'All reviewed';
        PENDING.forEach(p => {
            const card = $('#pend-' + p.id);
            if (!card) return;
            const on = pendDone(p);
            card.classList.toggle('is-reviewed', on);
            const b = $('.pend__tick', card);
            b.classList.toggle('is-on', on);
            b.textContent = on ? 'reviewed ✓' : 'mark reviewed';
        });
    }

    // One folding card per change. Its drawings are made when it first opens.
    function buildPending() {
        const list = $('#pend-list');
        PENDING.forEach(p => {
            const card = h('details', 'pend');
            card.id = 'pend-' + p.id;
            const head = h('summary');
            const tick = h('button', 'chip-btn pend__tick');
            tick.type = 'button';
            tick.addEventListener('click', e => {
                e.preventDefault(); // the summary would open or close the card
                const now = store.get('pending-reviewed') || {};
                if (!pendDone(p)) now[p.id] = p.rev;
                else if (p.reviewed === p.rev) now[p.id] = '!' + p.rev;
                else delete now[p.id];
                store.set('pending-reviewed', now);
                pendSync();
            });
            const facts = [p.area, p.ported ? 'in the game since ' + p.ported : p.partly || 'not in the game yet'];
            if (p.decide.length) facts.push(p.decide.length + (p.decide.length === 1 ? ' question' : ' questions'));
            const title = h('div', 'pend__title');
            title.append(h('b', '', { text: p.title }), h('span', '', { text: facts.join(' · ') }));
            head.append(title, tick);
            card.append(head);
            const fill = () => {
                if (card.children.length > 1) return;
                card.append(...pendBody(p));
                $$('.pend-stage', card).forEach(stage => { wireStage(stage); fitStage(stage); });
            };
            card._fill = fill; // a link to the change fills it before scrolling there
            card.addEventListener('toggle', () => card.open && fill());
            list.append(card);
        });
        pendSync();
    }

    function pendBody(p) {
        const out = [];
        if (p.picker) out.push(bubbleFontPicker(false));
        if (p.shots) {
            const shots = h('div', 'pend__shots');
            p.shots.forEach(([surface, state, caption]) => {
                const fig = pendShot(surface, state, caption);
                if (fig) shots.append(fig);
            });
            out.push(shots);
        }
        const links = h('div', 'pend__links');
        links.append(h('span', '', { text: 'Open' }));
        p.look.forEach(([text, href]) => {
            const a = gpLink(href, text);
            a.className = 'pend__link';
            links.append(a);
        });
        out.push(links);
        if (p.decide.length) {
            const qs = h('ol', 'qs');
            p.decide.forEach(t => qs.append(gpRich(h('li'), t)));
            out.push(h('h4', '', { text: 'For you to decide' }), qs);
        }
        const words = h('div');
        [p.asked, p.then].filter(Boolean).forEach(t => words.append(h('blockquote', 'pend__asked', { text: t })));
        const code = h('ul', 'gp-calls');
        p.code.forEach(t => code.append(gpRich(h('li'), t)));
        out.push(fold('What changed', p.changed.length, rowsTable(['Part', 'Before', 'Now'], p.changed)),
            fold('What you asked', 0, words), fold('In code', 0, code));
        return out;
    }

    // ══════════════════════════════════════════════════════════════════════
    // Kit: each shared gameplay element on its own (#kit)
    // ══════════════════════════════════════════════════════════════════════
    // An item is one element: [name, its main class, backdrop, variants]. A variant is [caption, surface, state,
    // classes to find, options]. GpRender.element draws it from the dumped tree with the nodes above it, so it is the
    // same markup, skin.css and layout.css as on the surfaces: change the CSS and both change. Backdrops: `plate` (a
    // device screen), `section` (a container on that screen), `world` (the round behind the HUD).
    const hover = selector => ({ add: { [selector || '']: 'is-hover' } });
    const KIT = [
        ['Device frame', [
            ['Chassis header', 'diegetic-device-shell__chassis-header', 'plate', [
                ['powered', 'vent', 'pressurize', 'diegetic-device-shell__chassis-header', { width: 420 }],
                ['no power', 'mixer', 'stopped', 'diegetic-device-shell__chassis-header', { width: 420 }],
                ['close hovered', 'vent', 'pressurize', 'diegetic-device-shell__chassis-header', { width: 420, add: { '.diegetic-device-shell__close': 'is-hover' } }],
            ]],
            ['Connection pill', 'connection-status-row', 'plate', [
                ['ok', 'air-alarm', 'normal', 'connection-status-row', { width: 'auto' }],
                ['info', 'apc', 'nominal', 'connection-status-row', { width: 'auto' }],
                ['warning', 'mixer', 'stopped', 'connection-status-row', { width: 'auto' }],
            ]],
            ['Identity block', 'device-identity-block', 'plate', [
                ['title and subtitle', 'apc', 'nominal', 'device-identity-block', { width: 300 }],
                ['with metadata', 'machine-shell', 'parts', 'device-identity-block', { width: 420 }],
            ]],
        ]],
        ['Status', [
            ['Status chip', 'glanceable-status-chip', 'plate', [
                ['ok', 'air-alarm', 'normal', 'glanceable-status-chip', { width: 520 }],
                ['info', 'vent', 'pressurize', 'glanceable-status-chip', { width: 520 }],
                ['warning', 'air-alarm', 'warning', 'glanceable-status-chip', { width: 520 }],
                ['danger', 'air-alarm', 'danger', 'glanceable-status-chip', { width: 520 }],
                ['neutral', 'filter', 'idle', 'glanceable-status-chip', { width: 520 }],
            ]],
            ['Status badge', 'status-badge', 'plate', [
                ['ok', 'health-scanner', 'healthy', 'status-badge', { width: 'auto' }],
                ['danger', 'health-scanner', 'injured', 'status-badge', { width: 'auto' }],
            ]],
            ['Access badge', 'diegetic-badge', 'section', [['authorized', 'apc', 'nominal', 'diegetic-badge', { width: 'auto' }]]],
        ]],
        ['Containers', [
            ['Panel section', 'panel-section', 'plate', [
                ['ID strip', 'air-alarm', 'normal', 'panel-section #id-reader-section', {}],
                ['title and body', 'apc', 'nominal', 'panel-section', {}],
                ['title with a readout', 'meter', 'nominal', 'panel-section #composition-section', { width: 390 }],
            ]],
            ['Action log', 'action-log', 'plate', [['entries', 'id-console', 'editing-patched', 'action-log', { width: 420 }]]],
        ]],
        ['Controls', [
            ['Button', 'steel-button', 'section', [
                ['rest', 'air-alarm', 'normal', 'steel-button atmos-id-reader-row__button', {}],
                ['hovered', 'air-alarm', 'normal', 'steel-button atmos-id-reader-row__button', hover('.steel-button__control')],
                ['disabled', 'apc', 'scanning', 'steel-button access-gate-panel__button', {}],
                ['main action', 'apc', 'locked', 'steel-button steel-button--blue', {}],
                ['danger', 'apc', 'denied', 'steel-button steel-button--danger', {}],
                ['compact', 'meter', 'nominal', 'steel-button gas-meter-line-switch', { width: 'auto' }],
            ]],
            ['Preset mode', 'preset-mode-button', 'section', [
                ['rest', 'air-alarm', 'normal', 'preset-mode-button', { not: 'preset-mode-button--active', width: 240 }],
                ['hovered', 'air-alarm', 'normal', 'preset-mode-button', { not: 'preset-mode-button--active', width: 240, add: { '.preset-mode-button__control': 'is-hover' } }],
                ['running', 'air-alarm', 'normal', 'preset-mode-button preset-mode-button--active', { width: 240 }],
                ['panic running', 'air-alarm', 'normal', 'preset-mode-button', { not: 'preset-mode-button--active', width: 240, add: { '.preset-mode-button__control': 'preset-mode-button__control--active' } }],
            ]],
            ['Switch', 'toggle-switch', 'section', [
                ['on', 'vent', 'pressurize', 'toggle-switch toggle-switch--on', { width: 'auto' }],
                ['off', 'smes', 'fault', 'toggle-switch', { not: 'toggle-switch--on', width: 'auto' }],
                ['locked', 'filter', 'locked', 'toggle-switch toggle-switch--locked', { width: 'auto' }],
                ['with a name', 'smes', 'nominal', 'toggle-switch toggle-switch--horizontal', { width: 'auto' }],
            ]],
            ['Filter switch', 'compact-filter-toggle', 'section', [
                ['on', 'scrubber', 'filtering', 'compact-filter-toggle compact-filter-toggle--on', { width: 'auto' }],
                ['locked', 'scrubber', 'locked', 'compact-filter-toggle compact-filter-toggle--locked', { width: 'auto' }],
            ]],
            ['Gas filter row', 'gas-filter-row', 'section', [
                ['off', 'filter', 'filtering', 'gas-filter-row', { not: 'gas-filter-row--on' }],
                ['on', 'filter', 'filtering', 'gas-filter-row gas-filter-row--on', {}],
                ['locked', 'filter', 'locked', 'gas-filter-row gas-filter-row--on', {}],
            ]],
            ['Toggle pill', 'toggle-pill', 'section', [
                ['off', 'id-console', 'editing-patched', 'toggle-pill', { not: 'toggle-pill--on' }],
                ['on', 'id-console', 'editing-patched', 'toggle-pill toggle-pill--on', {}],
            ]],
            ['Stepper', 'numeric-stepper', 'section', [
                ['with a name', 'air-alarm', 'device', 'numeric-stepper', { width: 'auto' }],
                ['locked', 'filter', 'locked', 'numeric-stepper numeric-stepper--locked', { width: 'auto' }],
            ]],
            ['Rate control', 'rate-control', 'section', [['input', 'smes', 'nominal', 'rate-control', {}]]],
        ]],
        ['Readouts', [
            ['Metric tile', 'readout-metric-tile', 'section', [
                ['pressure', 'air-alarm', 'normal', 'readout-metric-tile', {}],
                ['warning', 'air-alarm', 'warning', 'readout-metric-tile', {}],
            ]],
            ['Power flow', 'power-flow-row', 'section', [['grid to load', 'apc', 'nominal', 'power-flow-row', {}]]],
            ['Battery bar', 'battery-bar', 'section', [
                ['charged', 'apc', 'nominal', 'battery-bar', {}],
                ['critical', 'apc', 'critical', 'battery-bar', {}],
            ]],
            ['Gas bar', 'gas-bar-row', 'section', [['gas share', 'air-alarm', 'normal', 'gas-bar-row', { width: 420 }]]],
            ['Storage cells', 'storage-cell-row', 'section', [
                ['charged', 'smes', 'nominal', 'storage-cell-row', {}],
                ['low', 'smes', 'fault', 'storage-cell-row', {}],
            ]],
            ['Storage power flow', 'smes-power-flow-row', 'section', [['grid, bank, distribution', 'smes', 'nominal', 'smes-power-flow-row', { width: 420 }]]],
            ['Pressure flow', 'pressure-flow-readout', 'section', [
                ['pressurizing', 'vent', 'pressurize', 'pressure-flow-readout', {}],
                ['pumping', 'pump', 'pumping', 'pressure-flow-readout', {}],
            ]],
            ['Gas port card', 'gas-port-card', 'section', [
                ['inlet', 'mixer', 'mixing', 'gas-port-card', { not: 'gas-port-card--raised' }],
                ['outlet', 'filter', 'filtering', 'gas-port-card gas-port-card--raised', {}],
                ['warning', 'filter', 'stalled', 'gas-port-card gas-port-card--warn', {}],
            ]],
            ['Pressure reading', 'gas-meter-pressure', 'section', [
                ['nominal', 'meter', 'nominal', 'gas-meter-pressure', {}],
                ['over', 'meter', 'over', 'gas-meter-pressure', {}],
            ]],
            ['Stat tile', 'gas-meter-stat', 'section', [['temperature', 'meter', 'nominal', 'gas-meter-stat', {}]]],
            ['Composition row', 'gas-composition-row', 'section', [
                ['present', 'meter', 'nominal', 'gas-composition-row', {}],
                ['hazard', 'meter', 'toxic', 'gas-composition-row gas-composition-row--hazard', {}],
                ['absent', 'meter', 'nominal', 'gas-composition-row gas-composition-row--absent', {}],
            ]],
            ['Wound row', 'health-scan-wound', 'section', [['severe, bleeding', 'health-scanner', 'injured', 'health-scan-wound', {}]]],
        ]],
        ['Vitals (drawn from scratch)', [
            ['Blood bag', 'health-scan-monitor', 'section', [
                ['full', () => window.GpWidgets.blood(100, 'ok', 'NONE')],
                ['bleeding', () => window.GpWidgets.blood(46, 'warn', '−150%/MIN')],
                ['critical', () => window.GpWidgets.blood(14, 'danger', '−300%/MIN')],
            ]],
            ['Toxin meter', 'health-scan-monitor', 'section', [
                ['clear', () => window.GpWidgets.toxin(0)],
                ['rising', () => window.GpWidgets.toxin(48)],
                ['critical', () => window.GpWidgets.toxin(92)],
            ]],
            ['Heart monitor', 'health-scan-monitor', 'section', [
                ['steady', () => window.GpWidgets.heart('STEADY', 'ok', '100%', 'ok')],
                ['weak', () => window.GpWidgets.heart('WEAK', 'danger', '42%', 'warn')],
                ['flat', () => window.GpWidgets.heart('FLAT', 'danger', '0%', 'danger')],
            ]],
            ['Organ ring', 'health-scan-monitor', 'section', [
                ['working', () => window.GpWidgets.organ('Liver', 'liver', 100, 'ok')],
                ['impaired', () => window.GpWidgets.organ('Heart', 'heartOrgan', 58, 'warn')],
                ['failing', () => window.GpWidgets.organ('Lung L', 'lungs', 30, 'danger')],
            ]],
        ]],
        ['Lists and access', [
            ['Channel row', 'channel-row', 'section', [
                ['on', 'apc', 'nominal', 'channel-row', {}],
                ['off', 'apc', 'critical', 'channel-row channel-row--off', {}],
            ]],
            ['Diagnostics', 'diagnostics-list', 'section', [
                ['clear', 'apc', 'nominal', 'diagnostics-list', {}],
                ['faults', 'apc', 'critical', 'diagnostics-list', {}],
            ]],
            ['ID gate', 'access-gate-panel', 'plate', [
                ['locked', 'apc', 'locked', 'access-gate-panel', { width: 360 }],
                ['reading', 'apc', 'scanning', 'access-gate-panel', { width: 360 }],
                ['denied', 'apc', 'denied', 'access-gate-panel', { width: 360 }],
            ]],
            ['Access strip', 'access-strip', 'section', [['open', 'apc', 'nominal', 'access-strip', {}]]],
            ['ID reader', 'atmos-id-reader-row', 'section', [
                ['confirmed', 'air-alarm', 'normal', 'atmos-id-reader-row', { width: 520 }],
                ['locked', 'filter', 'locked', 'atmos-id-reader-row', { width: 520 }],
            ]],
            ['Connected device', 'connected-device-row', 'section', [
                ['rest', 'air-alarm', 'normal', 'connected-device-row', { width: 420 }],
                ['hovered', 'air-alarm', 'normal', 'connected-device-row', { width: 420, add: { '': 'is-hover' } }],
                ['picked', 'air-alarm', 'device', 'connected-device-row connected-device-row--selected', { width: 420 }],
            ]],
            ['Device detail', 'air-alarm-device-detail', 'section', [['vent', 'air-alarm', 'device', 'air-alarm-device-detail', { width: 520 }]]],
        ]],
        ['Shop and uplink', [
            ['Product card', 'product-card', 'section', [
                ['rest', 'vending', 'stocked', 'product-card', {}],
                ['hovered', 'vending', 'stocked', 'product-card', hover()],
                ['out of stock', 'vending', 'stocked', 'product-card product-card--out-of-stock', {}],
                ['locked', 'vending', 'stocked', 'product-card product-card--locked', {}],
                ['vending', 'vending', 'dispensing', 'product-card product-card--vending', {}],
            ]],
            ['Dispense tray', 'dispense-tray', 'plate', [
                ['empty', 'vending', 'stocked', 'dispense-tray', { width: 420 }],
                ['with an item', 'vending', 'dispensing', 'dispense-tray', { width: 420 }],
            ]],
            ['Uplink tab', 'uplink__tab', 'plate', [
                ['picked', 'uplink', 'shop', 'uplink__tab uplink__tab--active', { width: 'auto' }],
                ['rest', 'uplink', 'shop', 'uplink__tab', { not: 'uplink__tab--active', width: 'auto' }],
            ]],
            ['Uplink row', 'uplink__row', 'section', [
                ['rest', 'uplink', 'shop', 'uplink__row', { not: 'uplink__row--head', width: 420 }],
                ['picked', 'uplink', 'selected', 'uplink__row uplink__row--selected', { width: 420 }],
                ['unaffordable', 'uplink', 'broke', 'uplink__row uplink__row--dim', { width: 420 }],
            ]],
            ['Uplink banner', 'uplink__banner', 'plate', [['refused', 'uplink', 'broke', 'uplink__banner', { width: 520 }]]],
        ]],
        ['HUD slots', [
            ['Inventory slot', 'inventory-slot', 'world', [
                ['item', 'hands-strip', 'items', 'inventory-slot', { width: 'auto' }],
                ['empty', 'equipment', 'open', 'inventory-slot', { nth: 2, width: 'auto' }],
                ['hovered', 'equipment', 'hover', 'inventory-slot', { width: 'auto' }],
                ['active hand', 'hands-strip', 'items', 'inventory-slot inventory-slot--active-hand', { width: 'auto' }],
                ['pending', 'hands-strip', 'right-pending', 'inventory-slot inventory-slot--pending', { width: 'auto' }],
                ['reserved', 'hands-strip', 'reserved', 'inventory-slot inventory-slot--reserved', { width: 'auto' }],
            ]],
            ['Search slot', 'inventory-slot', 'plate', [
                ['unknown', 'examine-window', 'searching', 'inventory-slot inventory-slot--unknown', { width: 'auto' }],
                ['being taken', 'examine-window', 'taking', 'inventory-slot inventory-slot--taking', { width: 'auto' }],
            ]],
            ['Storage slot', 'storage-slot', 'plate', [
                ['item', 'storage', 'backpack', 'storage-slot', { not: 'storage-slot--empty', width: 'auto' }],
                ['empty', 'storage', 'backpack', 'storage-slot storage-slot--empty', { width: 'auto' }],
                ['drop target', 'storage', 'drag', 'storage-slot inventory-slot--valid-drop', { width: 'auto' }],
            ]],
            ['Equipment toggle', 'equipment-grid__toggle', 'world', [
                ['closed', 'equipment', 'collapsed', 'equipment-grid__toggle', {}],
                ['hovered', 'equipment', 'collapsed', 'equipment-grid__toggle', hover()],
                ['open', 'equipment', 'open', 'equipment-grid__toggle equipment-grid__toggle--open', {}],
            ]],
        ]],
        ['HUD chips', [
            ['Name tooltip', 'inventory-slot__label', 'world', [
                ['slot', 'equipment', 'hover', 'inventory-slot__label', { width: 'auto', show: true }],
                ['alert', 'alerts', 'critical', 'alert-chip__label', { width: 'auto' }],
            ]],
            ['Alert chip', 'alert-chip', 'world', [
                ['warning', 'alerts', 'warning', 'alert-chip', { width: 'auto' }],
                ['critical', 'alerts', 'critical', 'alert-chip alert-chip--critical', { width: 'auto' }],
            ]],
            ['Intent', 'intent-toggle', 'world', [
                ['help', 'intent', 'help', 'intent-toggle', { width: 'auto' }],
                ['harm', 'intent', 'harm', 'intent-toggle', { width: 'auto' }],
            ]],
            ['Notice', 'main-hud-notice', 'world', [['refusal', 'hud-notice', 'default', 'main-hud-notice', { width: 'auto' }]]],
            ['Zone reticle', 'zone-target-reticle', 'world', [
                ['harm', 'reticle', 'hostile', 'zone-target-reticle', { height: 64 }],
                ['harm, gun', 'reticle', 'aim', 'zone-target-reticle', { height: 64 }],
                ['treating', 'reticle', 'idle', 'zone-target-reticle', { height: 24 }],
                ['in range', 'reticle', 'valid', 'zone-target-reticle', { height: 24 }],
                ['zone name', 'reticle', 'valid', 'zone-target-label', { width: 'auto' }],
            ]],
        ]],
        ['Window parts', [
            ['Window header', 'machine-window__header', 'plate', [['title and close', 'examine-window', 'searching', 'machine-window__header', {}]]],
            ['Storage header', 'storage-panel__header', 'plate', [
                ['icon, name, weight, close', 'storage', 'from-slots', 'storage-panel__header', {}],
                ['weight hovered', 'storage', 'weight', 'storage-panel__header', {}],
            ]],
            ['Examine card', 'examine-detail-text', 'world', [
                ['hover name', 'examine-hover', 'name', 'examine-hover-name', { width: 'auto' }],
                ['detail', 'examine-hover', 'detail', 'examine-detail-text', {}],
            ]],
        ]],
        ['Overlays', [
            ['Radial menu', 'radial-interaction-menu', 'world', [
                ['at rest', 'radial', 'open', 'gr-menu', {}],
                ['pointing', 'radial', 'open', 'gr-menu', { point: 0 }],
            ]],
            ['Armed reticle', 'armed-interaction-reticle', 'world', [
                ['valid', 'armed', 'valid', 'armed-interaction-reticle', { height: 26 }],
                ['invalid', 'armed', 'invalid', 'armed-interaction-reticle', { height: 26 }],
                ['can’t tag', 'armed', 'invalid', 'armed-interaction-cant', { width: 'auto' }],
                ['hint', 'armed', 'valid', 'armed-interaction-chip', { width: 'auto' }],
            ]],
            ['Speech chip', 'comms-subtitle', 'world', [
                ['speak', 'speech', 'chips', 'comms-subtitle comms-subtitle--speak', { width: 'auto' }],
                ['aged', 'speech', 'chips', 'comms-subtitle comms-subtitle--aged', { width: 'auto' }],
                ['shout', 'speech', 'chips', 'comms-subtitle comms-subtitle--shout', { width: 'auto' }],
                ['whisper', 'speech', 'chips', 'comms-subtitle comms-subtitle--whisper', { width: 'auto' }],
                ['muffled', 'speech', 'chips', 'comms-subtitle comms-subtitle--muffled', { width: 'auto' }],
                ['action', 'speech', 'chips', 'comms-subtitle comms-subtitle--action', { width: 'auto' }],
                ['typing', 'speech', 'typing', 'comms-subtitle--typing', { width: 'auto' }],
                ['typing, paused', 'speech', 'typing-paused', 'comms-subtitle--typing', { width: 'auto' }],
                ['typing, radio', 'speech', 'typing-radio', 'comms-subtitle--typing', { width: 'auto' }],
                ['more talking', 'speech', 'chips', 'comms-overflow-chip', { width: 'auto' }],
                ['composing', 'speech', 'compose', 'comms-draft', { width: 'auto' }],
            ]],
            ['Radio and announcement', 'comms-feed__radio-card', 'world', [
                ['radio card', 'comms-feed', 'full', 'comms-feed__radio-card', { width: 380 }],
                ['announcement', 'comms-feed', 'full', 'comms-feed__announce', {}],
            ]],
        ]],
        ['Round end', [
            ['Result and facts', 'round-end__result', 'plate', [
                ['result', 'round-end', 'panel', 'round-end__result', { width: 520 }],
                ['facts', 'round-end', 'panel', 'round-end__facts', {}],
            ]],
            ['Objective', 'round-end__objective', 'plate', [
                ['met', 'round-end', 'panel', 'round-end__objective', { width: 420 }],
                ['failed', 'round-end', 'panel', 'round-end__objective', { nth: 3, width: 420 }],
            ]],
            ['Crew row', 'round-end__row', 'plate', [
                ['you', 'round-end', 'panel', 'round-end__row round-end__row--you', { width: 520 }],
                ['crew', 'round-end', 'panel', 'round-end__row', { not: 'round-end__row--half round-end__row--you', width: 520 }],
                ['operative', 'round-end', 'panel', 'round-end__row round-end__row--half', { width: 260 }],
            ]],
            ['Tags', 'round-end__destroyed', 'plate', [
                ['destroyed', 'round-end', 'panel', 'round-end__destroyed', { width: 'auto' }],
                ['paused', 'round-end', 'held', 'round-end__paused', { width: 'auto' }],
                ['you', 'round-end', 'panel', 'round-end__you', { width: 'auto' }],
                ['key', 'round-end', 'panel', 'round-end__key', { width: 'auto' }],
            ]],
            ['Collapsed banner', 'round-end__banner', 'world', [['bar', 'round-end', 'collapsed', 'round-end__banner', {}]]],
        ]],
        ['Dialog', [
            ['Dialog button', 'bug-report__button', 'plate', [
                ['rest', 'bug-report', 'saved', 'bug-report__button bug-report__button--first', { width: 'auto' }],
                ['hovered', 'bug-report', 'saved', 'bug-report__button bug-report__button--first', { width: 'auto', add: { '': 'is-hover' } }],
                ['main action', 'bug-report', 'map-editor', 'bug-report__button bug-report__button--accent', { width: 'auto' }],
                ['disabled', 'bug-report', 'in-round', 'bug-report__button bug-report__button--accent', { width: 'auto' }],
                ['picked severity', 'bug-report', 'map-editor', 'bug-report__button bug-report__button--amber', {}],
                ['link out', 'bug-report', 'saved', 'bug-report__button bug-report__button--blue', { width: 'auto' }],
            ]],
            ['Text field', 'bug-report__input', 'plate', [
                ['one line', 'bug-report', 'map-editor', 'bug-report__input', { width: 420 }],
                ['several lines', 'bug-report', 'in-round', 'bug-report__input bug-report__details', { width: 420 }],
            ]],
            ['Checkbox', 'bug-report__toggle', 'plate', [
                ['clear', 'bug-report', 'in-round', 'bug-report__toggle', { width: 420 }],
                ['ticked', 'bug-report', 'map-editor', 'bug-report__toggle u-checked', {}],
            ]],
            ['Badge', 'bug-report__badge', 'plate', [
                ['context', 'bug-report', 'in-round', 'bug-report__badge', { width: 'auto' }],
                ['saved', 'bug-report', 'saved', 'bug-report__badge bug-report__badge--saved', { width: 'auto' }],
            ]],
            ['Attachment and notes', 'bug-report__attachment', 'plate', [
                ['screenshot', 'bug-report', 'in-round', 'bug-report__attachment', { width: 520 }],
                ['rate limit', 'bug-report', 'rate-limited', 'bug-report__warning', { width: 420 }],
                ['sent', 'bug-report', 'success-toast', 'bug-report__toast', { width: 'auto' }],
            ]],
        ]],
    ];

    // Shared containers and colours: [token, what it fills].
    const slug = text => text.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '');

    // The surfaces whose dumped trees carry a class.
    function kitUses(cls) {
        const has = n => (n.c || []).some(c => c.split(/\s+/).includes(cls)) || (n.k || []).some(has);
        return GAMEPLAY_SURFACES.filter(s => (GP_TREES[s.id] || []).some(st => (st.roots || []).some(has)));
    }

    function buildKit() {
        const host = $('#kit-body');
        if (!host || !window.GpRender) return;
        const index = $('#kit-index');
        const group = name => {
            const box = h('div', 'kit-group');
            box.id = 'kit-' + slug(name);
            box.append(h('h3', '', { text: name }));
            const b = h('button', 'chip-btn', { text: name });
            b.type = 'button';
            // A hash would switch tabs, so the index scrolls.
            b.addEventListener('click', () => box.scrollIntoView({ block: 'start', behavior: 'smooth' }));
            index.append(b);
            host.append(box);
            return box;
        };
        KIT.forEach(([groupName, items]) => {
            const box = group(groupName);
            items.forEach(([name, cls, on, variants]) => {
                const item = h('div', 'kit-item');
                const head = h('div', 'kit-item__head', { text: name });
                head.append(h('code', '', { text: '.' + cls }));
                const screens = kitUses(cls);
                if (screens.length) {
                    const uses = h('details', 'kit-item__uses');
                    uses.append(h('summary', '', { text: `on ${screens.length} ${screens.length === 1 ? 'screen' : 'screens'}` }));
                    screens.forEach(s => uses.append(gpLink('#gameplay/' + s.id, s.name)));
                    head.append(uses);
                }
                const row = h('div', 'kit-variants');
                // A function builds a drawn part from plain values; the rest copy an element from a surface.
                variants.forEach(([caption, surface, state, find, options]) => {
                    const v = h('figure', 'kit-variant');
                    const stage = h('div', 'kit-stage kit-on--' + on);
                    const canvas = h('div', 'ui gp kit-canvas');
                    stage.append(canvas);
                    v.append(stage, h('figcaption', '', { text: caption }));
                    row.append(v);
                    // `u-checked` is the renderer's class for a ticked toggle, so it is found like any other.
                    if (typeof surface === 'function') canvas.append(surface());
                    else if (!window.GpRender.element(canvas, surface, state, find, options)) {
                        v.classList.add('kit-variant--missing');
                        console.error(`kit: no ${find} in ${surface}/${state}`);
                    }
                });
                item.append(head, row);
                box.append(item);
            });
        });

        window.GpRender.release();
        const section = $('#kit');
        $('.kit-zoom', section).prepend(replayChip(() => $$('.kit-canvas', section)));
        $$('[data-kit-zoom]', section).forEach(b => b.addEventListener('click', () => {
            section.style.setProperty('--kit-zoom', b.dataset.kitZoom);
            $$('[data-kit-zoom]', section).forEach(o => o.classList.toggle('is-on', o === b));
        }));
    }

    // ══════════════════════════════════════════════════════════════════════
    // Pages + boot
    // ══════════════════════════════════════════════════════════════════════
    // Each section of main is a page, named by the hash. A hash can also name a part of one (#storage is on the
    // inventory page), a screen (#gameplay/apc), a change (#pending/speech) or a lobby state (#lobby/chat). With no hash
    // the last page comes back. Without this script the page stays one long list.
    const LAZY = { pending: ['changes to review', buildPending], kit: ['kit', buildKit] };

    function wirePages(step) {
        const nav = $('.nav');
        const links = $$('.nav__list a');
        const sections = $$('main > section');
        let current = '';

        function show(hash, how) {
            let [id, ...rest] = String(hash || '').split('/');
            const sub = decodeURIComponent(rest.join('/'));
            const el = id ? document.getElementById(id) : null;
            const home = el && el.closest('main > section');
            const page = home || $('#overview');
            if (!home) id = page.id;
            const part = home && el !== page ? el : null;
            const full = id + (sub && home ? '/' + sub : '');
            store.set('tab', full);
            if (how === 'push' && location.hash !== '#' + full) history.pushState(null, '', '#' + full);
            const moved = full !== current;
            current = full;

            sections.forEach(s => s.classList.toggle('is-active', s === page));
            if (LAZY[page.id]) {
                const [name, build] = LAZY[page.id];
                delete LAZY[page.id];
                step(name, build);
            }
            if (page.id === 'gameplay') gpShow(sub);
            if (page.id === 'lobby' && moved && LB_STATES[sub]) lbState(sub);
            if (part) for (let d = part.closest('details'); d; d = d.parentElement.closest('details')) d.open = true;
            let target = part;
            if (page.id === 'pending' && sub) {
                target = document.getElementById('pend-' + sub);
                if (target) { target.open = true; target._fill(); }
            }

            const here = '#' + (page.id === 'gameplay' && gp.current !== 'overview' ? 'gameplay/' + gp.current : page.id);
            let on = null;
            links.forEach(a => {
                if (a.getAttribute('href') === here) { on = a; a.setAttribute('aria-current', 'page'); } else a.removeAttribute('aria-current');
            });
            if (on) {
                const group = on.closest('details');
                if (group) group.open = true;
                // The page wears its group's hue, and its icon beside the title.
                const box = on.closest('.nav__group');
                page.style.setProperty('--hue', box.style.getPropertyValue('--hue'));
                const head = $$('.page-head', page).find(x => x.getClientRects().length);
                if (head && !$('.page-head__icon', head)) {
                    const tile = h('span', 'page-head__icon');
                    tile.append($('.hue-icon', on).cloneNode(true));
                    head.prepend(tile);
                }
                const list = $('.nav__list');
                const r = on.getBoundingClientRect();
                const b = list.getBoundingClientRect();
                if (r.top < b.top || r.bottom > b.bottom) list.scrollTop += r.top - b.top - b.height / 3;
            }
            const name = on ? ($('span', on) || on).textContent : ($('h2', page) || {}).textContent || '';
            $('#topbar-name').textContent = name;
            document.title = name + ' · SS3D UI Bible';
            pager(on);
            toggleNav(false);
            reanchor();
            if (moved || how) window.scrollTo({ top: target ? target.getBoundingClientRect().top + window.scrollY - $('.topbar').offsetHeight - 12 : 0, behavior: 'instant' });
        }

        // Previous and next, in the sidebar's order.
        function pager(on) {
            const i = links.indexOf(on);
            const link = (a, cls, dir) => {
                if (!a) return '';
                const l = h('a', cls);
                l.href = a.getAttribute('href');
                l.style.setProperty('--hue', a.closest('.nav__group').style.getPropertyValue('--hue'));
                const to = h('b');
                to.append($('.hue-icon', a).cloneNode(true), ($('span', a) || a).textContent);
                l.append(h('span', '', { text: dir }), to);
                return l;
            };
            $('#pager').replaceChildren(...(i < 0 ? [] : [link(links[i - 1], '', 'previous'), link(links[i + 1], 'pager__next', 'next')]));
        }

        // The sidebar is a drawer in a narrow window.
        const toggle = $('[data-nav-toggle]');
        function toggleNav(open) {
            nav.classList.toggle('is-open', open);
            toggle.setAttribute('aria-expanded', open);
        }
        toggle.addEventListener('click', () => toggleNav(!nav.classList.contains('is-open')));
        document.addEventListener('click', e => { if (!e.target.closest('.nav, .topbar')) toggleNav(false); });

        // Find: filters the links, and Enter opens the first.
        const find = $('.nav__search');
        const groups = $$('.nav__group', nav);
        let before = null; // which groups were open when the search began
        find.addEventListener('input', () => {
            const words = find.value.trim().toLowerCase().split(/\s+/).filter(Boolean);
            if (words.length && !before) before = groups.map(g => g.open);
            links.forEach(a => {
                const text = (a.textContent + ' ' + (a.dataset.find || '')).toLowerCase();
                a.hidden = !words.every(w => text.includes(w));
            });
            groups.forEach((g, i) => {
                g.hidden = !$$('a', g).some(a => !a.hidden);
                if (g.tagName === 'DETAILS' && before) g.open = words.length ? true : before[i];
            });
            if (!words.length) before = null;
            $('.nav__none').hidden = links.some(a => !a.hidden);
        });
        find.addEventListener('keydown', e => {
            const clear = () => { find.value = ''; find.dispatchEvent(new Event('input')); };
            if (e.key === 'Escape') { clear(); find.blur(); }
            if (e.key !== 'Enter' || !find.value.trim()) return;
            const first = links.find(a => !a.hidden);
            if (!first) return;
            clear();
            show(first.getAttribute('href').slice(1), 'push');
        });
        document.addEventListener('keydown', e => {
            if (e.key !== '/' || e.ctrlKey || e.metaKey || e.altKey || e.target.closest('input, textarea, select')) return;
            e.preventDefault();
            if ($('.topbar').offsetHeight) toggleNav(true);
            find.focus();
        });

        // Links inside the page go through show, so nothing jumps under the pointer.
        document.addEventListener('click', e => {
            const a = e.target.closest('a[href^="#"]');
            if (!a || e.button || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
            e.preventDefault();
            show(a.getAttribute('href').slice(1), 'push');
        });
        window.addEventListener('popstate', () => show(location.hash.slice(1)));
        window.addEventListener('hashchange', () => show(location.hash.slice(1)));
        // What was folded had no size: lay it out when it opens.
        document.addEventListener('toggle', e => { if (e.target.open && e.target.matches('.fold')) reanchor(); }, true);

        $('#nav-foot').append(motionChip());
        document.documentElement.dataset.tabbed = '';
        show(location.hash.slice(1) || store.get('tab'), 'boot');
    }

    function boot() {
        if (location.protocol === 'file:') {
            $('#file-banner').classList.add('is-shown');
            $('#file-banner a').href += location.hash; // the same tab, served
        }
        const errBanner = $('#boot-error');
        $('[data-reset-storage]', errBanner).addEventListener('click', () => {
            Object.keys(localStorage).filter(k => k.startsWith('ss3d-ui-bible:')).forEach(k => localStorage.removeItem(k));
            location.reload();
        });
        // Each step runs on its own: one that throws is reported in the banner, and the rest still start.
        const step = (name, fn) => {
            try {
                fn();
            } catch (e) {
                console.error(e);
                errBanner.classList.add('is-shown');
                $('[data-errors]', errBanner).textContent += `${name}: ${e.message}\n`;
            }
        };

        step('states', buildStates);
        step('storage panels', () => $$('[data-storage]').forEach(buildStorage));
        step('equipment grid', () => $$('[data-build="equipment"]').forEach(buildEquipment));
        step('search sheet', () => $$('[data-build="paperdoll"]').forEach(buildPaperdoll));
        step('pile picker', () => $$('[data-build="pile"]').forEach(buildPile));
        step('radial', () => $$('[data-build="radial"]').forEach(buildRadial));
        step('held item menu', () => $$('[data-build="held"]').forEach(buildHeld));
        step('vitals', () => $$('[data-build="vitals"]').forEach(buildVitals));
        step('map editor', () => {
            $$('[data-build="camera-dial"]').forEach(buildCameraDial);
            buildMapEditor();
        });
        step('main menu', buildMainMenu);
        step('lobby', buildLobby);
        step('charwin', buildCharwin);
        step('gameplay', buildGameplay);
        step('motion', () => setMotion(store.get('motion') !== 'off'));
        step('bubble font', () => applyBubbleFont(store.get('bubble-font') || BUBBLE_FONTS[0].id));
        step('review count', pendSync);
        step('slots', expandSlots);
        step('icons', () => $$('[data-icon]').forEach(el => setIcon(el, el.dataset.icon)));
        step('hair styles', buildStyles);

        step('swatches', buildSwatches);
        step('sizes', buildSizes);
        step('icon list', buildIcons);

        step('forced states', addForcedStates);

        step('specimen tools', wireSpecs);
        step('reference compare', wireCompare);
        step('stages', wireStages);
        step('hands', wireHands);
        step('held menus', wireHeldMenus);
        step('menus', wireMenus);
        step('sliders', wireSliders);
        step('colour picker', wireColorPicker);
        step('containers', () => anchorRoots().forEach(wireContainers));
        step('pages', () => wirePages(step));

        const nameField = $('#cs-canvas [data-bind="name"]');
        if (nameField) nameField.addEventListener('input', updateCode);

        // Once a frame while the window is being dragged.
        let queued = 0;
        window.addEventListener('resize', () => {
            cancelAnimationFrame(queued);
            queued = requestAnimationFrame(reanchor);
        });
        if (document.fonts && document.fonts.ready) document.fonts.ready.then(reanchor);
    }

    boot();
})();

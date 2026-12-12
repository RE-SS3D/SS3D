/*
 * SS3D UI bible: draws a gameplay surface's state from its dumped UI Toolkit tree (gameplay/trees.js).
 *
 * Every dumped element becomes a div with the element's classes, `u-<Type>`, and `uss-<Sheet>` where the game attaches
 * a stylesheet, so shipped.css (the converted layout), skin.css (the redraw's look) and layout.css (its spacing and
 * alignment) reach it as USS does. The dump's resolved flex, margin, padding and font size go inline; colours never
 * do, except the ones C# sets (as variables the skin can override). Labels take the new fonts' line boxes. Then
 * dress.js adds the redraw's wording, icons, categories and drawn-from-scratch parts. Nothing here ports: the port
 * keeps the shipped tree, makes dress.js's changes in UXML and C#, and copies the stylesheets into the USS.
 */
window.GpRender = (() => {
    'use strict';

    const REPO = '../../../../';
    const url = src => (src.startsWith('Assets/') ? REPO + encodeURI(src) : src);

    const div = cls => {
        const e = document.createElement('div');
        if (cls) e.className = cls;
        return e;
    };

    const ALIGN = { Auto: 'auto', FlexStart: 'flex-start', Center: 'center', FlexEnd: 'flex-end', Stretch: 'stretch' };
    const JUSTIFY = {
        FlexStart: 'flex-start', Center: 'center', FlexEnd: 'flex-end',
        SpaceBetween: 'space-between', SpaceAround: 'space-around', SpaceEvenly: 'space-evenly',
    };
    const DIRECTION = { Column: 'column', ColumnReverse: 'column-reverse', Row: 'row', RowReverse: 'row-reverse' };
    // UI Toolkit keeps a label's line breaks and spaces whether or not it wraps.
    const WHITESPACE = { Normal: 'pre-wrap', NoWrap: 'pre', PreWrap: 'pre-wrap', Pre: 'pre' };

    // The shipped fonts by role; skin.css picks the new face and size factor for each (data-font).
    function fontRole(name) {
        const n = (name || '').toLowerCase();
        if (n.includes('gurajada')) return 'titling';
        if (n.includes('spessman')) return 'terminal';
        if (n.includes('roundendarcade') || n.includes('odeto')) return 'arcade';
        if (n.includes('squaredeal')) return 'display';
        return 'body';
    }

    // UI Toolkit rich text: colour, bold, italic, strike, underline, size.
    function richText(el, text, plain) {
        if (plain) { el.textContent = text; return; }
        const stack = [el];
        const re = /<(\/?)(color|b|i|s|u|size|mark|alpha)(?:=([^>]*))?>/gi;
        let at = 0;
        let m;
        const push = s => { if (s) stack[stack.length - 1].append(document.createTextNode(s)); };
        while ((m = re.exec(text))) {
            push(text.slice(at, m.index));
            at = re.lastIndex;
            const [, close, tag, value] = m;
            if (close) { if (stack.length > 1) stack.pop(); continue; }
            const span = document.createElement('span');
            const t = tag.toLowerCase();
            if (t === 'color') {
                span.className = 'gp-rich';
                span.dataset.rich = (value || '').replace(/["']/g, '').toLowerCase();
                span.style.setProperty('--gp-rich', (value || '').replace(/["']/g, ''));
            } else if (t === 'b') span.style.fontWeight = 'bold';
            else if (t === 'i') span.style.fontStyle = 'italic';
            else if (t === 's') span.style.textDecoration = 'line-through';
            else if (t === 'u') span.style.textDecoration = 'underline';
            else if (t === 'size' && value) span.style.fontSize = /%$/.test(value) ? value : parseFloat(value) + 'px';
            stack[stack.length - 1].append(span);
            stack.push(span);
        }
        push(text.slice(at));
    }

    const px4 = v => (v ? v.map(x => x + 'px').join(' ') : '0');

    function resolved(el, s) {
        const st = el.style;
        st.display = 'flex'; // hidden elements aren't dumped; a USS `display: none` C# overrode must not hide it here
        st.flexDirection = DIRECTION[s.fd] || 'column';
        st.flexGrow = s.fg || 0;
        st.flexShrink = s.fs != null ? s.fs : 1;
        if (s.fw) st.flexWrap = s.fw === 'Wrap' ? 'wrap' : s.fw === 'WrapReverse' ? 'wrap-reverse' : 'nowrap';
        st.alignItems = ALIGN[s.ai] || 'stretch';
        if (s.as) st.alignSelf = ALIGN[s.as];
        st.justifyContent = JUSTIFY[s.jc] || 'flex-start';
        if (s.abs) st.position = 'absolute';
        st.margin = px4(s.m);
        st.padding = px4(s.p);
        if (s.hidden) st.visibility = 'hidden';
        if (s.op != null) st.opacity = s.op;
        if (s.tr) st.translate = `${s.tr[0]}px ${s.tr[1]}px`;
        if (s.size) st.setProperty('--gp-fs', s.size + 'px');
    }

    // Styles C# set on the element. Sizes and places apply as they are; colours become variables the skin may override.
    const INLINE = {
        width: 'width', height: 'height', minWidth: 'min-width', minHeight: 'min-height', maxWidth: 'max-width',
        maxHeight: 'max-height', left: 'left', top: 'top', right: 'right', bottom: 'bottom', translate: 'translate',
        rotate: 'rotate', scale: 'scale', flexBasis: 'flex-basis', borderTopWidth: 'border-top-width',
        borderRightWidth: 'border-right-width', borderBottomWidth: 'border-bottom-width', borderLeftWidth: 'border-left-width',
    };
    const INLINE_COLOUR = {
        backgroundColor: 'bg', color: 'color', borderTopColor: 'bt', borderRightColor: 'br', borderBottomColor: 'bb',
        borderLeftColor: 'bl', unityBackgroundImageTintColor: 'tint',
    };

    // A state colour C# sets is the shipped palette's: it becomes the shared token for that state. Anything else (gas,
    // department and body tints) is data and draws as it is.
    const TONES = {
        ok: ['127,191,107', '53,160,44', '74,143,92', '191,255,191'],
        warn: ['230,173,83', '238,144,55'],
        danger: ['194,91,91', '185,72,72', '177,61,61', '209,122,122', '255,153,140'],
        'text-dim': ['154,150,144', '153,150,143'],
        'text-faint': ['92,89,84'],
        text: ['232,230,227'],
    };
    function token(colour) {
        const m = /^rgba?\((\d+),\s*(\d+),\s*(\d+)(?:,\s*([\d.]+))?/.exec(colour || '');
        if (!m) return colour;
        const key = `${m[1]},${m[2]},${m[3]}`;
        const tone = Object.keys(TONES).find(t => TONES[t].includes(key));
        if (!tone) return colour;
        const alpha = m[4] != null ? Number(m[4]) : 1;
        return alpha < 1 ? `color-mix(in srgb, var(--ui-${tone}) ${Math.round(alpha * 100)}%, transparent)` : `var(--ui-${tone})`;
    }

    function inline(el, i) {
        Object.entries(i).forEach(([k, v]) => {
            if (INLINE[k]) {
                el.style.setProperty(INLINE[k], String(v));
                if (k === 'translate') el.style.translate = String(v);
            } else if (INLINE_COLOUR[k]) {
                const key = INLINE_COLOUR[k];
                el.dataset['i' + key.charAt(0).toUpperCase() + key.slice(1)] = v;
                el.style.setProperty('--gp-i-' + key, token(v));
            }
        });
    }

    // A sprite: single-colour glyphs draw as a mask over a colour (USS: -unity-background-image-tint-color), so the
    // skin can retint them; renders (item icons, photos, textures) draw as they are.
    function isGlyph(pic) {
        const s = pic.src;
        if (s.startsWith('renders/')) return false;
        if (/\/Icons\/Rendered\//.test(s)) return false;
        return /\.svg$/i.test(s) || /\/Icons\/|\/Interactions\/|\/Chrome\/|\/Harm\//.test(s);
    }

    function picture(pic) {
        const layer = div('u-pic');
        const src = `url("${url(pic.src)}")`;
        const fit = pic.fit === 'contain' ? 'contain' : pic.fit === 'cover' ? 'cover' : '100% 100%';
        layer.dataset.src = pic.src.split('/').pop().replace(/\.\w+$/, '');
        const tint = pic.tint || 'rgba(255,255,255,1)';
        if (isGlyph(pic)) {
            layer.classList.add('u-pic--glyph');
            layer.style.setProperty('--gp-tint', token(tint));
            layer.style.webkitMaskImage = layer.style.maskImage = src;
            layer.style.webkitMaskSize = layer.style.maskSize = fit;
        } else {
            layer.style.backgroundImage = src;
            layer.style.backgroundSize = fit;
            layer.style.backgroundRepeat = 'no-repeat'; // scale-to-fit centres one copy, in a box of any shape
            layer.style.backgroundPosition = 'center';
            const a = /rgba\([^,]+,[^,]+,[^,]+,\s*([\d.]+)\)/.exec(tint);
            if (a && Number(a[1]) < 1) layer.style.opacity = a[1];
        }
        return layer;
    }

    // ── Painter2D elements, redrawn as SVG in the new look ────────────────
    const SVG = 'http://www.w3.org/2000/svg';
    const svg = (tag, attrs, parent) => {
        const e = document.createElementNS(SVG, tag);
        Object.entries(attrs || {}).forEach(([k, v]) => e.setAttribute(k, v));
        if (parent) parent.append(e);
        return e;
    };

    const arcPath = (cx, cy, r, from, to) => {
        const p = a => [cx + r * Math.cos(a * Math.PI / 180), cy + r * Math.sin(a * Math.PI / 180)];
        const [x0, y0] = p(from);
        const [x1, y1] = p(to);
        return `M ${x0} ${y0} A ${r} ${r} 0 ${to - from > 180 ? 1 : 0} 1 ${x1} ${y1}`;
    };

    const PAINTERS = {
        ProgressRingElement(root, w, hh, d) {
            const line = d.p_LineWidth || 4;
            const r = Math.min(w, hh) / 2 - line / 2;
            const progress = d._progress || 0;
            // The state is only in the arc's colour in code: running blue, done green, cancelled red.
            const [, red, green, blue] = (/rgba\((\d+),(\d+),(\d+)/.exec(d._arcColor || '') || [0, 140, 217, 255]).map(Number);
            const state = red > 200 && green < 180 ? 'cancelled' : green > 200 && blue < 180 ? 'done' : 'running';
            root.classList.add('gp-ring--' + state);
            svg('circle', { cx: w / 2, cy: hh / 2, r, class: 'gp-ring__plate' }, root);
            svg('circle', { cx: w / 2, cy: hh / 2, r, class: 'gp-ring__track', 'stroke-width': line }, root);
            // pathLength 100 with one 100-long dash: the motion sheet draws the arc in.
            const attrs = { class: 'gp-ring__arc', 'stroke-width': line, pathLength: 100, 'stroke-dasharray': '100 100' };
            if (progress > 0.999) svg('circle', { cx: w / 2, cy: hh / 2, r, ...attrs }, root);
            else if (progress > 0) svg('path', { d: arcPath(w / 2, hh / 2, r, -90, -90 + 360 * progress), ...attrs }, root);
        },
    };

    // Throw mode draws the flight on a full-screen canvas: the dump carries the points.
    function throwArc(root, w, hh, d) {
        const line = pts => pts.map(p => p.join(',')).join(' ');
        if (d.arc && d.arc.length > 1) svg('polyline', { points: line(d.arc), class: 'gp-throw__arc' }, root);
        if (d.ring && d.ring.length > 2) svg('polygon', { points: line(d.ring), class: 'gp-throw__ring' }, root);
    }

    // A screen the game doesn't have yet (gameplay/new.js) is written as the same kind of tree, with no resolved
    // layout: `free` elements are laid out by the stylesheets (new.css and, for the shared parts, shipped.css), and
    // `icon` elements are the redraw's icons.
    function node(n, root) {
        if (n.icon) {
            const i = window.GpDress.icon(n.icon, (n.c || []).join(' '));
            i.classList.add('gn');
            return i;
        }
        const el = div('u-' + n.t);
        // A name with a space in it is one class in USS (a shipped bug: C# passed two at once, so nothing matches it in
        // game). The redraw draws it as the two classes meant.
        (n.c || []).forEach(c => el.classList.add(...c.split(/\s+/).filter(Boolean)));
        (n.sh || []).forEach(s => el.classList.add('uss-' + s));
        if (n.n) el.dataset.name = n.n;
        if (n.dis) el.classList.add('u-disabled');
        if (n.chk) el.classList.add('u-checked');
        if (n.pseudo && /Hover/.test(n.pseudo)) el.classList.add('is-hover');
        if (n.pseudo && /Focus/.test(n.pseudo)) el.classList.add('is-focus');
        const s = n.s || {};
        if (n.free) {
            el.classList.add('gn');
            Object.entries(n.attr || {}).forEach(([k, v]) => { el.dataset[k] = v; });
            Object.entries(n.vars || {}).forEach(([k, v]) => el.style.setProperty(k, v));
        } else resolved(el, s);
        if (n.i) inline(el, n.i);
        if (root) {
            // A dumped root sits where the game put it: its parents aren't drawn. layout.css re-anchors the roots
            // whose size it changes (`.gp-root`).
            el.classList.add('gp-root');
            Object.assign(el.style, {
                position: 'absolute', margin: '0', left: n.r[0] + 'px', top: n.r[1] + 'px',
                width: n.r[2] + 'px', height: n.r[3] + 'px', right: 'auto', bottom: 'auto', translate: 'none',
            });
        }
        if (n.pic) el.append(picture(n.pic));
        if (n.draw) {
            const kind = n.draw.throw ? 'throw' : n.t;
            const paint = kind === 'throw' ? throwArc : PAINTERS[kind];
            if (paint) {
                const [, , w, hh] = n.r;
                const canvas = svg('svg', { class: 'gp-paint gp-paint--' + kind, width: w, height: hh, viewBox: `0 0 ${w} ${hh}` });
                paint(canvas, w, hh, n.draw);
                el.append(canvas);
            }
        }
        if (n.x != null) {
            el.classList.add('u-text');
            el.dataset.font = n.font || fontRole(s.font);
            const ta = /^(Upper|Middle|Lower)(Left|Center|Right)$/.exec(s.ta || 'UpperLeft') || [0, 'Upper', 'Left'];
            el.dataset.v = ta[1].toLowerCase();
            el.dataset.h = ta[2].toLowerCase();
            el.style.whiteSpace = WHITESPACE[s.ws] || 'pre-wrap';
            const span = document.createElement('span');
            span.className = 'u-text__run' + (s.ell ? ' u-text__run--ellipsis' : '');
            richText(span, n.x, n.plain);
            el.append(span);
        }
        (n.k || []).forEach(k => el.append(node(k, false)));
        if (n.over) el.dataset.over = n.over;
        return el;
    }

    // A dumped hover shows without the mouse: each `:hover` rule of the two gameplay sheets gets an `.is-hover` twin
    // (skin.css itself stays as the port writes it).
    function mirrorHover() {
        [...document.styleSheets].filter(sheet => /\/gameplay\/(shipped|skin|layout|dress|widgets|new)\.css/.test(sheet.href || '')).forEach(sheet => {
            if (sheet.gpHover) return;
            let rules;
            try { rules = sheet.cssRules; } catch (e) { return; } // not loaded yet, or opened from disk
            for (let i = rules.length - 1; i >= 0; i--) {
                const r = rules[i];
                if (r.selectorText && r.selectorText.includes(':hover')) {
                    sheet.insertRule(r.cssText.replace(/:hover/g, '.is-hover'), i + 1);
                }
            }
            sheet.gpHover = true;
        });
    }

    // A dumped scroll offset belongs to the shipped sizes: clamp it to what is laid out now and size the thumb from it.
    // (The game draws these scrollbars bottom-left, a shipped bug; layout.css puts them on the right.)
    function fitScrolls(host) {
        host.querySelectorAll('.unity-scroll-view--vertical').forEach(view => {
            const box = view.querySelector(':scope > .unity-scroll-view__content-and-vertical-scroll-container');
            if (!box) return;
            const viewport = box.querySelector(':scope > .unity-scroll-view__content-viewport');
            const content = viewport && viewport.querySelector(':scope > .unity-scroll-view__content-container');
            const bar = box.querySelector(':scope > .unity-scroller--vertical');
            if (!content) return;
            if (content.dataset.offset == null) {
                content.dataset.offset = -(parseFloat((content.style.translate || '').split(' ')[1]) || 0);
            }
            const room = viewport.clientHeight;
            const size = content.offsetHeight;
            const max = Math.max(0, size - room);
            const offset = Math.min(max, Number(content.dataset.offset));
            content.style.translate = `0px ${-offset}px`;
            if (!bar) return;
            bar.style.visibility = max > 1 ? '' : 'hidden';
            const thumb = bar.querySelector('.unity-base-slider__dragger');
            if (!thumb || max <= 1) return;
            const track = bar.clientHeight;
            const length = Math.max(24, track * room / size);
            Object.assign(thumb.style, { position: 'absolute', height: length + 'px', top: offset / max * (track - length) + 'px', translate: 'none' });
        });
    }

    // The kit shows an element as its surface draws it: the state is drawn once off screen (so wording, icons and the
    // merged rows are applied), then the element is copied, with the elements above it as boxless wrappers.
    const drawn = new Map();

    function offscreen(surface, stateId) {
        const state = (window.GP_TREES[surface] || []).find(s => s.id === stateId);
        if (!state) return null;
        const key = surface + '/' + stateId;
        if (!drawn.has(key)) {
            const canvas = div('ui gp gp-still');
            Object.assign(canvas.style, { position: 'absolute', left: '-20000px', top: '0', width: state.crop[2] + 'px', height: state.crop[3] + 'px' });
            document.body.append(canvas);
            render(canvas, state, { id: surface });
            drawn.set(key, canvas);
        }
        return drawn.get(key);
    }

    function release() {
        drawn.forEach(canvas => canvas.remove());
        drawn.clear();
    }

    // 'a b #c' finds an element with classes a and b named c.
    const selectorOf = names => names.split(' ').filter(Boolean)
        .map(n => (n.startsWith('#') ? `[data-name="${n.slice(1)}"]` : '.' + n)).join('');

    // options: width ('own' as laid out on its surface by default, 'auto', or px), height (px), not, nth,
    // add: { '<css selector>' or '': classes }, rest, show, point (the radial's petal under the pointer).
    function element(host, surface, stateId, classes, options = {}) {
        mirrorHover();
        const canvas = offscreen(surface, stateId);
        if (!canvas) return null;
        const avoid = (options.not || '').split(' ').filter(Boolean);
        const hit = [...canvas.querySelectorAll(selectorOf(classes))]
            .filter(e => !avoid.some(c => e.classList.contains(c)) && !e.closest('.gp-hide'))[options.nth || 0];
        if (!hit) return null;
        const chain = [];
        for (let p = hit.parentElement; p && p !== canvas; p = p.parentElement) chain.unshift(p);
        let parent = host;
        chain.forEach(p => {
            const w = div('gp-anc ' + [...p.classList].filter(c => !/^gp-(frame|origin|anc|root)$/.test(c)).join(' '));
            Object.assign(w.dataset, p.dataset);
            parent.append(w);
            parent = w;
        });
        const width = options.width === undefined ? 'own' : options.width;
        const own = Math.ceil(hit.getBoundingClientRect().width) + 1; // a pixel's slack, so no line wraps anew
        const el = hit.cloneNode(true);
        el.classList.remove('gp-root');
        Object.assign(el.style, {
            position: 'relative', left: 'auto', top: 'auto', right: 'auto', bottom: 'auto', translate: 'none', margin: '0',
            // On its surface it may share a row (`flex: 1 1 0`); alone in the kit's column that would flatten it.
            flexGrow: '0', flexShrink: '0', flexBasis: 'auto',
            width: width === 'auto' ? 'auto' : (width === 'own' ? own : width) + 'px', maxWidth: 'none',
        });
        if (options.height) el.style.height = options.height + 'px';
        // The dump's pointer and tooltips belong to its moment: `rest` drops a hover, `show` draws a hidden tooltip.
        if (options.rest) [el, ...el.querySelectorAll('.is-hover')].forEach(t => t.classList.remove('is-hover'));
        if (options.show) Object.assign(el.style, { visibility: 'visible', opacity: '1' });
        Object.entries(options.add || {}).forEach(([selector, names]) => {
            const targets = selector ? [...el.querySelectorAll(selector)] : [el];
            targets.forEach(t => t.classList.add(...names.split(' ')));
        });
        parent.append(el);
        // A copy loses its listeners: the wheel follows the pointer here too.
        if (el.matches('.gr-menu')) {
            window.GpWidgets.wire(el);
            if (options.point != null) window.GpWidgets.point(el, options.point);
        }
        return el;
    }

    // One state in a stage canvas sized to its crop: the frame's world render behind, then the surface's trees.
    function render(canvas, state, surface) {
        mirrorHover();
        const [cx, cy] = state.crop;
        canvas.dataset.surface = surface.id;
        canvas.dataset.state = state.id;
        const origin = div('gp-origin');
        const frame = div('gp-frame');
        frame.style.left = -cx + 'px';
        frame.style.top = -cy + 'px';
        if (state.world) frame.append(div('gp-world gp-world--' + state.world));
        (state.roots || []).forEach(r => {
            // The root's undrawn parents, as boxless wrappers, so rules like `.main-hud .x` still reach it.
            let parent = frame;
            // The dump lists a root's sheets on the root itself, whichever ancestor the game attaches them to: the
            // outermost wrapper carries them too, so `.main-hud .x` from MainHud.uss still matches.
            (r.anc || []).forEach((classes, i) => {
                const wrap = div('gp-anc ' + classes.join(' '));
                if (i === 0) (r.sh || []).forEach(s => wrap.classList.add('uss-' + s));
                parent.append(wrap);
                parent = wrap;
            });
            parent.append(node(r, true));
        });
        canvas.append(origin, frame);
        window.GpDress.apply(frame);
        fitScrolls(frame);
        if (document.fonts) document.fonts.ready.then(() => fitScrolls(frame));
    }

    return { render, element, release };
})();

/*
 * SS3D UI bible: what a machine shows on its own screen while nobody uses it (SS13's animated `icon_screen` sprites).
 *
 * Each screen is a short loop of whole frames, so the game can play it as a flipbook: one texture sheet and a shader that
 * picks the frame from the time (StationScreen.shader). `draw(ctx, f, live)` paints frame f on a canvas of the screen's own
 * shape (`canvas`); with `live` it leaves out the panels, which is what glows. Flat shapes and
 * made-up letters, as on the supply console (Art/Videos/Consoles).
 *
 * As on the SMES terminal (gameplay/wt.css), what is live glows and what changes lingers. The background fills the glass;
 * what is on it is drawn at SIZE, which leaves the padding. Both and the glow are in the sheet; the afterglow is the
 * shader's, so AFTERGLOW is the same in both.
 */
window.GpScreens = (() => {
    'use strict';

    const SIZE = 0.9; // the contents' share of the glass
    const AFTERGLOW = { frames: 3, strength: 0.7 };

    // Made-up letters on a 4 × 5 grid, one string per row.
    const GLYPHS = [
        ['####', '#..#', '#..#', '#..#', '####'], ['#..#', '#..#', '####', '...#', '...#'], ['####', '....', '####', '#...', '####'],
        ['####', '#...', '#.##', '#..#', '####'], ['#.##', '#..#', '#..#', '#..#', '##.#'], ['####', '...#', '.###', '...#', '####'],
        ['#...', '#...', '####', '#..#', '####'], ['####', '.#..', '.#..', '.#..', '.###'],
    ];
    function word(ctx, ids, x, y, u, colour) {
        ctx.fillStyle = colour;
        ids.forEach((id, n) => GLYPHS[id].forEach((line, r) => [...line].forEach((c, i) => {
            if (c === '#') ctx.fillRect(x + (n * 5 + i) * u, y + r * u, u + 0.5, u + 0.5);
        })));
    }

    function shape(ctx, colour, points) {
        ctx.fillStyle = colour;
        ctx.beginPath();
        points.forEach(([x, y], i) => (i ? ctx.lineTo(x, y) : ctx.moveTo(x, y)));
        ctx.closePath();
        ctx.fill();
    }

    // /tg/'s shuttle screen, redrawn: the shuttle on the left, coloured bars on the right, all on cyan.
    const STARS = [[30, 40, 1], [120, 96, 2], [210, 22, 1], [262, 150, 1], [66, 176, 2], [170, 212, 1], [18, 236, 2], [236, 246, 1]];
    const BARS = [
        ['#5fd35a', [3, 5, 7, 6]], ['#d8433c', [6, 4, 2, 5]], ['#5fd35a', [8, 6, 4, 7]], ['#f2a33a', [2, 4, 5, 3]],
        ['#3d8bff', [5, 7, 6, 3]], ['#d8433c', [3, 2, 4, 6]], ['#f2a33a', [7, 8, 5, 4]], ['#ffe14d', [4, 3, 6, 5]],
    ];
    function shuttle(ctx, f, live) {
        const panel = (colour, ...at) => { ctx.fillStyle = live ? '#000' : colour; ctx.fillRect(...at); };
        // The background runs past the picture's edges, into the padding.
        panel('#38cfe8', -640, -520, 1920, 1560);
        panel('#1f9fbd', 372, -520, 1280, 1560);
        panel('#17829c', 364, -520, 16, 1560);

        // The window: stars pass a shuttle that rocks one step up and down.
        ctx.save();
        ctx.translate(48, 116);
        panel('#0c3f52', 0, 0, 284, 270);
        ctx.beginPath();
        ctx.rect(0, 0, 284, 270);
        ctx.clip();
        STARS.forEach(([x, y, speed]) => {
            ctx.fillStyle = speed === 2 ? '#d8fbff' : '#4fa9bf';
            const at = (((x - f * speed * 284 / 16) % 284) + 284) % 284;
            const long = speed * 11;
            ctx.fillRect(at, y, long, 6);
            ctx.fillRect(at - 284, y, long, 6);
        });
        ctx.translate(16, [0, 4, 8, 4][f >> 2]);
        const flame = [34, 48, 40, 54][f % 4];
        [88, 164].forEach(y => {
            shape(ctx, '#f2a33a', [[48, y - 12], [48 - flame, y], [48, y + 12]]);
            shape(ctx, '#ffe96b', [[48, y - 6], [48 - flame * 0.55, y], [48, y + 6]]);
            ctx.fillStyle = '#4c5b69';
            ctx.fillRect(44, y - 16, 26, 32);
        });
        shape(ctx, '#8d9dab', [[62, 62], [176, 62], [246, 108], [246, 144], [176, 190], [62, 190]]);
        shape(ctx, '#f4f8fa', [[74, 76], [172, 76], [230, 114], [230, 138], [172, 176], [74, 176]]);
        shape(ctx, '#2b77c9', [[182, 98], [214, 119], [214, 133], [182, 154]]);
        ctx.fillStyle = '#b9c6d0';
        [92, 118, 144].forEach(x => { ctx.fillRect(x, 90, 14, 14); ctx.fillRect(x, 148, 14, 14); });
        ctx.fillStyle = '#d8433c';
        ctx.fillRect(86, 119, 76, 14);
        ctx.restore();

        word(ctx, [0, 1, 7, 2], 48, 56, 8, '#eafdff');

        // The way there: lit up to where the shuttle is, one light each quarter of the loop.
        for (let i = 0; i < 5; i++) {
            if (i > f >> 2) panel('#17829c', 48 + i * 58, 412, 40, 16);
            else { ctx.fillStyle = '#ffe14d'; ctx.fillRect(48 + i * 58, 412, 40, 16); }
        }

        word(ctx, [5, 3, 6], 418, 56, 8, live ? '#000' : '#0c3f52');
        panel('#0c5f74', 404, 116, 188, 270);
        for (let y = 148; y < 380; y += 54) panel('#17829c', 404, y, 188, 6);
        BARS.forEach(([colour, heights], i) => {
            const tall = heights[(f >> 1) % 4] * 28 + ((f >> 1) > 3 && i % 3 === 0 ? 14 : 0);
            ctx.fillStyle = colour;
            ctx.fillRect(414 + i * 21, 386 - tall, 21, tall);
        });
        // A lamp that blinks each half second.
        if (f % 8 < 4) { ctx.fillStyle = '#ff6a5e'; ctx.fillRect(404, 412, 40, 16); } else panel('#8f3a43', 404, 412, 40, 16);
        panel('#0c5f74', 462, 412, 130, 16);
    }

    // The APC's, one loop for each thing its cell can be doing (/tg/'s apco3-2, -1 and -0): the wall says it by colour, the
    // battery by what its cells do. On the right, what the room draws.
    const APC = {
        full: { back: '#33cc61', edge: '#1c9a45', panel: '#0a3d1c', dim: '#14602f', lit: '#b9ffd0' },
        charging: { back: '#5a92ea', edge: '#3567b8', panel: '#10294f', dim: '#1d4580', lit: '#c4e2ff' },
        idle: { back: '#e04a48', edge: '#a62a2b', panel: '#4a1012', dim: '#742022', lit: '#ffd0c4' },
    };
    const WAVE = [30, 58, 88, 104, 88, 58, 30, 18];
    const apc = state => (ctx, f, live) => {
        const c = APC[state];
        const panel = (colour, ...at) => { ctx.fillStyle = live ? '#000' : colour; ctx.fillRect(...at); };
        const light = (on, ...at) => { if (on) { ctx.fillStyle = c.lit; ctx.fillRect(...at); } else panel(c.dim, ...at); };
        panel(c.back, -640, -392, 1920, 1176);
        panel(c.edge, 0, 0, 640, 392);
        panel(c.panel, 14, 14, 612, 364);
        ctx.translate(0, 20);

        // The battery: full, a gleam runs along it; charging, it fills from the left; neither, its last cell blinks.
        ctx.fillStyle = c.lit;
        [[44, 92, 330, 14], [44, 286, 330, 14], [44, 92, 14, 208], [360, 92, 14, 208], [374, 156, 20, 80]].forEach(at => ctx.fillRect(...at));
        for (let i = 0; i < 4; i++) {
            const on = state === 'full' ? true : state === 'charging' ? i < 1 + Math.floor(f / 4) : i === 0 && f % 8 < 5;
            light(on, 72 + i * 71, 120, 61, 152);
            if (state === 'full' && f - 4 === i) { ctx.fillStyle = '#ffffff'; ctx.fillRect(72 + i * 71, 120, 61, 152); }
        }

        // The room's draw, a wave that passes; with a cell that isn't charging, low and slow.
        for (let i = 0; i < 6; i++) {
            const tall = WAVE[(i + (state === 'idle' ? f >> 2 : f >> 1)) % 8] * (state === 'idle' ? 0.8 : 2);
            light(true, 430 + i * 30, 300 - tall, 22, tall);
        }
        panel(c.dim, 430, 306, 172, 8);

        // A line of letters, and a lamp that blinks each second.
        word(ctx, state === 'full' ? [1, 5, 2, 0] : state === 'charging' ? [7, 1, 3, 2] : [0, 7, 5, 6], 44, 38, 7, c.lit);
        light(f % 8 < 4, 562, 40, 40, 30);
    };
    const apcLoop = (state, title) => ({ draw: apc(state), frames: 16, fps: 8, canvas: [640, 392], cell: 128, title, picture: 'renders/gameplay/apc.png', size: [540, 440],
        scale: 1000, origin: [-0.27, 1.65], box: APC_BOX, corners: APC_CORNERS });
    // The screen on the model (Tools/export_apc.py), px: front-on, 1000 px to the metre.
    const APC_BOX = [-0.1628, 1.3655, 0.103, 1.5283];
    const APC_CORNERS = [[-0.146, 1.5283], [0.089, 1.5283], [0.102, 1.515], [0.102, 1.379], [0.089, 1.3655], [-0.146, 1.3655], [-0.159, 1.379], [-0.159, 1.515]];

    // The biogenerator: produce drops in, the vat bubbles, and drops of fertiliser fill a bottle.
    function biogenerator(ctx, f, live) {
        const panel = (colour, ...at) => { ctx.fillStyle = live ? '#000' : colour; ctx.fillRect(...at); };
        const dot = (x, y, r, colour) => { ctx.fillStyle = colour; ctx.beginPath(); ctx.arc(x, y, r, 0, Math.PI * 2); ctx.fill(); };
        panel('#1d5a6b', -640, -500, 1920, 1500);
        panel('#164554', -640, 430, 1920, 1000);
        word(ctx, [6, 1, 3], 48, 40, 9, '#e6fff4');
        word(ctx, [7, 0], 452, 40, 9, '#e6fff4');

        // A leaf or a fruit falls into the vat every half loop.
        const fall = f % 8;
        if (fall < 4) {
            if (f < 8) { dot(168, 108 + fall * 34, 20, '#ff7a4d'); ctx.fillStyle = '#7ce05a'; ctx.fillRect(164, 78 + fall * 34, 8, 14); }
            else shape(ctx, '#7ce05a', [[168, 78 + fall * 34], [192, 108 + fall * 34], [168, 138 + fall * 34], [144, 108 + fall * 34]]);
        }

        // The vat: what is in it rises a little as each piece lands, and bubbles.
        panel('#0c2f3a', 64, 222, 208, 190);
        const top = 292 - (fall >= 4 ? 14 : 0) + (f % 2) * 4;
        ctx.fillStyle = '#58c451';
        ctx.fillRect(74, top, 188, 402 - top);
        for (let i = 0; i < 5; i++) dot(98 + ((i * 67) % 150), 388 - ((f * 12 + i * 41) % 84), 5 + (i % 3) * 3, '#c9ff8f');
        panel('#7fa9b3', 54, 212, 228, 14);

        // The pipe across, with what runs through it.
        panel('#7fa9b3', 282, 336, 122, 28);
        for (let i = 0; i < 4; i++) { ctx.fillStyle = (i + f) % 4 < 2 ? '#c9ff8f' : '#58c451'; ctx.fillRect(284 + i * 30, 343, 30, 14); }
        panel('#7fa9b3', 404, 200, 28, 164);
        panel('#7fa9b3', 404, 186, 108, 28);

        // The drop, and the bottle it fills over the loop.
        const drop = f % 4;
        dot(498, 226 + drop * 16, 9, '#ffe14d');
        panel('#0c2f3a', 448, 286, 100, 126);
        panel('#0c2f3a', 474, 262, 48, 26);
        const full = 12 + (f >> 2) * 26;
        ctx.fillStyle = '#ffe14d';
        ctx.fillRect(456, 404 - full, 84, full);
        ctx.fillStyle = '#e6fff4';
        for (let i = 0; i < 4; i++) ctx.fillRect(520, 320 + i * 22, 20, 5);
    }

    // Its narrow screen: how much biomass it has, and three lamps.
    function biomass(ctx, f, live) {
        const panel = (colour, ...at) => { ctx.fillStyle = live ? '#000' : colour; ctx.fillRect(...at); };
        panel('#1d5a6b', -400, -640, 1200, 1920);
        word(ctx, [2, 6, 4], 74, 44, 17, '#e6fff4');
        panel('#0c2f3a', 74, 166, 160, 330);
        const lit = [3, 3, 4, 4, 5, 5, 6, 5][f % 8];
        for (let i = 0; i < 7; i++) {
            ctx.fillStyle = i < lit ? (i > 4 ? '#ffe14d' : '#7ce05a') : live ? '#000' : '#164554';
            ctx.fillRect(86, 450 - i * 45, 136, 34);
        }
        for (let i = 0; i < 3; i++) {
            const on = (f >> 1) % 4 === i;
            ctx.fillStyle = on ? ['#ff7a4d', '#ffe14d', '#7ce05a'][i] : live ? '#000' : '#164554';
            ctx.fillRect(268, 176 + i * 110, 64, 88);
        }
        for (let i = 0; i < 5; i++) if (i <= f % 8) { ctx.fillStyle = '#e6fff4'; ctx.fillRect(74 + i * 54, 540, 40, 24); }
    }

    // The seed extractor's: an ear of wheat drops into the hopper, its seeds fall out below and a packet fills with them.
    const EAR = [[0, -44], [-15, -26], [15, -26], [-17, -6], [17, -6], [-15, 14], [15, 14]];
    function seeds(ctx, f, live) {
        const panel = (colour, ...at) => { ctx.fillStyle = live ? '#000' : colour; ctx.fillRect(...at); };
        const grain = (x, y, w, h, colour) => {
            ctx.fillStyle = colour;
            ctx.beginPath();
            ctx.ellipse(x, y, w, h, 0, 0, Math.PI * 2);
            ctx.fill();
        };
        ctx.translate(0, 28);
        panel('#58c451', -640, -500, 1920, 1500);
        panel('#2f8f3a', 384, -500, 1280, 1500);
        panel('#1f6b2b', 376, -500, 16, 1500);
        word(ctx, [2, 5, 0, 7], 48, 48, 8, '#f0ffe6');

        // The hopper: the ear falls in during the first half of the loop.
        panel('#0f3d1a', 48, 108, 284, 278);
        ctx.save();
        ctx.beginPath();
        ctx.rect(48, 108, 284, 132);
        ctx.clip();
        if (f < 8) {
            ctx.translate(190, 124 + f * 20);
            ctx.fillStyle = '#d99a2b';
            ctx.fillRect(-4, -20, 8, 84);
            EAR.forEach(([x, y]) => grain(x, y, 11, 16, '#ffd75a'));
        }
        ctx.restore();
        shape(ctx, live ? '#000' : '#8fa398', [[86, 206], [294, 206], [226, 276], [154, 276]]);
        shape(ctx, live ? '#000' : '#5c7065', [[154, 276], [226, 276], [226, 296], [154, 296]]);
        // Its lamp is on while it works.
        ctx.fillStyle = f >= 6 && f < 14 && f % 2 === 0 ? '#ffe96b' : live ? '#000' : '#4b5c52';
        ctx.fillRect(178, 228, 24, 18);

        // The seeds, one after another.
        for (let i = 0; i < 4; i++) {
            const at = f - 7 - i * 2;
            if (at >= 0 && at < 3) grain(172 + (i % 3) * 18, 312 + at * 26, 8, 11, '#ffd75a');
        }

        // The packets: three put by, and the one being filled.
        word(ctx, [6, 3, 1], 424, 48, 8, '#f0ffe6');
        for (let i = 0; i < 4; i++) {
            const x = 418 + (i % 2) * 92;
            const y = 112 + (i >> 1) * 142;
            const filling = i === 3;
            if (filling && f < 2) { panel('#1f6b2b', x, y, 76, 124); continue; }
            ctx.fillStyle = '#fff3cf';
            ctx.fillRect(x, y, 76, 124);
            ctx.fillStyle = '#d8433c';
            ctx.fillRect(x, y, 76, 24);
            const full = filling ? Math.max(0, Math.min(4, (f - 7) >> 1)) : 4;
            for (let n = 0; n < full; n++) grain(x + 24 + (n % 2) * 28, y + 98 - (n >> 1) * 34, 9, 13, '#c98718');
        }

        // How far the loop is, and a lamp that blinks each half second.
        for (let i = 0; i < 4; i++) {
            if (i > f >> 2) panel('#2f8f3a', 48 + i * 73, 412, 56, 18);
            else { ctx.fillStyle = '#ffe14d'; ctx.fillRect(48 + i * 73, 412, 56, 18); }
        }
        if (f % 8 < 4) { ctx.fillStyle = '#ff6a5e'; ctx.fillRect(418, 412, 40, 18); } else panel('#8f3a43', 418, 412, 40, 18);
        panel('#1f6b2b', 476, 412, 110, 18);
    }

    const SCREENS = {
        // The monitor's corners on the picture of the computer, px: front-on, 600 px to the metre (504 × 864).
        'escape-shuttle': { draw: shuttle, frames: 16, fps: 8, canvas: [640, 520], cell: 256, title: 'On the computer', scale: 600, origin: [-0.42, 1.42], picture: 'renders/gameplay/shuttle-computer.png', size: [504, 864], box: [-0.2565, 0.9113, 0.2565, 1.3246],
            corners: [[-0.195, 1.3246], [0.195, 1.3246], [0.238, 1.308], [0.2565, 1.267], [0.2565, 0.969], [0.238, 0.928], [0.195, 0.9113], [-0.195, 0.9113], [-0.238, 0.928], [-0.2565, 0.969], [-0.2565, 1.267], [-0.238, 1.308]] },
        // No page of its own yet: save its sheet with GpScreens.sheet('seed-extractor').
        'seed-extractor': { draw: seeds, frames: 16, fps: 8, canvas: [640, 500], cell: 256, title: 'On the seed extractor' },
        // Two screens side by side on one machine, each with its sheet.
        'biogenerator': { draw: biogenerator, frames: 16, fps: 8, canvas: [600, 500], cell: 256, title: 'On the biogenerator' },
        'biogenerator-biomass': { draw: biomass, frames: 16, fps: 8, canvas: [400, 640], cell: 256, title: 'On the biogenerator: the narrow one' },
        'apc-full': apcLoop('full', 'On the wall: the cell is full'),
        'apc-charging': apcLoop('charging', 'On the wall: the cell is charging'),
        'apc-idle': apcLoop('idle', 'On the wall: the cell isn’t charging'),
    };
    // A page with more than one loop.
    const LOOPS = { 'apc-wt': ['apc-full', 'apc-charging', 'apc-idle'] };

    const surface = (w, h) => Object.assign(document.createElement('canvas'), { width: w, height: h });

    // Frame f as the tube shows it: its contents at SIZE, with their glow. Made once, then kept.
    function frame(s, f) {
        s.made = s.made || [];
        if (s.made[f]) return s.made[f];
        const [W, H] = s.canvas;
        const small = live => {
            const c = surface(W, H);
            const ctx = c.getContext('2d');
            ctx.translate(W * (1 - SIZE) / 2, H * (1 - SIZE) / 2);
            ctx.scale(SIZE, SIZE);
            s.draw(ctx, f, live);
            return c;
        };
        const picture = small(false);
        const live = small(true);
        const out = surface(W, H);
        const ctx = out.getContext('2d');
        const layer = (image, blur, alpha, blend) => {
            ctx.filter = blur ? `blur(${blur}px)` : 'none';
            ctx.globalAlpha = alpha;
            ctx.globalCompositeOperation = blend;
            ctx.drawImage(image, 0, 0);
        };
        layer(picture, 0, 1, 'source-over');
        layer(live, 5, 0.28, 'screen');
        layer(live, 18, 0.3, 'screen');
        return (s.made[f] = out);
    }

    // The flipbook sheet: square cells left to right, then down. Its size is a power of two, so the game can compress it.
    function sheet(id) {
        const s = SCREENS[id];
        const cell = s.cell;
        const across = Math.ceil(Math.sqrt(s.frames));
        const c = surface(across * cell, across * cell);
        const ctx = c.getContext('2d');
        ctx.imageSmoothingQuality = 'high';
        for (let f = 0; f < s.frames; f++) ctx.drawImage(frame(s, f), (f % across) * cell, Math.floor(f / across) * cell, cell, cell);
        return c;
    }

    // Runs while its canvas is on the page and the page's animations are on.
    function play(canvas, s) {
        [canvas.width, canvas.height] = s.canvas;
        const ctx = canvas.getContext('2d');
        let seen = false;
        const tick = now => {
            if (canvas.isConnected) seen = true;
            else if (seen) return;
            const still = document.documentElement.dataset.motion === 'off';
            const at = still ? 0 : now / 1000 * s.fps;
            const f = Math.floor(at);
            ctx.globalCompositeOperation = 'source-over';
            ctx.globalAlpha = 1;
            ctx.drawImage(frame(s, f % s.frames), 0, 0);
            // The afterglow: the last frames, fading, wherever they were brighter.
            ctx.globalCompositeOperation = 'lighten';
            for (let back = 1; back <= AFTERGLOW.frames && !still; back++) {
                ctx.globalAlpha = AFTERGLOW.strength * (1 - (back - 1 + at - f) / AFTERGLOW.frames);
                ctx.drawImage(frame(s, (f - back + s.frames * 2) % s.frames), 0, 0);
            }
            requestAnimationFrame(tick);
        };
        tick(0);
    }

    // The machine with its screen running, and the screen alone, for each of the page's loops. Null for a page with none.
    function block(id) {
        const loops = (LOOPS[id] || [id]).filter(loop => SCREENS[loop]);
        if (!loops.length) return null;
        const all = document.createElement('div');
        all.append(...loops.map(one));
        return all;
    }

    function one(id) {
        const s = SCREENS[id];
        const el = (tag, cls) => Object.assign(document.createElement(tag), { className: cls });
        const px = ([x, z]) => [(x - s.origin[0]) * s.scale, (s.origin[1] - z) * s.scale];
        const [left, bottom] = px([s.box[0], s.box[1]]);
        const [right, top] = px([s.box[2], s.box[3]]);
        const wide = right - left;
        const high = bottom - top;

        const machine = el('div', 'gp-monitor__machine');
        const picture = Object.assign(el('img', ''), { src: s.picture, alt: 'The machine from the front' });
        const onMachine = el('canvas', '');
        const share = (n, of) => n / of * 100 + '%';
        Object.assign(onMachine.style, {
            left: share(left, s.size[0]), top: share(top, s.size[1]), width: share(wide, s.size[0]), height: share(high, s.size[1]),
            clipPath: 'polygon(' + s.corners.map(px).map(([x, y]) => `${share(x - left, wide)} ${share(y - top, high)}`).join(',') + ')',
        });
        machine.append(picture, onMachine);
        const alone = el('canvas', 'gp-monitor__screen');
        play(onMachine, s);
        play(alone, s);

        const wrap = el('div', 'gp-monitor');
        const row = el('div', 'gp-monitor__row');
        row.append(machine, alone);
        const save = Object.assign(el('button', 'chip-btn'), { type: 'button', textContent: 'save the sheet' });
        save.title = 'The flipbook texture the game plays, as a PNG';
        save.addEventListener('click', () => sheet(id).toBlob(blob => {
            const a = Object.assign(el('a', ''), { href: URL.createObjectURL(blob), download: id + '-screen.png' });
            a.click();
            setTimeout(() => URL.revokeObjectURL(a.href), 1000);
        }));
        wrap.append(Object.assign(el('h3', ''), { textContent: s.title }),
            Object.assign(el('p', 'sec-lede'), { textContent: `What the screen plays while nobody uses it: ${s.frames} frames, ${s.fps} a second.` }), row, save);
        return wrap;
    }

    return { block, sheet, SCREENS };
})();

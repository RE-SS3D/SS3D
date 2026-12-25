/*
 * SS3D UI bible: what a computer shows on its monitor while nobody uses it (SS13's animated `icon_screen` sprites).
 *
 * Each screen is a short loop of whole frames, so the game can play it as a flipbook: one texture sheet and a shader that
 * picks the frame from the time (StationScreen.shader). `draw(ctx, f, live)` paints frame f on a 640 × 520 canvas, the
 * shape of the ClassicComputerGrey monitor; with `live` it leaves out the panels, which is what glows. Flat shapes and
 * made-up letters, as on the supply console (Art/Videos/Consoles).
 *
 * As on the SMES terminal (gameplay/wt.css), what is live glows and what changes lingers. The background fills the glass;
 * what is on it is drawn at SIZE, which leaves the padding. Both and the glow are in the sheet; the afterglow is the
 * shader's, so AFTERGLOW is the same in both.
 */
window.GpScreens = (() => {
    'use strict';

    const W = 640;
    const H = 520;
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
        panel('#38cfe8', -W, -H, W * 3, H * 3);
        panel('#1f9fbd', 372, -H, W * 2, H * 3);
        panel('#17829c', 364, -H, 16, H * 3);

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

    const SCREENS = {
        // The monitor's corners on the picture of the computer, px: front-on, 600 px to the metre (504 × 864).
        'escape-shuttle': { draw: shuttle, frames: 16, fps: 8, picture: 'renders/gameplay/shuttle-computer.png', size: [504, 864], box: [-0.2565, 0.9113, 0.2565, 1.3246],
            corners: [[-0.195, 1.3246], [0.195, 1.3246], [0.238, 1.308], [0.2565, 1.267], [0.2565, 0.969], [0.238, 0.928], [0.195, 0.9113], [-0.195, 0.9113], [-0.238, 0.928], [-0.2565, 0.969], [-0.2565, 1.267], [-0.238, 1.308]] },
    };

    const surface = (w, h) => Object.assign(document.createElement('canvas'), { width: w, height: h });

    // Frame f as the tube shows it: its contents at SIZE, with their glow. Made once, then kept.
    function frame(s, f) {
        s.made = s.made || [];
        if (s.made[f]) return s.made[f];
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
    function sheet(id, cell = 256) {
        const s = SCREENS[id];
        const across = Math.ceil(Math.sqrt(s.frames));
        const c = surface(across * cell, across * cell);
        const ctx = c.getContext('2d');
        ctx.imageSmoothingQuality = 'high';
        for (let f = 0; f < s.frames; f++) ctx.drawImage(frame(s, f), (f % across) * cell, Math.floor(f / across) * cell, cell, cell);
        return c;
    }

    // Runs while its canvas is on the page and the page's animations are on.
    function play(canvas, s) {
        canvas.width = W;
        canvas.height = H;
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

    // The computer with its screen running, and the screen alone. Null for a screen with no loop.
    function block(id) {
        const s = SCREENS[id];
        if (!s) return null;
        const el = (tag, cls) => Object.assign(document.createElement(tag), { className: cls });
        const px = ([x, z]) => [(x + 0.42) * 600, (1.42 - z) * 600];
        const [left, bottom] = px([s.box[0], s.box[1]]);
        const [right, top] = px([s.box[2], s.box[3]]);
        const wide = right - left;
        const high = bottom - top;

        const machine = el('div', 'gp-monitor__machine');
        const picture = Object.assign(el('img', ''), { src: s.picture, alt: 'The computer from the front' });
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
        wrap.append(Object.assign(el('h3', ''), { textContent: 'On the computer' }),
            Object.assign(el('p', 'sec-lede'), { textContent: `What the monitor plays while nobody uses it: ${s.frames} frames, ${s.fps} a second.` }), row, save);
        return wrap;
    }

    return { block, sheet, SCREENS };
})();

/*
 * SS3D UI bible: the F12 console, redrawn. In game since 2026-12-26 (UI/DevConsole/).
 *
 * It works: type in it. The commands, arguments, ranges and value lists are the game's own declarations, copied on
 * 2026-12-26 (Commands/*.cs, CommandParameter.cs), so what it suggests is what the game does. Players and answers are
 * made up. `complete` and `check` are written to be ported: they only read the declarations.
 */
(() => {
    'use strict';

    const ID = 'dev-console';
    const FRAME = [440, 0, 1040, 840];

    // ══ What the game declares ══════════════════════════════════════════════
    const ZONES = 'Head|Chest|LeftArm|RightArm|LeftLeg|RightLeg|Groin';
    const GASES = 'oxygen|nitrogen|carbondioxide|plasma|watervapour';
    const ONOFF = 'on|off|status';
    const EFFECTS = 'HotRoom|OnFire|ColdRoom|Freezing|LowOxygen|DyingCritical|BloodLossTunnelVision|Concussion|Unconscious|Shock|ShockBuildUp|Scorching|Enclosed|Drunk|HeavyGravity|Trip';
    const HAZARDS = 'Fire|Hot|Cold|LowPressure|HighPressure|Radiation|Hunger|Thirst|Pulling|Restrained|LowOxygen|Dying|Bleeding|CardiacArrest|SealBreach|Invincible|TankLow|Shock';

    // Arguments: `name:kind`, `(a|b)` its values or `(min..max)` its range, `?` optional, `=x` its default.
    // Kinds: T target, I whole number, F number, C one of a list, M item or body, X free text, R the rest of the line,
    // and free text whose values the game knows: P players, G reagents, A access levels, B bodies, W feet or hand.
    const COMMANDS = [
        // name, category, role (U user, A administrator, O owner), description, arguments or modes
        ['accesscheck', 'Admin', 'A', 'Show the target’s ID cards and record access, optionally testing a level', 'target:T level:A?'],
        ['accessgrant', 'Admin', 'A', 'Grant an access level to the record on the target’s active ID card', 'target:T level:A'],
        ['accesspreset', 'Admin', 'A', 'Set the access on the target’s active ID card from a preset', 'target:T preset:C(none|standard|engineer|security|hop|captain)'],
        ['accessrevoke', 'Admin', 'A', 'Revoke an access level from the record on the target’s active ID card', 'target:T level:A'],
        ['addict', 'Admin', 'A', 'Set a withdrawal stage: 1 craving, 2 shaking, 3 worst, 0 cured', 'target:T stage:I(0..3)? drug:C(Nicotine)=Nicotine'],
        ['alertstack', 'Debug', 'U', 'Force an alert’s severity on your own HUD', `hazard:C(${HAZARDS}) severity:C(None|Warning|Critical|Serious|Good)`],
        ['areaambience', 'Debug', 'A', 'Set the ambience of the area you’re standing in, or clear it', 'profile:X'],
        ['atmos', 'Debug', 'A', 'Add heat or gas to your room or tile, fill pipes, or wake atmos cells', {
            heat: ['Heat every tile of your room, or only yours', 'kelvin:F where:C(room|tile)=room'],
            gas: ['Add moles of a gas, spread over your room or on your tile', `gas:C(${GASES}) moles:F where:C(room|tile)=room`],
            pipe: ['Fill the pipes on your tile up to a pressure, and heat their gas', `kpa:F gas:C(${GASES})=nitrogen kelvin:F(3..10000)?`],
            wake: ['Wake atmos cells around your tile', 'radius:I'],
        }],
        ['atmosdamage', 'Debug', 'A', 'Turn atmospheric damage on players on or off', `mode:C(${ONOFF})=status`],
        ['blast', 'Debug', 'A', 'Detonate a blast at your standing tile', 'yield:F(0.01..100000)=200 falloff:F(0..100000)=30'],
        ['blood', 'Admin', 'A', 'Set the blood ratio (below 0.6 is faint, 0.4 is critical)', 'target:T ratio:F(0..1)'],
        ['cellcharge', 'Debug', 'A', 'Set the charge of the power cell in your selected hand', 'percent:F(0..100)'],
        ['changeperms', 'Admin', 'O', 'Set a player’s server role', 'ckey:P role:C(Restricted|User|Administrator|ServerOwner)'],
        ['clearnpcs', 'Admin', 'A', 'Remove every NPC, living or dead', ''],
        ['control', 'Admin', 'A', 'Take over the target’s body; a player in it becomes a ghost', 'target:T'],
        ['deadchat', 'Admin', 'A', 'Turn dead chat on or off while you’re playing a living body', ''],
        ['defib', 'Admin', 'A', 'Defibrillate the target’s chest', 'target:T'],
        ['disk', 'Admin', 'A', 'List every authentication disk, or drop it at the target’s feet', 'target:T?'],
        ['door', 'Debug', 'A', 'Open or close the airlock nearest you, bypassing access', { open: ['Open it and hold it open', ''], close: ['Close it', ''] }],
        ['dose', 'Admin', 'A', 'Drink or inject mL of a reagent', 'target:T reagent:G ml:F(0..1000) route:C(drink|inject)=inject'],
        ['down', 'Admin', 'A', 'Put the target Downed and keep it there until healed', 'target:T'],
        ['drag', 'Admin', 'A', 'Drag a Downed, Critical or dead body; no target lets go', 'dragger:T target:T?'],
        ['dust', 'Admin', 'A', 'Turn the target to ash, with everything it carried', 'target:T'],
        ['energyvfx', 'Debug', 'U', 'Preview energy shot visuals locally', 'style:C(laser|ion|taser|emitter|arc|off)=off'],
        ['explode', 'Admin', 'A', 'Gib the target in a blast that breaks the walls beside it', 'target:T'],
        ['fovdoor', 'Debug', 'U', 'Show the whole room behind open doors within this many tiles', 'tiles:F(0..12)'],
        ['fovfade', 'Debug', 'U', 'Seconds the field of view takes to light up, and to fade out', 'show:F(0..2) hide:F(0..3)=0.35'],
        ['fovmode', 'Debug', 'U', 'Field of view: tiles, rooms or sight, or show which', 'mode:C(tiles|rooms|sight|status)=status'],
        ['fovround', 'Debug', 'U', 'Corner radius of the field of view in tiles', 'radius:F(0..0.5)'],
        ['fovshade', 'Debug', 'U', 'Brightness of your room out of line of sight', 'brightness:F(0..1)'],
        ['fovwide', 'Debug', 'U', 'Tiles round you that sight is also taken from', 'tiles:F(0..3)'],
        ['ghostjump', 'Admin', 'U', 'Ghosts only: jump to the station’s spawn point, or to the target', 'target:T?'],
        ['gib', 'Admin', 'A', 'Burst the target into organs, limbs and blood', 'target:T'],
        ['gravity', 'Admin', 'A', 'Turn the station’s gravity on or off at once', 'mode:C(toggle|on|off)=toggle'],
        ['heal', 'Admin', 'A', 'Treat a zone and stop its bleeding; all zones also restores blood and organs', `target:T zone:C(all|${ZONES})=all brute:F(0..1000)=full burn:F(0..1000)=full`],
        ['help', 'Session', 'U', 'List the commands, or explain one', 'command:H?'],
        ['hunger', 'Admin', 'A', 'Set how hungry a body is: -10 full, 0 neutral, 30 very hungry', 'target:T value:I(-10..30)=neutral'],
        ['hurt', 'Admin', 'A', 'Apply brute and burn damage to one body zone', `target:T zone:C(${ZONES}) brute:F(0..1000) burn:F(0..1000)=0 type:C(Blunt|Slash|Piercing)=Blunt`],
        ['hurtstructure', 'Debug', 'A', 'Damage the wall, door or window on the tile ahead of you', 'force:F(0.01..100000)=100'],
        ['inspect', 'Admin', 'A', 'Print what the admin inspector shows for a body, or any object by #id', 'target:T tab:C(overview|fields|log)=overview'],
        ['invulnerable', 'Admin', 'A', 'Make yourself invulnerable or not', 'mode:C(toggle|on|off)=toggle'],
        ['kill', 'Admin', 'A', 'Kill the target: a person, a creature or a bot', 'target:T'],
        ['lag', 'Debug', 'U', 'Add a round trip in ms to this client’s connection', 'ms:I(0..2000)? jitter:I(0..2000)=0 loss:I(0..100)=0'],
        ['lights', 'Debug', 'A', 'Switch the lights of the area you’re standing in', { on: ['Turn them on', ''], off: ['Turn them off', ''] }],
        ['paperlog', 'Admin', 'A', 'Who wrote on or stamped the paper in your hand, or the nearest one', ''],
        ['playerlist', 'Admin', 'U', 'Show every player online', ''],
        ['pm', 'Admin', 'A', 'Send a player a private admin message', 'target:T message:R'],
        ['quit', 'Session', 'U', 'Close the game', ''],
        ['ragdoll', 'Admin', 'A', 'Knock the target down for some seconds, or toggle ragdoll with no time', 'target:T seconds:F(0.1..600)?'],
        ['rangedmarkers', 'Debug', 'U', 'Show or hide spheres at hitscan impact points', `mode:C(${ONOFF})=status`],
        ['reconnect', 'Session', 'U', 'Restart the game', ''],
        ['round', 'Admin', 'A', 'Start, force, extend, cancel or end the round', {
            start: ['Start the countdown', ''], force: ['Start the round now', ''], extend: ['Lengthen the countdown', ''], cancel: ['Stop the countdown', ''],
            end: ['End the round', ''], hold: ['Hold the end screen', ''], resume: ['Let the end screen go on', ''],
        }],
        ['screeneffect', 'Debug', 'U', 'Override a screen effect’s intensity on your own screen', {
            set: ['Turn the override on and set one effect', `effect:C(${EFFECTS}) intensity:F(0..1)`], release: ['Give control back to health and atmos', ''],
        }],
        ['sever', 'Admin', 'A', 'Sever a limb or the head; needs the zone Disabled unless force', `target:T zone:C(${ZONES}) mode:C(force)?`],
        ['sky', 'Debug', 'U', 'Show the space sky, or preview others on your screen only', {
            info: ['Describe the sky on screen', ''], roll: ['Preview a random sky', ''], body: ['Preview a random sky with this body', 'kind:C(none|gas|star|rocky)'],
            seed: ['Preview the sky of this seed', 'seed:I'], round: ['Back to the round’s sky', ''],
        }],
        ['smstatus', 'Debug', 'A', 'Show each supermatter crystal’s power, damage, limits and gas', ''],
        ['spawn', 'Admin', 'A', 'Spawn an item at your feet or in your hand, or bodies in front of you', 'item:M where:W=feet'],
        ['spawndummy', 'Admin', 'A', 'Spawn a standing combat dummy in front of you; target it with nearest', ''],
        ['spill', 'Admin', 'A', 'Pour litres of a reagent on the floor in front of you', 'liquid:G litres:F(0.01..50)=1'],
        ['transform', 'Admin', 'A', 'Turn yourself or the target into a human, creature or bot', 'body:B target:T?'],
        ['wind', 'Debug', 'A', 'Turn wind pushing players and items on or off', `mode:C(${ONOFF})=status`],
        ['zoom', 'Debug', 'U', 'Set the camera zoom, 3 (closest) to 15 (furthest)', 'distance:F(3..15)'],
    ];
    const ROLES = { U: 'User', A: 'Administrator', O: 'ServerOwner' };
    const BODIES = [['human', 'Human'], ['carp', 'Space carp'], ['rat', 'Rat'], ['ian', 'Ian']];
    const PLAYERS = [['henk', 'Marcus Voss, Station Engineer'], ['nova', 'Elena Santos, Head of Security'], ['tortuga', 'Ada Price, Captain'], ['mapper', 'ghost']];
    const REAGENTS = 'absinthe acetone ale antitoxin beer blood carbon_dioxide coffee cognac epinephrine ethanol nicotine oil oxygen plasma space_cleaner toxin vomit water welding_fuel whiskey'.split(' ');
    const ACCESS = 'Bar|Brig|Captain|Cargo|Change ID|Chemistry|Engineering|Head of Personnel|Janitor|Maintenance|Medical|Robotics|Science|Security'.split('|');
    const ITEMS = ('AdvancedCapacitor AirAlarm Airlock APC ArmorVestSecurity Backpack BackpackMedical BackpackSecurity Banana BananaPeel Beaker BeakerLarge BikeHorn Boombox BoxCutter BrutePatch Bucket ' +
        'BurnPatch C20R C4 CaffeLatte CanisterOxygen CanisterPlasma CapCaptain CapSecurity CaptainPDA Cigar Cigarette CigarettePack CircuitBoardSMES CircuitBoardMicrowave CleanerGrenade ClownPDA Crowbar ' +
        'DataDisk DonkPocket DoubleBarrelShotgun DrinkingGlass Emitter EngineerHardsuit EngineerHardsuitHelmet EngineeringPDA EngineerMagboots EpinephrineMedipen FireExtinguisher Flamethrower ' +
        'FlashlightBlue GasAnalyzer Gauze GeigerCounter GlassSheet GloveInsulated GogglesMeson HardHatYellow Hatchet Headset HeadsetSecurity HealthScanner HelmetSecurity IDCard IonRifle Janibelt ' +
        'JumpsuitEngineer JumpsuitGrey JumpsuitSecurity KitchenKnife LabCoat LaserRifle LightBulb LightReplacer LightTube Locker M16A1 M4 MakeshiftSpear MedicalPatch Medkit Megacell MegacellHigh Mop Mug ' +
        'Multitool NuclearAuthenticationDisk OxygenTank Paper PDA PenBlack Pill PillBottle Pinpointer PlasmaSheet PlasmaTank PortableDefibrillator PowerCell PowerCellAdmin PowerCellHigh PushBroom ' +
        'RapidPipeDispenser ScrewdriverBlue SecurityPistol ShoeGaloshes ShoeJackboots ShoeWorkBoots ShotgunShell').split(' ');
    const spaced = id => id.replace(/([a-z0-9])([A-Z])/g, '$1 $2').replace(/([A-Z])([A-Z][a-z])/g, '$1 $2');

    const parseArgs = text => text.split(/\s+(?![^(]*\))/).filter(Boolean).map(t => {
        const m = /^([\w-]+):(\w)(?:\(([^)]*)\))?(\?)?(?:=(.+))?$/.exec(t);
        const range = m[3] && /^(-?[\d.]+?)\.\.([\d.]+)$/.exec(m[3]);
        return { name: m[1], kind: m[2], values: m[3] && !range ? m[3].split('|') : null, min: range && Number(range[1]), max: range && Number(range[2]),
            ranged: !!range, optional: !!(m[4] || m[5]), def: m[5] };
    });
    const TABLE = COMMANDS.map(([name, category, role, text, args]) => ({
        name, category, role, text,
        args: typeof args === 'string' ? parseArgs(args) : [],
        modes: typeof args === 'string' ? null : Object.entries(args).map(([n, [t, a]]) => ({ name: n, text: t, args: parseArgs(a) })),
    }));
    const find = name => TABLE.find(c => c.name === name.toLowerCase());
    const signature = a => (a.kind === 'R' ? a.name + '…' : a.name) + (a.def ? '=' + a.def : '');

    // ══ Completion ══════════════════════════════════════════════════════════
    // Words with their place in the line. "Double quotes" hold words together, as CommandRegistry.Tokenize.
    function words(line) {
        const out = [];
        let at = -1, text = '', quoted = false;
        for (let i = 0; i <= line.length; i++) {
            const c = line[i];
            if (c === undefined || (!quoted && /\s/.test(c))) {
                if (at >= 0) out.push({ from: at, to: i, text });
                at = -1; text = ''; quoted = quoted && c !== undefined;
                continue;
            }
            if (at < 0) at = i;
            if (c === '"') quoted = !quoted; else text += c;
        }
        return out;
    }

    // How well `typed` names `name`: 0 its start, 1 the start of a word in it, 2 anywhere, 3 its letters in order; null
    // when it doesn't. `hits` are the matched letters, lit in the list.
    function match(name, typed) {
        if (!typed) return { rank: 0, hits: [] };
        const low = name.toLowerCase(), want = typed.toLowerCase();
        const run = i => Array.from(want, (_, k) => i + k);
        if (low.startsWith(want)) return { rank: 0, hits: run(0) };
        for (let i = low.indexOf(want); i >= 0; i = low.indexOf(want, i + 1)) {
            if (/[A-Z0-9]/.test(name[i]) || /[\s_-]/.test(name[i - 1])) return { rank: 1, hits: run(i) };
        }
        const mid = low.indexOf(want);
        if (mid >= 0) return { rank: 2, hits: run(mid) };
        if (want.length < 3) return null; // two letters in order are in half the names
        const hits = [];
        for (const c of want) {
            const i = low.indexOf(c, hits.length ? hits[hits.length - 1] + 1 : 0);
            if (i < 0) return null;
            hits.push(i);
        }
        return hits[hits.length - 1] - hits[0] <= want.length * 3 ? { rank: 3, hits } : null;
    }

    const targets = () => [['me', 'you', 'user'], ['nearest', 'the closest person within 5 m', 'target'],
        ...PLAYERS.map(([k, n]) => [k, n, n === 'ghost' ? 'ghost' : 'users']), ...BODIES.slice(1).map(([k, n]) => [k, `the closest ${n.toLowerCase()} within 20 m`, 'bug'])];
    // Every value an argument can take, as [value, what it is, icon]; empty when only the player knows.
    function valuesOf(arg) {
        switch (arg.kind) {
            case 'T': return targets();
            case 'C': return arg.values.map(v => [v, v === arg.def ? 'default' : '', 'list']);
            case 'M': return [...BODIES.map(([k, n]) => [k, n + ', a body', 'bug']), ...ITEMS.map(i => [i, spaced(i), 'box'])];
            case 'W': return [['feet', 'on the floor (default)', 'arrow'], ['hand', 'in your selected hand', 'hand']];
            case 'P': return PLAYERS.map(([k, n]) => [k, n, 'users']);
            case 'G': return REAGENTS.map(r => [r, '', 'beaker']);
            case 'A': return ACCESS.map(a => [a, '', 'key']);
            case 'B': return BODIES.map(([k, n]) => [k, n, 'bug']);
            case 'H': return TABLE.map(c => [c.name, c.text, CATEGORY[c.category]]);
            default: return [];
        }
    }
    const CATEGORY = { Admin: 'verified', Debug: 'bug', Session: 'power' };

    // What fits at the caret: { from, to } the word it would replace, `items` best first, and the argument it is for.
    function complete(line, caret, recent = []) {
        const all = words(line);
        const index = all.findIndex(w => caret >= w.from && caret <= w.to);
        const word = index >= 0 ? all[index] : { from: caret, to: caret, text: '' };
        const n = index >= 0 ? index : all.filter(w => w.to < caret).length;
        const typed = index >= 0 ? line.slice(word.from, caret).replace(/"/g, '') : '';
        const none = { from: word.from, to: word.to, typed, items: [] };
        const rank = list => list.map(it => ({ ...it, ...(match(it.value, typed) || { rank: null }) })).filter(it => it.rank !== null);
        if (n === 0) {
            const use = c => { const i = recent.indexOf(c.name); return i < 0 ? 99 : i; };
            const items = typed ? rank(TABLE.map(c => ({ value: c.name, note: c.text, icon: CATEGORY[c.category], command: c })))
                .sort((a, b) => a.rank - b.rank || use(a.command) - use(b.command) || a.value.localeCompare(b.value)) : [];
            return { ...none, items, command: find(all[0] ? all[0].text : '') };
        }
        const command = find(all[0].text);
        if (!command) return none;
        let args = command.args, at = n - 1, mode = null;
        if (command.modes) {
            if (n === 1) {
                return { ...none, command, picksMode: true, items: rank(command.modes.map(m => ({ value: m.name, note: m.text, icon: CATEGORY[command.category], mode: m }))).sort((a, b) => a.rank - b.rank) };
            }
            mode = command.modes.find(m => m.name === all[1].text.toLowerCase());
            if (!mode) return { ...none, command };
            args = mode.args; at = n - 2;
        }
        const arg = args[at] || (args.length && args[args.length - 1].kind === 'R' ? args[args.length - 1] : null);
        const items = arg ? rank(valuesOf(arg).map(([value, note, icon]) => ({ value, note, icon }))) : [];
        // A stable sort: a list the game puts in order (me, nearest, players) stays in it.
        return { ...none, command, mode, arg, at, items: items.sort((a, b) => a.rank - b.rank) };
    }

    // The line without running it: each word's kind and whether it can work, and the first thing wrong. Players and
    // creatures are the server's to judge, so an unknown target is never an error here.
    function check(line) {
        const all = words(line);
        if (!all.length) return { marks: [], empty: true };
        const command = find(all[0].text);
        const marks = [{ ...all[0], kind: command ? 'command' : 'bad' }];
        if (!command) {
            const near = TABLE.map(c => [c.name, match(c.name, all[0].text)]).filter(x => x[1]).sort((a, b) => a[1].rank - b[1].rank).slice(0, 3).map(x => x[0]);
            return { marks, error: `No command “${all[0].text}”` + (near.length ? `. Did you mean ${near.join(', ')}?` : '') };
        }
        let args = command.args, rest = all.slice(1);
        if (command.modes) {
            const names = command.modes.map(m => m.name).join(', ');
            if (!rest.length) return { marks, command, missing: `Pick one: ${names}` };
            const mode = command.modes.find(m => m.name === rest[0].text.toLowerCase());
            marks.push({ ...rest[0], kind: mode ? 'command' : 'bad' });
            if (!mode) return { marks, command, error: `${command.name} has no “${rest[0].text}” (${names})` };
            args = mode.args; rest = rest.slice(1);
        }
        let error = null;
        rest.forEach((w, i) => {
            const a = args[i] || (args.length && args[args.length - 1].kind === 'R' ? args[args.length - 1] : null);
            const wrong = why => { marks.push({ ...w, kind: 'bad' }); error = error || why; };
            if (!a) return wrong(`Too many arguments: “${w.text}”`);
            if (a.kind === 'I' || a.kind === 'F') {
                const v = Number(w.text);
                if (w.text === '' || Number.isNaN(v) || (a.kind === 'I' && !Number.isInteger(v))) return wrong(`${a.name} must be a ${a.kind === 'I' ? 'whole number' : 'number'}`);
                if (a.ranged && (v < a.min || v > a.max)) return wrong(`${a.name} goes from ${a.min} to ${a.max}`);
                return marks.push({ ...w, kind: 'number' });
            }
            if (a.kind === 'C' && !a.values.some(v => v.toLowerCase() === w.text.toLowerCase())) return wrong(`No ${a.name} “${w.text}”`);
            return marks.push({ ...w, kind: { T: 'target', P: 'target', C: 'choice', R: 'text', X: 'text' }[a.kind] || 'item' });
        });
        const next = args[rest.length];
        return { marks, command, error, missing: !error && next && !next.optional ? `Needs ${args.slice(rest.length).filter(a => !a.optional).map(a => a.name).join(', ')}` : null };
    }

    // ══ Made-up answers ═════════════════════════════════════════════════════
    const usage = (c, m) => [c.name, m && m.name, ...(m ? m.args : c.args).map(a => (a.optional ? `[${signature(a)}]` : `<${signature(a)}>`))].filter(Boolean).join(' ');
    function help(topic) {
        const c = topic && find(topic);
        if (topic && !c) return { ok: false, text: `Unknown command '${topic}'.` };
        if (c) return { ok: true, text: `${c.name}: ${c.text}\n` + (c.modes ? c.modes.map(m => '  ' + usage(c, m).padEnd(44) + '  ' + m.text).join('\n') : '  ' + usage(c)) + `\nneeds: ${ROLES[c.role]}` };
        return { ok: true, text: ['Admin', 'Debug', 'Session'].map(k => k + '\n' + TABLE.filter(t => t.category === k)
            .map(t => '  ' + (t.modes ? `${t.name} ${t.modes.map(m => m.name).join('|')}` : usage(t)).padEnd(44) + '  ' + t.text).join('\n')).join('\n\n') };
    }
    function answer(line) {
        const [name, ...a] = words(line).map(w => w.text);
        const who = a[0] === 'me' ? 'henk' : a[0];
        const known = !['T'].includes((find(name).args[0] || {}).kind) || /^#/.test(a[0] || 'me') || !a[0] || targets().some(t => t[0] === a[0]);
        if (!known) return { ok: false, text: `error: no player with ckey '${a[0]}' (ckeys are case-sensitive; or use me / nearest / a creature's name)` };
        switch (name.toLowerCase()) {
            case 'help': return help(a[0]);
            case 'heal': return { ok: true, text: `Healed ${who} (${a[1] || 'all zones'})` };
            case 'hurt': return { ok: true, text: `${who}: ${a[2]} brute, ${a[3] || 0} burn to ${a[1]}` };
            case 'spawn': return { ok: true, text: `Spawned ${a[0]} ${a[1] === 'hand' ? 'in your hand' : 'at your feet'}` };
            case 'playerlist': return { ok: true, text: PLAYERS.map(([k, n]) => k.padEnd(12) + n).join('\n') };
            case 'defib': return { ok: false, text: `error: ${who}'s heart is beating` };
            case 'ghostjump': return { ok: false, text: 'error: only ghosts can jump' };
            default: return { ok: true, text: `${name} ${a.join(' ')}`.trim() + ': done' };
        }
    }

    // ══ The panel ═══════════════════════════════════════════════════════════
    const el = (tag, cls, text) => {
        const e = document.createElement(tag);
        if (cls) e.className = cls;
        if (text !== undefined) e.textContent = text;
        return e;
    };
    const add = (parent, ...kids) => { parent.append(...kids.filter(Boolean)); return parent; };
    const icon = (name, cls = '') => window.GpDress.icon(name, 'con-ic ' + cls);
    const iconButton = (name, title, act) => {
        const b = add(el('button', 'con-btn'), icon(name));
        b.type = 'button';
        b.title = title;
        b.addEventListener('mousedown', e => e.preventDefault()); // the line keeps the keyboard
        b.addEventListener('click', act);
        return b;
    };
    const lit = (text, hits) => {
        const e = el('span', 'con-row__name');
        const on = new Set(hits);
        Array.from(text).forEach((c, i) => e.append(on.has(i) ? el('b', '', c) : c));
        return e;
    };
    // The line in colours: what each word is, and red for what can't work.
    const painted = (host, line, marks) => {
        host.replaceChildren();
        let at = 0;
        marks.forEach(m => { host.append(line.slice(at, m.from), el('span', 'con-w con-w--' + m.kind, line.slice(m.from, m.to))); at = m.to; });
        host.append(line.slice(at));
    };

    // One line of an answer. A listed line (indented, then two or more spaces before its note) is two columns, so a long
    // note wraps under itself and not under the names.
    const columns = text => {
        const m = /^ {2}(\S.*?) {2,}(\S.*)$/.exec(text);
        return m ? add(el('div', 'con-cols'), el('span', 'con-cols__name', m[1]), el('span', 'con-cols__note', m[2])) : el('div', 'con-text', text || ' ');
    };

    const PRESETS = {
        open: { line: '' },
        command: { line: 'he' },
        target: { line: 'heal ' },
        item: { line: 'spawn oxy' },
        wrong: { line: 'hurt nova Chest lots' },
        picked: { line: 'atmos gas ', pick: 3 },
        help: { line: '', runs: ['help'], tall: true },
    };
    const LOG = [['14:31', 'spawndummy', true, 'Spawned a combat dummy in front of you'], ['14:31', 'hurt nearest Chest 25', true, 'Dummy: 25 brute, 0 burn to Chest'],
        ['14:32', 'defib nearest', false, 'error: Dummy\'s heart is beating'], ['14:32', 'heal nearest', true, 'Healed Dummy (all zones)']];

    function build(stateId) {
        const preset = PRESETS[stateId] || PRESETS.open;
        const history = LOG.map(l => l[1]);
        const s = { pick: -1, shut: false, back: -1, draft: '', found: { items: [] }, closed: false };
        const root = el('div', 'con');
        const log = el('div', 'con-log');
        const paint = el('div', 'con-line__paint');
        const ghost = el('span', 'con-line__ghost');
        const input = el('input', 'con-line__input');
        Object.assign(input, { type: 'text', spellcheck: false, autocomplete: 'off' });
        input.setAttribute('aria-label', 'Command');
        const strip = el('div', 'con-strip');
        const pop = el('div', 'con-pop');
        const state = el('div', 'con-line__state');
        const line = add(el('div', 'con-line'), el('span', 'con-line__mark', '>'), add(el('div', 'con-line__field'), paint, input), state);

        // ── The log ──
        function entry(time, text, ok, words_) {
            const e = el('div', 'con-entry');
            const typed = el('span', 'con-entry__typed');
            painted(typed, text, check(text).marks);
            const head = add(el('div', 'con-entry__head'), icon('chevron', 'con-entry__mark'), typed, el('span', 'con-grow'),
                add(el('div', 'con-entry__acts'), iconButton('refresh', 'Run it again', () => run(text)), iconButton('copy', 'Copy the answer', () => navigator.clipboard && navigator.clipboard.writeText(out.textContent))),
                el('span', 'con-entry__time', time));
            typed.title = 'Put it back in the line';
            typed.addEventListener('mousedown', ev => ev.preventDefault());
            typed.addEventListener('click', () => { write(text); input.focus({ preventScroll: true }); });
            const out = el('div', 'con-entry__answer');
            const show = (good, answer_) => {
                e.classList.remove('is-waiting');
                e.classList.toggle('is-bad', !good);
                out.replaceChildren(...answer_.replace(/^error: /, '').split('\n').map(columns));
                log.scrollTop = log.scrollHeight;
            };
            add(e, head, out);
            if (words_ === undefined) { e.classList.add('is-waiting'); out.textContent = '…'; } else show(ok, words_);
            log.append(e);
            return show;
        }
        function run(text) {
            const show = entry('14:33', text, true);
            if (history[history.length - 1] !== text) history.push(text);
            log.scrollTop = log.scrollHeight;
            const a = answer(text);
            // Help and Local commands answer at once; the rest wait for the server.
            if (/^help\b/i.test(text)) show(a.ok, a.text); else setTimeout(() => show(a.ok, a.text), 180);
        }

        // ── The line ──
        function write(text, caret = text.length) {
            input.value = text;
            input.setSelectionRange(caret, caret);
            Object.assign(s, { pick: -1, shut: false });
            refresh();
        }
        const best = () => s.found.items[s.pick >= 0 ? s.pick : 0];
        const listed = () => !s.shut && s.found.items.length > 0;
        function accept(item) {
            const { from, to, command, arg, at, mode } = s.found;
            const value = /\s/.test(item.value) ? `"${item.value}"` : item.value;
            const after = input.value.slice(to);
            const args = item.command ? item.command.modes || item.command.args : item.mode ? item.mode.args : (mode ? mode.args : command.args).slice(at + 1);
            const more = args.length > 0 || (arg && arg.kind === 'R');
            const text = input.value.slice(0, from) + value + (more && !/^\s/.test(after) ? ' ' : '');
            write(text + after, text.length + (more && /^\s/.test(after) ? 1 : 0));
        }
        function submit() {
            const text = input.value.trim();
            if (!text) return;
            const c = check(text);
            // What can't work stays in the line to be put right, instead of costing a trip and a retype.
            if (c.error || c.missing) {
                strip.classList.remove('is-refused');
                void strip.offsetWidth;
                strip.classList.add('is-refused');
                return;
            }
            s.back = -1;
            write('');
            run(text);
        }
        // Up is the past, in the log above the line; down is the list below it. Typed letters narrow the past.
        function move(step) {
            if (s.back < 0 && (step > 0 || s.pick >= 0) && listed()) {
                s.pick = Math.min(s.found.items.length - 1, Math.max(-1, s.pick + step));
                refresh(true);
                return;
            }
            if (s.back < 0) { if (step > 0) return; s.draft = input.value; }
            const past = [...new Set(history.slice().reverse())].filter(h => h.toLowerCase().startsWith(s.draft.toLowerCase()) && h !== s.draft);
            const back = Math.min(past.length - 1, s.back - step);
            if (back === s.back) return;
            const draft = s.draft;
            write(back < 0 ? draft : past[back]);
            Object.assign(s, { back, draft, shut: back >= 0 });
            refresh(true);
        }

        function refresh(keep) {
            const text = input.value;
            if (!keep) s.found = complete(text, input.selectionStart, history.map(h => h.split(' ')[0]).reverse());
            const { items, typed, command, mode, arg, at } = s.found;
            // Nothing to offer once the only match is typed out.
            if (!keep && items.length && typed && items[0].value.toLowerCase() === typed.toLowerCase() && (items.length === 1 || items[0].rank === 0 && !items[1].value.toLowerCase().startsWith(typed.toLowerCase()))) s.found.items = [];
            const c = check(text);
            // The word at the caret isn't wrong while something in the list would finish it.
            const typing = w => listed() && w.from === s.found.from;
            painted(paint, text, c.marks.map(m => (m.kind === 'bad' && typing(m) ? { ...m, kind: 'part' } : m)));
            const top = listed() && best();
            const atEnd = input.selectionStart === text.length;
            ghost.textContent = top && atEnd && typed && top.value.toLowerCase().startsWith(typed.toLowerCase()) ? top.value.slice(typed.length) : '';
            paint.append(ghost);

            const bad = c.error && !c.marks.some(m => m.kind === 'bad' && typing(m));
            state.className = 'con-line__state' + (c.empty ? '' : bad ? ' is-bad' : c.missing || c.error ? '' : ' is-ready');
            state.replaceChildren(...(c.empty ? [] : bad ? [icon('x')] : c.missing || c.error ? [] : [el('span', 'con-key', 'Enter'), icon('check')]));

            // The strip: the keys while the line is empty, then the command's arguments with the one being typed lit.
            strip.replaceChildren();
            strip.classList.remove('is-refused');
            if (!command) {
                if (bad) add(strip, add(el('span', 'con-strip__bad'), icon('warn'), c.error));
                else [['Tab', 'complete'], ['↑', 'earlier lines'], ['↓', 'pick from the list'], ['Esc', 'close']].forEach(([k, w]) => add(strip, add(el('span', 'con-hint'), el('span', 'con-key', k), w)));
            } else {
                const sig = add(el('div', 'con-sig'), el('span', 'con-sig__name', command.name + (mode ? ' ' + mode.name : '')));
                if (command.modes && !mode) add(sig, el('span', 'con-sig__arg' + (s.found.picksMode ? ' is-on' : ''), command.modes.map(m => m.name).join(' | ')));
                (mode ? mode.args : command.args).forEach((a, i) => add(sig, el('span', 'con-sig__arg' + (a.optional ? ' is-optional' : '') + (arg && at === i ? ' is-on' : ''), signature(a))));
                const takes = arg && (arg.ranged ? `${arg.min} to ${arg.max}` : { T: 'me, nearest, a player or a creature', I: 'a whole number', F: 'a number', M: 'an item or a body', R: 'the rest of the line', X: 'text' }[arg.kind]);
                add(strip, sig, el('span', 'con-grow'), bad ? add(el('span', 'con-strip__bad'), icon('warn'), c.error)
                    : takes ? el('span', 'con-strip__takes', takes) : el('span', 'con-strip__takes', (mode || command).text));
            }

            pop.replaceChildren();
            pop.classList.toggle('is-open', !!listed());
            if (!listed()) return;
            const picked = Math.max(0, s.pick);
            s.found.items.slice(0, 60).forEach((it, i) => {
                const row = el('div', 'con-row' + (i === picked ? (s.pick >= 0 ? ' is-picked' : ' is-first') : '') + (it.command ? ' con-row--' + it.command.category : ''));
                const args = it.command ? (it.command.modes ? it.command.modes.map(m => m.name).join(' | ') : it.command.args.map(signature).join(' ')) : it.mode ? it.mode.args.map(signature).join(' ') : '';
                add(row, icon(it.icon), lit(it.value, it.hits), args && el('span', 'con-row__args', args), el('span', 'con-grow'), it.note && el('span', 'con-row__note', it.note),
                    i === picked && el('span', 'con-key', s.pick >= 0 ? 'Enter' : 'Tab'));
                row.addEventListener('mousedown', e => { e.preventDefault(); accept(it); });
                pop.append(row);
            });
            const on = pop.children[picked];
            pop.scrollTop = Math.max(0, on.offsetTop + on.offsetHeight + 4 - pop.clientHeight);
        }
        const open = on => { s.closed = !on; root.classList.toggle('is-closed', s.closed); if (on) input.focus({ preventScroll: true }); else input.blur(); };

        input.addEventListener('input', () => { Object.assign(s, { pick: -1, shut: false, back: -1 }); refresh(); });
        input.addEventListener('keyup', e => { if (/^(ArrowLeft|ArrowRight|Home|End)$/.test(e.key)) refresh(); });
        input.addEventListener('mouseup', () => refresh());
        input.addEventListener('keydown', e => {
            const end = input.selectionStart === input.value.length;
            const keys = {
                Tab: () => { if (listed()) accept(best()); },
                ArrowRight: end && ghost.textContent && (() => accept(best())),
                ArrowDown: () => move(1),
                ArrowUp: () => move(-1),
                Enter: () => { if (s.pick >= 0 && listed()) accept(best()); else submit(); },
                Escape: () => { if (listed()) { s.shut = true; s.pick = -1; refresh(true); } else open(false); },
                F12: () => open(false),
                PageUp: () => { log.scrollTop -= log.clientHeight * 0.8; },
                PageDown: () => { log.scrollTop += log.clientHeight * 0.8; },
                l: e.ctrlKey && (() => log.replaceChildren()),
            };
            e.stopPropagation(); // the page has keys of its own
            if (!keys[e.key]) return;
            e.preventDefault();
            keys[e.key]();
        });

        const tall = iconButton('arrow', 'Taller or shorter', () => { root.classList.toggle('is-tall'); log.scrollTop = log.scrollHeight; });
        tall.classList.add('con-btn--tall');
        add(root,
            add(el('div', 'con-panel'),
                add(el('div', 'con-head'), icon('terminal', 'con-head__icon'), el('span', 'con-head__title', 'Console'), add(el('span', 'con-role'), icon('verified'), 'ServerOwner'), el('span', 'con-grow'),
                    iconButton('trash', 'Clear (Ctrl+L)', () => log.replaceChildren()), tall, iconButton('x', 'Close (F12)', () => open(false))),
                log, line, strip),
            pop);
        const reopen = add(el('button', 'con-reopen'), el('span', 'con-key', 'F12'), 'open the console');
        reopen.type = 'button';
        reopen.addEventListener('click', () => open(true));
        root.addEventListener('mousedown', e => { if (!e.target.closest('input, button, .con-log')) e.preventDefault(); });
        line.addEventListener('mousedown', () => setTimeout(() => input.focus({ preventScroll: true })));

        root.classList.toggle('is-tall', !!preset.tall);
        LOG.forEach(l => entry(...l));
        (preset.runs || []).forEach(run);
        write(preset.line);
        if (preset.pick !== undefined) { s.pick = preset.pick; refresh(true); }
        const host = add(el('div', 'con-host'), root, reopen);
        // Ready to type, without moving the page.
        requestAnimationFrame(() => {
            log.scrollTop = preset.tall ? log.lastChild.offsetTop - 4 : log.scrollHeight;
            refresh(true);
            if (host.isConnected && host.offsetParent && !host.closest('.gp-still, #pending')) input.focus({ preventScroll: true });
        });
        return host;
    }

    // ══ The bible's page ════════════════════════════════════════════════════
    const state = (id, label, note) => ({ id, label, crop: FRAME, world: 'world', img: null, note,
        roots: [{ t: 'TemplateContainer', c: ['n-stage', 'n-stage--fill'], free: true, k: [], r: FRAME, sh: [] }] });
    window.GP_TREES[ID] = [
        state('open', 'just opened', 'Type in it: the commands and their arguments are the game’s, the players and answers are made up. Up steps through earlier lines.'),
        state('command', 'a command', 'Typing `he`. The grey letters are what Tab adds. The list puts names that start with it first, then the ones you used last.'),
        state('target', 'who', 'After `heal `: you, the nearest person, everyone online, then creatures. The strip lights the argument you’re on.'),
        state('item', 'an item', 'Typing `spawn oxy`: any part of a name finds it.'),
        state('picked', 'picking with the arrows', 'Down goes into the list; Enter then takes the row instead of running the line.'),
        state('wrong', 'a mistake', '`lots` isn’t a number: it is red before you press Enter, and Enter keeps the line so you can fix it.'),
        state('help', 'help, taller', 'The help list in a font where the columns line up, in the taller size.'),
    ];
    const render = window.GpRender.render;
    window.GpRender.render = (canvas, state_, surface) => {
        const out = render(canvas, state_, surface);
        const stage = surface.id === ID && canvas.querySelector('.n-stage');
        if (stage) stage.replaceChildren(build(state_.id));
        return out;
    };
    window.DevConsole = { complete, check, words, match }; // for checks
})();

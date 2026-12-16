/*
 * SS3D UI bible: what the redraw adds on top of the shipped tree: shorter wording, icons, category colours, a few
 * rows merged to save height, and the parts drawn from scratch (widgets.js). Applied to each drawn state.
 *
 * This is the port's list of content changes: every string here changes in UXML or C#, every icon is a new element with
 * a background image, every `data-cat` a USS class, and each merge a small tree change. Icons are the project's own
 * (Heroicons, and game-icons.net under CC BY 3.0, which the game already credits for its job icons).
 */
window.GpDress = (() => {
    'use strict';

    // ══ Icons ═══════════════════════════════════════════════════════════════
    const EXT = 'Assets/Art/Icons/External/';
    const HERO = 'Assets/Art/Icons/Heroicons/Outline/';
    const SOLID = 'Assets/Art/Icons/Heroicons/Solid/';
    const game = p => EXT + p + '.svg';
    const hero = n => HERO + n + '.png';
    const ICONS = {
        // power
        bolt: game('sbed/electric'), battery: game('priorblue/battery-75'), plug: game('delapouite/plug'), grid: game('delapouite/power-generator'),
        bulb: game('lorc/light-bulb'), wrench: game('sbed/wrench'),
        cutters: game('delapouite/bolt-cutter'), multitool: game('lorc/lightning-spanner'), screwdriver: game('lorc/screwdriver'),
        gloves: game('delapouite/gloves'), zap: game('lorc/lightning-arc'),
        // atmos
        gauge: game('delapouite/speedometer'), thermo: game('lorc/thermometer-scale'), wind: game('lorc/whirlwind'), fan: game('delapouite/computer-fan'),
        valve: game('delapouite/valve'), pipe: game('delapouite/pipes'), gas: game('lorc/poison-gas'), mask: game('skoll/gas-mask'),
        molecule: game('skoll/molecule'), cube: hero('Cube'), filter: hero('Filter'),
        // medical
        heartOrgan: game('delapouite/heart-beats'), heartSolid: SOLID + 'Heart.png', chevronSolid: SOLID + 'ChevronRight.png', brain: game('lorc/brain'), lungs: game('delapouite/lungs'),
        liver: game('delapouite/liver'), blood: game('skoll/blood'), drop: game('lorc/drop'), biohazard: game('lorc/biohazard'),
        medkit: game('sbed/medical-pack'), pills: game('delapouite/medicine-pills'), vial: game('sbed/vial'), brute: game('lorc/punch-blast'),
        burn: game('carl-olsen/flame'),
        // round, people, security
        skull: game('sbed/death-skull'), trophy: game('lorc/trophy'), ghost: game('lorc/ghost'), crown: game('lorc/crown'),
        badge: game('andymeneely/police-badge'), pistol: game('skoll/glock'), bomb: game('lorc/time-bomb'), vest: game('skoll/kevlar-vest'),
        dice: game('delapouite/dice-six-faces-five'), users: hero('Users'), user: hero('User'),
        // trade and goods
        crystal: game('lorc/crystal-cluster'), cart: game('delapouite/shopping-cart'), box: game('delapouite/cardboard-box'),
        food: game('rihlsul/chocolate-bar'), water: game('sbed/water-drop'), soda: game('guard13007/soda-can'), cigarette: game('delapouite/cigarette'),
        candy: game('delapouite/candy-canes'), coffee: game('delapouite/coffee-cup'), backpack: game('delapouite/backpack'), belt: game('lucasms/belt'),
        weight: game('delapouite/weight'),
        // comms and intent
        antenna: game('lorc/aerial-signal'), megaphone: game('delapouite/megaphone'), fist: game('skoll/fist'), palm: game('skoll/open-palm'),
        door: game('delapouite/door'), gears: game('lorc/gears'), bug: game('delapouite/ladybug'), mouse: game('delapouite/mouse'),
        target: game('delapouite/crosshair'),
        // interface
        lock: hero('LockClosed'), unlock: hero('LockOpen'), card: hero('Identification'), key: hero('Key'), check: hero('Check'),
        checkCircle: hero('CheckCircle'), x: hero('X'), xCircle: hero('XCircle'), warn: hero('Exclamation'), alert: hero('ExclamationCircle'),
        info: hero('InformationCircle'), minus: hero('MinusCircle'), ban: hero('Ban'), clock: hero('Clock'), pause: hero('Pause'),
        search: hero('Search'), arrow: hero('ArrowRight'), swap: hero('SwitchHorizontal'), hand: hero('Hand'), trash: hero('Trash'),
        save: hero('Save'), send: hero('PaperAirplane'), folder: hero('FolderOpen'), link: hero('ExternalLink'), refresh: hero('Refresh'),
        chat: hero('ChatAlt2'), camera: hero('Camera'), plus: hero('Plus'), pencil: hero('PencilAlt'), mute: hero('VolumeOff'),
        sliders: hero('Adjustments'), list: hero('ClipboardList'), checklist: hero('ClipboardCheck'), chip: hero('Chip'),
        click: hero('CursorClick'), bag: hero('ShoppingBag'), pie: hero('ChartPie'), verified: hero('BadgeCheck'), beaker: hero('Beaker'),
        grid4: hero('ViewGrid'), cake: hero('Cake'), power: game('lord-berandas/power-button'),
        coins: game('delapouite/coins'), truck: game('delapouite/hand-truck'), crate: game('delapouite/cargo-crate'),
        mortar: game('delapouite/mortar'), dna: game('lorc/dna1'), reactor: game('sbed/reactor'), wheel: game('delapouite/ship-wheel'),
        robot: game('lorc/vintage-robot'), cctv: game('delapouite/cctv-camera'),
        // airlock
        hazard: game('lorc/hazard-sign'), stopwatch: game('lorc/stopwatch'),
        // abilities
        teleport: game('lorc/teleport'),
        // admin inspector
        cursor: game('delapouite/arrow-cursor'), hatch: game('delapouite/floor-hatch'), gib: game('lorc/bloody-stash'),
        explode: game('lorc/explosion-rays'), back: hero('ArrowLeft'), chevron: hero('ChevronDown'), undo: hero('Reply'),
        eye: hero('Eye'), copy: hero('ClipboardCopy'), duplicate: hero('Duplicate'),
    };
    const src = name => '../../../../' + encodeURI(ICONS[name]);

    function icon(name, cls) {
        const i = document.createElement('i');
        i.className = 'gp-icon' + (cls ? ' ' + cls : '');
        i.dataset.glyph = name;
        if (ICONS[name]) i.style.webkitMaskImage = i.style.maskImage = `url("${src(name)}")`;
        return i;
    }

    // ══ Helpers ═════════════════════════════════════════════════════════════
    const runOf = e => e.querySelector(':scope > .u-text__run');
    const textOf = e => (e ? (runOf(e) || e).textContent.trim() : '');
    const raw = e => e.dataset.raw || textOf(e);
    const all = (root, sel) => [...root.querySelectorAll(sel)];
    const hide = e => e.classList.add('gp-hide');
    const span = (cls, text) => {
        const s = document.createElement('span');
        s.className = cls;
        if (text != null) s.textContent = text;
        return s;
    };

    function setText(e, text) {
        const run = runOf(e);
        if (!run) return;
        if (e.dataset.raw == null) e.dataset.raw = run.textContent.trim();
        if (text === null) hide(e);
        else run.textContent = text;
    }

    // An icon inside a label, before (or after) its text; the label lays them in a row.
    function mark(e, name, { end = false, cls } = {}) {
        if (!e || !ICONS[name] || e.querySelector(':scope > .gp-icon')) return;
        e.classList.add('gp-icontext');
        const i = icon(name, cls);
        if (end) e.append(i);
        else e.prepend(i);
        return i;
    }

    // The element's text replaced by an icon alone.
    function swap(e, name, cls) {
        if (!e) return;
        if (e.dataset.raw == null) e.dataset.raw = textOf(e);
        e.classList.add('gp-icontext', 'gp-icononly');
        const run = runOf(e);
        if (run) run.hidden = true;
        e.prepend(icon(name, cls));
    }

    // ══ Wording: selector → what its text becomes (a map of exact strings, or a function; null hides it) ══════════════
    const COPY = [
        ['.diegetic-device-shell__model-label', t => t.split(' · ')[0]],
        ['.connection-status-row__status', t => t
            .replace(/^WIRED · (ATMOS|POWER) NET.*$/i, (m, n) => (n.toUpperCase() === 'ATMOS' ? 'Atmos net' : 'Power net'))
            .replace(/^WIRED · PIPE NET · PORT (\w+)$/i, 'Pipe $1').replace(/^WIRED · DATA CABLE · PORT (\w+)$/i, 'Cable $1')
            .replace(/^Supply line · (\d+) segments$/i, 'Line · $1')],
        ['.connection-status-row__readout', {
            '4 devices linked': '4 devices', 'GRID FEED NOMINAL': 'Grid OK', 'LOAD EXCEEDS SUPPLY': 'Overload',
            'NO GRID INPUT': 'No grid', '7 of 9 items stocked': '7/9',
        }],
        ['.glanceable-status-chip__headline, .smes-status-banner__headline', {
            'ATMOSPHERE NOMINAL': 'Nominal', 'PLASMA FIRE DETECTED': 'Plasma fire', 'ROOM POWERED': 'Powered',
            'Running on Battery': 'On battery', 'SCRUBBING NORMALLY': 'Scrubbing', 'Filtering Normally': 'Filtering',
            'Mixing Normally': 'Mixing', 'Pumping Normally': 'Pumping', 'Line Nominal': 'Nominal', 'SMES Online': 'Online',
            'SMES Offline': 'Offline', 'CONTAMINANTS RISING': 'Contaminants',
        }],
        ['.glanceable-status-chip__right, .smes-status-banner__connection-text', {
            'All readings within safe tolerance.': null, 'CO2 above threshold — scrubbers advised.': 'Run scrubbers',
            'Evacuate — panic siphon advised.': 'Evacuate', 'Grid link nominal — both connections healthy.': null,
            'Input down — serving from storage.': 'Input down', 'Distribution grid drawing more than input supplies.': 'Draw > input',
            'Both links down — unit in protective shutdown.': 'Shut down', 'Pulling from pipe network.': 'From pipes',
            'Pushing to pipe network.': 'To pipes', 'Pressure equalized.': null, 'Valve unresponsive.': 'No response',
            'Selected gases diverted to filter outlet.': null, 'Filter outlet full — empty or reroute to resume.': 'Outlet full',
            'Powered off — no throughput.': null, 'Room mix within safe tolerance.': null, 'No filtering active — room mix stable.': null,
            'Intake exceeds scrub capacity.': 'Over capacity', 'Filter jammed — no throughput.': 'Jammed',
            'Outlet held at target pressure.': null, 'Mixer stopped — ratio cannot be held.': 'Ratio lost',
            'Outlet pressure within target range.': null, 'Insufficient inlet supply to reach target.': 'Low supply',
            'Relief valve unresponsive — outlet exceeds target.': 'Relief stuck', 'Pressure and mix within station spec.': null,
            'Line near rupture rating — vent or bleed downstream.': 'Vent or bleed',
            'Plasma above 1% — check upstream filters.': 'Check filters', 'Negligible gas in pipe segment.': null,
        }],
        ['.panel-section__header-title, .panel-section__header', {
            'Room Readouts': 'Room', 'Preset Modes': 'Mode', 'Connected Devices': 'Devices', 'ID Reader': 'ID',
            'Power Flow': 'Power', 'Connected Systems': 'Breakers', 'Storage & Flow': 'Storage', 'Input / Output Controls': 'Rates',
            'Room Gas Readout': 'Room gas', 'Scrubber Controls': 'Controls', 'Pressure Readouts': 'Pressure',
            'Filter Controls': 'Controls', 'Mixer Controls': 'Controls', 'Pump Controls': 'Controls', 'Vent Controls': 'Controls',
            'Line Conditions': 'Line', 'Select Item': 'Items', 'Console Status': 'Status', 'Department Access': 'Departments',
            'Cross-Cutting Access': 'Other', 'Anatomical Vitals Monitor': 'Vitals', 'Hardware Overview': 'Hardware',
            'Inventory Slot': 'Slot',
        }],
        ['.air-alarm-mode-locked-hint, .pump-gated-hint, .vent-gated-hint, .gas-gated-hint, .scrubber-gated-hint', () => 'Locked'],
        ['.preset-mode-button__title', { 'Off / None': 'Off', 'Panic Siphon': 'Panic', 'Repressurize': 'Pressurize' }],
        ['.air-alarm-device-detail__vent-hint', { 'External pressure target': 'External' }],
        ['.atmos-id-reader-row__status', { 'Access Confirmed': 'Unlocked', 'No compatible ID read': 'Locked' }],
        ['.atmos-id-reader-row__sub', t => (/medical/i.test(t) ? 'Needs a medical ID' : null)],
        ['.steel-button__control', {
            'Lock Terminal': 'Lock', 'Read ID Card': 'Read ID', 'Swipe ID Card': 'Swipe ID', 'Run Diagnostic': 'Diagnose',
            'Next line': 'Next',
        }],
        ['.access-gate-panel__headline', { 'NO ID INSERTED': 'Locked', 'Access Denied': 'Denied' }],
        ['.apc-shed-hint', () => 'Off sheds load · keep Lighting on'],
        ['.diagnostics-list__text', {
            'NO FAULTS DETECTED.': 'No faults', 'Grid supply below connected load.': 'Supply below load',
            'Shut off a system to reduce draw.': 'Shed a system', 'No grid input detected. Check upstream cable / SMES.': 'No grid · check cable / SMES',
            'Battery critical — equipment auto-disabled.': 'Equipment auto-off',
        }],
        ['.toggle-switch__label', { ENABLED: 'On', DISABLED: 'Off' }],
        ['.pressure-flow-readout__node-title', { 'Room (external)': 'Room', 'Pipe network (internal)': 'Pipes' }],
        ['.pump-flow-status-label', { 'Flow status': 'Flow' }],
        ['.pump-flow-status-value', t => t.replace(/^(Flowing|Restricted|Uncontrolled) — /, '')],
        ['.vent-target-title, .pump-target-title, .gas-target-title', { 'Internal target pressure': 'Target', 'Target outlet pressure': 'Target', 'Set flow rate': 'Rate' }],
        ['.filter-gases__title, .scrubber-filter-title', () => 'Filter'],
        ['.filter-gases__registry', t => t.replace(/^(\d+) types · (\d+) filtered$/, '$2 / $1')],
        ['.gas-meter-registry', t => t.replace(/^(\d+) of (\d+) types present$/, '$1 / $2')],
        ['.mixer-ratio__title', () => 'Ratio'],
        ['.smes-power-flow-row__node', { 'STATION GRID': 'Grid', DISTRIBUTION: 'Distro' }],
        ['.rate-control__stepper-hint', () => 'Max'],
        ['.dispense-tray__title', () => 'Tray'],
        ['.dispense-tray__empty', () => 'Empty'],
        ['.product-card__qty', { 'ID REQUIRED': 'ID' }],
        ['.product-card__qty', t => t.replace(/^x /, '×')],
        ['.device-identity-block__subtitle', t => (t === 'Personnel Access Management' ? 'Access' : t.replace(/^Atmospherics Distro — /, ''))],
        ['.id-console__prompt', t => t.replace('Editing unlocked · Head of Personnel', 'Unlocked · HoP')],
        ['.toggle-pill__button', { ENABLED: 'On', DISABLED: 'Off' }],
        ['.health-scan-header__title', t => t.replace(/^VITALS SCAN — /, '')],
        ['.health-scan-header__sub', { 'Live Scan · Full Body': 'Live', 'Out of Range · Last Reading': 'Last reading' }],
        ['.status-badge__label', { 'CRITICAL — UNCONSCIOUS': 'Unconscious' }],
        ['.health-scan-wounds__empty', { 'No wounds detected': 'No wounds' }],
        ['.uplink__owner', t => t.replace(/^Operative (\S+) · .*$/, 'Op. $1')],
        ['.uplink__panel-readout', t => t.replace(/^(\d+) of (\d+) affordable$/, '$1 / $2').replace(/^(\d+) purchases · (\d+) TC spent$/, '$2 TC spent')],
        ['.uplink__detail-hint', t => (/^Pick an item/.test(t) ? 'Pick an item · one click buys' : null)],
        ['.uplink__spent', t => t.replace(/^(\d+) of (\d+) TC spent$/, '$1 / $2 spent')],
        ['.uplink__kicker', { TELECRYSTALS: 'Crystals' }],
        ['.uplink__fact-key', { 'After purchase': 'After' }],
        ['.uplink__banner-kicker', { 'PURCHASE REFUSED': 'Refused' }],
        ['.uplink__banner-text', { 'Not enough telecrystals.': 'Not enough TC' }],
        ['.uplink__delivery-empty', () => 'Nothing yet'],
        ['.uplink__col-after', { 'BALANCE AFTER': 'Left' }],
        ['.character-examine-window__hint', t => t.replace('Click a slot to take', 'Take').replace(/^Taking: /, 'Taking ')],
        ['.comms-overflow-chip__label', t => t.replace(/^(\+\d+) .*$/, '$1')],
        ['.storage-panel__slot-count', t => t.replace(/ SLOTS$/i, '')],
        ['.main-hud-notice', { 'You don\'t have permission to open the map editor.': 'No map editor access' }],
        ['[data-name="construction-ghost-label"]', t => t.replace(/ Steel sheet$/, '').replace(' · ', ' ').replace(/^Not enough$/, 'Need steel')],
        ['[data-name="respawn-prompt-label"]', t => t.replace(/^You died\. Respawn in /, 'Respawn in ').replace(/^You died\.$/, 'You died')],
        ['.round-end__countdown', t => t.replace('Returning to lobby in', 'Lobby').replace('Lobby in', 'Lobby').replace('Held by an admin', 'Held')],
        ['.round-end__fate-who', t => t.split(' · ').pop().replace(/^./, c => c.toUpperCase())],
        ['.round-end__section-head .round-end__terminal', t => t.replace(/^(\d+) of (\d+) alive$/, '$1 / $2')],
        ['.round-end__hint', t => t.replace(/^Collapse · .*$/, 'Collapse')],
        ['.bug-report__secondary', t => t.replace(/^ROUND (#\d+) · CAPTURED AT /, '$1 · ')],
        ['.bug-report__heading', { 'WHAT HAPPENED': 'Details', 'LOGGED AUTOMATICALLY': 'Auto-logged' }],
        ['.bug-report .unity-toggle__text, .bug-report__toggle .u-Label', t => t.replace('The game crashed or froze', 'Crashed or froze')
            .replace(/^Include current map \((\w+).*\)$/, 'Attach map ($1)')],
        ['.bug-report__small', t => t.replace('Screenshot · taken when you pressed F8', 'Screenshot · F8').replace(/^Bug report saved \(round \d+\)\. Thanks!$/, 'Saved · thanks!')],
        ['.bug-report__mono', t => t.replace(/^(\d+) FIELDS · SHOW \+$/, '$1 fields +').replace(/^HIDE −$/, 'Hide −')],
        ['.bug-report__button', { 'SEND REPORT': 'Send', 'SAVE REPORT': 'Save', 'OPEN REPORT FOLDER': 'Folder', 'OPEN GITHUB ISSUE': 'GitHub', 'ADD BACK': 'Add back' }],
        ['.bug-report__saved-label', { 'Report saved to': 'Saved to' }],
        ['.bug-report__saved-hint', () => 'or share it on Discord'],
        ['.bug-report__warning', t => t.replace('You can send another report in', 'Next report in')],
        ['.armed-interaction-chip__label', t => t.replace(' - choose a target', ' · pick a target')],
        ['.cargo__title', () => 'Supply'],
        ['.cargo__location', t => t.split(' — ')[0]],
        ['.cargo__kicker', () => 'Budget'],
        ['.cargo__rule', t => t.replace(/^Orders over (\d+) cr need approval by a (\w+) ID\.$/, 'Over $1: $2 ID')],
        ['.cargo__tab-count--attention', t => t.replace(/ pending$/, '')],
        ['.cargo__card-cost', t => t.replace(/ cr$/i, '')],
        ['.cargo__arrives', t => t.replace(/^arrives in /i, '')],
        ['.cargo__banner-kicker', { REFUSED: 'Refused' }],
        ['.cargo__banner-text', { 'Only a Command ID may approve this order.': 'Command ID only' }],
        ['.cargo__power-notice', () => 'No power'],
        ['.cargo__colhead', { 'ORDERED BY': 'BY', 'DECIDED BY': 'DECIDED', BALANCE: 'LEFT' }],
        ['.cargo__badge--approval', () => 'APPROVAL'],
        ['.cargo__badge--lock', t => t.replace(/^Locked: (?:orderer or )?/i, '').toUpperCase()],
    ];

    // Whole parts the redraw drops: they repeat what an icon, a title or the header already says.
    const DROP = [
        '.device-footer', '.air-alarm-gas-section-title', '.preset-mode-button__description', '.air-alarm-device-detail__power-caption',
        '.atmos-power-caption', '.gas-power-caption', '.gas-filter-row__name', '.gas-composition-row__name', '.access-gate-panel__sub',
        '.glanceable-status-chip .status-badge', '.smes-status-banner .status-badge', '.smes-section-title', '.health-scan-hint',
        '.uplink__footer-text', '.uplink__buy-reason:not(.uplink__buy-reason--warn):not(.uplink__buy-reason--amber)',
        '.intent-hint__label', '.storage-panel__weight-caption', '.round-end__objective-label', '.round-end__result > .round-end__arcade',
        '.bug-report__optional', '.bug-report__hint:not(.bug-report__saved-hint)', '.bug-report__attachment-copy .bug-report__muted',
        '.cargo__panel-header',
    ];

    // ══ Categories: what a thing is, in colour (skin tokens --ui-cat-*) ═════════════════════════════════════════════
    const SHELLS = {
        apc: ['bolt', 'power'], smes: ['battery', 'power'], 'air-alarm': ['wind', 'atmos'], scrubber: ['filter', 'atmos'],
        vent: ['fan', 'atmos'], filter: ['filter', 'atmos'], mixer: ['pipe', 'atmos'], pump: ['valve', 'atmos'], meter: ['gauge', 'atmos'],
        'health-scanner': ['heartOrgan', 'medical'], vending: ['cart', 'trade'], uplink: ['skull', 'danger'], idc: ['card', 'access'],
        parts: ['chip', 'access'], cargo: ['crate', 'cargo'],
        chem: ['beaker', 'medical'], grinder: ['mortar', 'medical'], press: ['pills', 'medical'], fab: ['gears', 'access'],
        clone: ['dna', 'medical'], reactor: ['reactor', 'power'], helm: ['wheel', 'access'], laws: ['robot', 'access'], airlock: ['door', 'access'],
    };
    const TITLES = {
        Room: ['gauge', 'atmos'], 'Room gas': ['gas', 'atmos'], Controls: ['sliders', 'atmos'], ID: ['card', 'access'], Mode: ['sliders', 'atmos'],
        Devices: ['chip', 'atmos'], Power: ['bolt', 'power'], Battery: ['battery', 'power'], Diagnostics: ['checklist', 'power'],
        Breakers: ['plug', 'power'], Storage: ['battery', 'power'], Rates: ['sliders', 'power'], Pressure: ['gauge', 'atmos'],
        Line: ['pipe', 'atmos'], Composition: ['pie', 'atmos'], Items: ['bag', 'trade'], Status: ['verified', 'access'],
        Departments: ['users', 'access'], Other: ['key', 'access'], Vitals: ['heartOrgan', 'medical'], 'Shock & Wounds': ['brute', 'medical'],
        Hardware: ['chip', 'access'], Actions: ['click', 'access'], Slot: ['cube', 'access'],
    };
    const GAS = { O2: 'o2', Oxygen: 'o2', N2: 'n2', CO2: 'co2', Plasma: 'plasma', Toxins: 'toxins' };
    const PRODUCTS = {
        'Ration Bar': ['food', 'food'], 'Water Pouch': ['water', 'water'], 'Space Cola': ['soda', 'soda'], Cigarettes: ['cigarette', 'smoke'],
        'Multitool Battery': ['battery', 'power'], 'Analgesic Tablets': ['pills', 'medical'], 'Antitox Vial': ['vial', 'medical'],
        'Sugar Candy': ['candy', 'candy'], 'Coffee Grounds': ['coffee', 'coffee'],
    };
    const LEVELS = {
        Command: ['crown', 'command'], Security: ['badge', 'security'], Engineering: ['wrench', 'engineering'], Medical: ['medkit', 'medical'],
        Science: ['beaker', 'science'], Cargo: ['box', 'cargo'], Service: ['cake', 'service'], Maintenance: ['gears', 'engineering'],
        'External Airlocks': ['door', 'cargo'], Armoury: ['pistol', 'security'],
    };
    const UPLINK = { WEAPONS: ['pistol', 'weapons'], EXPLOSIVES: ['bomb', 'explosives'], WEARABLES: ['vest', 'wearables'], MEDICAL: ['medkit', 'medical'], LEDGER: ['list', 'ledger'] };
    const BUTTONS = {
        Lock: 'lock', 'Read ID': 'card', 'Swipe ID': 'card', Diagnose: 'search', Next: 'arrow', Take: 'hand', 'Scanning…': 'refresh',
    };
    // The cargo console's catalog categories and order states.
    const SUPPLY = { MEDICAL: ['medkit', 'medical'], ENGINEERING: ['wrench', 'engineering'], SECURITY: ['badge', 'security'], SUPPLIES: ['box', 'cargo'] };
    const ORDER_STATE = { pending: 'clock', approved: 'check', denied: 'x', delivered: 'box' };
    const CHIP_ICON = { success: 'checkCircle', warning: 'warn', danger: 'alert', info: 'info', neutral: 'minus' };
    const toneOf = e => ['success', 'warning', 'danger', 'info', 'neutral'].find(t => e.classList.contains('tone-' + t) || e.classList.contains('tone-bg-' + t));

    // ══ The steps ═══════════════════════════════════════════════════════════
    function words(root) {
        COPY.forEach(([selector, rule]) => all(root, selector).forEach(e => {
            const run = runOf(e);
            if (!run || run.querySelector('.gp-rich')) return;
            const t = run.textContent.trim();
            const next = typeof rule === 'function' ? rule(t) : Object.prototype.hasOwnProperty.call(rule, t) ? rule[t] : undefined;
            if (next !== undefined && next !== t) setText(e, next);
        }));
        DROP.forEach(selector => all(root, selector).forEach(hide));
    }

    // A looping set of chevrons where a readout says which way something flows.
    function flows(root) {
        all(root, '.power-flow-row__arrow, .smes-power-flow-row__glyph, .pressure-flow-readout__glyph, .gas-flow-row__glyph').forEach(e => {
            const glyph = textOf(e);
            if (glyph === '✕') swap(e, 'x', 'gp-flow__stop');
            else if (glyph === '→' || glyph === '←' || glyph === '⇄') {
                const run = runOf(e);
                run.hidden = true;
                const flow = span('gp-flow' + (glyph === '←' ? ' gp-flow--back' : '') + (glyph === '⇄' ? ' gp-flow--both' : ''));
                [0, 1, 2].forEach(i => {
                    const c = span('gp-flow__chevron');
                    c.style.setProperty('--i', i);
                    flow.append(c);
                });
                e.append(flow);
            }
        });
    }

    function machines(root) {
        all(root, '.diegetic-device-shell').forEach(shell => {
            const header = shell.querySelector('.diegetic-device-shell__chassis-header');
            if (!header) return;
            const key = Object.keys(SHELLS).find(k => shell.classList.contains('diegetic-device-shell--' + k))
                || (shell.classList.contains('uplink-interface') ? 'uplink' : shell.classList.contains('vending-interface') ? 'vending'
                    : shell.classList.contains('cargo-interface') ? 'cargo' : null);
            const model = header.querySelector('.diegetic-device-shell__model-label');
            const code = textOf(model);
            const [name, cat] = SHELLS[key || (/^IDC/.test(code) ? 'idc' : 'parts')];
            shell.dataset.cat = cat;
            const device = mark(model, name, { cls: 'gp-device' });
            // Power is an icon in its colour; the words stay only when something is wrong with it.
            const power = header.querySelector('.diegetic-device-shell__power-label');
            const light = header.querySelector('.diegetic-device-shell__power-group .status-dot');
            const lit = light && toneOf(light);
            if (power) {
                power.dataset.tone = { success: 'ok', warning: 'warn', danger: 'danger' }[lit] || 'ok';
                if (/^PWR OK$/i.test(textOf(power))) swap(power, 'power');
                else {
                    setText(power, textOf(power).replace(/^NO PWR$/i, 'No power'));
                    mark(power, 'power');
                }
            }
            // The connection line joins the chassis header: one row for the whole machine.
            const link = shell.querySelector('.connection-status-row');
            const group = header.querySelector('.diegetic-device-shell__power-group');
            if (link && group) {
                link.classList.add('gp-link');
                const dot = link.querySelector('.status-dot');
                if (dot) {
                    dot.append(icon('plug'));
                    dot.classList.add('gp-ping');
                }
                header.insertBefore(link, group);
            }
            // A fan turns while the machine moves gas.
            const chip = shell.querySelector('.glanceable-status-chip');
            const tone = chip && toneOf(chip);
            if (device && key === 'vent' || device && key === 'scrubber') {
                if (tone === 'success' || tone === 'info' || tone === 'warning') device.classList.add('gp-spin');
            }
            // Name and state share a line.
            const identity = shell.querySelector('.device-identity-block');
            const state = shell.querySelector('.glanceable-status-chip');
            if (identity && state && identity.nextElementSibling === state) {
                const row = document.createElement('div');
                row.className = 'gp-anc-row gp-title-row';
                identity.before(row);
                row.append(identity, state);
            }
        });

        all(root, '.glanceable-status-chip, .smes-status-banner').forEach(chip => {
            // Some states carry the neutral fill beside their own (the game then shows the state on the badge only,
            // which the redraw drops): the state's colour takes the chip.
            if (['success', 'warning', 'danger', 'info'].some(t => chip.classList.contains('tone-bg-' + t))) chip.classList.remove('tone-bg-neutral');
            const tone = toneOf(chip) || 'neutral';
            const headline = chip.querySelector('.glanceable-status-chip__headline, .smes-status-banner__headline');
            mark(headline, CHIP_ICON[tone], { cls: 'gp-chip-icon' });
        });

        all(root, '.panel-section__header-title, .panel-section__header').forEach(e => {
            const title = textOf(e);
            const match = TITLES[title];
            if (!match || !runOf(e)) return;
            mark(e, match[0]);
            (e.closest('.panel-section') || e).dataset.cat = match[1];
        });
        // The ID reader is one strip: the lock says what the header said.
        all(root, '.atmos-id-reader-row').forEach(row => {
            const section = row.closest('.panel-section');
            if (section) section.classList.add('gp-bare');
            const lock = row.querySelector('.atmos-id-reader-row__lock');
            if (lock) {
                lock.replaceChildren(icon(lock.classList.contains('tone-success') ? 'unlock' : 'lock'));
                lock.classList.add('gp-lock');
            }
        });

        all(root, '[data-name="power-toggle"]').forEach(toggle => {
            if (toggle.parentElement.querySelector(':scope > .gp-power')) return;
            toggle.before(icon('power', 'gp-power' + (toggle.classList.contains('toggle-switch--on') ? ' gp-power--on' : '')));
        });

        all(root, '.readout-metric-tile__label, .gas-meter-stat__label').forEach(e => {
            const t = textOf(e);
            const name = { Pressure: 'gauge', Temperature: 'thermo', Temp: 'thermo', Moles: 'molecule', Volume: 'cube' }[t];
            if (name) mark(e, name);
        });
        mark(root.querySelector('.gas-meter-pressure__label'), 'gauge');

        // Gases wear their own colour wherever they're listed.
        all(root, '.gas-bar-row, .gas-filter-row, .gas-composition-row, .compact-filter-toggle').forEach(row => {
            const label = row.querySelector('.gas-bar-row__label, .gas-filter-row__symbol, .gas-composition-row__symbol, .compact-filter-toggle__label');
            const gas = label && GAS[textOf(label)];
            if (gas) row.dataset.gas = gas;
        });

        all(root, '.preset-mode-button').forEach(button => {
            const title = button.querySelector('.preset-mode-button__title');
            const name = { Filtering: 'filter', Panic: 'warn', Pressurize: 'wind', Off: 'power' }[textOf(title)];
            if (name) mark(title, name);
        });
        all(root, '.connected-device-row__type').forEach(e => swap(e, /vent/i.test(raw(e)) ? 'fan' : 'filter'));

        all(root, '.power-flow-row__label').forEach(e => mark(e, /grid/i.test(textOf(e)) ? 'grid' : 'bulb'));
        all(root, '.apc-battery-state-header').forEach(e => mark(e, 'battery'));
        all(root, '.channel-row').forEach(row => {
            const name = textOf(row.querySelector('.channel-row__name'));
            const [glyph, cat] = { Lighting: ['bulb', 'power'], Equipment: ['wrench', 'access'], Environment: ['fan', 'atmos'] }[name] || ['plug', 'power'];
            const dot = row.querySelector('.channel-row__dot');
            if (dot) {
                dot.classList.add('gp-channel-icon');
                dot.append(icon(glyph, row.classList.contains('channel-row--off') || cat !== 'atmos' ? '' : 'gp-spin'));
            }
            row.dataset.cat = cat;
        });
        all(root, '.diagnostics-list__glyph').forEach(e => {
            const name = { '✓': 'checkCircle', '!': 'warn', '→': 'arrow', '✕': 'xCircle' }[textOf(e)];
            if (name) swap(e, name);
        });
        all(root, '.access-gate-panel__slot').forEach(slot => {
            if (!slot.querySelector('.gp-icon')) slot.append(icon('card'));
        });
        all(root, '.smes-power-flow-row__node').forEach(e => mark(e, { Grid: 'grid', SMES: 'battery', Distro: 'bulb' }[textOf(e)]));
        all(root, '.rate-control__title').forEach(e => mark(e, /input/i.test(textOf(e)) ? 'grid' : 'bulb'));
        mark(root.querySelector('.apc-shed-hint'), 'info');
        all(root, '.pump-flow-status-value').forEach(e => mark(e, /no flow/i.test(textOf(e)) ? 'minus' : 'wind'));
        all(root, '.smes-charge-trend').forEach(e => mark(e, /drain|critical/i.test(textOf(e)) ? 'arrow' : 'minus', { cls: /drain|critical/i.test(textOf(e)) ? 'gp-down' : '' }));

        all(root, '.steel-button__control').forEach(e => {
            const t = textOf(e);
            const name = BUTTONS[t] || (/^Buy/.test(t) ? 'cart' : null);
            const i = name && mark(e, name);
            if (i && t === 'Scanning…') i.classList.add('gp-spin');
        });

        all(root, '.product-card').forEach(card => {
            const [name, cat] = PRODUCTS[textOf(card.querySelector('.product-card__name'))] || [];
            if (!name) return;
            card.dataset.goods = cat;
            const glyph = card.querySelector('.inventory-slot__unknown-glyph');
            if (glyph) swap(glyph, name);
        });
        all(root, '.dispense-tray__row').forEach(row => {
            const [name, cat] = PRODUCTS[textOf(row.querySelector('.dispense-tray__item-name'))] || [];
            if (!name) return;
            row.dataset.goods = cat;
            const glyph = row.querySelector('.inventory-slot__unknown-glyph');
            if (glyph) swap(glyph, name);
        });
        mark(root.querySelector('.dispense-tray__title'), 'box');
        mark(root.querySelector('.action-log__title'), 'list');

        all(root, '.id-console__level-row').forEach(row => {
            const label = row.querySelector('.id-console__level-name');
            const [name, dept] = LEVELS[textOf(label)] || [];
            if (!name) return;
            row.dataset.dept = dept;
            mark(label, name);
        });
        all(root, '.toggle-pill__button').forEach(e => mark(e, e.classList.contains('toggle-pill__button--on') ? 'check' : 'x'));
        mark(root.querySelector('.id-console__prompt'), 'unlock');
        mark(root.querySelector('.id-console__target'), 'user');
    }

    function uplink(root) {
        all(root, '.uplink__tab').forEach(tab => {
            const label = tab.querySelector('.uplink__tab-label');
            const [name, cat] = UPLINK[textOf(label).toUpperCase()] || [];
            if (!name) return;
            tab.dataset.cat = cat;
            mark(label, name);
        });
        all(root, '.uplink__row-price, .uplink__col-lcost--value').forEach(e => mark(e, 'crystal'));
        mark(root.querySelector('.uplink__balance-unit'), 'crystal');
        mark(root.querySelector('.uplink__panel-title'), UPLINK[textOf(root.querySelector('.uplink__panel-title'))] ? UPLINK[textOf(root.querySelector('.uplink__panel-title'))][0] : 'list');
        mark(root.querySelector('.uplink__delivery-kicker'), 'box');
        mark(root.querySelector('.uplink__owner'), 'user');
        mark(root.querySelector('.uplink__banner-kicker'), 'ban');
        mark(root.querySelector('.uplink__detail-hint'), 'click');
        all(root, '.uplink__banner-dismiss').forEach(e => swap(e, 'x'));
        all(root, '.uplink__row-need').forEach(e => mark(e, 'warn'));
    }

    function cargo(root) {
        const tabs = { 'tab-catalog': 'cart', 'tab-orders': 'list', 'tab-ledger': 'checklist' };
        all(root, '.cargo__tab').forEach(tab => mark(tab.querySelector('.cargo__tab-label'), tabs[tab.dataset.name]));
        let picked = 'cargo';
        all(root, '.cargo__category').forEach(button => {
            const label = button.querySelector('.cargo__category-label');
            const [name, dept] = SUPPLY[textOf(label).toUpperCase()] || ['box', 'cargo'];
            button.dataset.dept = dept;
            if (button.classList.contains('cargo__category--active')) picked = dept;
            mark(label, name);
        });
        all(root, '.cargo__card').forEach(card => { card.dataset.dept = picked; });
        all(root, '.cargo__card-manifest').forEach(e => mark(e, 'box'));
        all(root, '.cargo__card-cost').forEach(e => mark(e, 'coins'));
        all(root, '.cargo__badge--approval').forEach(e => mark(e, 'card'));
        all(root, '.cargo__badge--lock').forEach(e => mark(e, 'lock'));
        all(root, '.cargo__action .steel-button__control').forEach(e => mark(e, { Order: 'cart', Approve: 'check', Deny: 'x' }[textOf(e)]));
        all(root, '.cargo__chip').forEach(e => {
            const state = Object.keys(ORDER_STATE).find(k => e.classList.contains('cargo__chip--' + k));
            if (state) mark(e, ORDER_STATE[state]);
        });
        all(root, '.cargo__arrives').forEach(e => mark(e, 'truck'));
        swap(root.querySelector('.cargo__balance-unit'), 'coins');
        mark(root.querySelector('.cargo__location'), 'door');
        mark(root.querySelector('.cargo__rule'), 'lock');
        mark(root.querySelector('.cargo__banner-kicker'), 'ban');
        all(root, '.cargo__banner-dismiss').forEach(e => swap(e, 'x'));
        mark(root.querySelector('.cargo__power-notice'), 'bolt');
    }

    function scanner(root) {
        all(root, '.health-scan-monitor').forEach(m => window.GpWidgets.monitor(m));
        mark(root.querySelector('.health-scan-header__title'), 'user');
        all(root, '.health-scan-header__badge .status-badge__label').forEach(e => mark(e, /stable/i.test(textOf(e)) ? 'checkCircle' : 'alert'));
        all(root, '.health-scan-wound').forEach(row => {
            const numbers = row.querySelector('.health-scan-wound__numbers');
            const m = numbers && /BRUTE (\d+)\s+BURN (\d+)/.exec(textOf(numbers));
            if (m) {
                runOf(numbers).hidden = true;
                [['brute', m[1]], ['burn', m[2]]].forEach(([name, v]) => {
                    const part = span('gp-damage gp-damage--' + name + (v === '0' ? ' gp-damage--none' : ''));
                    part.append(icon(name), span('', v));
                    numbers.append(part);
                });
                numbers.classList.add('gp-icontext');
            }
            const flags = row.querySelector('.health-scan-wound__flags');
            if (flags && /bleed/i.test(textOf(flags))) swap(flags, 'drop', 'gp-bleeding');
        });
        mark(root.querySelector('.health-scan-shock .health-scan-label'), 'bolt');
    }

    function hud(root) {
        // The gear slots by name, in the capture's order. The pocket moves off the hands' right, the EVA switches after
        // it, and is only its glyph with no corner button (owner, 2026-12-15): the capture shows what was in it, so that
        // item goes and the pocket's glyph stands in, a placeholder.
        all(root, '.hands-gear-strip__gear').forEach(gear => {
            const slots = [...gear.children].filter(e => e.classList.contains('inventory-slot'));
            ['belt', 'id', 'pocket', 'back'].forEach((name, i) => slots[i]?.classList.add('hands-gear-strip__slot--' + name));
            const pocket = slots[2];
            if (!pocket) return;
            const side = document.createElement('div');
            side.className = 'hands-gear-strip__side';
            side.append(pocket);
            const toggles = gear.closest('.main-hud__zone--hands-gear')?.querySelector('.gear-toggles');
            if (toggles) side.append(toggles);
            gear.parentElement.append(side);
            all(pocket, '.inventory-slot__open-button').forEach(hide);
            const iconBox = pocket.querySelector('.inventory-slot__icon');
            if (!iconBox || iconBox.classList.contains('inventory-slot__icon--placeholder')) return;
            iconBox.classList.add('inventory-slot__icon--placeholder');
            pocket.classList.remove('inventory-slot--filled');
            all(pocket, '.inventory-slot__stack-count').forEach(hide);
            const pic = iconBox.querySelector('.u-pic');
            if (!pic) return;
            const glyph = 'url("../../../../Assets/Art/Icons/Inventory/BeepPocket.png")';
            pic.className = 'u-pic u-pic--glyph';
            pic.style.backgroundImage = '';
            pic.style.opacity = '';
            pic.style.webkitMaskImage = pic.style.maskImage = glyph;
            pic.style.webkitMaskSize = pic.style.maskSize = 'contain';
            pic.style.webkitMaskRepeat = pic.style.maskRepeat = 'no-repeat';
            pic.style.webkitMaskPosition = pic.style.maskPosition = 'center';
        });
        // One square for the intent there is (owner, 2026-12-15): the captured halves go, both icons stack in the square,
        // and the one not shown waits in its morph look (skin.css). A click flips it, to try the morph.
        all(root, '.intent-toggle').forEach(t => {
            if (t.querySelector(':scope > .intent-toggle__icon')) return;
            const harm = !!t.querySelector('.intent-toggle__segment--harm.intent-toggle__segment--active');
            all(t, '.intent-toggle__segment').forEach(hide);
            t.classList.add(harm ? 'intent-toggle--harm' : 'intent-toggle--help');
            t.append(icon('palm', 'intent-toggle__icon intent-toggle__icon--help'), icon('fist', 'intent-toggle__icon intent-toggle__icon--harm'));
            t.addEventListener('click', () => {
                const toHarm = !t.classList.contains('intent-toggle--harm');
                t.classList.toggle('intent-toggle--harm', toHarm);
                t.classList.toggle('intent-toggle--help', !toHarm);
            });
        });
        // No key hints by the intent module (owner, 2026-12-12); the dumped tree still has them until it is dumped again.
        all(root, '.intent-module__hints').forEach(h => h.remove());
        mark(root.querySelector('.main-hud-notice'), 'ban');
        all(root, '.storage-panel').forEach(panel => {
            const title = panel.querySelector('.storage-panel__title');
            const name = textOf(title);
            mark(title, /belt/i.test(name) ? 'belt' : /pack/i.test(name) ? 'backpack' : /tool/i.test(name) ? 'wrench' : 'box');
            // One line (2026-12-11, owner: icon, name and weight bar "on the same line to be very compact"): the bar
            // moves up beside the name and the numbers into the bar, shown while it is pointed at. The slot count goes,
            // since the grid shows it, and so does the line naming a nested panel's origin, since the caret does.
            const track = panel.querySelector('.storage-panel__weight-track');
            track.append(panel.querySelector('.storage-panel__weight-value'));
            panel.querySelector('.storage-panel__header').insertBefore(track, panel.querySelector('.storage-panel__close'));
            all(panel, '.storage-panel__slot-count, .storage-panel__weight-row, .storage-panel__breadcrumb').forEach(hide);
        });
        // The hands are the specimen's wide slot, with L and R in their inner corners (C#: a label in the well).
        all(root, '.hands-gear-strip__hands').forEach(hands => all(hands, '.inventory-slot').forEach((slot, i) => {
            slot.classList.add('inventory-slot--wide');
            slot.querySelector('.inventory-slot__well').append(span('inventory-slot__hand-mark inventory-slot__hand-mark--' + (i ? 'right' : 'left'), i ? 'R' : 'L'));
        }));
        mark(root.querySelector('.examine-detail-text__name'), 'search');
        mark(root.querySelector('.examine-detail-image__caption'), 'search');
        mark(root.querySelector('.machine-window__title'), 'user');
        mark(root.querySelector('.character-examine-window__hint'), 'hand');
        all(root, '.gear-chip__label').forEach(e => mark(e, /internals/i.test(textOf(e)) ? 'mask' : 'bolt'));
        evaBeside(root);
    }

    // The EVA switches sit on the equipment toggle's row, off its right (owner, 2026-12-16: "can be moved to the side of
    // the equipment open button"), no longer off the hands' right. The dumps with the toggle wore no EVA gear, so two are
    // drawn here: internals on, magboots off (C#: MainHudView puts the chips in EquipmentGrid.ToggleSide). The
    // EVA switches page keeps its strip crops for the states.
    function evaBeside(root) {
        all(root, '.equipment-grid__toggle').forEach(toggle => {
            const grid = toggle.parentElement;
            if (!grid || grid.querySelector('.gear-toggles--equipment')) return;
            const row = document.createElement('div');
            row.className = 'gear-toggles gear-toggles--equipment';
            [['internals', true], ['magboots', false]].forEach(([art, on]) => {
                const chip = document.createElement('div');
                chip.className = 'gear-chip' + (on ? ' gear-chip--on' : '');
                const well = document.createElement('div');
                well.className = 'gear-chip__well';
                const glyph = document.createElement('div');
                glyph.className = 'gear-chip__glyph';
                const pic = document.createElement('div');
                pic.className = 'u-pic u-pic--glyph';
                pic.style.webkitMaskImage = pic.style.maskImage = `url("../../../../Assets/Art/Icons/Alerts/${art}.png")`;
                pic.style.webkitMaskSize = pic.style.maskSize = 'contain';
                pic.style.webkitMaskRepeat = pic.style.maskRepeat = 'no-repeat';
                pic.style.webkitMaskPosition = pic.style.maskPosition = 'center';
                glyph.append(pic);
                well.append(glyph);
                chip.append(well);
                row.append(chip);
            });
            grid.append(row);
        });
    }

    function overlays(root) {
        window.GpWidgets.radial(root);
        mark(root.querySelector('.armed-interaction-chip__label'), 'target');
        all(root, '.armed-interaction-chip__hint').forEach(e => {
            if (e.querySelector('.gp-key')) return;
            runOf(e).hidden = true;
            e.classList.add('gp-icontext');
            e.append(span('gp-key', 'Esc'), icon('mouse'), span('', 'cancel'));
        });
        mark(root.querySelector('.armed-interaction-cant'), 'ban');
        mark(root.querySelector('[data-name="respawn-prompt-label"]'), 'skull');
        mark(root.querySelector('[data-name="respawn-prompt-button"]'), 'refresh');
        all(root, '[data-name="construction-ghost-label"]').forEach(e => mark(e, /need/i.test(textOf(e)) ? 'ban' : 'box'));
        // The sample speakers' departments (C#: from the speaker's job). A line with no name of its own, an older line of
        // the same speaker, keeps the speaker above it; an action names its speaker in the line.
        const SPEAKERS = { 'maria santos': 'engineering', 'omar maddox': 'security', 'ada vance': 'medical', 'ben kim': 'science' };
        let speaker = null;
        all(root, '.comms-subtitle:not(.comms-subtitle--typing)').forEach(chip => {
            const nameEl = chip.querySelector('.comms-subtitle__name');
            const said = (nameEl ? textOf(nameEl) : textOf(chip.querySelector('.comms-subtitle__line'))).toLowerCase();
            const who = Object.keys(SPEAKERS).find(n => said.startsWith(n));
            if (who || nameEl) speaker = who || null;
            if (speaker && !chip.classList.contains('comms-subtitle--radio') && !chip.classList.contains('comms-subtitle--announce')) chip.dataset.dept = SPEAKERS[speaker];
            const kind = ['shout', 'whisper', 'action', 'radio', 'announce', 'muffled'].find(k => chip.classList.contains('comms-subtitle--' + k));
            const name = { shout: 'megaphone', whisper: 'mute', action: 'hand', radio: 'antenna', announce: 'megaphone', muffled: 'mute' }[kind];
            if (!name) return;
            chip.dataset.speech = kind;
            // An action line names its speaker in the sentence ("Maria Santos waves at you."): that name takes the
            // department's colour too (C#: a <color> span around the speaker's name in the string).
            const run = kind === 'action' && who ? chip.querySelector('.comms-subtitle__line .u-text__run') : null;
            if (run && run.textContent.toLowerCase().startsWith(who)) {
                const text = run.textContent;
                const nameSpan = document.createElement('span');
                nameSpan.className = 'comms-subtitle__who';
                nameSpan.textContent = text.slice(0, who.length);
                run.replaceChildren(nameSpan, document.createTextNode(text.slice(who.length)));
            }
            mark(chip.querySelector('.comms-subtitle__name') || chip.querySelector('.comms-subtitle__line'), name);
        });
        mark(root.querySelector('.comms-overflow-chip__label'), 'chat');
        mark(root.querySelector('.comms-draft__name'), 'pencil');
        commsFeed(root);
    }

    // The comms feed (owner, 2026-12-16). A radio card stacks the sender's full name under the channel, in a lighter tone
    // of the channel's colour (C#: Color.Lerp(accent, white, 0.45)). The all-station banner is a thing apart (owner,
    // 2026-12-16: "needs to stand out"): its title on an amber band across the top, the line between two solid amber
    // megaphone badges (their squares glow), the right one mirrored, signed with the sender's name and job, the job in its department's colour
    // (C#: CommsMessage.SenderJob and SenderDepartment, from the ID they present; a station message has no signature).
    function commsFeed(root) {
        const RADIO_NAMES = { WRENCHMAN: 'Tom Wrenchman', VANCE: 'Jon Vance', SANTOS: 'Maria Santos' };
        all(root, '.comms-feed__radio-card').forEach(card => {
            const header = card.querySelector('.comms-feed__radio-header');
            const sender = card.querySelector('.comms-feed__radio-sender');
            if (!header || !sender || card.querySelector('.comms-feed__radio-names')) return;
            const names = document.createElement('div');
            names.className = 'comms-feed__radio-names';
            header.before(names);
            names.append(header, sender);
            const said = textOf(sender);
            if (RADIO_NAMES[said]) setText(sender, RADIO_NAMES[said]);
            const tone = header.style.color || getComputedStyle(header).color;
            sender.style.color = `color-mix(in srgb, ${tone} 55%, white)`;
        });

        const banner = root.querySelector('.comms-feed__announce');
        if (!banner || banner.querySelector('.comms-feed__announce-main')) return;
        const main = document.createElement('div');
        main.className = 'comms-feed__announce-main';
        const from = span('comms-feed__announce-from');
        const job = span('comms-feed__announce-job', 'Captain');
        job.dataset.dept = 'command';
        from.append(span('comms-feed__announce-name', 'Lena Grimaldi'), span('comms-feed__announce-dot', '·'), job);
        // Three chevrons each side of the title chase in toward it (owner, 2026-12-16: "flashing details").
        const chevrons = side => {
            const set = span('comms-feed__announce-chevrons comms-feed__announce-chevrons--' + side);
            [0, 1, 2].forEach(i => {
                const c = icon('chevronSolid', 'comms-feed__announce-chevron');
                c.style.setProperty('--i', i);
                set.append(c);
            });
            return set;
        };
        const band = document.createElement('div');
        band.className = 'comms-feed__announce-band';
        band.append(chevrons('left'), banner.querySelector('.comms-feed__announce-title'), chevrons('right'));
        main.append(banner.querySelector('.comms-feed__announce-body'), from);
        const badge = side => {
            const b = document.createElement('div');
            b.className = 'comms-feed__announce-badge comms-feed__announce-badge--' + side;
            b.append(icon('megaphone'));
            return b;
        };
        const row = document.createElement('div');
        row.className = 'comms-feed__announce-row';
        row.append(badge('left'), main, badge('right'));
        banner.append(band, row);
    }

    function roundEnd(root) {
        all(root, '.round-end').forEach(end => {
            const ops = end.classList.contains('round-end--ops');
            const result = end.querySelector('.round-end__result');
            if (result && !result.querySelector('.gp-result-icon')) result.append(icon(ops ? 'skull' : 'trophy', 'gp-result-icon'));
            mark(end.querySelector('.round-end__banner-title'), ops ? 'skull' : 'trophy');
        });
        mark(root.querySelector('.round-end__header-round'), 'clock');
        all(root, '.round-end__countdown').forEach(e => mark(e, e.classList.contains('round-end__countdown--held') ? 'pause' : 'clock'));
        all(root, '.round-end__destroyed').forEach(e => mark(e, 'bomb'));
        all(root, '.round-end__fact').forEach((fact, i) => mark(fact.querySelector(':scope > .round-end__arcade'), i ? 'user' : 'dice'));
        all(root, '.round-end__fate').forEach(e => mark(e, e.classList.contains('round-end__dead') ? 'skull' : 'heartSolid'));
        all(root, '.round-end__section-label').forEach(e => mark(e, e.classList.contains('round-end__section-label--antag') ? 'skull' : 'users'));
        all(root, '.round-end__objective-result').forEach(e => swap(e, e.classList.contains('round-end__objective-result--met') ? 'check' : 'x'));
        all(root, '.round-end__row-status').forEach(e => swap(e, e.classList.contains('round-end__dead') ? 'skull' : 'heartSolid', 'gp-fate'));
    }

    function bugReport(root) {
        mark(root.querySelector('.bug-report__title'), 'bug');
        all(root, '.bug-report__heading').forEach(e => {
            const name = { SUMMARY: 'pencil', Details: 'list', SEVERITY: 'warn', 'Auto-logged': 'checklist' }[textOf(e)];
            if (name) mark(e, name);
        });
        all(root, '.bug-report__severity .bug-report__button, .bug-report__button').forEach(e => {
            const t = textOf(e);
            const name = {
                MINOR: 'info', MAJOR: 'warn', BLOCKER: 'skull', REMOVE: 'trash', 'Add back': 'plus', CANCEL: 'x', CLOSE: 'x',
                Send: 'send', Save: 'save', Folder: 'folder', GitHub: 'link',
            }[t];
            if (name) mark(e, name);
        });
        mark(root.querySelector('.bug-report__small'), root.querySelector('.bug-report__success-dot') && textOf(root.querySelector('.bug-report__small')).startsWith('Saved') ? 'checkCircle' : 'camera');
        all(root, '.bug-report__warning').forEach(e => mark(e, 'clock'));
        all(root, '.bug-report__badge').forEach(e => {
            const t = textOf(e);
            mark(e, /MAP/.test(t) ? 'grid4' : /GHOST/.test(t) ? 'ghost' : /Saved/.test(t) ? 'checkCircle' : 'user');
        });
        // Shortcuts as key caps.
        all(root, '.bug-report__shortcuts .u-text, .bug-report__mono').forEach(e => {
            const t = textOf(e);
            const m = /^(ESC) CANCEL$/.exec(t) || /^(CTRL\+ENTER) SUBMIT$/.exec(t);
            if (!m || e.querySelector('.gp-key')) return;
            runOf(e).hidden = true;
            e.classList.add('gp-icontext');
            e.append(span('gp-key', m[1] === 'ESC' ? 'Esc' : 'Ctrl ⏎'), span('', m[1] === 'ESC' ? 'cancel' : 'send'));
        });
    }

    // Lists that arrive one after another: each member gets its place (--i) for the motion sheet.
    function order(root) {
        ['.panel-section', '.storage-cell-row__cell', '.gas-history-bars__bar', '.storage-slot', '.equipment-grid__panel .inventory-slot',
            '.alert-chip', '.channel-row', '.product-card', '.uplink__row', '.cargo__card', '.cargo__row', '.round-end__objective', '.round-end__row', '.comms-feed__radio-card',
            '.comms-subtitle', '.gas-bar-row', '.diagnostics-list__line'].forEach(selector => {
            all(root, selector).forEach((e, i) => e.style.setProperty('--i', i));
        });
    }

    function apply(root) {
        words(root);
        machines(root);
        flows(root);
        uplink(root);
        cargo(root);
        scanner(root);
        hud(root);
        overlays(root);
        roundEnd(root);
        bugReport(root);
        order(root);
    }

    return { apply, icon, ICONS };
})();

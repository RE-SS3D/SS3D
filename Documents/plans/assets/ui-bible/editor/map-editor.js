/*
 * SS3D UI bible: the Map Editor page (#editor).
 *
 * MapEditorView's tree as the game builds it in C# (class names, nesting, text, the styles C# sets inline), styled by
 * editor/map-editor.css, which is MapEditor.uss rule for rule. The page draws the editor's own frame: the panel is one
 * USS px per screen px (ConstantPhysicalSize at 96 dpi), so the drawing is a 1920 × 1080 screen.
 *
 * Nothing here ports as code. To prototype, change a rule in map-editor.css or a tree here, then carry it to
 * MapEditor.uss and the C# view the tree names. The data stands in for the server: the palette is the real catalog
 * (MapEditorCatalog.asset, 2026-12-20); maps, issues, traces, settings and contents are examples in the formats the
 * game prints.
 */
window.MapEditorBible = (() => {
    'use strict';

    // ══ Paths and elements ═════════════════════════════════════════════════
    const REPO = '../../../../';
    const W = 1920;
    const H = 1080;
    // A map editor glyph by name ("undo"), an icon under Assets/Art/Icons ("External/lorc/radioactive.svg"), or a path.
    const iconPath = n => (n.startsWith('Assets/') ? n : 'Assets/Art/Icons/' + (n.includes('/') ? n : 'map-editor/' + n + '.svg'));
    const url = n => `url("${REPO}${encodeURI(iconPath(n))}")`;

    // One element. o: text, name (UITK name, kept as data-name), act (what a click does), style, title, icon (a
    // background image), tint (a glyph drawn as a mask over its colour), data, tag.
    function el(cls, o = {}, ...kids) {
        const e = document.createElement(o.tag || 'div');
        if (cls) e.className = cls;
        if (o.text != null) e.textContent = o.text;
        if (o.name) e.dataset.name = o.name;
        if (o.act) e.dataset.act = o.act;
        if (o.title) e.title = o.title;
        // A key starting -- is a custom property (web-only: C# sets the colour it stands for on each style it reaches).
        if (o.style) Object.entries(o.style).forEach(([k, v]) => (k.startsWith('--') ? e.style.setProperty(k, v) : (e.style[k] = v)));
        if (o.data) Object.assign(e.dataset, o.data);
        if (o.icon) e.style.backgroundImage = url(o.icon);
        if (o.tint) {
            e.classList.add('me-tint');
            e.style.webkitMaskImage = url(o.tint);
            e.style.maskImage = url(o.tint);
        }
        // Children may be left out with a falsy value (cond && child); 0 and '' are left out too, never drawn as text.
        kids.flat(Infinity).forEach(k => k != null && k !== false && k !== 0 && k !== '' && e.append(k));
        return e;
    }

    // ── UI Toolkit's controls, with the classes the runtime gives them ──
    const VE = (cls, o, ...kids) => el(cls, o, ...kids);
    const Label = (cls, text, o = {}, ...kids) => el('unity-text-element unity-label ' + cls, { ...o, text }, ...kids);
    const Button = (cls, text, o = {}, ...kids) => el('unity-text-element unity-button ' + cls, { ...o, text }, ...kids);
    // A glyph is drawn as a mask over its colour, white by default (USS: background-image plus a tint); a PNG render is
    // a plain background image.
    const Icon = (cls, name) => el('map-editor-vector-icon ' + cls, /\.png$/.test(name) ? { icon: name } : { tint: name });
    const show = (e, on) => { e.style.display = on ? 'flex' : 'none'; return e; };

    function TextField(cls, value, o = {}) {
        const input = el('unity-base-field__input unity-base-text-field__input unity-text-field__input', { tag: 'input' });
        input.value = value ?? '';
        input.spellcheck = false;
        if (o.placeholder) input.placeholder = o.placeholder;
        if (o.field) input.dataset.field = o.field;
        return el('unity-base-field unity-base-field--no-label unity-base-text-field unity-text-field ' + cls, o, input);
    }

    // Slider: the tracker, the dragger's border and the dragger, placed by its value (0–1).
    function Slider(cls, frac, o = {}) {
        const at = Math.max(0, Math.min(1, frac)) * 100 + '%';
        return el('unity-base-field unity-base-field--no-label unity-base-slider unity-base-slider--horizontal unity-slider ' + cls, o,
            el('unity-base-field__input unity-base-slider__input', {},
                el('unity-base-slider__drag-container', {},
                    el('unity-base-slider__tracker'),
                    el('unity-base-slider__dragger-border', { style: { left: at } }),
                    el('unity-base-slider__dragger', { style: { left: at } }))));
    }

    function Dropdown(cls, value, o = {}) {
        return el('unity-base-field unity-base-field--no-label unity-base-popup-field unity-popup-field ' + cls, o,
            el('unity-base-field__input unity-base-popup-field__input unity-popup-field__input', {},
                el('unity-text-element unity-base-popup-field__text', { text: value }),
                el('unity-base-popup-field__arrow')));
    }

    function ScrollView(cls, o, ...kids) {
        return el('unity-scroll-view unity-scroll-view--scroll unity-scroll-view--vertical ' + cls, o,
            el('unity-scroll-view__content-and-vertical-scroll-container', {},
                el('unity-scroll-view__content-viewport', {},
                    el('unity-scroll-view__content-container', {}, ...kids))));
    }

    // ══ The chrome's data ══════════════════════════════════════════════════
    // Tools: MapEditorView.BuildToolBar. id, colour-coding name, glyph, hint label, hotkey.
    const TOOLS = [
        ['construct', 'construct', 'Construct', '1'], ['select', 'select', 'Select', '2'], ['dropper', 'dropper', 'Dropper', '3'],
        ['delete', 'trash', 'Delete', '4'], ['room', 'room', 'Room', '5'],
    ];
    // Redraw: the Templates tool (2026-12-24), its own button after Room.
    const TOOLS_NOW = () => (R() ? [...TOOLS, ['templates', 'External/delapouite/stamper.svg', 'Templates', '6']] : TOOLS);
    const toolByKey = k => (TOOLS_NOW().find(t => t[3] === k) || [])[0];

    // TileLayerCategoryMapping.AllCategories and their names; Scripts and Areas start hidden.
    const LAYERS = ['Subfloor', 'Turfs', 'Furniture', 'Wall mounts', 'Cables', 'Gas pipes', 'Disposals', 'Floor decals', 'Items', 'Scripts', 'Areas'];
    const SETTINGS = [['Auto Subfloor', 'autoSubfloor'], ['Always Power Lights', 'alwaysPower'], ['Player Invincible', 'invincible'], ['Debug Overlay', 'debug']];
    const CAMERA = [['Field of View', 'fov', 50, 110, '°'], ['Zoom Speed', 'zoomSpeed', 1, 10, ''], ['Rotation Speed', 'rotSpeed', 1, 10, '']];
    // The dial's verbs, clockwise from the top (MapEditorCameraDial).
    const DIAL = [['zoomIn', 'camera-dial-zoom-in'], ['rotateRight', 'camera-dial-rotate-right'], ['zoomOut', 'camera-dial-zoom-out'], ['rotateLeft', 'camera-dial-rotate-left']];
    const TITLES = {
        area: 'Room properties', gasMarker: 'Gas marker', liquid: 'Liquid', maps: 'Map Selection', saveMenu: 'Save Map',
        layers: 'Layer View Mode', camera: 'Camera Options', settings: 'Map Editor Settings',
    };

    // ══ Systems views (MapEditorSystemsViewUi, SimBar, TracePanel; *SystemsViewDomain) ══
    const SYS = {
        atmos: {
            title: 'ATMOS VIEW', hint: 'Atmos view', glyph: 'pipe',
            legend: [
                [['#408CFA', '#F24D47', '#66D959', '#FABF33'], 'Supply lines are blue, Waste red, Mixed green, Surface amber, like their pipes. Each shade is one pipe network: a connected run on one line. Point at a pipe to see its line and name.'],
                [[], 'Devices are squares edged in their network\'s colour. Pumps, valves, filters and mixers show the network on each side; grey means no pipe there.'],
                [[], 'Vent: marks point out, gas goes into the room. Scrubber: marks point in; a dot in the middle means it is siphoning.'],
                [[], 'Chamber intake: marks point in from the corners. It draws every gas, air included, so it belongs in a gas chamber, not a room.'],
                [[], 'Pump, filter, mixer: the arrow is the way gas moves; a filter\'s or mixer\'s side notch has its side network\'s colour. Valve: a bar along the pipe is open, across it is closed.'],
                [['#F7F7F7', '#6B707A', '#FFB826'], 'Marks: white running, grey switched off, amber switched on but no power.'],
                [[], 'Floors, objects and the pipes\' own paint are dimmed so the networks show through.'],
                [['#DB2924', '#F0AD2A', '#40CC5C', '#7973EE'], 'Room air (the button under the toolbar): floors tint by pressure. Red is no air, amber thin, green normal (about 101 kPa), blue and purple above. Off by default.'],
                [['#ED2933'], 'A red diamond marks a problem; point at it to read it. Map Check lists the same ones, with Locate.'],
                [[], 'Open pipe end: the pipe stops here, joined to nothing.'],
                [[], 'Device on no pipe: it does nothing until it is on a pipe it can use.'],
                [[], 'Vent with nothing feeding it: nothing puts gas into this network, so its vents can\'t fill their rooms.'],
                [[], 'Scrubber with nowhere to send gas: nothing takes gas out of this network, so its scrubbers soon stop cleaning the air.'],
                [[], 'Device in a room with no power: its room has no working APC, so a device there that needs power does nothing.'],
            ],
        },
        power: {
            title: 'POWER VIEW', hint: 'Power view', glyph: 'bolt',
            legend: [
                [['#F2594D', '#40A6F2', '#66D959'], 'Each colour is one cable circuit, joining generators, SMES units and APCs. Point at a cable to see its name.'],
                [['rgba(217, 222, 230, 0.6)'], 'Rooms are tinted with the colour of the circuit their APC is on. Grey stripes: the room has no APC (or a broken one), so nothing in it gets power.'],
                [[], 'Grid devices are squares edged in their circuit\'s colour: a bolt is a generator, four cells a solar panel, a battery an SMES. White is running, grey is off.'],
                [[], 'APC: three lights for its lighting, equipment and environment breakers, lit when on. A red cross means it is broken.'],
                [['#59E666', '#FFB826', '#F24040'], 'Every machine has a dot: green powered, amber its channel switched off at the APC, red unpowered.'],
                [[], 'Select a cable or device to trace its circuit, or a floor, machine or APC to trace its room.'],
                [[], 'Floors, objects and the cables\' own paint are dimmed so the circuits show through.'],
                [['#ED2933'], 'A red diamond marks a problem; point at it to read it. Map Check lists the same ones, with Locate.'],
                [[], 'APC on no cable: its room runs on the APC\'s own cell until it\'s flat.'],
                [[], 'Circuit with no generator or storage: nothing feeds it, so its rooms go dark once their APC cells run flat.'],
                [[], 'Circuit that needs more than it gives: its rooms can draw more than its generators, solar panels and SMES units supply at most.'],
                [[], 'Room with machines but no APC: nothing here gets local power.'],
                [[], 'SMES on no circuit: it can\'t store or give power.'],
            ],
        },
        patrol: {
            title: 'PATROL VIEW', hint: 'Patrol view', glyph: 'External/delapouite/path-distance.svg',
            legend: [
                [['#F2594D', '#40A6F2', '#66D959'], 'Each colour is one patrol route. A line is the way a bot walks from a beacon to its next one.'],
                [[], 'A square is a beacon; its arrow sets off toward the next one.'],
                [[], 'Place beacons from Scripts → Patrol in walking order, and change the order in the list above the library. Bots with patrol on walk them; with none on the map they stroll.'],
                [[], 'Select a beacon or its line to trace the route.'],
                [['#ED2933'], 'A red diamond marks a problem; point at it to read it. Map Check lists the same ones, with Locate.'],
                [[], 'No way there: a bot can\'t walk from this beacon to its next one, so it skips it.'],
                [[], 'Next beacon missing: it leads to a beacon that isn\'t on the map.'],
                [[], 'Leads nowhere: it has no next beacon, so a bot picks the nearest.'],
                [[], 'Name used twice: bots only ever find one of the beacons with this name.'],
            ],
        },
    };

    // What a Select click with a view on traces: its sections, each a network with rows and devices (TracePanel).
    const TRACES = {
        pump: {
            view: 'atmos', at: [6, 12], sections: [
                {
                    label: 'Mixed 3 · Inlet', colour: '#339E52',
                    rows: [['Pressure', '1013.2 kPa'], ['Temperature', '293.1 K (20 °C)'], ['Volume', '36.0 m³'], ['N2', '78 %'], ['O2', '21 %'], ['CO2', '0.4 %']],
                    devices: [['Mixer · Engineering', 'on · outlet'], ['Pump · Engineering', 'on, to a pressure · inlet']],
                },
                {
                    label: 'Supply 1 · Outlet', colour: '#408CFA',
                    rows: [['Pressure', '312.4 kPa'], ['Temperature', '293.1 K (20 °C)'], ['Volume', '84.0 m³'], ['N2', '78 %'], ['O2', '21 %'], ['CO2', '0.4 %']],
                    devices: [['Pump · Engineering', 'on, to a pressure · outlet'], ['Vent · Medbay', 'on'], ['Vent · Hallway', 'off'], ['Vent · Bridge', 'on'], ['Vent · Security', 'on, but no power']],
                },
            ],
        },
        scrubber: {
            view: 'atmos', at: [22, 5], sections: [{
                label: 'Waste 2', colour: '#FF9480',
                rows: [['Pressure', '18.6 kPa'], ['Temperature', '295.4 K (22 °C)'], ['Volume', '62.0 m³'], ['CO2', '88 %'], ['N2', '12 %']],
                devices: [['Valve · Engineering', 'closed · back'], ['Scrubber · Medbay', 'on, siphoning'], ['Scrubber · Bridge', 'on, scrubbing']],
            }],
        },
        apc: {
            view: 'power', at: [17, 6], sections: [
                {
                    label: 'Circuit 1 · Circuit', colour: '#F2594D',
                    rows: [['Supply', '45.0 kW'], ['Demand', '31.2 kW'], ['Balance', '13.8 kW spare'], ['Stored', '120.0 of 200.0 kWh (60 %)'], ['Cable', '86 tiles']],
                    devices: [['Generator', '30.0 kW'], ['SMES', '60 % · charging 13.8 kW · output on'], ['APC', '91 % · Medbay · lighting on, equipment on, environment on'],
                        ['APC', '100 % · Hallway · lighting on, equipment on, environment on'], ['Solar panel', '15.0 kW'], ['APC', '88 % · Bridge · lighting on, equipment on, environment off']],
                },
                {
                    label: 'Bridge · Room', colour: '#F2594D',
                    rows: [['APC', 'on Circuit 1'], ['Condition', 'working'], ['Charge', '88 % (2.20 of 2.5 kWh)'], ['Lighting', 'on · 1.2 kW'], ['Equipment', 'on · 3.5 kW'],
                        ['Environment', 'off'], ['Load', '4.7 kW'], ['From the grid', '4.7 of 13.8 kW'], ['State', 'the grid covers the load']],
                    devices: [['APC', '88 % · lighting on, equipment on, environment off'], ['Light Fixture Tube', 'powered · Lighting 0.1 kW'],
                        ['Command Console', 'powered · Equipment 0.5 kW'], ['Air Alarm', 'environment channel off · Environment 0.2 kW']],
                },
            ],
        },
        beacon: {
            view: 'patrol', at: [5, 8], sections: [{
                label: 'Route from Alpha', colour: '#F2594D',
                rows: [['Beacons', '4'], ['Tiles walked', '36']],
                devices: [['Alpha', 'then Bravo, 7 tiles'], ['Bravo', 'then Charlie, 8 tiles'], ['Charlie', 'then Delta, 6 tiles'], ['Delta', 'leads nowhere']],
            }],
        },
    };

    // ══ The Select tool's Settings panel (MapEditorObjectSettingsPanel) and contents (…ContentsSection) ══
    // A field: [kind, label, value, extra]. Switch: value is on. Choice: extra is the choices. Number: extra is
    // [unit, step, min, max]. A group heading is ['group', text].
    const OBJECTS = {
        vent: {
            title: 'Vent', at: [20, 4], fields: [['group', 'Vent'], ['switch', 'On', true], ['number', 'Room target', '101', ['kPa', 5, 0, 5066]],
                ['switch', 'Checks the room', true], ['switch', 'Checks its pipe', false], ['number', 'Pipe minimum', '0', ['kPa', 5, 0, 5066]]],
        },
        scrubber: {
            title: 'Scrubber', at: [22, 5], fields: [['group', 'Scrubber'], ['switch', 'On', true], ['number', 'Flow rate', '5', ['/ 10', 1, 1, 10]],
                ['switch', 'Takes O₂', false], ['switch', 'Takes N₂', false], ['switch', 'Takes CO₂', true], ['switch', 'Takes toxins', false],
                ['switch', 'Siphons everything', false], ['switch', 'Wide (3×3 tiles)', false]],
        },
        airlock: {
            title: 'Command Airlock', at: [17, 7], fields: [['group', 'Airlock'], ['switch', 'Opens when walked up to', true], ['switch', 'Open', false], ['switch', 'Bolted', false]],
        },
        alarm: {
            title: 'Air Alarm', at: [21, 2], fields: [['group', 'Air alarm'],
                ['choice', 'Mode', 'Filtering', ['Filtering', 'Panic', 'Refill', 'Off', 'Contaminated', 'Draught', 'Cycle', 'Siphon']], ['switch', 'Warns on unsafe air', true]],
        },
        smes: {
            title: 'SMES', at: [7, 13], fields: [['group', 'SMES'], ['switch', 'Input on', true], ['number', 'Input rate', '50', ['kW', 5, 0, 200]],
                ['switch', 'Output on', true], ['number', 'Output rate', '50', ['kW', 5, 0, 200]], ['number', 'Charge', '100', ['%', 5, 0, 100]]],
        },
        canister: {
            title: 'Gas Canister', at: [4, 12], fields: [['group', 'Canister'], ['switch', 'Valve open', false], ['number', 'Release pressure', '101.325', ['kPa', 50, 10.1325, 2533.125]]],
        },
        locker: {
            title: 'Security Locker', at: [24, 12], fields: [['group', 'Locker'], ['switch', 'Open', false], ['switch', 'Locked', true], ['group', 'Floor bolts'], ['switch', 'Bolted down', false]],
            // Storage rows, depth first: ['storage', label, count, max] or ['item', name, depth, count|null (not a stack), holds?].
            contents: [['storage', 'Contents', 4, 30], ['item', 'Stun Baton', 1, null], ['item', 'Security Pistol', 1, null], ['item', 'Toolbelt', 1, null, true],
                ['item', 'Wirecutters', 2, null], ['item', 'Electrical Cable', 2, 30], ['item', 'Flashlight Blue', 1, null]],
        },
        refused: { title: 'Command Airlock', at: [17, 7], refusal: 'That object is gone.' },
    };
    const CONTENTS_MATCHES = ['Medkit', 'Medical Patch', 'Brute Patch', 'Burn Patch', 'Gauze', 'Health Scanner', 'Portable Defibrillator'];

    // Bodies continue below: the palette, the maps, Map Check, rooms, then the builders.

    // ══ Maps (MapEditorMapLists): Official, then Dev (only with Show dev maps), then the player's own ══
    const MAPS = [
        ['Official', 'Classic MiniStation'], ['Official', 'Firststation'], ['Dev', 'Disposal test'],
        ['Your maps', 'quicksave_2026-12-20_14-05'], ['Your maps', 'medbay-rework'], ['Your maps', 'scenario-testroom-autosave'],
    ];

    // ══ Map Check (MapEditorValidationView): the real issue texts, on this station's rooms ══
    // sev, title, category, body, checks ([label, ok]), actions (locate, show)
    const ISSUES = [
        ['error', 'Offered jobs missing spawn markers', 'jobs', 'Every offered job needs an authored spawn marker. Add them under Scripts → Spawn Points.',
            [['Assistant', true], ['Captain', true], ['Security Officer', false], ['Station Engineer', false]], { show: true }],
        ['error', 'Nuclear requirements incomplete', 'game modes', 'Nuclear Emergency and Secret require an operative marker, nuclear device and authentication disk. The operative marker is under Scripts → Spawn Points.',
            [['Operative marker', true], ['Nuclear device', true], ['Authentication disk', false]], { show: true }],
        ['warning', 'No air alarm in Medbay (6, 4)', 'atmos', 'No air alarm in Medbay (6, 4), so nothing controls its 1 vent and 1 scrubber. Place one on a wall facing into the room.', null, { locate: true }],
        ['warning', 'Open Supply pipe end at (24, 9)', 'atmos', 'Open Supply pipe end at (24, 9): the pipe stops here, joined to nothing. Run it on to a device or another pipe, or remove the loose end.', null, { locate: true }],
        ['warning', 'Room air at (14, 12) isn\'t in a sealed room', 'atmos', 'Room air at (14, 12) isn\'t in a sealed room, so it leaks away from round start. Close the room with walls and doors.', null, { locate: true }],
        ['warning', 'Coffee Machine at (19, 4) has no table', 'furniture', 'Coffee Machine at (19, 4) has no table, so it stands on the floor. Place a table on its tile.', null, { locate: true, show: true }],
        ['warning', 'Leads nowhere: Delta', 'patrol', 'Delta has no next beacon.', null, { locate: true }],
    ];
    const GAME_MODE = 'Secret';

    // ══ Rooms (Scripts › Rooms, MapEditorAreaView) on the drawn station: name, department, colour, [c, r, w, h] ══
    const ROOMS = [
        ['Medbay', 'Medical', '#34e2ec', [4, 2, 6, 5]], ['Bridge', 'Command', '#1652b7', [16, 2, 9, 5]], ['Hallway', 'Hallways', '#b9b9b9', [4, 8, 21, 2]],
        ['Engineering', 'Engineering', '#ffd200', [4, 11, 6, 3]], ['Security', 'Security', '#b20500', [22, 11, 3, 3]],
    ];
    const DEPARTMENTS = ['', 'Command', 'Security', 'Engineering', 'Medical', 'Science', 'Service', 'Cargo', 'Maintenance', 'Hallways'];
    const AMBIENCE = ['Department default', 'engineering', 'maintenance', 'medical', 'morgue', 'station'];
    const LIGHTING = ['Department default', 'warm', 'neutral', 'cold', 'fluorescent', 'sodium'];
    const ACCESS = ['Command', 'Security', 'Engineering', 'Medical', 'Science', 'Cargo', 'Service', 'Civilian', 'Bridge', 'CaptainsOffice', 'ChangeId',
        'EVA', 'Armory', 'EvidenceLockup', 'AIUpload', 'Maintenance', 'Crew'];
    // What each department's access is, for the preview while "Use department access" is on.
    const DEPT_ACCESS = { Command: ['Command', 'Bridge'], Security: ['Security'], Engineering: ['Engineering'], Medical: ['Medical'], Science: ['Science'],
        Service: ['Service'], Cargo: ['Cargo'], Maintenance: ['Maintenance'], Hallways: [] };

    // ══ Starting air (MapEditorGasMarkerView) ══
    const GAS_KINDS = {
        'Line fill': ['Fills the pipe network on this line of its tile, once at round start.', 'Air', '300'],
        'Room air': ['Gives the room around it this air, once at round start. Doors bound the room.', 'Vacuum', '101.325'],
        'Gas source': ['Holds its tile at this mix and pressure for the whole round. Use it in a sealed storage chamber.', 'Air', '500'],
    };
    const GAS_LINES = ['Supply', 'Mixed', 'Waste', 'Surface'];
    const GAS_MIXES = ['Air', 'Oxygen', 'Nitrogen', 'Carbon Dioxide', 'Plasma', 'Water Vapour', 'Vacuum', 'Custom'];
    const GASES = ['Oxygen', 'Nitrogen', 'Carbon Dioxide', 'Plasma', 'Water Vapour'];

    // ══ Patrol beacons (MapEditorPatrolPanel), in name order ══
    const BEACONS = [['Alpha', 'Bravo', [5, 8]], ['Bravo', 'Charlie', [12, 9]], ['Charlie', 'Delta', [19, 8]], ['Delta', '(nowhere)', [24, 9]]];
    const LIQUIDS = ['Blood', 'Feces', 'Oil', 'Space Cola', 'Space Lube', 'Urine', 'Vomit', 'Water', 'Welding Fuel'];

    // ══ The page's font trial (web-only; owner, 2026-12-20: "add a font selector so I can see how this would look with
    // other fonts"; then "lets do Kode mono": the redraw's labels are Kode Mono Bold) ══
    // It sets --ui-font-label and --ui-font-text on the redraw only; the game's look keeps Disket and Kode Mono. Each face is drawn at the size that gives it the cap
    // height (labels) or x-height (text) of the face the game uses, measured here, so faces are judged by their shape, not
    // their size. Labels draw in capitals, as Disket's a-z do. All but the project's own faces are Google Fonts (OFL).
    // [id, chip name, CSS family, weight, note]
    const LABEL_FACES = [
        ['kode', 'Kode Mono', 'Kode Mono Bold', 'normal', 'Chosen for the redraw (owner, 2026-12-20): the text face in bold, one family for everything.'],
        ['disket', 'Disket Mono', 'Disket Mono Bold', 'normal', 'In the game: wide, monospaced capitals.'],
        ['chakra', 'Chakra Petch', 'Chakra Petch', '600', 'The speech bubbles’ face: squared corners, a sci-fi cut.'],
        ['oxanium', 'Oxanium', 'Oxanium', '600', 'Squared and technical, narrower than Disket.'],
        ['rajdhani', 'Rajdhani', 'Rajdhani', '700', 'Condensed and squared: long names in less room.'],
        ['titillium', 'Titillium Web', 'Titillium Web', '600', 'Clean and slightly technical; common in game UIs.'],
        ['barlow', 'Barlow Condensed', 'Barlow Condensed', '600', 'Industrial and condensed, like signage.'],
        ['bai', 'Bai Jamjuree', 'Bai Jamjuree', '600', 'Chakra Petch’s sibling, rounder and calmer.'],
        ['sharetech', 'Share Tech Mono', 'Share Tech Mono', '400', 'A terminal mono, lighter than Disket.'],
        ['grotesk', 'Space Grotesk', 'Space Grotesk', '600', 'A neutral grotesque with some character.'],
        ['inter', 'Inter', 'Inter', '600', 'Plain and very legible.'],
        ['spessman', 'Spessman', 'SpessmanFont', 'normal', 'The game’s terminal face (in Assets).'],
    ];
    const TEXT_FACES = [
        ['kode', 'Kode Mono', 'Kode Mono', '400', 'In the game.'],
        ['chakra', 'Chakra Petch', 'Chakra Petch', '400', 'The speech bubbles’ face.'],
        ['jetbrains', 'JetBrains Mono', 'JetBrains Mono', '400', 'A coder’s mono, tall and open.'],
        ['plex', 'IBM Plex Mono', 'IBM Plex Mono', '400', 'A mono with a typewriter touch.'],
        ['sharetech', 'Share Tech Mono', 'Share Tech Mono', '400', 'A terminal mono.'],
        ['titillium', 'Titillium Web', 'Titillium Web', '400', 'Proportional, slightly technical.'],
        ['inter', 'Inter', 'Inter', '400', 'Proportional and very legible.'],
        ['atkinson', 'Atkinson Hyperlegible', 'Atkinson Hyperlegible', '400', 'Made so similar letters stay apart.'],
        ['liberation', 'Liberation Sans', 'LiberationSans', '400', 'The shipped bubble face (in Assets).'],
    ];
    const faceOf = (list, id) => {
        const f = list.find(x => x[0] === id) || list[0];
        return { id: f[0], name: f[1], family: f[2], weight: f[3], note: f[4] };
    };
    const stored = k => {
        try {
            return localStorage.getItem(k);
        } catch {
            return null;
        }
    };
    const FONT = { label: stored('me-redraw-font-label') || 'kode', text: stored('me-redraw-font-text') || 'kode' };
    const FK = { label: 1, text: 1 };

    // The height of a letter's ink at 100 px: H for a label face's capitals, x for a text face's lower case.
    function inkHeight(f, ch) {
        const ctx = (inkHeight.c ||= document.createElement('canvas').getContext('2d'));
        ctx.font = `${f.weight} 100px "${f.family}"`;
        return ctx.measureText(ch).actualBoundingBoxAscent || 70;
    }

    async function pickFont(kind, id) {
        FONT[kind] = id;
        try {
            localStorage.setItem('me-redraw-font-' + kind, id);
        } catch { /* private mode: the pick lasts the visit */ }
        const L = faceOf(LABEL_FACES, FONT.label);
        const T = faceOf(TEXT_FACES, FONT.text);
        const L0 = faceOf(LABEL_FACES, 'disket');
        const T0 = faceOf(TEXT_FACES, 'kode');
        await Promise.all([L, T, L0, T0].map(f => document.fonts.load(`${f.weight} 100px "${f.family}"`, f === L || f === L0 ? 'H' : 'x').catch(() => null)));
        FK.label = L.id === L0.id ? 1 : inkHeight(L0, 'H') / inkHeight(L, 'H');
        FK.text = T.id === T0.id ? 1 : inkHeight(T0, 'x') / inkHeight(T, 'x');
        document.querySelectorAll('[data-me-font]').forEach(b => b.classList.toggle('is-on', b.dataset.meFont === `${b.dataset.kind}:${FONT[b.dataset.kind]}`));
        render();
    }

    // After a render: each element in a picked face gets that face's weight and its size times the face's factor (all
    // sizes read before any is written, so a child's inherited size is scaled once). The families carry a marker
    // (me-label, me-text) so an element's face can be told from its computed font-family.
    function applyFonts() {
        const L = faceOf(LABEL_FACES, R() ? FONT.label : 'disket');
        const T = faceOf(TEXT_FACES, R() ? FONT.text : 'kode');
        const root = mount.querySelector('.map-editor-root');
        root.style.setProperty('--ui-font-label', `"${L.family}", me-label`);
        root.style.setProperty('--ui-font-text', `"${T.family}", me-text`);
        if (L.id === 'disket' && T.id === 'kode') return;
        const read = [...mount.querySelectorAll('.unity-text-element, input')].map(e => {
            const cs = getComputedStyle(e);
            return [e, cs.fontFamily, parseFloat(cs.fontSize)];
        });
        read.forEach(([e, family, size]) => {
            if (L.id !== 'disket' && family.includes('me-label')) {
                e.style.fontSize = size * FK.label + 'px';
                e.style.fontWeight = L.weight;
                e.style.textTransform = 'uppercase';
            } else if (T.id !== 'kode' && family.includes('me-text')) {
                e.style.fontSize = size * FK.text + 'px';
                e.style.fontWeight = T.weight;
            }
        });
    }

    // ══ State: what the view model holds, plus what stands in for the server ══
    const fresh = () => ({
        tool: 'construct', mode: 0, sub: [0, 0, 0, 0], folder: {}, page: 0, search: '', size: 'normal',
        picked: null, variant: {}, pop: null,
        view: null, legendOpen: true, roomAir: false, paused: false, admin: true, trace: null, realLight: false,
        layers: Object.fromEntries(LAYERS.map(l => [l, l !== 'Scripts' && l !== 'Areas'])),
        set: { autoSubfloor: true, alwaysPower: false, invincible: true, debug: false },
        cam: { fov: 75, zoomSpeed: 5, rotSpeed: 5 }, rot: 0, zoom: 0,
        undo: 3, redo: 0,
        mapName: 'Classic MiniStation', saved: 'unsaved', saveName: 'Classic MiniStation', devMaps: false,
        check: { filter: 'all', open: -1, ignored: new Set() },
        room: null, gas: null, liquid: { name: 'Water', litres: 10 },
        object: null, contents: null, cSearch: '', cPick: 0, amount: '1', addInto: null,
        selection: null, toast: null, hideUI: false, sandbox: false,
        roomWall: null, roomFloor: null,
        // Redraw, the Templates tool: the dock's tab and kind, what is held, the save form, and what was placed.
        tpls: freshTemplates(), tplNext: 100, tplTab: 0, tplKind: null, held: null, heldRot: 0, ghostAt: [13, 8], tplDraw: false, tplForm: null, tplOver: null,
        tplRename: null, tplName: '', tplDelete: null, tplSaveName: '', placed: [], unplaced: [], pan: [0, 0],
    });
    let S = null; // fresh(), at the end of the file: the templates it copies are declared further down

    // The page's look: 'redraw' (the owner's changes, drawn by editor/map-editor-redraw.css) or 'game' (the shipped tree
    // and sheet). The look and the redraw's slot size outlive a scene change.
    let LOOK = 'redraw';
    let SLOT = 120;
    const R = () => LOOK === 'redraw';
    const own = (e, colour) => {
        e.style.setProperty('--owner', colour);
        e.classList.add('map-editor-owned');
        return e;
    };

    // ══ Small parts the views share ══════════════════════════════════════
    // MapEditorChrome.WithHint: the button in a wrapper with its hover hint, a floating plate whose caret points back.
    function withHint(button, label, side, keys = []) {
        const hint = VE('map-editor-toolbar-hint map-editor-toolbar-hint--opens-' + side, { style: { display: 'none' } },
            caret(side), Label('map-editor-toolbar-hint__label', label), keys.map(k => Label('map-editor-key', k.toUpperCase())));
        button.addEventListener('mouseenter', () => { if (!S.pop || S.pop === 'check') hint.style.display = 'flex'; });
        button.addEventListener('mouseleave', () => { hint.style.display = 'none'; });
        return VE('map-editor-toolbar-btn-wrap', {}, button, hint);
    }

    // MapEditorPopoverPlacement.CreateCaret: --left on a plate opening right, --right on one opening left, --up under a bar.
    const caret = side => VE('map-editor-caret map-editor-caret--' + ({ right: 'left', left: 'right', down: 'up' }[side]), { name: 'caret' });

    function iconButton(glyph, o = {}) {
        const b = Button('map-editor-icon-btn' + (o.cls ? ' ' + o.cls : ''), null, o);
        b.append(Icon('map-editor-icon-btn__icon', glyph));
        return b;
    }

    const strip = (horizontal, ...kids) => VE('map-editor-toolbar-strip' + (horizontal ? ' map-editor-toolbar-strip--horizontal' : ''), {}, ...kids);

    // MapEditorView.SwitchRow: a label and a switch whose track takes the click.
    const switchRow = (label, on, act, o = {}) => VE('map-editor-switch-row', o, Label('map-editor-switch-row__label', label),
        VE('map-editor-switch' + (on ? ' map-editor-switch--on' : '') + (o.disabled ? ' me-disabled' : ''), { act: o.disabled ? null : act }, VE('map-editor-switch__thumb')));

    // MapEditorSliderRow: label and value over a slider.
    function sliderRow(label, value, min, max, unit, act, logScale) {
        const frac = logScale ? Math.log(value / min) / Math.log(max / min) : (value - min) / (max - min);
        return VE('map-editor-slider-row', {},
            VE('', { style: { flexDirection: 'row', justifyContent: 'space-between' } },
                Label('map-editor-slider-row__label', label), Label('map-editor-slider-row__value', Math.round(value) + unit)),
            Slider('map-editor-slider-row__slider', frac, { data: { slide: act, min, max, log: logScale ? '1' : '' } }));
    }

    // MapEditorChrome.FillHint: lower-case words, " — " as " · ", key names as chips ("Shift-drag" reads [SHIFT] drag).
    function fillHint(bar, text) {
        bar.textContent = '';
        const t = (text || '').replace(/ — /g, ' · ');
        const re = /(?<!\w)(Shift|Ctrl|Cmd|Alt|Esc|Del|R|V)(?!\w)/g;
        let at = 0;
        let m;
        const words = s => s && bar.append(Label('map-editor-hint__text', s.toLowerCase()));
        while ((m = re.exec(t))) {
            if (m.index < at) continue;
            words(t.slice(at, m.index));
            bar.append(Label('map-editor-key', m[1].toUpperCase()));
            at = m.index + m[1].length;
            if (t[at] === '+' || t[at] === '-') {
                at++;
                words(' ');
            }
        }
        words(t.slice(at));
    }

    // The world point of a tile's centre, then the screen: the station is drawn on a 1200 × 675 board shown at 1.6×,
    // turned and zoomed about its centre by the camera.
    const TILE = 40;
    function screenOf(c, r, dy = 0) {
        const s = Math.pow(1.18, S.zoom);
        const a = S.rot * Math.PI / 2;
        const px = (c - S.pan[0]) * TILE + TILE / 2 - 600;
        const py = (r - S.pan[1]) * TILE + TILE / 2 + dy - 337.5;
        return [1.6 * (600 + s * (px * Math.cos(a) - py * Math.sin(a))), 1.6 * (337.5 + s * (px * Math.sin(a) + py * Math.cos(a)))];
    }
    const tilePx = () => TILE * 1.6 * Math.pow(1.18, S.zoom);

    // ══ The tool bar, top centre (MapEditorView.BuildToolBar) ═════════════
    function buildToolBar() {
        const tools = strip(true, TOOLS_NOW().map(([id, glyph, label, key]) => {
            const b = iconButton(glyph, { cls: 'map-editor-icon-btn--tool-' + id + (S.tool === id ? ' map-editor-icon-btn--active' : '') + (R() ? ' map-editor-icon-btn--coded' : ''), act: 'tool:' + id });
            b.append(Label('map-editor-icon-btn__key', key));
            return withHint(b, label, 'down', [key]);
        }));
        const history = strip(true,
            withHint(iconButton('undo', { name: 'undo-btn', act: 'undo', cls: S.undo > 0 ? '' : 'map-editor-icon-btn--disabled' }), 'Undo', 'down', ['Ctrl', 'Z']),
            withHint(iconButton('redo', { name: 'redo-btn', act: 'redo', cls: S.redo > 0 ? '' : 'map-editor-icon-btn--disabled' }), 'Redo', 'down', ['Ctrl', 'Y']));
        const persistence = strip(true,
            popoverButton('saveAs', 'saveMenu', 'Save map', 'down', ['Ctrl', 'S']),
            popoverButton('openMap', 'maps', 'Load map', 'down', ['Ctrl', 'Shift', 'O']),
            saveChip());
        if (S.sandbox) show(persistence, false);
        return VE('map-editor-region map-editor-region--top', {}, tools, history, persistence);
    }

    // A cell that opens a popover; it stays outlined while its popover is open.
    function popoverButton(glyph, key, label, side, keys) {
        const b = iconButton(glyph, { name: key + '-btn', act: 'pop:' + key, cls: S.pop === key ? 'map-editor-icon-btn--active' : '' });
        const wrap = withHint(b, label, side, keys);
        wrap.dataset.anchor = key;
        return wrap;
    }

    // MapEditorSaveChip: whether the map on screen is saved.
    function saveChip() {
        const [cls, text, tip] = {
            unsaved: ['map-editor-save-chip--unsaved', 'Unsaved changes', `${S.mapName}: edits since it was last saved. Ctrl+S saves them.`],
            saved: ['map-editor-save-chip--saved', 'Saved 14:32', `Saved as ${S.mapName} at 14:32.`],
            opened: ['', S.mapName, `${S.mapName}: no changes since it was opened.`],
        }[S.saved];
        return VE('map-editor-save-chip ' + cls, { name: 'save-chip', title: tip }, VE('map-editor-save-chip__dot'), Label('map-editor-save-chip__text', text));
    }

    // ══ The view tools, top left (BuildViewTools, AddSystemsViewToggle, BuildMapCheckButton) ══
    function buildViewTools() {
        const views = strip(false, ['atmos', 'power', 'patrol'].map(v => withHint(
            iconButton(SYS[v].glyph, { name: 'systems-view-' + v, act: 'view:' + v, cls: (S.view === v ? 'map-editor-icon-btn--active' : '') + (R() ? ' map-editor-icon-btn--coded map-editor-icon-btn--view-' + v : '') }), SYS[v].hint, 'right')),
        withHint(iconButton('lightbulb', { name: 'systems-view-real-lighting', act: 'reallight', cls: (S.realLight ? 'map-editor-icon-btn--active' : '') + (R() ? ' map-editor-icon-btn--coded map-editor-icon-btn--view-light' : '') }), 'Real lighting', 'right'));
        const issues = liveIssues();
        const worst = issues.some(i => i[0] === 'error') ? 'danger' : issues.length ? 'warning' : '';
        const check = iconButton('warning', { name: 'map-check-btn', act: 'pop:check', cls: S.pop === 'check' ? 'map-editor-icon-btn--active' : '' });
        check.append(VE('map-editor-icon-btn__alert' + (worst ? ' map-check__dot--' + worst : '')));
        const checkWrap = withHint(check, 'Map check', 'right');
        checkWrap.dataset.anchor = 'check';
        return VE('map-editor-region map-editor-region--top-left', {},
            strip(false, popoverButton('layers', 'layers', 'Layers', 'right'), popoverButton('settings', 'settings', 'Settings', 'right')),
            views, strip(false, checkWrap), buildTrace());
    }

    // ══ The camera column, top right (BuildCameraColumn): dial and reset, then the sim bar and legend ══
    function buildCameraColumn() {
        const dial = VE('map-editor-camera-dial', { name: 'camera-dial' }, VE('map-editor-camera-dial__ring', { name: 'camera-dial-ring' }), VE('map-editor-camera-dial__wedge'));
        const band = (23.75 + 50) / 2;
        DIAL.forEach(([glyph, name], i) => {
            const a = i * Math.PI / 2;
            dial.append(VE('map-editor-camera-dial__btn', { name, style: { left: 50 + Math.sin(a) * band + 'px', top: 50 - Math.cos(a) * band + 'px' } },
                Icon('map-editor-camera-dial__btn-icon', glyph)));
        });
        const hub = Button('map-editor-camera-dial__open' + (S.pop === 'camera' ? ' map-editor-camera-dial__open--active' : ''), null, { name: 'camera-dial-open', title: 'Camera options', act: 'pop:camera' });
        hub.append(Icon('map-editor-camera-dial__open-icon', 'camera'));
        dial.append(hub);
        dial.dataset.anchor = 'camera';
        wireDial(dial);
        const camera = VE('map-editor-camera-column', {}, dial, strip(false, withHint(iconButton('resetPosition', { act: 'reset' }), 'Reset view', 'left')));
        return VE('map-editor-region map-editor-region--top-right map-editor-right-column', {}, camera, buildSimBar(), buildLegend());
    }

    // The quadrant under the pointer lights as a wedge (Painter2D in the game; an SVG path here).
    function pointDial(dial, q) {
        if (+dial.dataset.q === q) return;
        dial.querySelectorAll('.map-editor-camera-dial__btn').forEach((v, i) => v.classList.toggle('map-editor-camera-dial__btn--pointed', i === q));
        dial.querySelector('.map-editor-camera-dial__wedge').innerHTML = q < 0 ? '' : wedgeSvg(q);
        dial.dataset.q = q;
    }

    function wireDial(dial) {
        dial.addEventListener('pointermove', e => pointDial(dial, quadrantAt(dial, e)));
        dial.addEventListener('pointerleave', () => pointDial(dial, -1));
        dial.addEventListener('click', e => {
            if (e.target.closest('.map-editor-camera-dial__open')) return;
            const q = quadrantAt(dial, e);
            if (q === 0) S.zoom = Math.min(4, S.zoom + 1);
            if (q === 2) S.zoom = Math.max(-3, S.zoom - 1);
            if (q === 1) S.rot = (S.rot + 1) % 4;
            if (q === 3) S.rot = (S.rot + 3) % 4;
            if (q >= 0) render();
        });
    }

    function quadrantAt(dial, e) {
        const r = dial.getBoundingClientRect();
        const k = r.width / 100;
        const x = (e.clientX - r.left) / k - 50;
        const y = (e.clientY - r.top) / k - 50;
        const d = Math.hypot(x, y);
        if (d < 23.75 || d > 50) return -1;
        return (Math.round(Math.atan2(x, -y) * 180 / Math.PI / 90) + 4) % 4;
    }

    function wedgeSvg(q) {
        const r0 = 23.75 - 1;
        const r1 = 50;
        const a0 = (q * 90 - 45) * Math.PI / 180;
        const a1 = (q * 90 + 45) * Math.PI / 180;
        const p = (r, a) => `${(50 + Math.sin(a) * r).toFixed(2)} ${(50 - Math.cos(a) * r).toFixed(2)}`;
        return `<svg viewBox="0 0 100 100" width="100" height="100" style="position:absolute;left:0;top:0;overflow:visible"><path d="M${p(r0, a0)}L${p(r1, a0)}A${r1} ${r1} 0 0 1 ${p(r1, a1)}L${p(r0, a1)}A${r0} ${r0} 0 0 0 ${p(r0, a0)}Z" style="fill:var(--wedge-color)"/></svg>`;
    }

    // ══ Systems views: sim bar, legend, trace panel, trace label (MapEditorSystemsSimBar, …ViewUi, …TracePanel) ══
    function buildSimBar() {
        const bar = VE('map-editor-systems-sim', { name: 'systems-sim' });
        show(bar, !!S.view || S.paused);
        if (S.view === 'atmos') bar.append(Button('map-editor-systems-sim__button' + (S.roomAir ? ' map-editor-systems-sim__button--on' : ''), 'Room air',
            { name: 'systems-room-air', title: 'Tint floors by pressure', act: 'roomair', style: { marginLeft: '0' } }));
        if (S.paused) bar.append(Label('map-editor-systems-sim__paused', 'PAUSED', { name: 'systems-sim-paused', title: 'Atmospherics and power are paused for everyone on the server.' }));
        bar.append(VE('map-editor-systems-sim__spacer'));
        if (S.admin) {
            bar.append(Button('map-editor-systems-sim__button' + (S.paused ? ' map-editor-systems-sim__button--on' : ''), S.paused ? 'Resume' : 'Pause',
                { name: 'systems-sim-pause', title: 'Pause atmospherics and power for everyone', act: 'pause' }));
            const step = Button('map-editor-systems-sim__button', 'Step', { name: 'systems-sim-step', title: 'Run atmospherics and power one tick', act: S.paused ? 'step' : null });
            if (!S.paused) step.classList.add('unity-disabled');
            bar.append(step);
        }
        return bar;
    }

    function buildLegend() {
        const legend = VE('map-editor-systems-legend' + (S.legendOpen ? '' : ' map-editor-systems-legend--collapsed'), { name: 'systems-legend' });
        show(legend, !!S.view);
        if (!S.view) return legend;
        const toggle = Button('map-editor-header-icon-btn', null, { title: S.legendOpen ? 'Hide legend' : 'Show legend', act: 'legend' });
        toggle.append(Icon('map-editor-header-icon-btn__icon', S.legendOpen ? 'chevronUp' : 'chevronDown'));
        legend.append(VE('map-editor-systems-legend__header', {}, Label('map-editor-systems-legend__title', SYS[S.view].title), toggle));
        if (S.legendOpen) legend.append(ScrollView('map-editor-systems-legend__body', {}, SYS[S.view].legend.map(([swatches, text]) =>
            VE('map-editor-systems-legend__row', {}, VE('map-editor-systems-legend__swatches', {},
                swatches.map(c => VE('map-editor-systems-legend__swatch', { style: { backgroundColor: c } }))), Label('map-editor-systems-legend__text', text)))));
        return legend;
    }

    function buildTrace() {
        const t = S.trace && TRACES[S.trace];
        const panel = VE('map-editor-systems-trace', { name: 'systems-trace' });
        show(panel, !!t);
        if (!t) return panel;
        panel.append(VE('map-editor-systems-trace__header', {}, Label('map-editor-systems-trace__title', 'TRACE'),
            S.paused && Label('map-editor-systems-trace__paused', 'Paused', { name: 'systems-trace-paused', title: 'The simulation is paused, so these numbers hold still.' }),
            Button('map-editor-systems-trace__button', 'Clear', { name: 'systems-trace-close', title: 'Stop tracing', act: 'trace:' })));
        let k = 0;
        panel.append(ScrollView('map-editor-systems-trace__body', {}, t.sections.map((s, i) => VE('map-editor-systems-trace__section', { name: 'systems-trace-network-' + i },
            VE('map-editor-systems-trace__heading', {}, VE('map-editor-systems-legend__swatch', { style: { backgroundColor: s.colour } }), Label('map-editor-systems-trace__network', s.label)),
            s.rows.map(([l, v]) => VE('map-editor-systems-trace__row', {}, Label('map-editor-systems-trace__label', l), Label('map-editor-systems-trace__value', v))),
            Label('map-editor-systems-trace__subtitle', s.devices.length ? `Devices (${s.devices.length}), click one to find it` : 'No devices attached.'),
            s.devices.map(([name, detail]) => {
                const b = Button('map-editor-systems-trace__device', null, { name: 'systems-trace-locate-' + k++, title: `${name}: click to move the camera here`, act: 'toast:Camera moved to ' + name });
                b.append(Label('map-editor-systems-trace__device-name', name), Label('map-editor-systems-trace__device-detail', detail));
                return b;
            })))));
        return panel;
    }

    // The label riding the traced tile, and the rooms' names: both under the HUD, at index 0 of the root.
    function buildWorldLabels() {
        const layer = VE('', { name: 'systems-trace-labels', style: { position: 'absolute', left: '0', top: '0', right: '0', bottom: '0', pointerEvents: 'none' } });
        const t = S.trace && TRACES[S.trace];
        if (t) {
            const [x, y] = screenOf(t.at[0], t.at[1], -0.6 * TILE);
            layer.append(VE('map-editor-systems-trace-label', { name: 'systems-trace-label', style: { position: 'absolute', left: x + 'px', top: y + 'px' } },
                t.sections.map(s => Label('map-editor-systems-trace-label__line', s.label, { style: { borderBottomColor: s.colour } }))));
        }
        const names = VE('', { name: 'area-name-labels', style: { position: 'absolute', left: '0', top: '0', right: '0', bottom: '0', pointerEvents: 'none' } });
        if (S.layers.Areas) ROOMS.forEach(([name, , colour, [c, r, w]]) => {
            const [x, y] = screenOf(c + (w - 1) / 2, r);
            names.append(Label('map-editor-area-name', name, { style: { position: 'absolute', left: x + 'px', top: y + 'px', borderBottomColor: colour } }));
        });
        return [names, layer];
    }

    // ══ Popovers (MapEditorView.RefreshPopover, CreatePopoverWindow) ═══════
    function popoverWindow(key, body) {
        return VE('map-editor-popover' + (['maps', 'saveMenu', 'area', 'gasMarker'].includes(key) ? ' map-editor-popover--wide' : ''), { name: 'popover-' + key },
            VE('map-editor-popover-window', {}, VE('map-editor-popover-window__clip', {},
                VE('map-editor-popover-window__header', {}, Label('map-editor-window__title', TITLES[key] || 'Panel'), closeButton('pop:')),
                VE('map-editor-popover-window__body', { name: 'popover-body' }, body))));
    }

    // MapEditorChrome.CloseButton: a bare × in a cell-shaped hit area.
    const closeButton = act => Button('map-editor-popover-close', null, { name: 'popover-close', act }, Label('map-editor-popover-close__glyph', '×'));

    const actionBtn = (text, act, o = {}) => Button('map-editor-action-btn' + (o.primary ? ' map-editor-action-btn--primary' : ''), text, { act, title: o.title, style: o.style });
    const popLabel = (text, style) => Label('map-editor-popover-label', text, { style });

    function popoverBody(key) {
        switch (key) {
            case 'layers':
                return LAYERS.map(l => {
                    const row = switchRow(l, S.layers[l], 'layer:' + l);
                    if (R()) {
                        row.classList.add('map-editor-layer-row');
                        if (S.layers[l]) row.classList.add('map-editor-layer-row--on');
                        row.style.setProperty('--tab', layerHue(l));
                    }
                    return row;
                });
            case 'settings':
                return SETTINGS.filter(([, k]) => k !== 'invincible' || !S.sandbox).map(([label, k]) => switchRow(label, S.set[k], 'set:' + k));
            case 'camera':
                return CAMERA.map(([label, k, min, max, unit]) => sliderRow(label, S.cam[k], min, max, unit, 'cam:' + k));
            case 'maps':
                return mapsBody();
            case 'saveMenu':
                return saveBody();
            case 'area':
                return areaBody();
            case 'gasMarker':
                return gasBody();
            case 'liquid':
                return [sliderRow('Amount', S.liquid.litres, 1, 1000, ' L', 'litres', true), Label('map-editor-popover-hint', 'Or scroll over the map')];
            default:
                return [];
        }
    }

    // Load map: New Map, Open Maps Folder, Show dev maps, then the list by section (MapEditorMapLists.FillLoadList).
    function mapsBody() {
        const list = VE('', { name: 'map-load-list' });
        let section = null;
        MAPS.filter(([sec]) => sec !== 'Dev' || S.devMaps).forEach(([sec, name]) => {
            if (sec !== section) list.append(popLabel(section = sec));
            list.append(VE('map-editor-map-row', {}, Label('map-editor-map-name', name, { style: { flexGrow: '1', flexShrink: '1' } }),
                actionBtn('Load', 'load:' + name), actionBtn('Del', 'toast:Deleted ' + name + '.')));
        });
        const dev = el('unity-toggle map-editor-dev-toggle' + (S.devMaps ? ' unity-toggle--checked' : ''), { name: 'map-show-dev-maps', title: 'List maps made for testing, such as Disposal test', act: 'devmaps' },
            el('unity-toggle__input', {}, el('unity-toggle__checkmark')), Label('unity-toggle__text', 'Show dev maps'));
        return [actionBtn('New Map', 'toast:Started a new empty map.', { style: { marginBottom: '4px' } }),
            actionBtn('Open Maps Folder', 'toast:Opened the maps folder.', { title: 'Drop a shared .zip or .json here, then reopen this list', style: { marginBottom: '8px' } }), dev, list];
    }

    // Save map: the name, the maps it could overwrite, Save Map and Save & Export (MapEditorMapLists.FillOverwriteList).
    function saveBody() {
        const typed = S.saveName.trim().toLowerCase();
        const rows = MAPS.filter(([sec]) => sec !== 'Dev' || S.devMaps).map(([, name]) => {
            const hit = name.toLowerCase() === typed;
            const row = Button('map-editor-map-row', null, { act: 'savename:' + name });
            row.append(Label('map-editor-map-name' + (hit ? ' map-editor-map-name--overwrite-target' : ''), name),
                Label('map-editor-map-badge' + (hit ? ' map-editor-map-badge--warning' : ''), hit ? 'Overwriting' : 'Overwrite'));
            return row;
        });
        return [popLabel('Save Name'), VE('map-editor-search', {}, TextField('map-editor-search-field', S.saveName, { field: 'saveName' })),
            popLabel('Overwrite Existing', { marginTop: '8px' }), VE('', { name: 'save-overwrite-list' }, rows),
            actionBtn('Save Map', 'save', { primary: true, style: { marginTop: '10px' } }),
            actionBtn('Save & Export', 'toast:Exported ' + S.saveName + '.zip. Drag it from the opened folder into Discord.', { title: 'Saves, then opens a folder with a .zip of the map to share',
                style: { marginTop: '6px', marginLeft: '0', marginRight: '0', paddingTop: '8px', paddingBottom: '8px' } }),
            Label('map-editor-popover-hint', 'Export makes a .zip you can drag into Discord. To add someone\'s map, use Open Maps Folder under Load and drop their .zip in.')];
    }

    // Room properties (MapEditorAreaView.BuildAreaPopover): the body also carries .map-editor-area-form.
    function areaBody() {
        const r = S.room;
        const preview = r.useDept ? new Set(DEPT_ACCESS[r.dept] || []) : r.access;
        const invalid = !r.useDept && !r.access.size;
        return [
            Label('', 'Set room properties, then paint its tiles. Save the map to keep your changes.', { style: { whiteSpace: 'normal' } }),
            Label('', 'Room name'), TextField('map-editor-area-field', r.name, { name: 'area-name', field: 'roomName' }),
            Label('', 'Department'), Dropdown('map-editor-area-field', r.dept, { name: 'area-department', act: 'cycle:dept' }),
            Label('', 'Ambience'), Dropdown('map-editor-area-field', r.ambience, { name: 'area-ambience', act: 'cycle:ambience' }),
            Label('', 'Lighting'), Dropdown('map-editor-area-field', r.lighting, { name: 'area-lighting', act: 'cycle:lighting' }),
            switchRow('Use department access', r.useDept, 'usedept', { name: 'area-default-access' }),
            Label('', invalid ? 'Select at least one access level, or use department access.' : 'All selected access levels are required. Department access applies when no override is selected.'),
            Label('', 'Access override — scroll for all levels'),
            ScrollView('map-editor-area-access', { name: 'area-access-levels' }, ACCESS.map(a => switchRow(a, preview.has(a), 'access:' + a, { name: 'area-access-' + a, disabled: r.useDept }))),
            actionBtn('Apply room properties', 'toast:Room properties applied. Save the map to keep them.', { primary: true }),
        ];
    }

    // Starting air (MapEditorGasMarkerView): help, the line for a line fill, the mix, custom percentages, the pressure.
    function gasBody() {
        const g = S.gas;
        const mixes = GAS_MIXES.filter(m => m !== 'Vacuum' || g.kind === 'Room air');
        if (!mixes.includes(g.mix)) g.mix = mixes[0];
        return [
            Label('', GAS_KINDS[g.kind][0], { name: 'gas-marker-help' }),
            g.kind === 'Line fill' && [Label('', 'Pipe line'), Dropdown('map-editor-area-field', g.line, { name: 'gas-marker-line', act: 'cycle:line' })],
            Label('', 'Gas mix'), Dropdown('map-editor-area-field', g.mix, { name: 'gas-marker-mix', act: 'cycle:mix' }),
            show(VE('', {}, GASES.map((gas, i) => [Label('', gas + ' (%)'), TextField('map-editor-area-field', ['21', '79', '0', '0', '0'][i], { name: 'gas-marker-percent-' + i })])), g.mix === 'Custom'),
            show(VE('', {}, Label('', 'Pressure (kPa)'), TextField('map-editor-area-field', g.pressure, { name: 'gas-marker-pressure', field: 'gasPressure' })), g.mix !== 'Vacuum'),
            g.placed && actionBtn('Apply to marker', 'toast:Updated ' + g.kind, { primary: true }),
        ];
    }

    // ══ Map Check (MapEditorValidationView): a popover kept in the layer, shown and hidden ══
    const liveIssues = () => ISSUES.map((x, i) => [...x, i]).filter(x => !S.check.ignored.has(x[6]));

    function buildMapCheck() {
        const all = liveIssues();
        const errors = all.filter(x => x[0] === 'error').length;
        const warnings = all.length - errors;
        const shown = all.filter(x => S.check.filter === 'all' || x[0] === S.check.filter);
        const header = VE('map-check__header', {}, Label('map-check__title', 'Map Check'),
            errors && Label('map-check__badge map-check__danger', errors === 1 ? '1 Error' : `${errors} Errors`),
            warnings && Label('map-check__badge map-check__warning', String(warnings)),
            !all.length && Label('map-check__badge map-check__success', 'Clear'), closeButton('pop:'));
        const filters = VE('map-check__filters', {}, [['all', 'All', all.length], ['error', 'Errors', errors], ['warning', 'Warnings', warnings]].map(([id, label, n]) =>
            Button('map-check__button map-check__filter' + (S.check.filter === id ? ' map-check__filter--active' : ''), `${label}  ${n}`, { name: 'map-check-filter-' + id, act: 'filter:' + id })));
        const issues = ScrollView('map-check__issues', { name: 'map-check-issues' }, shown.length ? shown.map(([sev, title, cat, body, checks, acts, id]) => {
            const open = S.check.open === id;
            const toggle = Button('map-check__issue-toggle', null, { name: 'map-check-toggle-' + id, title: open ? 'Collapse issue' : 'Expand issue', act: 'issue:' + id });
            toggle.append(VE('map-check__dot map-check__dot--' + (sev === 'error' ? 'danger' : 'warning')),
                VE('map-check__heading', {}, Label('map-check__issue-title', title), Label('map-check__category', cat)));
            return VE('map-check__issue' + (open ? ' map-check__issue--open' : ''), { name: 'map-check-issue-' + id }, toggle,
                open && VE('map-check__detail', {}, Label('map-check__body', body),
                    checks && VE('map-check__checks', {}, checks.map(([l, ok]) => VE('map-check__check', {}, Label('map-check__check-label', l),
                        Label(ok ? 'map-check__success' : 'map-check__danger', ok ? 'OK' : 'MISSING')))),
                    VE('map-check__actions', {},
                        acts.locate && Button('map-check__button', 'Locate', { title: 'Move the camera to this spot on the map', act: 'toast:Camera moved to ' + title }),
                        acts.show && Button('map-check__button', 'Show in palette', { title: 'Search the palette for what this needs', act: 'showpal:' + id }),
                        sev === 'warning' && Button('map-check__button', 'Ignore', { act: 'ignore:' + id }))));
        }) : Label('map-check__empty', 'No issues.'));
        const footer = VE('map-check__footer', {}, Label('map-check__status' + (errors ? ' map-check__danger' : ''), errors ? 'Errors block round start.' : 'Map is playable.',
            { title: `Game mode: ${GAME_MODE}. Saving is always allowed. Ignoring warnings only hides them in this editor.` }),
        S.check.ignored.size && Button('map-check__button', 'Unignore ' + S.check.ignored.size, { name: 'map-check-unignore', act: 'unignore' }));
        const pop = VE('map-editor-popover map-editor-popover--check', { name: 'map-check-popover' }, VE('map-editor-popover-window map-check', { name: 'map-check' }, header, filters, issues, footer));
        return show(pop, S.pop === 'check');
    }

    // ══ The palette: MapEditorCatalog.asset and MapEditorSubTabs, 2026-12-20 ══
    // A sub-tab: [label, glyph, entries] where entries is a string, or an object of folder headings to strings.
    // Entries are separated by |. "Family>A,B" is one slot holding variants; "=kind:arg" says what its icon is:
    // render:<path>, paint:<colour>, panel:<colour>:<plain|split|wood>, liquid:<colour>, job:<glyph>, antag:<glyph>,
    // marker:<colour> (a tinted pipe glyph), room:<colour>. No kind: the sub-tab's glyph stands in (most tiles have no render).
    const POSTER = n => `=render:Assets/Art/Textures/Items/Generic/Posters/${n}.png`;
    const PEEL = '=render:Rendered/BananaPeel.png';
    const DOOR = 'Standard,Double,Double Glass,Glass';
    const posters = ['Poster12Gauge', 'Poster AI', 'Poster Arf', 'Poster Bless', 'Poster Build', 'Poster CC64K', 'Poster Chemicals', 'Poster Clean', 'Poster Cohiba', 'Poster Cola',
        'Poster Cola Nitro', 'Poster Coloroid1', 'Poster Coloroid2', 'Poster Coloroid3', 'Poster Comrade', 'Poster Cult', 'Poster Diagram1', 'Poster Donk', 'Poster Dunk Chips',
        'Poster Eat', 'Poster ED', 'Poster ERP No', 'Poster ERP Yes', 'Poster Fun Police', 'Poster Gauss', 'Poster Gloves', 'Poster Gloves Vandalized', 'Poster Grey Tide',
        'Poster Honk', 'Poster Honk Mother', 'Rebels Poster', 'Poster Horizontal Ripped', 'Poster KC13DOESNOTEXIST', 'Poster Love', 'Poster Mind', 'Poster Mind2',
        'Poster Missing Gloves', 'Poster Nanotrasen', 'Poster Nanotrasen2', 'Poster Nanotrasen3', 'Poster Nanotrasen4', 'Poster NTPDA1000', 'Poster Obey', 'Poster Pod Left',
        'Poster Pod Right', 'Poster Puff', 'Poster Punch', 'Poster Question', 'Poster Red Rum', 'Poster Revolution', 'Poster Robots', 'Poster Rock', 'Poster Safe',
        'Poster Science', 'Poster Smoke', 'Poster Space Left', 'Poster Space Right', 'Poster Spessman', 'Poster SS13', 'Poster SS14', 'Poster Syndicate Recruitment',
        'Poster Take Me Home', 'Poster The Captain Needs You', 'Lusty Xenomorph Poster', 'Poster Vertical Ripped'];
    const POSTER_FILE = { 'Poster Cult': 'Horizontal/PosterCult', 'Poster Dunk Chips': 'Horizontal/PosterDunkChips', 'Rebels Poster': 'Horizontal/Rebels',
        'Lusty Xenomorph Poster': 'Vertical/LustyXeno', 'Poster Grey Tide': 'Vertical/GreyTide', 'Poster Missing Gloves': 'Vertical/Missing', 'Poster Smoke': 'Vertical/Smoke' };
    const posterEntry = n => /Ripped$/.test(n) ? n : n + POSTER(POSTER_FILE[n] || 'Vertical/' + n.replace(/ /g, ''));

    const PALETTE = [
        ['Upper', [
            ['Floors', 'grid', 'Fancy Carpet Red|Bar|Dirt1|Grass|Grey|Grey Dark|Kitchen|Plating|Reinforced|White|Wood'],
            ['Walls & Windows', 'bracket', 'Steel Girder|Steel Girder Plated|Steel Wall|Steel Wall Reinforced|Steel Window|Steel Window Reinforced'],
            ['Doors', 'door', ['Airlock', 'Atmospherics Airlock', 'Chemistry Airlock', 'Civilian Airlock', 'Command Airlock', 'Engineering Airlock'].map(f => f + '>' + DOOR)
                .concat(['External Airlock', 'Firelock>Standard,Glass'], ['Genetics Airlock', 'Maintenance Airlock', 'Medical Airlock', 'Science Airlock'].map(f => f + '>' + DOOR),
                    ['Secure Airlock', 'Secure Maintenance Airlock'], ['Security Airlock', 'Supply Airlock', 'Surgery Airlock', 'Virology Airlock'].map(f => f + '>' + DOOR)).join('|')],
            ['Wall Panels', 'layers', 'Metal=panel:#8F919E:plain|Split Metal=panel:#8F919E:split|Dark=panel:#4D4F59:plain|Split Dark=panel:#4D4F59:split|Light=panel:#D6D9DE:plain|Split Light=panel:#D6D9DE:split|Wood=panel:#6B4229:wood'],
            ['Wall Mounts', 'pin', {
                Lights: 'Light Bulb Fixture' + PEEL + '|Light Tube Fixture' + PEEL,
                Posters: posters.map(posterEntry).join('|'),
                General: 'Air Alarm|APC|Emergency Beacon|Fire Alarm|Fire Extinguisher Cabinet|Gas Sensor|Light Switch' + PEEL + '|Mirror' + PEEL,
            }],
            ['Furniture', 'cube', {
                Crates: 'Supply Crate',
                Lockers: 'Locker|Locker Armory|Locker Atmospherics|Locker Biohazard|Locker Biohazard Custodial|Locker Biohazard Science|Locker Biohazard Security|Locker Biohazard Virology|Locker Bomb|Locker Cargo|Locker CE|Locker Chemistry|Locker Clown|Locker CMO|Locker Engineering|Locker Engineering Electrical|Locker Engineering Welding|Locker Evidence|Locker Fire|Locker Freezer|Locker Freezer Reinforced|Locker Genetics|Locker HOS|Locker Medical|Locker Mime|Locker Mining|Locker Oxygen|Locker QM|Locker Radiation|Locker RD|Locker Reinforced|Locker Robotics|Locker Science|Locker Secure|Locker Surgery|Locker Syndicate|Locker Tools|Locker Virology|Locker Warden|Locker Wardrobe Black|Locker Wardrobe Blue|Locker Wardrobe Green|Locker Wardrobe Grey|Locker Wardrobe Orange|Locker Wardrobe Purple|Locker Wardrobe Rainbow|Locker Wardrobe Red|Locker Wardrobe White|Locker Wardrobe Yellow|Security Locker',
                Plants: 'Plant>Earth,Exotic',
                Seats: 'Dinner Booth|Office Chair>Standard,Blue,Grey|Plastic Chair>Standard,Blue,Grey',
                Tables: 'Table Frame Steel|Table Frame Wood|Table Glass|Table Poker|Table Steel|Table Wood',
                General: 'Floor Drain|Jukebox Blue Green|Sink|Water Cooler',
            }],
            ['Machines', 'settings', {
                Atmos: 'Atmos Injector|Atmos Meter|Canister>Air,Carbon Dioxide,Generic,Nitrogen,Oxygen,Plasma|Large Tank>Air,Oxygen,Plasma|Scrubber|Chamber Intake|Vent',
                Disposal: 'Delivery Chute|Disposal Bin|Disposal Outlet|Disposal Pipe Dispenser',
                Engineering: 'Emitter|Gravity Generator|Grounding Rod|Supermatter Crystal|Supermatter Monitor Console|Tesla Coil',
                Kitchen: 'Blender|Gibber|Microwave|Table Booze Dispenser',
                Medical: 'Chemical Dispenser|Cryotube|Sleeper Bed',
                Power: 'Pac Man Generator|Power Cell Charger|SMES|Solar Panel|Solar Tracking Beacon',
                Supply: 'Cargo Ordering Console|Cargo Pad',
                Vendors: 'Vendor Hot Drinks|Vendor Robust Softdrinks|Vendor Sec Tech|Vendor You Tool',
                General: 'Assembly Frame|Fuel Tank|Nuke Cart|Slot Machine|Water Tank',
            }],
            // Decals: hidden, as in the game while FloorDecalCatalogSettings has no definitions.
            ['Tile Paints', 'grid', 'Dark Blue=paint:#1652B7|Red=paint:#B20500|Yellow=paint:#FFD200|Blue=paint:#3497EC|Purple=paint:#831FC5|Brown=paint:#D6873A|Green=paint:#4DD465|Grey=paint:#B9B9B9|Black=paint:#1F2124|White=paint:#F0F0F0|Dark Green=paint:#439C1E|Dark Red=paint:#800E1E|Maroon=paint:#791500'],
            ['Liquids', 'drop', 'Blood=liquid:#7a1010|Feces=liquid:#5a3b1c|Oil=liquid:#26231d|Space Cola=liquid:#4a2412|Space Lube=liquid:#7fd8e6|Urine=liquid:#d9c64c|Vomit=liquid:#93a33a|Water=liquid:#3d7fd6|Welding Fuel=liquid:#7a5a1e'
                + '|Antitoxin=liquid:#8a8f96|Heat Precursor=liquid:#8a8f96|Heat Product=liquid:#8a8f96|Plasma=liquid:#8a8f96|Precursor A=liquid:#8a8f96|Precursor B=liquid:#8a8f96|Product C=liquid:#8a8f96|Toxin=liquid:#8a8f96|Volatile X=liquid:#8a8f96|Volatile Y=liquid:#8a8f96'],
        ]],
        ['Lower', [
            ['Subfloor', 'dots9', 'Catwalk|Lattice|Plenum'],
            ['Cables', 'bolt', 'Cables'],
            ['Gas Pipes', 'pipe', 'Atmos Connector Port|Filter>Left,Right|Inline Filter>Left,Right|Atmos Freezer|Atmos Heater|Atmos Manifold3|Atmos Manifold4|Mixer>Left,Right|Atmos Pipes Heat Exchange|Atmos Pipes Heat Exchange Junction|Atmos Pipes Mixed|Atmos Pipes Supply|Surface Pipe>Standard,Blue,Cyan,Green,Orange,Purple,Red,Yellow|Atmos Pipes Waste|Atmos Pump Volume|Atmos Valve Digital|Atmos Valve Manual|Gas Pump'],
            ['Disposal Pipes', 'trash', 'Disposal Junction|Disposal Junction Flipped|Disposal Pipes|Disposal Rotator|Disposal Rotator Flipped|Disposal Sorting|Disposal Sorting Flipped|Disposal Trunk|Disposal Y Junction'],
        ]],
        // Items: Tools, Medical and Food & Drink are the catalog's; the other tabs are a sample of theirs.
        ['Items', [
            ['Tools', 'settings', 'Box Cutter|Cardboard Tube|Crowbar|Destination Tagger|Disposal Construct|Dropper|Geiger Counter|Hatchet|Kitchen Knife|Mop|Multitool|Package Wrapper|Parcel|Parcel Bulky|Parcel Huge|Parcel Small|Pinpointer|Rapid Part Exchange Device|Rapid Pipe Dispenser|Screwdriver Blue|Syringe|T Ray Scanner|Toolbox Blue=render:Rendered/ToolboxNote.png|Trash Bag|Welder|Wirecutters|Wrench'],
            ['Materials & Parts', 'cube', 'Electrical Cable|Electrical Wire|Floor Tile|Floor Tile Bar|Floor Tile Grey Dark|Floor Tile Kitchen|Floor Tile White|Floor Tile Wood|Glass Reinforced Sheet|Glass Shard|Glass Sheet|Light Bulb|Light Bulb Broken|Light Tube|Light Tube Broken|Matter Bin|Micro Laser|Power Cell|Power Cell Admin|Steel Girder Unbolted|Steel Reinforced Sheet|Steel Rod|Steel Sheet|Wood Log|Wood Plank'],
            ['Clothing', 'box', 'Backpack|Facewear Gas Mask|Glove Insulated|Jumpsuit Botany|Jumpsuit Engineer|Jumpsuit Grey|Jumpsuit Security|Shoe Hi Tops|Shoe Jackboots|Sunglasses|Syndicate Hardsuit|Syndicate Hardsuit Helmet|Syndicate Magboots|Toolbelt|Trucker Cap'],
            ['Medical', 'cube', 'Brute Patch' + PEEL + '|Burn Patch' + PEEL + '|Epinephrine Medipen|Gauze|Health Scanner|Medical Patch' + PEEL + '|Medkit|Portable Defibrillator'],
            ['Food & Drink', 'box', 'Banana|Banana Peel|Dead Rat Brown|Dead Rat Grey|Donk Pocket' + PEEL + '|Mug|Soda Can>Beeps Soda,Beepy Lime,Canned Air,Canned Laughter,Cola,Duke Purple Tea,Tonic' + PEEL],
            ['Devices', 'bolt', 'Boombox|Flashlight Blue|Headset|Headset Security|ID Card|Nuclear Authentication Disk|PDA|Security ID Card|Security PDA'],
            ['Weapons', 'bolt', 'C20R|C4|Flamethrower|Ion Rifle|Laser Rifle|M4|Security Pistol|Stechkin|Stun Baton|Syndicate Bomb|Syndicate Bomb Beacon|Syndicate Mini Bomb|Taser|X4'],
            ['Misc', 'dots9', 'Bike Horn|Doodad|Emergency Oxygen Tank|Oxygen Tank|Plasma Tank|Poster'],
        ]],
        ['Scripts', [
            ['Spawn Points', 'pin', 'Nuclear Operatives=antag:External/lorc/radioactive.svg|Assistant=job:External/delapouite/person.svg|Captain=job:pin|Doctor=job:pin|Engineer=job:pin|Security=job:External/delapouite/police-officer-head.svg'],
            ['Rooms', 'grid', null],
            ['Starting Air', 'pipe', 'Gas source=marker:rgb(77, 230, 115)|Line fill=marker:rgb(255, 191, 51)|Room air=marker:rgb(179, 128, 255)'],
            ['Creatures', 'External/delapouite/piranha.svg', 'Space Carp=antag:External/delapouite/piranha.svg|Ian=antag:External/delapouite/sitting-dog.svg|Corgi=antag:External/delapouite/sitting-dog.svg|Rat=antag:External/lorc/mouse.svg|Hostile Rat=antag:External/delapouite/rat.svg|Cleanbot=antag:External/delapouite/vacuum-cleaner.svg'],
            ['Patrol', 'External/delapouite/path-distance.svg', 'Patrol Beacon=job:External/delapouite/path-distance.svg'],
        ]],
    ];

    // Parsed: PAL[mode].tabs[sub] = { label, glyph, folders: [[heading, entries]] | null, entries }.
    const parseEntries = (list, tab, mode, sub, folder) => list.split('|').map((tok, i) => {
        const [head, kind = ''] = tok.split('=');
        const [name, vars] = head.split('>');
        const [k, ...arg] = kind.split(':');
        return { key: `${mode}/${sub}/${folder || ''}/${i}`, label: name, variants: vars ? vars.split(',') : null, kind: k || 'glyph', arg: arg.join(':'), glyph: tab, mode, sub };
    });
    const PAL = PALETTE.map(([mode, tabs], m) => ({
        mode, tabs: tabs.map(([label, glyph, list], s) => {
            if (list && typeof list === 'object') {
                const folders = Object.entries(list).map(([hd, l]) => [hd, parseEntries(l, glyph, m, s, hd)]);
                return { label, glyph, folders, entries: folders.flatMap(f => f[1]) };
            }
            return { label, glyph, folders: null, entries: list ? parseEntries(list, glyph, m, s) : [] };
        }),
    }));
    const ENTRY = Object.fromEntries(PAL.flatMap(p => p.tabs.flatMap(t => t.entries.map(e => [e.key, e]))));
    const findEntry = (mode, sub, label) => PAL[mode].tabs[sub].entries.find(e => e.label === label);
    // Folder headings show only on a tab with 20 entries or more and two headings or more.
    const headingsOf = t => (t.folders && t.entries.length >= 20 && t.folders.length >= 2 ? t.folders : null);

    // The redraw's sub-tab colours (owner, 2026-12-20): a --ui-code-* hue, or the colour of the system the tab builds.
    // The catalog would carry them; C# sets each on the tab, its slots and its search group.
    const SUB_HUE = {
        Upper: { Floors: 'sky', 'Walls & Windows': 'indigo', Doors: 'green', 'Wall Panels': 'violet', 'Wall Mounts': 'pink', Furniture: 'orange',
            Machines: 'lime', 'Tile Paints': 'coral', Liquids: 'teal' },
        Lower: { Subfloor: 'indigo', Cables: '--ui-cat-power', 'Gas Pipes': '--ui-cat-atmos', 'Disposal Pipes': 'green' },
        Items: { Tools: 'orange', 'Materials & Parts': 'amber', Clothing: 'pink', Medical: '--ui-cat-medical', 'Food & Drink': 'green', Devices: 'sky',
            Weapons: 'coral', Misc: 'violet' },
        Scripts: { 'Spawn Points': 'green', Rooms: '--ui-tool-room', 'Starting Air': '--ui-cat-atmos', Creatures: 'coral', Patrol: 'indigo' },
    };
    const hue = (m, i) => {
        const v = SUB_HUE[PAL[m].mode][PAL[m].tabs[i].label] || 'sky';
        return `var(${v.startsWith('--') ? v : '--ui-code-' + v})`;
    };
    const hueOf = (m, label) => hue(m, PAL[m].tabs.findIndex(t => t.label === label));
    const entryHue = e => (e.mode != null ? hue(e.mode, e.sub) : hueOf(3, 'Rooms'));
    // A layer in the Layers popover wears the colour of the tab that builds it.
    const LAYER_TAB = { Subfloor: [1, 'Subfloor'], Turfs: [0, 'Floors'], Furniture: [0, 'Furniture'], 'Wall mounts': [0, 'Wall Mounts'], Cables: [1, 'Cables'],
        'Gas pipes': [1, 'Gas Pipes'], Disposals: [1, 'Disposal Pipes'], 'Floor decals': [0, 'Tile Paints'], Areas: [3, 'Rooms'] };
    const layerHue = l => (LAYER_TAB[l] ? hueOf(...LAYER_TAB[l]) : l === 'Items' ? 'var(--ui-cat-items)' : 'var(--ui-cat-scripts)');

    // ══ The library, bottom (BuildBottomDock, MapEditorView.Palette, MapEditorSubcategoryStrip) ══
    // A slot's pitch. The redraw's slot is SLOT wide and 20 px taller, its name inside at the top, 6 px apart.
    const slotW = () => (tplOn() ? Math.round(SLOT * 1.9) + 6 : R() ? SLOT + 6 : 126);
    const slotH = () => (tplOn() ? Math.round(SLOT * 1.6) + 6 : R() ? SLOT + 26 : 153);
    // The game's library floats 16 px in from the screen's edges; the redraw's is docked to the bottom.
    const dockGap = () => (R() ? 0 : 16);
    // The redraw's tab row stands on the dock's top edge, outside it: what sits over the library clears it too.
    const tabsAbove = () => (R() ? 26 : 0);
    const HEADING_H = 24;
    const MESSAGE_H = 70;
    const rowsPerPage = () => (S.size === 'max' ? Math.max(2, Math.min(R() ? 6 : 4, Math.floor((0.6 * H - 74) / slotH()))) : 1);
    // The library's chrome over the rows: the game's 10 padding + 34 header + 30 strip; the redraw's 2 edge + 12 padding
    // + 26 footer, and 30 for the folder row on a tab that has folders (its header stands above the dock).
    const hasFolders = () => !tplOn() && !S.search.trim() && !!headingsOf(PAL[S.mode].tabs[S.sub[S.mode]]);
    const chromeH = () => (R() ? 40 + (hasFolders() ? 30 : 0) : 74);
    const paletteHeight = () => (S.size === 'min' ? (R() ? 14 : 44) : chromeH() + rowsPerPage() * slotH());
    const MODE_CLS = ['upper', 'lower', 'items', 'scripts'];
    const sandboxHidden = label => S.sandbox && ['Spawn Points', 'Creatures', 'Patrol'].includes(label);
    const tabsOf = m => PAL[m].tabs.map((t, i) => [t, i]).filter(([t]) => !sandboxHidden(t.label));

    function buildLibrary() {
        const rail = VE('map-editor-mode-rail');
        if (tplOn()) rail.append(...tplRail());
        else PAL.forEach((p, m) => rail.append(Button('map-editor-mode-tab map-editor-mode-tab--' + MODE_CLS[m] + (S.mode === m ? ' map-editor-mode-tab--active' : ''), p.mode, { act: 'mode:' + m })));
        const searching = !!S.search.trim();
        const subRow = VE('map-editor-subcat-row', {}, tplOn() ? tplSubTabs() : tabsOf(S.mode).map(([t, i]) =>
            Button('map-editor-subcat-tab' + (S.sub[S.mode] === i && !searching ? ' map-editor-subcat-tab--active' : ''), t.label,
                { act: 'sub:' + i, style: R() ? { '--tab': hue(S.mode, i) } : null })));
        const search = VE('map-editor-search', {}, Icon('map-editor-search-icon', 'search'),
            TextField('map-editor-search-field', S.search, { placeholder: tplOn() ? 'Search templates' : 'Search every tab', field: 'search' }));
        const head = Button('map-editor-header-icon-btn' + (S.size === 'min' ? ' map-editor-header-icon-btn--active' : ''), null, { name: 'palette-collapse-btn', act: 'size:min', title: S.size === 'min' ? 'Restore panel' : 'Minimize panel' });
        head.append(Icon('map-editor-header-icon-btn__icon', 'chevronDown'));
        const exp = Button('map-editor-header-icon-btn' + (S.size === 'max' ? ' map-editor-header-icon-btn--active' : ''), null, { name: 'palette-expand-btn', act: 'size:max', title: S.size === 'max' ? 'Restore panel' : 'Expand panel' });
        exp.append(Icon('map-editor-header-icon-btn__icon', 'chevronUp'));
        const buttons = VE('map-editor-library-header__buttons', {}, head, exp);
        // Redraw: how many objects the grid holds sits left of the search.
        const header = R()
            ? VE('map-editor-library-header', {}, subRow, Label('map-editor-library-count', countText(), { name: 'palette-count' }), search, buttons)
            : VE('map-editor-library-header', {}, subRow, search, buttons);

        const viewport = VE('map-editor-grid-viewport', { name: 'palette-viewport' }, VE('map-editor-grid'));
        const strip = buildStrip();
        // Redraw: the pages and the slot size under the grid, centred.
        const body = R()
            ? VE('map-editor-library-body', {}, show(strip, hasFolders()), viewport, VE('map-editor-library-footer', { name: 'palette-footer' }, strip.querySelector('.map-editor-pager'), slotSizer()))
            : VE('map-editor-library-body', {}, strip, viewport);
        const library = VE('map-editor-library', { name: 'object-library' }, header, body);
        if (S.size === 'min') {
            show(rail, false);
            show(body, false);
        }
        const row = R() ? 'map-editor-dock map-editor-dock--' : 'map-editor-bottom-row map-editor-bottom-row--';
        return VE('map-editor-region map-editor-region--bottom ' + row + (tplOn() ? 'templates map-editor-dock--' + TPL_TABS[S.tplTab].cls : MODE_CLS[S.mode]), { style: { height: paletteHeight() + 'px' } }, rail, library);
    }

    // Redraw: what the grid holds, counted ("11 OBJECTS", "23 RESULTS", "4 ROOMS").
    function countText() {
        const n = (count, one, many) => `${count} ${count === 1 ? one : many}`;
        if (tplOn()) {
            const found = tplItems().reduce((a, g) => a + (g[2] || []).filter(t => !t.add).length, 0);
            return S.search.trim() ? n(found, 'RESULT', 'RESULTS') : S.tplTab === 1 ? n(found, 'SHUTTLE', 'SHUTTLES') : n(found, 'ROOM', 'ROOMS');
        }
        if (S.search.trim()) return n(gridItems().reduce((a, g) => a + (g[2] ? g[2].length : 0), 0), 'RESULT', 'RESULTS');
        const t = PAL[S.mode].tabs[S.sub[S.mode]];
        if (t.label === 'Rooms') return n(ROOMS.length, 'ROOM', 'ROOMS');
        const f = currentFolder(t);
        return n(f ? t.folders.find(x => x[0] === f)[1].length : t.entries.length, 'OBJECT', 'OBJECTS');
    }

    // Redraw: the slot size, 80 to 180 px, a slider between a small and a large square.
    function slotSizer() {
        return VE('map-editor-slot-size', { name: 'slot-size', title: `Slot size: ${SLOT} px` },
            VE('map-editor-slot-size__glyph map-editor-slot-size__glyph--small'),
            Slider('map-editor-slot-size__slider', (SLOT - 80) / 100, { data: { slide: 'slot', min: 80, max: 180 } }),
            VE('map-editor-slot-size__glyph map-editor-slot-size__glyph--large'));
    }

    // The strip: a caption, the open tab's folder headings, the pager. Pages are counted once the grid knows its width.
    function buildStrip() {
        const t = PAL[S.mode].tabs[S.sub[S.mode]];
        const searching = !!S.search.trim();
        const hs = searching ? null : headingsOf(t);
        let caption = '';
        if (searching) caption = 'RESULTS FROM EVERY TAB';
        else if (!hs && t.label !== 'Rooms') caption = `${t.entries.length} ${t.entries.length === 1 ? 'OBJECT' : 'OBJECTS'}`;
        if (R()) caption = '';
        const label = show(Label('map-editor-strip-label', caption), !!caption);
        const headings = VE('map-editor-heading-row', { name: 'palette-headings' }, hs && hs.map(([hd, list]) =>
            Button('map-editor-heading-tab' + (currentFolder(t) === hd ? ' map-editor-heading-tab--active' : ''), hd,
                { name: 'heading-tab-' + hd, title: `${hd}: ${list.length}`, act: 'folder:' + hd, style: R() ? { '--tab': hue(S.mode, S.sub[S.mode]) } : null })));
        const pager = VE('map-editor-pager', { name: 'palette-pager', style: { display: R() ? 'flex' : 'none' } },
            Button('map-editor-pager__btn', '‹', { name: 'palette-page-prev', title: 'Previous page (mouse wheel up)', act: 'page:-1' }),
            Label('map-editor-pager__label', '1 / 1', { name: 'palette-page-label' }),
            Button('map-editor-pager__btn', '›', { name: 'palette-page-next', title: 'Next page (mouse wheel down)', act: 'page:1' }));
        return VE('map-editor-library-strip', { name: 'palette-strip' }, label, headings, pager);
    }

    const currentFolder = t => {
        const hs = headingsOf(t);
        if (!hs) return null;
        const key = S.mode + '/' + S.sub[S.mode];
        return S.folder[key] && hs.some(f => f[0] === S.folder[key]) ? S.folder[key] : hs[0][0];
    };

    // What the grid shows: one tab (or its open folder), or every tab's matches grouped under "MODE › TAB".
    function gridItems() {
        if (tplOn()) return tplItems();
        const q = S.search.trim().toLowerCase();
        if (q) {
            const groups = [];
            PAL.forEach((p, m) => tabsOf(m).forEach(([t, i]) => {
                if (t.label === 'Rooms') return;
                const hit = t.entries.filter(e => [e.label, e.label.replace(/ /g, ''), t.label.toLowerCase(), ...(e.variants || [])].some(s => s.toLowerCase().includes(q))
                    || (e.kind === 'paint' && 'paint colour color'.includes(q)) || (e.kind === 'liquid' && 'liquid spill puddle'.includes(q)) || (m === 1 && i === 2 && 'pipe'.includes(q)));
                if (hit.length) groups.push([`${p.mode} › ${t.label}`.toUpperCase(), `${m}-${i}`, hit]);
            }));
            return groups.length ? groups : [[null, null, null, `No matches for "${S.search.trim()}" in any tab.`]];
        }
        const t = PAL[S.mode].tabs[S.sub[S.mode]];
        if (t.label === 'Rooms') return [[null, null, [{ key: 'room/new', label: 'New room', kind: 'create' }, ...ROOMS.map(([name, , colour], i) => ({ key: 'room/' + i, label: name, kind: 'room', arg: colour }))]]];
        const f = currentFolder(t);
        const list = f ? t.folders.find(x => x[0] === f)[1] : t.entries;
        return list.length ? [[null, null, list]] : [[null, null, null, 'Nothing here yet.']];
    }

    // Lays the items out in rows of the columns that fit, then pages: a page holds rowsPerPage() slot rows, and a
    // heading that would end a page moves to the next one. Called after layout, when the viewport has a width.
    function renderGrid(root) {
        const viewport = root.querySelector('.map-editor-grid-viewport');
        const grid = root.querySelector('.map-editor-grid');
        if (!viewport || S.size === 'min') return;
        const cols = Math.max(1, Math.floor(viewport.offsetWidth / slotW()) || 12);
        const rows = [];
        gridItems().forEach(([heading, id, list, message]) => {
            if (heading) rows.push(['heading', heading, HEADING_H, id]);
            if (message) rows.push(['message', message, MESSAGE_H]);
            // Redraw: the narrower New card on a row of templates can leave room for one more.
            const first = tplOn() && list && list[0].add ? 1 + Math.floor((viewport.offsetWidth - Math.round(SLOT * 1.1) - 6) / slotW()) : cols;
            if (list) for (let i = 0, n = first; i < list.length; i += n, n = cols) rows.push(['slots', list.slice(i, i + n), slotH()]);
        });
        // MapEditorPaletteRows.Paginate: a row that doesn't fit starts a page; a heading left at the foot of a page goes
        // with it, unless the heading opened that page (so in Normal size, one row, a search heading has a page alone).
        const cap = paletteHeight() - chromeH();
        const starts = [0];
        let used = 0;
        rows.forEach((row, i) => {
            if (used > 0 && used + row[2] > cap) {
                let start = i;
                let carried = 0;
                if (rows[i - 1][0] === 'heading' && i - 1 > starts[starts.length - 1]) {
                    start = i - 1;
                    carried = rows[i - 1][2];
                }
                starts.push(start);
                used = carried;
            }
            used += row[2];
        });
        const pages = starts.map((st, k) => rows.slice(st, starts[k + 1] ?? rows.length));
        // A new tab, folder, search or width opens on the page holding the picked entry (PageHolding); a pick keeps its page.
        const pageKey = (tplOn() ? `templates|${S.tplTab}|${S.tplKind}|` : '') + `${S.mode}/${S.sub[S.mode]}|${currentFolder(PAL[S.mode].tabs[S.sub[S.mode]])}|${S.search}|${cols}|${rowsPerPage()}`;
        if (pageKey !== S.pageKey) {
            S.pageKey = pageKey;
            const holding = pages.findIndex(pg => pg.some(([kind, v]) => kind === 'slots' && v.some(e => e.key === (tplOn() ? S.showKey || S.held : S.picked))));
            S.page = Math.max(0, holding);
        }
        S.pageCount = pages.length;
        S.page = Math.max(0, Math.min(S.page, pages.length - 1));
        grid.textContent = '';
        if (R()) grid.style.setProperty('--slot', SLOT + 'px');
        pages[S.page].forEach(([kind, v, , id]) => {
            if (kind === 'heading') grid.append(Label('map-editor-grid-heading', v, { name: 'search-group-' + id, style: R() ? { '--tab': hue(...id.split('-').map(Number)) } : null }));
            else if (kind === 'message') grid.append(Label('map-editor-stub-message', v));
            else grid.append(VE('map-editor-grid-row', {}, v.map(tplOn() ? tplCard : slot)));
        });
        const pager = root.querySelector('.map-editor-pager');
        // Redraw: the pager stays (its arrows off on one page), so the slot size beside it doesn't move.
        show(pager, R() || pages.length > 1);
        pager.querySelector('.map-editor-pager__label').textContent = `${S.page + 1} / ${pages.length}`;
        pager.querySelectorAll('.map-editor-pager__btn').forEach((b, i) => b.classList.toggle('unity-disabled', i === 0 ? S.page === 0 : S.page === pages.length - 1));
    }

    // A palette slot (MapEditorView.Palette, MapEditorEntryVisuals.Style, MapEditorVariantLayout).
    function slot(e) {
        if (e.variants) return familySlot(e);
        const room = e.kind === 'create' || e.kind === 'room';
        const active = room ? S.roomPick === e.key : S.picked === e.key;
        const s = Button('map-editor-slot' + (active ? ' map-editor-slot--active' : '') + (e.kind === 'create' ? ' map-editor-slot--create' : ''), null,
            { act: 'pick:' + e.key, title: e.kind === 'create' ? 'Create a room — paint tiles to place it' : e.kind === 'panel' ? e.label + ' panelling' : e.label,
                style: R() ? { '--tab': entryHue(e) } : null });
        const frame = VE('map-editor-slot__icon-frame', {}, e.kind === 'create' ? Label('map-editor-room-create-glyph', '+', { name: 'room-create-indicator' }) : slotIcon(e, 'map-editor-slot__icon'));
        if (R()) s.append(Label('map-editor-slot__name', e.label), frame);
        else s.append(frame, Label('map-editor-slot__label' + (room ? ' font-body' : ''), e.label));
        return s;
    }

    function slotIcon(e, base) {
        const mod = cls => base + ' ' + cls;
        switch (e.kind) {
            case 'render': return VE(base, { icon: e.arg });
            case 'paint': return VE(mod('map-editor-slot__icon--paint'), { style: { backgroundColor: e.arg } });
            case 'panel': return panelSwatch(base, e.arg);
            case 'liquid': {
                const rim = mix(e.arg, '#ffffff', 0.35);
                return VE(mod('map-editor-slot__icon--liquid'), { style: { backgroundColor: e.arg, borderColor: rim } }, VE('map-editor-slot__liquid-shine'));
            }
            case 'job': return VE(mod('map-editor-slot__icon--spawn-job'), { tint: e.arg });
            case 'antag': return VE(mod('map-editor-slot__icon--spawn-antag'), { tint: e.arg });
            case 'marker': return VE(mod('map-editor-slot__icon--marker'), { tint: 'pipe', style: { backgroundColor: e.arg } });
            case 'room': return VE('map-editor-vector-icon ' + base, { tint: 'grid', style: { backgroundColor: e.arg } });
            default: return VE(mod('map-editor-slot__icon--glyph'), { tint: e.glyph });
        }
    }

    // A wall panel's swatch: the colour, a darker kick strip, a split line or the planks.
    function panelSwatch(base, arg) {
        const [colour, kind] = arg.split(':');
        const dark = mix(colour, '#000000', 0.45);
        const bar = style => VE('', { style: { position: 'absolute', backgroundColor: dark, ...style } });
        return VE(base + ' map-editor-slot__icon--paint', { style: { backgroundColor: colour } },
            bar({ left: '0', right: '0', bottom: '0', height: '20%', borderBottomLeftRadius: '10px', borderBottomRightRadius: '10px' }),
            kind === 'split' && bar({ left: '0', right: '0', top: '40%', height: '2px' }),
            kind === 'wood' && [25, 50, 75].map(x => bar({ left: x + '%', top: '0', bottom: '20%', width: '2px' })));
    }

    function mix(a, b, t) {
        const p = c => [1, 3, 5].map(i => parseInt(c.slice(i, i + 2), 16));
        const [x, y] = [p(a), p(b)];
        return '#' + x.map((v, i) => Math.round(v + (y[i] - v) * t).toString(16).padStart(2, '0')).join('');
    }

    // Variant cells (MapEditorVariantLayout): [size, [x, y]…] by count, in the 116 px inside the frame.
    const VARIANT_LAYOUT = {
        1: [108, [4, 4]], 2: [52, [4.5, 32], [59.5, 32]], 3: [44, [36, 12], [63.7, 60], [8.3, 60]],
        4: [52, [4.5, 4.5], [59.5, 4.5], [4.5, 59.5], [59.5, 59.5]], 5: [32, [42, 7.6], [78.1, 33.9], [64.3, 76.4], [19.7, 76.4], [5.9, 33.9]],
        6: [34, [4, 22.5], [41, 22.5], [78, 22.5], [4, 59.5], [41, 59.5], [78, 59.5]],
        7: [25, [45.5, 6.1], [77.9, 21.7], [86, 56.8], [63.5, 84.9], [27.5, 84.9], [5, 56.8], [13.1, 21.7]],
        8: [34, [4, 4], [41, 4], [78, 4], [4, 41], [41, 41], [78, 41], [22.5, 78], [59.5, 78]],
    };

    function familySlot(e) {
        const shown = S.variant[e.key] ?? 0;
        const held = S.picked === e.key;
        const [size, ...at] = VARIANT_LAYOUT[e.variants.length];
        const s = Button('map-editor-slot map-editor-slot--family' + (held ? ' map-editor-slot--active' : ''), null,
            { act: 'pick:' + e.key, title: `${e.label}: ${e.variants[shown]} — pick a variant, or V / Shift+V to cycle`, style: R() ? { '--tab': entryHue(e) } : null });
        const frame = VE('map-editor-slot__icon-frame');
        // The layout is in a 116 px box; the redraw's frame is SLOT − 2 wide and SLOT − 8 tall, so the box shrinks to its
        // height and centres.
        const k = R() ? (SLOT - 8) / 116 : 1;
        const x0 = R() ? 3 : 0;
        e.variants.forEach((v, i) => {
            const glyph = e.kind === 'glyph';
            const icon = slotIcon(e, 'map-editor-variant__icon');
            frame.append(Button('map-editor-variant' + (i === shown ? ' map-editor-variant--shown' : '') + (i === shown && held ? ' map-editor-variant--held' : ''), null,
                { act: `variant:${e.key}:${i}`, title: `${v} (${(e.label + v).replace(/ /g, '')})`,
                    style: { position: 'absolute', left: x0 + at[i][0] * k + 'px', top: at[i][1] * k + 'px', width: size * k + 'px', height: size * k + 'px' } },
                icon, glyph && size * k >= 40 && Label('map-editor-variant__name', v)));
        });
        if (R()) s.prepend(Label('map-editor-slot__name', e.label));
        s.append(frame);
        if (!R()) s.append(Label('map-editor-slot__label', e.label));
        return s;
    }

    // ══ Panels over the library (MapEditorSidePanels): the room tool's and the Patrol tab's ══
    function buildRoomPanel() {
        const part = (caption, entry, fallback, tip, act) => {
            const b = Button('map-editor-room-part', null, { title: tip, act });
            const sw = VE('map-editor-room-part__swatch map-editor-room-swatch--glyph', { tint: caption === 'WALLS' ? 'bracket' : 'grid' });
            b.append(sw, VE('map-editor-room-part__text', {}, Label('map-editor-room-part__caption', caption), Label('map-editor-room-part__name', entry || fallback)));
            return b;
        };
        const panel = VE('map-editor-room-panel', { name: 'room-panel', style: { bottom: dockGap() + paletteHeight() + tabsAbove() + 10 + 'px' } },
            Label('map-editor-room-panel__title', 'ROOM TOOL'),
            VE('map-editor-room-parts', {},
                part('WALLS', S.roomWall, 'Pick a wall', 'Pick another from Walls & Windows', 'open:0:1'),
                part('FLOOR', S.roomFloor, 'Pick a floor', 'Pick another from Floors', 'open:0:0')));
        return show(panel, S.tool === 'room');
    }

    function buildPatrolPanel() {
        const onTab = S.mode === 3 && PAL[3].tabs[S.sub[3]].label === 'Patrol' && !S.search.trim();
        const rows = BEACONS.map(([name, next]) => VE('map-editor-patrol-row', {},
            TextField('map-editor-area-field map-editor-patrol-row__name', name), Label('', 'then'),
            Dropdown('map-editor-area-field map-editor-patrol-row__next', next, { act: 'toast:Pick the next beacon from the list' })));
        const panel = VE('map-editor-patrol-panel map-editor-area-form', { name: 'patrol-panel', style: { bottom: dockGap() + paletteHeight() + tabsAbove() + 10 + 'px' } },
            Label('map-editor-patrol-panel__title', 'PATROL BEACONS'),
            ScrollView('map-editor-patrol-panel__rows', {}, rows.length ? rows : Label('', 'Place beacons from the library in walking order: bots walk them as a loop.')));
        if (R()) own(panel, hueOf(3, 'Patrol'));
        return show(panel, onTab && S.tool !== 'room' && !tplOn());
    }

    // ══ The Select tool: corner brackets on the picked object (MapEditorSelectionBrackets) ══
    function buildBrackets() {
        const o = S.object && OBJECTS[S.object];
        const wrap = VE('map-editor-select-brackets', { name: 'select-brackets', style: { position: 'absolute', left: '0', top: '0', right: '0', bottom: '0' } });
        if (!o || S.selection) return show(wrap, false);
        const [x, y] = screenOf(o.at[0], o.at[1]);
        const half = tilePx() * 0.42 + 6;
        const [x0, y0, x1, y1] = [x - half, y - half, x + half, y + half];
        const arm = Math.max(6, Math.min(18, (x1 - x0) / 3));
        [['tl', x0, y0], ['tr', x1 - arm, y0], ['bl', x0, y1 - arm], ['br', x1 - arm, y1 - arm]].forEach(([k, l, t]) =>
            wrap.append(VE('map-editor-select-bracket map-editor-select-bracket--' + k, { name: 'select-bracket-' + k, style: { left: l + 'px', top: t + 'px', width: arm + 'px', height: arm + 'px' } })));
        return wrap;
    }

    // ══ The Select tool's Settings panel and contents (MapEditorObjectSettingsPanel, …ContentsSection) ══
    function buildSettingsPanel() {
        const o = S.object && OBJECTS[S.object];
        const panel = VE('map-editor-object-settings', { name: 'object-settings' });
        if (!o || S.settingsClosed) return show(panel, false);
        if (R() && OBJECT_TAB[S.object]) own(panel, hueOf(0, OBJECT_TAB[S.object]));
        const body = VE('', { name: 'object-settings-body' }, VE('map-editor-object-settings__header', {},
            Label('map-editor-object-settings__title', 'SETTINGS'), Label('map-editor-object-settings__object', o.title),
            Button('map-editor-object-settings__close', '×', { name: 'object-settings-close', title: 'Close', act: 'closesettings' })));
        if (o.refusal) body.append(Label('map-editor-object-settings__refusal', o.refusal));
        else S.fields.forEach((f, i) => body.append(settingsField(f, i)));
        panel.append(body);
        if (S.contents) panel.append(buildContents());
        return panel;
    }

    function settingsField([kind, label, value, extra], i) {
        if (kind === 'group') return Label('map-editor-object-settings__group', label);
        if (kind === 'switch') return switchRow(label, value, 'field:' + i, { name: 'object-setting-' + i });
        const row = VE('map-editor-object-settings__row', { name: 'object-setting-' + i }, Label('map-editor-object-settings__label', label));
        if (kind === 'choice') row.append(VE('map-editor-object-settings__choices', {}, extra.map(c =>
            Button('map-editor-object-settings__choice' + (c === value ? ' map-editor-object-settings__choice--on' : ''), c, { act: `choice:${i}:${c}` }))));
        else {
            const [unit] = extra;
            const step = (t, act) => Button('map-editor-object-settings__step', t, { act: `num:${i}:${act}` });
            row.append(VE('map-editor-object-settings__stepper', {}, step('MIN', 'min'), step('−', 'dec'),
                TextField('map-editor-object-settings__value', value), step('+', 'inc'), step('MAX', 'max'), unit && Label('map-editor-object-settings__unit', unit)));
        }
        return row;
    }

    function buildContents() {
        const rows = S.contents;
        const target = S.addInto == null ? null : rows[S.addInto];
        const q = S.cSearch.trim().toLowerCase();
        const matches = q ? CONTENTS_MATCHES.filter(m => m.toLowerCase().includes(q)).slice(0, 12) : [];
        const picked = matches[Math.min(S.cPick, matches.length - 1)];
        const add = Button('map-editor-object-settings__step map-editor-object-contents__add-button' + (picked ? '' : ' unity-disabled'),
            picked ? `ADD ${S.amount} × ${picked}` : 'ADD', { name: 'object-contents-add-button', act: picked ? 'cadd' : null });
        const head = VE('map-editor-object-contents__add', { name: 'object-contents-add' },
            Label('map-editor-object-contents__heading', target ? 'ADD ITEMS INTO ' + target[1].toUpperCase() : 'ADD ITEMS', { name: 'object-contents-add-target' }),
            TextField('map-editor-object-settings__value map-editor-object-contents__search', S.cSearch, { name: 'object-contents-search', placeholder: 'Search items to add…', field: 'cSearch' }),
            ScrollView('map-editor-object-contents__matches', { name: 'object-contents-matches' }, matches.map((m, i) =>
                Button('map-editor-object-contents__match' + (m === picked ? ' map-editor-object-contents__match--on' : ''), null,
                    { act: 'cpick:' + i, title: 'Click to pick it · point at it and press 1–9 to put that many in' },
                    VE('map-editor-object-contents__icon'), Label('map-editor-object-contents__match-label', m)))),
            VE('map-editor-object-contents__amount-row', { name: 'object-contents-amount-row' },
                TextField('map-editor-object-settings__value map-editor-object-contents__amount', S.amount, { name: 'object-contents-amount', field: 'amount' }), add),
            Label('map-editor-object-contents__hint', 'Point at an item and press 1–9 to put that many in'));
        const tops = rows.filter(r => r[0] === 'storage').length;
        const list = ScrollView('map-editor-object-contents__list', { name: 'object-contents-list' }, rows.map((r, i) => {
            const step = (t, act, tip) => Button('map-editor-object-settings__step', t, { act: `crow:${i}:${act}`, title: tip });
            if (r[0] === 'storage') return VE('map-editor-object-contents__row map-editor-object-contents__storage', {},
                Label('map-editor-object-contents__storage-label', r[1]), Label('map-editor-object-contents__count', `${r[2]}/${r[3]}`),
                tops > 1 && step('ADD', 'into', 'Add items here'), r[2] > 0 && step('EMPTY', 'empty', 'Take everything out'));
            const [, name, depth, count, holds] = r;
            return VE('map-editor-object-contents__row map-editor-object-contents__item', { style: { paddingLeft: depth * 12 + 'px' } },
                VE('map-editor-object-contents__icon'), Label('map-editor-object-contents__item-label', name),
                count != null && [step('−', 'dec', 'One fewer (Shift: ten)'), Label('map-editor-object-contents__count', String(count)), step('+', 'inc', 'One more (Shift: ten)')],
                holds && step('ADD', 'into', 'Add items into this'), step('×', 'remove', 'Take it out'));
        }));
        return VE('map-editor-object-contents', { name: 'object-contents' }, head, list);
    }

    // ══ The world: the 3D scene behind the panel, drawn top-down ══════════
    // A small station on a 1200 × 675 board (40 px tiles) shown at 1.6×: # wall, W window, D door, . floor, m c e s floors
    // painted Medical, Command, Engineering, Security, p bare plating, + lattice.
    const MAP = [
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
    const PAINT = { m: '#3497EC', c: '#1552B7', e: '#FFD200', s: '#B20500' };
    const T = TILE;
    const cx = c => c * T + T / 2;
    const run = pts => 'M' + pts.map(([c, r]) => `${cx(c)} ${cx(r)}`).join('L');
    const box = (c, r, w, h, attrs) => `<rect x="${c * T}" y="${r * T}" width="${w * T}" height="${h * T}" ${attrs}/>`;

    // Networks and circuits the systems views draw (*SystemsViewDomain on this station).
    const NETS = [
        { colour: '#408CFA', runs: [[[6, 12], [6, 9], [24, 9]], [[7, 9], [7, 4]], [[20, 9], [20, 4]], [[23, 9], [23, 12]]] },
        { colour: '#FF9480', runs: [[[8, 12], [8, 8], [22, 8], [22, 5]], [[9, 8], [9, 5]]] },
        { colour: '#339E52', runs: [[[4, 12], [6, 12]]] },
    ];
    // [kind, c, r, network colour, state: on | off | nopower, extra]
    const DEVICES = [
        ['vent', 7, 4, '#408CFA', 'on'], ['vent', 20, 4, '#408CFA', 'on'], ['vent', 14, 9, '#408CFA', 'off'], ['vent', 23, 12, '#408CFA', 'nopower'],
        ['scrubber', 9, 5, '#FF9480', 'on', true], ['scrubber', 22, 5, '#FF9480', 'on'], ['pump', 6, 12, '#408CFA', 'on', '#339E52'],
        ['valve', 8, 12, '#FF9480', 'off'], ['mixer', 5, 12, '#339E52', 'on'],
    ];
    const CIRCUIT = '#F2594D';
    const CABLES = [[[4, 8], [24, 8]], [[7, 8], [7, 13]], [[7, 12], [9, 12]], [[5, 8], [5, 6]], [[17, 8], [17, 6]], [[13, 8], [13, 12], [18, 12]]];
    const GRID_DEVICES = [['generator', 14, 12], ['solar', 18, 12], ['smes', 7, 13], ['apc', 5, 6], ['apc', 14, 8], ['apc', 17, 6], ['apc', 9, 12]];
    const CONSUMERS = [[7, 4, '#59E666'], [20, 4, '#59E666'], [9, 5, '#59E666'], [21, 2, '#FFB826'], [19, 4, '#59E666'], [23, 12, '#F24040'], [24, 12, '#F24040'], [10, 9, '#59E666']];
    const LIGHTS = [[6, 2], [20, 2], [10, 8], [18, 8], [6, 13], [16, 11]];
    // Problems a view marks with a red diamond: [view, c, r].
    const PROBLEMS = [['atmos', 24, 9], ['atmos', 14, 12], ['atmos', 6, 4], ['power', 23, 12], ['patrol', 24, 9]];
    // Room air: each room's pressure colour (red none, amber thin, green normal).
    const ROOM_AIR = [[4, 2, 6, 5, '#40CC5C'], [16, 2, 9, 5, '#40CC5C'], [4, 8, 21, 2, '#40CC5C'], [4, 11, 6, 3, '#40CC5C'], [22, 11, 3, 3, '#F0AD2A'], [13, 11, 7, 2, '#DB2924']];

    function stationSvg() {
        const at = (r, c) => (MAP[r] || '')[c] || ' ';
        const isWall = ch => ch === '#' || ch === 'W';
        const L = Object.fromEntries(LAYERS.map(l => [l, []]));
        const stars = [];
        let seed = 7;
        const rnd = () => (seed = (seed * 16807) % 2147483647) / 2147483647;
        for (let i = 0; i < 160; i++) stars.push(`<circle cx="${(rnd() * 1200).toFixed(1)}" cy="${(rnd() * 675).toFixed(1)}" r="${(0.4 + rnd() * 0.9).toFixed(2)}" fill="#fff" opacity="${(0.15 + rnd() * 0.5).toFixed(2)}"/>`);
        MAP.forEach((line, r) => [...line].forEach((ch, c) => {
            const x = c * T;
            const y = r * T;
            if (ch === ' ') return;
            if (ch === '+') {
                L.Subfloor.push(`<path d="M${x} ${y}L${x + T} ${y + T}M${x + T} ${y}L${x} ${y + T}M${x} ${y + 20}H${x + T}" stroke="#6b7078" stroke-width="2" opacity="0.7"/>`);
                return;
            }
            L.Subfloor.push(`<rect x="${x}" y="${y}" width="${T}" height="${T}" fill="#3d4147"/><rect x="${x + 1}" y="${y + 1}" width="${T - 2}" height="${T - 2}" fill="none" stroke="#2c2f34" stroke-width="2"/>`
                + [[6, 6], [34, 6], [6, 34], [34, 34]].map(([dx, dy]) => `<circle cx="${x + dx}" cy="${y + dy}" r="1.6" fill="#596068"/>`).join(''));
            if (ch === 'p') return;
            if (isWall(ch)) {
                L.Turfs.push(`<rect x="${x}" y="${y}" width="${T}" height="${T}" fill="#30343a"/><rect x="${x + 3}" y="${y + 3}" width="${T - 6}" height="${T - 6}" fill="#4d525a"/>`);
                if (ch === 'W') L.Turfs.push(isWall(at(r, c - 1)) || isWall(at(r, c + 1))
                    ? `<rect x="${x}" y="${y + 14}" width="${T}" height="12" fill="#6fb6d6" opacity="0.75"/>` : `<rect x="${x + 14}" y="${y}" width="12" height="${T}" fill="#6fb6d6" opacity="0.75"/>`);
                return;
            }
            for (let q = 0; q < 4; q++) {
                const sx = x + (q % 2) * 20;
                const sy = y + (q >> 1) * 20;
                L.Turfs.push(`<rect x="${sx}" y="${sy}" width="20" height="20" fill="#7f8287"/>`);
                if (PAINT[ch]) L['Floor decals'].push(`<rect x="${sx}" y="${sy}" width="20" height="20" fill="${PAINT[ch]}" opacity="0.42"/>`);
                L.Turfs.push(`<path d="M${sx + 1} ${sy + 19}V${sy + 1}H${sx + 19}" stroke="#fff" stroke-opacity="0.13" fill="none"/><path d="M${sx + 1} ${sy + 19}H${sx + 19}V${sy + 1}" stroke="#000" stroke-opacity="0.2" fill="none"/>`);
            }
            if (ch === 'D') L.Turfs.push(isWall(at(r, c - 1)) && isWall(at(r, c + 1))
                ? `<rect x="${x}" y="${y + 9}" width="${T}" height="22" fill="#8e949b"/><rect x="${x}" y="${y + 9}" width="${T}" height="4" fill="#d9b23a"/><path d="M${x + 20} ${y + 9}V${y + 31}" stroke="#3a3e44" stroke-width="2"/>`
                : `<rect x="${x + 9}" y="${y}" width="22" height="${T}" fill="#8e949b"/><rect x="${x + 9}" y="${y}" width="4" height="${T}" fill="#d9b23a"/><path d="M${x + 9} ${y + 20}H${x + 31}" stroke="#3a3e44" stroke-width="2"/>`);
        }));
        // Cables and pipes in their own paint, as the plain view shows them on the plating.
        CABLES.forEach(p => L.Cables.push(`<path d="${run(p)}" stroke="#e8c547" stroke-width="3" fill="none" transform="translate(-6 -6)"/>`));
        NETS.forEach((n, i) => n.runs.forEach(p => L['Gas pipes'].push(`<path d="${run(p)}" stroke="${['#3d7fd6', '#d64a3d', '#4a9e5c'][i]}" stroke-width="5" fill="none"/>`)));
        // Furniture and machines, plainly: lockers, a canister, the SMES, a generator and solar panel, chairs and a console.
        const thing = (c, r, body) => `<g transform="translate(${c * T} ${r * T})">${body}</g>`;
        L.Furniture.push(thing(24, 12, '<rect x="7" y="4" width="26" height="32" rx="2" fill="#7a2a2a" stroke="#2a1010" stroke-width="2"/><path d="M20 6V34" stroke="#2a1010" stroke-width="1.5"/><rect x="23" y="17" width="4" height="6" fill="#e05050"/>'),
            thing(4, 12, '<rect x="11" y="5" width="18" height="30" rx="8" fill="#5a8fd6" stroke="#1d2f4a" stroke-width="2"/><rect x="16" y="2" width="8" height="5" fill="#8a9099"/>'),
            thing(7, 13, '<rect x="5" y="5" width="30" height="30" rx="2" fill="#4a4f57" stroke="#1d2024" stroke-width="2"/>' + [10, 17, 24].map(x => `<rect x="${x}" y="11" width="5" height="18" fill="#7ee07a" opacity="0.8"/>`).join('')),
            thing(14, 12, '<rect x="4" y="6" width="32" height="28" rx="3" fill="#596068" stroke="#1d2024" stroke-width="2"/><path d="M22 10L14 21H20L17 30L27 18H21Z" fill="#f2c94c"/>'),
            thing(18, 12, '<rect x="3" y="3" width="34" height="34" fill="#1f3550" stroke="#0e1826" stroke-width="2"/><path d="M20 3V37M3 20H37" stroke="#4d7fb3" stroke-width="2"/>'),
            thing(19, 4, '<rect x="12" y="10" width="16" height="20" rx="2" fill="#6b4a33" stroke="#24160d" stroke-width="2"/><rect x="16" y="14" width="8" height="5" fill="#d9d2c0"/>'),
            thing(20, 3, '<rect x="4" y="6" width="32" height="14" rx="2" fill="#2d4f7a" stroke="#0f1d2e" stroke-width="2"/><rect x="8" y="9" width="24" height="7" fill="#7fc8ff" opacity="0.8"/>'),
            ...[[18, 5], [22, 5]].map(([c, r]) => thing(c, r, '<rect x="11" y="11" width="18" height="18" rx="4" fill="#3b3f46" stroke="#15171a" stroke-width="2"/>')),
            thing(5, 3, '<rect x="4" y="8" width="32" height="24" rx="3" fill="#dfe6ee" stroke="#5a6470" stroke-width="2"/><rect x="8" y="12" width="12" height="16" rx="2" fill="#a9c6e6"/>'));
        // Wall mounts: light fixtures, the APCs and the air alarm.
        LIGHTS.forEach(([c, r]) => L['Wall mounts'].push(`<rect x="${c * T + 10}" y="${r * T - 3}" width="20" height="6" rx="1" fill="#f3ead2"/>`));
        GRID_DEVICES.filter(d => d[0] === 'apc').forEach(([, c, r]) => L['Wall mounts'].push(`<rect x="${c * T + 12}" y="${r * T + 26}" width="16" height="10" fill="#2b2f35" stroke="#15171a"/><circle cx="${c * T + 24}" cy="${r * T + 31}" r="2" fill="#7ee07a"/>`));
        L['Wall mounts'].push(`<rect x="${21 * T + 13}" y="${2 * T - 2}" width="14" height="10" rx="1" fill="#e8e8e8" stroke="#555"/><circle cx="${21 * T + 20}" cy="${2 * T + 3}" r="2" fill="#4caf50"/>`);
        // Items on the floor.
        L.Items.push(`<rect x="${11 * T + 12}" y="${8 * T + 14}" width="16" height="10" rx="2" fill="#c0392b"/><rect x="${16 * T + 15}" y="${9 * T + 12}" width="10" height="16" rx="1" fill="#e0c040"/>`);
        // Areas: each room's tint (its name is a UI label, #area-name-labels).
        ROOMS.forEach(([, , col, [c, r, w, h]]) => L.Areas.push(box(c, r, w, h, `fill="${col}" fill-opacity="0.22" stroke="${col}" stroke-width="2"`)));
        // Scripts: spawn pins (jobs blue, the operative red), the starting air markers, the patrol beacons.
        [[8, 8, '#40bfff'], [13, 9, '#40bfff'], [21, 9, '#ff5940']].forEach(([c, r, col]) => L.Scripts.push(`<circle cx="${cx(c)}" cy="${cx(r)}" r="11" fill="${col}" fill-opacity="0.35" stroke="${col}" stroke-width="2"/><circle cx="${cx(c)}" cy="${cx(r) - 4}" r="3" fill="${col}"/><path d="M${cx(c) - 6} ${cx(r) + 7}a6 6 0 0 1 12 0" fill="${col}"/>`));
        [[14, 12, '#b380ff'], [5, 13, '#ffbf33']].forEach(([c, r, col]) => L.Scripts.push(`<rect x="${cx(c) - 9}" y="${cx(r) - 9}" width="18" height="18" rx="3" fill="${col}" fill-opacity="0.3" stroke="${col}" stroke-width="2"/>`));
        BEACONS.forEach(([, , [c, r]]) => L.Scripts.push(`<rect x="${cx(c) - 8}" y="${cx(r) - 8}" width="16" height="16" fill="#40bfff" fill-opacity="0.3" stroke="#40bfff" stroke-width="2"/>`));
        const g = (layer, items) => `<g data-layer="${layer}">${items.join('')}</g>`;
        // Paint order, bottom up: what lies under the floor shows only where there is no floor.
        const order = ['Subfloor', 'Disposals', 'Gas pipes', 'Cables', 'Turfs', 'Floor decals', 'Furniture', 'Items', 'Wall mounts'];
        return { stars: stars.join(''), layers: order.map(l => g(l, L[l])).join(''), areas: g('Areas', L.Areas), scripts: g('Scripts', L.Scripts) };
    }

    // A device as the atmos view draws it: a square edged in its network's colour, marks white, grey off, amber unpowered.
    function deviceSvg([kind, c, r, colour, state, extra]) {
        const x = cx(c);
        const y = cx(r);
        const mark = { on: '#F7F7F7', off: '#6B707A', nopower: '#FFB826' }[state];
        let body = '';
        if (kind === 'vent' || kind === 'scrubber') {
            const out = kind === 'vent';
            body = [0, 90, 180, 270].map(a => `<path d="${out ? 'M0 -4L0 -10M-3 -7L0 -10L3 -7' : 'M0 -10L0 -4M-3 -7L0 -4L3 -7'}" transform="translate(${x} ${y}) rotate(${a})" stroke="${mark}" stroke-width="1.6" fill="none"/>`).join('');
            if (extra) body += `<circle cx="${x}" cy="${y}" r="2.2" fill="${mark}"/>`;
        } else if (kind === 'pump' || kind === 'mixer') body = `<path d="M${x - 7} ${y}H${x + 6}M${x + 2} ${y - 4}L${x + 7} ${y}L${x + 2} ${y + 4}" stroke="${mark}" stroke-width="1.8" fill="none"/>`
            + (extra ? `<rect x="${x - 12}" y="${y - 12}" width="6" height="24" fill="${extra}"/>` : '');
        else if (kind === 'valve') body = `<path d="M${x} ${y - 8}V${y + 8}" stroke="${mark}" stroke-width="3"/>`;
        return `<rect x="${x - 12}" y="${y - 12}" width="24" height="24" rx="3" fill="#14171c" stroke="${colour}" stroke-width="2.5"/>${body}`;
    }

    const diamond = (c, r) => `<path d="M${cx(c)} ${cx(r) - 13}L${cx(c) + 11} ${cx(r)}L${cx(c)} ${cx(r) + 13}L${cx(c) - 11} ${cx(r)}Z" fill="#ED2933" stroke="#fff" stroke-width="1.5"/><path d="M${cx(c)} ${cx(r) - 6}V${cx(r) + 2}M${cx(c)} ${cx(r) + 5}V${cx(r) + 6}" stroke="#fff" stroke-width="2.2"/>`;

    // What a systems view lays over the dimmed station.
    function viewSvg() {
        const out = [];
        const dim = `<rect x="80" y="0" width="960" height="600" fill="#05060a" opacity="0.62"/>`;
        if (S.view === 'atmos') {
            out.push(dim);
            if (S.roomAir) ROOM_AIR.forEach(([c, r, w, h, col]) => out.push(box(c, r, w, h, `fill="${col}" fill-opacity="0.34"`)));
            NETS.forEach(n => n.runs.forEach(p => out.push(`<path d="${run(p)}" stroke="${n.colour}" stroke-width="6" fill="none" stroke-linecap="round" stroke-linejoin="round"/>`)));
            DEVICES.forEach(d => out.push(deviceSvg(d)));
        }
        if (S.view === 'power') {
            out.push(dim);
            ROOMS.forEach(([name, , , [c, r, w, h]]) => out.push(name === 'Security'
                ? box(c, r, w, h, 'fill="url(#me-hatch)"') : box(c, r, w, h, `fill="${CIRCUIT}" fill-opacity="0.16"`)));
            CABLES.forEach(p => out.push(`<path d="${run(p)}" stroke="${CIRCUIT}" stroke-width="5" fill="none" stroke-linecap="round" stroke-linejoin="round"/>`));
            GRID_DEVICES.forEach(([k, c, r]) => {
                const x = cx(c);
                const y = cx(r);
                const glyph = { generator: `<path d="M${x + 1} ${y - 8}L${x - 5} ${y + 1}H${x}L${x - 2} ${y + 8}L${x + 5} ${y - 1}H${x}Z" fill="#fff"/>`,
                    solar: [[-5, -5], [1, -5], [-5, 1], [1, 1]].map(([dx, dy]) => `<rect x="${x + dx}" y="${y + dy}" width="4" height="4" fill="#fff"/>`).join(''),
                    smes: `<rect x="${x - 6}" y="${y - 5}" width="12" height="10" fill="none" stroke="#fff" stroke-width="1.6"/><rect x="${x - 2}" y="${y - 7}" width="4" height="2" fill="#fff"/>`,
                    apc: [-6, 0, 6].map(dx => `<circle cx="${x + dx}" cy="${y}" r="2.2" fill="${dx === 6 && c === 17 ? '#6B707A' : '#59E666'}"/>`).join('') }[k];
                out.push(`<rect x="${x - 12}" y="${y - 12}" width="24" height="24" rx="3" fill="#14171c" stroke="${CIRCUIT}" stroke-width="2.5"/>${glyph}`);
            });
            CONSUMERS.forEach(([c, r, col]) => out.push(`<circle cx="${cx(c) + 12}" cy="${cx(r) - 12}" r="4" fill="${col}" stroke="#05060a" stroke-width="1.5"/>`));
        }
        if (S.view === 'patrol') {
            out.push(dim);
            BEACONS.forEach(([name, next, [c, r]]) => {
                const to = BEACONS.find(b => b[0] === next);
                if (to) out.push(`<path d="${run([[c, r], to[2]])}" stroke="${CIRCUIT}" stroke-width="4" fill="none" stroke-dasharray="10 6"/>`);
                const a = to ? Math.atan2(to[2][1] - r, to[2][0] - c) * 180 / Math.PI : 0;
                out.push(`<rect x="${cx(c) - 12}" y="${cx(r) - 12}" width="24" height="24" rx="3" fill="#14171c" stroke="${CIRCUIT}" stroke-width="2.5"/>`
                    + (to ? `<path d="M-5 -5L4 0L-5 5" transform="translate(${cx(c)} ${cx(r)}) rotate(${a})" stroke="#fff" stroke-width="2" fill="none"/>` : `<circle cx="${cx(c)}" cy="${cx(r)}" r="3" fill="#fff"/>`));
            });
        }
        if (S.view) PROBLEMS.filter(p => p[0] === S.view).forEach(([, c, r]) => out.push(diamond(c, r)));
        return out.join('');
    }

    // The tool's ghost: a Shift-drag floor fill for Construct, walls round a floor for Room, red cells for Delete, the box
    // select's fill and edge for Select.
    function ghostSvg() {
        const cell = (c, r, fill, fo) => `<rect x="${c * T + 2}" y="${r * T + 2}" width="${T - 4}" height="${T - 4}" rx="3" fill="${fill}" fill-opacity="${fo}" stroke="${fill}" stroke-opacity="0.75" stroke-width="1.5"/>`;
        if (tplOn()) return tplGhostSvg();
        let out = '';
        const [gx, gy, gw, gh] = [13, 11, 7, 3];
        if (S.selection) {
            const [c, r, w, h] = S.selection;
            return box(c, r, w, h, 'fill="rgb(64, 158, 255)" fill-opacity="0.38" stroke="rgb(153, 217, 255)" stroke-width="2"');
        }
        if (S.object || S.view || S.pop) return '';
        if (S.tool === 'construct' && S.picked) for (let r = gy; r < gy + 2; r++) for (let c = gx; c < gx + gw; c++) out += cell(c, r, '#fff', 0.16);
        if (S.tool === 'delete') for (let r = gy; r < gy + 2; r++) for (let c = gx; c < gx + gw; c++) out += cell(c, r, 'rgb(235, 98, 82)', 0.3);
        if (S.tool === 'room' && S.roomWall) for (let r = gy - 1; r < gy + gh - 1; r++) for (let c = gx - 1; c < gx + gw + 1; c++) {
            const edge = r === gy - 1 || r === gy + gh - 2 || c === gx - 1 || c === gx + gw;
            out += cell(c, r, '#fff', edge ? 0.34 : 0.16);
        }
        return out;
    }

    // Spots a click picks with the Select tool: an object (its Settings panel), or with a view on, a thing to trace.
    function hotspotsSvg() {
        if (S.tool !== 'select') return '';
        const spots = S.view ? Object.entries(TRACES).filter(([, t]) => t.view === S.view).map(([k, t]) => ['trace:' + k, t.at])
            : Object.entries(OBJECTS).filter(([k]) => k !== 'refused').map(([k, o]) => ['object:' + k, o.at]);
        return spots.map(([act, [c, r]]) => `<rect class="me-hotspot" data-act="${act}" x="${c * T + 2}" y="${r * T + 2}" width="${T - 4}" height="${T - 4}" rx="4"/>`).join('');
    }

    let STATION = null;
    function worldSvg() {
        STATION = STATION || stationSvg();
        const s = Math.pow(1.18, S.zoom);
        const lowerTab = S.mode === 1 && S.sub[1] > 0 && !S.search.trim();
        const shown = l => S.layers[l] && !(l === 'Turfs' && lowerTab) && !(S.view && (l === 'Cables' || l === 'Gas pipes'));
        const station = STATION.layers.replace(/<g data-layer="([^"]+)">/g, (m, l) => `<g data-layer="${l}"${shown(l) ? '' : ' style="display:none"'}>`);
        const lights = S.realLight ? `<rect x="0" y="0" width="1200" height="675" fill="#000" opacity="0.72" mask="url(#me-lights)"/>` : '';
        return `<defs><pattern id="me-hatch" width="10" height="10" patternUnits="userSpaceOnUse" patternTransform="rotate(45)"><rect width="10" height="10" fill="rgba(217, 222, 230, 0.12)"/><rect width="4" height="10" fill="rgba(217, 222, 230, 0.6)"/></pattern>`
            + `<radialGradient id="me-light"><stop offset="0" stop-color="#000"/><stop offset="1" stop-color="#fff"/></radialGradient>`
            + `<mask id="me-lights"><rect width="1200" height="675" fill="#fff"/>${LIGHTS.map(([c, r]) => `<circle cx="${cx(c)}" cy="${r * T + 20}" r="150" fill="url(#me-light)"/>`).join('')}</mask>`
            + `<radialGradient id="me-vignette" cx="50%" cy="45%" r="75%"><stop offset="55%" stop-color="#000" stop-opacity="0"/><stop offset="100%" stop-color="#000" stop-opacity="0.55"/></radialGradient></defs>`
            + `<rect width="1200" height="675" fill="#05060a"/>${STATION.stars}`
            + `<g transform="translate(600 337.5) rotate(${S.rot * 90}) scale(${s}) translate(${-600 - S.pan[0] * T} ${-337.5 - S.pan[1] * T})">${station}${placedSvg()}${lights}`
            + `${STATION.areas.replace('<g data-layer="Areas">', `<g data-layer="Areas"${S.layers.Areas ? '' : ' style="display:none"'}>`)}`
            + `${STATION.scripts.replace('<g data-layer="Scripts">', `<g data-layer="Scripts"${S.layers.Scripts || S.mode === 3 ? '' : ' style="display:none"'}>`)}`
            + `${viewSvg()}<g>${ghostSvg()}</g>${hotspotsSvg()}</g>`
            + '<rect width="1200" height="675" fill="url(#me-vignette)" pointer-events="none"/>';
    }

    // ══ Redraw: the Templates tool (prototype, owner 2026-12-24; Documents/plans/shuttle-templates.plan.md, PR 2) ══
    // Saved pieces of a map, rooms and whole shuttles, in the library's place while the tool is on. The game's tile groups
    // (TileGroup, MapEditorSubSystem.Groups) hold them; a group knows its kind per cell, so the pictures draw from that.
    // # wall, W window, D door, A docking door, . floor, , plating, h seat, c console, H heater, E engine, k crate, t table,
    // b bed, L locker, p plant, s sink, m machine, space nothing. Shuttles are laid out nose right.
    const tplOn = () => R() && S.tool === 'templates';
    const TPL_TABS = [
        { label: 'Rooms', cls: 'rooms', kinds: [['Command', 'External/delapouite/captain-hat-profile.svg', '--ui-dept-command'], ['Medical', 'External/delapouite/medicines.svg', '--ui-dept-medical'], ['Security', 'External/lorc/handcuffs.svg', '--ui-dept-security'],
            ['Engineering', 'settings', '--ui-dept-engineering'], ['Science', 'External/lorc/erlenmeyer.svg', '--ui-dept-science'], ['Cargo', 'External/delapouite/cargo-crate.svg', '--ui-dept-cargo'], ['Service', 'External/delapouite/broom.svg', '--ui-dept-service'], ['General', 'grid', '--ui-dept-civilian']] },
        { label: 'Shuttles', cls: 'shuttles', kinds: [['Evacuation', 'External/delapouite/exit-door.svg', '--ui-code-coral'], ['Cargo', 'External/delapouite/cargo-crate.svg', '--ui-dept-cargo'],
            ['Mining', 'External/delapouite/mining-helmet.svg', '--ui-code-amber'], ['Other', 'External/delapouite/space-shuttle.svg', '--ui-code-violet']] },
    ];
    const TPL_LIST = [
        ['Standard', 1, 'Evacuation', true, ['   ##WW#WW#WW##WW##', 'EH##hhh.hhh.hhh#.L###', 'EH#............#..hc#', '  #hhh.hhh.hhh.#...cW', 'EH#............D..hcW', '  #hhh.hhh.hhh.#...cW',
            'EH#............#..hc#', 'EH##hhh.hhh.hhh#.L###', '   ##A##WW#WW####WW#']],
        ['Compact', 1, 'Evacuation', true, ['   #WW#WW##', 'EH##hh.hh.##', '  #.......cW', 'EH##hh.hh.##', '   ##A#WW##']],
        ['Long Haul', 1, 'Evacuation', true, ['   ##WW#WW#WW#WW##WWW###WW#', 'EH##hhh.hhh.hhh.h#b.b.b#.L##', 'EH#..............D.....#..hc#', '  #hhh.hhh.hhh.h.#.....D...cW', '  #hhh.hhh.hhh.h.#L.m.s#...cW',
            'EH#..............######D..hc#', 'EH##hhh.hhh.hhh.h#.kk.k#.L##', '   ##A##WW#WW#WW####D#####W#']],
        ['Freight', 1, 'Cargo', true, ['  ###########W##', 'EH#kk.kk..k.#L##', 'EH#kk.......#.hc#', '  #.........D..cW', 'EH#..kk.kk..#.hc#', 'EH#..kk.kk.k#.L##', '  ####A######W##']],
        ['Digger', 1, 'Mining', true, ['  ##W#WW##', 'EH#L.hh.c#', '  #.....cW', 'EH#kk.hh.#', '  ##A#WW##']],
        ['Arrivals', 1, 'Other', true, ['  ##WW#WW#WW###', 'EH#hh.hh.hh.#c##', '  #.........D.cW', 'EH#hh.hh.hh.#c##', '  ##A#WW#WW####']],
        ['Lifeboat', 1, 'Evacuation', false, ['  #WW###', 'EH#hh.cW', 'EH#hh.cW', '  #A####']],
        ['Surgery', 0, 'Medical', true, ['##WWW###', '#L....s#', '#..b...D', '#m....s#', '##WWW###']],
        ['Patient Ward', 0, 'Medical', true, ['####WW####', '#b.b..b.b#', '#........#', 'D........D', '#p.L..L.p#', '##########']],
        ['Brig', 0, 'Security', true, ['###########', '#b.#b.#b.L#', '#..#..#...#', '#D###D##D##', '#.........D', '#ht.....tL#', '####WWW####']],
        ['Checkpoint', 0, 'Security', false, ['##W#W##', '#L.th.#', 'D.....D', '#L.th.#', '##W#W##']],
        ['Generator Room', 0, 'Engineering', true, ['#########', '#,m,m,m,#', '#,,,,,,,#', '#L,,,,,,D', '#########']],
        ['Bar', 0, 'Service', true, ['###WW#WW###', '#mm.s....p#', '#ttttt.hth#', 'D......hth#', '#hh.hh....D', '#tt.tt.hth#', '#hh.hh..p.#', '###WW#WW###']],
        ['Toilets', 0, 'General', true, ['#######', '#s.s.s#', '#.....D', '#D#D#D#', '#b#b#b#', '#######']],
        ['Dormitory', 0, 'General', false, ['#########', '#bL#bL#b#', '#..#..#.#', '#D##D##D#', '#.......D', '#p..tt.p#', '##WW#WW##']],
    ];
    const padGrid = g => {
        const w = Math.max(...g.map(l => l.length));
        return g.map(l => l.padEnd(w));
    };
    const freshTemplates = () => TPL_LIST.map(([name, tab, kind, official, g], i) => ({ key: 'tpl/' + i, name, tab, kind, official, grid: padGrid(g), base: 0 }));
    const tplKind = t => TPL_TABS[t.tab].kinds.find(k => k[0] === t.kind);
    const tplHue = t => `var(${tplKind(t)[2]})`;
    const tplSeats = t => t.grid.reduce((n, l) => n + l.split('h').length - 1, 0);
    const tplBy = key => S.tpls.find(t => t.key === key);
    // An official template can only be changed in the project; a player's build reads it.
    const tplLocked = t => t.official && S.sandbox;

    // A quarter turn clockwise per step.
    function turnGrid(g, rot) {
        for (let q = 0; q < rot; q++) g = [...g[0]].map((_, c) => g.map((l, r) => g[g.length - 1 - r][c]).join(''));
        return g;
    }

    // A template from above, in 40 px tiles from 0, 0: the card's picture, the ghost and a placed copy.
    function tplSvg(t, rot = 0) {
        const g = turnGrid(t.grid, rot);
        const ship = t.tab === 1;
        const paint = `color-mix(in srgb, ${tplHue(t)} 34%, ${ship ? '#5d6672' : '#7f8287'})`;
        const [hull, hullTop] = ship ? ['#5b626c', '#aab1ba'] : ['#30343a', '#5a6069'];
        const at = (r, c) => (g[r] || '')[c] || ' ';
        const plating = t.grid.some(l => l.includes(','));
        const solid = ch => '#WDA'.includes(ch);
        const turn = ((t.base || 0) + rot) % 4 * 90;
        const things = {
            h: '<rect x="9" y="8" width="22" height="24" rx="5" fill="#2f5f96" stroke="#10202f" stroke-width="2"/><rect x="7" y="7" width="8" height="26" rx="3" fill="#4b86c4" stroke="#10202f" stroke-width="2"/>',
            c: '<rect x="12" y="3" width="22" height="34" rx="2" fill="#2b3340" stroke="#0f1319" stroke-width="2"/><rect x="16" y="7" width="9" height="26" fill="#7fc8ff"/>',
            H: '<rect x="1" y="4" width="38" height="32" fill="#737b86" stroke="#23272d" stroke-width="2"/><path d="M10 9V31M17 9V31M24 9V31M31 9V31" stroke="#23272d" stroke-width="3"/>',
            E: '<path d="M39 9L22 9L6 3V37L22 31L39 31Z" fill="#8c949e" stroke="#23272d" stroke-width="2"/><path d="M6 6L1 9V31L6 34Z" fill="#6fc3ff"/>',
            k: '<rect x="5" y="5" width="30" height="30" rx="2" fill="#9a7148" stroke="#3a2916" stroke-width="2"/><path d="M5 14H35M5 26H35" stroke="#3a2916" stroke-width="2"/>',
            t: '<rect x="2" y="2" width="36" height="36" rx="2" fill="#a3a9b1" stroke="#42474e" stroke-width="2"/>',
            b: '<rect x="8" y="3" width="24" height="34" rx="3" fill="#dfe6ee" stroke="#5a6470" stroke-width="2"/><rect x="11" y="6" width="18" height="8" rx="2" fill="#fff" stroke="#9aa5b1"/><rect x="8" y="18" width="24" height="19" rx="2" fill="#6f97c4"/>',
            L: '<rect x="7" y="4" width="26" height="32" rx="2" fill="#59626e" stroke="#1d2126" stroke-width="2"/><path d="M20 6V34" stroke="#1d2126" stroke-width="2"/>',
            p: '<circle cx="20" cy="20" r="14" fill="#3f8f4a" stroke="#183a1d" stroke-width="2"/><circle cx="20" cy="20" r="6" fill="#6cc476"/>',
            s: '<rect x="8" y="7" width="24" height="26" rx="6" fill="#e6eaee" stroke="#6d757f" stroke-width="2"/><circle cx="20" cy="20" r="5" fill="#a9c6e6"/>',
            m: '<rect x="4" y="4" width="32" height="32" rx="3" fill="#4a4f57" stroke="#1d2024" stroke-width="2"/><rect x="10" y="10" width="20" height="8" fill="#7ee07a"/>',
        };
        let out = '';
        g.forEach((line, r) => [...line].forEach((ch, c) => {
            if (ch === ' ') return;
            const across = solid(at(r, c - 1)) || solid(at(r, c + 1));
            let b = '';
            if (ch === '#') b = `<rect width="40" height="40" fill="${hull}"/><rect x="4" y="4" width="32" height="32" fill="${hullTop}"/>`;
            else if (ch === 'W') b = `<rect width="40" height="40" fill="${hull}"/><rect ${across ? 'y="10" width="40" height="20"' : 'x="10" width="20" height="40"'} fill="#8fd4f2"/>`;
            else {
                const metal = 'EH'.includes(ch);
                if (ch === ',' || (!metal && plating)) b = '<rect width="40" height="40" fill="#3d4147"/><rect x="2" y="2" width="36" height="36" fill="none" stroke="#2c2f34" stroke-width="2"/>';
                else if (!metal) b = `<rect width="40" height="40" style="fill: ${paint}"/><path d="M0 20H40M20 0V40M0 .5H40M.5 0V40" stroke="#000" stroke-opacity="0.2"/>`;
                if ('DA'.includes(ch)) {
                    const dock = ch === 'A';
                    b += `<g${across ? '' : ' transform="rotate(90 20 20)"'}><rect y="8" width="40" height="24" fill="${dock ? '#17191d' : '#8e949b'}"/><path d="M20 8V32" stroke="${dock ? '#6b727c' : '#3a3e44'}" stroke-width="2"/>`
                        + `<rect x="3" y="12" width="34" height="4" fill="${dock ? '#ff4a3d' : '#d9b23a'}"/></g>`;
                } else if (things[ch]) b += `<g transform="rotate(${turn} 20 20)">${things[ch]}</g>`;
            }
            out += `<g transform="translate(${c * T} ${r * T})">${b}</g>`;
        }));
        return out;
    }

    // The picture on a card or in the save form.
    function tplPicture(t, cls) {
        const [w, h] = [t.grid[0].length * T, t.grid.length * T];
        const box = VE(cls);
        box.innerHTML = `<svg viewBox="0 0 ${w} ${h}" preserveAspectRatio="xMidYMid meet">${tplSvg(t)}</svg>`;
        return box;
    }

    // What the dock lists: the open tab (or one kind of it), or with a search every template that matches.
    const tplTabCount = (tab, kind) => S.tpls.filter(t => t.tab === tab && (!kind || t.kind === kind)).length;
    function tplItems() {
        const q = S.search.trim().toLowerCase();
        const list = S.tpls.filter(t => (q ? [t.name, t.kind, TPL_TABS[t.tab].label].some(s => s.toLowerCase().includes(q)) : t.tab === S.tplTab && (!S.tplKind || t.kind === S.tplKind)));
        const add = { key: 'tpl/new', add: true };
        if (q) return list.length ? [[null, null, list]] : [[null, null, null, `No matches for "${S.search.trim()}" in any tab.`]];
        return [[null, null, [add, ...list]]];
    }

    // Rooms and Shuttles down the rail; along the edge, the kinds the open one holds.
    function tplRail() {
        return TPL_TABS.map((t, i) => Button('map-editor-mode-tab map-editor-mode-tab--' + t.cls + (S.tplTab === i ? ' map-editor-mode-tab--active' : ''), t.label, { act: 'tpltab:' + i }));
    }

    function tplSubTabs() {
        const tab = TPL_TABS[S.tplTab];
        const searching = !!S.search.trim();
        return [['All', null, null], ...tab.kinds].filter(([k, g]) => !g || tplTabCount(S.tplTab, k)).map(([k, g, c]) =>
            Button('map-editor-subcat-tab' + (!searching && (S.tplKind || 'All') === k ? ' map-editor-subcat-tab--active' : ''), k, { act: 'tplkind:' + (g ? k : ''), style: { '--tab': c ? `var(${c})` : 'var(--cat)' } }));
    }

    // A card: name along the top (a star when official), the picture, the size and seats under it. The held one fills with
    // its kind's colour; hovering shows its actions.
    function tplCard(t) {
        if (t.add) {
            const b = Button('map-editor-template map-editor-template--create' + (S.tplForm || (!S.held && S.tplDraw) ? ' map-editor-template--active' : ''), null,
                { act: 'tplnew', title: 'Save a piece of the map', style: { '--tab': 'var(--cat)' } });
            b.append(Label('map-editor-template__plus', '+'), Label('map-editor-template__create-label', S.tplTab === 1 ? 'New shuttle' : 'New room'));
            return b;
        }
        const held = S.held === t.key;
        const card = VE('map-editor-template' + (held ? ' map-editor-template--active' : '') + (S.tplDelete === t.key ? ' map-editor-template--deleting' : ''), { act: 'tplhold:' + t.key, style: { '--tab': tplHue(t) } });
        const renaming = S.tplRename === t.key;
        const band = VE('map-editor-template__band', {}, Icon('map-editor-template__kind', tplKind(t)[1]),
            renaming ? TextField('map-editor-template__rename', S.tplName, { field: 'tplName' }) : Label('map-editor-template__name', t.name),
            t.official && !renaming && VE('map-editor-template__official', { tint: 'External/delapouite/round-star.svg', title: 'Official: ships with the game' }));
        if (renaming) band.dataset.act = 'noop';
        const seats = t.tab === 1 ? tplSeats(t) : 0;
        const foot = VE('map-editor-template__foot', {}, Label('map-editor-template__size', `${t.grid[0].length} × ${t.grid.length}`),
            t.tab === 1 && VE('map-editor-template__seats', { title: `${seats} seats` }, Icon('map-editor-template__seat-icon', 'External/delapouite/office-chair.svg'), Label('map-editor-template__seat-count', String(seats))));
        const act = (glyph, verb, title, cls = '') => {
            const b = Button('map-editor-template__action' + cls, null, { act: `${verb}:${t.key}`, title });
            b.append(Icon('map-editor-template__action-icon', glyph));
            return b;
        };
        const sure = S.tplDelete === t.key;
        const actions = tplLocked(t) || renaming ? null : VE('map-editor-template__actions', {},
            !sure && act('edit', 'tplrename', 'Rename'), !sure && act('quicksave', 'tplover', 'Save over: drag a new box'),
            sure ? Button('map-editor-template__sure', 'Sure?', { act: 'tpldelete:' + t.key, title: 'Click again to delete' }) : act('trash', 'tpldelete', 'Delete', ' map-editor-template__action--danger'));
        card.append(band, tplPicture(t, 'map-editor-template__picture'), foot);
        if (actions) card.append(actions);
        return card;
    }

    // ── Saving: a box on the map becomes a template ──
    // The map with what was placed on it, by tile; its furniture as template letters.
    const MAP_THINGS = { '5,3': 'b', '20,3': 'c', '18,5': 'h', '22,5': 'h', '19,4': 'L', '24,12': 'L', '7,13': 'm', '14,12': 'm', '4,12': 'L' };
    function tileChar(c, r) {
        for (let i = S.placed.length - 1; i >= 0; i--) {
            const p = S.placed[i];
            const ch = (turnGrid(p.t.grid, p.rot)[r - p.r] || '')[c - p.c];
            if (ch && ch !== ' ') return [ch, p];
        }
        const thing = MAP_THINGS[c + ',' + r];
        if (thing) return [thing, null];
        const ch = (MAP[r] || '')[c] || ' ';
        return ['mces'.includes(ch) ? '.' : ch === 'p' || ch === '+' ? ',' : ch, null];
    }

    // Reads the box; keeps the form's name when a box is dragged again.
    function openTplForm([c, r, w, h]) {
        const old = S.tplForm;
        const over = S.tplOver && tplBy(S.tplOver);
        const rows = [];
        let from = null;
        for (let y = r; y < r + h; y++) {
            let line = '';
            for (let x = c; x < c + w; x++) {
                const [ch, p] = tileChar(x, y);
                from = from || p;
                line += ch === 'A' ? 'D' : ch;
            }
            rows.push(line);
        }
        const tab = over ? over.tab : old ? old.tab : from ? from.t.tab : S.tplTab;
        const room = ROOMS.find(([, , , [rc, rr, rw, rh]]) => c < rc + rw && rc < c + w && r < rr + rh && rr < r + h);
        const dept = room && TPL_TABS[0].kinds.some(k => k[0] === room[1]) ? room[1] : 'General';
        const kinds = [old ? old.kinds[0] : dept, old ? old.kinds[1] : from && from.t.tab === 1 ? from.t.kind : 'Evacuation'];
        if (over) kinds[tab] = over.kind;
        S.tplForm = { at: [c, r], grid: rows, tab, kinds, base: from ? ((from.t.base || 0) + from.rot) % 4 : 0, over: over ? over.key : null, doors: outerDoors(rows), door: null };
        S.tplForm.door = S.tplForm.doors.length === 1 ? 0 : null;
        if (!old) S.tplSaveName = over ? over.name : '';
        S.selection = [c, r, w, h];
        S.tplDraw = false;
        S.held = null;
    }

    // Doors with open space beside them, reached from the box's edge.
    function outerDoors(g) {
        const [w, h] = [g[0].length, g.length];
        const seen = new Set();
        const next = [];
        for (let y = -1; y <= h; y++) for (let x = -1; x <= w; x++) if (x < 0 || y < 0 || x === w || y === h) next.push([x, y]);
        while (next.length) {
            const [x, y] = next.pop();
            const k = x + ',' + y;
            if (x < -1 || y < -1 || x > w || y > h || seen.has(k) || (g[y] && g[y][x] && g[y][x] !== ' ')) continue;
            seen.add(k);
            next.push([x + 1, y], [x - 1, y], [x, y + 1], [x, y - 1]);
        }
        const doors = [];
        g.forEach((l, y) => [...l].forEach((ch, x) => {
            if (ch === 'D' && [[1, 0], [-1, 0], [0, 1], [0, -1]].some(([dx, dy]) => seen.has(`${x + dx},${y + dy}`))) doors.push([x, y]);
        }));
        return doors;
    }

    // The template the form would save.
    function formTemplate() {
        const f = S.tplForm;
        const grid = f.grid.map((l, y) => [...l].map((ch, x) => (f.tab === 1 && f.door != null && f.doors[f.door][0] === x && f.doors[f.door][1] === y ? 'A' : ch)).join(''));
        return { name: S.tplSaveName.trim(), tab: f.tab, kind: f.kinds[f.tab], official: false, grid, base: f.base };
    }

    const tplSame = () => S.tpls.find(t => t.name.toLowerCase() === S.tplSaveName.trim().toLowerCase());

    function buildTplForm() {
        const f = S.tplForm;
        if (!tplOn() || !f) return null;
        const t = formTemplate();
        const colour = tplHue(t);
        const same = tplSame();
        const locked = same && tplLocked(same);
        const pick = (label, glyph, on, act, c) => {
            const b = Button('map-editor-template-form__pick' + (on ? ' map-editor-template-form__pick--on' : ''), null, { act, style: { '--tab': c } });
            b.append(Icon('map-editor-template-form__pick-icon', glyph), Label('map-editor-template-form__pick-label', label));
            return b;
        };
        const noDoor = f.tab === 1 && f.door == null;
        const dock = f.tab === 1 && VE('map-editor-template-form__dock map-editor-template-form__dock--' + (!f.doors.length ? 'none' : noDoor ? 'pick' : 'ok'), {},
            Icon('map-editor-template-form__dock-icon', 'door'),
            Label('map-editor-template-form__dock-label', !f.doors.length ? 'No door on the hull' : noDoor ? `Click the docking door (${f.doors.length})` : 'Docking door'));
        const save = Button('map-editor-action-btn map-editor-action-btn--primary map-editor-template-form__save' + (!t.name || noDoor || locked ? ' unity-disabled' : ''),
            locked ? 'Official name' : same ? 'Replace' : 'Save', { act: 'tplsave' });
        const panel = VE('map-editor-template-form map-editor-area-form', { name: 'template-form', style: { bottom: dockGap() + paletteHeight() + tabsAbove() + 10 + 'px' } },
            VE('map-editor-template-form__header', {}, Label('map-editor-template-form__title', f.over ? 'Save over' : 'New template'),
                Label('map-editor-template__size', `${f.grid[0].length} × ${f.grid.length}`), Button('map-editor-object-settings__close', '×', { title: 'Close', act: 'tplcancel' })),
            tplPicture(t, 'map-editor-template-form__picture'),
            VE('map-editor-template-form__row', {}, TPL_TABS.map((x, i) => pick(x.label.slice(0, -1), i ? 'External/delapouite/space-shuttle.svg' : 'room', f.tab === i, 'tplformtab:' + i, i ? 'var(--ui-code-violet)' : 'var(--ui-code-teal)'))),
            VE('map-editor-template-form__row map-editor-template-form__row--kinds', {}, TPL_TABS[f.tab].kinds.map(([k, g, c]) => pick(k, g, f.kinds[f.tab] === k, 'tplformkind:' + k, `var(${c})`))),
            dock,
            VE('map-editor-template-form__save-row', {}, TextField('map-editor-area-field map-editor-template-form__name', S.tplSaveName, { placeholder: 'Name', field: 'tplSaveName' }), save));
        return own(panel, colour);
    }

    // What the tool draws in the world: placed copies, the held one's ghost, and the doors to choose from.
    const placedSvg = () => (R() ? S.placed.map(p => `<g transform="translate(${p.c * T} ${p.r * T})">${tplSvg(p.t, p.rot)}</g>`).join('') : '');

    function tplGhostSvg() {
        const t = S.held && tplBy(S.held);
        if (t && !S.pop) {
            const g = turnGrid(t.grid, S.heldRot);
            const cells = g.map((l, r) => [...l].map((ch, c) => (ch === ' ' ? '' : `M${c * T} ${r * T}h${T}v${T}h${-T}z`)).join('')).join('');
            const edge = g.map((l, r) => [...l].map((ch, c) => (ch === ' ' ? '' : [[0, -1, `M${c * T} ${r * T}h${T}`], [0, 1, `M${c * T} ${(r + 1) * T}h${T}`], [-1, 0, `M${c * T} ${r * T}v${T}`], [1, 0, `M${(c + 1) * T} ${r * T}v${T}`]]
                .filter(([dx, dy]) => ((g[r + dy] || '')[c + dx] || ' ') === ' ').map(e => e[2]).join(''))).join('')).join('');
            return `<g id="me-held" transform="translate(${S.ghostAt[0] * T} ${S.ghostAt[1] * T})" pointer-events="none"><g opacity="0.72">${tplSvg(t, S.heldRot)}</g>`
                + `<path d="${cells}" style="fill: ${tplHue(t)}" opacity="0.16"/><path d="${edge}" style="stroke: ${tplHue(t)}" stroke-width="5" stroke-linecap="square" fill="none"/></g>`;
        }
        const f = S.tplForm;
        if (!S.selection) return '';
        const [c, r, w, h] = S.selection;
        const col = f ? tplHue(formTemplate()) : 'var(--ui-code-violet)';
        let out = box(c, r, w, h, `style="fill: ${col}; stroke: ${col}" fill-opacity="0.14" stroke-width="4"`);
        if (f && f.tab === 1) f.doors.forEach(([x, y], i) => {
            const on = f.door === i;
            out += `<g class="me-dock-door${on ? ' is-on' : ''}" data-act="tpldoor:${i}" transform="translate(${(f.at[0] + x) * T} ${(f.at[1] + y) * T})"><rect x="-4" y="-4" width="48" height="48" rx="4"/>`
                + (on ? '<path d="M10 21L17 28L31 12"/>' : '') + '</g>';
        });
        return out;
    }

    function tplHint() {
        if (S.tplOver && !S.tplForm) return `Save over ${tplBy(S.tplOver).name} — drag a box`;
        if (S.dragging && S.selection) return `${S.selection[2]} × ${S.selection[3]}`;
        if (S.tplForm) return 'Drag again to change the box — Esc closes';
        const t = S.held && tplBy(S.held);
        if (t) return `${t.name} — click to place — R turns — Esc lets go`;
        return 'Pick a template — or drag a box to save one';
    }

    // Clicks of the tool; false for a verb that isn't its own.
    function tplAct(verb, arg) {
        const calm = () => { S.tplDelete = null; S.tplRename = null; };
        switch (verb) {
            case 'noop': break;
            case 'tpltab': S.tplTab = +arg; S.tplKind = null; S.search = ''; S.page = 0; calm(); break;
            case 'tplkind': S.tplKind = arg || null; S.search = ''; S.page = 0; calm(); break;
            case 'tplnew': calm(); S.held = null; S.tplForm = null; S.tplOver = null; S.selection = null; S.tplDraw = true; break;
            case 'tplhold':
                if (S.tplRename === arg) return true;
                calm();
                S.held = S.held === arg ? null : arg;
                S.heldRot = 0;
                S.tplForm = S.tplOver = S.selection = null;
                S.tplDraw = false;
                break;
            case 'tplrename': S.tplDelete = null; S.tplRename = arg; S.tplName = tplBy(arg).name; S.focusNext = 'tplName'; break;
            case 'tplover': calm(); S.held = null; S.tplForm = null; S.selection = null; S.tplOver = arg; S.tplDraw = true; break;
            case 'tpldelete': {
                S.tplRename = null;
                if (S.tplDelete !== arg) { S.tplDelete = arg; break; }
                const name = tplBy(arg).name;
                S.tpls = S.tpls.filter(t => t.key !== arg);
                if (S.held === arg) S.held = null;
                if (S.tplKind && !tplTabCount(S.tplTab, S.tplKind)) S.tplKind = null;
                S.tplDelete = null;
                toast(`Deleted ${name}.`);
                break;
            }
            case 'tplformtab': S.tplForm.tab = +arg; break;
            case 'tplformkind': S.tplForm.kinds[S.tplForm.tab] = arg; break;
            case 'tpldoor': S.tplForm.door = +arg; break;
            case 'tplcancel': S.tplForm = S.tplOver = S.selection = null; S.tplDraw = false; break;
            case 'tplsave': {
                const t = formTemplate();
                const same = tplSame();
                const old = same || (S.tplForm.over && tplBy(S.tplForm.over));
                if (old) S.tpls = S.tpls.map(x => (x === old ? { ...t, key: old.key, official: old.official } : x));
                else S.tpls.push({ ...t, key: 'tpl/' + (S.tplNext++) });
                S.tplTab = t.tab;
                S.tplKind = null;
                S.search = '';
                S.held = null;
                S.showKey = old ? old.key : S.tpls[S.tpls.length - 1].key;
                S.pageKey = null;
                S.tplForm = S.tplOver = S.selection = null;
                toast(`Saved ${t.name}.`, 'success');
                break;
            }
            default: return false;
        }
        render();
        return true;
    }

    // Enter ends a rename; an empty or taken name keeps the old one.
    function endRename(keep) {
        const t = tplBy(S.tplRename);
        const name = S.tplName.trim();
        if (keep && t && name && !S.tpls.some(x => x !== t && x.name.toLowerCase() === name.toLowerCase())) t.name = name;
        S.tplRename = null;
        render();
    }

    // The held template's corner, so its middle sits under the pointer.
    function ghostTo(e) {
        const [c, r] = tileAt(...framePoint(e));
        const g = turnGrid(tplBy(S.held).grid, S.heldRot);
        S.ghostAt = [c - Math.floor(g[0].length / 2), r - Math.floor(g.length / 2)];
        const el = document.getElementById('me-held');
        if (el) el.setAttribute('transform', `translate(${S.ghostAt[0] * T} ${S.ghostAt[1] * T})`);
    }

    function placeHeld() {
        S.placed.push({ t: { ...tplBy(S.held) }, rot: S.heldRot, c: S.ghostAt[0], r: S.ghostAt[1] });
        S.unplaced = [];
        S.undo++;
        S.redo = 0;
        S.saved = 'unsaved';
        render();
    }

    // ══ The hint bar's text (MapEditorViewModel.UpdateHint, PlacementHint, RoomHint) ══
    const tabLabel = () => PAL[S.mode].tabs[S.sub[S.mode]].label;
    // Redraw: the library tab each example object comes from, for its Settings panel's colour.
    const OBJECT_TAB = { vent: 'Machines', scrubber: 'Machines', airlock: 'Doors', alarm: 'Wall Mounts', smes: 'Machines', canister: 'Machines', locker: 'Furniture', refused: 'Doors' };
    const OBJECT_LAYER = { vent: 'Furniture', scrubber: 'Furniture', airlock: 'Turfs', alarm: 'Wall mounts', smes: 'Furniture', canister: 'Furniture', locker: 'Furniture', refused: 'Turfs' };

    function hintText() {
        const tab = tabLabel();
        const e = S.picked && ENTRY[S.picked];
        if (tplOn()) return tplHint();
        if (S.dragging && S.selection) {
            const [, , w, d] = S.selection;
            return `Select: ${w} × ${d} · ${w * d} tiles`;
        }
        if (tab === 'Rooms') return { construct: `Construct: ${S.room ? S.room.name : 'New room'} — drag a line; Shift-drag a rectangle`, select: 'Select a room to edit its properties',
            dropper: 'Pick a room to paint with', delete: 'Delete room assignments — drag a line; Shift-drag a rectangle' }[S.tool] || 'Choose Construct, Select, Dropper or Delete for rooms';
        if (tab === 'Tile Paints' && S.tool !== 'select' && S.tool !== 'room') return S.tool === 'construct'
            ? `${e ? e.label : 'Command'} — click a square, drag a line, Shift-drag a rectangle; hold Ctrl to erase`
            : S.tool === 'delete' ? 'Erase paint — click a square, drag a line, Shift-drag a rectangle' : 'Click a painted square to paint with its colour';
        if (tab === 'Wall Panels' && S.tool !== 'select' && S.tool !== 'room') return S.tool === 'construct'
            ? `${e ? e.label : 'Metal'} — click a wall face, drag along a wall, Shift-drag over a room; hold Ctrl to strip`
            : S.tool === 'delete' ? 'Strip panels — click a wall face, drag along a wall, Shift-drag over a room' : 'Click a panelled face to fit its kind';
        if (S.tool === 'delete') return tab === 'Wall Mounts' ? `Delete ${tab} — R picks the face` : `Delete ${tab} — drag a line — Shift-drag a rectangle`;
        if (S.tool === 'room') return S.roomWall && S.roomFloor ? `Room: ${S.roomWall} walls, ${S.roomFloor} floor — drag a box, it replaces what's inside` : 'Room: pick a wall and a floor in the library first';
        if (S.tool === 'construct' && e && e.kind === 'liquid') return 'Click a tile — it floats there until you close the editor — right-click deletes';
        if (S.tool === 'construct' && e) return placementHint(e) + (e.variants ? ' — V: variant' : '');
        if (S.tool === 'select') {
            if (S.selection) {
                const n = S.selection[2] * S.selection[3];
                return `${n === 1 ? '1 tile' : n + ' tiles'} — drag to move over what's there — Del empties — Shift adds — right-click lets go${R() ? ' — 6 saves a template' : ''}`;
            }
            if (S.object) return `Selected ${OBJECTS[S.object].title} on ${OBJECT_LAYER[S.object]}`;
            return 'Drag a box to select — click to inspect';
        }
        if (S.tool === 'dropper') return 'Click a placed object to pick it up';
        return e ? 'Select the Edit tool to place this object' : 'Choose an object from the library';
    }

    function placementHint(e) {
        const tab = PAL[e.mode].tabs[e.sub].label;
        if (e.mode === 2) return 'Click to place — hold and move to turn — right-click deletes';
        if (tab === 'Wall Mounts') return 'Point at a wall\'s side — drag a line — R turns — right-click deletes';
        if (tab === 'Doors') return 'Click a wall or a gap in one — R turns — right-click deletes';
        if (e.mode === 1 || tab === 'Floors' || tab === 'Walls & Windows') return 'Drag a line — Shift-drag a rectangle — right-click deletes';
        return tab === 'Furniture' || tab === 'Machines' ? 'Click to place — drag to turn — R turns — right-click deletes' : 'Drag a line — Shift-drag a rectangle — R turns — right-click deletes';
    }

    // ══ Building the frame ═════════════════════════════════════════════════
    let mount = null;
    let toastTimer = 0;

    function render() {
        if (!mount) return;
        if (!R() && S.tool === 'templates') S.tool = 'construct';
        const focus = S.focusNext || document.activeElement && mount.contains(document.activeElement) && document.activeElement.dataset.field;
        const caretAt = S.focusNext ? S.tplName.length : focus ? document.activeElement.selectionStart : 0;
        S.focusNext = null;
        mount.textContent = '';
        const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
        svg.setAttribute('class', 'me-world');
        svg.setAttribute('viewBox', '0 0 1200 675');
        svg.setAttribute('width', W);
        svg.setAttribute('height', H);
        svg.innerHTML = worldSvg();

        const hint = VE('map-editor-hint', { name: 'placement-hint' });
        const text = hintText();
        fillHint(hint, text);
        show(hint, !!text);
        const popLayer = VE('', { name: 'popover-layer', style: { position: 'absolute', left: '0', top: '0', right: '0', bottom: '0' } });
        const viewTools = buildViewTools();
        const hud = VE('', { name: 'hud-layer', style: { position: 'absolute', left: '0', top: '0', right: '0', bottom: '0' } },
            hint, viewTools, buildToolBar(), buildCameraColumn(), buildLibrary(), buildRoomPanel(), buildPatrolPanel(), buildTplForm(), buildSettingsPanel(), popLayer);
        show(hud, !S.hideUI);
        const reveal = iconButton('eyeOff', { name: 'reveal-ui-btn', cls: 'map-editor-reveal-btn', title: 'Show UI', act: 'showui' });
        show(reveal, S.hideUI);
        const toast = Label('map-editor-toast' + (S.toast && S.toast[1] ? ' map-editor-toast--' + S.toast[1] : ''), S.toast ? S.toast[0] : '',
            { name: 'toast', style: { bottom: dockGap() + paletteHeight() + tabsAbove() + 12 + 'px' } });
        show(toast, !!S.toast);
        const redraw = R() ? ' me-redraw' + (S.view ? ' map-editor-root--view-' + S.view : '') : '';
        const root = VE('map-editor-root map-editor-root--tool-' + S.tool + redraw, { name: 'map-editor-root', style: { position: 'absolute', left: '0', top: '0', width: W + 'px', height: H + 'px' } },
            buildWorldLabels(), buildBrackets(), reveal, toast, hud);
        mount.append(svg, root);

        renderGrid(root);
        if (S.pop && S.pop !== 'check') {
            const pop = popoverWindow(S.pop, popoverBody(S.pop));
            if (S.pop === 'area' || S.pop === 'gasMarker') pop.querySelector('.map-editor-popover-window__body').classList.add('map-editor-area-form');
            // Redraw: a popover a library tab opens wears that tab's colour.
            const owner = R() && { area: hueOf(3, 'Rooms'), gasMarker: hueOf(3, 'Starting Air'), liquid: hueOf(0, 'Liquids') }[S.pop];
            if (owner) own(pop.querySelector('.map-editor-popover-window'), owner);
            popLayer.append(pop);
        }
        popLayer.append(buildMapCheck());
        // Redraw: Map Check wears its worst issue's colour.
        if (R()) {
            const issues = liveIssues();
            const worst = issues.some(i => i[0] === 'error') ? 'var(--ui-danger)' : issues.length ? 'var(--ui-warn)' : 'var(--ui-ok)';
            own(popLayer.querySelector('.map-check'), worst);
        }
        applyFonts();
        const open = popLayer.querySelector('.map-editor-popover:not([style*="display: none"])');
        if (open) {
            const anchor = root.querySelector(`[data-anchor="${S.pop}"]`);
            const side = S.pop === 'maps' || S.pop === 'saveMenu' ? 'down' : S.pop === 'camera' ? 'left' : 'right';
            placePopover(popLayer, open, anchor || viewTools, side, !!anchor);
        }
        if (focus) {
            const input = mount.querySelector(`[data-field="${focus}"]`);
            if (input) {
                input.focus();
                input.setSelectionRange(caretAt, caretAt);
            }
        }
    }

    // MapEditorPopoverPlacement.PlaceNow, in the layer's own (unscaled) pixels.
    function placePopover(layer, pop, anchor, side, showCaret) {
        const lr = layer.getBoundingClientRect();
        const k = lr.width / layer.offsetWidth || 1;
        const local = el => {
            const r = el.getBoundingClientRect();
            return { x0: (r.left - lr.left) / k, y0: (r.top - lr.top) / k, x1: (r.right - lr.left) / k, y1: (r.bottom - lr.top) / k };
        };
        const button = local(anchor);
        const edge = local(anchor.closest('.map-editor-toolbar-strip') || anchor);
        const width = pop.offsetWidth;
        const height = pop.offsetHeight;
        const layerW = layer.offsetWidth;
        const layerH = layer.offsetHeight;
        const caretEl = pop.querySelector(':scope > .map-editor-caret') || pop.appendChild(caret(side));
        show(caretEl, showCaret);
        const clamp = (v, lo, hi) => Math.min(Math.max(v, lo), Math.max(lo, hi));
        if (side === 'down') {
            const cxb = (button.x0 + button.x1) / 2;
            const left = clamp(cxb - width / 2, 16, layerW - 16 - width);
            Object.assign(pop.style, { left: left + 'px', right: 'auto', top: edge.y1 + 22.5 + 'px' });
            caretEl.style.left = cxb - left + 'px';
            return;
        }
        const top = clamp(button.y0 - 6, 16, layerH - 16 - height);
        pop.style.top = top + 'px';
        if (side === 'right') Object.assign(pop.style, { left: edge.x1 + 22.5 + 'px', right: 'auto' });
        else Object.assign(pop.style, { right: layerW - edge.x0 + 22.5 + 'px', left: 'auto' });
        caretEl.style.top = (button.y0 + button.y1) / 2 - top + 'px';
    }

    function toast(text, kind = '', pinned = false) {
        S.toast = [text, kind];
        clearTimeout(toastTimer);
        if (!pinned) toastTimer = setTimeout(() => { S.toast = null; render(); }, 3200);
    }

    // ══ What a click does: every interactive element carries data-act ══════
    const cycle = (list, v) => list[(list.indexOf(v) + 1) % list.length];

    function selectObject(k) {
        S.object = k;
        S.fields = OBJECTS[k].fields ? OBJECTS[k].fields.map(f => [...f]) : [];
        S.contents = OBJECTS[k].contents ? OBJECTS[k].contents.map(r => [...r]) : null;
        S.settingsClosed = false;
        S.selection = null;
        S.addInto = null;
    }

    function openRoom(i) {
        const r = i == null ? null : ROOMS[i];
        S.room = { name: r ? r[0] : 'New room', dept: r ? r[1] : '', ambience: AMBIENCE[0], lighting: LIGHTING[0], useDept: true, access: new Set() };
        S.roomPick = i == null ? 'room/new' : 'room/' + i;
        S.pop = 'area';
    }

    function openGas(kind, placed) {
        const [, mix, pressure] = GAS_KINDS[kind];
        S.gas = { kind, mix, pressure, line: 'Supply', placed };
        S.pop = 'gasMarker';
    }

    function act(a, e) {
        const [verb, ...rest] = a.split(':');
        const arg = rest.join(':');
        if (tplAct(verb, arg)) return;
        switch (verb) {
            case 'tool': {
                // Redraw: a box selected with Select goes with you to Templates, ready to save.
                const box = R() && arg === 'templates' && S.tool === 'select' && S.selection;
                if (arg !== S.tool) S.search = '';
                S.tool = arg;
                S.object = null;
                S.selection = null;
                S.held = S.tplForm = S.tplOver = S.tplRename = S.tplDelete = null;
                S.tplDraw = false;
                S.pageKey = null;
                if (box) openTplForm(box);
                if (arg === 'room' && !S.roomWall) {
                    S.roomWall = 'Steel Girder';
                    S.roomFloor = 'Fancy Carpet Red';
                }
                break;
            }
            case 'undo': case 'redo': {
                const from = verb;
                if (S[from] <= 0) return;
                S[from]--;
                S[from === 'undo' ? 'redo' : 'undo']++;
                const [off, onto] = from === 'undo' ? [S.placed, S.unplaced] : [S.unplaced, S.placed];
                if (off.length) {
                    const p = off.pop();
                    onto.push(p);
                    toast(`${from === 'undo' ? 'Undid' : 'Redid'}: place ${p.t.name}`);
                    break;
                }
                toast(from === 'undo' ? 'Undid: place Grey × 14' : 'Redid: place Grey × 14');
                break;
            }
            case 'pop':
                S.pop = !arg || S.pop === arg ? null : arg;
                break;
            case 'view':
                S.view = S.view === arg ? null : arg;
                S.trace = null;
                S.object = null;
                break;
            case 'reallight': S.realLight = !S.realLight; break;
            case 'reset': S.rot = 0; S.zoom = 0; S.pan = [0, 0]; break;
            case 'roomair': S.roomAir = !S.roomAir; break;
            case 'pause': S.paused = !S.paused; break;
            case 'step': toast('Ran atmospherics and power one tick.'); break;
            case 'legend': S.legendOpen = !S.legendOpen; break;
            case 'trace': S.trace = arg || null; break;
            case 'toast': toast(arg); break;
            case 'showui': S.hideUI = false; break;
            case 'layer': S.layers[arg] = !S.layers[arg]; break;
            case 'set': S.set[arg] = !S.set[arg]; break;
            case 'devmaps': S.devMaps = !S.devMaps; break;
            case 'load':
                S.mapName = arg;
                S.saveName = arg;
                S.saved = 'opened';
                S.pop = null;
                toast(`Loaded ${arg}.`, 'success');
                break;
            case 'savename': S.saveName = arg; break;
            case 'save':
                S.mapName = S.saveName;
                S.saved = 'saved';
                S.pop = null;
                toast(`Saved ${S.saveName}.`, 'success');
                break;
            case 'cycle': {
                const lists = { dept: [S.room, 'dept', DEPARTMENTS], ambience: [S.room, 'ambience', AMBIENCE], lighting: [S.room, 'lighting', LIGHTING],
                    line: [S.gas, 'line', GAS_LINES], mix: [S.gas, 'mix', GAS_MIXES.filter(m => m !== 'Vacuum' || S.gas.kind === 'Room air')] };
                const [obj, key, list] = lists[arg];
                obj[key] = cycle(list, obj[key]);
                break;
            }
            case 'usedept': S.room.useDept = !S.room.useDept; break;
            case 'access': S.room.access.has(arg) ? S.room.access.delete(arg) : S.room.access.add(arg); break;
            case 'filter': S.check.filter = arg; break;
            case 'issue': S.check.open = S.check.open === +arg ? -1 : +arg; break;
            case 'ignore': S.check.ignored.add(+arg); break;
            case 'unignore': S.check.ignored.clear(); break;
            case 'showpal': S.search = ({ 0: 'spawn', 1: 'nuclear', 5: 'table' })[arg] || ''; S.page = 0; S.pop = null; break;
            case 'mode': S.mode = +arg; S.page = 0; S.search = ''; break;
            case 'sub': S.sub[S.mode] = +arg; S.page = 0; S.search = ''; break;
            case 'open': {
                const [m, s] = arg.split(':').map(Number);
                S.mode = m;
                S.sub[m] = s;
                S.page = 0;
                S.search = '';
                break;
            }
            case 'folder': S.folder[S.mode + '/' + S.sub[S.mode]] = arg; S.page = 0; break;
            case 'page': S.page = Math.max(0, Math.min((S.pageCount || 1) - 1, S.page + +arg)); break;
            case 'size': S.size = S.size === arg ? 'normal' : arg; S.page = 0; break;
            case 'pick': pick(arg); break;
            case 'variant': {
                const at = arg.lastIndexOf(':');
                S.variant[arg.slice(0, at)] = +arg.slice(at + 1);
                pick(arg.slice(0, at));
                break;
            }
            case 'object': selectObject(arg); break;
            case 'closesettings': S.object = null; break;
            case 'field': S.fields[+arg][2] = !S.fields[+arg][2]; break;
            case 'choice': {
                const [i, c] = [+rest[0], rest.slice(1).join(':')];
                S.fields[i][2] = c;
                break;
            }
            case 'num': {
                const f = S.fields[+rest[0]];
                const [, step, min, max] = f[3];
                const n = parseFloat(f[2]) || 0;
                const big = e && e.shiftKey ? 10 : 1;
                const v = { min, max, dec: Math.max(min, n - step * big), inc: Math.min(max, n + step * big) }[rest[1]];
                f[2] = String(+v.toFixed(3));
                break;
            }
            case 'cpick': S.cPick = +arg; break;
            case 'cadd': {
                const q = S.cSearch.trim().toLowerCase();
                const name = CONTENTS_MATCHES.filter(m => m.toLowerCase().includes(q))[S.cPick];
                const n = Math.max(1, parseInt(S.amount, 10) || 1);
                const into = S.addInto == null ? 0 : S.addInto;
                const depth = S.contents[into][0] === 'storage' ? 1 : S.contents[into][2] + 1;
                S.contents.splice(into + 1, 0, ['item', name, depth, n > 1 ? n : null]);
                if (S.contents[0][0] === 'storage') S.contents[0][2] += 1;
                toast(`Put ${n} × ${name} in.`);
                break;
            }
            case 'crow': {
                const i = +rest[0];
                const row = S.contents[i];
                const big = e && e.shiftKey ? 10 : 1;
                if (rest[1] === 'into') S.addInto = i;
                if (rest[1] === 'empty') S.contents = S.contents.slice(0, 1).map(r => ['storage', r[1], 0, r[3]]);
                if (rest[1] === 'inc') row[3] = (row[3] || 1) + big;
                if (rest[1] === 'dec') row[3] = Math.max(1, (row[3] || 1) - big);
                if (rest[1] === 'remove') {
                    let end = i + 1;
                    while (end < S.contents.length && S.contents[end][0] === 'item' && S.contents[end][2] > row[2]) end++;
                    S.contents.splice(i, end - i);
                    if (S.contents[0][0] === 'storage') S.contents[0][2] = Math.max(0, S.contents[0][2] - 1);
                    S.addInto = null;
                }
                break;
            }
            default: return;
        }
        render();
    }

    // Picking a library slot: an object to place, a room to paint or edit, a gas marker or a liquid's form.
    function pick(key) {
        if (key.startsWith('room/')) return key === 'room/new' ? openRoom(null) : openRoom(+key.slice(5));
        const e = ENTRY[key];
        S.picked = key;
        if (S.tool === 'room' && e.mode === 0 && e.sub <= 1) S[e.sub === 0 ? 'roomFloor' : 'roomWall'] = e.label;
        if (e.kind === 'marker') openGas(e.label, false);
        if (e.kind === 'liquid') {
            S.liquid.name = e.label;
            S.pop = 'liquid';
        }
    }

    // ══ Pointer, keys, fields ══════════════════════════════════════════════
    // The tile under a point of the frame: the inverse of screenOf.
    function tileAt(sx, sy) {
        const s = Math.pow(1.18, S.zoom);
        const a = S.rot * Math.PI / 2;
        const px = sx / 1.6 - 600;
        const py = sy / 1.6 - 337.5;
        const wx = (px * Math.cos(a) + py * Math.sin(a)) / s + 600;
        const wy = (-px * Math.sin(a) + py * Math.cos(a)) / s + 337.5;
        return [Math.floor(wx / T + S.pan[0]), Math.floor(wy / T + S.pan[1])];
    }

    // A point of the page in the frame's own pixels (the stage scales the frame to fit).
    function framePoint(e) {
        const r = mount.getBoundingClientRect();
        const k = r.width / W;
        return [(e.clientX - r.left) / k, (e.clientY - r.top) / k];
    }

    function wire() {
        mount.addEventListener('click', e => {
            const t = e.target.closest('[data-act]');
            if (!t || !mount.contains(t) || t.classList.contains('unity-disabled') || t.classList.contains('me-disabled')) return;
            if (S.dragged) {
                S.dragged = false;
                return;
            }
            act(t.dataset.act, e);
        });
        mount.addEventListener('input', e => {
            const f = e.target.dataset.field;
            if (!f) return;
            const v = e.target.value;
            if (f === 'search') {
                S.search = v;
                S.page = 0;
            } else if (f === 'cSearch') {
                S.cSearch = v;
                S.cPick = 0;
            } else if (f === 'roomName') S.room.name = v;
            else if (f === 'gasPressure') S.gas.pressure = v;
            else S[f] = v;
            render();
        });
        mount.addEventListener('focusin', e => {
            const s = e.target.closest('.map-editor-search');
            if (s) s.classList.add('map-editor-search--focus');
        });
        mount.addEventListener('focusout', e => {
            const s = e.target.closest('.map-editor-search');
            if (s) s.classList.remove('map-editor-search--focus');
        });
        // The mouse wheel turns the library's pages; over the world it zooms.
        mount.addEventListener('wheel', e => {
            if (e.target.closest('.map-editor-grid-viewport')) {
                e.preventDefault();
                act('page:' + (e.deltaY > 0 ? 1 : -1));
            } else if (e.target.closest('.me-world')) {
                e.preventDefault();
                if (S.pop === 'liquid') S.liquid.litres = Math.max(1, Math.min(1000, Math.round(S.liquid.litres * (e.deltaY > 0 ? 0.8 : 1.25))));
                else S.zoom = Math.max(R() ? -6 : -3, Math.min(4, S.zoom + (e.deltaY > 0 ? -1 : 1)));
                render();
            }
        }, { passive: false });
        mount.addEventListener('pointerdown', e => {
            const slider = e.target.closest('[data-slide]');
            if (slider) return slideFrom(slider, e);
            if (tplOn() && e.button === 0 && e.target.closest('.me-world') && !e.target.closest('[data-act]')) {
                S.tplDelete = null;
                if (!S.held) return boxSelect(e);
                ghostTo(e);
                return placeHeld();
            }
            if (S.tool === 'select' && !S.view && e.target.closest('.me-world') && !e.target.closest('.me-hotspot')) boxSelect(e);
        });
        // Redraw: the held template follows the pointer.
        mount.addEventListener('pointermove', e => { if (tplOn() && S.held && e.target.closest('.me-world')) ghostTo(e); });
        mount.addEventListener('mouseenter', () => { hovering = true; });
        mount.addEventListener('mouseleave', () => { hovering = false; });
        document.addEventListener('keydown', onKey);
    }

    let hovering = false;
    // Redraw: the arrow keys move the drawn world, a stand-in for the camera's own.
    const ARROWS = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] };

    function slideFrom(slider, e) {
        e.preventDefault();
        const track = slider.querySelector('.unity-base-slider__drag-container');
        const r = track.getBoundingClientRect();
        const { slide, min, max, log } = slider.dataset;
        const set = ev => {
            const f = Math.max(0, Math.min(1, (ev.clientX - r.left) / r.width));
            const v = log ? +min * Math.pow(+max / +min, f) : +min + f * (+max - +min);
            if (slide === 'slot') SLOT = Math.round(v / 2) * 2;
            else if (slide === 'litres') S.liquid.litres = Math.round(v);
            else S.cam[slide.slice(4)] = Math.round(v);
            render();
        };
        set(e);
        const up = () => {
            window.removeEventListener('pointermove', set);
            window.removeEventListener('pointerup', up);
        };
        window.addEventListener('pointermove', set);
        window.addEventListener('pointerup', up);
    }

    // The Select tool's box: drag over the world, the hint counts the tiles.
    function boxSelect(e) {
        const [c0, r0] = tileAt(...framePoint(e));
        S.object = null;
        S.dragging = true;
        const set = ev => {
            const [c1, r1] = tileAt(...framePoint(ev));
            S.selection = [Math.min(c0, c1), Math.min(r0, r1), Math.abs(c1 - c0) + 1, Math.abs(r1 - r0) + 1];
            render();
        };
        set(e);
        const up = () => {
            S.dragging = false;
            S.dragged = false;
            window.removeEventListener('pointermove', set);
            window.removeEventListener('pointerup', up);
            if (tplOn() && S.selection) {
                if (S.selection[2] > 1 && S.selection[3] > 1) openTplForm(S.selection);
                else S.selection = S.tplForm = null;
            }
            render();
        };
        window.addEventListener('pointermove', set);
        window.addEventListener('pointerup', up);
    }

    // Keys work while the pointer is over the frame, and not while typing (MapEditorTextEntry).
    function onKey(e) {
        if (!hovering || !mount || !mount.isConnected) return;
        if (e.target.matches && e.target.matches('input, textarea')) {
            if (S.tplRename && (e.key === 'Enter' || e.key === 'Escape')) return endRename(e.key === 'Enter');
            if (e.key === 'Escape') e.target.blur();
            return;
        }
        const ctrl = e.ctrlKey || e.metaKey;
        const k = e.key.toLowerCase();
        if (ctrl && k === 'z') act('undo');
        else if (ctrl && k === 'y') act('redo');
        else if (ctrl && e.shiftKey && k === 'o') act('pop:maps');
        else if (ctrl && k === 's') act('pop:saveMenu');
        else if (!ctrl && toolByKey(e.key)) act('tool:' + toolByKey(e.key));
        else if (!ctrl && k === 'v' && S.picked && ENTRY[S.picked] && ENTRY[S.picked].variants) {
            const n = ENTRY[S.picked].variants.length;
            S.variant[S.picked] = ((S.variant[S.picked] ?? 0) + (e.shiftKey ? n - 1 : 1)) % n;
            render();
        } else if (tplOn() && S.held && k === 'r') {
            S.heldRot = (S.heldRot + (e.shiftKey ? 3 : 1)) % 4;
            render();
        } else if (R() && ARROWS[e.key]) {
            S.pan = S.pan.map((v, i) => v + 2 * ARROWS[e.key][i]);
            render();
        } else if (tplOn() && e.key === 'Escape' && !S.pop) {
            if (S.tplForm || S.tplOver || S.selection) act('tplcancel');
            else {
                S.held = S.tplDelete = null;
                render();
            }
        } else if (e.key === 'Delete' && S.selection && !tplOn()) {
            toast(`Emptied ${S.selection[2] * S.selection[3]} tiles.`);
            render();
        } else if (e.key === 'Escape') {
            if (S.pop) S.pop = null;
            else if (S.selection) S.selection = null;
            else if (S.object) S.object = null;
            else if (S.trace) S.trace = null;
            render();
        } else return;
        e.preventDefault();
    }

    // ══ Scenes: states worth looking at, one click each ════════════════════
    const key = (m, s, label) => findEntry(m, s, label).key;
    const tabIndex = (m, label) => PAL[m].tabs.findIndex(t => t.label === label);
    const tplNamed = name => S.tpls.find(t => t.name === name);
    const SCENES = [
        ['Tools', [
            ['Construct', () => { S.picked = key(0, 0, 'Grey'); }],
            ['Select a vent', () => { S.tool = 'select'; selectObject('vent'); }],
            ['Locker contents', () => { S.tool = 'select'; selectObject('locker'); S.cSearch = 'pa'; }],
            ['Object gone', () => { S.tool = 'select'; selectObject('refused'); }],
            ['Box select', () => { S.tool = 'select'; S.selection = [16, 2, 5, 3]; }],
            ['Delete', () => { S.tool = 'delete'; S.sub[0] = tabIndex(0, 'Furniture'); }],
            ['Room tool', () => { S.tool = 'room'; S.roomWall = 'Steel Wall'; S.roomFloor = 'Grey'; }],
        ]],
        ['Templates', [
            ['Rooms', () => { S.tool = 'templates'; }],
            ['Shuttles', () => { S.tool = 'templates'; S.tplTab = 1; }],
            ['Placing a room', () => { S.tool = 'templates'; S.held = tplNamed('Checkpoint').key; S.ghostAt = [27, 5]; S.zoom = -2; }],
            ['Placing a shuttle', () => { S.tool = 'templates'; S.tplTab = 1; S.held = tplNamed('Standard').key; S.ghostAt = [4, -9]; S.zoom = -3; S.pan = [0, -7]; }],
            ['Saving a room', () => { S.tool = 'templates'; openTplForm([15, 1, 11, 7]); S.tplSaveName = 'Bridge'; }],
            ['Saving a shuttle', () => { S.tool = 'templates'; S.tplTab = 1; S.zoom = -3; S.pan = [0, -7]; S.placed = [{ t: { ...tplNamed('Long Haul'), kind: 'Evacuation' }, rot: 0, c: 2, r: -8 }]; openTplForm([2, -8, 29, 8]); S.tplSaveName = 'Long Haul'; }],
            ['Over from Select', () => { S.tool = 'select'; S.selection = [15, 1, 11, 7]; }],
            ['Renaming', () => { S.tool = 'templates'; S.tplRename = tplNamed('Surgery').key; S.tplName = 'Surgery'; }],
            ['Deleting', () => { S.tool = 'templates'; S.tplDelete = tplNamed('Patient Ward').key; }],
            ['Expanded templates', () => { S.tool = 'templates'; S.size = 'max'; }],
            ['Player build', () => { S.tool = 'templates'; S.sandbox = true; }],
        ]],
        ['Library', [
            ['Variants', () => { S.sub[0] = tabIndex(0, 'Doors'); S.picked = key(0, S.sub[0], 'Airlock'); S.variant[S.picked] = 1; }],
            ['Folders, pages', () => { const s = tabIndex(0, 'Wall Mounts'); S.sub[0] = s; S.folder['0/' + s] = 'Posters'; S.picked = key(0, s, 'Poster Honk'); }],
            ['Expanded', () => { S.sub[0] = tabIndex(0, 'Machines'); S.folder['0/' + S.sub[0]] = 'Atmos'; S.size = 'max'; S.picked = key(0, S.sub[0], 'Canister'); S.variant[S.picked] = 4; }],
            ['Minimised', () => { S.size = 'min'; }],
            ['Searching', () => { S.search = 'locker'; }],
            ['No matches', () => { S.search = 'banjo'; }],
            ['Paint, liquids', () => { S.sub[0] = tabIndex(0, 'Tile Paints'); S.picked = key(0, S.sub[0], 'Blue'); }],
            ['Items', () => { S.mode = 2; S.sub[2] = tabIndex(2, 'Food & Drink'); S.picked = key(2, S.sub[2], 'Soda Can'); S.variant[S.picked] = 4; }],
            ['Spawn points', () => { S.mode = 3; S.layers.Scripts = true; S.picked = key(3, 0, 'Captain'); }],
        ]],
        ['Scripts', [
            ['Rooms', () => { S.mode = 3; S.sub[3] = tabIndex(3, 'Rooms'); S.layers.Areas = true; openRoom(0); }],
            ['Starting air', () => { S.mode = 3; S.sub[3] = tabIndex(3, 'Starting Air'); S.picked = key(3, S.sub[3], 'Line fill'); openGas('Line fill', true); }],
            ['Liquid', () => { S.sub[0] = tabIndex(0, 'Liquids'); S.picked = key(0, S.sub[0], 'Water'); S.pop = 'liquid'; }],
            ['Patrol', () => { S.mode = 3; S.sub[3] = tabIndex(3, 'Patrol'); S.picked = key(3, S.sub[3], 'Patrol Beacon'); }],
        ]],
        ['Systems', [
            ['Atmos, traced', () => { S.tool = 'select'; S.view = 'atmos'; S.trace = 'pump'; }],
            ['Room air, paused', () => { S.tool = 'select'; S.view = 'atmos'; S.roomAir = true; S.paused = true; S.trace = 'scrubber'; }],
            ['Power, traced', () => { S.tool = 'select'; S.view = 'power'; S.trace = 'apc'; }],
            ['Patrol view', () => { S.tool = 'select'; S.view = 'patrol'; S.trace = 'beacon'; S.legendOpen = false; }],
            ['Real lighting', () => { S.realLight = true; }],
        ]],
        ['Popovers', [
            ['Layers', () => { S.pop = 'layers'; }],
            ['Settings', () => { S.pop = 'settings'; }],
            ['Camera', () => { S.pop = 'camera'; }],
            ['Load map', () => { S.pop = 'maps'; S.devMaps = true; }],
            ['Save map', () => { S.pop = 'saveMenu'; S.saveName = 'medbay-rework'; }],
            ['Map Check', () => { S.pop = 'check'; S.check.open = 0; }],
        ]],
        ['Feedback', [
            ['Saved', () => { S.saved = 'saved'; toast('Saved Classic MiniStation.', 'success', true); }],
            ['Error', () => { S.picked = key(0, 0, 'Grey'); toast('That\'s more than 4096 tiles — drag a smaller area', 'error', true); }],
            ['UI hidden', () => { S.hideUI = true; }],
            ['Sandbox player', () => { S.sandbox = true; S.mode = 3; S.picked = key(3, tabIndex(3, 'Starting Air'), 'Room air'); S.saved = 'opened'; }],
        ]],
    ];

    function buildScenes(bar) {
        bar.textContent = '';
        SCENES.forEach(([group, list]) => {
            const g = el('cmp-bar__group');
            g.append(el('cmp-bar__label', { text: group }));
            list.forEach(([label, setup]) => {
                const b = el('chip-btn', { text: label, tag: 'button', data: { scene: label } });
                b.type = 'button';
                b.addEventListener('click', () => {
                    clearTimeout(toastTimer);
                    S = fresh();
                    setup();
                    bar.querySelectorAll('[data-scene]').forEach(x => x.classList.toggle('is-on', x === b));
                    render();
                });
                g.append(b);
            });
            bar.append(g);
        });
        // The font trial: one chip per face, drawn in it.
        [['Label font', 'label', LABEL_FACES], ['Text font', 'text', TEXT_FACES]].forEach(([group, kind, list]) => {
            const g = el('cmp-bar__group me-fonts');
            g.append(el('cmp-bar__label', { text: group }));
            list.forEach(([id, name, family, weight, note]) => {
                const b = el('chip-btn', { text: name, tag: 'button', title: note, data: { meFont: `${kind}:${id}`, kind },
                    style: { fontFamily: `"${family}", sans-serif`, fontWeight: weight } });
                b.type = 'button';
                b.classList.toggle('is-on', FONT[kind] === id);
                b.addEventListener('click', () => pickFont(kind, id));
                g.append(b);
            });
            bar.append(g);
        });
    }

    // Draws the editor into mountEl (the stage's 1920 × 1080 canvas) and the scene chips into barEl.
    function build(mountEl, barEl) {
        if (!mountEl) return;
        mount = mountEl;
        S = fresh();
        S.picked = key(0, 0, 'Grey');
        wire();
        if (barEl) {
            buildScenes(barEl);
            barEl.querySelector('[data-scene]').classList.add('is-on');
        }
        render();
        // The grid counts its columns from its width, which the first layout gives; a remembered face needs its size.
        requestAnimationFrame(render);
        pickFont('label', FONT.label);
    }

    // ══ Specimens for the All states page: the same trees, one element in each of its states ══
    // [name, markup, target selector, states], as bible.js STATES takes them; a state is classes, attributes, or a function.
    function specimens() {
        const wrap = (cls, ...kids) => VE('map-editor-root ' + (R() ? 'me-redraw ' : '') + cls, { style: { position: 'relative', left: 'auto', top: 'auto', right: 'auto', bottom: 'auto', pointerEvents: 'auto' } }, ...kids);
        const html = e => e.outerHTML;
        const PRESS = { rest: '', hover: 'is-hover', pressed: 'is-hover is-pressed' };
        const tool = iconButton('construct', { cls: 'map-editor-icon-btn--tool-construct' });
        if (R()) tool.classList.add('map-editor-icon-btn--coded');
        tool.append(Label('map-editor-icon-btn__key', '1'));
        const upper = kid => wrap('', VE(R() ? 'map-editor-dock--upper' : 'map-editor-bottom-row--upper', {}, kid));
        const slotOf = (m, tab, label) => slot(findEntry(m, tabIndex(m, tab), label));
        const dial = buildCameraColumn().querySelector('.map-editor-camera-dial');
        return [
            ['tool', html(wrap('', strip(true, tool))), '.map-editor-icon-btn', { ...PRESS, active: 'map-editor-icon-btn--active', disabled: 'map-editor-icon-btn--disabled' }],
            ['slot, render', html(upper(slotOf(0, 'Wall Mounts', 'Poster Honk'))), '.map-editor-slot', { ...PRESS, picked: 'map-editor-slot--active' }],
            ['slot, no render', html(upper(slotOf(0, 'Machines', 'SMES'))), '.map-editor-slot', { ...PRESS, picked: 'map-editor-slot--active' }],
            ['slot, swatch', html(upper(slotOf(0, 'Tile Paints', 'Blue'))), '.map-editor-slot', { ...PRESS, picked: 'map-editor-slot--active' }],
            ['family slot', html(upper(slotOf(0, 'Machines', 'Canister'))), '.map-editor-slot', { ...PRESS, picked: 'map-editor-slot--active' }],
            ['variant', html(upper(slotOf(0, 'Doors', 'Airlock'))), '.map-editor-variant:nth-child(2)', { rest: '', hover: 'is-hover', shown: 'map-editor-variant--shown', held: 'map-editor-variant--shown map-editor-variant--held' }],
            ['sub-tab', html(upper(VE('map-editor-subcat-row', {}, Button('map-editor-subcat-tab', 'Floors', { style: R() ? { '--tab': hueOf(0, 'Floors') } : null })))), '.map-editor-subcat-tab', { idle: '', hover: 'is-hover', open: 'map-editor-subcat-tab--active' }],
            ['heading tab', html(upper(VE('map-editor-heading-row', {}, Button('map-editor-heading-tab', 'Posters', { style: R() ? { '--tab': hueOf(0, 'Wall Mounts') } : null })))), '.map-editor-heading-tab', { idle: '', hover: 'is-hover', open: 'map-editor-heading-tab--active' }],
            ['mode tab', html(wrap('', VE('map-editor-mode-rail', {}, Button('map-editor-mode-tab map-editor-mode-tab--upper', 'Upper')))), '.map-editor-mode-tab', { idle: '', hover: 'is-hover', open: 'map-editor-mode-tab--active' }],
            ['switch', html(wrap('', switchRow('Turfs', false, ''))), '.map-editor-switch', { off: '', hover: 'is-hover', on: 'map-editor-switch--on' }],
            ['Map Check filter', html(wrap('', VE('map-check', {}, VE('map-check__filters', {}, Button('map-check__button map-check__filter', 'Errors  2'))))), '.map-check__filter', { idle: '', hover: 'is-hover', on: 'map-check__filter--active' }],
            ['camera dial', html(wrap('', dial)), '.map-editor-camera-dial',
                { rest: '', ...Object.fromEntries(DIAL.map(([, name], q) => [name.replace('camera-dial-', '').replace('-', ' '), t => pointDial(t, q)])), options: t => t.querySelector('.map-editor-camera-dial__open').classList.add('map-editor-camera-dial__open--active') }],
        ];
    }

    // The page's switch: 'redraw' or 'game'.
    function look(v) {
        LOOK = v === 'game' ? 'game' : 'redraw';
        S.pageKey = null;
        render();
    }


    S = fresh();
    return { build, render, specimens, look };
})();

"""Blender: run inside the wall kit (Scripting tab > Open > Run Script), or headless:
blender -b <DualGridWalls.blend> --python Tools/split_wall_quarters.py [-- --save <out.blend>]

Cuts the steel and glass wall kits, and their reinforced versions, into the quarter pieces a dual grid needs, and lays
out a showcase built only from them, drawn the way the game draws it: maps of every kit alone and mixed, rows of run
ends, airlock cases and panelling cases, each labelled ('Dual Grid Showcase'). Each wall tile draws four quarters,
one per corner. A quarter sits in the tile's north-east quadrant (pivot at the tile centre) and is turned 90
degrees clockwise per corner. It picks its piece from the two side neighbours, the diagonal between them,
and for glass also the two far sides and whether a neighbour is steel:

    Q_Outer    neither side is a wall: the outside of a corner (a lone wall is a short straight wall instead,
               closed at both ends along its facing)
    Q_EdgeE    east is a wall, north is not (Q_EdgeN: north is, east is not)
    Q_PostE    as Q_EdgeE where east is steel or an airlock: the glass stops at a post with the steel profile at the
               tile's edge (glass; Q_PostN turned)
    Q_EndE     the half tile at the end of a glass run, free or at an airlock: solid steel (Wall I) under Wall End,
               padding for the cap (glass; Q_EndN turned; owner, 2026-12-03)
    Q_StopE    the other half of that tile: the glass stops at the tile's middle on a post, Wall I.001's west half
               slid half a tile east (glass; Q_StopN turned)
    Q_Inner    both sides are walls, the diagonal is not (glass: _PostE, _PostN, _PostNE against steel)
    Q_Fill     both sides and the diagonal are walls: a flat top at the cap height
    Q_CapE     Wall End alone: added on top of a quarter whose east side is a run's free end or an airlock, which
               then adds no cap of its own (Q_CapN turned); the wall keeps its shape (an L beside a double door)
    Q_DoorCapE at an airlock, in place of Q_CapE (the shuttle window; Q_DoorCapN turned)

A run's free end is capped alike in both kits (steel: its straight piece; glass: the padded end, or its posts when
steel or nothing lies behind it, as on a lone glass wall). Walls meeting each other are never capped: glass
against steel stops at a post.

Q_Outer is both a lone wall and the outside of a corner, so it has to look the same from north and east:
steel takes it from Wall L's outer corner, glass from the glass pillar. Steel's Q_Inner is the corner of Wall X;
glass has no X, so its edge quarters are mitred along the diagonal instead. Steel needs no posts: the glass
post's profile is the steel wall's. Where glass turns a corner with steel on one arm only (Q_Inner_PostE,
Q_Inner_PostN), Wall I.001's steel margin crosses the mitre and leaves a small notch under the cap; a modelled
glass T or X would close it.

Reinforced steel is cut like steel, from its own L, I and X (the X turned by its object rotation: its mesh is stored
upside down). Reinforced glass is the glass with bolts along its plinth (owner, 2026-12-03), so each of its quarters is
the Glass kit's quarter, hand edits included, plus the bolts cut from the reinforced glass pieces; its padded end is
reinforced steel's straight piece, and its caps are reinforced steel's as installed (owner, 2026-12-04: the new
reinforced wall end). The reinforced kits have no panels, like the classic reinforced walls. Frames get
one material (FRAME_MATERIAL): the game draws a wall with one material and merges only a quarter's first submesh.

The glass panel (GlassPanel, owner 2026-12-03) and the grille under it are separate pieces in the game (owner,
2026-12-04: "the glass can stand on its own and the grille too"); the showcase draws them together. The glass is the
Steel kit's quarters as installed (your hand edits included) without their top lip, so wall fixtures still meet the
steel face, over a floor across the tile (DG_GlassPanel_Floor at GRILLE_FLOOR: the glass hides the plating under it, so
the map's void showed through). Every other wall caps itself against the glass like at an airlock, since its open end
would show through it. The grille (DG_Grille_Tile_I / _L / _T / _X, turned so its arms match TILE_ARMS) is not cut into
quarters: the artist's pieces in 'NewGrille' (owner, 2026-12-04) have a post in the middle of the L, T and X but none in
the I's, and quarters can't share one. It uses their double version in 'NewGrille Double' (two layers inside the
0.327 m glass, one per face, on the owner's base). Each piece is kept whole, and the game picks one per tile from its
side neighbours. It has no floor: alone, it stands on the plating.

The shuttle kits (owner, 2026-12-24) are cut from whole one-grid pieces, 'Shuttle Wall *' and 'Shuttle Window *'. The
walls are reinforced steel's shape in the hull's colours, without bolts. The window's frame and glass share one mesh,
told apart by material, and the ordinary grille stands inside it as its own piece. It has no plinth or lip, so other
walls cap themselves against it like against the glass panel, and its own cap is a flat face closing the post's open end
(closed_end). A corner that meets a wall keeps the plain chamfered inside corner.

A kit whose source pieces are no longer in the file is not cut: its meshes in the file stand as they are. Every kit
but the shuttle's is like that since its sources were lost (2026-12-15), so edit those DG_ meshes directly.

Wall panels (the 'Wall Panels' and 'Wall Panels_Window' collections) are an attachment, not part of the wall: per
kit and panel style (Steel, Wood), each quarter gets a panel shell cut into the half that faces its north side and the
half that faces its east side (DG_<Kit>_Panel<Style>_<Quarter>_N / _E), so the game can panel each side of a wall on
its own; a panel never reaches past its tile's edge (the classic pieces are slightly wider, so the overhang is
pressed back onto the edge). The source panels are the classic pieces, Y-up with the classic north toward -Y: the object's rotation and a
half turn put them in the walls' frame, where an I panel covers the west face, L1 wraps the outside of a corner whose
arms go north and east, and L2 fills the inside corner between them. Straight faces come from I (glass posts and run
ends from the window I with its post at that end), outside corners from L1 (glass: the pillar's O), inside corners
from L2, each split along the diagonal; glass's padded end wears the steel face. Wood has straight faces only. Panels are gathered in 'Dual Grid Panels'.

Modifiers are applied, and loose edges, zero-area faces and custom normals are dropped. Glass panes are cut
into their own meshes (DG_..._Pane) and objects, gathered in the 'Dual Grid Panes' collection, so they can be
toggled apart from the frames. Your source pieces are only read.
Running it again replaces what it made, except quarter meshes you edited by hand (faces, sharp edges,
smoothing or UVs): those are kept and listed in the console, until the cut gives the same mesh. Delete one (Blender
File view of the Outliner) to have it cut again.
"""
import hashlib
import math
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

# Rename here if the source objects are renamed. A piece lists the objects merged into its frame and pane;
# ('name', degrees) turns that object about Z first, ('name', OBJECT_TURN) applies the object's own rotation and scale.
# A kit with 'like' starts every quarter from that kit's and adds the faces in the 'add' material cut from its own
# pieces; its 'whole' pieces replace the like kit's quarters instead, and 'caps_of' takes another kit's caps as installed.
OBJECT_TURN = 'object'
KITS = {
    'Steel': {
        'outer': {'frame': ['Wall L'], 'quadrant': (-1, 1)},
        'edge': {'frame': ['Wall I']},
        'inner': {'frame': ['Wall X'], 'quadrant': (1, 1)},
        'cap': {'frame': ['Wall End']},
        'fill': 'Wall X',
        'panels': {
            'Steel': {'face': 'WallPanelIb', 'outer': 'WallPanelL1b', 'inner': 'WallPanelL2b'},
            'Wood': {'face': 'WoodWallPanelI1'},
        },
    },
    'Glass': {
        'outer': {'frame': ['Wall L.002'], 'pane': ['Wall L.003'], 'quadrant': (1, 1)},
        'edge': {'frame': ['Wall I.007'], 'pane': ['Wall I.008']},
        'post': {'frame': ['Wall I.001'], 'pane': ['Wall I.002']},
        # A run's end is half a tile of solid steel under the Wall End cap (owner, 2026-12-03: padding for the cap); the
        # glass before it stops at the tile's middle on Wall I.001's post, shifted there (Q_StopE / Q_StopN).
        'end': {'frame': ['Wall I']},
        'stop': {'frame': ['Wall I.001'], 'pane': ['Wall I.002']},
        'cap': {'frame': ['Wall End']},
        'fill': 'Wall I.007',
        'panels': {
            # I3 has its post at the face's north end, I2 at the south end (on the classic west face). A run's solid
            # end takes the steel wall's face.
            'Steel': {'face': 'WindowPanelI1', 'post_north': 'WindowPanelI3', 'post_south': 'WindowPanelI2',
                      'outer': 'WindowPanelO', 'inner': 'WindowPanelL2', 'end_face': 'WallPanelIb'},
            'Wood': {'face': 'WoodWindowPanelI1', 'end_face': 'WoodWallPanelI1'},
        },
        'pane_material': 'Palette05_Glass',
    },
    # The owner's reinforced kit (2026-12-03): the steel row's copies with ribbed sheets and bolted plinths.
    'ReinforcedSteel': {
        'details': 'Palette05',
        'outer': {'frame': ['Wall L.001'], 'quadrant': (-1, 1)},
        'edge': {'frame': ['Wall I.004']},
        'inner': {'frame': [('Wall X.001', OBJECT_TURN)], 'quadrant': (1, 1)},
        'cap': {'frame': ['Wall End']},
        'fill': 'Wall I.004',
    },
    # The glass row's copies with bolts (Palette05) along the plinth: Wall L.005/.006 + bolts L.007/.008, Wall I.003 /
    # .010 (post), I.013 / .014 (run); Wall I.011 / .012 is the unused I.005 with bolts.
    'ReinforcedGlass': {
        'like': 'Glass',
        'add': 'Palette05',
        'outer': {'frame': ['Wall L.007', ('Wall L.008', 180.0)], 'quadrant': (1, 1)},
        'edge': {'frame': ['Wall I.013']},
        'post': {'frame': ['Wall I.003']},
        'stop': {'frame': ['Wall I.003']},
        'whole': {'details': 'Palette05', 'end': {'frame': ['Wall I.004']}},
        # Owner, 2026-12-04: the wall end made for the reinforced walls (drawn on reinforced steel's own cap quarters)
        # is the reinforced glass's too.
        'caps_of': 'ReinforcedSteel',
    },
    # The glass panel (owner, 2026-12-03): a glass panel over a grille, each to be unscrewed and moved later. Its panes are
    # the Steel kit's quarters as installed (your hand edits included) without their top lip ("the lips on the top are
    # just weird with glass"), so wall fixtures still meet the steel face. Its grille is the artist's whole-tile pieces
    # (owner, 2026-12-04: "swap the grille we made for this new one that was artist made", not 'Grille Full'), each
    # (object, degrees about Z) turned so its arms match TILE_ARMS. It is the double set ('NewGrille Double', owner,
    # 2026-12-04: "do it properly as a double grill tileset"): two layers, one along each glass face, meeting at their own
    # posts. The single set stays in 'NewGrille' above it; point these at 'Embedded Grille *' to go back. The grille is
    # its own piece in the game ('grille' names its meshes, DG_Grille_Tile_*), and the glass gets the floor.
    'GlassPanel': {
        'glass_of': 'Steel',
        'pane_material': 'Palette05_Glass',
        'grille': 'Grille',
        'tiles': {'I': ('Embedded Double Grille I', 0.0), 'L': ('Embedded Double Grille L', -90.0),
                  'T': ('Embedded Double Grille T', 0.0), 'X': ('Embedded Double Grille X', 0.0)},
    },
    # The corner's arms go north and east; Wall End closes a north side, so it is turned to close the east one.
    'ShuttleWall': {
        'outer': {'frame': ['Shuttle Wall L'], 'quadrant': (-1, -1)},
        'edge': {'frame': ['Shuttle Wall I']},
        'inner': {'frame': ['Shuttle Wall X'], 'quadrant': (1, 1)},
        'cap': {'frame': [('Shuttle Wall End', -90.0)]},
        'fill': 'Shuttle Wall I',
        # The side facing out of the shuttle is straight from floor to top, with only the ribs standing out (owner,
        # 2026-12-24). One straight piece: the export bends its 45 degree corners from it. It ends in the
        # same 'Shuttle Wall End' as the inside, moved out to its face (owner, 2026-12-24).
        'outside': {'edge': 'Shuttle Wall Outside I'},
    },
    'ShuttleWindow': {
        'clear': True,
        'one_mesh': 'Palette05_Glass',
        'pane_material': 'Palette05_Glass',
        'outer': {'frame': ['Shuttle Window L'], 'quadrant': (-1, -1)},
        'edge': {'frame': ['Shuttle Window I']},
        # The west half of a tile, its post at the tile's west edge.
        'post': {'frame': [('Shuttle Window Post', 180.0)]},
        'inner': {'frame': ['Shuttle Window L'], 'quadrant': (1, 1)},
        'closed_end': True,
        # At a door it takes an end piece of its own (owner, 2026-12-24), closed all round: the glass and the open top
        # show its back. It closes a north side, like the wall ends.
        'door_cap': {'frame': [('Shuttle Window End', -90.0)]},
        'fill': 'Shuttle Window I',
        'grille': 'Grille',
    },
}
# The left side of the file, a block per kit: its title and its one-grid pieces (the objects standing on one tile
# together), drawn on a row under the kit's quarters.
BLOCKS = {
    'Steel': ('STEEL', [['Wall I'], ['Wall L'], ['Wall T'], ['Wall X'], ['Wall End']]),
    'Glass': ('GLASS', [['Wall I.007', 'Wall I.008'], ['Wall I.001', 'Wall I.002'], ['Wall L.002', 'Wall L.003']]),
    'ReinforcedSteel': ('REINFORCED STEEL', [['Reinforced Wall ' + piece] for piece in ('I', 'L', 'T', 'X', 'End')]),
    'ReinforcedGlass': ('REINFORCED GLASS', [['Reinforced Window ' + piece, f'Reinforced Window {piece} Pane']
                                             for piece in ('I', 'Post', 'L')]),
    'GlassPanel': ('GLASS PANEL', [['Glass Panel ' + piece, f'Glass Panel {piece} Grille', f'Glass Panel {piece} Floor']
                                   for piece in ('I', 'L', 'T', 'X')]),
    'ShuttleWall': ('SHUTTLE WALL', [['Shuttle Wall ' + piece] for piece in ('I', 'L', 'T', 'X', 'End', 'Outside I')]),
    'ShuttleWindow': ('SHUTTLE WINDOW', [
        ['Shuttle Window I', 'Shuttle Window I Grille'],
        ['Shuttle Window Post', 'Shuttle Window Post Half', 'Shuttle Window Post Grille'],
        ['Shuttle Window L', 'Shuttle Window L Grille'],
        ['Shuttle Window T', 'Shuttle Window T Grille'],
        ['Shuttle Window X', 'Shuttle Window X Grille'],
        ['Shuttle Window End', 'Shuttle Window End Window']]),
}
# See-through kits: every other wall caps itself where it meets one, like at an airlock (DualGridWallKit.CapsAgainst).
# Thicker than every other wall (owner, 2026-12-24), so it caps itself against them as well.
THICK_KITS = {'ShuttleWall'}
CLEAR_KITS = {name for name, spec in KITS.items() if 'glass_of' in spec or spec.get('clear')}
# The game draws a see-through kit this much lower (DualGridWallMeshes.ClearHeight), so a steel cap reaching into its
# tile doesn't flicker against its top.
CLEAR_HEIGHT = 0.9975
# A glass panel's cap and a shuttle window's closed end stand this far past the tile's edge, clear of the grille, which
# runs to the edge.
GLASS_END_CLEARANCE = 0.005

# The whole-tile pieces' arms as the game expects them before turning (DualGridTilePiece): the straight piece runs
# east-west, the corner joins north and east, the junction west, north and east, the cross all four sides.
TILE_ARMS = {'I': 'EW', 'L': 'NE', 'T': 'NEW', 'X': 'NESW'}
# The floor under the glass panel, in Palette05's dark grey (353538), the grille's colour (owner, 2026-12-03: the glass
# hides the plating under it, so the skybox showed through). This high: just over the floor tiles' top (0), so it can't
# flicker against one.
FLOOR_UV = (2.5 / 16.0, 1.0 - 0.5 / 16.0)
GRILLE_FLOOR = 0.005
# Every frame face takes this material (the palette); panes take their kit's pane material.
FRAME_MATERIAL = 'Palette05.001'
# A kit's 'details' material marks small separate parts (bolts) that a cut keeps or drops whole instead of slicing:
# a part belongs to the quarter its centre lies in, and one centred on the line between two quarters to the quarter
# whose own north axis that line is (each of a tile's four half-lines has exactly one such quarter), so a straight run
# draws it once and no half nut is left where a run ends or meets another kind.
DETAIL = 'dg_detail'
KIT_COLLECTION = 'Dual Grid Quarters'
PREVIEW_COLLECTION = 'Dual Grid Preview'
PANES_COLLECTION = 'Dual Grid Panes'
PANELS_COLLECTION = 'Dual Grid Panels'
SHOWCASE_COLLECTION = 'Dual Grid Showcase'  # labels and airlock stand-ins
PREVIEW_PANELS_COLLECTION = 'Dual Grid Showcase Panels'
SHOW = 'DGshow_'  # showcase-only datablocks
DOOR = 'Door'
PREFIX = 'DG_'
TEMP = 'DGtmp_'
WELD = 1e-4  # metres
# Shading comes from sharp edges and smoothing. Wall I's custom normals only differ from that at its four
# plinth corners, where they lean 25 degrees sideways, so they are dropped.
KEEP_CUSTOM_NORMALS = False
LABELS_COLLECTION = 'Dual Grid Kit Labels'
# The kit blocks: tiles this far apart, quarters in rows of KIT_COLUMNS from KIT_SPLIT_START up, then the showcase.
KIT_SPACING = 1.5
KIT_COLUMNS = 4
KIT_SPLIT_START = 2.0
KIT_GAP = 2.0
SHOWCASE_GAP = 6.0
PREVIEW_SPACING = Vector((21.0, 0.0, 0.0))
# Top tile row of each showcase band, south to north.
CONNECTIONS_ROW = 26.0
REINFORCED_ROW = 40.0
ENDS_ROWS = [46.0, 51.0]
AIRLOCK_ROW_TOP = 59.0
PANEL_ROW_TOPS = [68.0, 77.0]
GLASS_PANEL_ROW_TOP = 86.0
SHUTTLE_ROW_TOP = 94.0
SHUTTLE_MAPS_ROW = 108.0
VIGNETTE_GAP = 2.5
SIDES = 'NESW'
SIDE_OFFSETS = {'N': (0, 1), 'E': (1, 0), 'S': (0, -1), 'W': (-1, 0)}
ORDER = ['Q_Outer', 'Q_EndN', 'Q_EndE', 'Q_EdgeN', 'Q_EdgeE', 'Q_PostN', 'Q_PostE', 'Q_StopN', 'Q_StopE',
         'Q_Inner', 'Q_Inner_PostE', 'Q_Inner_PostN', 'Q_Inner_PostNE', 'Q_Fill', 'Q_CapN', 'Q_CapE', 'Q_DoorCapN', 'Q_DoorCapE']

# Degrees about +Z (counter-clockwise from above) that move a quadrant onto the north-east one.
TO_NORTH_EAST = {(1, 1): 0.0, (1, -1): 90.0, (-1, -1): 180.0, (-1, 1): -90.0}

# '#' is a wall. Rows run north to south. Covers a room with T and X junctions, door gaps, wall ends,
# a lone pillar, solid 3x3 and 2x2 blocks, a free-standing plus, an L, and walls touching only diagonally.
PREVIEW_MAP = [
    '#########....#.#.#',
    '#...#...#.....#.#.',
    '#...#...#....#.#.#',
    '##.###.##.........',
    '#...#...#..###.#..',
    '#...#...#..###....',
    '#########..###..##',
    '................##',
    '..#..###....#.....',
    '..#..#.....###....',
    '####.#......#.....',
]

# '#' is steel, 'G' glass. A room with steel corners and a steel post, glass between steel, a glass run
# ending, a lone glass pillar, a glass L, a glass T with steel arms, a glass X with mixed arms, a steel T
# with a glass stem, a 2x2 glass block, a short glass run, glass runs between steel either side of a gap,
# and glass touching steel only diagonally.
MIXED_MAP = [
    '#GGG#.#G#...G..#G#.',
    'G...G...........G..',
    '#...G.##GG..GG..G..',
    'G...G.......G......',
    '#G#G#....G.........',
    '........#.#..GG.GG.',
    '........G....GG....',
    '#####.GGGG#........',
    '..G.....G..........',
    '..G.....G...#GG.GG#',
]


# Showcase rows: (title, rows, panelling). '#' steel, 'G' glass, 'R' reinforced steel, 'W' reinforced glass, 'D' an
# airlock (a stand-in box: it joins the walls beside it, which close themselves with Wall End there). Panelling is a
# list of (style, where): where is 'all' (every face on open floor), 'inside' / 'outside' (faces looking into / out of
# the vignette's box), side letters ('NS'), or a function of (x, y, side); a face takes the last rule that names it.
# Inside corners take the faces of the walls they join, as in the game.
LEGEND = {'#': 'Steel', 'G': 'Glass', 'R': 'ReinforcedSteel', 'W': 'ReinforcedGlass', 'P': 'GlassPanel', 'D': DOOR,
          'S': 'ShuttleWall', 'V': 'ShuttleWindow',
          '-': 'Steel', '=': 'Glass', '~': 'ReinforcedGlass', '+': 'GlassPanel', '_': 'ShuttleWall',
          '^': 'ShuttleWindow'}
# A lone wall runs along its facing: north-south by default, east-west for these.
FACING_EAST = {'-', '=', '~', '+', '_', '^'}

# How runs end and kinds meet (owner, 2026-12-03): caps only on a free end or an airlock side, never between walls;
# glass pads its end with solid steel and stops at the tile's middle; glass against another kind stops at a post.
ENDS_ROW = [
    [
        ('Steel end: straight, capped', ['####'], []),
        ('Glass ends: padded, capped', ['GGGG'], []),
        ('Glass between steel: posts', ['#GGG#'], []),
        ('One glass between steel', ['#G#'], []),
        ('Glass run ending, steel behind', ['#GGG'], []),
        ('Glass end, steel behind', ['#G'], []),
        ('Lone glass: north, east', ['G.='], []),
        ('Glass turning, ends padded', ['GGG', '..G', '..G'], []),
    ],
    [
        ('Reinforced steel end', ['RRRR'], []),
        ('Reinforced glass ends', ['WWWW'], []),
        ('Reinforced glass between', ['RWWWR'], []),
        ('Reinforced glass end, steel behind', ['RW'], []),
        ('Lone reinforced glass', ['W.~'], []),
        ('Glass meets reinforced glass', ['GGGWWW'], []),
        ('Every kind in a row', ['#RRR#GGG#WWW#'], []),
        ('Reinforced meets steel', ['###RRR', '..#..R', '..#..R'], []),
    ],
]

AIRLOCK_ROW = [
    ('Single airlock', ['##D##'], []),
    ('Double airlock', ['##DD##'], []),
    ('Airlock in glass', ['GGDGG'], []),
    ('Glass, airlock, steel', ['GGD##'], []),
    ('Corners beside a double airlock', ['#DD#', '#..#', '#..#'], []),
    ('T beside an airlock', ['###D##', '..#...', '..#...'], []),
    ('Airlock going north', ['#', '#', 'D', 'G', 'G'], []),
    ('Airlock in reinforced', ['RRDRR'], []),
    ('Reinforced glass, airlock', ['WWDWW'], []),
    ('Reinforced, airlock, glass', ['RRDGG'], []),
    # Glass between an airlock and more glass, with steel beside it: no padding, the T keeps its posts (2026-12-04).
    ('Glass T at an airlock', ['.#.', 'DGG'], []),
    ('Reinforced glass T at an airlock', ['.#.', 'DWW'], []),
]

# 'P' is the glass panel: the grille inside the glass. Every other wall caps itself against it like at an airlock, since
# its open end would show through the glass (owner, 2026-12-03: "there should be a wall end on that steel wall with
# glass panel").
GLASS_PANEL_ROW = [
    ('Glass panel run', ['PPPP'], []),
    ('Panel L, T and X', ['PPP..P..', 'P...PPP.', 'P....P..'], []),
    ('Panel block', ['PP', 'PP'], []),
    ('Lone panels: north, east', ['P.+'], []),
    ('Steel into a panel', ['###PPP###'], []),
    ('Window into a panel', ['GGPGG'], []),
    ('Panel T, window stem', ['PPPPP', '..G..', '..G..'], []),
    ('Window T, panel stem', ['GGGGG', '..P..', '..P..'], []),
    ('Steel T, panel stem', ['#####', '..P..', '..P..'], []),
    ('Panel at an airlock', ['PPDPP'], []),
]

SHUTTLE_ROW = [
    ('Hull with windows', ['SSVVVSS', 'S.....S', 'V.....V', 'V.....V', 'SSSDSSS'], []),
    ('Window ends', ['VVVV'], []),
    ('Lone: north, east', ['S._.V.^'], []),
    ('One window in the hull', ['SSVSS'], []),
    ('Window corners', ['SVV.VVV', 'V.V.V..', 'V.S.V..'], []),
    ('Window T, hull stem', ['VVVVV', '..S..', '..S..'], []),
    ('Hull T, window stem', ['SSSSS', '..V..', '..V..'], []),
    ('Airlock in windows', ['VVDVV'], []),
    ('Airlock in the hull', ['SSDSS'], []),
    ('Hull beside the station', ['SSS###', '..S#..', 'SSSRRR'], []),
    ('Windows beside the station', ['VV##', 'VVGG', 'VVPP'], []),
]

PANEL_ROWS = [
    [
        ('Single walls: north and east', ['#.-.G.='], [('Steel', 'all')]),
        ('Room panelled inside', ['######', '#....#', '#....#', '#....#', '##DD##'], [('Steel', 'inside')]),
        ('Room panelled outside', ['######', '#....#', '#....#', '#....#', '##DD##'], [('Steel', 'outside')]),
        ('Every face: lone, end, L, X', ['#..###...#..', '...#....###.', '...#.....#..'], [('Steel', 'all')]),
        ('Glass, every face', ['G..#GGG#..GGG', '...........G.', '...........G.'], [('Steel', 'all')]),
        ('Glass room inside', ['#GGG#', 'G...G', '#...#', '#GGG#'], [('Steel', 'inside')]),
    ],
    [
        ('Wood: straight faces only', ['#####', '.....', '#GGG#', '.....', 'GGGG.'], [('Wood', 'all')]),
        ('Wood room inside', ['#####', '#...#', '#...#', '#####'], [('Wood', 'inside')]),
        ('Steel north, wood south', ['######'], [('Steel', 'N'), ('Wood', 'S')]),
        ('Panels stop mid-run', ['#######'], [('Steel', lambda x, y, side: x <= 2)]),
        ('Panels at an airlock', ['##D##'], [('Steel', 'all')]),
        ('Panelled glass meets bare steel', ['###GGG###'], [('Steel', lambda x, y, side: 3 <= x <= 5)]),
    ],
]


def leave_edit_mode():
    obj = bpy.context.view_layer.objects.active
    if obj is not None and obj.mode != 'OBJECT':
        bpy.ops.object.mode_set(mode='OBJECT')


def everything(bm):
    return bm.verts[:] + bm.edges[:] + bm.faces[:]


def tidy(bm):
    """Collapses zero-area faces (once cut, they would pull the smoothing of the faces around them) and drops
    the loose edges and vertices a cut leaves behind."""
    bmesh.ops.dissolve_degenerate(bm, dist=WELD, edges=bm.edges[:])
    bmesh.ops.delete(bm, geom=[e for e in bm.edges if not e.link_faces], context='EDGES')
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_edges], context='VERTS')


def append(bm, other):
    mesh = bpy.data.meshes.new(TEMP + 'append')
    other.to_mesh(mesh)
    other.free()
    bm.from_mesh(mesh)
    bpy.data.meshes.remove(mesh)


def merged(names, materials, force=None, only=None, details=None):
    """The objects' meshes with modifiers applied, in their local space (turned if asked), as one bmesh
    sharing `materials`; `force` gives every face that material, `only` keeps just the faces in the material of that
    name (a piece's bolts), `details` marks the faces in that material as whole parts (DETAIL). Each object's doubled
    vertices are welded; separate objects stay separate."""
    depsgraph = bpy.context.evaluated_depsgraph_get()
    bm = bmesh.new()
    if details is not None:
        bm.faces.layers.int.new(DETAIL)
    for entry in names:
        name, turn = (entry, 0.0) if isinstance(entry, str) else entry
        obj = bpy.data.objects[name]
        slots = [slot.material for slot in obj.material_slots] or [None]
        remap = []
        for slot_material in slots:
            material = force or slot_material
            if material not in materials:
                materials.append(material)
            remap.append(materials.index(material))
        evaluated = obj.evaluated_get(depsgraph)
        part = bmesh.new()
        part.from_mesh(evaluated.to_mesh())
        evaluated.to_mesh_clear()
        def slot_name(face):
            material = slots[face.material_index] if face.material_index < len(slots) else None
            return material.name if material is not None else None

        if only is not None:
            bmesh.ops.delete(part, geom=[face for face in part.faces if slot_name(face) != only], context='FACES')
        if details is not None:
            layer = part.faces.layers.int.new(DETAIL)
            for face in part.faces:
                face[layer] = int(slot_name(face) == details)
        bmesh.ops.remove_doubles(part, verts=part.verts[:], dist=WELD)
        tidy(part)
        if turn == OBJECT_TURN:
            matrix = obj.matrix_world.to_3x3()
            part.transform(matrix.to_4x4())
            if matrix.determinant() < 0.0:
                bmesh.ops.reverse_faces(part, faces=part.faces[:])
        elif turn:
            bmesh.ops.rotate(part, verts=part.verts[:], cent=(0.0, 0.0, 0.0),
                             matrix=Matrix.Rotation(math.radians(turn), 3, 'Z'))
        for face in part.faces:
            face.material_index = remap[face.material_index] if face.material_index < len(remap) else 0
        append(bm, part)
    return bm


def take_details(bm):
    """Moves the faces marked DETAIL out of bm into a bmesh of their own (None when there are none)."""
    layer = bm.faces.layers.int.get(DETAIL)
    if layer is None or not any(face[layer] for face in bm.faces):
        return None
    details = bm.copy()
    copied = details.faces.layers.int.get(DETAIL)
    bmesh.ops.delete(details, geom=[face for face in details.faces if not face[copied]], context='FACES')
    bmesh.ops.delete(bm, geom=[face for face in bm.faces if face[layer]], context='FACES')
    tidy(details)
    tidy(bm)
    return details


def keep_details(bm, details, transform, keep):
    """Moves `details` by `transform` (4x4), drops each connected part whose centre fails `keep`, and adds the rest
    back to bm."""
    if details is None:
        return
    details.transform(transform)
    left, drop = set(details.faces), []
    while left:
        part = [left.pop()]
        stack = list(part)
        while stack:
            for vert in stack.pop().verts:
                for face in vert.link_faces:
                    if face in left:
                        left.remove(face)
                        part.append(face)
                        stack.append(face)
        verts = {vert for face in part for vert in face.verts}
        if not keep(sum((vert.co for vert in verts), Vector()) / len(verts)):
            drop.extend(part)
    bmesh.ops.delete(details, geom=drop, context='FACES')
    tidy(details)
    append(bm, details)


def owned(centre):
    """Whether a detail centred here belongs to the north-east quarter: inside it, or on its north axis (x = 0)."""
    eps = 1e-4
    return -eps < centre.x < 0.5 - eps and eps < centre.y < 0.5 - eps


def cut_quarter(bm, quadrant):
    """Keeps one quadrant of the mesh and turns it onto the north-east one; details (DETAIL) are kept or dropped
    whole (owned)."""
    details = take_details(bm)
    for normal, keep in (((1.0, 0.0, 0.0), quadrant[0]), ((0.0, 1.0, 0.0), quadrant[1])):
        bmesh.ops.bisect_plane(bm, geom=everything(bm), plane_co=(0.0, 0.0, 0.0), plane_no=normal,
                               clear_inner=keep > 0, clear_outer=keep < 0)
    tidy(bm)
    turn = Matrix.Rotation(math.radians(TO_NORTH_EAST[quadrant]), 3, 'Z')
    bmesh.ops.rotate(bm, verts=bm.verts[:], cent=(0.0, 0.0, 0.0), matrix=turn)
    keep_details(bm, details, turn.to_4x4(), owned)
    return bm


def shifted_quarter(bm, side):
    """Keeps the west half of a straight piece on one side of its run (north for side 1, south for -1), slides it
    half a tile east and turns it as that side's east quarter, so the piece's west end (a glass post) stands at the
    tile's middle and its middle at the tile's edge."""
    details = take_details(bm)
    for normal, keep in (((1.0, 0.0, 0.0), -1), ((0.0, 1.0, 0.0), side)):
        bmesh.ops.bisect_plane(bm, geom=everything(bm), plane_co=(0.0, 0.0, 0.0), plane_no=normal,
                               clear_inner=keep > 0, clear_outer=keep < 0)
    tidy(bm)
    bmesh.ops.translate(bm, verts=bm.verts[:], vec=(0.5, 0.0, 0.0))
    turn = Matrix.Rotation(math.radians(TO_NORTH_EAST[(1, side)]), 3, 'Z')
    bmesh.ops.rotate(bm, verts=bm.verts[:], cent=(0.0, 0.0, 0.0), matrix=turn)
    keep_details(bm, details, turn.to_4x4() @ Matrix.Translation((0.5, 0.0, 0.0)), owned)
    return bm


def mitre(edge_e, edge_n):
    """The inside corner from an east and a north edge quarter, each kept on its own side of the diagonal.
    Straight pieces are symmetric across their run, so the cuts meet exactly; the halves stay unwelded so
    the fold keeps a hard edge. A detail stays whole on its piece's side of the diagonal."""
    diagonal = Vector((-1.0, 1.0, 0.0)).normalized()  # positive side is y > x
    details_e, details_n = take_details(edge_e), take_details(edge_n)
    bmesh.ops.bisect_plane(edge_e, geom=everything(edge_e), plane_co=(0.0, 0.0, 0.0), plane_no=diagonal,
                           clear_outer=True)
    bmesh.ops.bisect_plane(edge_n, geom=everything(edge_n), plane_co=(0.0, 0.0, 0.0), plane_no=diagonal,
                           clear_inner=True)
    tidy(edge_e)
    tidy(edge_n)
    keep_details(edge_e, details_e, Matrix.Identity(4), lambda centre: centre.y <= centre.x)
    keep_details(edge_n, details_n, Matrix.Identity(4), lambda centre: centre.y > centre.x)
    append(edge_e, edge_n)
    return edge_e


def fill_quarter(source, materials):
    """A flat top quad over the whole quadrant, at the cap height, coloured like the source's top."""
    data = source.data
    top = max(v.co.z for v in data.vertices)
    uv_layer = data.uv_layers.active
    tops = [p for p in data.polygons if p.normal.z > 0.99 and abs(p.center.z - top) < 1e-3]
    face = min(tops, key=lambda p: p.center.xy.length)
    uv = uv_layer.data[face.loop_indices[0]].uv.copy() if uv_layer else None
    material = source.material_slots[face.material_index].material

    bm = bmesh.new()
    verts = [bm.verts.new((x, y, top)) for x, y in ((0.0, 0.0), (0.5, 0.0), (0.5, 0.5), (0.0, 0.5))]
    quad = bm.faces.new(verts)
    if material not in materials:
        materials.append(material)
    quad.material_index = materials.index(material)
    quad.smooth = face.use_smooth
    if uv is not None:
        layer = bm.loops.layers.uv.new(uv_layer.name)
        for loop in quad.loops:
            loop[layer].uv = uv
    return bm


def sill_quarter(source, materials):
    """The window frame's sill over the whole quadrant: the frame's upward face nearest the tile's middle."""
    data = source.data
    ups = [p for p in data.polygons if p.normal.z > 0.99 and source.material_slots[p.material_index].name == FRAME_MATERIAL]
    face = min(ups, key=lambda p: p.center.xy.length)
    height = face.center.z
    bm = bmesh.new()
    quad = bm.faces.new([bm.verts.new((x, y, height)) for x, y in ((0.0, 0.0), (0.5, 0.0), (0.5, 0.5), (0.0, 0.5))])
    quad.material_index = materials.index(bpy.data.materials[FRAME_MATERIAL])
    quad.smooth = face.use_smooth
    uv_layer = data.uv_layers.active
    layer = bm.loops.layers.uv.new(uv_layer.name)
    for loop in quad.loops:
        loop[layer].uv = uv_layer.data[face.loop_indices[0]].uv
    return bm


def closed_end(post, side):
    """A flat face over the open end of a post quarter (its frame bmesh) at the tile's 'E' or 'N' edge, as wide and as
    tall as the frame, in the colour of the post's face. It stands GLASS_END_CLEARANCE out, since the grille's beams end
    exactly at the tile's edge, with a rim back to the frame."""
    across = 1 if side == 'E' else 0
    width = max(v.co[across] for v in post.verts)
    top = max(v.co.z for v in post.verts)
    source = post.loops.layers.uv.active
    face = max((f for f in post.faces if f.normal[across] > 0.99 and max(v.co[across] for v in f.verts) > width - WELD),
               key=lambda f: f.calc_area())
    colour = face.loops[0][source].uv.copy()
    out = 0.5 + GLASS_END_CLEARANCE
    # (along the run, across it, height), turned outwards for the east side.
    rings = [[(out, 0.0, 0.0), (out, width, 0.0), (out, width, top), (out, 0.0, top)],
             [(out, width, 0.0), (0.5, width, 0.0), (0.5, width, top), (out, width, top)],
             [(out, 0.0, top), (out, width, top), (0.5, width, top), (0.5, 0.0, top)]]
    bm = bmesh.new()
    layer = bm.loops.layers.uv.new(source.name)
    for ring in rings:
        points = ring if side == 'E' else [(across_run, along, z) for along, across_run, z in reversed(ring)]
        quad = bm.faces.new([bm.verts.new(point) for point in points])
        quad.smooth = False
        for loop in quad.loops:
            loop[layer].uv = colour
    return bm


def door_caps(spec):
    """{quarter name: frame bmesh} for the end piece a kit has of its own at a door. The export cuts these again from the
    whole piece, so an edit to it needs no new split."""
    material = bpy.data.materials.get(FRAME_MATERIAL)
    return {name: cut_quarter(merged(spec['door_cap']['frame'], [material], material), quadrant)
            for name, quadrant in (('Q_DoorCapE', (1, 1)), ('Q_DoorCapN', (1, -1)))}


def corner_45(edge_e, outer):
    """An east edge quarter bent into a corner with one 45 degree face (owner, 2026-12-24), ribs included: across the whole
    quarter for an outside corner, and between the two arms' faces for an inside one."""
    if not outer:
        bmesh.ops.bisect_plane(edge_e, geom=everything(edge_e), plane_co=(0.25, 0.0, 0.0), plane_no=(1.0, 0.0, 0.0))
    for vert in edge_e.verts:
        t, depth, z = vert.co.x * 2.0, vert.co.y, vert.co.z
        if outer:
            vert.co = (t * depth, (1.0 - t) * depth, z)
        elif depth < WELD:  # the wall's middle runs down one arm and up the other
            vert.co = (max(t - 0.5, 0.0), max(0.5 - t, 0.0), z)
        else:
            vert.co = Vector((depth, 0.5, z)).lerp(Vector((0.5, depth, z)), t)
    bmesh.ops.remove_doubles(edge_e, verts=edge_e.verts[:], dist=WELD)
    tidy(edge_e)
    edge_e.normal_update()
    return edge_e


def panelling_depth(edge_e):
    """How far an east edge quarter's panelling stands from the wall's middle, measured around half height."""
    top = max(v.co.z for v in edge_e.verts)
    return max(v.co.y for v in edge_e.verts if 0.35 * top < v.co.z < 0.65 * top)


def close_cap(bm, along):
    """Closes the two holes of a wall end that the inside wall's lip covers and the outside's flatter one leaves in view:
    the back of the end's lip, and the ledge under it where the post stands proud. `along` is the axis the wall runs on."""
    ledge = max(v.co.z for v in bm.verts if v.co[along] < 0.45)
    back = min(v.co[along] for v in bm.verts if v.co.z > ledge + 0.01)
    rim = {v for e in bm.edges if len(e.link_faces) == 1 for v in e.verts}
    uv = bm.loops.layers.uv.active
    behind = Vector((0.0, 0.0, 0.0))
    behind[along] = -1.0
    holes = [([v for v in rim if abs(v.co.z - ledge) < WELD and v.co[along] < back + WELD], Vector((0.0, 0.0, 1.0))),
             ([v for v in rim if abs(v.co[along] - back) < WELD and v.co.z > ledge - WELD], behind)]
    for verts, normal in holes:
        middle = sum((v.co for v in verts), Vector()) / len(verts)
        across = normal.orthogonal().normalized()
        up = normal.cross(across)
        around = sorted(verts, key=lambda v: math.atan2((v.co - middle).dot(up), (v.co - middle).dot(across)))
        beside = verts[0].link_loops[0]
        face = bm.faces.new([bm.verts.new(v.co) for v in around])
        face.material_index = beside.face.material_index
        for loop in face.loops:
            loop[uv].uv = beside[uv].uv
        face.normal_update()


def outside_quarters(spec):
    """{quarter name: frame bmesh} for the side of a kit that faces out of a shuttle, all from one straight piece: the
    corners are bent from it (corner_45). Cut by the export only, like door_caps."""
    material = bpy.data.materials.get(FRAME_MATERIAL)

    def edge(quadrant):
        return cut_quarter(merged([spec['outside']['edge']], [material], material), quadrant)

    quarters = {'Q_EdgeE': edge((1, 1)), 'Q_EdgeN': edge((1, -1)), 'Q_Inner': corner_45(edge((1, 1)), False),
                'Q_Outer': corner_45(edge((1, 1)), True)}
    # How much further out the wall's panelling stands than inside, clear of the lip above it and the foot below.
    usual = cut_quarter(merged(spec['edge']['frame'], [material], material), (1, 1))
    inside, outside = panelling_depth(usual), panelling_depth(quarters['Q_EdgeE'])
    usual.free()
    for name, quadrant, axis in (('Q_CapE', (1, 1), 1), ('Q_CapN', (1, -1), 0)):
        quarters[name] = cut_quarter(merged(spec['cap']['frame'], [material], material), quadrant)
        reach = max(v.co[axis] for v in quarters[name].verts)
        for vert in quarters[name].verts:
            depth = vert.co[axis]
            if depth > inside:  # the lip and foot keep their reach, so they don't stand further into the next tile
                vert.co[axis] = outside + (depth - inside) * (reach - outside) / (reach - inside)
            elif depth > WELD:  # the middle stays, so the two halves meet
                vert.co[axis] += outside - inside
        close_cap(quarters[name], 1 - axis)
    return {name + '_Outside': frame for name, frame in quarters.items()}


def source_names(spec):
    """Every object a kit is cut from."""
    names = set()
    for piece in list(spec.values()) + list(spec.get('whole', {}).values()):
        if isinstance(piece, dict):
            for entry in list(piece.get('frame', ())) + list(piece.get('pane', ())):
                names.add(entry if isinstance(entry, str) else entry[0])
    if 'fill' in spec:
        names.add(spec['fill'])
    for style in spec.get('panels', {}).values():
        names.update(style.values())
    names.update(source for source, _ in spec.get('tiles', {}).values())
    return names


def standing_kits():
    """{kit: {mesh name: mesh}} for the kits with a source piece missing: they can't be cut, so what the file holds
    stands."""
    standing = {}
    for kit_name, spec in KITS.items():
        missing = sorted(name for name in source_names(spec) if name not in bpy.data.objects)
        if not missing:
            continue
        prefixes = [f'{PREFIX}{kit_name}_'] + ([f'{PREFIX}{spec["grille"]}_Tile_'] if 'tiles' in spec else [])
        meshes = {m.name: m for m in bpy.data.meshes if any(m.name.startswith(p) for p in prefixes)
                  and m.name.rpartition('.')[2].isdigit() is False}
        if not meshes:
            raise RuntimeError(f'{kit_name}: source pieces missing ({", ".join(missing)}) and no cut meshes to keep')
        standing[kit_name] = meshes
    return standing


def quarters_of(kit_name, meshes):
    """The quarters a kit has among `meshes`: a frame, a pane or both."""
    start = f'{PREFIX}{kit_name}_'
    names = {name[len(start):] for name in meshes if name.startswith(start + 'Q_')}
    return {name[:-len('_Pane')] if name.endswith('_Pane') else name for name in names}


def build_kit(spec, only=None):
    """{quarter name: (frame bmesh, pane bmesh or None)} and the frame and pane material lists, for the pieces the
    spec has; `only` cuts just the frame faces in that material (see merged)."""
    frame_material = bpy.data.materials.get(FRAME_MATERIAL)
    frame_materials = [frame_material] if frame_material else []
    pane_material = bpy.data.materials.get(spec.get('pane_material', ''))
    pane_materials = [pane_material] if pane_material else []
    glass = spec.get('one_mesh')  # frame and pane in one mesh: the pane is the faces in this material
    if glass:
        only = FRAME_MATERIAL

    def frame_of(piece):
        return merged(piece['frame'], frame_materials, frame_material, only, spec.get('details'))

    def quarter(piece, quadrant):
        frame = cut_quarter(frame_of(piece), quadrant)
        pane = None
        if piece.get('pane'):
            pane = cut_quarter(merged(piece['pane'], pane_materials, pane_material), quadrant)
        elif glass:
            pane = cut_quarter(merged(piece['frame'], pane_materials, pane_material, glass), quadrant)
        return frame, pane

    def mitred(east, north):
        pane = mitre(east[1], north[1]) if east[1] and north[1] else None
        return mitre(east[0], north[0]), pane

    edge, post = spec.get('edge'), spec.get('post')
    quarters = {}
    if 'outer' in spec:
        quarters['Q_Outer'] = quarter(spec['outer'], spec['outer']['quadrant'])
    if edge:
        quarters['Q_EdgeE'] = quarter(edge, (1, 1))
        quarters['Q_EdgeN'] = quarter(edge, (1, -1))
    for kind, prefix in (('post', 'Q_Post'), ('end', 'Q_End'), ('cap', 'Q_Cap')):
        if kind in spec:
            quarters[prefix + 'E'] = quarter(spec[kind], (1, 1))
            quarters[prefix + 'N'] = quarter(spec[kind], (1, -1))
    if 'stop' in spec:
        stop = spec['stop']
        for name, side in (('Q_StopE', 1), ('Q_StopN', -1)):
            frame = shifted_quarter(frame_of(stop), side)
            pane = shifted_quarter(merged(stop['pane'], pane_materials, pane_material), side) if stop.get('pane') else None
            quarters[name] = (frame, pane)
    if 'inner' in spec:
        quarters['Q_Inner'] = quarter(spec['inner'], spec['inner']['quadrant'])
    elif edge:
        quarters['Q_Inner'] = mitred(quarter(edge, (1, 1)), quarter(edge, (1, -1)))
        if post:
            quarters['Q_Inner_PostE'] = mitred(quarter(post, (1, 1)), quarter(edge, (1, -1)))
            quarters['Q_Inner_PostN'] = mitred(quarter(edge, (1, 1)), quarter(post, (1, -1)))
            quarters['Q_Inner_PostNE'] = mitred(quarter(post, (1, 1)), quarter(post, (1, -1)))
    if spec.get('closed_end'):
        for side in 'EN':
            quarters['Q_Cap' + side] = (closed_end(quarters['Q_Post' + side][0], side), None)
    if 'door_cap' in spec:
        for name, frame in door_caps(spec).items():
            quarters[name] = (frame, None)
    if 'fill' in spec:
        fill = bpy.data.objects[spec['fill']]
        if glass:
            quarters['Q_Fill'] = (sill_quarter(fill, frame_materials), fill_quarter(fill, pane_materials))
        else:
            quarters['Q_Fill'] = (fill_quarter(fill, frame_materials), None)
    return quarters, frame_materials, pane_materials


PIECES = ('outer', 'edge', 'post', 'end', 'stop', 'cap', 'inner', 'fill')


def build_like(spec, base):
    """{quarter name: (frame bmesh, pane bmesh or None)} for a kit made from another (spec['like']): `base` holds that
    kit's current {quarter: (frame mesh, pane mesh or None)}, hand edits included. Each quarter is its base plus the
    faces in spec['add'] cut the same way from this kit's pieces; spec['whole'] pieces replace their quarters."""
    extras, _, _ = build_kit(dict({k: v for k, v in spec.items() if k in PIECES}, details=spec['add']), only=spec['add'])
    whole, _, _ = build_kit(spec.get('whole', {}))
    quarters = {}
    for quarter, (frame_mesh, pane_mesh) in base.items():
        if quarter in whole:
            frame = whole.pop(quarter)[0]
        else:
            frame = bmesh.new()
            frame.from_mesh(frame_mesh)
            if quarter in extras:
                append(frame, extras.pop(quarter)[0])
        for face in frame.faces:
            face.material_index = 0
        pane = None
        if pane_mesh is not None:
            pane = bmesh.new()
            pane.from_mesh(pane_mesh)
        quarters[quarter] = (frame, pane)
    for leftover in list(extras.values()) + list(whole.values()):
        for bm in leftover:
            if bm is not None:
                bm.free()
    return quarters


def tile_piece(source, turn):
    """A whole-tile frame (the grille) as a bmesh, and its corners' normals: the artist's piece exactly as modelled
    (modifiers applied, nothing welded, its custom normals kept), at its object's height (the pieces are laid out side by
    side, so only their height counts), turned `turn` degrees about Z. Every face takes the frame material (index 0). No
    floor: the grille is a piece of its own, and alone it stands on the plating."""
    obj = bpy.data.objects[source]
    mesh = bpy.data.meshes.new_from_object(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    turned = Matrix.Rotation(math.radians(turn), 3, 'Z')
    normals = [turned @ Vector(normal.vector) for normal in mesh.corner_normals]
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bpy.data.meshes.remove(mesh)
    bm.transform(Matrix.Translation((0.0, 0.0, obj.location.z)) @ turned.to_4x4())
    for face in bm.faces:
        face.material_index = 0
    return bm, normals


def floor_piece():
    """The glass panel's floor across the whole tile (GRILLE_FLOOR) as a bmesh, and its corners' normals."""
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new('UVMap')
    corners = [(-0.5, -0.5), (0.5, -0.5), (0.5, 0.5), (-0.5, 0.5)]
    floor = bm.faces.new([bm.verts.new((x, y, GRILLE_FLOOR)) for x, y in corners])
    floor.smooth = False
    floor.material_index = 0
    for loop in floor.loops:
        loop[uv].uv = FLOOR_UV
    return bm, [Vector((0.0, 0.0, 1.0))] * len(corners)


def tile_frame(arms, east_west):
    """The whole-tile piece a tile joined on `arms` (sides, 'NESW') draws, and its clockwise quarter turns, as
    DualGridWallMeshes.TileFrameOf picks them. A run's end or a lone wall draws the straight piece, along its run or
    its facing."""
    for piece in ('X', 'T', 'L', 'I'):
        for turns in range(4):
            if {SIDES[(SIDES.index(side) + turns) % 4] for side in TILE_ARMS[piece]} == set(arms):
                return piece, turns
    along = next(iter(arms)) if arms else ('E' if east_west else 'N')
    return 'I', 0 if along in 'EW' else 1


def lip_height(mesh):
    """The top and the lip's underside (the highest height below the top), or None for the lip when the piece is
    only a top."""
    heights = [v.co.z for v in mesh.vertices]
    top = max(heights)
    below = [z for z in heights if z < top - 0.05]
    return top, (max(below) if below else None)


def face_offset(straight):
    """How far a straight quarter's face stands off the wall's middle, just under its lip (Wall I: 0.164 m)."""
    _, lip = lip_height(straight)
    return min(v.co.y for v in straight.vertices if abs(v.co.z - lip) < 0.002 and v.co.y > 0.002)


def hull_2d(points):
    """Convex hull, counter-clockwise from above (Andrew's monotone chain)."""
    points = sorted({(round(p.x, 5), round(p.y, 5)) for p in points})
    if len(points) < 3:
        return [Vector(p) for p in points]

    def cross(o, a, b):
        return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])

    lower, upper = [], []
    for p in points:
        while len(lower) >= 2 and cross(lower[-2], lower[-1], p) <= 1e-9:
            lower.pop()
        lower.append(p)
    for p in reversed(points):
        while len(upper) >= 2 and cross(upper[-2], upper[-1], p) <= 1e-9:
            upper.pop()
        upper.append(p)
    return [Vector(p) for p in lower[:-1] + upper[:-1]]


def clip_2d(polygon, along_y, value, above):
    """The part of a convex polygon where y (else x) is at or above `value` when `above`, else at or below it."""
    def side(p):
        return ((p.y if along_y else p.x) - value) * (1.0 if above else -1.0)

    clipped = []
    for i, current in enumerate(polygon):
        following = polygon[(i + 1) % len(polygon)]
        sc, sf = side(current), side(following)
        if sc >= -1e-6:
            clipped.append(current)
        if (sc >= -1e-6) != (sf >= -1e-6):
            clipped.append(current.lerp(following, sc / (sc - sf)))
    unique = []
    for p in clipped:
        if not unique or (p - unique[-1]).length > 1e-5:
            unique.append(p)
    if len(unique) > 1 and (unique[0] - unique[-1]).length <= 1e-5:
        unique.pop()
    return unique


def lipless(steel, quarter, face):
    """The glass panel's glass for `quarter`: the steel quarter cut just under its lip, the faces below raised to the
    top and closed by a flat lid, so the plinth and the face fixtures mount on stay. A cap's lid leaves out the wall's
    own top under it, so the glass isn't doubled there, and its end face stands GLASS_END_CLEARANCE past the tile's
    edge. A piece that is only a top (the filled corner) stays as it is."""
    bm = bmesh.new()
    bm.from_mesh(steel)
    for f in bm.faces:
        f.material_index = 0
    top, lip = lip_height(steel)
    if lip is None:
        return bm
    eps = 0.002
    uv_layer = bm.loops.layers.uv.active
    colour = None
    if uv_layer is not None and bm.faces:
        colour = next(iter(bm.faces)).loops[0][uv_layer].uv.copy()
    # The old top's corners on the wall's middle lines stay corners of the new top.
    corners = [v.co.xy.copy() for v in bm.verts if v.co.z > top - eps
               and min(abs(v.co.x), abs(v.co.x - 0.5)) < eps and min(abs(v.co.y), abs(v.co.y - 0.5)) < eps]
    cut = lip - 0.001
    bmesh.ops.bisect_plane(bm, geom=everything(bm), plane_co=(0.0, 0.0, cut), plane_no=(0.0, 0.0, 1.0),
                           clear_outer=True)
    tidy(bm)
    cap = quarter in ('Q_CapE', 'Q_CapN')
    east = quarter == 'Q_CapE'
    for v in bm.verts:
        if abs(v.co.z - cut) < 1e-5:
            v.co.z = top
        if cap and east and v.co.x > 0.5 - eps:
            v.co.x = 0.5 + GLASS_END_CLEARANCE
        elif cap and not east and v.co.y > 0.5 - eps:
            v.co.y = 0.5 + GLASS_END_CLEARANCE
    outline = []
    for edge in bm.edges:
        if len(edge.link_faces) == 1 and all(abs(v.co.z - top) < 1e-5 for v in edge.verts):
            outline.extend(v.co.xy.copy() for v in edge.verts)
    if cap:
        # A cap's top reaches the wall's middle beside its end face, but the wall's own top lies under part of it: keep
        # what stands out past the wall's face, and what reaches past the tile's edge.
        outline += [Vector((p.x, 0.0)) if east else Vector((0.0, p.y)) for p in list(outline)]
        hull = hull_2d(outline)
        lids = [clip_2d(hull, east, face, True), clip_2d(clip_2d(hull, east, face, False), not east, 0.5, True)]
    else:
        lids = [hull_2d(outline + corners)]
    for polygon in lids:
        area = sum(p.x * q.y - q.x * p.y for p, q in zip(polygon, polygon[1:] + polygon[:1])) / 2.0
        if len(polygon) < 3 or abs(area) < 1e-6:
            continue
        if area < 0.0:
            polygon = list(reversed(polygon))
        lid = bm.faces.new([bm.verts.new((p.x, p.y, top)) for p in polygon])
        lid.smooth = False
        lid.material_index = 0
        for edge in lid.edges:
            edge.smooth = False
        if colour is not None:
            for loop in lid.loops:
                loop[uv_layer].uv = colour
    return bm


def panel_piece(name, turn_degrees, materials, shift=None):
    """A classic panel in the walls' frame, turned by `turn_degrees` about Z (counter-clockwise from above), cut to
    the north-east quadrant. The source is Y-up with the classic north toward -Y: its object rotation and a half turn
    bring it to +Y north, where an I panel covers the west face. `shift` 'x' or 'y' takes the half before the tile's
    middle along that axis instead and slides it half a tile on, as the stop quarters are."""
    bm = merged([name], materials)
    obj = bpy.data.objects[name]
    bm.transform(Matrix.Rotation(math.radians(180.0 + turn_degrees), 4, 'Z') @ obj.rotation_euler.to_matrix().to_4x4())
    if shift is None:
        bm = cut_quarter(bm, (1, 1))
    else:
        keep = (-1, 1) if shift == 'x' else (1, -1)
        for normal, side in (((1.0, 0.0, 0.0), keep[0]), ((0.0, 1.0, 0.0), keep[1])):
            bmesh.ops.bisect_plane(bm, geom=everything(bm), plane_co=(0.0, 0.0, 0.0), plane_no=normal,
                                   clear_inner=side > 0, clear_outer=side < 0)
        tidy(bm)
        bmesh.ops.translate(bm, verts=bm.verts[:], vec=(0.5, 0.0, 0.0) if shift == 'x' else (0.0, 0.5, 0.0))
    # The classic panels are a few millimetres wider than a tile; one stopping past the tile's edge overlaps its
    # neighbour's, so the overhang is pressed back onto the edge (owner, 2026-12-02, on the steel face in V8).
    for vert in bm.verts:
        vert.co.x = min(vert.co.x, 0.5)
        vert.co.y = min(vert.co.y, 0.5)
        if shift == 'x':
            vert.co.x = max(vert.co.x, 0.0)
        elif shift == 'y':
            vert.co.y = max(vert.co.y, 0.0)
    return bm


def diagonal_half(bm, keep_above):
    """Keeps the part of a quarter's panel on one side of the diagonal: y >= x (above) or y <= x."""
    diagonal = Vector((-1.0, 1.0, 0.0)).normalized()  # positive side is y > x
    bmesh.ops.bisect_plane(bm, geom=everything(bm), plane_co=(0.0, 0.0, 0.0), plane_no=diagonal,
                           clear_inner=keep_above, clear_outer=not keep_above)
    tidy(bm)
    return bm


def build_panels(spec):
    """{(style, quarter, 'N' or 'E'): bmesh}: the half of each quarter's panel that faces its north or east side.
    Glass corners that meet steel (Q_Inner_Post*) take Q_Inner's panel, a quarter without its own takes the
    straight face's (the game falls back the same way)."""
    materials = []
    parts = {}
    for style, src in spec.get('panels', {}).items():
        parts[(style, 'Q_EdgeE', 'N')] = panel_piece(src['face'], -90.0, materials)
        parts[(style, 'Q_EdgeN', 'E')] = panel_piece(src['face'], 180.0, materials)
        if 'post_north' in src:
            parts[(style, 'Q_PostE', 'N')] = panel_piece(src['post_north'], -90.0, materials)
            parts[(style, 'Q_PostN', 'E')] = panel_piece(src['post_south'], 180.0, materials)
            # The glass stopping at the tile's middle: the panel with its post at the far end, shifted like the frame.
            parts[(style, 'Q_StopE', 'N')] = panel_piece(src['post_south'], -90.0, materials, shift='x')
            parts[(style, 'Q_StopN', 'E')] = panel_piece(src['post_north'], 180.0, materials, shift='y')
        if 'end_face' in src:
            parts[(style, 'Q_EndE', 'N')] = panel_piece(src['end_face'], -90.0, materials)
            parts[(style, 'Q_EndN', 'E')] = panel_piece(src['end_face'], 180.0, materials)
        if 'outer' in src:
            # Turned so the corner it wraps is the north-east one; its north face lies above the diagonal.
            parts[(style, 'Q_Outer', 'N')] = diagonal_half(panel_piece(src['outer'], 180.0, materials), True)
            parts[(style, 'Q_Outer', 'E')] = diagonal_half(panel_piece(src['outer'], 180.0, materials), False)
        if 'inner' in src:
            # Already in the north-east inside corner; the east arm's north face lies below the diagonal.
            parts[(style, 'Q_Inner', 'N')] = diagonal_half(panel_piece(src['inner'], 0.0, materials), False)
            parts[(style, 'Q_Inner', 'E')] = diagonal_half(panel_piece(src['inner'], 0.0, materials), True)
    return parts, materials


def panel_name(kit_name, style, quarter, part):
    return f'{PREFIX}{kit_name}_Panel{style}_{quarter}_{part}'


def panel_for(meshes, kit_name, style, quarter, part):
    """The panel mesh a quarter shows, falling back as the game does."""
    for candidate in (quarter, 'Q_Inner' if quarter.startswith('Q_Inner') else None,
                      {'Q_PostE': 'Q_EdgeE', 'Q_EndE': 'Q_EdgeE', 'Q_StopE': 'Q_EdgeE', 'Q_PostN': 'Q_EdgeN',
                       'Q_EndN': 'Q_EdgeN', 'Q_StopN': 'Q_EdgeN'}.get(quarter)):
        if candidate and panel_name(kit_name, style, candidate, part) in meshes:
            return meshes[panel_name(kit_name, style, candidate, part)]
    return None


def finish_mesh(bm, name, materials, normals=None):
    """The bmesh as a mesh; `normals` (one per face corner, in order) become its custom normals, else they are dropped
    unless KEEP_CUSTOM_NORMALS."""
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    if normals is not None:
        mesh.normals_split_custom_set([tuple(normal) for normal in normals])
    elif not KEEP_CUSTOM_NORMALS and 'custom_normal' in mesh.attributes:
        mesh.attributes.remove(mesh.attributes['custom_normal'])
    if DETAIL in mesh.attributes:
        mesh.attributes.remove(mesh.attributes[DETAIL])
    for material in materials:
        mesh.materials.append(material)
    return mesh


def fingerprint(mesh, uvs=True):
    """What a quarter looks like: its faces' corners and their UVs, sharp edges, smoothing and custom
    normals. Loose edges and vertices don't render, and neither does a point partway along a straight edge,
    so they don't count. Without uvs, the stamp from before UVs counted."""
    layer = mesh.uv_layers.active if uvs else None

    def point(i):
        co = mesh.vertices[i].co
        return round(co.x, 4), round(co.y, 4), round(co.z, 4)

    def uv(loop):
        if layer is None:
            return None
        u = layer.data[loop].uv
        return round(u.x, 4), round(u.y, 4)

    def corners(polygon):
        ring = list(polygon.vertices)
        loops = list(polygon.loop_indices)
        kept = []
        for k, i in enumerate(ring):
            before = mesh.vertices[i].co - mesh.vertices[ring[k - 1]].co
            after = mesh.vertices[ring[(k + 1) % len(ring)]].co - mesh.vertices[i].co
            if before.length > WELD and after.length > WELD and before.normalized().cross(after.normalized()).length > 1e-4:
                kept.append((point(i), uv(loops[k])) if uvs else point(i))
        return tuple(sorted(kept))

    faces = sorted(corners(p) for p in mesh.polygons)
    sharp = sorted(tuple(sorted((point(e.vertices[0]), point(e.vertices[1])))) for e in mesh.edges if e.use_edge_sharp)
    smooth = sum(p.use_smooth for p in mesh.polygons)
    return hashlib.md5(repr((faces, sharp, smooth, mesh.has_custom_normals)).encode()).hexdigest()


def old_fingerprint(mesh):
    """The stamp of the previous version, which only tracked vertex positions."""
    points = sorted((round(v.co.x, 4), round(v.co.y, 4), round(v.co.z, 4)) for v in mesh.vertices)
    return hashlib.md5(repr((points, len(mesh.polygons))).encode()).hexdigest()


def hand_edited(fresh):
    """Names of quarter meshes changed by hand since this script made them. A mesh the cut now gives
    exactly is not kept: the script has caught up with the edit."""
    kept = set()
    for name, new in fresh.items():
        mesh = bpy.data.meshes.get(name)
        if mesh is None or fingerprint(mesh) == fingerprint(new):
            continue
        if mesh.get('dg_hand_edited'):
            kept.add(name)
        elif 'dg_cut' in mesh:
            stamp = mesh['dg_cut']
            if stamp == fingerprint(mesh):
                continue
            # A stamp from before UVs counted matches the shape alone. Such a mesh has its cut shape, so only
            # its UVs can have been edited, which shows against a fresh cut of the same shape.
            if stamp != fingerprint(mesh, uvs=False) or fingerprint(mesh, uvs=False) == fingerprint(new, uvs=False):
                kept.add(name)
        elif 'dg_fingerprint' in mesh and mesh['dg_fingerprint'] != old_fingerprint(mesh):
            kept.add(name)
    return kept


def clear_previous(keep):
    for name in (KIT_COLLECTION, PREVIEW_COLLECTION, PANES_COLLECTION, PANELS_COLLECTION, SHOWCASE_COLLECTION,
                 PREVIEW_PANELS_COLLECTION, LABELS_COLLECTION):
        coll = bpy.data.collections.get(name)
        if coll is None:
            continue
        for obj in list(coll.objects):
            bpy.data.objects.remove(obj)
        bpy.data.collections.remove(coll)
    for mesh in list(bpy.data.meshes):
        if mesh.users == 0 and (mesh.name.startswith(SHOW) or (mesh.name.startswith(PREFIX) and mesh.name not in keep)):
            bpy.data.meshes.remove(mesh)
    for curve in list(bpy.data.curves):
        if curve.name.startswith(SHOW) and curve.users == 0:
            bpy.data.curves.remove(curve)


def install(fresh, kept):
    """Puts each fresh mesh under its final name, unless the existing one was edited by hand."""
    meshes = {}
    for name, new in fresh.items():
        old = bpy.data.meshes.get(name)
        if name in kept:
            old['dg_hand_edited'] = True
            meshes[name] = old
            bpy.data.meshes.remove(new)
            continue
        if old is not None:
            old.user_remap(new)
            bpy.data.meshes.remove(old)
        new.name = name
        new['dg_cut'] = fingerprint(new)
        meshes[name] = new
    return meshes


def new_collection(name):
    coll = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(coll)
    return coll


def place(meshes, name, pane_name, label, location, turn, coll, pane_coll):
    # A quarter without a frame (the glass panel's are glass only) is its pane.
    if name not in meshes:
        name, pane_name, coll = pane_name, None, pane_coll
    obj = bpy.data.objects.new(label, meshes[name])
    obj.location = location
    obj.rotation_euler = (0.0, 0.0, turn)
    coll.objects.link(obj)
    if pane_name is not None and pane_name in meshes:
        pane = bpy.data.objects.new(label + ' Pane', meshes[pane_name])
        pane.parent = obj
        pane_coll.objects.link(pane)
    return obj


def meaning(tile, around):
    """What a corner's quarter means, as DualGridQuarterPicker.Pick reads it. `around` holds the kit name, DOOR or
    None north, east, diagonal, west and south, in the quarter's frame. An airlock counts as a wall of another kind.
    Q_EndE / Q_EndN are a run that stops at the quarter's east / north side; shape_of picks the pieces."""
    north, east, diagonal, west, south = (around[k] for k in 'nedws')
    if not north and not east:
        if west and not south:
            return 'Q_EndE'
        if south and not west:
            return 'Q_EndN'
        return 'Q_Outer'
    post_n = north is not None and north != tile
    post_e = east is not None and east != tile
    if not east:
        return 'Q_PostN' if post_n else 'Q_EdgeN'
    if not north:
        return 'Q_PostE' if post_e else 'Q_EdgeE'
    if diagonal:
        return 'Q_Fill'
    return 'Q_Inner' + ('_PostNE' if post_n and post_e else '_PostN' if post_n else '_PostE' if post_e else '')


def lone_meaning(east_west, corner):
    """A wall with no side neighbour is a short straight wall closed at both ends, along its facing (owner,
    2026-12-02): every corner is the end of a run, at its east side where that lies on the axis, else at its north
    side (DualGridQuarterPicker.LoneEnd)."""
    return 'Q_EndE' if (corner % 2 == 0) == east_west else 'Q_EndN'


def local_sides(corner):
    """The tile sides a corner calls north, east, south and west."""
    return tuple(SIDES[(corner + k) % 4] for k in range(4))


FALLBACK = {'Q_EndE': 'Q_Outer', 'Q_EndN': 'Q_Outer', 'Q_PostE': 'Q_EdgeE', 'Q_PostN': 'Q_EdgeN',
            'Q_StopE': 'Q_EdgeE', 'Q_StopN': 'Q_EdgeN', 'Q_Inner_PostE': 'Q_Inner', 'Q_Inner_PostN': 'Q_Inner',
            'Q_Inner_PostNE': 'Q_Inner'}


def shape_of(available, tile, arounds, lone, east_west):
    """Each corner's (quarter, cap east, cap north), as the game draws them (DualGridWallMeshes.ShapeOf). The side
    facing an airlock is capped with Wall End. A run's free end is capped too, in both kits alike (owner, 2026-12-02).
    Glass pads the half tile at a straight run's end, free or at an airlock (owner, 2026-12-03): that half is solid steel
    under the cap (Q_End), and the glass before it stops at the tile's middle on a post (Q_Stop). A glass end with steel or
    nothing behind it, like a lone glass wall, draws its posts with the cap instead; glass meeting steel stops at a
    post with no cap. Steel has no posts, so its free end is its straight piece with the cap."""
    picks = [lone_meaning(east_west, c) if lone else meaning(tile, arounds[c]) for c in range(4)]
    connected, posts, doors, ends = set(), set(), set(), set()
    for c in range(4):
        n_side, e_side = local_sides(c)[:2]
        for side, key in ((n_side, 'n'), (e_side, 'e')):
            neighbour = arounds[c][key]
            if neighbour is not None:
                connected.add(side)
                if neighbour != tile:
                    posts.add(side)
                # A see-through neighbour would show this wall's open end: it caps itself there as at an airlock.
                thinner = neighbour in CLEAR_KITS or (tile in THICK_KITS and neighbour not in THICK_KITS)
                if neighbour == DOOR or (thinner and tile not in CLEAR_KITS and 'Q_CapE' in available):
                    doors.add(side)
        if picks[c] in ('Q_EndE', 'Q_EndN'):
            ends.add(e_side if picks[c] == 'Q_EndE' else n_side)
    ends |= doors

    caps = 'Q_CapE' in available
    padded = caps and {'Q_StopE', 'Q_EndE', 'Q_PostE'} <= available
    cap_free_ends = caps and ('Q_PostE' in available or 'Q_EndE' not in available)
    shape = []
    for c, picked in enumerate(picks):
        n_side, e_side, s_side, w_side = local_sides(c)
        east = picked in ('Q_EndE', 'Q_PostE', 'Q_EdgeE')
        north = picked in ('Q_EndN', 'Q_PostN', 'Q_EdgeN')
        quarter = picked
        # Only a straight run is padded: a tile that also joins something across the run keeps its corner and post
        # pieces under the cap (owner, 2026-12-04: the padded half broke a T of glass between an airlock and glass).
        across = {n_side, s_side} if east else {e_side, w_side}
        if padded and (east or north) and not across & connected:
            side, opposite, axis = (e_side, w_side, 'E') if east else (n_side, s_side, 'N')
            if side in ends:
                glass_beyond = opposite in connected and opposite not in posts
                quarter = ('Q_End' if glass_beyond else 'Q_Post') + axis
            elif opposite in ends and picked.startswith('Q_Edge'):
                quarter = 'Q_Stop' + axis
        elif cap_free_ends and picked in ('Q_EndE', 'Q_EndN'):
            axis = picked[-1]
            quarter = ('Q_Post' if 'Q_PostE' in available else 'Q_Edge') + axis
        while quarter not in available and quarter in FALLBACK:
            quarter = FALLBACK[quarter]
        cap_e = caps and (e_side in doors or (cap_free_ends and picked == 'Q_EndE'))
        cap_n = caps and (n_side in doors or (cap_free_ends and picked == 'Q_EndN'))
        shape.append((quarter, cap_e, cap_n))
    return shape


def turn_clockwise(offset, times):
    x, y = offset
    for _ in range(times):
        x, y = y, -x
    return x, y


def panelling(walls, rules):
    """{cell: {side: style}} for the vignette's rules, faces on open floor only (an airlock is not open floor)."""
    if not rules:
        return {}
    xs = [x for x, _ in walls]
    ys = [y for _, y in walls]
    inside_box = lambda cx, cy: min(xs) < cx < max(xs) and min(ys) < cy < max(ys)
    sides = {}
    for (x, y), tile in walls.items():
        if tile == DOOR:
            continue
        for side in SIDES:
            dx, dy = SIDE_OFFSETS[side]
            if (x + dx, y + dy) in walls:
                continue
            for style, where in rules:
                if callable(where):
                    hit = where(x, -y, side)
                elif where == 'all':
                    hit = True
                elif where == 'inside':
                    hit = inside_box(x + dx, y + dy)
                elif where == 'outside':
                    hit = not inside_box(x + dx, y + dy)
                else:
                    hit = side in where
                if hit:
                    sides.setdefault((x, y), {})[side] = style
    return sides


def panel_styles(x, y, corner, walls, sides):
    """The styles on a corner's north and east half (WallPanels.DualGridKey): an open side wears its own panel; an
    inside corner (both sides joined, open floor between) continues the faces of the two walls it joins."""
    n, e = SIDES[corner], SIDES[(corner + 1) % 4]
    (nx, ny), (ex, ey) = SIDE_OFFSETS[n], SIDE_OFFSETS[e]
    has_n, has_e = (x + nx, y + ny) in walls, (x + ex, y + ey) in walls
    if has_n and has_e:
        if (x + nx + ex, y + ny + ey) in walls:
            return None, None
        return sides.get((x + ex, y + ey), {}).get(n), sides.get((x + nx, y + ny), {}).get(e)
    return (None if has_n else sides.get((x, y), {}).get(n)), (None if has_e else sides.get((x, y), {}).get(e))


def door_stand_in():
    """A plain box where an airlock stands (the showcase has no airlock model), in a colour of its own."""
    mesh = bpy.data.meshes.get(SHOW + 'Airlock')
    if mesh is None:
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0)
        bm.transform(Matrix.Translation((0.0, 0.0, 0.95)) @ Matrix.Diagonal((1.0, 0.22, 1.9, 1.0)))
        mesh = bpy.data.meshes.new(SHOW + 'Airlock')
        bm.to_mesh(mesh)
        bm.free()
        material = bpy.data.materials.get(SHOW + 'Airlock') or bpy.data.materials.new(SHOW + 'Airlock')
        material.diffuse_color = (0.95, 0.72, 0.18, 1.0)
        mesh.materials.append(material)
    return mesh


def label(text, location, size, coll):
    curve = bpy.data.curves.new(SHOW + text, 'FONT')
    curve.body = text
    curve.size = size
    obj = bpy.data.objects.new(SHOW + 'Label ' + text, curve)
    obj.location = location
    coll.objects.link(obj)
    return obj


def build_preview(label_text, rows, kits, meshes, origin, colls, rules=()):
    """Draws a map (rows north to south, see LEGEND) at `origin` (its top-left tile) as the game draws it."""
    coll, pane_coll, panel_coll, show_coll = colls
    walls = {(x, -r): LEGEND[ch] for r, line in enumerate(rows) for x, ch in enumerate(line) if ch in LEGEND}
    facing_east = {(x, -r) for r, line in enumerate(rows) for x, ch in enumerate(line) if ch in FACING_EAST}
    sides = panelling(walls, list(rules))
    counts = {}
    for (x, y), tile in sorted(walls.items()):
        location = origin + Vector((x, y, 0.0))
        if tile == DOOR:
            along_x = (x - 1, y) in walls or (x + 1, y) in walls
            door = bpy.data.objects.new(f'{label_text} Airlock ({x},{y})', door_stand_in())
            door.location = location
            door.rotation_euler = (0.0, 0.0, 0.0 if along_x else math.radians(90.0))
            show_coll.objects.link(door)
            continue
        arounds = []
        for corner in range(4):  # north-east, south-east, south-west, north-west
            nx, ny = turn_clockwise((0, 1), corner)
            ex, ey = turn_clockwise((1, 0), corner)
            around = {'n': (x + nx, y + ny), 'e': (x + ex, y + ey), 'd': (x + nx + ex, y + ny + ey),
                      'w': (x - ex, y - ey), 's': (x - nx, y - ny)}
            arounds.append({k: walls.get(p) for k, p in around.items()})
        lone = not any((x + dx, y + dy) in walls for dx, dy in SIDE_OFFSETS.values())
        shape = shape_of(kits[tile], tile, arounds, lone, (x, y) in facing_east)
        for corner, (name, cap_e, cap_n) in enumerate(shape):
            counts[f'{tile} {name}'] = counts.get(f'{tile} {name}', 0) + 1
            mesh = f'{PREFIX}{tile}_{name}'
            turn = -math.radians(90.0 * corner)
            obj = place(meshes, mesh, mesh + '_Pane', f'{label_text} {tile} {name} ({x},{y}) c{corner}',
                        location, turn, coll, pane_coll)
            height = CLEAR_HEIGHT if tile in CLEAR_KITS else 1.0
            obj.scale.z = height
            for capped, cap, neighbour in ((cap_e, 'Q_CapE', 'e'), (cap_n, 'Q_CapN', 'n')):
                if capped:
                    if arounds[corner][neighbour] == DOOR and cap.replace('Cap', 'DoorCap') in kits[tile]:
                        cap = cap.replace('Cap', 'DoorCap')
                    counts[f'{tile} {cap}'] = counts.get(f'{tile} {cap}', 0) + 1
                    place(meshes, f'{PREFIX}{tile}_{cap}', f'{PREFIX}{tile}_{cap}_Pane', f'{obj.name} {cap}', location,
                          turn, coll, pane_coll).scale.z = height
            style_n, style_e = panel_styles(x, y, corner, walls, sides)
            for style, part in ((style_n, 'N'), (style_e, 'E')):
                panel = panel_for(meshes, tile, style, name, part) if style else None
                if panel is not None:
                    child = bpy.data.objects.new(f'{obj.name} Panel {style} {part}', panel)
                    child.parent = obj
                    panel_coll.objects.link(child)
        grille = KITS.get(tile, {}).get('grille')
        if grille:
            # The glass panel's floor, and the grille that stands with it (its own piece in the game, not sunk).
            arms = {side for side, (dx, dy) in SIDE_OFFSETS.items() if (x + dx, y + dy) in walls}
            piece, turns = tile_frame(arms, (x, y) in facing_east)
            for part, height in ((f'{grille}_Tile_{piece}', 1.0), (f'{tile}_Floor', CLEAR_HEIGHT)):
                if PREFIX + part not in meshes:
                    continue
                counts[part] = counts.get(part, 0) + 1
                place(meshes, PREFIX + part, None, f'{label_text} {part} ({x},{y})', location,
                      -math.radians(90.0 * turns), coll, pane_coll).scale.z = height
    label(label_text, origin + Vector((-0.5, 0.9, 0.0)), 0.55, show_coll)
    return counts


def build_row(entries, top, kits, meshes, colls):
    x = 0.0
    for title, rows, rules in entries:
        counts = build_preview(title, rows, kits, meshes, Vector((x, top, 0.0)), colls, rules)
        print(f'Dual grid showcase, {title}:', ', '.join(f'{n} x{c}' for n, c in sorted(counts.items())))
        # Wide enough for its label too (0.55 m text, about 0.3 m a letter).
        x += max(max(len(r) for r in rows), 0.3 * len(title)) + VIGNETTE_GAP


def layout_kits(kits, meshes, kit_coll, panel_coll):
    """The left side: a block per kit, its one-grid pieces on a row at y 0 and its quarters in rows above them. Returns
    the blocks' east edge."""
    label_coll = new_collection(LABELS_COLLECTION)
    x = 0.0
    for kit_name, (title, pieces) in BLOCKS.items():
        for i, names in enumerate(pieces):
            objects = [bpy.data.objects[name] for name in names if name in bpy.data.objects]
            if objects:
                spot = Vector((x + (i + 0.5) * KIT_SPACING, 0.0, 0.0))
                offset = spot - Vector((objects[0].location.x, objects[0].location.y, 0.0))
                for obj in objects:
                    obj.location += offset

        def cell(index, whole_tile):
            # A quarter fills its pivot's north-east half tile, a whole piece the tile around it: centred in the cell.
            nudge = 0.0 if whole_tile else 0.25
            return Vector((x + (index % KIT_COLUMNS + 0.5) * KIT_SPACING - nudge,
                           KIT_SPLIT_START + index // KIT_COLUMNS * KIT_SPACING - nudge, 0.0))

        quarters = [q for q in ORDER if q in kits[kit_name]]
        for i, quarter in enumerate(quarters):
            name = f'{PREFIX}{kit_name}_{quarter}'
            # A pane without a frame goes in the kit collection too, where the export looks for pieces.
            pane_coll = bpy.data.collections[PANES_COLLECTION] if name in meshes else kit_coll
            obj = place(meshes, name, name + '_Pane', f'{kit_name} {quarter}', cell(i, False), 0.0, kit_coll, pane_coll)
            # Every panel mesh rides along as a child of its quarter, so the export finds it.
            for style in KITS[kit_name].get('panels', {}):
                for part in ('N', 'E'):
                    panel_mesh = panel_name(kit_name, style, quarter, part)
                    if panel_mesh in meshes:
                        panel = bpy.data.objects.new(f'{obj.name} Panel {style} {part}', meshes[panel_mesh])
                        panel.parent = obj
                        panel_coll.objects.link(panel)
        # The glass panel's floor and the grille's whole-tile pieces follow its quarters.
        extras = [f'{PREFIX}{kit_name}_Floor']
        if 'tiles' in KITS[kit_name]:
            extras += [f'{PREFIX}{KITS[kit_name]["grille"]}_Tile_{piece}' for piece in TILE_ARMS]
        for i, name in enumerate((n for n in extras if n in meshes), len(quarters)):
            place(meshes, name, None, name[len(PREFIX):].replace('_', ' ', 1), cell(i, True), 0.0, kit_coll, kit_coll)
        label(title, Vector((x + 0.25, -1.6, 0.0)), 0.55, label_coll)
        x += max(len(pieces), KIT_COLUMNS) * KIT_SPACING + KIT_GAP
    return x - KIT_GAP


def main():
    leave_edit_mode()
    for mesh in [m for m in bpy.data.meshes if m.name.startswith(TEMP)]:
        bpy.data.meshes.remove(mesh)

    fresh, kits = {}, {}
    standing = standing_kits()
    stood = {name: mesh for meshes in standing.values() for name, mesh in meshes.items()}
    for kit_name in standing:
        kits[kit_name] = quarters_of(kit_name, stood)
    for kit_name, spec in KITS.items():
        if 'like' in spec or 'glass_of' in spec or kit_name in standing:
            continue
        quarters, frame_materials, pane_materials = build_kit(spec)
        kits[kit_name] = set(quarters)
        for quarter, (frame, pane) in quarters.items():
            name = f'{PREFIX}{kit_name}_{quarter}'
            fresh[name] = finish_mesh(frame, TEMP + name, frame_materials)
            if pane is not None:
                fresh[name + '_Pane'] = finish_mesh(pane, TEMP + name + '_Pane', pane_materials)
        panels, panel_materials = build_panels(spec)
        for (style, quarter, part), bm in panels.items():
            name = panel_name(kit_name, style, quarter, part)
            fresh[name] = finish_mesh(bm, TEMP + name, panel_materials)

    kept = hand_edited(fresh)

    # Kits made from another start from its quarters as they will be installed: your hand edits, else the fresh cut.
    def current(name):
        return bpy.data.meshes[name] if name in kept else fresh.get(name, stood.get(name))

    derived = {}
    frame_material = bpy.data.materials.get(FRAME_MATERIAL)
    for kit_name, spec in KITS.items():
        if 'like' not in spec or kit_name in standing:
            continue
        like = spec['like']
        base = {q: (current(f'{PREFIX}{like}_{q}'), current(f'{PREFIX}{like}_{q}_Pane')) for q in kits[like]}
        pane_material = bpy.data.materials.get(KITS[like].get('pane_material', ''))
        quarters = build_like(spec, base)
        if 'caps_of' in spec:
            for quarter in ('Q_CapE', 'Q_CapN'):
                for bm in quarters.pop(quarter, ()):
                    if bm is not None:
                        bm.free()
                cap = bmesh.new()
                cap.from_mesh(current(f'{PREFIX}{spec["caps_of"]}_{quarter}'))
                quarters[quarter] = (cap, None)
        kits[kit_name] = set(quarters)
        for quarter, (frame, pane) in quarters.items():
            name = f'{PREFIX}{kit_name}_{quarter}'
            derived[name] = finish_mesh(frame, TEMP + name, [frame_material])
            if pane is not None:
                derived[name + '_Pane'] = finish_mesh(pane, TEMP + name + '_Pane', [pane_material])
    kept |= hand_edited(derived)
    fresh.update(derived)

    # The glass panel: the steel quarters as installed, without their lip, over the artist's whole-tile grille.
    glass_panels = {}
    for kit_name, spec in KITS.items():
        if 'glass_of' not in spec or kit_name in standing:
            continue
        base = {q: current(f'{PREFIX}{spec["glass_of"]}_{q}') for q in kits[spec['glass_of']]}
        pane_material = bpy.data.materials.get(spec.get('pane_material', ''))
        face = face_offset(base['Q_EdgeE'])
        kits[kit_name] = set(base)
        for quarter, steel in base.items():
            name = f'{PREFIX}{kit_name}_{quarter}'
            glass_panels[name + '_Pane'] = finish_mesh(lipless(steel, quarter, face), TEMP + name + '_Pane',
                                                       [pane_material])
        for piece, (source, turn) in spec.get('tiles', {}).items():
            name = f'{PREFIX}{spec["grille"]}_Tile_{piece}'
            bm, normals = tile_piece(source, turn)
            glass_panels[name] = finish_mesh(bm, TEMP + name, [frame_material], normals)
        name = f'{PREFIX}{kit_name}_Floor'
        bm, normals = floor_piece()
        glass_panels[name] = finish_mesh(bm, TEMP + name, [frame_material], normals)
    kept |= hand_edited(glass_panels)
    fresh.update(glass_panels)

    clear_previous(kept | set(stood))
    meshes = install(fresh, kept)
    meshes.update(stood)

    kit_coll = new_collection(KIT_COLLECTION)
    preview_coll = new_collection(PREVIEW_COLLECTION)
    pane_coll = new_collection(PANES_COLLECTION)
    panel_coll = new_collection(PANELS_COLLECTION)
    left_edge = layout_kits(kits, meshes, kit_coll, panel_coll)
    blocks = set(bpy.data.objects)

    show_coll = new_collection(SHOWCASE_COLLECTION)
    preview_panel_coll = new_collection(PREVIEW_PANELS_COLLECTION)
    colls = (preview_coll, pane_coll, preview_panel_coll, show_coll)
    def swapped(rows, pairs):
        return [''.join(pairs.get(ch, ch) for ch in line) for line in rows]

    bands = [
        (CONNECTIONS_ROW, [('Steel shapes', PREVIEW_MAP), ('Glass shapes', swapped(PREVIEW_MAP, {'#': 'G'})),
                           ('Steel and glass', MIXED_MAP)]),
        (REINFORCED_ROW, [('Reinforced steel shapes', swapped(PREVIEW_MAP, {'#': 'R'})),
                          ('Reinforced glass shapes', swapped(PREVIEW_MAP, {'#': 'W'})),
                          ('Reinforced steel and glass', swapped(MIXED_MAP, {'#': 'R', 'G': 'W'}))]),
        (SHUTTLE_MAPS_ROW, [('Shuttle wall shapes', swapped(PREVIEW_MAP, {'#': 'S'})),
                            ('Shuttle window shapes', swapped(PREVIEW_MAP, {'#': 'V'})),
                            ('Shuttle wall and window', swapped(MIXED_MAP, {'#': 'S', 'G': 'V'}))]),
    ]
    for top, maps in bands:
        for m, (title, rows) in enumerate(maps):
            counts = build_preview(title, rows, kits, meshes, Vector((0.0, top, 0.0)) + m * PREVIEW_SPACING, colls)
            print(f'Dual grid {title} map:', ', '.join(f'{n} x{c}' for n, c in sorted(counts.items())))
    for row, entries in enumerate(ENDS_ROW):
        build_row(entries, ENDS_ROWS[row], kits, meshes, colls)
    build_row(AIRLOCK_ROW, AIRLOCK_ROW_TOP, kits, meshes, colls)
    build_row(GLASS_PANEL_ROW, GLASS_PANEL_ROW_TOP, kits, meshes, colls)
    build_row(SHUTTLE_ROW, SHUTTLE_ROW_TOP, kits, meshes, colls)
    for row, entries in enumerate(PANEL_ROWS):
        build_row(entries, PANEL_ROW_TOPS[row], kits, meshes, colls)
    for title, top in (('CONNECTIONS', CONNECTIONS_ROW), ('REINFORCED', REINFORCED_ROW), ('RUN ENDS', ENDS_ROWS[0]),
                       ('AIRLOCKS', AIRLOCK_ROW_TOP), ('PANELS', PANEL_ROW_TOPS[0]),
                       ('GLASS PANEL', GLASS_PANEL_ROW_TOP), ('SHUTTLE', SHUTTLE_MAPS_ROW)):
        label(title, Vector((-9.0, top - 0.5, 0.0)), 1.0, show_coll)

    # The showcase stands to the right of the kit blocks, its lowest tile on their bottom row.
    showcase = [obj for obj in bpy.data.objects if obj not in blocks and obj.parent is None]
    shift = Vector((left_edge + SHOWCASE_GAP - min(obj.location.x for obj in showcase),
                    -min(obj.location.y for obj in showcase if obj.type != 'FONT'), 0.0))
    for obj in showcase:
        obj.location += shift
    if standing:
        print('Not cut, source pieces missing (their meshes stand):', ', '.join(standing))
    if kept:
        print('Kept your hand-edited quarters (delete a mesh to have it cut again):', ', '.join(sorted(kept)))

    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    if '--save' in argv:
        bpy.ops.wm.save_as_mainfile(filepath=argv[argv.index('--save') + 1], copy=True)


if __name__ == '__main__':
    main()

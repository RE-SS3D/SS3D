using System;
using UnityEngine;

namespace SS3D.Systems.Tile.Connections.DualGrid
{
    /// <summary>
    /// One wall kind's quarter meshes (steel, glass), indexed by <see cref="DualGridQuarter"/> (door caps included): the frame, and for glass
    /// the pane, which is drawn by its own child so it can be shown or hidden apart from the frame. A kind without a
    /// piece falls back to a plainer one (a post to its edge, a post corner to <see cref="DualGridQuarter.Inner"/>; an end
    /// becomes its edge with a cap when the kit has caps, else <see cref="DualGridQuarter.Outer"/>), so steel needs only
    /// five and its caps. A kit with whole-tile frames (<see cref="DualGridTilePiece"/>: the grille's pieces, or the
    /// glass panel's floor) draws one of those per tile, and its quarters are glass only; the grille's kit has no
    /// quarters (<see cref="DualGridGrilleConnector"/>). Filled from <c>DualGridWalls.fbx</c> by
    /// <c>DualGridWallPrefabRecipe</c>.
    /// </summary>
    public sealed class DualGridWallKit : ScriptableObject
    {
        public const int QuarterCount = 16;

        public const int TilePieceCount = 4;

        [SerializeField]
        private Piece[] _pieces = new Piece[QuarterCount];

        [Tooltip("The frames drawn where a corner faces outside (the shuttle wall's straight outer face), by DualGridQuarter. An empty one draws the piece's own frame.")]
        [SerializeField]
        private Mesh[] _outsideFrames = new Mesh[QuarterCount];

        [Tooltip("Whole-tile frames by DualGridTilePiece (the grille's pieces, or the glass panel's floor). When set, a tile's frame is the one its side neighbours pick, turned, and its quarters give only the glass and the caps.")]
        [SerializeField]
        private Mesh[] _tileFrames = new Mesh[TilePieceCount];

        [Tooltip("Steel panel shells per quarter: the halves facing its north and east side (an attachment, see DualGridPanelStyle).")]
        [SerializeField]
        private PanelPiece[] _steelPanels = new PanelPiece[QuarterCount];

        [Tooltip("Wood panel shells per quarter (straight faces only so far).")]
        [SerializeField]
        private PanelPiece[] _woodPanels = new PanelPiece[QuarterCount];

        [Tooltip("A lone wall's frame (four outer quarters): the prefab's mesh before it joins, and its library icon.")]
        [SerializeField]
        private Mesh _loneFrame;

        [Tooltip("A lone wall's pane.")]
        [SerializeField]
        private Mesh _lonePane;

        [Tooltip("The whole wall is see-through (the glass panel: the steel shape in glass, and the grille under it, sunk alike). Any other wall caps itself where it meets one, like at an airlock, so its open end doesn't show through the glass.")]
        [SerializeField]
        private bool _clear;

        [Tooltip("The end drawn at a door (or a girder) in place of the kit's own cap: the shuttle window ends like the shuttle wall. Empty uses the cap.")]
        [SerializeField]
        private Mesh _doorCapEast;

        [Tooltip("As the east door cap, for a north side.")]
        [SerializeField]
        private Mesh _doorCapNorth;

        [Tooltip("How far the wall's face stands from the tile's centre where wall mounts sit (measured by the prefab recipe); 0 when unmeasured.")]
        [SerializeField]
        private float _faceDepth;

        [Tooltip("As the face depth, for the side facing outside a shuttle; 0 when the kit has no outside pieces.")]
        [SerializeField]
        private float _outsideFaceDepth;

        public Mesh LoneFrame => _loneFrame;

        /// <summary>
        /// How far the face a wall mount sits on stands from the tile's centre: thinner than the classic wall's, so mounts
        /// come in to meet it (<c>WallMountStandoff</c>). 0 when the recipe hasn't measured it.
        /// </summary>
        public float FaceDepth => _faceDepth;

        /// <summary>As <see cref="FaceDepth"/>, on the outside of a hull, whose wall is thicker there.</summary>
        public float OutsideFaceDepth => _outsideFaceDepth;

        public Mesh LonePane => _lonePane;

        /// <summary>The whole wall is see-through: a neighbour of another kind caps itself against it (<see cref="CapsAgainst"/>).</summary>
        public bool Clear => _clear;

        /// <summary>
        /// Whether a <paramref name="wall"/> tile caps its side facing a <paramref name="neighbour"/> of another kind: the
        /// neighbour is see-through, so the wall's open end would show through it. The wall ends there as at an airlock:
        /// steel with its straight piece under the cap, glass with a frame on its padded end (owner, 2026-12-03: "there
        /// should be a wall end on that steel wall with glass panel"; its post alone left the end open).
        /// </summary>
        public static bool CapsAgainst(DualGridWallKit wall, DualGridWallKit neighbour) =>
            wall != null && neighbour != null && wall != neighbour && neighbour.Clear && !wall.Clear
            && wall.Has(DualGridQuarter.CapE);

        /// <summary>Whether a side at a door ends in a piece of its own instead of the kit's cap.</summary>
        public bool HasDoorCaps => _doorCapEast != null && _doorCapNorth != null;

        public Mesh DoorCapEast => _doorCapEast;

        public Mesh DoorCapNorth => _doorCapNorth;

        /// <summary>The piece this kit draws for <paramref name="quarter"/>, after fallbacks.</summary>
        public DualGridQuarter Resolve(DualGridQuarter quarter)
        {
            while (!Has(quarter) && quarter != Fallback(quarter))
                quarter = Fallback(quarter);

            return quarter;
        }

        /// <summary>Whether the kit draws <paramref name="quarter"/>: its frame or its glass (the glass panel's quarters are glass only).</summary>
        public bool Has(DualGridQuarter quarter) => FrameOf(quarter) != null || PaneOf(quarter) != null;

        public Mesh FrameOf(DualGridQuarter quarter) => PieceOf(quarter).Frame;

        /// <summary>The frame of <paramref name="quarter"/> on the <paramref name="outside"/> of a hull (<see cref="DualGridOutside"/>), or the usual one when the kit has none there.</summary>
        public Mesh FrameOf(DualGridQuarter quarter, bool outside)
        {
            Mesh frame = outside ? OutsideFrameOf(quarter) : null;
            return frame != null ? frame : FrameOf(quarter);
        }

        /// <summary>The kit looks different on the outside of a hull.</summary>
        public bool HasOutside => OutsideFrameOf(DualGridQuarter.EdgeE) != null;

        private Mesh OutsideFrameOf(DualGridQuarter quarter)
        {
            int index = (int)quarter;
            return _outsideFrames != null && index < _outsideFrames.Length ? _outsideFrames[index] : null;
        }

        public Mesh PaneOf(DualGridQuarter quarter) => PieceOf(quarter).Pane;

        /// <summary>The kit draws a whole-tile frame per tile, with any frames its quarters have (<see cref="DualGridTilePiece"/>).</summary>
        public bool HasTileFrames => TileFrameOf(DualGridTilePiece.Straight) != null;

        public Mesh TileFrameOf(DualGridTilePiece piece)
        {
            int index = (int)piece;
            return _tileFrames != null && index < _tileFrames.Length ? _tileFrames[index] : null;
        }

        /// <summary>
        /// The panel shell <paramref name="quarter"/> wears in <paramref name="style"/>: its north-facing and east-facing
        /// halves (either may be null). A quarter without its own takes a plainer one's: a post, stop or run end the
        /// straight face's, a post corner the inside corner's.
        /// </summary>
        public PanelPiece PanelOf(DualGridPanelStyle style, DualGridQuarter quarter)
        {
            PanelPiece[] pieces = style switch
            {
                DualGridPanelStyle.Steel => _steelPanels,
                DualGridPanelStyle.Wood => _woodPanels,
                _ => null,
            };
            if (pieces == null)
                return default;

            while (true)
            {
                int index = (int)quarter;
                PanelPiece piece = index < pieces.Length ? pieces[index] : default;
                if (piece.North != null || piece.East != null || quarter == PanelFallback(quarter))
                    return piece;

                quarter = PanelFallback(quarter);
            }
        }

        /// <summary>
        /// How far the surface of a <paramref name="style"/> panel on a straight face stands from the wall's centre (wall mounts
        /// hang on it); 0 when the kit has no such panel.
        /// </summary>
        public float PanelDepth(DualGridPanelStyle style)
        {
            PanelPiece north = PanelOf(style, DualGridQuarter.EdgeE);
            PanelPiece east = PanelOf(style, DualGridQuarter.EdgeN);
            return Mathf.Max(north.North != null ? north.North.bounds.max.z : 0f, east.East != null ? east.East.bounds.max.x : 0f);
        }

        private static DualGridQuarter PanelFallback(DualGridQuarter quarter) =>
            quarter switch
            {
                DualGridQuarter.PostE or DualGridQuarter.EndE or DualGridQuarter.StopE => DualGridQuarter.EdgeE,
                DualGridQuarter.PostN or DualGridQuarter.EndN or DualGridQuarter.StopN => DualGridQuarter.EdgeN,
                DualGridQuarter.InnerPostE or DualGridQuarter.InnerPostN or DualGridQuarter.InnerPostNE => DualGridQuarter.Inner,
                _ => quarter,
            };

        private Piece PieceOf(DualGridQuarter quarter)
        {
            int index = (int)quarter;
            return _pieces != null && index < _pieces.Length ? _pieces[index] : default;
        }

        private static DualGridQuarter Fallback(DualGridQuarter quarter) =>
            quarter switch
            {
                DualGridQuarter.EndE or DualGridQuarter.EndN => DualGridQuarter.Outer,
                DualGridQuarter.PostE or DualGridQuarter.StopE => DualGridQuarter.EdgeE,
                DualGridQuarter.PostN or DualGridQuarter.StopN => DualGridQuarter.EdgeN,
                DualGridQuarter.InnerPostE or DualGridQuarter.InnerPostN or DualGridQuarter.InnerPostNE => DualGridQuarter.Inner,
                _ => quarter,
            };

#if UNITY_EDITOR
        /// <summary>Editor recipes.</summary>
        public void EditorSet(DualGridQuarter quarter, Mesh frame, Mesh pane)
        {
            if (_pieces == null || _pieces.Length < QuarterCount)
                Array.Resize(ref _pieces, QuarterCount);

            _pieces[(int)quarter] = new Piece(frame, pane);
        }

        /// <summary>Editor recipes.</summary>
        public void EditorSetOutside(DualGridQuarter quarter, Mesh frame)
        {
            if (_outsideFrames == null || _outsideFrames.Length < QuarterCount)
                Array.Resize(ref _outsideFrames, QuarterCount);

            _outsideFrames[(int)quarter] = frame;
        }

        /// <summary>Editor recipes.</summary>
        public void EditorSetTileFrame(DualGridTilePiece piece, Mesh frame)
        {
            if (_tileFrames == null || _tileFrames.Length < TilePieceCount)
                Array.Resize(ref _tileFrames, TilePieceCount);

            _tileFrames[(int)piece] = frame;
        }

        /// <summary>Editor recipes.</summary>
        public void EditorSetPanel(DualGridPanelStyle style, DualGridQuarter quarter, Mesh north, Mesh east)
        {
            ref PanelPiece[] pieces = ref style == DualGridPanelStyle.Wood ? ref _woodPanels : ref _steelPanels;
            if (pieces == null || pieces.Length < QuarterCount)
                Array.Resize(ref pieces, QuarterCount);

            pieces[(int)quarter] = new PanelPiece(north, east);
        }

        /// <summary>Editor recipes.</summary>
        public void EditorSetLone(Mesh frame, Mesh pane)
        {
            _loneFrame = frame;
            _lonePane = pane;
        }

        /// <summary>Editor recipes.</summary>
        public void EditorSetClear(bool clear) => _clear = clear;

        /// <summary>Editor recipes.</summary>
        public void EditorSetDoorCaps(Mesh east, Mesh north)
        {
            _doorCapEast = east;
            _doorCapNorth = north;
        }

        public void EditorSetFaceDepth(float depth) => _faceDepth = depth;

        public void EditorSetOutsideFaceDepth(float depth) => _outsideFaceDepth = depth;
#endif

        [Serializable]
        public struct Piece
        {
            [SerializeField]
            private Mesh _frame;

            [SerializeField]
            private Mesh _pane;

            public Piece(Mesh frame, Mesh pane)
            {
                _frame = frame;
                _pane = pane;
            }

            public Mesh Frame => _frame;

            public Mesh Pane => _pane;
        }

        [Serializable]
        public struct PanelPiece
        {
            [SerializeField]
            private Mesh _north;

            [SerializeField]
            private Mesh _east;

            public PanelPiece(Mesh north, Mesh east)
            {
                _north = north;
                _east = east;
            }

            /// <summary>The half facing the quarter's north side.</summary>
            public Mesh North => _north;

            /// <summary>The half facing the quarter's east side.</summary>
            public Mesh East => _east;
        }
    }
}

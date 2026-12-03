using System;
using UnityEngine;

namespace SS3D.Systems.Tile.Connections.DualGrid
{
    /// <summary>
    /// One wall kind's quarter meshes (steel, glass), indexed by <see cref="DualGridQuarter"/> (door caps included): the frame, and for glass
    /// the pane, which is drawn by its own child so it can be shown or hidden apart from the frame. A kind without a
    /// piece falls back to a plainer one (a post to its edge, a post corner to <see cref="DualGridQuarter.Inner"/>; an end
    /// becomes its edge with a cap when the kit has caps, else <see cref="DualGridQuarter.Outer"/>), so steel needs only
    /// five and its caps. Filled from <c>DualGridWalls.fbx</c> by
    /// <c>DualGridWallPrefabRecipe</c>.
    /// </summary>
    public sealed class DualGridWallKit : ScriptableObject
    {
        public const int QuarterCount = 16;

        [SerializeField]
        private Piece[] _pieces = new Piece[QuarterCount];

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

        public Mesh LoneFrame => _loneFrame;

        public Mesh LonePane => _lonePane;

        /// <summary>The piece this kit draws for <paramref name="quarter"/>, after fallbacks.</summary>
        public DualGridQuarter Resolve(DualGridQuarter quarter)
        {
            while (FrameOf(quarter) == null && quarter != Fallback(quarter))
                quarter = Fallback(quarter);

            return quarter;
        }

        public Mesh FrameOf(DualGridQuarter quarter) => PieceOf(quarter).Frame;

        public Mesh PaneOf(DualGridQuarter quarter) => PieceOf(quarter).Pane;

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

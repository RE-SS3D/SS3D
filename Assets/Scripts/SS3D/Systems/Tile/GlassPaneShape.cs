using SS3D.Systems.StructuralDamage;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Draws a glass pane with the ends its tile's other panes leave it (<see cref="GlassPaneRules.PieceFor"/>). Worked out
    /// from the local tile map whenever a pane lands on or leaves the tile (<see cref="FurnitureStacking.Settle"/>), on the
    /// server and on each client, so nothing is synced or saved. Not an adjacency connector: clearing one of those empties
    /// its whole tile location, and a pane shares its with the three other sides.
    /// </summary>
    public sealed class GlassPaneShape : MonoBehaviour
    {
        [SerializeField]
        [Tooltip("In GlassPanePiece order: alone, corner right, corner left, corner both.")]
        private Mesh[] _pieces;

        [SerializeField]
        private MeshFilter _filter;

        /// <summary>Re-shapes every pane on the tile at <paramref name="cell"/>.</summary>
        public static void RefreshCell(TileMap map, Vector3 cell)
        {
            if (map == null || !map.TryGetTileLocation(TileLayer.GlassPane, cell, out ITileLocation panes) || panes.IsFullyEmpty())
                return;

            byte sides = GlassPaneRules.SidesAt(panes);
            foreach (Direction side in GlassPaneRules.Sides)
            {
                if (panes.TryGetPlacedObject(out PlacedTileObject pane, side) && pane.TryGetComponent(out GlassPaneShape shape))
                    shape.Show(GlassPaneRules.PieceFor(sides, side));
            }
        }

        /// <summary>Shapes a construction ghost on <paramref name="side"/> as it will join the panes already on its tile.</summary>
        public static void ShapeGhost(TileMap map, GameObject ghost, Vector3 cell, Direction side)
        {
            if (ghost == null || !ghost.TryGetComponent(out GlassPaneShape shape))
                return;

            byte sides = GlassPaneRules.Edge(side);
            if (map != null && map.TryGetTileLocation(TileLayer.GlassPane, cell, out ITileLocation panes))
                sides |= GlassPaneRules.SidesAt(panes);

            shape.Show(GlassPaneRules.PieceFor(sides, side));
        }

        public void Show(GlassPanePiece piece)
        {
            int index = (int)piece;
            if (_filter == null || _pieces == null || index >= _pieces.Length || _pieces[index] == null
                || _filter.sharedMesh == _pieces[index])
                return;

            _filter.sharedMesh = _pieces[index];
            if (TryGetComponent(out StructuralIntegrityPresenter cracks))
                cracks.RefreshWallOverlayMesh();
        }
    }
}

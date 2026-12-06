using SS3D.Core;
using SS3D.Systems.Tile.Connections.AdjacencyTypes;
using UnityEngine;

namespace SS3D.Systems.Tile.Connections.DualGrid
{
    /// <summary>
    /// The grille (owner, 2026-12-04: "the glass can stand on its own and the grille too"): its own piece on FurnitureBase,
    /// under the glass panel or alone (<see cref="GlassPanelRules"/>). It draws one whole-tile piece from its kit
    /// (<see cref="DualGridTilePiece"/>), picked by the sides it joins (<see cref="GrilleConnectionRule"/>: grilles, and the
    /// walls and door sides beside it, so under the glass it takes the glass's shape) and turned
    /// (<see cref="DualGridWallMeshes.TileFrame"/>). A lone grille runs along its facing, like a lone wall. It joins the
    /// Turf beside it, so the map reshapes it when a wall there comes or goes (<see cref="IFollowsTurfNeighbours"/>).
    /// </summary>
    public sealed class DualGridGrilleConnector : EngineDrivenHorizontalConnector, IFollowsTurfNeighbours, IDualGridGhostFacing
    {
        [SerializeField]
        private DualGridWallKit _kit;

        private readonly Resolver _resolver = new();

        public DualGridWallKit Kit => _kit;

        public override IConnectionRule ConnectionRule => new GrilleConnectionRule(SubSystems.GetOrNull<TileSubSystem>()?.CurrentMap);

        protected override IMeshAndDirectionResolver AdjacencyResolver => _resolver;

        public void SetGhostDirection(Direction direction) => _resolver.LoneEastWest = IsEastWest(direction);

        protected override void ConfigureAdjacencyView()
        {
            _resolver.Kit = _kit;
            base.ConfigureAdjacencyView();
        }

        protected override void ApplyEngineConnections(byte connections)
        {
            _resolver.Kit = _kit;
            _resolver.LoneEastWest = PlacedObject != null && IsEastWest(PlacedObject.Direction);
            base.ApplyEngineConnections(connections);
        }

        private static bool IsEastWest(Direction direction) => direction is Direction.East or Direction.West;

        /// <summary>The grille's whole-tile piece for its sides, at rotation 0: the piece carries the turn.</summary>
        private sealed class Resolver : IMeshAndDirectionResolver
        {
            public DualGridWallKit Kit { get; set; }

            public bool LoneEastWest { get; set; }

            public MeshDirectionInfo GetMeshAndDirection(AdjacencyMap adjacencyMap) =>
                new()
                {
                    Mesh = DualGridWallMeshes.TileFrame(Kit, adjacencyMap.SerializeToByte(), LoneEastWest),
                    Rotation = 0f,
                    // Not read for these (TileAdjacencyView uses only Mesh and Rotation).
                    Shape = AdjacencyShape.O,
                };
        }
    }
}

using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Server: as a tile object is taken away for good, sends the space it stood in (its colliders' bounds) to every
    /// machine (<see cref="TileSubSystem.TileObjectRemoved"/>), so the marks laid on it go too. Underfloor objects are
    /// skipped, and a whole-map clear sends nothing (it runs as a bulk mutation, and clears the marks itself).
    /// </summary>
    internal sealed class TileRemovalBroadcast : ITileMutationObserver
    {
        private readonly TileSubSystem _owner;

        public TileRemovalBroadcast(TileSubSystem owner) => _owner = owner;

        // On a pure client this also runs when a tile only left its view: only the server sends.
        public void OnTileCleared(ITileOccupant occupant, TileCoord coord, TileLayer layer)
        {
            if (!_owner.IsSpawnedServer || occupant is not PlacedTileObject placed || placed == null
                || placed.tileObjectSO == null || TileUnderfloorVisibility.IsUnderfloorLayer(placed.Layer))
            {
                return;
            }

            // Colliders, not renderers: a dedicated server strips its renderers.
            bool any = false;
            Bounds bounds = default;
            foreach (Collider collider in placed.GetComponentsInChildren<Collider>())
            {
                if (collider.isTrigger)
                {
                    continue;
                }

                if (any)
                {
                    bounds.Encapsulate(collider.bounds);
                }
                else
                {
                    bounds = collider.bounds;
                    any = true;
                }
            }

            if (any)
            {
                _owner.ServerSendRemoved(bounds);
            }
        }

        public void OnTilePlaced(ITileOccupant occupant, TileCoord coord) { }

        public void OnChunkCreated(TileChunkRef chunk) { }

        public void OnTileStateChanged(TileCoord coord) { }
    }
}

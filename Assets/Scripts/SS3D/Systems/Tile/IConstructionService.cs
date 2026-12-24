using SS3D.Data.AssetDatabases;
using SS3D.Data.Persistence;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Server-authoritative tile and construction-item mutations on one map. Positions are in that map's own coordinates,
    /// which on the station are the world's; for a tile of another map go through <see cref="On"/> first.
    /// </summary>
    public interface IConstructionService
    {
        /// <summary>The same service on map <paramref name="mapId"/>. On a map that isn't there everything fails.</summary>
        IConstructionService On(int mapId);

        /// <param name="setup">Saved setup applied right after the spawn (undo, Dropper copy); null for prefab defaults.</param>
        /// <param name="yaw">Degrees to turn the object off <paramref name="direction"/> (a free-rotated chair or machine); 0 for the grid.</param>
        PlaceResult TryPlaceTile(TileObjectSo tileObject, Vector3 worldPosition, Direction direction, bool replaceExisting,
            bool skipBuildCheck = false, IReadOnlyList<SavedSetupEntry> setup = null, float yaw = 0f);

        /// <param name="setup">Saved setup applied right after the spawn (undo, Dropper copy); null for prefab defaults.</param>
        PlaceResult TryPlaceItem(ItemObjectSo itemObject, Vector3 worldPosition, Quaternion rotation, GameObject existingItem = null,
            IReadOnlyList<SavedSetupEntry> setup = null);

        ClearResult TryClearTile(Vector3 worldPosition, TileLayer layer, Direction direction);

        ClearResult TryClearItem(Vector3 worldPosition, ItemObjectSo itemObject);

        PreviewResult TryPreviewTile(TileObjectSo tileObject, Vector3 worldPosition, Direction direction, bool replaceExisting);

        SpawnResult SpawnIngredient(GameObject prefab, Vector3 nearWorldPosition, Direction direction = Direction.North,
            TileLayer freeTileLayer = TileLayer.Turf);

        bool TryFindFreeAdjacentTile(TileCoord near, TileLayer layer, out TileCoord free);
    }

    public readonly struct PlaceResult
    {
        public bool Success { get; init; }
        public GameObject Instance { get; init; }

        public static PlaceResult Failed => new() { Success = false };
    }

    public readonly struct ClearResult
    {
        public bool Success { get; init; }

        /// <summary>For a cleared item, its setup read before it was destroyed; null otherwise.</summary>
        public SavedSetupEntry[] Setup { get; init; }

        public static ClearResult Failed => new() { Success = false };
    }

    public readonly struct PreviewResult
    {
        public bool CanBuild { get; init; }
        public BuildFailReason[] Failures { get; init; }

        public static PreviewResult Ok => new()
        {
            CanBuild = true,
            Failures = System.Array.Empty<BuildFailReason>(),
        };

        public static PreviewResult Failed(params BuildFailReason[] failures) =>
            new()
            {
                CanBuild = false,
                Failures = failures ?? System.Array.Empty<BuildFailReason>(),
            };

        public string PrimaryMessage => BuildFailMessages.FormatPrimary(Failures);
    }

    public readonly struct SpawnResult
    {
        public bool Success { get; init; }
        public GameObject Instance { get; init; }

        public static SpawnResult Failed => new() { Success = false };
    }
}

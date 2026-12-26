using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FishNet;
using FishNet.Connection;
using SS3D.Core.Behaviours;
using SS3D.Core;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using UnityEngine;

namespace SS3D.Systems.Evacuation
{
    /// <summary>Server: builds the shuttle's template onto its own map, over some frames, out where nobody sees it.
    /// Floor decals and paint stay behind: clients are sent the station's only.</summary>
    internal static class EvacShuttleBuilder
    {
        /// <summary>The official template (<see cref="TileGroupStore"/>) every evacuation flies.</summary>
        public const string Template = "Evacuation";

        public static IEnumerator Build(TileSubSystem tiles, TileMap map, TileGroup group)
        {
            if (PeerGuard.RefuseOnClient(typeof(EvacShuttleBuilder))) yield break;
            ExperimentalWallRules.UseDualGrid(map);
            List<(TileObjectSo So, SavedPlacedTileObject Saved)> parts = new(group.tiles.Length);
            foreach (SavedPlacedTileObject saved in group.tiles)
            {
                if (tiles.GetSavedAsset(saved.id, saved.tileObjectSOName) is TileObjectSo so)
                    parts.Add((so, saved));
                else
                    map.CountSkipped(saved.tileObjectSOName);
            }

            int placed = 0;
            map.BeginBulkMutation();
            try
            {
                foreach ((TileObjectSo so, SavedPlacedTileObject saved) in parts.OrderBy(part => part.So.layer))
                {
                    map.PlaceTileObject(so, new Vector3(saved.origin.x, 0f, saved.origin.y), saved.dir, true, false, true, saved.setup,
                        map.CountSkipped, saved.yaw, out _);
                    if (++placed % TileMap.BulkLoadYieldEveryPlacements == 0)
                        yield return null;
                }
            }
            finally
            {
                map.EndBulkMutation();
            }

            foreach (SavedPlacedItemObject saved in group.items)
            {
                if (tiles.GetSavedAsset(saved.id, saved.itemName) is ItemObjectSo so)
                    map.PlaceItemObject(saved.worldPosition, saved.rotation, so, null, saved.setup, map.CountSkipped);
                else
                    map.CountSkipped(saved.itemName);
            }

            yield return null;
            map.RefreshAllAdjacencies();
            yield return null;
            map.RefreshAllHostVisibility();

            // As at a map load: a host's own observers are rebuilt before the second refresh.
            NetworkConnection host = InstanceFinder.IsClientStarted ? InstanceFinder.ClientManager.Connection : null;
            if (host == null || !host.IsValid)
                yield break;

            InstanceFinder.ServerManager.Objects.RebuildObservers(host, timedOnly: false);
            yield return null;
            map.RefreshAllHostVisibility();
        }
    }
}

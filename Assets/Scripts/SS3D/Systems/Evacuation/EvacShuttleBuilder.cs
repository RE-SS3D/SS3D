using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FishNet;
using FishNet.Connection;
using SS3D.Core.Behaviours;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Substances;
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
        public const string Template = TileGroupStore.EvacuationShuttle;

        /// <summary>The round goes on while it is built, so a frame takes less than a map load's would.</summary>
        private const int PlacedPerFrame = 64;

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

            LaySpaceAround(map, parts);

            // Not as a bulk mutation, which tells no one: air, rooms and power already run and hear of each tile as it comes.
            int placed = 0;
            foreach ((TileObjectSo so, SavedPlacedTileObject saved) in parts.OrderBy(part => part.So.layer))
            {
                map.PlaceTileObject(so, new Vector3(saved.origin.x, 0f, saved.origin.y), saved.dir, true, false, true, saved.setup,
                    map.CountSkipped, saved.yaw, out _);
                if (++placed % PlacedPerFrame == 0)
                    yield return null;
            }

            FillWithAir(map, parts);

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

        /// <summary>A cell with no chunk beside it is walled off there, so a hull on a chunk's edge would hold its air
        /// through any hole. Every cell around the hull gets its chunk before the first tile stands.</summary>
        private static void LaySpaceAround(TileMap map, List<(TileObjectSo So, SavedPlacedTileObject Saved)> parts)
        {
            foreach ((TileObjectSo _, SavedPlacedTileObject saved) in parts)
            {
                for (int x = -1; x <= 1; x++)
                {
                    for (int y = -1; y <= 1; y++)
                    {
                        map.GetOrCreateTileLocation(TileLayer.Plenum, new Vector3(saved.origin.x + x, 0f, saved.origin.y + y));
                    }
                }
            }
        }

        /// <summary>A new floor comes with air, but this one lay open to space until its walls stood. A map load has no such
        /// trouble: atmos starts after it.</summary>
        private static void FillWithAir(TileMap map, List<(TileObjectSo So, SavedPlacedTileObject Saved)> parts)
        {
            if (!SubSystems.TryGet(out AtmosSubSystem atmos) || atmos.LedgerSite == null)
                return;

            float[] air = new float[AtmosConstants.MaxGasTypes];
            air[AtmosConstants.Oxygen.Value] = AtmosConstants.StationOxygenMoles;
            air[AtmosConstants.Nitrogen.Value] = AtmosConstants.StationNitrogenMoles;
            foreach ((TileObjectSo so, SavedPlacedTileObject saved) in parts)
            {
                if (so.layer == TileLayer.Plenum)
                    atmos.LedgerSite.HoldNow(new TileCoord(map.MapId, saved.origin), air, AtmosConstants.StandardTemperature, MatterAccount.Structure);
            }
        }
    }
}

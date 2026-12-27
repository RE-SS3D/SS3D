using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using FishNet;
using FishNet.Connection;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Electricity;
using SS3D.Systems.Tile.SpawnPoints;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport
{
    public sealed class MapImportApplyResult
    {
        public int PlacedObjects { get; set; }

        public int PlacedItems { get; set; }

        /// <summary>Items left out because a locker, a crate or a machine stands on their tile.</summary>
        public int CoveredItems { get; set; }

        public int PlacedSpawns { get; set; }

        /// <summary>Checked placements (<see cref="MapImportPlacement.CheckBuild"/>) the build rules turned down.</summary>
        public int RefusedPlacements { get; set; }

        public int MissingAssets { get; set; }

        public int CellCount { get; set; }

        public string ReportPath { get; set; }
    }

    /// <summary>
    /// Applies a <see cref="MapImportPlan"/> to the live tilemap (Play Mode / server).
    /// Prefer <see cref="ApplyRoutine"/> for large maps — a full MetaStation place on the main
    /// thread without yields starves FishNet heartbeats and drops the Host local client.
    /// </summary>
    public static class MapImportApplier
    {
        /// <summary>Placements between <c>yield return null</c> so transport / Editor can tick.</summary>
        public const int YieldEveryPlacements = 64;

        public static MapImportApplyResult Apply(
            MapImportPlan plan,
            TileMap map,
            TileSubSystem tileSystem,
            bool clearMap,
            string unmappedReportPath = null)
        {
            MapImportApplyResult result = null;
            IEnumerator routine = ApplyRoutine(plan, map, tileSystem, clearMap, unmappedReportPath,
                onComplete: r => result = r, onProgress: null, yieldFrames: false);
            while (routine.MoveNext())
            {
            }

            return result;
        }

        public static IEnumerator ApplyRoutine(
            MapImportPlan plan,
            TileMap map,
            TileSubSystem tileSystem,
            bool clearMap,
            string unmappedReportPath = null,
            Action<MapImportApplyResult> onComplete = null,
            Action<string> onProgress = null) =>
            ApplyRoutine(plan, map, tileSystem, clearMap, unmappedReportPath, onComplete, onProgress,
                yieldFrames: true);

        private static IEnumerator ApplyRoutine(
            MapImportPlan plan,
            TileMap map,
            TileSubSystem tileSystem,
            bool clearMap,
            string unmappedReportPath,
            Action<MapImportApplyResult> onComplete,
            Action<string> onProgress,
            bool yieldFrames)
        {
            if (plan == null)
                throw new ArgumentNullException(nameof(plan));
            if (map == null)
                throw new ArgumentNullException(nameof(map));
            if (tileSystem == null)
                throw new ArgumentNullException(nameof(tileSystem));

            bool hasElectricity = SubSystems.TryGet(out ElectricitySubSystem electricity);
            bool hasArea = SubSystems.TryGet(out AreaSubSystem area);
            bool deferredAreaFlood = false;

            WorldSimSuspension.Scope simsPaused = WorldSimSuspension.Begin("map import");

            if (hasArea)
            {
                area.BeginDeferredAreaFlood();
                deferredAreaFlood = true;
            }

            map.BeginBulkMutation();

            MapImportApplyResult result = new MapImportApplyResult { CellCount = plan.Cells.Count };

            try
            {
                if (clearMap)
                {
                    onProgress?.Invoke("Clearing map…");
                    map.Clear();
                    ExperimentalWallRules.UseDualGrid(map);
                    if (hasElectricity)
                        electricity.ClearRegisteredDevices();
                    if (yieldFrames)
                        yield return null;
                }

                int sinceYield = 0;
                int cellIndex = 0;
                int cellTotal = plan.Cells.Count;
                bool dualGrid = map.Tags.Has(ExperimentalWallRules.MapTag);

                // What the build rules check goes second: the wall a mount hangs on may be in a later cell than the mount.
                for (int pass = 0; pass < 2; pass++)
                {
                    bool checkBuild = pass == 1;
                    cellIndex = 0;
                    foreach (MapImportCellPlan cell in plan.Cells)
                    {
                        cellIndex++;
                        foreach (MapImportPlacement placement in cell.Placements)
                        {
                            if (placement.CheckBuild != checkBuild)
                                continue;

                            Place(tileSystem, map, cell, placement, dualGrid, result);
                            if (yieldFrames && ++sinceYield >= YieldEveryPlacements)
                            {
                                sinceYield = 0;
                                onProgress?.Invoke($"Placing {cellIndex}/{cellTotal} cells ({result.PlacedObjects} objects)…");
                                yield return null;
                            }
                        }
                    }
                }

                foreach (MapImportItem item in plan.Items)
                {
                    if (tileSystem.GetAsset(item.SoName) is not ItemObjectSo so)
                    {
                        ReportMissing(item.SoName, result);
                        continue;
                    }

                    List<PlacedTileObject> furniture = FurnitureAt(map, item.Position).ToList();
                    if (!MapImportFixtures.TryRest(furniture.Select(placed => placed.tileObjectSO), out float height))
                    {
                        result.CoveredItems++;
                        continue;
                    }

                    foreach (PlacedTileObject placed in furniture)
                    {
                        if (placed.tileObjectSO.surfaceHeight <= 0f)
                            height = Mathf.Max(height, MapImportFixtures.SolidTopOf(placed.gameObject));
                    }

                    map.PlaceItemObject(item.Position + (Vector3.up * height), Quaternion.Euler(0f, item.Yaw, 0f), so);
                    result.PlacedItems++;
                    if (yieldFrames && ++sinceYield >= YieldEveryPlacements)
                    {
                        sinceYield = 0;
                        onProgress?.Invoke($"Placing items ({result.PlacedItems}/{plan.Items.Count})…");
                        yield return null;
                    }
                }

                if (clearMap)
                    tileSystem.SpawnPoints.Clear();
                int markers = tileSystem.SpawnPoints.Count;
                foreach (MapImportSpawn spawn in plan.Spawns)
                    tileSystem.SpawnPoints.TryPlace(SpawnPointRecord.ForJob(spawn.JobName, spawn.Position, Direction.South));
                result.PlacedSpawns = tileSystem.SpawnPoints.Count - markers; // One per tile is kept.

                onProgress?.Invoke("Refreshing adjacencies…");
                if (yieldFrames)
                    yield return null;
                map.RefreshAllAdjacencies();

                onProgress?.Invoke("Rebuilding observers…");
                if (yieldFrames)
                    yield return null;
                RebuildHostObservers(map);
                map.RefreshAllHostVisibility();
                // Second pass after observers exist so cover-hide composes with AOI show.
                RebuildHostObservers(map);
                map.RefreshAllHostVisibility();

                if (!string.IsNullOrEmpty(unmappedReportPath))
                {
                    WriteUnmappedReport(unmappedReportPath, plan);
                    result.ReportPath = unmappedReportPath;
                }

                onProgress?.Invoke("Finalizing areas…");
                if (yieldFrames)
                    yield return null;
            }
            finally
            {
                map.EndBulkMutation();

                // Flood after all turfs/APCs exist so seeds see complete walls.
                if (deferredAreaFlood)
                    area.EndDeferredAreaFlood();
                simsPaused.Dispose();
            }

            onProgress?.Invoke("Done.");
            onComplete?.Invoke(result);
        }

        private static void Place(TileSubSystem tileSystem, TileMap map, MapImportCellPlan cell, MapImportPlacement placement,
            bool dualGrid, MapImportApplyResult result)
        {
            // The type map names the classic walls; the map's own set stands in for them.
            if (tileSystem.GetAsset(ExperimentalWallRules.ForMap(placement.SoName, dualGrid)) is not TileObjectSo so)
            {
                ReportMissing(placement.SoName, result);
                return;
            }

            float x = placement.HasWorldOverride ? placement.WorldX : cell.WorldX;
            float z = placement.HasWorldOverride ? placement.WorldZ : cell.WorldZ;
            bool placed = map.PlaceTileObject(so, new Vector3(x, 0f, z), placement.Direction, skipBuildCheck: !placement.CheckBuild,
                replaceExisting: !placement.CheckBuild, skipAdjacency: true, placement.Setup, null, out _);
            if (placed || !placement.CheckBuild)
                result.PlacedObjects++;
            else
                result.RefusedPlacements++;
        }

        /// <summary>What stands on the tile a loose item lies on; it may lie up to the tile's edge.</summary>
        internal static IEnumerable<PlacedTileObject> FurnitureAt(TileMap map, Vector3 position)
        {
            position = TileHelper.GetClosestPosition(position);
            foreach (TileLayer layer in new[] { TileLayer.FurnitureBase, TileLayer.FurnitureTop })
            {
                if (map.TryGetTileLocation(layer, position, out ITileLocation location)
                    && location.TryGetPlacedObject(out PlacedTileObject placed) && placed.tileObjectSO != null)
                    yield return placed;
            }
        }

        private static void ReportMissing(string asset, MapImportApplyResult result)
        {
            result.MissingAssets++;
            Log.Warning(typeof(MapImportApplier), "Map import skipping missing asset '{asset}'", Logs.Generic, asset);
        }

        private static void RebuildHostObservers(TileMap map)
        {
            if (InstanceFinder.ServerManager != null
                && InstanceFinder.IsClientStarted
                && InstanceFinder.ClientManager != null)
            {
                NetworkConnection conn = InstanceFinder.ClientManager.Connection;
                if (conn != null && conn.IsValid)
                    InstanceFinder.ServerManager.Objects.RebuildObservers(conn, timedOnly: false);
            }
        }

        public static string WriteUnmappedReport(string path, MapImportPlan plan)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("path,count");
            foreach (KeyValuePair<string, int> pair in plan.UnmappedCounts.OrderByDescending(p => p.Value))
                sb.Append(pair.Key).Append(',').Append(pair.Value).AppendLine();
            File.WriteAllText(path, sb.ToString());
            return path;
        }

        public static string FormatSummary(MapImportPlan plan, MapImportApplyResult apply)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("Map import: cells=").Append(plan.Cells.Count)
                .Append(" floors=").Append(plan.FloorCells)
                .Append(" walls=").Append(plan.WallCells)
                .Append(" windows=").Append(plan.WindowCells)
                .Append(" doors=").Append(plan.DoorCells)
                .Append(" cables=").Append(plan.CablePlacements)
                .Append(" pipes=").Append(plan.PipePlacements)
                .Append(" disposals=").Append(plan.DisposalPlacements)
                .Append(" disposalTerminals=").Append(plan.DisposalTerminalPlacements)
                .Append(" vents=").Append(plan.VentPlacements)
                .Append(" scrubbers=").Append(plan.ScrubberPlacements)
                .Append(" apcs=").Append(plan.ApcPlacements)
                .Append(" lights=").Append(plan.LightPlacements)
                .Append(" lattices=").Append(plan.LatticePlacements)
                .Append(" tables=").Append(plan.TablePlacements)
                .Append(" smes=").Append(plan.SmesPlacements)
                .Append(" furniture=").Append(plan.FurniturePlacements)
                .Append(" overlays=").Append(plan.OverlayPlacements)
                .Append(" wallMounts=").Append(plan.WallMountPlacements)
                .Append(" items=").Append(apply?.PlacedItems ?? 0)
                .Append(" coveredItems=").Append(apply?.CoveredItems ?? 0)
                .Append(" spawns=").Append(apply?.PlacedSpawns ?? 0)
                .Append(" refused=").Append(apply?.RefusedPlacements ?? 0)
                .Append(" skipped=").Append(plan.SkippedCells)
                .Append(" placed=").Append(apply?.PlacedObjects ?? 0)
                .Append(" missingAssets=").Append(apply?.MissingAssets ?? 0)
                .Append(" unmappedTypes=").Append(plan.UnmappedCounts.Count);
            return sb.ToString();
        }
    }
}

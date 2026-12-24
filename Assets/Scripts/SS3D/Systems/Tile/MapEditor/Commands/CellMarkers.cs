using SS3D.Systems.Tile.GasMarkers;
using SS3D.Systems.Tile.MapEditor.Gases;
using SS3D.Systems.Tile.MapEditor.Liquids;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using SS3D.Systems.Tile.SpawnPoints;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Commands
{
    /// <summary>
    /// The spawn points, gas markers, balls of liquid and clouds of gas on a set of grid cells, and how to take them off and put
    /// them back:
    /// <see cref="CellLanding"/> carries them along with the cells they stand on.
    /// </summary>
    internal static class CellMarkers
    {
        public static List<SpawnPointRecord> SpawnPointsIn(MapEditorCommandContext ctx, HashSet<Vector2Int> cells)
        {
            List<SpawnPointRecord> found = new();
            if (ctx.SpawnPoints == null)
                return found;

            foreach (SpawnPointRecord record in ctx.SpawnPoints.Records)
            {
                if (cells.Contains(SpawnPointRegistry.TileKey(record.Position)))
                    found.Add(record);
            }

            return found;
        }

        public static List<GasMarkerRecord> GasMarkersIn(MapEditorCommandContext ctx, HashSet<Vector2Int> cells)
        {
            List<GasMarkerRecord> found = new();
            if (ctx.GasMarkers == null)
                return found;

            foreach (GasMarkerRecord record in ctx.GasMarkers.Records)
            {
                if (cells.Contains(SpawnPointRegistry.TileKey(record.Position)))
                    found.Add(record);
            }

            return found;
        }

        public static List<MapEditorLiquidBall> LiquidsIn(HashSet<Vector2Int> cells)
        {
            List<MapEditorLiquidBall> found = new();
            if (MapEditorLiquids.Current == null)
                return found;

            foreach (MapEditorLiquidBall ball in MapEditorLiquids.Current.ServerBalls())
            {
                if (cells.Contains(SpawnPointRegistry.TileKey(ball.Position)))
                    found.Add(ball);
            }

            return found;
        }

        public static void RemoveLiquids(List<MapEditorLiquidBall> balls)
        {
            foreach (MapEditorLiquidBall ball in balls)
                MapEditorLiquids.Current?.ServerRemoveBall(ball.Position, out _);
        }

        /// <summary>Puts these balls on the map, moved. One that moved has spilled nothing where it is now.</summary>
        public static void PlaceLiquids(List<MapEditorLiquidBall> balls, GridTurn turn)
        {
            foreach (MapEditorLiquidBall ball in balls)
            {
                MapEditorLiquidBall moved = ball;
                moved.Position = turn.Position(ball.Position);
                if (!turn.IsIdentity)
                {
                    moved.Liquids = (MapEditorLiquidPortion[])ball.Liquids.Clone();
                    for (int i = 0; i < moved.Liquids.Length; i++)
                        moved.Liquids[i].Spilled = 0f;
                }

                MapEditorLiquids.Current?.ServerPutBall(moved);
            }
        }

        public static List<MapEditorGasCloud> GasCloudsIn(HashSet<Vector2Int> cells)
        {
            List<MapEditorGasCloud> found = new();
            if (MapEditorGases.Current == null)
                return found;

            foreach (MapEditorGasCloud cloud in MapEditorGases.Current.ServerClouds())
            {
                if (cells.Contains(SpawnPointRegistry.TileKey(cloud.Position)))
                    found.Add(cloud);
            }

            return found;
        }

        public static void RemoveGasClouds(List<MapEditorGasCloud> clouds)
        {
            foreach (MapEditorGasCloud cloud in clouds)
                MapEditorGases.Current?.ServerRemoveCloud(cloud.Position, out _);
        }

        /// <summary>Puts these clouds on the map, moved. One that moved has let nothing go where it is now.</summary>
        public static void PlaceGasClouds(List<MapEditorGasCloud> clouds, GridTurn turn)
        {
            foreach (MapEditorGasCloud cloud in clouds)
            {
                MapEditorGasCloud moved = cloud;
                moved.Position = turn.Position(cloud.Position);
                if (!turn.IsIdentity)
                {
                    moved.Gases = (MapEditorGasPortion[])cloud.Gases.Clone();
                    for (int i = 0; i < moved.Gases.Length; i++)
                        moved.Gases[i].Released = 0f;
                }

                MapEditorGases.Current?.ServerPutCloud(moved);
            }
        }

        /// <summary>Takes these records off the map.</summary>
        public static void Remove(MapEditorCommandContext ctx, List<SpawnPointRecord> spawnPoints, List<GasMarkerRecord> gasMarkers)
        {
            foreach (SpawnPointRecord record in spawnPoints)
                ctx.SpawnPoints.TryClearAt(record.Position, out _);

            foreach (GasMarkerRecord record in gasMarkers)
                ctx.GasMarkers.TryClearAt(record.Position, out _);
        }

        public static SpawnPointRecord Turned(SpawnPointRecord record, GridTurn turn)
        {
            record.Position = turn.Position(record.Position);
            record.Direction = turn.Facing(record.Direction);
            return record;
        }

        public static GasMarkerRecord Turned(GasMarkerRecord record, GridTurn turn)
        {
            record.Position = turn.Position(record.Position);
            return record;
        }

        /// <summary>Puts these records on the map, each where <paramref name="turn"/> takes it from where it was recorded.</summary>
        public static void Place(MapEditorCommandContext ctx, List<SpawnPointRecord> spawnPoints, List<GasMarkerRecord> gasMarkers, GridTurn turn)
        {
            foreach (SpawnPointRecord record in spawnPoints)
                ctx.SpawnPoints?.TryPlace(Turned(record, turn));

            foreach (GasMarkerRecord record in gasMarkers)
                ctx.GasMarkers?.TryPlace(Turned(record, turn));
        }
    }
}

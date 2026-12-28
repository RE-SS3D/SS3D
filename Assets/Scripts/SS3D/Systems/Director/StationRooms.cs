using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Furniture;
using SS3D.Systems.Gravity;
using SS3D.Systems.Health;
using SS3D.Systems.Supermatter;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.SpawnPoints;
using UnityEngine;

namespace SS3D.Systems.Director
{
    /// <summary>Server: the station as events see it when they look for something to hit.</summary>
    public static class StationRooms
    {
        /// <summary>Tiles an event keeps away from the main engine, the nuke and the evacuation dock.</summary>
        private const int KeepAway = 8;

        /// <summary>Tiles round the engine whose rooms, pipes and power it needs: a small event must not end the round.</summary>
        private const int EngineReach = 15;

        private static readonly Vector2Int[] Sides = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

        public static string NameAt(TileCoord tile) => TryRoom(tile, out AreaRecord room) ? room.DisplayName : "no room";

        public static bool TryRoom(TileCoord tile, out AreaRecord room)
        {
            room = null;
            return SubSystems.TryGet(out AreaSubSystem areas) && areas.TryGetAreaForTile(tile, out room);
        }

        /// <summary>How many tiles the room <paramref name="tile"/> is in has round it, counted up to <paramref name="most"/>; 0 in no room.</summary>
        public static int CountTiles(TileCoord tile, int most)
        {
            if (!TryRoom(tile, out AreaRecord room))
            {
                return 0;
            }

            HashSet<TileCoord> counted = new() { tile };
            Queue<TileCoord> open = new();
            open.Enqueue(tile);
            while (open.Count > 0 && counted.Count < most)
            {
                TileCoord at = open.Dequeue();
                foreach (Vector2Int side in Sides)
                {
                    TileCoord next = at.Offset(side);
                    if (!counted.Contains(next) && counted.Count < most && TryRoom(next, out AreaRecord its) && its == room)
                    {
                        counted.Add(next);
                        open.Enqueue(next);
                    }
                }
            }

            return counted.Count;
        }

        /// <summary>A room people work in: not a hallway or maintenance.</summary>
        public static bool IsWorkplace(AreaRecord room) => room != null && room.ParentTag is not ("Maintenance" or "Hallways");

        public static bool IsMaintenance(AreaRecord room) => room != null && room.ParentTag == "Maintenance";

        /// <summary>Near the main engine, or in a gravity generator's room.</summary>
        public static bool IsCritical(TileCoord tile) => IsNearEngine(tile) || (TryRoom(tile, out AreaRecord room) && HasGravityGenerator(room));

        /// <summary>A room whose power the main engine or gravity needs. Asked by room: the wall its APC hangs on may belong to another.</summary>
        public static bool NeedsItsPower(AreaRecord room) => HasGravityGenerator(room) || (room.Apc != null && IsNearEngine(room.Apc.OriginTile));

        private static bool IsNearEngine(TileCoord tile)
        {
            foreach (SupermatterCrystal crystal in SceneRegistry<SupermatterCrystal>.All)
            {
                if (IsWithin(tile, TileMaps.TileOf(crystal.transform), EngineReach))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasGravityGenerator(AreaRecord room)
        {
            foreach (GravityGenerator generator in SceneRegistry<GravityGenerator>.All)
            {
                if (TryRoom(TileMaps.TileOf(generator.transform), out AreaRecord its) && room == its)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Tiles nothing from outside may land near.</summary>
        public static List<TileCoord> Protected()
        {
            List<TileCoord> tiles = new();
            foreach (SupermatterCrystal crystal in SceneRegistry<SupermatterCrystal>.All)
            {
                tiles.Add(TileMaps.TileOf(crystal.transform));
            }

            foreach (Nuke nuke in SceneRegistry<Nuke>.All)
            {
                tiles.Add(TileMaps.TileUnder(nuke.transform.position));
            }

            if (SubSystems.TryGet(out TileSubSystem station) && station.SpawnPoints != null)
            {
                foreach (SpawnPointRecord spawn in station.SpawnPoints.Records)
                {
                    if (spawn.Kind == SpawnPointKind.EvacDock)
                    {
                        tiles.Add(TileCoord.At(spawn.Position, TileMapRegistry.StationId));
                    }
                }
            }

            return tiles;
        }

        public static bool IsProtected(TileCoord tile, List<TileCoord> protectedTiles)
        {
            foreach (TileCoord each in protectedTiles)
            {
                if (IsWithin(tile, each, KeepAway))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Where the living are.</summary>
        public static List<Vector3> People()
        {
            List<Vector3> people = new();
            foreach (HumanHealthController body in HumanHealthController.ServerInstances)
            {
                if (body != null && body.IsSpawned && body.Snapshot.State != HealthState.Dead)
                {
                    people.Add(body.transform.position);
                }
            }

            return people;
        }

        /// <summary>Puts <paramref name="list"/> in a random order.</summary>
        public static void Shuffle<T>(List<T> list, System.Random random)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int other = random.Next(i + 1);
                (list[i], list[other]) = (list[other], list[i]);
            }
        }

        private static bool IsWithin(TileCoord a, TileCoord b, int tiles) =>
            a.MapId == b.MapId && Math.Max(Math.Abs(a.Grid.x - b.Grid.x), Math.Abs(a.Grid.y - b.Grid.y)) <= tiles;
    }
}

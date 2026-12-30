using SS3D.Systems.Tile.MapImport.Dmm;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport
{
    /// <summary>
    /// What fills a cell once <see cref="MapImportPlanner"/> has its shell, pipes and furniture: firelocks and panes, wall
    /// mounts, loose items and spawn markers. Any number share a cell.
    /// </summary>
    public static class MapImportFixtures
    {
        /// <summary>How far above what it lands on a loose item starts.</summary>
        private const float ItemDrop = 0.15f;

        /// <summary>How far from the middle of the tile an item may lie, so a pile doesn't start inside itself.</summary>
        private const float ItemSpread = 0.3f;

        public static void AddTo(MapImportPlan plan, MapImportCellPlan cellPlan, DmmCell cell, Ss13TypeMapper mapper,
            IReadOnlyDictionary<(int X, int Y), MapImportKind> structuralKinds)
        {
            structuralKinds.TryGetValue((cell.X, cell.Y), out MapImportKind structural);
            bool solid = structural is MapImportKind.Wall or MapImportKind.Window;
            HashSet<(string, Direction)> placed = new HashSet<(string, Direction)>();
            bool hasSpawn = false;

            for (int i = 0; i < cell.Atoms.Count; i++)
            {
                DmmAtom atom = cell.Atoms[i];

                // The planner has counted the unmapped ones.
                if (!mapper.TryMatch(atom.Path, out Ss13TypeMatch match, recordUnmapped: false))
                    continue;

                switch (match.Kind)
                {
                    case MapImportKind.Overlay when !solid:
                    {
                        // A firelock without a facing stands across its passage, as an airlock does.
                        if (!MapImportDirection.TryResolveExplicit(atom, out Direction facing))
                            facing = MapImportDirection.InferDoorDirection(cell.X, cell.Y, structuralKinds);
                        string so = Pick(match.SoName, cell, i);
                        if (placed.Add((so, facing)))
                        {
                            cellPlan.Placements.Add(new MapImportPlacement { SoName = so, Direction = facing, CheckBuild = true });
                            plan.OverlayPlacements++;
                        }
                        else
                        {
                            mapper.RecordUnmapped(atom.Path);
                        }

                        break;
                    }
                    case MapImportKind.WallMount:
                    {
                        // Without a facing there is no telling which wall it hangs on.
                        if (!MapImportDirection.TryResolveExplicit(atom, out Direction towardWall))
                        {
                            mapper.RecordUnmapped(atom.Path);
                            break;
                        }

                        MapImportPlacement mount = MapImportPlanner.CreateWallMountPlacement(Pick(match.SoName, cell, i),
                            towardWall, cellPlan.WorldX, cellPlan.WorldZ);
                        mount.CheckBuild = true;
                        cellPlan.Placements.Add(mount);
                        plan.WallMountPlacements++;
                        break;
                    }
                    case MapImportKind.Item when !solid:
                        AddItem(plan, cellPlan, cell, match, i);
                        break;
                    case MapImportKind.SpawnPoint when !solid && !hasSpawn:
                        plan.Spawns.Add(new MapImportSpawn(match.SoName, new Vector3(cellPlan.WorldX, 0f, cellPlan.WorldZ)));
                        hasSpawn = true;
                        break;

                    // A wall or a window has its cell to itself, and a tile keeps one spawn point.
                    case MapImportKind.Overlay or MapImportKind.Item or MapImportKind.SpawnPoint:
                    case MapImportKind.Door when solid:
                        mapper.RecordUnmapped(atom.Path);
                        break;
                }
            }
        }

        /// <summary>One of a type map entry's <c>A|B|C</c> names, always the same one for the same atom.</summary>
        public static string Pick(string names, DmmCell cell, int atom)
        {
            if (names == null || names.IndexOf('|') < 0)
                return names;

            string[] choices = names.Split('|');
            return choices[Hash(cell.X, cell.Y, atom) % choices.Length];
        }

        /// <summary>
        /// Whether a loose item has room on a tile with <paramref name="furniture"/> on it, and how far up: on a table's top,
        /// but not inside a locker, a crate or a machine. Asked once the furniture stands, so its order in the cell doesn't matter.
        /// </summary>
        public static bool TryRest(IEnumerable<TileObjectSo> furniture, out float height)
        {
            height = 0f;
            foreach (TileObjectSo so in furniture)
            {
                if (so.surfaceHeight > 0f)
                    height = Mathf.Max(height, so.surfaceHeight);
                else if (so.blocksWalkers)
                    return false;
            }

            return true;
        }

        /// <summary>
        /// How high this furniture is solid, in metres above the floor it stands on. An item starts above that and falls
        /// beside it at worst: one that starts inside an office chair is flung up to 7 m (simulated, 2026-12-27).
        /// </summary>
        public static float SolidTopOf(GameObject furniture)
        {
            float top = 0f;
            foreach (Collider collider in furniture.GetComponentsInChildren<Collider>())
            {
                if (collider.enabled && !collider.isTrigger)
                    top = Mathf.Max(top, collider.bounds.max.y - furniture.transform.position.y);
            }

            return top;
        }

        private static void AddItem(MapImportPlan plan, MapImportCellPlan cellPlan, DmmCell cell, Ss13TypeMatch match, int atom)
        {
            int hash = Hash(cell.X, cell.Y, atom);
            float x = (((hash % 101) / 50f) - 1f) * ItemSpread;
            float z = ((((hash / 101) % 101) / 50f) - 1f) * ItemSpread;
            plan.Items.Add(new MapImportItem
            {
                SoName = Pick(match.SoName, cell, atom),
                Position = new Vector3(cellPlan.WorldX + x, ItemDrop, cellPlan.WorldZ + z),
                Yaw = hash % 360,
            });
        }

        private static int Hash(int x, int y, int atom)
        {
            unchecked
            {
                uint hash = ((uint)x * 73856093u) ^ ((uint)y * 19349663u) ^ ((uint)atom * 83492791u);
                hash ^= hash >> 13;
                hash *= 0x5bd1e995u;
                hash ^= hash >> 15;
                return (int)(hash & 0x7fffffff);
            }
        }
    }
}

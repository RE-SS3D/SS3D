#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// What floor liquid lies on, found with raycasts: the floor under each drawn cell's middle (a batched ray straight down
    /// from a little over the expected floor), the floor under a pour, and solid surfaces for splats. Liquid lies only on
    /// the floor (<see cref="IsFloor"/>): its rays look past whatever stands on it, a vent, a cart, a machine, so a pool
    /// runs under them rather than over. Splats land on anything solid but items and bodies, so a splat never hangs where
    /// an item was. Items are told apart by layer, and those on another layer (some organs, a severed head) by being
    /// loose: see <see cref="IsLoose"/>.
    /// </summary>
    internal static class FloorLiquidGround
    {
        // The down ray starts this far over the expected floor and reaches this far: floors a little above or below it count.
        private const float RayAbove = 0.35f;
        private const float RayLength = 0.9f;

        // Degrees from flat a surface may lean, and metres it may stand over the floor (a grate, a mat), and still count as it.
        private const float MostLean = 10f;
        private const float OverFloor = 0.12f;

        // Times a cell's ray looks again past something on the floor (a vent, then a pipe under it, and so on).
        private const int MostLooks = 4;

        // Each collider the rays have met, and whether it is floor.
        private static readonly Dictionary<Collider, bool> Floors = new();
        private static readonly List<Collider> Gone = new();

        /// <summary>Tile colliders kept before the destroyed ones (broken walls, a changed map) are dropped.</summary>
        private const int MostFloors = 8192;

        // The cell each of the rays still looking is for.
        private static readonly int[] Looking = new int[FloorLiquidCells.CellCount];

        private static int _mask;

        /// <summary>What liquid lies on and stops against: everything but bodies, items, triggers and the unseen layers.</summary>
        public static int Mask
        {
            get
            {
                if (_mask == 0)
                {
                    _mask = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("TransparentFX", "Ignore Raycast", "UI", "Water",
                        "Items", "Characters", "BodyParts", "StationCeiling", "VisionOccluder");
                }

                return _mask;
            }
        }

        /// <summary>
        /// The floor under a point, if there is one within a metre or so; liquid poured there lands on it, not on a vent,
        /// a chair seat or a cart that stands over it.
        /// </summary>
        public static bool TryFloorUnder(Vector3 point, out float floor)
        {
            Vector3 from = point + Vector3.up * 0.5f;
            float length = 2.5f;
            for (int tries = 0; tries < MostLooks + 2; tries++)
            {
                if (!Physics.Raycast(from, Vector3.down, out RaycastHit hit, length, Mask, QueryTriggerInteraction.Ignore))
                {
                    break;
                }

                if (IsFloor(hit.collider))
                {
                    floor = hit.point.y;
                    return true;
                }

                float past = hit.distance + 0.002f;
                from += Vector3.down * past;
                length -= past;
                if (length <= 0f)
                {
                    break;
                }
            }

            floor = 0f;
            return false;
        }

        /// <summary>
        /// Whether a place someone points at is the floor itself, not a table or a crate over it, and not a wall.
        /// </summary>
        public static bool IsFloorAt(Vector3 point, Vector3 normal)
        {
            return Vector3.Angle(normal, Vector3.up) <= MostLean
                   && TryFloorUnder(point, out float floor) && Mathf.Abs(point.y - floor) <= OverFloor;
        }

        /// <summary>
        /// Floor liquid lies on: a placed plenum, or a turf that isn't a wall or a door. Not whatever stands on the floor.
        /// </summary>
        public static bool IsFloor(Collider collider)
        {
            if (collider == null)
            {
                return false;
            }

            if (Floors.TryGetValue(collider, out bool floor))
            {
                return floor;
            }

            PlacedTileObject placed = collider.GetComponentInParent<PlacedTileObject>();
            floor = placed != null && IsFloor(placed);

            // Only the map's colliders are kept: bodies, parts and items come and go, and keeping theirs held every
            // gibbed part's collider for the round.
            if (placed != null)
            {
                if (Floors.Count >= MostFloors)
                {
                    ForgetDestroyed();
                }

                Floors[collider] = floor;
            }

            return floor;
        }

        /// <summary>As <see cref="IsFloor(Collider)"/>, of a tile object.</summary>
        public static bool IsFloor(PlacedTileObject placed)
        {
            return placed.Layer == TileLayer.Plenum
                   || (placed.Layer == TileLayer.Turf && placed.GenericType != TileObjectGenericType.Wall
                       && placed.GenericType != TileObjectGenericType.Door);
        }

        private static void ForgetDestroyed()
        {
            Gone.Clear();
            foreach (Collider known in Floors.Keys)
            {
                if (known == null)
                {
                    Gone.Add(known);
                }
            }

            foreach (Collider gone in Gone)
            {
                Floors.Remove(gone);
            }

            Gone.Clear();
            if (Floors.Count >= MostFloors)
            {
                Floors.Clear();
            }
        }

        /// <summary>Forgets which colliders are floor (play stops, the map changes).</summary>
        public static void Forget()
        {
            Floors.Clear();
        }

        /// <summary>
        /// An item lying about, on whatever layer: liquid runs under it and nothing splats onto it, or the splat or the
        /// floor under it would stay put in the air when it is picked up or rolls away.
        /// </summary>
        public static bool IsLoose(Collider collider)
        {
            Rigidbody body = collider != null ? collider.attachedRigidbody : null;
            // An item's own bones (a severed arm's forearm) are bodies of their own under it.
            return body != null && body.GetComponentInParent<Item>() != null;
        }

        /// <summary>A ray against what splats land on (<see cref="Mask"/>), through anything <see cref="IsLoose"/>.</summary>
        public static bool RaycastSolid(Vector3 from, Vector3 direction, float length, out RaycastHit hit)
        {
            for (int tries = 0; tries < 4; tries++)
            {
                if (!Physics.Raycast(from, direction, out hit, length, Mask, QueryTriggerInteraction.Ignore))
                {
                    return false;
                }

                if (!IsLoose(hit.collider))
                {
                    return true;
                }

                float past = hit.distance + 0.002f;
                from += direction * past;
                length -= past;
                if (length <= 0f)
                {
                    break;
                }
            }

            hit = default;
            return false;
        }

        /// <summary>
        /// Fills the ground of a floor tile's drawn cells (FloorLiquidCells.Side square), its floor expected near <paramref name="floorY"/>:
        /// <see cref="FloorLiquidCells.NoGround"/> where there is none. A ray that meets something on the floor looks
        /// again from just under where it met it, all such rays in one batch, so a vent or a cart costs a batch or two.
        /// </summary>
        public static void Sample(TileCoord tile, float floorY, NativeArray<float> ground)
        {
            const int count = FloorLiquidCells.CellCount;
            QueryParameters query = new(Mask, false, QueryTriggerInteraction.Ignore, false);

            MapFrame frame = TileMaps.FrameOf(tile.MapId);
            NativeArray<RaycastCommand> rays = new(count, Allocator.TempJob);
            NativeArray<RaycastHit> hits = new(count, Allocator.TempJob);
            for (int cell = 0; cell < count; cell++)
            {
                rays[cell] = new RaycastCommand(frame.ToWorld(CellMiddle(tile.Grid, cell, floorY + RayAbove)), Vector3.down, query, RayLength);
                Looking[cell] = cell;
                ground[cell] = FloorLiquidCells.NoGround;
            }

            int looking = count;
            for (int look = 0; look < MostLooks && looking > 0; look++)
            {
                RaycastCommand.ScheduleBatch(rays.GetSubArray(0, looking), hits.GetSubArray(0, looking), 32, 1).Complete();

                // The rays that look again move to the front; each is read before any is written over it.
                int again = 0;
                for (int i = 0; i < looking; i++)
                {
                    RaycastHit hit = hits[i];
                    if (!IsHit(hit))
                    {
                        continue;
                    }

                    int cell = Looking[i];
                    if (IsFloor(hit.collider))
                    {
                        ground[cell] = hit.point.y;
                        continue;
                    }

                    RaycastCommand ray = rays[i];
                    float past = hit.distance + 0.002f;
                    if (ray.distance - past <= 0f)
                    {
                        continue;
                    }

                    Looking[again] = cell;
                    rays[again] = new RaycastCommand(ray.from + Vector3.down * past, Vector3.down, query, ray.distance - past);
                    again++;
                }

                looking = again;
            }

            rays.Dispose();
            hits.Dispose();
        }

        // A tile's cells run from its −X−Z corner, half a metre from its middle.
        private static Vector3 CellMiddle(Vector2Int tile, int cell, float y)
        {
            int x = cell % FloorLiquidCells.Side;
            int z = cell / FloorLiquidCells.Side;
            return new Vector3(tile.x - 0.5f + (x + 0.5f) * FloorLiquidCells.CellSize, y,
                tile.y - 0.5f + (z + 0.5f) * FloorLiquidCells.CellSize);
        }

        // A batched ray that hit nothing leaves its hit zeroed; one that hit always has a normal.
        private static bool IsHit(RaycastHit hit)
        {
            return hit.normal.sqrMagnitude > 0.5f;
        }
    }
}

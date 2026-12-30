using System.Collections.Generic;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Construction;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Interactions;
using SS3D.Systems.Tile;
using SS3D.Systems.Vision;
using UnityEngine;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>
    /// /tg/'s rules for laying conveyor belts and putting down their lever (<c>stack/conveyor</c>,
    /// <c>conveyor_switch_construct</c>). A belt can't go under its builder's feet, and steel used on a belt lays the next one
    /// with the same number. A lever takes the belts in its builder's sight that no lever works yet, and can't go down without
    /// one. Belts and levers are built straight from sheets here, so what /tg/ does with the loose parts happens as the lever
    /// is placed.
    /// </summary>
    internal static class ConveyorBuilding
    {
        /// <summary>/tg/ <c>view()</c>: seven tiles each way.</summary>
        private const float View = 7.5f;
        private const float EyeHeight = 1.2f;

        /// <summary>Why a belt can't go on <paramref name="floor"/>; null when it can.</summary>
        public static string BeltRefusal(PlacedTileObject floor, Transform builder) =>
            TileRelocation.CellAt(TileMaps.MapOf(floor), builder.position) == floor.WorldOrigin ? ActionMessageKeys.ConveyorUnderSelf : null;

        /// <summary>Why a lever can't go on <paramref name="floor"/>; null when it can.</summary>
        public static string LeverRefusal(PlacedTileObject floor, Transform builder) =>
            FreeBelts(builder.position, floor.MapId).Count == 0 ? ActionMessageKeys.ConveyorNoBelts : null;

        /// <summary>
        /// Server: a lever just built takes its belts. Belts whose lever was pried up keep their number, so a new one there
        /// works the whole line again, as /tg/'s loose switch does.
        /// </summary>
        public static void ServerLeverBuilt(PlacedTileObject floor, Transform builder)
        {
            if (builder == null
                || !ConveyorBelt.TryGetAt(TileMaps.CentreOf(new TileCoord(floor.MapId, floor.WorldOrigin)), floor.MapId, out ConveyorLever lever))
            {
                return;
            }

            List<MachineLink> belts = FreeBelts(builder.position, floor.MapId);
            MachineLink link = lever.GetComponent<MachineLink>();
            int id = 0;
            foreach (MachineLink belt in belts)
            {
                id = id == 0 ? belt.Id : id;
            }

            id = id == 0 ? link.UnusedId() : id;
            link.Set(id);
            foreach (MachineLink belt in belts)
            {
                belt.Set(id);
            }
        }

        /// <summary>Server: lays the next belt where <paramref name="belt"/> sends things, turned that way and with its number.</summary>
        public static void ServerExtend(ConveyorBelt belt, InteractionEvent use)
        {
            PlacedTileObject placed = belt.GetComponent<PlacedTileObject>();
            Direction way = belt.Forwards;
            Vector2Int next = placed.WorldOrigin + TileHelper.CoordinateDifferenceInFrontFacingDirection(way);
            if (TileMaps.MapOf(placed) == null || !SubSystems.TryGet(out TileSubSystem tiles))
            {
                return;
            }

            if (ConveyorBelt.TryGetAt(TileMaps.CentreOf(new TileCoord(placed.MapId, next)), placed.MapId, out ConveyorBelt _))
            {
                Refuse(use, ActionMessageKeys.ConveyorOnBelt);
                return;
            }

            PlacedTileObject laid = NextInLine.ServerLay(tiles, placed, next, way, use);
            if (laid == null)
            {
                Refuse(use, ActionMessageKeys.ConveyorNoFloor);
                return;
            }

            laid.GetComponent<MachineLink>().Set(belt.GetComponent<MachineLink>().Id);
        }

        private static void Refuse(InteractionEvent use, string why)
        {
            if (SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Warn(why, InteractionActor.Of(use));
            }
        }

        /// <summary>The belts in sight from <paramref name="from"/> that no lever on their map works.</summary>
        private static List<MachineLink> FreeBelts(Vector3 from, int map)
        {
            HashSet<int> worked = new();
            IReadOnlyList<MachineLink> all = SceneRegistry<MachineLink>.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Id != 0 && all[i].TryGetComponent(out ConveyorLever _) && all[i].Map == map)
                {
                    worked.Add(all[i].Id);
                }
            }

            List<MachineLink> free = new();
            Vector3 eyes = Vector3.up * EyeHeight;
            for (int i = 0; i < all.Count; i++)
            {
                Vector3 off = all[i].transform.position - from;
                if (Mathf.Abs(off.x) <= View && Mathf.Abs(off.z) <= View && !worked.Contains(all[i].Id)
                    && all[i].TryGetComponent(out ConveyorBelt _) && all[i].Map == map
                    && VisionLineOfSight.HasSight(from + eyes, all[i].transform.position + eyes))
                {
                    free.Add(all[i]);
                }
            }

            return free;
        }
    }
}

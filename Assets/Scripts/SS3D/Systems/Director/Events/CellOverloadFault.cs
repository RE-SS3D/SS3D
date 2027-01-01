using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Audio;
using SS3D.Systems.Electricity;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;
using Random = System.Random;

namespace SS3D.Systems.Director.Events
{
    /// <summary>
    /// The power cell of one room's APC overcharges: it whines, then sparks and smokes, then bursts (event-director.md §5). Pulled
    /// out it goes on, so it can be carried off or thrown. Only the cell is lost, never the APC: that can't be repaired yet.
    /// </summary>
    public sealed class CellOverloadFault : IStationFault
    {
        /// <summary>It only whines until then.</summary>
        public const float SparksAfter = 30f;

        public const float BurstsAfter = 60f;

        private const float WhineSeconds = 5f;
        private const float SparkSeconds = 3f;

        // An APC holds 20 (BreakableDevice): from the tile in front of it, the blast dents the casing and no more.
        private const float SocketYield = 30f;
        private const float SocketFalloff = 15f;

        // Loose, there is no casing round it (as ContainerBlast).
        private const float LooseYield = 45f;
        private const float LooseFalloff = 20f;

        public bool TryPlan(in StationReading reading, Random random, out EventPlan plan, out string whyNot)
        {
            List<AreaRecord> rooms = new();
            if (SubSystems.TryGet(out AreaSubSystem areas))
            {
                foreach (AreaRecord room in areas.GetAllAreas())
                {
                    if (SocketOf(room) is { Cell: { Percent: > 0, IsInfinite: false } } && room.Apc.OriginTile.MapId == TileMapRegistry.StationId
                        && StationRooms.IsWorkplace(room) && !StationRooms.NeedsItsPower(room))
                    {
                        rooms.Add(room);
                    }
                }
            }

            if (rooms.Count == 0)
            {
                plan = null;
                whyNot = "no APC with a charged cell";
                return false;
            }

            AreaRecord picked = rooms[random.Next(rooms.Count)];
            plan = new CellPlan(SocketOf(picked), picked.Apc.OriginTile, picked.DisplayName);
            whyNot = null;
            return true;
        }

        public string Start(EventPlan plan)
        {
            CellPlan overload = (CellPlan)plan;
            if (overload.Cell == null || overload.Socket is not Component socket || socket == null || overload.Socket.Cell != overload.Cell)
            {
                return "its cell is gone";
            }

            Whine(overload, 0f);
            return null;
        }

        public void Step(EventPlan plan, float seconds)
        {
            CellPlan overload = (CellPlan)plan;
            if (overload.Cell == null)
            {
                return;
            }

            if (seconds >= BurstsAfter)
            {
                Burst(overload);
                return;
            }

            if (seconds >= overload.NextWhine)
            {
                Whine(overload, seconds);
            }

            if (seconds >= SparksAfter && seconds >= overload.NextSpark)
            {
                overload.NextSpark = seconds + SparkSeconds;
                HazardSubSystem.ServerSpark(PositionOf(overload), InSocket(overload) ? (Component)overload.Socket : overload.Cell);
            }
        }

        // Gone, and the room has another, or no APC to put one in.
        public bool IsOver(EventPlan plan)
        {
            CellPlan overload = (CellPlan)plan;
            return overload.Cell == null && (overload.Socket is not Component socket || socket == null || overload.Socket.Cell != null);
        }

        // On the APC's cover, not on its controller.
        private static IPowerCellSocket SocketOf(AreaRecord room) =>
            room.Apc is Component apc && apc != null && apc.TryGetComponent(out IPowerCellSocket socket) ? socket : null;

        private static bool InSocket(CellPlan overload) => overload.Socket is Component socket && socket != null && overload.Socket.Cell == overload.Cell;

        /// <summary>Carried or stowed, a cell is where the one who has it is.</summary>
        private static Vector3 PositionOf(CellPlan overload)
        {
            if (InSocket(overload))
            {
                return ((Component)overload.Socket).transform.position;
            }

            return overload.Cell.TryGetComponent(out Item item) && item.Container != null
                ? item.Container.transform.position : overload.Cell.transform.position;
        }

        private static void Whine(CellPlan overload, float seconds)
        {
            overload.NextWhine = seconds + WhineSeconds;
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                float share = seconds / BurstsAfter;
                audio.PlayAudioSource(AudioType.Sfx, ElectricalHazardAudioTrackIds.CellWhine, PositionOf(overload), null, false,
                    Mathf.Lerp(0.35f, 1f, share), Mathf.Lerp(0.8f, 1.35f, share), 1.5f, 16f);
            }
        }

        private static void Burst(CellPlan overload)
        {
            bool inSocket = InSocket(overload);
            Vector3 position = PositionOf(overload);

            // An APC hangs on its wall's tile, which holds no air: it bursts into the room it faces.
            TileCoord tile = MapPoint.Near(inSocket ? Sparks.AirPosition((Component)overload.Socket, position) : position).Tile;
            Item item = overload.Cell.GetComponent<Item>();
            overload.Cell = null;
            ItemLifecycle.ServerDelete(item);
            if (SubSystems.TryGet(out StructuralDamageSubSystem structures))
            {
                structures.QueueBlast(tile, inSocket ? SocketYield : LooseYield, inSocket ? SocketFalloff : LooseFalloff, smallSound: true);
            }
        }

        private sealed class CellPlan : EventPlan
        {
            public CellPlan(IPowerCellSocket socket, TileCoord tile, string where)
                : base(tile, where, "overcharges the cell of its APC")
            {
                Socket = socket;
                Cell = socket.Cell;
            }

            public IPowerCellSocket Socket { get; }

            /// <summary>Null once it burst.</summary>
            public PowerCellItem Cell { get; set; }

            public float NextWhine { get; set; }

            public float NextSpark { get; set; }
        }
    }
}

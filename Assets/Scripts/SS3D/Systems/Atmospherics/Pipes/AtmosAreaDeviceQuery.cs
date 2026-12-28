using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Area;
using System;
using System.Collections.Generic;

namespace SS3D.Systems.Atmospherics.Pipes
{
    public enum AtmosAreaPortKind
    {
        Vent = 0,
        Scrubber = 1,
    }

    /// <summary>One vent or scrubber as its air alarm lists it; the fields of the other kind stay default.</summary>
    public struct AtmosAreaPortRecord
    {
        public int ObjectId;
        public AtmosAreaPortKind Kind;
        public string Name;
        public bool Powered;

        public int TargetKpa;
        public bool ChecksRoom;
        public bool ChecksLine;
        public int LineMinimumKpa;
        public bool Overclocked;
        public int FanWearPercent;
        public bool FanBroken;

        public bool FilterO2;
        public bool FilterN2;
        public bool FilterCo2;
        public bool FilterToxins;
        public bool Siphons;
        public bool Wide;
        public int FlowRate;

        /// <summary>Pressure on the device's tile, kPa.</summary>
        public float RoomKpa;

        /// <summary>Pressure in the line it draws on, kPa; NaN with no line.</summary>
        public float LineKpa;
    }

    /// <summary>
    /// Discovers vents and scrubbers that belong to an APC flood-filled area.
    /// Uses <see cref="AtmosSubSystem"/>'s mutation-driven area→port index — does not
    /// scan the full port registry or re-resolve area membership per query.
    /// </summary>
    public static class AtmosAreaDeviceQuery
    {
        public static bool TryCollectAreaPorts(AreaId areaId, List<AtmosAreaPortRecord> results)
        {
            if (results == null || areaId.IsNone)
            {
                return false;
            }

            results.Clear();
            if (!SubSystems.TryGet(out AtmosSubSystem atmosSubSystem)
                || !SubSystems.TryGet(out AreaSubSystem areaSubSystem))
            {
                return false;
            }

            IReadOnlyList<(AtmosPortControllerBase Port, AtmosAreaPortKind Kind)> ports =
                atmosSubSystem.GetIndexedPortsForArea(areaId);

            string areaDisplayName = null;
            if (areaSubSystem.TryGetArea(areaId, out AreaRecord areaRecord))
            {
                areaDisplayName = areaRecord.DisplayName;
            }

            for (int i = 0; i < ports.Count; i++)
            {
                (AtmosPortControllerBase controller, AtmosAreaPortKind kind) = ports[i];
                if (controller == null
                    || controller is not NetworkBehaviour networkBehaviour
                    || networkBehaviour.NetworkObject == null)
                {
                    continue;
                }

                results.Add(BuildRecord(
                    controller,
                    kind,
                    networkBehaviour.NetworkObject.ObjectId,
                    areaDisplayName));
            }

            results.Sort(CompareRecords);
            return results.Count > 0;
        }

        public static void ForEachAreaPort(AreaId areaId, Action<AtmosPortControllerBase, AtmosAreaPortKind> action)
        {
            if (action == null || areaId.IsNone)
            {
                return;
            }

            if (!SubSystems.TryGet(out AtmosSubSystem atmosSubSystem))
            {
                return;
            }

            IReadOnlyList<(AtmosPortControllerBase Port, AtmosAreaPortKind Kind)> ports =
                atmosSubSystem.GetIndexedPortsForArea(areaId);

            for (int i = 0; i < ports.Count; i++)
            {
                (AtmosPortControllerBase controller, AtmosAreaPortKind kind) = ports[i];
                if (controller != null)
                {
                    action(controller, kind);
                }
            }
        }

        public static bool TryResolvePort(int objectId, out AtmosPortControllerBase controller, out AtmosAreaPortKind kind)
        {
            controller = null;
            kind = default;

            if (!SubSystems.TryGet(out AtmosSubSystem atmosSubSystem))
            {
                return false;
            }

            AtmosPortControllerBase resolvedController = null;
            AtmosAreaPortKind resolvedKind = default;
            bool found = false;

            atmosSubSystem.PortRegistry.ForEachPort(port =>
            {
                if (found || port is not AtmosPortControllerBase candidate)
                {
                    return;
                }

                if (candidate is not NetworkBehaviour networkBehaviour
                    || networkBehaviour.NetworkObject == null
                    || networkBehaviour.NetworkObject.ObjectId != objectId)
                {
                    return;
                }

                if (AtmosAreaPortIndex.KindOf(candidate) is not { } candidateKind)
                {
                    return;
                }

                resolvedKind = candidateKind;
                resolvedController = candidate;
                found = true;
            });

            if (!found)
            {
                return false;
            }

            controller = resolvedController;
            kind = resolvedKind;
            return true;
        }

        private static AtmosAreaPortRecord BuildRecord(
            AtmosPortControllerBase controller,
            AtmosAreaPortKind kind,
            int objectId,
            string areaDisplayName)
        {
            bool hasLine = controller.GetPressures(out float roomKpa, out float lineKpa);
            AtmosAreaPortRecord record = new()
            {
                ObjectId = objectId,
                Kind = kind,
                Name = FormatDeviceName(kind == AtmosAreaPortKind.Vent, areaDisplayName),
                Powered = controller.IsEnabled,
                RoomKpa = roomKpa,
                LineKpa = hasLine ? lineKpa : float.NaN,
            };

            if (controller is VentController vent)
            {
                record.TargetKpa = vent.TargetPressureKpa;
                record.ChecksRoom = vent.ChecksRoom;
                record.ChecksLine = vent.ChecksLine;
                record.LineMinimumKpa = vent.LineMinimumKpa;
                record.Overclocked = vent.IsOverclocked;
                record.FanWearPercent = vent.FanWearPercent;
                record.FanBroken = vent.IsBroken;
            }
            else if (controller is ScrubberController scrubber)
            {
                scrubber.GetFilterStates(out record.FilterO2, out record.FilterN2, out record.FilterCo2, out record.FilterToxins);
                record.Siphons = scrubber.Siphons;
                record.Wide = scrubber.IsWide;
                record.FlowRate = scrubber.FlowRate;
            }

            return record;
        }

        private static string FormatDeviceName(bool isVent, string areaDisplayName)
        {
            string kind = isVent ? "Vent" : "Scrubber";
            if (!string.IsNullOrWhiteSpace(areaDisplayName))
            {
                return $"{kind} — {areaDisplayName}";
            }

            return kind;
        }

        private static int CompareRecords(AtmosAreaPortRecord left, AtmosAreaPortRecord right)
        {
            int byId = left.ObjectId.CompareTo(right.ObjectId);
            return byId != 0 ? byId : string.CompareOrdinal(left.Name, right.Name);
        }
    }
}

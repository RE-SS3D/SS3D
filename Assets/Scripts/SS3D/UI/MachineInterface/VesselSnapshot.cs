using System.Collections.Generic;
using FishNet.Serializing;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>The vessel in a chemistry machine's slot, as its panel shows it: names and colours travel with it.</summary>
    public struct VesselSnapshot
    {
        public bool Has;

        public string Name;

        public float CapacityMl;

        public float VolumeMl;

        public float Kelvin;

        public DispenserReagentRow[] Contents;

        public static VesselSnapshot Of(SubstanceContainer vessel)
        {
            if (vessel == null)
            {
                return new VesselSnapshot { Contents = System.Array.Empty<DispenserReagentRow>() };
            }

            Item item = vessel.GetComponent<Item>();
            return new VesselSnapshot
            {
                Has = true,
                Name = item != null ? item.Name : vessel.name,
                CapacityMl = vessel.CapacityMl,
                VolumeMl = vessel.CurrentVolumeMl,
                Kelvin = vessel.TemperatureKelvin,
                Contents = ContentsOf(vessel),
            };
        }

        /// <summary>What <paramref name="vessel"/> holds, a row for each reagent.</summary>
        public static DispenserReagentRow[] ContentsOf(SubstanceContainer vessel)
        {
            ReagentRegistry registry = SubstancesSubSystem.CurrentRegistry;
            var rows = new List<DispenserReagentRow>(vessel.Entries.Count);
            foreach (MixtureEntry entry in vessel.Entries)
            {
                if (entry.VolumeMl > SubstanceConstants.VolumeEpsilonMl)
                {
                    DispenserReagentRow row = Row(registry, entry.Reagent);
                    row.Ml = entry.VolumeMl;
                    rows.Add(row);
                }
            }

            return rows.ToArray();
        }

        /// <summary>A reagent's name and colour, opaque.</summary>
        public static DispenserReagentRow Row(ReagentRegistry registry, ushort reagent)
        {
            ReagentDefinition definition = registry != null ? registry.Get(reagent) : null;
            Color color = definition != null ? definition.Color : Color.gray;
            color.a = 1f;
            return new DispenserReagentRow { Name = definition != null ? definition.DisplayName : "Unknown", Color = color };
        }
    }

    public static class VesselSnapshotSerializer
    {
        public static void WriteVesselSnapshot(this Writer writer, VesselSnapshot vessel)
        {
            writer.WriteBoolean(vessel.Has);
            if (!vessel.Has)
            {
                return;
            }

            writer.WriteString(vessel.Name);
            writer.WriteSingle(vessel.CapacityMl);
            writer.WriteSingle(vessel.VolumeMl);
            writer.WriteSingle(vessel.Kelvin);
            ReagentDispenserInterfaceSnapshotSerializer.WriteRows(writer, vessel.Contents);
        }

        public static VesselSnapshot ReadVesselSnapshot(this Reader reader)
        {
            if (!reader.ReadBoolean())
            {
                return new VesselSnapshot { Contents = System.Array.Empty<DispenserReagentRow>() };
            }

            return new VesselSnapshot
            {
                Has = true,
                Name = reader.ReadStringAllocated(),
                CapacityMl = reader.ReadSingle(),
                VolumeMl = reader.ReadSingle(),
                Kelvin = reader.ReadSingle(),
                Contents = ReagentDispenserInterfaceSnapshotSerializer.ReadRows(reader),
            };
        }
    }
}

using FishNet.Serializing;

namespace SS3D.UI.MachineInterface
{
    /// <summary>What the chemical heater's panel shows (UI bible "Chemical heater").</summary>
    public struct ChemicalHeaterInterfaceSnapshot
    {
        public int MachineObjectId;

        public string InterfaceId;

        public string Subtitle;

        public bool On;

        public int TargetCelsius;

        /// <summary>What the recipe waiting for heat makes, and from what kelvin; empty for none.</summary>
        public string WaitsFor;

        public float WaitsForKelvin;

        /// <summary>What the last reaction in here made; empty for none.</summary>
        public string Made;

        /// <summary>Kelvin at which something in the vessel catches fire; infinite for nothing.</summary>
        public float FireKelvin;

        public VesselSnapshot Vessel;
    }

    public static class ChemicalHeaterInterfaceSnapshotSerializer
    {
        public static void WriteChemicalHeaterInterfaceSnapshot(this Writer writer, ChemicalHeaterInterfaceSnapshot snapshot)
        {
            writer.WriteInt32(snapshot.MachineObjectId);
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteString(snapshot.Subtitle);
            writer.WriteBoolean(snapshot.On);
            writer.WriteInt32(snapshot.TargetCelsius);
            writer.WriteString(snapshot.WaitsFor);
            writer.WriteSingle(snapshot.WaitsForKelvin);
            writer.WriteString(snapshot.Made);
            writer.WriteSingle(snapshot.FireKelvin);
            writer.WriteVesselSnapshot(snapshot.Vessel);
        }

        public static ChemicalHeaterInterfaceSnapshot ReadChemicalHeaterInterfaceSnapshot(this Reader reader) => new()
        {
            MachineObjectId = reader.ReadInt32(),
            InterfaceId = reader.ReadStringAllocated(),
            Subtitle = reader.ReadStringAllocated(),
            On = reader.ReadBoolean(),
            TargetCelsius = reader.ReadInt32(),
            WaitsFor = reader.ReadStringAllocated(),
            WaitsForKelvin = reader.ReadSingle(),
            Made = reader.ReadStringAllocated(),
            FireKelvin = reader.ReadSingle(),
            Vessel = reader.ReadVesselSnapshot(),
        };
    }
}

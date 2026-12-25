using System;
using FishNet.Serializing;

namespace SS3D.UI.MachineInterface
{
    /// <summary>What the ChemMaster's panel shows (UI bible "ChemMaster").</summary>
    public struct ChemMasterInterfaceSnapshot
    {
        public int MachineObjectId;

        public string InterfaceId;

        public string Subtitle;

        public bool Bottles;

        public int SizeIndex;

        /// <summary>How many a run would make now, and the reagent its label would name.</summary>
        public int Count;

        public string Main;

        /// <summary>mL of the vessel that is switched on.</summary>
        public float PickedMl;

        /// <summary>A run: how many it makes, 0 when none runs, and how many are made.</summary>
        public int Planned;

        public int Made;

        public VesselSnapshot Vessel;

        /// <summary>For each of the vessel's contents: its registry index, and whether it goes in.</summary>
        public ushort[] Reagents;

        public bool[] Picked;
    }

    public static class ChemMasterInterfaceSnapshotSerializer
    {
        public static void WriteChemMasterInterfaceSnapshot(this Writer writer, ChemMasterInterfaceSnapshot snapshot)
        {
            writer.WriteInt32(snapshot.MachineObjectId);
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteString(snapshot.Subtitle);
            writer.WriteBoolean(snapshot.Bottles);
            writer.WriteInt32(snapshot.SizeIndex);
            writer.WriteInt32(snapshot.Count);
            writer.WriteString(snapshot.Main);
            writer.WriteSingle(snapshot.PickedMl);
            writer.WriteInt32(snapshot.Planned);
            writer.WriteInt32(snapshot.Made);
            writer.WriteVesselSnapshot(snapshot.Vessel);
            int count = Math.Min(snapshot.Reagents?.Length ?? 0, snapshot.Picked?.Length ?? 0);
            writer.WriteUInt8Unpacked((byte)count);
            for (int i = 0; i < count; i++)
            {
                writer.WriteUInt16(snapshot.Reagents[i]);
                writer.WriteBoolean(snapshot.Picked[i]);
            }
        }

        public static ChemMasterInterfaceSnapshot ReadChemMasterInterfaceSnapshot(this Reader reader)
        {
            var snapshot = new ChemMasterInterfaceSnapshot
            {
                MachineObjectId = reader.ReadInt32(),
                InterfaceId = reader.ReadStringAllocated(),
                Subtitle = reader.ReadStringAllocated(),
                Bottles = reader.ReadBoolean(),
                SizeIndex = reader.ReadInt32(),
                Count = reader.ReadInt32(),
                Main = reader.ReadStringAllocated(),
                PickedMl = reader.ReadSingle(),
                Planned = reader.ReadInt32(),
                Made = reader.ReadInt32(),
                Vessel = reader.ReadVesselSnapshot(),
            };
            int count = reader.ReadUInt8Unpacked();
            snapshot.Reagents = new ushort[count];
            snapshot.Picked = new bool[count];
            for (int i = 0; i < count; i++)
            {
                snapshot.Reagents[i] = reader.ReadUInt16();
                snapshot.Picked[i] = reader.ReadBoolean();
            }

            return snapshot;
        }
    }
}

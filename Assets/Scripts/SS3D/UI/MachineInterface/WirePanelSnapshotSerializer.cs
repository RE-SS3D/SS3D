using System;
using FishNet.Serializing;

namespace SS3D.UI.MachineInterface
{
    /// <summary>FishNet serializer for <see cref="WirePanelSnapshot"/>. Wires and lamps are capped.</summary>
    public static class WirePanelSnapshotSerializer
    {
        public static void WriteWirePanelSnapshot(this Writer writer, WirePanelSnapshot snapshot)
        {
            writer.WriteInt32(snapshot.MachineObjectId);
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteUInt8Unpacked(snapshot.Kind);
            writer.WriteString(snapshot.Title);
            writer.WriteString(snapshot.Subtitle);
            writer.WriteString(snapshot.StateLine);
            writer.WriteUInt8Unpacked(snapshot.HeldTool);
            writer.WriteBoolean(snapshot.Insulated);
            writer.WriteString(snapshot.KnownReason);
            writer.WriteBoolean(snapshot.Live);

            int wireCount = Math.Min(snapshot.Wires?.Length ?? 0, WirePanelSnapshot.MaxWires);
            writer.WriteUInt8Unpacked((byte)wireCount);
            for (int i = 0; i < wireCount; i++)
            {
                WirePanelWireSnapshot wire = snapshot.Wires[i];
                writer.WriteUInt8Unpacked(wire.Colour);
                writer.WriteUInt8Unpacked(wire.Top);
                writer.WriteUInt8Unpacked(wire.Bottom);
                writer.WriteBoolean(wire.Cut);
                writer.WriteString(wire.Name);
            }

            int lampCount = Math.Min(Math.Min(snapshot.LampLabels?.Length ?? 0, snapshot.LampTones?.Length ?? 0), WirePanelSnapshot.MaxLamps);
            writer.WriteUInt8Unpacked((byte)lampCount);
            for (int i = 0; i < lampCount; i++)
            {
                writer.WriteString(snapshot.LampLabels[i]);
                writer.WriteUInt8Unpacked(snapshot.LampTones[i]);
            }

            writer.WriteInt32(snapshot.SaySequence);
            writer.WriteString(snapshot.SayText);
            writer.WriteInt32(snapshot.ZapSequence);
            writer.WriteBoolean(snapshot.ZapHurt);
            writer.WriteInt8Unpacked(snapshot.ZapWire);
            writer.WriteUInt8Unpacked(snapshot.ZapAt);
        }

        public static WirePanelSnapshot ReadWirePanelSnapshot(this Reader reader)
        {
            WirePanelSnapshot snapshot = new()
            {
                MachineObjectId = reader.ReadInt32(),
                InterfaceId = reader.ReadStringAllocated(),
                Kind = reader.ReadUInt8Unpacked(),
                Title = reader.ReadStringAllocated(),
                Subtitle = reader.ReadStringAllocated(),
                StateLine = reader.ReadStringAllocated(),
                HeldTool = reader.ReadUInt8Unpacked(),
                Insulated = reader.ReadBoolean(),
                KnownReason = reader.ReadStringAllocated(),
                Live = reader.ReadBoolean(),
            };

            snapshot.Wires = new WirePanelWireSnapshot[Math.Min((int)reader.ReadUInt8Unpacked(), WirePanelSnapshot.MaxWires)];
            for (int i = 0; i < snapshot.Wires.Length; i++)
            {
                snapshot.Wires[i] = new WirePanelWireSnapshot
                {
                    Colour = reader.ReadUInt8Unpacked(),
                    Top = reader.ReadUInt8Unpacked(),
                    Bottom = reader.ReadUInt8Unpacked(),
                    Cut = reader.ReadBoolean(),
                    Name = reader.ReadStringAllocated(),
                };
            }

            int lampCount = Math.Min((int)reader.ReadUInt8Unpacked(), WirePanelSnapshot.MaxLamps);
            snapshot.LampLabels = new string[lampCount];
            snapshot.LampTones = new byte[lampCount];
            for (int i = 0; i < lampCount; i++)
            {
                snapshot.LampLabels[i] = reader.ReadStringAllocated();
                snapshot.LampTones[i] = reader.ReadUInt8Unpacked();
            }

            snapshot.SaySequence = reader.ReadInt32();
            snapshot.SayText = reader.ReadStringAllocated();
            snapshot.ZapSequence = reader.ReadInt32();
            snapshot.ZapHurt = reader.ReadBoolean();
            snapshot.ZapWire = reader.ReadInt8Unpacked();
            snapshot.ZapAt = reader.ReadUInt8Unpacked();
            return snapshot;
        }
    }
}

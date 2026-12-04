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
            writer.WriteByte(snapshot.Kind);
            writer.WriteString(snapshot.Title);
            writer.WriteString(snapshot.Subtitle);
            writer.WriteString(snapshot.StateLine);
            writer.WriteByte(snapshot.HeldTool);
            writer.WriteBoolean(snapshot.Insulated);
            writer.WriteString(snapshot.KnownReason);
            writer.WriteBoolean(snapshot.Live);

            int wireCount = Math.Min(snapshot.Wires?.Length ?? 0, WirePanelSnapshot.MaxWires);
            writer.WriteByte((byte)wireCount);
            for (int i = 0; i < wireCount; i++)
            {
                WirePanelWireSnapshot wire = snapshot.Wires[i];
                writer.WriteByte(wire.Colour);
                writer.WriteByte(wire.Top);
                writer.WriteByte(wire.Bottom);
                writer.WriteBoolean(wire.Cut);
                writer.WriteString(wire.Name);
            }

            int lampCount = Math.Min(Math.Min(snapshot.LampLabels?.Length ?? 0, snapshot.LampTones?.Length ?? 0), WirePanelSnapshot.MaxLamps);
            writer.WriteByte((byte)lampCount);
            for (int i = 0; i < lampCount; i++)
            {
                writer.WriteString(snapshot.LampLabels[i]);
                writer.WriteByte(snapshot.LampTones[i]);
            }

            writer.WriteInt32(snapshot.SaySequence);
            writer.WriteString(snapshot.SayText);
            writer.WriteInt32(snapshot.ZapSequence);
            writer.WriteBoolean(snapshot.ZapHurt);
            writer.WriteSByte(snapshot.ZapWire);
            writer.WriteByte(snapshot.ZapAt);
        }

        public static WirePanelSnapshot ReadWirePanelSnapshot(this Reader reader)
        {
            WirePanelSnapshot snapshot = new()
            {
                MachineObjectId = reader.ReadInt32(),
                InterfaceId = reader.ReadString(),
                Kind = reader.ReadByte(),
                Title = reader.ReadString(),
                Subtitle = reader.ReadString(),
                StateLine = reader.ReadString(),
                HeldTool = reader.ReadByte(),
                Insulated = reader.ReadBoolean(),
                KnownReason = reader.ReadString(),
                Live = reader.ReadBoolean(),
            };

            snapshot.Wires = new WirePanelWireSnapshot[Math.Min((int)reader.ReadByte(), WirePanelSnapshot.MaxWires)];
            for (int i = 0; i < snapshot.Wires.Length; i++)
            {
                snapshot.Wires[i] = new WirePanelWireSnapshot
                {
                    Colour = reader.ReadByte(),
                    Top = reader.ReadByte(),
                    Bottom = reader.ReadByte(),
                    Cut = reader.ReadBoolean(),
                    Name = reader.ReadString(),
                };
            }

            int lampCount = Math.Min((int)reader.ReadByte(), WirePanelSnapshot.MaxLamps);
            snapshot.LampLabels = new string[lampCount];
            snapshot.LampTones = new byte[lampCount];
            for (int i = 0; i < lampCount; i++)
            {
                snapshot.LampLabels[i] = reader.ReadString();
                snapshot.LampTones[i] = reader.ReadByte();
            }

            snapshot.SaySequence = reader.ReadInt32();
            snapshot.SayText = reader.ReadString();
            snapshot.ZapSequence = reader.ReadInt32();
            snapshot.ZapHurt = reader.ReadBoolean();
            snapshot.ZapWire = reader.ReadSByte();
            snapshot.ZapAt = reader.ReadByte();
            return snapshot;
        }
    }
}

using System;
using FishNet.Serializing;
using SS3D.Systems.Computers;

namespace SS3D.UI.Computers
{
    /// <summary>
    /// All a device's screen shows. The open app's part is bytes only its two halves read, so this never changes for a new
    /// app. Sent whole, and only when something in it changed.
    /// </summary>
    public struct ComputerSnapshot
    {
        public const int NoCell = -1;

        public string InterfaceId;
        public string DeviceName;
        public ComputerKinds Kind;
        public bool HasCard;

        /// <summary>The card is on whoever works the computer, not in it.</summary>
        public bool CardIsWorn;

        public string UserName;
        public string UserJob;
        public string UserDepartment;
        public int Theme;
        public bool Muted;
        public bool LightOn;
        public int LightColour;

        /// <summary>0–100, or <see cref="NoCell"/>.</summary>
        public int Charge;
        public bool HasSignal;

        /// <summary>Opening it turned it on, so it starts up first.</summary>
        public bool Starting;

        /// <summary>The installed apps' ids.</summary>
        public string[] Apps;

        /// <summary>For each of them, whether there is something new in it.</summary>
        public bool[] News;

        /// <summary>The app on the screen; empty on the home page.</summary>
        public string OpenApp;

        /// <summary>Another number than before: it came up anew, even when it is the same app (<see cref="ComputerDevice.Opening"/>).</summary>
        public int Opening;
        public byte[] AppData;

        /// <summary>Not sent: the device on this machine, for the screen to answer through.</summary>
        public IComputerBridge Bridge;
    }

    public static class ComputerSnapshotSerializer
    {
        [Flags]
        private enum Switches : byte
        {
            None = 0,
            HasCard = 1 << 0,
            Muted = 1 << 1,
            LightOn = 1 << 2,
            HasSignal = 1 << 3,
            Starting = 1 << 4,
            CardIsWorn = 1 << 5,
        }

        public static void WriteComputerSnapshot(this Writer writer, ComputerSnapshot value)
        {
            writer.WriteString(value.InterfaceId);
            writer.WriteString(value.DeviceName);
            writer.WriteUInt8Unpacked((byte)value.Kind);
            writer.WriteUInt8Unpacked((byte)((value.HasCard ? Switches.HasCard : 0)
                | (value.Muted ? Switches.Muted : 0)
                | (value.LightOn ? Switches.LightOn : 0)
                | (value.HasSignal ? Switches.HasSignal : 0)
                | (value.Starting ? Switches.Starting : 0)
                | (value.CardIsWorn ? Switches.CardIsWorn : 0)));
            writer.WriteString(value.UserName);
            writer.WriteString(value.UserJob);
            writer.WriteString(value.UserDepartment);
            writer.WriteInt32(value.Theme);
            writer.WriteInt32(value.LightColour);
            writer.WriteInt32(value.Charge);
            string[] apps = value.Apps ?? Array.Empty<string>();
            writer.WriteInt32(apps.Length);
            for (int i = 0; i < apps.Length; i++)
            {
                writer.WriteString(apps[i]);
                writer.WriteBoolean(value.News != null && value.News[i]);
            }

            writer.WriteString(value.OpenApp);
            writer.WriteInt32(value.Opening);
            writer.WriteUInt8ArrayAndSize(value.AppData ?? Array.Empty<byte>());
        }

        public static ComputerSnapshot ReadComputerSnapshot(this Reader reader)
        {
            ComputerSnapshot value = new()
            {
                InterfaceId = reader.ReadStringAllocated(),
                DeviceName = reader.ReadStringAllocated(),
                Kind = (ComputerKinds)reader.ReadUInt8Unpacked(),
            };
            Switches switches = (Switches)reader.ReadUInt8Unpacked();
            value.HasCard = (switches & Switches.HasCard) != 0;
            value.Muted = (switches & Switches.Muted) != 0;
            value.LightOn = (switches & Switches.LightOn) != 0;
            value.HasSignal = (switches & Switches.HasSignal) != 0;
            value.Starting = (switches & Switches.Starting) != 0;
            value.CardIsWorn = (switches & Switches.CardIsWorn) != 0;
            value.UserName = reader.ReadStringAllocated();
            value.UserJob = reader.ReadStringAllocated();
            value.UserDepartment = reader.ReadStringAllocated();
            value.Theme = reader.ReadInt32();
            value.LightColour = reader.ReadInt32();
            value.Charge = reader.ReadInt32();
            value.Apps = new string[reader.ReadInt32()];
            value.News = new bool[value.Apps.Length];
            for (int i = 0; i < value.Apps.Length; i++)
            {
                value.Apps[i] = reader.ReadStringAllocated();
                value.News[i] = reader.ReadBoolean();
            }

            value.OpenApp = reader.ReadStringAllocated();
            value.Opening = reader.ReadInt32();
            value.AppData = reader.ReadUInt8ArrayAndSizeAllocated();
            return value;
        }
    }
}

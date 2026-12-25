using System;
using System.Collections.Generic;
using System.IO;

namespace SS3D.Systems.Computers.Apps
{
    /// <summary>What the Software Hub's screen is sent.</summary>
    public sealed class HubReport
    {
        private readonly Dictionary<string, HubState> _states = new(StringComparer.Ordinal);

        public int Capacity { get; set; }

        public int Used { get; set; }

        /// <summary>The app being downloaded; empty when none is.</summary>
        public string Downloading { get; set; } = string.Empty;

        /// <summary>0–100.</summary>
        public int Percent { get; set; }

        /// <summary>The room left once the running download is in.</summary>
        public int Free { get; set; }

        /// <summary>A data disk is in the device; the rest of these tell of it.</summary>
        public bool HasDisk { get; set; }

        public int DiskCapacity { get; set; }

        public int DiskUsed { get; set; }

        /// <summary>What is on the disk, by id.</summary>
        public List<string> DiskApps { get; } = new();

        /// <summary>The apps the station offers, by id.</summary>
        public IReadOnlyDictionary<string, HubState> States => _states;

        public static HubReport Read(BinaryReader data)
        {
            HubReport report = new()
            {
                Capacity = data.ReadInt32(),
                Used = data.ReadInt32(),
                Free = data.ReadInt32(),
                Downloading = data.ReadString(),
                Percent = data.ReadByte(),
                HasDisk = data.ReadBoolean(),
                DiskCapacity = data.ReadInt32(),
                DiskUsed = data.ReadInt32(),
            };
            for (int left = data.ReadByte(); left > 0; left--)
            {
                report.DiskApps.Add(data.ReadString());
            }

            for (int left = data.ReadUInt16(); left > 0; left--)
            {
                report.Set(data.ReadString(), (HubState)data.ReadByte());
            }

            return report;
        }

        public void Write(BinaryWriter data)
        {
            data.Write(Capacity);
            data.Write(Used);
            data.Write(Free);
            data.Write(Downloading);
            data.Write((byte)Percent);
            data.Write(HasDisk);
            data.Write(DiskCapacity);
            data.Write(DiskUsed);
            data.Write((byte)DiskApps.Count);
            DiskApps.ForEach(data.Write);
            data.Write((ushort)_states.Count);
            foreach ((string id, HubState state) in _states)
            {
                data.Write(id);
                data.Write((byte)state);
            }
        }

        public void Set(string id, HubState state) => _states[id] = state;

        public HubState StateOf(string id) => _states.GetValueOrDefault(id, HubState.NotForThisDevice);
    }
}

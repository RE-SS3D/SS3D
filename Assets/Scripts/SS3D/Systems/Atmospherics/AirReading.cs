using System.Collections.Generic;
using System.IO;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>The air in one place, as a device shows it.</summary>
    public sealed class AirReading
    {
        /// <summary>False in space, and inside a wall.</summary>
        public bool HasAir { get; set; }

        public float Kpa { get; set; }

        public float Kelvin { get; set; }

        /// <summary>The most first.</summary>
        public List<(string Name, float Share, bool Toxic)> Gases { get; } = new();

        public static AirReading Read(BinaryReader data)
        {
            AirReading air = new() { HasAir = data.ReadBoolean(), Kpa = data.ReadSingle(), Kelvin = data.ReadSingle() };
            for (int left = data.ReadByte(); left > 0; left--)
            {
                air.Gases.Add((data.ReadString(), data.ReadSingle(), data.ReadBoolean()));
            }

            return air;
        }

        public void Write(BinaryWriter data)
        {
            data.Write(HasAir);
            data.Write(Kpa);
            data.Write(Kelvin);
            data.Write((byte)Gases.Count);
            foreach ((string name, float share, bool toxic) in Gases)
            {
                data.Write(name);
                data.Write(share);
                data.Write(toxic);
            }
        }
    }
}

using System.Collections.Generic;
using System.IO;

namespace SS3D.Systems.Supermatter
{
    /// <summary>What the monitor's app is sent of a crystal.</summary>
    public sealed class SupermatterReading
    {
        public bool HasCrystal { get; set; }

        /// <summary>The device is alerted when the crystal sounds its alarm.</summary>
        public bool Watched { get; set; }

        public SupermatterStatus Status { get; set; }

        /// <summary>0–100.</summary>
        public float Integrity { get; set; }

        /// <summary>MeV.</summary>
        public float Energy { get; set; }

        public float Moles { get; set; }

        public float Kelvin { get; set; }

        /// <summary>Hotter than this and it takes damage.</summary>
        public float KelvinLimit { get; set; }

        public float Waste { get; set; }

        /// <summary>Seconds left while it is delaminating.</summary>
        public float Countdown { get; set; }

        /// <summary>The gas it takes in, the most first.</summary>
        public List<(string Name, float Share)> Gases { get; } = new();

        public static SupermatterReading Read(BinaryReader data)
        {
            SupermatterReading reading = new()
            {
                HasCrystal = data.ReadBoolean(),
                Watched = data.ReadBoolean(),
                Status = (SupermatterStatus)data.ReadByte(),
                Integrity = data.ReadSingle(),
                Energy = data.ReadSingle(),
                Moles = data.ReadSingle(),
                Kelvin = data.ReadSingle(),
                KelvinLimit = data.ReadSingle(),
                Waste = data.ReadSingle(),
                Countdown = data.ReadSingle(),
            };
            for (int left = data.ReadByte(); left > 0; left--)
            {
                reading.Gases.Add((data.ReadString(), data.ReadSingle()));
            }

            return reading;
        }

        public void Write(BinaryWriter data)
        {
            data.Write(HasCrystal);
            data.Write(Watched);
            data.Write((byte)Status);
            data.Write(Integrity);
            data.Write(Energy);
            data.Write(Moles);
            data.Write(Kelvin);
            data.Write(KelvinLimit);
            data.Write(Waste);
            data.Write(Countdown);
            data.Write((byte)Gases.Count);
            foreach ((string name, float share) in Gases)
            {
                data.Write(name);
                data.Write(share);
            }
        }
    }
}

using System.Globalization;
using UnityEngine;

namespace SS3D.Systems.Director
{
    /// <summary>How much the crew is dealing with, 0 to 100, and what it is made of (event-director.md §2).</summary>
    public readonly struct Tension
    {
        public readonly float Hurt;
        public readonly float Downed;
        public readonly float Air;
        public readonly float Hostiles;
        public readonly float Power;
        public readonly float Disaster;

        /// <summary>What events that only shadow mode started would have added.</summary>
        public readonly float Pretended;

        private Tension(float hurt, float downed, float air, float hostiles, float power, float disaster, float pretended)
        {
            Hurt = hurt;
            Downed = downed;
            Air = air;
            Hostiles = hostiles;
            Power = power;
            Disaster = disaster;
            Pretended = pretended;
        }

        public float Total => Mathf.Min(DirectorTuning.MaxTension, Hurt + Downed + Air + Hostiles + Power + Disaster + Pretended);

        public bool IsMaximum => Total >= DirectorTuning.MaxTension;

        public static Tension Of(in StationReading reading, float pretended = 0f)
        {
            float crew = Mathf.Max(1, reading.LivingCrew);
            float critical = reading.Critical;
            if (reading.DeathAges != null)
            {
                foreach (float age in reading.DeathAges)
                {
                    critical += Mathf.Clamp01(1f - (age / DirectorTuning.DeathFade));
                }
            }

            return new Tension(
                DirectorTuning.CriticalWeight * critical / crew,
                DirectorTuning.DownedWeight * reading.Downed / crew,
                DirectorTuning.DangerousAirWeight * reading.InDangerousAir / crew,
                Mathf.Min(DirectorTuning.HostileCap, DirectorTuning.HostileWeight * reading.HostilesNearCrew),
                Mathf.Min(DirectorTuning.UnpoweredDepartmentCap, DirectorTuning.UnpoweredDepartmentWeight * reading.UnpoweredDepartments),
                reading.NukeArmed || reading.EngineFailing ? DirectorTuning.MaxTension : 0f,
                pretended);
        }

        /// <summary>"38 (hurt 14, power 5, pretended 30)": the parts that aren't zero.</summary>
        public override string ToString()
        {
            string parts = string.Empty;
            foreach ((string name, float value) in new[]
            {
                ("hurt", Hurt), ("downed", Downed), ("air", Air), ("hostiles", Hostiles), ("power", Power), ("disaster", Disaster),
                ("pretended", Pretended),
            })
            {
                if (value >= 0.5f)
                {
                    parts += $"{(parts.Length > 0 ? ", " : string.Empty)}{name} {value.ToString("0", CultureInfo.InvariantCulture)}";
                }
            }

            string total = Total.ToString("0", CultureInfo.InvariantCulture);
            return parts.Length > 0 ? $"{total} ({parts})" : total;
        }
    }
}

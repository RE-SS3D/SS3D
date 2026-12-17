namespace SS3D.Systems.Audio
{
    /// <summary>The machine sounds <see cref="AmbientLoopSource"/> can play.</summary>
    public enum AmbientLoopKind : byte
    {
        Vent = 0,
        Scrubber = 1,
        GasPump = 2,
        Vendor = 3,
        Apc = 4,
        Smes = 5,
        AirAlarm = 6,
        GasLeak = 7,
        FireAlarm = 8,
        /// <summary>A gas filter or mixer moving gas: the pump's loop, quieter and shorter.</summary>
        GasFilter = 9,
        /// <summary>A pipe over its rating: the leak's hiss, thin and close by.</summary>
        PipeStrain = 10,
    }

    /// <summary>How one kind of machine sounds.</summary>
    public readonly struct AmbientLoopSettings
    {
        public readonly string TrackId;
        public readonly float Volume;
        public readonly float MaxDistance;

        /// <summary>
        /// Heard only by a listener standing in the machine's own Area, so the sound says which
        /// room it comes from instead of carrying through walls into the next ones.
        /// </summary>
        public readonly bool StaysInArea;

        /// <summary>
        /// How far in front of its pivot, along its forward, the machine sounds. A wall mount's pivot
        /// is the wall tile's centre, inside the wall's solid collider, so a voice there is always
        /// occluded by its own wall.
        /// </summary>
        public readonly float FrontOffset;

        public AmbientLoopSettings(string trackId, float volume, float maxDistance, bool staysInArea = false,
            float frontOffset = 0f)
        {
            TrackId = trackId;
            Volume = volume;
            MaxDistance = maxDistance;
            StaysInArea = staysInArea;
            FrontOffset = frontOffset;
        }
    }

    /// <summary>
    /// `AssetDatabases.Sounds` clip ids for machine loops (audio.md §3), and each kind's level and
    /// reach. Levels are first-pass values for audition.
    /// </summary>
    public static class AmbientLoopTrackIds
    {
        public const string GasVent = "6a4ac39d302a4fa4bcb108184f25581f";
        public const string Scrubber = "584ae5977d47442ab1b2b9a5e1ca543b";
        public const string GasPump = "01a9546d7ca743a9be934057b41a9062";
        public const string PowerHum = "dc98662fc0431164bb4cf043fc5a1951";
        public const string Machinery = "d343550d1c1c4dd28149bc530f85407f";
        /// <summary>SS14 Machines/alarm.ogg, the atmos alarm SS14 itself uses.</summary>
        public const string Alarm = "9073a7ffe5ff49cbbb8a0abc29503e17";
        /// <summary>FireAlarmSiren.wav: the fire alarm's siren.</summary>
        public const string FireAlarm = "e24bac98f81a45bfa4d2a0442cd9058c";
        /// <summary>SS14 Ambience/Objects/gas_hiss.ogg: gas escaping a canister's valve or holes (gas-canisters.plan.md).</summary>
        public const string GasHiss = "9e20dd86d8d44470aa52099283e79620";

        /// <summary>Just past the face of a wall, whose collider fills its whole 1 m tile.</summary>
        public const float WallMountFrontOffset = 0.6f;

        public static AmbientLoopSettings Get(AmbientLoopKind kind) => kind switch
        {
            AmbientLoopKind.Vent => new AmbientLoopSettings(GasVent, 0.35f, 7f),
            AmbientLoopKind.Scrubber => new AmbientLoopSettings(Scrubber, 0.3f, 4f),
            AmbientLoopKind.GasPump => new AmbientLoopSettings(GasPump, 0.4f, 9f),
            AmbientLoopKind.GasFilter => new AmbientLoopSettings(GasPump, 0.25f, 6f),
            AmbientLoopKind.Vendor => new AmbientLoopSettings(PowerHum, 0.2f, 5f),
            AmbientLoopKind.Apc => new AmbientLoopSettings(PowerHum, 0.12f, 4f, frontOffset: WallMountFrontOffset),
            AmbientLoopKind.Smes => new AmbientLoopSettings(Machinery, 0.35f, 9f),
            AmbientLoopKind.AirAlarm => new AmbientLoopSettings(Alarm, 0.8f, 14f, staysInArea: true,
                frontOffset: WallMountFrontOffset),
            AmbientLoopKind.GasLeak => new AmbientLoopSettings(GasHiss, 0.6f, 10f),
            AmbientLoopKind.PipeStrain => new AmbientLoopSettings(GasHiss, 0.2f, 6f),
            AmbientLoopKind.FireAlarm => new AmbientLoopSettings(FireAlarm, 0.6f, 16f, staysInArea: true,
                frontOffset: WallMountFrontOffset),
            _ => default,
        };
    }
}

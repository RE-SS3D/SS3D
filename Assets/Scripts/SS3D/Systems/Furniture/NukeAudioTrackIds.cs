using SS3D.Systems.Audio;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// The nuclear device's clips, under <c>Assets/Art/Sound/Items/Weapons/Explosive/SS14/</c> (registered by
    /// <c>ExplosivePrefabSetup.RegisterNukeSounds</c>) and <c>.../Explosive/TG/</c>. Sources and
    /// licences: Sound ATTRIBUTIONS.
    /// </summary>
    public static class NukeAudioTrackIds
    {
        /// <summary>The disk slides into the slot (at the device): /tg/'s <c>terminal_insert_disc.ogg</c>.</summary>
        public const string DiskInsert = "9ae7d242e3834f4b8be51262aa695897";
        /// <summary>Code-accepted beep as arming completes (at the device).</summary>
        public const string ArmBeep = "34d3c3a2410b47612ad0e6c6a2210c6c";
        /// <summary>Station-wide sting after the arm announcement's chime.</summary>
        public const string Armed = "499fddd0b2c1a9eb7851582af7212146";
        /// <summary>The device's countdown tick, faster near zero (at the device): /tg/'s <c>timer.ogg</c>.</summary>
        public const string Tick = "27a0b839e6354407a248abf0f4cbfed5";
        /// <summary>The syndicate bomb's countdown beep: SS14's <c>NukeTick</c>, which the nuke played before /tg/'s timer.</summary>
        public const string BombTick = "ceabe1eeefec121739e2ad2ed67bfcb7";
        /// <summary>
        /// Station-wide as the device goes off: /tg/'s <c>explosion_distant.ogg</c>, which its nuke cinematic plays.
        /// </summary>
        public const string Detonation = "e0faaaf351ea4e02bc3a0e9899328ed8";
        /// <summary>Station-wide alarm for the last ten seconds.</summary>
        public const string Alarm = "04ede92dcec9390a7a7ed55931e847e0";
        /// <summary>The wiring panel being unscrewed (at the device).</summary>
        public const string Panel = AudioTrackIds.Panel;
        /// <summary>The wirecutters snipping as the defuse completes (at the device).</summary>
        public const string WireCut = "c71b390cba490a1af818076d0edd59f2";
        /// <summary>Wires cut: the device is disarmed (at the device).</summary>
        public const string Disarmed = "03651e6838974f8e7b66152682104269";

        public static readonly string[] All =
        {
            DiskInsert, ArmBeep, Armed, Tick, BombTick, Detonation, Alarm, Panel, WireCut, Disarmed,
        };
    }
}

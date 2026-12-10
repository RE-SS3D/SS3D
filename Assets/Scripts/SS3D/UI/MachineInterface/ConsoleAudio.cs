using SS3D.Core;
using SS3D.Systems.Audio;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// /tg/station's console and machine-panel sounds, the owner's Sound Bible picks (Consoles &amp; comms). Played at
    /// the machine for everyone near it, as /tg/'s <c>playsound(src, ...)</c> is.
    /// </summary>
    public static class ConsoleAudio
    {
        /// <summary>/tg/ <c>terminal_on.ogg</c>: a console's screen opening.</summary>
        public const string TerminalOn = "095f3381b605483fac9e7eee7f44641a";

        /// <summary>/tg/ <c>terminal_off.ogg</c>: a console's screen closing.</summary>
        public const string TerminalOff = "fa46436ad922417084f72550663ec51e";

        /// <summary>/tg/ <c>terminal_button01-08.ogg</c>, its <c>terminal_type</c> sound effect: a key or button pressed.</summary>
        public static readonly string[] TerminalType =
        {
            "fcbca51047e940b1a560b931bde7f1ea", "87693ed5051c4a09aad494a8896ae8c3", "14b0019f6e404636967eeac3a349c49b",
            "18fbbc02ef1e456ebd89b47555782f31", "d9993f151949408bae8e18ffd3be93d5", "c8224ad691724e258348e5d92eb3c82d",
            "c499a87e44cb4b7081e499b6a28c1dd8", "660a5e8769d84d71ae4c49083d338031",
        };

        /// <summary>/tg/ <c>deniedbeep.ogg</c>: an ID that doesn't open the panel.</summary>
        public const string DeniedBeep = "eadc679df27245caa064304fb3c7408e";

        /// <summary>/tg/ <c>synth_yes.ogg</c>: a cargo order placed or approved.</summary>
        public const string SynthYes = "136846dc5d364ce9885822efc679ae4c";

        /// <summary>/tg/ <c>buzz-sigh.ogg</c>: a cargo order refused, as /tg/'s order console buzzes.</summary>
        public const string BuzzSigh = "3e1e6f04e14f4bb69f2a3ecc46b23b8a";

        /// <summary>/tg/ <c>ping.ogg</c>: a cargo crate arriving on the pad.</summary>
        public const string Ping = "9a9c018cb648483fbd461526d38d5d41";

        /// <summary>/tg/ <c>click.ogg</c>: an APC breaker flipped, or a cargo order denied.</summary>
        public const string Click = "d33a6569f4704e6c8a05c4f7162a315f";

        /// <summary>/tg/ plays these at volume 50 or less; the range keeps them in the room.</summary>
        private const float Volume = 0.5f;
        private const float MaxRange = 10f;

        /// <summary>Server: plays <paramref name="clipId"/> at <paramref name="position"/> for everyone near it.</summary>
        public static void ServerPlay(string clipId, Vector3 position, float volume = Volume)
        {
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, clipId, position, null, false, volume, Random.Range(0.95f, 1.05f),
                    1f, MaxRange);
            }
        }

        /// <summary>Server: a random <see cref="TerminalType"/> key press, quieter, as /tg/'s typing is.</summary>
        public static void ServerPlayKeyPress(Vector3 position) =>
            ServerPlay(TerminalType[Random.Range(0, TerminalType.Length)], position, 0.35f);
    }
}

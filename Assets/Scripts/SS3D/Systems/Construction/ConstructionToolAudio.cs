using SS3D.Core;
using SS3D.Systems.Audio;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// /tg/station's construction and tool sounds, the owner's Sound Bible picks (Construction &amp; tools): its welder
    /// and crowbar <c>usesound</c>s for work steps, and <c>deconstruct.ogg</c> for a sheet, tile or pane set in place.
    /// </summary>
    public static class ConstructionToolAudio
    {
        /// <summary>/tg/ <c>welder.ogg</c> and <c>welder2.ogg</c>.</summary>
        public static readonly string[] Welder = { "d51c22cac1214820a6ccfe7c58a858c6", "32b7c24d52fa498abf7f8aa5ec1276dd" };

        /// <summary>/tg/ <c>crowbar.ogg</c>.</summary>
        public static readonly string[] Crowbar = { "15667672264f48fa8cfea04fb3a4d665" };

        /// <summary>/tg/ <c>deconstruct.ogg</c>, which /tg/ plays as a stack is placed.</summary>
        public const string Placed = "dbac4c0cef5f4c5cbc352f6b6d5aba15";

        /// <summary>/tg/ <c>ratchet.ogg</c>.</summary>
        public const string Wrench = "10541495d24059f8889b16a9de27424a";

        /// <summary>/tg/ <c>wirecutter.ogg</c> (registered via <c>NukeWireCut.ogg</c>).</summary>
        public const string Wirecutters = "c71b390cba490a1af818076d0edd59f2";

        /// <summary>/tg/ <c>screwdriver.ogg</c> and <c>screwdriver2.ogg</c>.</summary>
        public static readonly string[] Screwdriver = { "323cd67371550844bacaffa5894e1b5d", "275d051198dc3b84a9d657b8a9445e38" };

        private const float Volume = 0.5f;
        private const float MaxRange = 14f;

        /// <summary>Server: a step that spent a sheet, tile or pane sets it in place with a clunk.</summary>
        public static void ServerPlayPlaced(ConstructionRule rule, Vector3 position)
        {
            if (ConstructionInputs.IsMaterial(rule.Input))
            {
                ServerPlay(Placed, position);
            }
        }

        /// <summary>Server: one crowbar pry, as a supply crate's lid comes off.</summary>
        public static void ServerPlayCrowbar(Vector3 position) => ServerPlay(Crowbar[0], position);

        /// <summary>Server: a wrench starting on a bolt.</summary>
        public static void ServerPlayWrench(Vector3 position) => ServerPlay(Wrench, position);

        /// <summary>Server: wirecutters snipping cables (/tg/ <c>wirecutter.ogg</c>).</summary>
        public static void ServerPlayWirecutters(Vector3 position) => ServerPlay(Wirecutters, position);

        /// <summary>Server: a screwdriver turning screws (/tg/ <c>screwdriver.ogg</c>/<c>screwdriver2.ogg</c>).</summary>
        public static void ServerPlayScrewdriver(Vector3 position) =>
            ServerPlay(Screwdriver[Random.Range(0, Screwdriver.Length)], position);

        /// <summary>Server: furniture bolted down or freed, /tg/'s clunk.</summary>
        public static void ServerPlaySecured(Vector3 position) => ServerPlay(Placed, position);

        private static void ServerPlay(string clipId, Vector3 position)
        {
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, clipId, position, null, false, Volume, Random.Range(0.95f, 1.05f),
                    1f, MaxRange);
            }
        }
    }
}

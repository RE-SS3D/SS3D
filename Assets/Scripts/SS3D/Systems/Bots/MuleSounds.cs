using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Furniture.TrashRoom;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>Server: what a MULEbot sounds like (/tg/ <c>mulebot.dm</c> <c>buzz</c>).</summary>
    public static class MuleSounds
    {
        /// <summary>Chime.ogg, registered by <c>AudioContentPrefabRecipes</c>: it reached a beacon.</summary>
        public const string Chime = "4ad6c34edcdc4ffe80ef8aa80d8ef6af";

        /// <summary>BuzzTwo.ogg: it has been stuck for a while.</summary>
        public const string Annoyed = "5d0c6e1f4b7a4c0f9e2b8a37d1f6c254";

        /// <summary>BuzzSigh.ogg: something is in its way, or it won't take that.</summary>
        public const string Sigh = MachineSounds.BuzzSigh;

        /// <summary>Ping.ogg: it can go on.</summary>
        public const string Ping = MachineSounds.Ping;

        private static readonly string[] Thuds =
        {
            "b1d98477f9954f8eb513a936a7b9f130", "162e1f57358040ce8f4c850d1ae74bb5", "ad24268af0904c68851b7d487c65fdae",
        };

        public static void Play(string clip, Vector3 at) => DisposalEffects.Play(clip, at);

        /// <summary>A crate lands on it, or on the floor.</summary>
        public static void PlayThud(Vector3 at) => Play(Thuds[Random.Range(0, Thuds.Length)], at);
    }
}

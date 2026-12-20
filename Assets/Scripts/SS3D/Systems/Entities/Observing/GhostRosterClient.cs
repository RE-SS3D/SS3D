#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using UnityEngine;

namespace SS3D.Systems.Entities.Observing
{
    /// <summary>
    /// Client: how many ghost jump lists this client has received. A living client must never receive one; the
    /// multiplayer check reads it (<c>mppm:ghost-jump</c>).
    /// </summary>
    public static class GhostRosterClient
    {
        public static int ReceivedCount { get; private set; }

        internal static void CountReceived() => ReceivedCount++;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => ReceivedCount = 0;
    }
}

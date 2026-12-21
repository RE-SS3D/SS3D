#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Attributes;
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

        [SessionReset(StateScope.Session, ResetExpect.Clears, Reason = "a count of ghost rosters received this session")]
        private static int ResetStatics()
        {
            int found = ReceivedCount > 0 ? 1 : 0;
            ReceivedCount = 0;
            return found;
        }
    }
}

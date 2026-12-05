using System;
using FishNet.Broadcast;

namespace SS3D.Systems.PlayerControl.Messages
{
    /// <summary>
    /// Client → server once a minute: how the game ran on this client, so the server log holds every player's side
    /// of a playtest (lag, desync and client errors were invisible to it before).
    /// </summary>
    [Serializable]
    public struct ClientHealthReport : IBroadcast
    {
        public float Fps;
        public float P95FrameMs;
        public float MaxFrameMs;
        public int RoundTripMs;
        public int Exceptions;
    }
}

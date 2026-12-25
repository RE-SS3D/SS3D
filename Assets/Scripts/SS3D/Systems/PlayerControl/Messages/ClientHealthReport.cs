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

        /// <summary>Frames of <c>ClientFrameWindow.HitchMs</c> or more.</summary>
        public int Hitches;

        /// <summary>Garbage collections in the minute.</summary>
        public int GcCollections;

        /// <summary>Managed heap in use at report time, MB.</summary>
        public float HeapMb;

        /// <summary>The player-loop phase the minute's slowest frame spent longest in.</summary>
        public string WorstPhase;

        public float WorstPhaseMs;

        /// <summary>Garbage collections during the slowest frame.</summary>
        public int WorstGcCollections;

        /// <summary>
        /// The slowest frame's three slowest phases, GCs and network-tick time, when it was a hitch; else empty. Ticks
        /// (incoming messages and spawns) run inside script Update, so this splits them from the game's own scripts.
        /// </summary>
        public string WorstBreakdown;

        /// <summary>
        /// Share of the minute, 0–1, the player controlled a body or ghost (sampled each second); the rest was the lobby.
        /// Filter on 1 for frame rates from play alone.
        /// </summary>
        public float InRound;

        /// <summary>Average main-thread time per frame, see <c>ClientFrameTimings</c>.</summary>
        public float MainThreadMs;

        /// <summary>Average time per frame the main thread waited to present.</summary>
        public float PresentWaitMs;

        public float RenderThreadMs;

        /// <summary>Average graphics card time per frame; 0 when the driver does not measure it.</summary>
        public float GpuMs;
    }
}

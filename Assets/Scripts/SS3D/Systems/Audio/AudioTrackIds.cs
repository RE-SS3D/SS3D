namespace SS3D.Systems.Audio
{
    /// <summary>
    /// Fixed (non-content-authored) <c>AssetDatabases.Sounds</c> clip ids for personal audio (audio.md §4).
    /// Unlike ambience tracks (content, authored per-area), these are architecturally fixed cues.
    /// Ids are the Unity audio asset GUIDs (same pattern as Comms / Footsteps).
    /// </summary>
    public static class AudioTrackIds
    {
        /// <summary>/tg/'s <c>slowbeat.ogg</c>, its soft-crit heartbeat: pain building toward a collapse.</summary>
        public const string HeartbeatSlow = "96f9f4e5195d419eab342fad46634363";

        /// <summary>/tg/'s <c>fastbeat.ogg</c>, its hard-crit heartbeat: Critical.</summary>
        public const string HeartbeatFast = "dca5484322ef4900958b1a2543d602be";

        /// <summary>FreeSound Under7dude 163383 — heavy breathing (stamina + health max-merge).</summary>
        public const string HeavyBreathing = "b17ea6aba01249a183507785b28ca73c";
        /// <summary>FreeSound ckvoiceover 401336 — calm loop, heard where no air carries anything else (silenced on internals).</summary>
        public const string Breathing = "d6487a9829df4ceaa6afc34160b91d3c";

        /// <summary>World/Collisions/MetalHit1.wav, pitched down, for the magboot toggle (armor.md §6).</summary>
        public const string MagbootClunk = "3cd350866d2be174584b9acd88c39bc6";

        /// <summary>SS14 Effects/internals.ogg (CEV-Eris), the valve opening when internals turn on (armor.md §6).</summary>
        public const string InternalsOn = "d76cadb8dc1a4b93aef05b0740321269";

        /// <summary>SS14 Effects/beep1.ogg — new alert-stack chip ding.</summary>
        public const string AlertCue = "9c25cbf72a814b7daecb30325916da0a";

        /// <summary>SS14 Effects/adminhelp.ogg (CC0), the "bwoink": an admin's message to you (comms.md §7).</summary>
        public const string AdminMessageCue = "e31a744c82a8ceb46a1e48519b860b29";

        public const string Panel = "ad29110d81908efdf8efa944c2965c2b";
    }
}

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>What clients are told about a pipe in trouble; a sound pipe has no entry at all.</summary>
    public struct PipeFault
    {
        public PipeFaultStage Stage;

        /// <summary>How hard gas pours out of it, 0–255.</summary>
        public byte Flow;

        /// <summary>The gas its line holds most of (an <see cref="AtmosConstants"/> gas id), for the jet's colour.</summary>
        public byte Gas;
    }

    public enum PipeFaultStage : byte
    {
        None = 0,

        /// <summary>Its line is over the rating: it creaks, and bursts if that lasts.</summary>
        Straining = 1,

        /// <summary>Torn open, an open end of its line until it is welded.</summary>
        Ruptured = 2,
    }
}

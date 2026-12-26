namespace SS3D.UI.MachineInterface
{
    /// <summary>What the communications console shows of the evacuation (round-end.md §3).</summary>
    public struct CommsConsoleSnapshot
    {
        public int MachineObjectId;

        public string InterfaceId;

        public string ModelLabel;

        public string LocationLabel;

        /// <summary>The console's area has power; without it the screen is dark.</summary>
        public bool Powered;

        /// <summary>An <see cref="SS3D.Systems.Evacuation.EvacPhase"/>.</summary>
        public byte Phase;

        /// <summary>Until the next phase.</summary>
        public int SecondsLeft;

        /// <summary>The shuttle was called automatically.</summary>
        public bool RecallLocked;

        /// <summary>The room the shuttle docks at; empty when it has no name.</summary>
        public string DockName;

        /// <summary>An <see cref="SS3D.Systems.Evacuation.EvacRefusal"/>: why a call wouldn't be taken now, whoever asks.</summary>
        public byte CallRefusal;

        /// <summary>The same for a recall.</summary>
        public byte RecallRefusal;

        /// <summary>Counts the refused presses, so a panel shows each once.</summary>
        public int RefusalSequence;

        public string RefusalText;
    }
}

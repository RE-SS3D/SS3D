namespace SS3D.UI.MachineInterface
{
    /// <summary>What the viewer has in their selected hand, which decides what a click on a wire does.</summary>
    public enum WirePanelTool : byte
    {
        Hand = 0,
        Wirecutters = 1,
        Multitool = 2,
        Other = 3,
    }

    /// <summary>One wire in the bay: its colour, where its two nodes sit, whether it's cut, and its name if known.</summary>
    public struct WirePanelWireSnapshot
    {
        /// <summary><see cref="SS3D.Systems.Engineering.WireColour"/> as a byte.</summary>
        public byte Colour;

        /// <summary>Slot of the top node, 0 = leftmost.</summary>
        public byte Top;

        /// <summary>Slot of the bottom node, 0 = leftmost.</summary>
        public byte Bottom;

        public bool Cut;

        /// <summary>Empty unless the viewer knows this machine's wiring (and empty for a dud even then).</summary>
        public string Name;
    }

    /// <summary>
    /// The wire panel behind a machine's maintenance hatch, as one viewer sees it (the UI bible's wire-panel card).
    /// Per viewer: the tool in hand, gloves, whether they know the wiring, and their own message and shock.
    /// </summary>
    public struct WirePanelSnapshot
    {
        public const int MaxWires = 12;

        public const int MaxLamps = 8;

        public int MachineObjectId;

        public string InterfaceId;

        /// <summary><see cref="SS3D.Systems.Engineering.WireKind"/> as a byte (picks the panel's icon).</summary>
        public byte Kind;

        /// <summary>"Airlock", "Vending machine".</summary>
        public string Title;

        /// <summary>"Engineering Bay 3" (<see cref="MachineAreaLabel"/>).</summary>
        public string Subtitle;

        /// <summary>"closed · bolted · sparking".</summary>
        public string StateLine;

        /// <summary><see cref="WirePanelTool"/> as a byte.</summary>
        public byte HeldTool;

        public bool Insulated;

        /// <summary>Why the viewer can name the wires ("You know this wiring"); empty when they can't.</summary>
        public string KnownReason;

        /// <summary>Electrified with power behind it.</summary>
        public bool Live;

        public WirePanelWireSnapshot[] Wires;

        public string[] LampLabels;

        /// <summary><see cref="SS3D.Systems.Engineering.WireLampTone"/> per lamp, as bytes.</summary>
        public byte[] LampTones;

        /// <summary>Bumped with each message for this viewer, so the panel shows each once.</summary>
        public int SaySequence;

        public string SayText;

        /// <summary>Bumped each time working a wire sparked at this viewer.</summary>
        public int ZapSequence;

        /// <summary>True when the sparks hit (no insulated gloves): the panel flashes red.</summary>
        public bool ZapHurt;

        /// <summary>The wire that sparked, or -1.</summary>
        public sbyte ZapWire;

        /// <summary>Where along it, 0 (top) to 255 (bottom).</summary>
        public byte ZapAt;
    }
}

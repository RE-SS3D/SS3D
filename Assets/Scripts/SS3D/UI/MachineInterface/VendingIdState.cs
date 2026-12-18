namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// What one viewer of a vending machine may do, decided on the server and sent in their snapshot.
    /// </summary>
    public enum VendingIdState : byte
    {
        /// <summary>No ID read since the screen opened.</summary>
        Locked,

        /// <summary>The reader is reading the presented ID.</summary>
        Scanning,

        /// <summary>The ID was read and may buy from this machine.</summary>
        Granted,

        /// <summary>The read failed: no ID is presented (ID slot or hand).</summary>
        NoCard,

        /// <summary>The read failed: the ID lacks the machine's access.</summary>
        Denied,

        /// <summary>The ID-check wire is cut or pulsed off, so anyone may buy (hacking-interface.md).</summary>
        CheckOff,
    }
}

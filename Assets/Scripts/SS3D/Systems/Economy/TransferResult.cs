namespace SS3D.Systems.Economy
{
    /// <summary>What came of sending credits from one account to another.</summary>
    public enum TransferResult : byte
    {
        /// <summary>None was asked for yet.</summary>
        None = 0,
        Sent = 1,
        NoSuchAccount = 2,

        /// <summary>Several people have that name, so it takes the number.</summary>
        SharedName = 3,
        OwnAccount = 4,
        BadAmount = 5,
        CannotAfford = 6,
    }
}

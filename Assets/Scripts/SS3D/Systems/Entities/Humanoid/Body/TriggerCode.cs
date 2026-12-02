namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// A body's latest one-shot with its sequence, in one replicated value, so a client always reads the trigger that goes with
    /// the sequence. Sent as two SyncVars, a client applied the sequence's change before the packed snapshot carrying the
    /// new trigger, played the previous one-shot again, and dropped the new one (mppm:oneshots). Low byte: the sequence;
    /// then the trigger (3 bits), its variant (2) and its windup (5).
    /// </summary>
    public static class TriggerCode
    {
        public static uint Encode(byte sequence, AnimationTriggerId trigger, byte variant, byte windup) =>
            sequence
            | (((uint)trigger & 0x7) << 8)
            | (((uint)variant & 0x3) << 11)
            | (((uint)windup & 0x1F) << 13);

        public static byte Sequence(uint code) => (byte)(code & 0xFF);

        public static AnimationTriggerId Trigger(uint code) => (AnimationTriggerId)((code >> 8) & 0x7);

        public static byte Variant(uint code) => (byte)((code >> 11) & 0x3);

        public static byte Windup(uint code) => (byte)((code >> 13) & 0x1F);

        /// <summary>The next one-shot after <paramref name="code"/>: its sequence one on, wrapping.</summary>
        public static uint Next(uint code, AnimationTriggerId trigger, byte variant, byte windup) =>
            Encode(unchecked((byte)(Sequence(code) + 1)), trigger, variant, windup);
    }
}

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// A one-shot as the code its event carries: the trigger (3 bits), its variant (2) and its windup (5). Each one-shot is its
    /// own event on the body's timeline, so a peer plays it when the event comes due; no sequence tells it a new one arrived.
    /// </summary>
    public static class TriggerCode
    {
        public static uint Encode(AnimationTriggerId trigger, byte variant, byte windup) =>
            ((uint)trigger & 0x7)
            | (((uint)variant & 0x3) << 3)
            | (((uint)windup & 0x1F) << 5);

        public static AnimationTriggerId Trigger(uint code) => (AnimationTriggerId)(code & 0x7);

        public static byte Variant(uint code) => (byte)((code >> 3) & 0x3);

        public static byte Windup(uint code) => (byte)((code >> 5) & 0x1F);
    }
}

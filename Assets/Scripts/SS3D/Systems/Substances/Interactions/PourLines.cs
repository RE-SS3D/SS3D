using FishNet.Object;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// The hand verbs' lines, said to the one doing it only (action-messages.md, target-only on yourself): what moved, or why
    /// nothing did when the server found the vessel changed since the client offered the verb. Keys in the Examine table's
    /// <c>action.</c> range; Action Messages holds their English, with {2} the vessel named and {3} the amount.
    /// </summary>
    public static class PourLines
    {
        public const string PouredInto = "action.pour_into";
        public const string FilledFrom = "action.fill_from";
        public const string Drank = "action.drink";
        public const string Opened = "action.open_vessel";
        public const string AmountSet = "action.pour_amount";
        public const string IsFull = "action.vessel_full";
        public const string IsEmpty = "action.is_empty";
        public const string IsSealed = "action.vessel_sealed";
        public const string IsFrozen = "action.vessel_frozen";
        public const string StomachFull = "action.stomach_full";

        /// <summary>The visibility level target-only has (<c>ActionVisibility.TargetOnly</c>).</summary>
        private const byte TargetOnly = 2;

        /// <summary>A line to the actor about <paramref name="vessel"/>, with <paramref name="amountMl"/> as {3} (NaN: none).</summary>
        public static InteractionNarration ToActor(InteractionEvent interactionEvent, string key, NetworkObject vessel,
            float amountMl = float.NaN) =>
            new(key, TargetOnly, null, InteractionNarration.ActorOf(interactionEvent), vessel, amountMl);

        /// <summary>
        /// Why nothing would pour from <paramref name="from"/> into <paramref name="into"/>, in the order a player would want to
        /// hear it; null when something would.
        /// </summary>
        public static string RefusalFor(SubstanceContainer from, SubstanceContainer into, out SubstanceContainer about)
        {
            about = from;
            if (from == null || into == null)
            {
                return null;
            }

            if (!from.IsOpen)
            {
                return IsSealed;
            }

            if (!into.IsOpen)
            {
                about = into;
                return IsSealed;
            }

            if (from.IsEmpty)
            {
                return IsEmpty;
            }

            if (!from.HasLoose)
            {
                return IsFrozen;
            }

            if (into.RemainingVolumeMl <= SubstanceConstants.VolumeEpsilonMl)
            {
                about = into;
                return IsFull;
            }

            return null;
        }
    }
}

using FishNet.Object;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Substances;

namespace SS3D.Systems.Botany
{
    /// <summary>
    /// What the tray's verbs say (action-messages.md). Keys in the Examine table's <c>action.</c> range; Action Messages holds
    /// their English, with {0} the actor, {1} the tray and {2} the item.
    /// </summary>
    public static class BotanyLines
    {
        public const string Planted = "action.botany_planted";
        public const string GraftPlanted = "action.botany_graft_planted";
        public const string Harvested = "action.botany_harvested";
        public const string HarvestedNothing = "action.botany_harvested_nothing";
        public const string ClearedDead = "action.botany_cleared_dead";
        public const string Weeded = "action.botany_weeded";
        public const string DugOut = "action.botany_dug_out";
        public const string Composted = "action.botany_composted";
        public const string TrayFull = "action.botany_tray_full";
        public const string GraftCut = "action.botany_graft_cut";
        public const string GraftJoined = "action.botany_graft_joined";
        public const string GeneCut = "action.botany_gene_cut";
        public const string SeedsMade = "action.botany_seeds_made";
        public const string SeedsStored = "action.botany_seeds_stored";
        public const string BagEmptied = "action.botany_bag_emptied";
        public const string BagNothing = "action.botany_bag_nothing";
        public const string HopperFull = "action.botany_hopper_full";
        public const string Loaded = "action.botany_loaded";

        private const byte Public = 0;
        private const byte TargetOnly = 2;

        /// <summary>A line everyone near reads.</summary>
        public static InteractionNarration ToAll(InteractionEvent interactionEvent, string key, NetworkObject about, NetworkObject item = null) =>
            new(key, Public, InteractionNarration.ActorOf(interactionEvent), about, item);

        /// <summary>A line only the one doing it reads; {2} is <paramref name="about"/>.</summary>
        public static InteractionNarration ToActor(InteractionEvent interactionEvent, string key, NetworkObject about, float ml = float.NaN) =>
            new(key, TargetOnly, null, InteractionNarration.ActorOf(interactionEvent), about, ml);
    }
}

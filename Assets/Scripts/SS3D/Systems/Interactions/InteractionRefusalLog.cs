using System.Collections.Generic;
using System.Runtime.CompilerServices;
using FishNet.Connection;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Logging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.PlayerControl;
using UnityEngine;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// Writes the server's line for an interaction it refused (<see cref="InteractionController"/>'s revalidation, #192):
    /// who asked, the failing check, and for Drop how far the eye's line of sight missed the clicked point, otherwise how
    /// far the target is and which container the server has it in. Both say how far the server's eye is from the client's,
    /// and how many of the owner's movement inputs the server held unstepped (<see cref="ReachLead.ServerQueuedInputsFor"/>,
    /// -1 for a body it doesn't step for a remote owner): a deep queue is why the eyes are apart.
    /// The line is Debug, since a click on a stale view is refused rightly, and a warning only when the same refusal keeps
    /// coming (<see cref="RefusalStreaks"/>).
    /// </summary>
    internal static class InteractionRefusalLog
    {
        public const string TargetGone = "the item no longer exists on the server";

        public const string InvalidInventorySource = "source is not this body, part of it, or the item in its selected hand";

        /// <summary>Each refusing body's streaks, gone with it or at the round reset.</summary>
        [RoundScoped]
        private static readonly ConditionalWeakTable<object, RefusalStreaks> Streaks = new();

        public static void Write(
            object sender,
            NetworkConnection owner,
            GameObject targetGameObject,
            Vector3 point,
            InteractionIdentifier id,
            InteractionPipeline.ViabilityFailure reason,
            Vector3 serverEye,
            Vector3 clientEye)
        {
            float eyeDelta = RpcInput.IsFinite(clientEye) ? Vector3.Distance(serverEye, clientEye) : -1f;
            string ckey = CkeyOf(owner);
            float distance = targetGameObject != null ? Vector3.Distance(serverEye, targetGameObject.transform.position) : -1f;
            long queued = ReachLead.ServerQueuedInputsFor(sender as Component);
            if (id.InteractionId == InteractionId.Of<DropInteraction>())
            {
                WriteLine(sender, targetGameObject, id,
                    "Server refused {interactionId} on {target} for {ckey}: {reason}. LOS miss {losMiss:F3} m (allowed {losTolerance} m), server/client eye delta {eyeDelta:F3} m, {queued} inputs queued",
                    id.InteractionId, targetGameObject, ckey, reason,
                    DropInteraction.LineOfSightMiss(serverEye, point), DropInteraction.LineOfSightTolerance, eyeDelta, queued);
                return;
            }

            // Where the server thinks the target is: an item the client shows loose may sit in a container here.
            Item item = targetGameObject != null ? targetGameObject.GetComponent<Item>() : null;
            string container = item != null && item.Container != null ? item.Container.ContainerName : "none";
            WriteLine(sender, targetGameObject, id,
                "Server refused {interactionId} at target index {targetIndex} on {target} for {ckey}: {reason}. " +
                "Eye distance {distance:F2} m, target container {container}, server/client eye delta {eyeDelta:F3} m, {queued} inputs queued",
                id.InteractionId, id.TargetComponentIndex, targetGameObject, ckey, reason, distance, container, eyeDelta, queued);
        }

        /// <summary>
        /// The server's line for an inventory interaction (a slot or held item, no world point) it refused: who asked,
        /// with what, on what, and why.
        /// </summary>
        public static void WriteInventory(
            object sender,
            NetworkConnection owner,
            GameObject targetGameObject,
            GameObject sourceObject,
            InteractionIdentifier id,
            string reason)
        {
            WriteLine(sender, targetGameObject, id,
                "Server refused inventory interaction {interactionId} at target index {targetIndex} on {target} with {source} for {ckey}: {reason}",
                id.InteractionId, id.TargetComponentIndex, targetGameObject, sourceObject, CkeyOf(owner), reason);
        }

        /// <summary>An inventory interaction the server's own pass didn't offer: <see cref="InteractionPipeline.ExplainNotViable"/> says which check refused it.</summary>
        public static void WriteInventoryNotViable(
            object sender,
            NetworkConnection owner,
            GameObject targetGameObject,
            GameObject sourceObject,
            InteractionIdentifier id,
            List<IInteractionTarget> targets,
            InteractionEvent interactionEvent,
            IntentType intent)
        {
            IInteractionSource source = interactionEvent.Source;
            List<InteractionEntry> discovered = InteractionPipeline.Discover(source, targets, interactionEvent);
            InteractionPipeline.ViabilityFailure reason = InteractionPipeline.ExplainNotViable(source, discovered, interactionEvent, intent, id);
            WriteInventory(sender, owner, targetGameObject, sourceObject, id, reason.ToString());
        }

        /// <summary>
        /// An interaction that resolved but failed the server's gameplay gates (intent, source veto). Inventory interactions
        /// pass their <paramref name="sourceObject"/>; world ones pass null.
        /// </summary>
        public static void WriteGameplayGate(
            object sender,
            NetworkConnection owner,
            GameObject targetGameObject,
            GameObject sourceObject,
            InteractionIdentifier id,
            IInteraction interaction,
            IntentType intent)
        {
            string reason = !InteractionPipeline.MatchesIntent(interaction, intent)
                ? $"{InteractionPipeline.ViabilityFailure.WrongIntent} ({intent})"
                : InteractionPipeline.ViabilityFailure.SourceRefused.ToString();
            if (sourceObject != null)
            {
                WriteInventory(sender, owner, targetGameObject, sourceObject, id, reason);
                return;
            }

            WriteLine(sender, targetGameObject, id, "Server refused {interactionId} on {target} for {ckey}: {reason}", id.InteractionId, targetGameObject, CkeyOf(owner), reason);
        }

        /// <summary>Every refusal goes through here: Debug, or a warning when it is the one that makes a streak.</summary>
        private static void WriteLine(object sender, GameObject targetGameObject, InteractionIdentifier id, string template, params object[] values)
        {
            // An item that is gone can't be told from another that is gone, so late clicks on several would look like one streak.
            if (targetGameObject != null
                && Streaks.GetOrCreateValue(sender).Add(targetGameObject.GetHashCode(), id.InteractionId, Time.unscaledTime))
            {
                Log.Warning(sender, "Repeated: " + template, Logs.Generic, values);
                return;
            }

            Log.Debug(sender, template, Logs.Generic, values);
        }

        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            Streaks.Clear();
            return 0;
        }

        public static string CkeyOf(NetworkConnection owner)
        {
            return SubSystems.TryGet(out PlayerSubSystem players) ? players.GetCkey(owner) ?? "?" : "?";
        }
    }
}

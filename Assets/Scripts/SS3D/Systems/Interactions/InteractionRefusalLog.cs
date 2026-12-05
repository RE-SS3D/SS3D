using FishNet.Connection;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Logging;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.PlayerControl;
using UnityEngine;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// Writes the server's line for an interaction it refused (<see cref="InteractionController"/>'s revalidation, #192):
    /// who asked, the failing check, and for Drop how far the eye's line of sight missed the clicked point, otherwise how
    /// far the target is and which container the server has it in. Both say how far the server's eye is from the client's.
    /// </summary>
    internal static class InteractionRefusalLog
    {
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
            string ckey = SubSystems.TryGet(out PlayerSubSystem players) ? players.GetCkey(owner) ?? "?" : "?";
            float distance = targetGameObject != null ? Vector3.Distance(serverEye, targetGameObject.transform.position) : -1f;
            if (id.GenericName == "Drop")
            {
                Log.Warning(sender,
                    "Server refused {genericName} on {target} for {ckey}: {reason}. LOS miss {losMiss:F3} m (allowed {losTolerance} m), server/client eye delta {eyeDelta:F3} m",
                    Logs.Generic, id.GenericName, targetGameObject, ckey, reason,
                    DropInteraction.LineOfSightMiss(serverEye, point), DropInteraction.LineOfSightTolerance, eyeDelta);
                return;
            }

            // Where the server thinks the target is: an item the client shows loose may sit in a container here.
            Item item = targetGameObject != null ? targetGameObject.GetComponent<Item>() : null;
            string container = item != null && item.Container != null ? item.Container.ContainerName : "none";
            Log.Warning(sender,
                "Server refused {genericName} at target index {targetIndex} on {target} for {ckey}: {reason}. " +
                "Eye distance {distance:F2} m, target container {container}, server/client eye delta {eyeDelta:F3} m",
                Logs.Generic, id.GenericName, id.TargetComponentIndex, targetGameObject, ckey, reason, distance, container, eyeDelta);
        }
    }
}

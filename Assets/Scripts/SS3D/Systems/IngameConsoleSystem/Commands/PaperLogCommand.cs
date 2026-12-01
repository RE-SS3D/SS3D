using System.Collections.Generic;
using System.Linq;
using SS3D.Permissions;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Paper;
using UnityEngine;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Admin: who wrote, drew on or stamped a page, and when (<see cref="CanvasEditLog"/>). It reads the page in the
    /// caller's hands, or failing that the written page nearest them (a note on a door, a slip on a crate, a sheet on
    /// a table). Players never see this; it's for moderation.
    /// </summary>
    public class PaperLogCommand : Command
    {
        private const float MaxDistance = 3f;

        public override string Name => "paperlog";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Who wrote, drew on or stamped the paper in your hand, or the written paper nearest you";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            Entity entity = context.CallerEntity;
            if (entity == null)
            {
                return CommandResult.Error("you have no body to look from - embark first");
            }

            NetworkedCanvas canvas = Held(entity);
            if (canvas == null)
            {
                canvas = Nearest(entity.Transform.position);
            }

            if (canvas == null)
            {
                return CommandResult.Error($"No paper in your hands and no written paper within {MaxDistance:F0} m");
            }

            return CommandResult.Success(canvas.ServerLog.Format($"Paper log for {canvas.name} (#{canvas.ObjectId}):"));
        }

        private static NetworkedCanvas Held(Entity entity)
        {
            Hands hands = entity.GetComponentInChildren<Hands>();
            if (hands == null || hands.PlayerHands == null)
            {
                return null;
            }

            foreach (Hand hand in hands.PlayerHands)
            {
                if (hand != null && hand.ItemInHand != null && hand.ItemInHand.TryGetComponent(out NetworkedCanvas held))
                {
                    return held;
                }
            }

            return null;
        }

        /// <summary>The nearest page with anything on it (or any log), so a blank sheet doesn't hide the note behind it.</summary>
        private static NetworkedCanvas Nearest(Vector3 position)
        {
            IEnumerable<NetworkedCanvas> pages = Object.FindObjectsByType<NetworkedCanvas>(FindObjectsSortMode.None)
                .Where(page => page.IsServer && page.ServerLog.Entries.Count > 0)
                .Where(page => Vector3.Distance(page.transform.position, position) <= MaxDistance);
            return pages.OrderBy(page => Vector3.Distance(page.transform.position, position)).FirstOrDefault();
        }
    }
}

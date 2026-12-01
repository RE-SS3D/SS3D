using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Comms;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// An admin's message to one player (comms.md §7, admin-tools.md §3): it stays in their OOC column until
    /// dismissed and plays the bwoink. Admins may write first. Replies wait for the Admin help channel.
    /// </summary>
    public class PmCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Params = new[] { P.Target(), P.Rest("message") };

        public override string Name => "pm";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Send a player a private admin message that stays on their screen until dismissed";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Params;
        public override string Example => "me please stop bolting the bridge doors";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            CommandTarget target = args.Target();
            if (target.Player == null || target.Player.Owner == null || !target.Player.Owner.IsActive)
            {
                return CommandResult.Error($"{target.DisplayName} has no connected player.");
            }

            if (!SubSystems.TryGet(out CommsSubSystem comms)
                || !comms.SendAdminMessageTo(target.Player.Owner, target.Player.Ckey, context.Ckey, args.Text("message")))
            {
                return CommandResult.Error("The message is empty.");
            }

            return CommandResult.Success($"Sent to {target.Player.Ckey}.");
        }
    }
}

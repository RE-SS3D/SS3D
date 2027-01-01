using System.Collections.Generic;
using SS3D.Permissions;
using SS3D.Systems.Admin;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>Lifts a ban by name or number (admin-tools.md §7).</summary>
    public class UnbanCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Params = new[] { P.Text("name") };

        public override string Name => "unban";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Lift a ban, by name or by its number in banlist (#12)";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Params;
        public override string Example => "someone";

        public override CommandResult Perform(CommandContext context, CommandArgs args) =>
            Moderation.Unban(context.Ckey, args.Text("name"), out string answer) ? CommandResult.Success(answer) : CommandResult.Error(answer);
    }
}

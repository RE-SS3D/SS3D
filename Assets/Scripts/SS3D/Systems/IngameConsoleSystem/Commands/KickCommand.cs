using System.Collections.Generic;
using SS3D.Permissions;
using SS3D.Systems.Admin;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Ends a player's connection with a reason they read (admin-tools.md §7); they may rejoin at once. Takes a name, not a
    /// target: someone in the lobby has no body to find.
    /// </summary>
    public class KickCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Params = new[]
        {
            P.Text("name").Suggest(CommandValues.Players), P.Rest("reason").Optional(),
        };

        public override string Name => "kick";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Disconnect a player, who may rejoin; they read the reason";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Params;
        public override string Example => "someone shouting over the radio";

        public override CommandResult Perform(CommandContext context, CommandArgs args) =>
            Moderation.Kick(context.Ckey, args.Text("name"), args.Text("reason"), out string answer)
                ? CommandResult.Success(answer)
                : CommandResult.Error(answer);
    }
}

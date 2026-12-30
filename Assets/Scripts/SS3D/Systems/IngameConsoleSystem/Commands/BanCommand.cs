using System.Collections.Generic;
using System.Linq;
using SS3D.Permissions;
using SS3D.Systems.Admin;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>Keeps a player out for a time or for good (admin-tools.md §7). The name needn't be connected.</summary>
    public class BanCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Params = new[]
        {
            P.Text("name").Suggest(CommandValues.Players),
            P.Text("length").Suggest(_ => new[] { "1h", "1d", "7d", "2w", "perm" }.Select(length => new CommandValue(length, null))),
            P.Rest("reason"),
        };

        public override string Name => "ban";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Ban a name and its address, for 30m, 12h, 7d, 2w or perm; they read the reason";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Params;
        public override string Example => "someone 7d killing people at round start";

        public override CommandResult Perform(CommandContext context, CommandArgs args) =>
            Moderation.Ban(context.Ckey, args.Text("name"), args.Text("length"), args.Text("reason"), out string answer)
                ? CommandResult.Success(answer)
                : CommandResult.Error(answer);
    }
}

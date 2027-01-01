using SS3D.Permissions;
using SS3D.Systems.Admin;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>The bans in force (admin-tools.md §7). It says whether an address is kept, never which.</summary>
    public class BanListCommand : Command
    {
        public override string Name => "banlist";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Show who is banned, why, for how long and by whom";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override string Example => "";

        public override CommandResult Perform(CommandContext context, CommandArgs args) =>
            Moderation.List(out string answer) ? CommandResult.Success(answer) : CommandResult.Error(answer);
    }
}

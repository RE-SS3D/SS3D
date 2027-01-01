using System.Collections.Generic;
using SS3D.Permissions;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Admin: dusts the target (/tg/ <c>dust</c>, <see cref="Entities.Entity.TryServerDust"/>): it dies, a player in it
    /// becomes a ghost, what it carried is destroyed, and ash is left where it stood, with a person's bones.
    /// </summary>
    public class DustCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Params = new[] { P.Target() };

        public override string Name => "dust";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Turn the target to ash, with everything it carried; a person leaves bones too";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Params;
        public override string Example => "nearest";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            CommandTarget target = args.Target();
            return target.Entity.TryServerDust(out string refusal)
                ? CommandResult.Success($"Dusted {target.DisplayName}")
                : CommandResult.Error($"Can't dust {target.DisplayName}: {refusal}");
        }
    }
}

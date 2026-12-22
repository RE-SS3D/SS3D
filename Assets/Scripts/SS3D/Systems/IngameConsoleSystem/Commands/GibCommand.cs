using System.Collections.Generic;
using SS3D.Permissions;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    public class GibCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Params = new[] { P.Target() };

        public override string Name => "gib";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Burst the target: a person into organs, limbs and blood, a creature into blood, a bot into its parts";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Params;
        public override string Example => "nearest";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            CommandTarget target = args.Target();
            return target.Entity.TryServerGib(out string refusal)
                ? CommandResult.Success($"Gibbed {target.DisplayName}")
                : CommandResult.Error($"Can't gib {target.DisplayName}: {refusal}");
        }
    }
}

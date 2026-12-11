using System.Collections.Generic;
using SS3D.Permissions;
using SS3D.Systems.Health;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    public class GibCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Params = new[] { P.Target() };

        public override string Name => "gib";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Burst the target into organs, limbs, guts and blood";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Params;
        public override string Example => "nearest";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            CommandTarget target = args.Target();
            if (!HealthTargets.TryGetHealth(target, out HumanHealthController health, out CommandResult error))
            {
                return error;
            }

            return HumanGibbing.TryServerGib(health, out string refusal)
                ? CommandResult.Success($"Gibbed {target.DisplayName}")
                : CommandResult.Error($"Can't gib {target.DisplayName}: {refusal}");
        }
    }
}

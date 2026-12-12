using System.Collections.Generic;
using SS3D.Permissions;
using SS3D.Systems.Health;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>Sets a body's blood ratio, to test the blood bands (health.md §2) without bleeding it out.</summary>
    public class BloodCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Params = new[]
        {
            P.Target(),
            P.Float("ratio").Range(0, 1),
        };

        public override string Name => "blood";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Set the blood ratio (0–1; below 0.6 is faint, 0.4 is critical)";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Params;
        public override string Example => "me 0.5";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            if (!HealthTargets.TryGetHealth(args.Target(), out HumanHealthController health, out CommandResult error))
            {
                return error;
            }

            float ratio = args.Float("ratio");
            if (!health.SetPool(SystemicPool.Blood, ratio))
            {
                return CommandResult.Error($"{args.Target().DisplayName} is invincible");
            }

            return CommandResult.Success($"Blood set to {ratio:0.##}: {args.Target().DisplayName}");
        }
    }
}

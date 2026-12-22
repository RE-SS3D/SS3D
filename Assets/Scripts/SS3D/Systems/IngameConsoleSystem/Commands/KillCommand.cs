using System.Collections.Generic;
using SS3D.Permissions;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    public class KillCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Params = new[] { P.Target() };

        public override string Name => "kill";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Kill the target: a person, a creature or a bot (a person by brain death, so health reflects it)";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Params;
        public override string Example => "nearest";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            CommandTarget target = args.Target();
            if (!target.Entity.CanDie)
            {
                return CommandResult.Error($"{target.DisplayName} is dead already, or a ghost");
            }

            // A person dies by the brain, the one death trigger (health.md), so their health shows it (Human.Kill).
            target.Entity.Kill();

            return CommandResult.Success($"Player killed: {target.DisplayName}");
        }
    }
}

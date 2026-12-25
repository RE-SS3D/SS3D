using System.Collections.Generic;
using SS3D.Permissions;
using SS3D.Systems.Hunger;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    public class HungerCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Params = new[]
        {
            P.Target(),
            P.Int("value").Range(HungerState.Full, HungerState.Max).Default(HungerState.Neutral, "neutral"),
        };

        public override string Name => "hunger";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Set how hungry a body is: -10 full, 0 neutral, 10, 20 and 30 slightly, moderately and very hungry";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Params;
        public override string Example => "me 30";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            if (!args.Target().TryGetComponent(out HungerController hunger))
            {
                return CommandResult.Error($"{args.Target().DisplayName} doesn't get hungry");
            }

            int before = hunger.ServerValue;
            hunger.ServerSet(args.Int("value"));
            return CommandResult.Success($"Hunger {before} → {hunger.ServerValue}");
        }
    }
}

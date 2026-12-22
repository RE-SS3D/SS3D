using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Entities;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>Puts the admin in another body, as the inspector's Take control does; a player in it becomes a ghost.</summary>
    public class ControlCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Params = new[] { P.Target() };

        public override string Name => "control";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Take over the target's body: a person, a creature or a bot; a player in it becomes a ghost";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Params;
        public override string Example => "nearest";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            CommandTarget target = args.Target();
            return SubSystems.Get<MindSubSystem>().TryServerTakeControl(context.CallerEntity, target.Entity, out string refusal)
                ? CommandResult.Success($"you control {target.DisplayName} now")
                : CommandResult.Error($"can't take control of {target.DisplayName}: {refusal}");
        }
    }
}

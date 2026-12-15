using System.Collections.Generic;
using SS3D.Permissions;
using SS3D.Systems.Health;
using SS3D.Systems.StructuralDamage;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Admin: gibs the target and sets off a blast on the tile it lay on, reaching only the tiles beside it, but hard
    /// enough there to break a reinforced wall: a body against the hull opens the room to space.
    /// </summary>
    public class ExplodeCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Params = new[] { P.Target() };

        public override string Name => "explode";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Gib the target in a blast that breaks the walls beside it";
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

            return BodyExplosion.TryServerExplode(health, out string refusal)
                ? CommandResult.Success($"Exploded {target.DisplayName}")
                : CommandResult.Error($"Can't explode {target.DisplayName}: {refusal}");
        }
    }
}

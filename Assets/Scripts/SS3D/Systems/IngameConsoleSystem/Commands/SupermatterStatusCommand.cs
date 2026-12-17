using System.Text;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Supermatter;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Every supermatter crystal's numbers with their factors and absorbed gas (supermatter-engine.plan.md
    /// decision 6): the readout between the crystal and its monitor.
    /// </summary>
    public class SupermatterStatusCommand : Command
    {
        public override string Name => "smstatus";
        public override CommandCategory Category => CommandCategory.Debug;
        public override string Description => "Show each supermatter crystal's power, damage, limits and gas, factor by factor";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override string Example => string.Empty;

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            if (SceneRegistry<SupermatterCrystal>.Count == 0)
            {
                return CommandResult.Success("No supermatter crystal exists.");
            }

            var text = new StringBuilder();
            foreach (SupermatterCrystal crystal in SceneRegistry<SupermatterCrystal>.All)
            {
                text.AppendLine($"Crystal at {crystal.Coord.Grid.x},{crystal.Coord.Grid.y}");
                text.AppendLine(SupermatterReport.Describe(crystal.Model));
            }

            return CommandResult.Success(text.ToString().TrimEnd());
        }
    }
}

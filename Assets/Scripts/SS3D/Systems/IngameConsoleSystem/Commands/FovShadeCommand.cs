using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Vision;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Sets how bright your room is where you have no line of sight, in the tile view of your own field of view
    /// (systems/fov.md Rooms). A trial knob.
    /// </summary>
    public class FovShadeCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Declared = new[]
        {
            P.Float("brightness").Range(0, 1),
        };

        public override string Name => "fovshade";
        public override CommandCategory Category => CommandCategory.Debug;
        public override string Description => "Brightness of your room out of line of sight, 0 (black) to 1";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.User;
        public override CommandType Type => CommandType.Local;
        public override IReadOnlyList<CommandParameter> Parameters => Declared;
        public override string Example => "0.15";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            if (!SubSystems.TryGet(out VisionSubSystem vision))
            {
                return CommandResult.Error("This process has no field of view.");
            }

            vision.OutOfSightBrightness = args.Float("brightness");
            return CommandResult.Success($"Out of sight brightness {vision.OutOfSightBrightness:0.##}");
        }
    }
}

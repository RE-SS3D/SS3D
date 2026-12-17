using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Vision;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Sets how round the corners of your own field of view's outline are, in the tile views (systems/fov.md Rooms).
    /// A trial knob.
    /// </summary>
    public class FovRoundCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Declared = new[]
        {
            P.Float("radius").Range(0, 0.5),
        };

        public override string Name => "fovround";
        public override CommandCategory Category => CommandCategory.Debug;
        public override string Description => "Corner radius of the field of view in tiles, 0 (square) to 0.5";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.User;
        public override CommandType Type => CommandType.Local;
        public override IReadOnlyList<CommandParameter> Parameters => Declared;
        public override string Example => "0.3";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            if (!SubSystems.TryGet(out VisionSubSystem vision))
            {
                return CommandResult.Error("This process has no field of view.");
            }

            vision.CornerRadius = args.Float("radius");
            return CommandResult.Success($"Corner radius {vision.CornerRadius:0.##} tiles");
        }
    }
}

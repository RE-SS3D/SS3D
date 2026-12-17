using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Vision;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Sets how long your own field of view takes to fade a change, in the tile views (systems/fov.md Rooms). A trial
    /// knob.
    /// </summary>
    public class FovFadeCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Declared = new[]
        {
            P.Float("seconds").Range(0, 1),
        };

        public override string Name => "fovfade";
        public override CommandCategory Category => CommandCategory.Debug;
        public override string Description => "Seconds the field of view takes to fade a change, 0 (at once) to 1";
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

            vision.FadeSeconds = args.Float("seconds");
            return CommandResult.Success($"Fade {vision.FadeSeconds:0.##} seconds");
        }
    }
}

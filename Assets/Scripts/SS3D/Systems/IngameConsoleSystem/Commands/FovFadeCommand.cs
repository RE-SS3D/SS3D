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
            P.Float("show").Range(0, 2),
            P.Float("hide").Default(0.35f).Range(0, 3),
        };

        public override string Name => "fovfade";
        public override CommandCategory Category => CommandCategory.Debug;
        public override string Description => "Seconds the field of view takes to light up, and to fade out; 0 is at once";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.User;
        public override CommandType Type => CommandType.Local;
        public override IReadOnlyList<CommandParameter> Parameters => Declared;
        public override string Example => "0.2 0.5";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            if (!SubSystems.TryGet(out VisionSubSystem vision))
            {
                return CommandResult.Error("This process has no field of view.");
            }

            vision.FadeSeconds = args.Float("show");
            vision.HideSeconds = args.Float("hide");
            return CommandResult.Success($"Lights up in {vision.FadeSeconds:0.##} s, fades out in {vision.HideSeconds:0.##} s");
        }
    }
}

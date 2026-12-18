using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Vision;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Sets how far round you your own field of view also takes sight from, in the tile view (systems/fov.md Rooms). A
    /// trial knob.
    /// </summary>
    public class FovWideCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Declared = new[]
        {
            P.Float("tiles").Range(0, 3),
        };

        public override string Name => "fovwide";
        public override CommandCategory Category => CommandCategory.Debug;
        public override string Description => "Tiles round you that sight is also taken from, 0 (narrow) to 3";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.User;
        public override CommandType Type => CommandType.Local;
        public override IReadOnlyList<CommandParameter> Parameters => Declared;
        public override string Example => "2.5";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            if (!SubSystems.TryGet(out VisionSubSystem vision))
            {
                return CommandResult.Error("This process has no field of view.");
            }

            vision.SightSpread = args.Float("tiles");
            return CommandResult.Success($"Sight spread {vision.SightSpread:0.##} tiles");
        }
    }
}

using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Vision;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Sets how near an open door or window has to be for your own field of view to show the whole room behind it, in the
    /// tile view (systems/fov.md Rooms). A trial knob.
    /// </summary>
    public class FovDoorCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Declared = new[]
        {
            P.Float("tiles").Range(0, 12),
        };

        public override string Name => "fovdoor";
        public override CommandCategory Category => CommandCategory.Debug;
        public override string Description => "Show the whole room behind doors and windows within this many tiles; 0 looks through them in a line";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.User;
        public override CommandType Type => CommandType.Local;
        public override IReadOnlyList<CommandParameter> Parameters => Declared;
        public override string Example => "5";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            if (!SubSystems.TryGet(out VisionSubSystem vision))
            {
                return CommandResult.Error("This process has no field of view.");
            }

            vision.DoorRange = args.Float("tiles");
            return CommandResult.Success($"Rooms show behind doors within {vision.DoorRange:0.##} tiles");
        }
    }
}

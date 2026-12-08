using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Screens;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Sets the player camera's zoom, as the scroll wheel would: 3 is the closest, 15 the furthest out. Lets a scripted
    /// perf run (<c>console zoom 15</c>) measure the zoomed-out view without OS input.
    /// </summary>
    public class ZoomCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Declared = new[]
        {
            P.Float("distance"),
        };

        public override string Name => "zoom";
        public override CommandCategory Category => CommandCategory.Debug;
        public override string Description => "Set the camera zoom, 3 (closest) to 15 (furthest)";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.User;
        public override CommandType Type => CommandType.Local;
        public override IReadOnlyList<CommandParameter> Parameters => Declared;
        public override string Example => "15";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            CameraFollow follow = SubSystems.Get<CameraSubSystem>().PlayerCamera is { } camera ? camera.GetComponent<CameraFollow>() : null;
            if (follow == null)
            {
                return CommandResult.Error("No player camera to zoom.");
            }

            float distance = follow.SetZoomDistance(args.Float("distance"));
            return CommandResult.Success($"Camera zoom {distance:0.#}");
        }
    }
}

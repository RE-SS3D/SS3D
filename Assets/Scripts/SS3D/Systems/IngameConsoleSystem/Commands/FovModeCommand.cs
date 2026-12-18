using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Vision;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Switches your own field of view between the tile views and the rays, to compare them (systems/fov.md Rooms).
    /// </summary>
    public class FovModeCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Declared = new[]
        {
            P.Choice("mode", "tiles", "rooms", "sight", "status").Default("status"),
        };

        public override string Name => "fovmode";
        public override CommandCategory Category => CommandCategory.Debug;
        public override string Description => "Field of view: tiles (rooms and line of sight), rooms, sight (rays), or show which";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.User;
        public override CommandType Type => CommandType.Local;
        public override IReadOnlyList<CommandParameter> Parameters => Declared;
        public override string Example => "rooms";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            if (!SubSystems.TryGet(out VisionSubSystem vision))
            {
                return CommandResult.Error("This process has no field of view.");
            }

            string mode = args.Text("mode");
            if (mode != "status")
            {
                vision.Mode = mode switch
                {
                    "tiles" => VisionMode.TileSight,
                    "rooms" => VisionMode.Rooms,
                    _ => VisionMode.LineOfSight,
                };
            }

            string now = vision.Mode switch
            {
                VisionMode.TileSight => "tiles",
                VisionMode.Rooms => "rooms",
                _ => "sight",
            };
            return CommandResult.Success($"Field of view: {now}");
        }
    }
}

using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Gravity;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Turns the station's gravity on or off at once (design gravity.md §2), with the shake and alert everyone feels when it
    /// changes. Every gravity generator is forced to match: full and running, or empty with its breaker down. A map with no
    /// generator holds the setting on its own. An unpowered generator forced on runs down as usual.
    /// </summary>
    public class GravityCommand : Command
    {
        private const string Toggle = "toggle";

        private static readonly IReadOnlyList<CommandParameter> Declared = new[]
        {
            P.Choice("mode", Toggle, "on", "off").Default(Toggle),
        };

        public override string Name => "gravity";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Turn the station's gravity on or off at once, gravity generators included";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Declared;
        public override string Example => "off";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            if (!SubSystems.TryGet(out GravitySubSystem gravity))
            {
                return CommandResult.Error("This server has no gravity system.");
            }

            string mode = args.Text("mode");
            bool on = mode == Toggle ? !gravity.StationHasGravity : mode == "on";
            int generators = gravity.ServerSetGravity(on);
            string machines = generators switch
            {
                0 => "There is no gravity generator; the station holds it.",
                1 => "The gravity generator was set to match.",
                _ => $"All {generators} gravity generators were set to match.",
            };
            return CommandResult.Success($"Gravity {(on ? "on" : "off")}. {machines}");
        }
    }
}

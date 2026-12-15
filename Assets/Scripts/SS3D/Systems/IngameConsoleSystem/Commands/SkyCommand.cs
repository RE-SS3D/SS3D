using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.SpaceSky;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Shows the round's space sky, or previews others on this client only (rendering-lighting.md §9): <c>sky roll</c> for a
    /// random one, <c>sky body gas</c> for a given body, <c>sky seed 1234</c> to see one again, <c>sky round</c> to go back.
    /// Cosmetic and local: other players keep the round's sky.
    /// </summary>
    public class SkyCommand : Command
    {
        private IReadOnlyList<Subcommand> _subcommands;

        public override string Name => "sky";
        public override CommandCategory Category => CommandCategory.Debug;
        public override string Description => "Show the space sky, or preview others on your screen only";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.User;
        public override CommandType Type => CommandType.Local;
        public override string Example => "body gas";

        public override IReadOnlyList<Subcommand> Subcommands => _subcommands ??= new[]
        {
            new Subcommand("info", "Describe the sky on screen", (_, _) => Run(sky => sky.Look.Description)),
            new Subcommand("roll", "Preview a random sky", (_, _) => Run(sky => sky.Preview(null, null))),
            new Subcommand("body", "Preview a random sky with this body",
                (_, args) => Run(sky => sky.Preview(null, ParseBody(args.Text("kind")))),
                P.Choice("kind", "none", "gas", "star", "rocky")),
            new Subcommand("seed", "Preview the sky of this seed", (_, args) => Run(sky => sky.Preview(args.Int("seed"), null)),
                P.Int("seed")),
            new Subcommand("round", "Back to the round's sky", (_, _) => Run(sky => sky.EndPreview())),
        };

        private static CommandResult Run(System.Func<SpaceSkySubSystem, string> action)
        {
            if (!SubSystems.TryGet(out SpaceSkySubSystem sky))
            {
                return CommandResult.Error("No space sky here (a dedicated server draws none).");
            }

            return CommandResult.Success(action(sky));
        }

        private static SpaceBodyKind ParseBody(string kind) => kind switch
        {
            "gas" => SpaceBodyKind.GasGiant,
            "star" => SpaceBodyKind.Star,
            "rocky" => SpaceBodyKind.Rocky,
            _ => SpaceBodyKind.None,
        };
    }
}

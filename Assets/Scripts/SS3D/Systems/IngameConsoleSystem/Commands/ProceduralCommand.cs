#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using System.Collections.Generic;
using FishNet.Object;
using SS3D.Permissions;
using SS3D.Systems.Entities.Humanoid.Body;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Draws a humanoid with the procedural body (the Animator keeps evaluating underneath), or back with the Animator alone
    /// (procedural humanoid animation effort, Phase 5, decision 50). Every client switches together; the default for new
    /// bodies is the procedural animation settings' <c>OnByDefault</c>.
    /// </summary>
    public class ProceduralCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Declared = new[]
        {
            P.Target(),
            P.Choice("mode", "on", "off", "status").Default("status"),
        };

        public override string Name => "procedural";
        public override CommandCategory Category => CommandCategory.Debug;
        public override string Description => "Draw the target with the procedural body, or back with the Animator, or show which";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Declared;
        public override string Example => "me on";

        [Server]
        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            if (!args.Target().TryGetComponent(out HumanoidBodyStateMachine body))
            {
                return CommandResult.Error($"{args.Target().DisplayName} has no humanoid body");
            }

            string mode = args.Text("mode");
            if (mode != "status")
            {
                body.ServerSetProceduralBody(mode == "on");
            }

            return CommandResult.Success($"{args.Target().DisplayName}: drawn by the {(body.ProceduralBody ? "procedural body" : "Animator")}");
        }
    }
}

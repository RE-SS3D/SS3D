using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Entities;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>Pours a reagent on the floor in front of the caller, to see how it spreads, mixes and dries.</summary>
    [ReagentIdBoundary("reads a liquid's id typed at the console")]
    public class SpillCommand : Command
    {
        // Metres in front of the caller it lands, and over their feet it is poured from.
        private const float Ahead = 1f;
        private const float Height = 0.3f;

        private static readonly IReadOnlyList<CommandParameter> Params = new[]
        {
            P.Text("liquid").Suggest(CommandValues.Liquids),
            P.Float("litres").Range(0.01, 50).Default(1f),
        };

        public override string Name => "spill";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Pour litres of a reagent on the floor in front of you";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Params;
        public override string Example => "water 2";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            Entity entity = context.CallerEntity;
            if (entity == null)
            {
                return CommandResult.Error("you have no body to spill in front of");
            }

            if (!SubSystems.TryGet(out FloorLiquidSubSystem liquids) || FloorLiquidKinds.Current is not { } kinds)
            {
                return CommandResult.Error("the floors aren't ready");
            }

            string reagent = args.Text("liquid").ToLowerInvariant();
            if (!kinds.TryGetKind(reagent, out byte kind))
            {
                return CommandResult.Error($"no liquid called '{reagent}': try {string.Join(", ", kinds.Ids)}");
            }

            float litres = args.Float("litres");
            Transform body = entity.transform;
            Vector3 ahead = Vector3.ProjectOnPlane(body.forward, Vector3.up).normalized;
            Vector3 point = body.position + ahead * Ahead + Vector3.up * Height;
            ReagentDefinition definition = kinds.Reagent(kind);
            return liquids.Moves.Pour(point, MatterSite.External(MatterAccount.Admin), FloorLiquidKinds.ReagentOf(kind), litres)
                ? CommandResult.Success($"Spilled {litres:0.##} L of {definition.DisplayName}")
                : CommandResult.Error("there's no floor there to spill on");
        }
    }
}

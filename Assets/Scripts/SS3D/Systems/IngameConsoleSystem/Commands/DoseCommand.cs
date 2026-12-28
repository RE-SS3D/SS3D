using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Health;
using SS3D.Systems.Substances;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Puts a reagent in a body: drunk into the stomach or injected into the blood (2026-12_matter-model.md phase 3). A
    /// testing tool until the chemistry plan brings syringes, pills and drinking.
    /// </summary>
    [ReagentIdBoundary("reads a reagent's id typed at the console")]
    public class DoseCommand : Command
    {
        private const string Drink = "drink";
        private const string Inject = "inject";

        private static readonly IReadOnlyList<CommandParameter> Params = new[]
        {
            P.Target(),
            P.Text("reagent").Suggest(CommandValues.Reagents),
            P.Float("ml").Range(0, 1000),
            P.Choice("route", Drink, Inject).Default(Inject),
        };

        public override string Name => "dose";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Drink or inject mL of a reagent (by its id, e.g. toxin, antitoxin)";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Params;
        public override string Example => "me toxin 10 drink";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            if (!HealthTargets.TryGetHealth(args.Target(), out HumanHealthController health, out CommandResult error))
            {
                return error;
            }

            if (!health.TryGetComponent(out BodyReagents body))
            {
                return CommandResult.Error($"{args.Target().DisplayName} has no stomach or blood");
            }

            string id = args.Text("reagent");
            ReagentRegistry registry = SubSystems.TryGet(out SubstancesSubSystem substances) ? substances.Registry : null;
            if (registry == null || !registry.TryGetIndex(id, out ushort reagent))
            {
                return CommandResult.Error($"No reagent '{id}'");
            }

            float ml = args.Float("ml");
            bool drink = args.Text("route") == Drink;
            float taken = drink ? body.ServerIngest(reagent, ml) : body.ServerInject(reagent, ml);
            return CommandResult.Success($"{args.Target().DisplayName} {(drink ? "drank" : "was injected with")} {taken:0.#} mL of {id}");
        }
    }
}

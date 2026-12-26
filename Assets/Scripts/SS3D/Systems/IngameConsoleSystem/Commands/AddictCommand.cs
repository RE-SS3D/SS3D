using System.Collections.Generic;
using System.Linq;
using System.Text;
using SS3D.Permissions;
using SS3D.Systems.Health;
using SS3D.Systems.Substances;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Shows how hooked a body is, or puts it straight into a stage of withdrawal (chemistry.md §8c), which otherwise takes
    /// minutes of using a drug up and going without.
    /// </summary>
    public class AddictCommand : Command
    {
        private static readonly AddictionKind[] Drugs = Addiction.Profiles.Select(profile => profile.Kind).ToArray();

        private static readonly IReadOnlyList<CommandParameter> Params = new[]
        {
            P.Target(),
            P.Int("stage").Range(0, Addiction.WorstStage).Optional(),
            P.Enum("drug", Drugs).Default(AddictionKind.Nicotine),
        };

        public override string Name => "addict";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Set a withdrawal stage: 1 craving, 2 shaking, 3 worst, 0 cured. No stage: show how hooked they are";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Params;
        public override string Example => "me 3 nicotine";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            if (!HealthTargets.TryGetHealth(args.Target(), out HumanHealthController health, out CommandResult error))
            {
                return error;
            }

            if (!health.TryGetComponent(out BodyReagents body))
            {
                return CommandResult.Error($"{args.Target().DisplayName} has no blood");
            }

            if (!args.Has("stage"))
            {
                return CommandResult.Success(Describe(args.Target().DisplayName, body.Addictions));
            }

            int stage = args.Int("stage");
            var drug = args.Get<AddictionKind>("drug");
            body.ServerSetAddiction(drug, stage);
            return CommandResult.Success(stage == 0
                ? $"{args.Target().DisplayName} no longer needs {Addiction.NameOf(drug)}"
                : $"{args.Target().DisplayName} needs {Addiction.NameOf(drug)}: withdrawal stage {stage} of {Addiction.WorstStage}");
        }

        private static string Describe(string name, BodyAddictions addictions)
        {
            var text = new StringBuilder(name);
            foreach (AddictionKind drug in Drugs)
            {
                AddictionState state = addictions[drug];
                text.Append($"\n  {Addiction.NameOf(drug)}: {state.Points:0} points, ");
                text.Append(state.IsHooked
                    ? $"hooked, stage {Addiction.StageOf(state)} after {state.SecondsWithout:0} s without"
                    : $"not hooked (at {Addiction.HookedAt:0})");
            }

            return text.ToString();
        }
    }
}

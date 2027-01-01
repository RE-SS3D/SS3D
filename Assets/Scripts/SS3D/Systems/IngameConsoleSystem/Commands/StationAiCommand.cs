using System.Collections.Generic;
using System.Linq;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.StationAi;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>An admin's hand on the station AI (station-ai effort, Phase 1). Whether a round gets one is a server setting.</summary>
    public class StationAiCommand : Command
    {
        private IReadOnlyList<Subcommand> _subcommands;

        public override string Name => "stationai";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "See, mute or switch off the station AI, or change its laws";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override string Example => "status";

        public override IReadOnlyList<Subcommand> Subcommands => _subcommands ??= new[]
        {
            new Subcommand("status", "Whether it is working, and what it has cost this round", (_, _) =>
                SubSystems.TryGet(out StationAiSubSystem ai) ? CommandResult.Success(ai.Describe()) : NotLoaded),
            Sub("usage", "What its calls to the model used and cost this round, by cause", (mind, _) => CommandResult.Success(mind.DescribeUsage())),
            new Subcommand("off", "Take it out of this round", (_, _) => SubSystems.TryGet(out StationAiSubSystem ai)
                ? ai.ServerSwitchOff() is { } problem ? CommandResult.Error(problem) : CommandResult.Success("The AI is out of this round")
                : NotLoaded),
            Sub("mute", "It hears, and says nothing", (mind, _) => Mute(mind, true)),
            Sub("unmute", "It may speak again", (mind, _) => Mute(mind, false)),
            Sub("laws", "List its laws", (mind, _) => CommandResult.Success(Laws(mind))),
            Sub("addlaw", "Give it a law; 1 comes before all others",
                (mind, args) => Changed(mind, mind.Laws.Add(args.Text("law"), args.Int("place")), "it has too many laws, or that one is empty"),
                P.Int("place").Range(1, StationAiLaws.MaxLaws), P.Rest("law")),
            Sub("removelaw", "Take a law away",
                (mind, args) => Changed(mind, mind.Laws.Remove(args.Int("place")), "it has no such law"),
                P.Int("place").Range(1, StationAiLaws.MaxLaws)),
            Sub("malf", "Turn it against someone: the name, or anyone without one. resetlaws cures it", (mind, args) =>
                mind.Malfunction(args.Has("name") ? args.Text("name") : null) is { } problem ? CommandResult.Error(problem)
                    : CommandResult.Success($"{mind.Character.Name} has chosen its target. 'stationai laws' tells who it is"), P.Rest("name").Optional()),
            Sub("resetlaws", "Give it back its standard laws", (mind, _) =>
            {
                mind.Laws.Reset();
                return Changed(mind, true, null);
            }),
        };

        private static CommandResult NotLoaded => CommandResult.Error("no station AI system is loaded");

        private static Subcommand Sub(string name, string description, System.Func<StationAiMind, CommandArgs, CommandResult> run,
            params CommandParameter[] parameters) =>
            new(name, description, (_, args) => !SubSystems.TryGet(out StationAiSubSystem ai) ? NotLoaded
                : ai.Mind == null ? CommandResult.Error(ai.Describe()) : run(ai.Mind, args), parameters);

        private static CommandResult Mute(StationAiMind mind, bool muted)
        {
            mind.SetMuted(muted);
            return CommandResult.Success(muted ? $"{mind.Character.Name} is muted" : $"{mind.Character.Name} may speak");
        }

        private static CommandResult Changed(StationAiMind mind, bool changed, string problem)
        {
            if (!changed) return CommandResult.Error(problem);
            mind.LawsChanged();
            return CommandResult.Success(Laws(mind));
        }

        private static string Laws(StationAiMind mind) => mind.Laws.All.Count == 0
            ? $"{mind.Character.Name} has no laws"
            : string.Join("\n", mind.Laws.All.Select((law, i) => $"{i + 1}. {law}"));
    }
}

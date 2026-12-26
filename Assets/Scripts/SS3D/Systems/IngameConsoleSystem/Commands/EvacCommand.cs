using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Evacuation;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// An admin's hand on the evacuation (admin-tools.md §6). Unlike the console's, a call works in a round's first minutes.
    /// </summary>
    public class EvacCommand : Command
    {
        private IReadOnlyList<Subcommand> _subcommands;

        public override string Name => "evac";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Call or recall the evacuation shuttle, or have it dock or leave now";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override string Example => "call";

        public override IReadOnlyList<Subcommand> Subcommands => _subcommands ??= new[]
        {
            Sub("call", "Call the shuttle, also in the round's first minutes", evac => Told(evac.ServerCall(early: true), "Shuttle called")),
            Sub("recall", "Send the shuttle back while it is on its way", evac => Told(evac.ServerRecall(), "Shuttle recalled")),
            Sub("dock", "Skip the arrival countdown", evac => Skip(evac, EvacPhase.Called, "The shuttle docks now", "No shuttle is on its way")),
            Sub("launch", "Skip the boarding countdown", evac => Skip(evac, EvacPhase.Docked, "The shuttle leaves now", "No shuttle is docked")),
            Sub("status", "Where the shuttle is", Status),
        };

        private static Subcommand Sub(string name, string description, System.Func<EvacuationSubSystem, CommandResult> run) =>
            new(name, description, (_, _) => SubSystems.TryGet(out EvacuationSubSystem evac)
                ? run(evac) : CommandResult.Error("no evacuation system is loaded"));

        private static CommandResult Told(EvacRefusal refusal, string done) =>
            refusal == EvacRefusal.None ? CommandResult.Success(done) : CommandResult.Error(EvacText.Refusal(refusal));

        private static CommandResult Skip(EvacuationSubSystem evac, EvacPhase phase, string done, string refused) =>
            evac.ServerSkip(phase) ? CommandResult.Success(done) : CommandResult.Error(refused);

        private static CommandResult Status(EvacuationSubSystem evac)
        {
            string left = evac.SecondsLeft > 0 ? $", {EvacText.Clock(evac.SecondsLeft)} left" : string.Empty;
            string locked = evac.RecallLocked ? ", can't be recalled" : string.Empty;
            return CommandResult.Success($"{evac.Phase}{left}{locked}");
        }
    }
}

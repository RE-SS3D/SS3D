using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Rounds;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Console path for the Server Settings' restart buttons (admin-tools.md §6), applied by
    /// <see cref="RoundSubSystem.ServerRoundAdminAction"/>. For a bug that outlives its round; <c>round forceend</c> ends
    /// just the round.
    /// </summary>
    public class RestartServerCommand : Command
    {
        private IReadOnlyList<Subcommand> _subcommands;

        public override string Name => "restartserver";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Restart the server process: after this round, or now after a short warning";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override string Example => "after";

        public override IReadOnlyList<Subcommand> Subcommands => _subcommands ??= new[]
        {
            Mode("after", "Restart once this round is over", RoundAdminAction.RestartServerAfterRound,
                "The server restarts after this round", "no round is on, or a restart is already planned"),
            Mode("now", "Warn everyone, then restart; the round is lost", RoundAdminAction.RestartServerNow,
                $"The server restarts in {ServerRestartRules.WarningSeconds} s", "it is already restarting"),
            Mode("cancel", "Call off a restart an admin asked for", RoundAdminAction.CancelServerRestart,
                "Restart cancelled", "no restart is planned, or it is too late"),
        };

        private static Subcommand Mode(string name, string description, RoundAdminAction action, string done, string notApplicable) =>
            new(name, description, (context, _) =>
            {
                if (!SubSystems.TryGet(out RoundSubSystem rounds))
                {
                    return CommandResult.Error("no round system is loaded");
                }

                if (!rounds.CanRestartServer)
                {
                    return CommandResult.Error("nothing would start this server again (it runs without -exit-after-rounds)");
                }

                return rounds.ServerRoundAdminAction(action, context.Connection)
                    ? CommandResult.Success(done)
                    : CommandResult.Error($"can't: {notApplicable}");
            });
    }
}

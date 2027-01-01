using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Votes;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// The admin's side of player votes (round-config.md §7a). Players start one and vote with <c>/vote</c> in chat: the
    /// console takes no server command from someone without a role.
    /// </summary>
    public class VoteCommand : Command
    {
        private IReadOnlyList<Subcommand> _subcommands;

        public override string Name => "vote";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Cancel the running player vote, or turn votes off and on";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override string Example => "cancel";

        public override IReadOnlyList<Subcommand> Subcommands => _subcommands ??= new[]
        {
            new Subcommand("cancel", "End the running vote with no result", (_, _) => !SubSystems.TryGet(out VoteSubSystem votes) || !votes.Cancel()
                ? CommandResult.Error("no vote is running")
                : CommandResult.Success("Vote cancelled")),
            new Subcommand("off", "Stop players from starting votes until the server restarts", (_, _) => SetOff(true)),
            new Subcommand("on", "Let players start votes", (_, _) => SetOff(false)),
        };

        private static CommandResult SetOff(bool isOff)
        {
            if (!SubSystems.TryGet(out VoteSubSystem votes))
            {
                return CommandResult.Error("votes aren't loaded");
            }

            votes.SetOff(isOff);
            return CommandResult.Success(isOff ? "Votes are off" : "Votes are on");
        }
    }
}

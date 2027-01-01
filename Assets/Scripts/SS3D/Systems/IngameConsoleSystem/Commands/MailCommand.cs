using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Cargo.Shuttle;
using SS3D.Systems.Rounds;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>An admin's hand on the mail (cargo.md §6a): it comes in now instead of when its ten minutes are up.</summary>
    public class MailCommand : Command
    {
        private IReadOnlyList<Subcommand> _subcommands;

        public override string Name => "mail";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Have mail for the crew come in at CentCom early, or see how much is waiting";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override string Example => "now";

        public override IReadOnlyList<Subcommand> Subcommands => _subcommands ??= new[]
        {
            new Subcommand("now", "Mail comes in a second from now, also on a Sunday", (_, _) => Now()),
            new Subcommand("status", "How much mail is waiting, and when more comes in", (_, _) => Status()),
        };

        private static CommandResult Now()
        {
            if (!SubSystems.TryGet(out RoundSubSystem rounds) || rounds.CurrentRoundState != RoundState.Ongoing)
            {
                return CommandResult.Error("mail only comes in during a round");
            }

            if (!SubSystems.TryGet(out CargoShuttleSubSystem shuttle))
            {
                return CommandResult.Error("no cargo shuttle system is loaded");
            }

            shuttle.ServerMail.Hurry();
            return CommandResult.Success("Mail comes in now. The cargo shuttle brings it the next time it leaves CentCom");
        }

        private static CommandResult Status() => SubSystems.TryGet(out CargoShuttleSubSystem shuttle)
            ? CommandResult.Success($"{shuttle.ServerMail.Waiting} waiting, more in {shuttle.ServerMail.SecondsLeft} s, {shuttle.ServerMail.Opened} opened")
            : CommandResult.Error("no cargo shuttle system is loaded");
    }
}

using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Cargo.Loan;
using SS3D.Systems.Cargo.Shuttle;
using SS3D.Systems.Rounds;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>An admin's hand on CentCom's loans of the cargo shuttle (cargo.md §6b).</summary>
    public class LoanCommand : Command
    {
        private const string Any = "any";

        private IReadOnlyList<Subcommand> _subcommands;

        public override string Name => "loan";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Have CentCom ask to borrow the cargo shuttle now, or see when it will";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override string Example => "now bomb";

        public override IReadOnlyList<Subcommand> Subcommands => _subcommands ??= new[]
        {
            new Subcommand("now", "CentCom asks a second from now, for the reason given or any", (_, args) => Now(args.Get<string>("reason")),
                P.Choice("reason", Any, "resupply", "bomb", "paperwork").Default(Any)),
            new Subcommand("status", "What CentCom asks, or when it asks next", (_, _) => Status()),
        };

        private static CommandResult Now(string reason)
        {
            if (!SubSystems.TryGet(out RoundSubSystem rounds) || rounds.CurrentRoundState != RoundState.Ongoing)
            {
                return CommandResult.Error("CentCom only asks during a round");
            }

            if (!SubSystems.TryGet(out CargoShuttleSubSystem shuttle))
            {
                return CommandResult.Error("no cargo shuttle system is loaded");
            }

            ShuttleLoanKind? kind = Enum.TryParse(reason, true, out ShuttleLoanKind named) ? named : null;
            return shuttle.ServerLoan.Hurry(kind)
                ? CommandResult.Success("CentCom asks now. Lend the shuttle at a supply console while it is at CentCom")
                : CommandResult.Error("CentCom is asking already, or has the shuttle");
        }

        private static CommandResult Status()
        {
            if (!SubSystems.TryGet(out CargoShuttleSubSystem shuttle))
            {
                return CommandResult.Error("no cargo shuttle system is loaded");
            }

            ShuttleLoan loan = shuttle.ServerLoan;
            return CommandResult.Success(loan.IsLent ? $"lent for: {loan.Offer.Kind}"
                : loan.Offer != null ? $"asking for: {loan.Offer.Kind}, {loan.SecondsLeft} s left to answer"
                : loan.SecondsLeft < 0 ? "no more this round" : $"asks next in {loan.SecondsLeft} s");
        }
    }
}

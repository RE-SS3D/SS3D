using System.Collections.Generic;
using System.Linq;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Cargo;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Rounds;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>Ends the wait a department has between its free orders (cargo.md §3).</summary>
    public class OrderWaitCommand : Command
    {
        /// <summary>The departments with a Department orders computer. None stands for all of them.</summary>
        private static readonly Department[] Departments =
        {
            Department.Security, Department.Engineering, Department.Medical, Department.Science, Department.Service,
        };

        private static readonly IReadOnlyList<CommandParameter> Params = new[]
        {
            P.Enum("department", Departments).Default(Department.None, "all"),
        };

        public override string Name => "orderwait";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Let a department, or all of them, place its next free order now";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Params;
        public override string Example => "medical";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            if (!SubSystems.TryGet(out RoundSubSystem rounds) || rounds.CurrentRoundState != RoundState.Ongoing)
            {
                return CommandResult.Error("departments only order during a round");
            }

            Department asked = args.Get<Department>("department");
            string[] reset = Departments.Where(department => (asked == Department.None || department == asked)
                && CargoLedger.Shared.TryResetDepartmentWait(department, rounds.CurrentTimerSeconds)).Select(DepartmentDisplay.GetName).ToArray();
            return CommandResult.Success(reset.Length > 0
                ? $"{string.Join(", ", reset)} may order again"
                : $"{(asked == Department.None ? "No department" : DepartmentDisplay.GetName(asked))} {(asked == Department.None ? "was" : "was not")} waiting");
        }
    }
}

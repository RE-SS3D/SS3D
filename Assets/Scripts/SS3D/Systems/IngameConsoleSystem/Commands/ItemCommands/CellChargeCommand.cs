using System.Collections.Generic;
using SS3D.Permissions;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.IngameConsoleSystem.Commands.ItemCommands
{
    /// <summary>Sets the charge of the cell or megacell in the caller's selected hand, to test cells without draining one.</summary>
    public class CellChargeCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Params = new[]
        {
            P.Float("percent").Range(0, 100),
        };

        public override string Name => "cellcharge";
        public override CommandCategory Category => CommandCategory.Debug;
        public override string Description => "Set the charge of the power cell or megacell in your selected hand, 0–100 percent";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Params;
        public override string Example => "50";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            Entity entity = context.CallerEntity;
            HumanInventory inventory = entity != null ? entity.GetComponentInParent<HumanInventory>() : null;
            Hands hands = inventory != null ? inventory.Hands : null;
            Item held = hands != null && hands.SelectedHand != null ? hands.SelectedHand.ItemInHand : null;
            if (held == null || !held.TryGetComponent(out PowerCellItem cell))
            {
                return CommandResult.Error("hold a power cell or megacell in your selected hand");
            }

            cell.ServerSetStoredEnergyKwh(cell.MaxCapacityKwh * args.Float("percent") / 100f);
            return CommandResult.Success($"{held.Name} set to {cell.Percent}%");
        }
    }
}

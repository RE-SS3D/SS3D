using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;

namespace SS3D.UI.MachineInterface.Components
{
    /// <summary>
    /// The short text in an inventory well's corner (<see cref="InventorySlot.Label"/>), pure so it is tested without a panel:
    /// a stack's count over one, a held vessel's pour amount always (chemistry §11, owner 2026-12-16), in words, never by colour.
    /// </summary>
    public static class SlotLabelRules
    {
        /// <summary>"×N" for a stack of more than one, else nothing.</summary>
        public static string StackCount(int count) => count > 1 ? $"×{count}" : null;

        /// <summary>A vessel's pour amount: "10 mL", "5 L".</summary>
        public static string PourAmount(float millilitres) => PourSteps.Label(millilitres);

        /// <summary>A held item's corner text: a vessel's pour amount, always, else a stack's count.</summary>
        public static string ForHeld(Item item)
        {
            if (item != null && item.TryGetComponent(out SubstanceContainer vessel) && vessel.PoursByHand)
            {
                return PourAmount(vessel.TransferAmountMl);
            }

            return StackCount(item != null && item.IsStackable ? item.StackCount : 0);
        }
    }
}

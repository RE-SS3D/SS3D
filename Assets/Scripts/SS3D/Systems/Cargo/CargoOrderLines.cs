using System.Collections.Generic;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// The orders the console lists, as /tg/'s does: the cart and the requests, those alike on one line. What was denied or taken
    /// out is only in the ledger.
    /// </summary>
    public static class CargoOrderLines
    {
        /// <summary>A line for each kind among those of <paramref name="orders"/> in <paramref name="state"/>; in any state for null.</summary>
        public static List<SupplyDeskReport.Line> Of(IReadOnlyList<CargoOrder> orders, CargoOrderState? state)
        {
            List<(CargoOrder First, int Amount)> rows = new();
            foreach (CargoOrder order in orders)
            {
                if (state != null && order.State != state)
                {
                    continue;
                }

                int alike = rows.FindIndex(row => CargoLedger.AreAlike(row.First, order));
                if (alike >= 0)
                {
                    rows[alike] = (rows[alike].First, rows[alike].Amount + 1);
                }
                else
                {
                    rows.Add((order, 1));
                }
            }

            return rows.ConvertAll(row => Line(row.First, row.Amount));
        }

        /// <summary>What a line says of who pays when that is <paramref name="department"/>; nothing for Cargo.</summary>
        public static string BudgetOf(Department department) =>
            department is Department.None or Department.Cargo ? string.Empty : DepartmentDisplay.GetName(department) + " budget";

        private static SupplyDeskReport.Line Line(CargoOrder order, int amount)
        {
            bool isDepartments = order.Department != Department.None;
            return new SupplyDeskReport.Line
            {
                Id = order.Id,
                Amount = amount,
                Name = order.PackName,
                Price = isDepartments ? 0 : order.Price,
                By = isDepartments ? $"{order.OrderedBy}, {DepartmentDisplay.GetName(order.Department)}" : order.OrderedBy ?? string.Empty,
                PaidBy = order.IsPrivate ? "private purchase" : BudgetOf(order.ChargedTo),
                Reason = order.Reason,
                IsDepartments = isDepartments,
                IsFixed = isDepartments || order.IsSheets,
                TakesMore = !isDepartments && !order.IsSheets && !order.IsPrivate && order.ChargedTo == Department.None,
            };
        }
    }
}

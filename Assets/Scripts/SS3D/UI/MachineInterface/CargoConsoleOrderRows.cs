using System.Collections.Generic;
using SS3D.Systems.Cargo;
using SS3D.Systems.IdAccess;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The orders the console lists, as /tg/'s does: the cart and the requests, those alike on one line. What shipped, was denied or
    /// taken out is only in the ledger. Requests come last, where the snapshot's cap never reaches them.
    /// </summary>
    public static class CargoConsoleOrderRows
    {
        public static CargoOrderSnapshot[] Of(IReadOnlyList<CargoOrder> orders)
        {
            List<(CargoOrder First, int Amount)> rows = new();
            foreach (CargoOrderState listed in new[] { CargoOrderState.Approved, CargoOrderState.Pending })
            {
                int start = rows.Count;
                foreach (CargoOrder order in orders)
                {
                    if (order.State != listed)
                    {
                        continue;
                    }

                    int alike = rows.FindIndex(start, row => CargoLedger.AreAlike(row.First, order));
                    if (alike >= 0)
                    {
                        rows[alike] = (rows[alike].First, rows[alike].Amount + 1);
                    }
                    else
                    {
                        rows.Add((order, 1));
                    }
                }
            }

            CargoOrderSnapshot[] snapshots = new CargoOrderSnapshot[rows.Count];
            for (int i = 0; i < snapshots.Length; i++)
            {
                snapshots[i] = Row(rows[i].First, rows[i].Amount);
            }

            return snapshots;
        }

        private static CargoOrderSnapshot Row(CargoOrder order, int amount)
        {
            bool isDepartments = order.Department != Department.None;
            return new CargoOrderSnapshot
            {
                Id = order.Id,
                Amount = amount,
                PackName = order.PackName,
                Cost = isDepartments ? 0 : order.Price,
                OrderedBy = isDepartments ? $"{order.OrderedBy}, {DepartmentDisplay.GetName(order.Department)}" : order.OrderedBy,
                PaidBy = order.IsPrivate ? "private purchase"
                    : order.ChargedTo != Department.None ? DepartmentDisplay.GetName(order.ChargedTo) + " budget" : string.Empty,
                Note = order.Reason,
                State = (byte)order.State,
                IsDepartments = isDepartments,
                DecidedBy = order.DecidedBy ?? string.Empty,
            };
        }
    }
}

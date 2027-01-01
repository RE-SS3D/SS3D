using System;
using System.Collections.Generic;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// The free orders of the departments (cargo.md §3, /tg/ <c>dept_order.dm</c>): the price only decides how long the
    /// department waits before its next one. Each has one wait, whichever computer it orders at.
    /// </summary>
    public sealed partial class CargoLedger
    {
        /// <summary>What the console and the packing slip name as having decided a department's order.</summary>
        public const string DepartmentOrder = "Departmental order";

        // /tg/ DEPARTMENTAL_ORDER_COOLDOWN_* and DEPARTMENTAL_ORDER_REWARD_*.
        private const double WaitCoefficient = 60d;
        private const double WaitExponent = 2.2d;
        private const double RewardCoefficient = 120d;
        private const double RewardExponent = 1.5d;

        /// <summary>The round time each department may order again; one that isn't here never had to wait, or was told it no longer does.</summary>
        private readonly Dictionary<Department, int> _departmentReadyAt = new();

        /// <summary>How long a department waits after a free pack of this price: 7 minutes for 300, 11 for 1000.</summary>
        public static int DepartmentWaitSeconds(int cost) => (int)Math.Round(WaitCoefficient * Math.Pow(Math.Log10(Math.Max(1, cost)), WaitExponent));

        /// <summary>What Central pays Cargo when the department opens the crate where it was going: 468 for 300, 624 for 1000.</summary>
        public static int DepartmentReward(int cost) => (int)Math.Round(RewardCoefficient * Math.Pow(Math.Log10(Math.Max(1, cost)), RewardExponent));

        /// <summary>How long until <paramref name="department"/> may order again; 0 when it may.</summary>
        public int DepartmentWaitLeft(Department department, int roundSeconds) =>
            _departmentReadyAt.TryGetValue(department, out int readyAt) ? Math.Max(0, readyAt - roundSeconds) : 0;

        /// <summary>True once when a department's wait has run out, for whoever asks first: they tell the rest.</summary>
        public bool TryEndDepartmentWait(Department department, int roundSeconds) =>
            _departmentReadyAt.TryGetValue(department, out int readyAt) && readyAt <= roundSeconds && _departmentReadyAt.Remove(department);

        /// <summary>The department's newest order that is in the cart or on its way, or null.</summary>
        public CargoOrder DepartmentOrderOnItsWay(Department department)
        {
            for (int i = _orders.Count - 1; i >= 0; i--)
            {
                if (_orders[i].Department == department && _orders[i].State is CargoOrderState.Approved or CargoOrderState.Shipped)
                {
                    return _orders[i];
                }
            }

            return null;
        }

        /// <summary>
        /// Orders <paramref name="pack"/> for a department, free and straight in the cart, and starts the department's wait. The
        /// caller has checked that <paramref name="orderedByRecord"/>'s card may.
        /// </summary>
        public CargoRefusal TryOrderForDepartment(SupplyPack pack, Department department, string orderedBy, uint orderedByRecord,
            int roundSeconds, out CargoOrder order)
        {
            order = null;
            if (pack == null || _rules == null)
            {
                return CargoRefusal.NoSuchPack;
            }

            if (department == Department.None || pack.Department != department)
            {
                return CargoRefusal.NotForDepartment;
            }

            if (DepartmentWaitLeft(department, roundSeconds) > 0)
            {
                return CargoRefusal.DepartmentWaits;
            }

            CargoRefusal refusal = Place(pack, 1, null, placed =>
            {
                placed.OrderedBy = Who(orderedBy);
                placed.Department = department;
                placed.OrderedByRecord = orderedByRecord;
                placed.ApprovedByRecord = orderedByRecord;
                placed.DecidedBy = DepartmentOrder;
                placed.State = CargoOrderState.Approved;
            }, roundSeconds, out order);
            if (refusal != CargoRefusal.None)
            {
                return refusal;
            }

            _departmentReadyAt[department] = roundSeconds + DepartmentWaitSeconds(pack.Cost);
            Post(roundSeconds, CargoLedgerKind.Order,
                $"Order #{order.Id}: {order.PackName}, free for {DepartmentDisplay.GetName(department)}, by {order.OrderedBy}", 0);
            return CargoRefusal.None;
        }

        /// <summary>
        /// A head of staff takes a department's order back, which ends the department's wait. Only until it ships. The
        /// caller has checked <paramref name="hasAuthority"/>.
        /// </summary>
        public CargoRefusal TryCancelForDepartment(int orderId, Department department, string by, bool hasAuthority, int roundSeconds)
        {
            CargoOrder order = Find(orderId);
            if (order == null || department == Department.None || order.Department != department)
            {
                return CargoRefusal.NoSuchOrder;
            }

            if (order.State != CargoOrderState.Approved)
            {
                return CargoRefusal.AlreadyShipped;
            }

            if (!hasAuthority)
            {
                return CargoRefusal.NoAuthority;
            }

            Cancel(order, by);
            _departmentReadyAt.Remove(department);
            Post(roundSeconds, CargoLedgerKind.Cancelled, $"Order #{order.Id}: {order.PackName}, cancelled by {order.DecidedBy}", 0);
            return CargoRefusal.None;
        }

        /// <summary>A department's crate was opened where it was going: Central pays Cargo for bringing it.</summary>
        public void PostDepartmentDelivery(int orderId, int roundSeconds)
        {
            CargoOrder order = Find(orderId);
            if (order != null && order.Department != Department.None)
            {
                Post(roundSeconds, CargoLedgerKind.DepartmentDelivery,
                    $"Order #{order.Id}: {order.PackName}, brought to {DepartmentDisplay.GetName(order.Department)}", DepartmentReward(order.Cost));
            }
        }
    }
}

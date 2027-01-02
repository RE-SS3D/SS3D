using System;
using System.Collections.Generic;
using System.IO;
using SS3D.Core;
using SS3D.Systems.Comms;
using SS3D.Systems.Computers;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Rounds;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// A department's free orders from Cargo (cargo.md §3; /tg/ <c>dept_order.dm</c>), on a computer set up for it
    /// (<see cref="DepartmentConsole"/>). It goes by <see cref="ComputerDevice.Card"/>: one with the department's access
    /// orders, and a head of staff's among those takes an order back.
    /// </summary>
    public sealed class DepartmentOrdersApp : ComputerApp
    {
        public const string AppId = "department-orders";

        /// <summary>Orders the pack whose id is <see cref="ComputerInput.Text"/>.</summary>
        public const byte Order = 1;

        /// <summary>Takes back the order whose number is <see cref="ComputerInput.Value"/>.</summary>
        public const byte Cancel = 2;

        private const string SupplyChannel = "Supply";

        private const string Sender = "Department orders";

        /// <summary>How many lines of each the screen is sent.</summary>
        private const int MostUnderWay = 40;
        private const int MostPast = 12;

        private string _refusal = string.Empty;
        private int _shown;

        public override string Id => AppId;

        public override int MaxTextLength => 64;

        private static CargoLedger Ledger => CargoLedger.Shared;

        private static int RoundSeconds => SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.CurrentTimerSeconds : 0;

        private Department Department => Device.TryGetComponent(out DepartmentConsole console) ? console.Department : Department.None;

        /// <summary>The card the computer goes by has the department's access.</summary>
        private bool MayOrder => Department != Department.None && Device.Access.HasAll(AreaAccessDefaults.FromParentTag(Department.ToString()));

        private bool MayCancel => MayOrder && Device.Access.HasAll(new AccessMask(AccessLevel.Command));

        public override void Write(BinaryWriter data)
        {
            Department department = Department;
            int now = RoundSeconds;
            DepartmentOrdersReport report = new()
            {
                Department = department,
                Card = Device.Card != null ? Device.Card.OwnerName ?? string.Empty : string.Empty,
                MayOrder = MayOrder,
                MayCancel = MayCancel,
                Refusal = _refusal,
                Wait = Ledger.DepartmentWaitLeft(department, now),
            };
            AddOrders(report.Orders, department, now);
            if (department != Department.None && Ledger.Rules != null)
            {
                foreach (SupplyPack pack in Ledger.Rules.Packs)
                {
                    if (pack.Department == department)
                    {
                        report.Packs.Add((pack.Id, pack.Name, CargoLedger.DepartmentWaitSeconds(pack.Cost), pack.Description ?? string.Empty,
                            SupplyManifest.Describe(pack)));
                    }
                }
            }

            report.Write(data);
        }

        public override void Input(in ComputerInput input)
        {
            switch (input.Action)
            {
                case Order:
                    _refusal = CargoRefusals.Explain(MayOrder ? Place(input.Text) : CargoRefusal.NotForDepartment);
                    break;
                case Cancel:
                    _refusal = CargoRefusals.Explain(Ledger.TryCancelForDepartment(input.Value, Department, Device.Card != null ? Device.Card.OwnerName : null,
                        MayCancel, RoundSeconds));
                    break;
                default:
                    return;
            }

            Changed();
        }

        public override void OnClosed() => _refusal = string.Empty;

        /// <summary>Tells the department when it may order again. The clocks on the screen run by themselves.</summary>
        public override void Run(float seconds)
        {
            Department department = Department;
            if (Ledger.TryEndDepartmentWait(department, RoundSeconds))
            {
                Say(department.ToString(), "Department order cooldown has expired! A new order may now be placed!");
                Device.ServerAlert();
            }

            if (IsOpen)
            {
                HashCode hash = default;
                hash.Add(Ledger.DepartmentWaitLeft(department, RoundSeconds) > 0);
                hash.Add(Ledger.Rules != null);
                foreach (CargoOrder order in Ledger.Orders)
                {
                    if (IsOf(order, department))
                    {
                        hash.Add(order.Id);
                        hash.Add(order.State);
                    }
                }

                int now = hash.ToHashCode();
                if (now != _shown)
                {
                    _shown = now;
                    Changed();
                }
            }
        }

        /// <summary>The department ordered it free, or its budget pays.</summary>
        private static bool IsOf(CargoOrder order, Department department) =>
            department != Department.None && (order.Department == department || (order.ChargedTo == department && !order.IsPrivate));

        /// <summary>The department's orders, newest first with those under way before the rest. What was ordered together and is as far is one line.</summary>
        private static void AddOrders(List<DepartmentOrdersReport.Line> into, Department department, int now)
        {
            List<DepartmentOrdersReport.Line> past = new();
            for (int i = Ledger.Orders.Count - 1; i >= 0; i--)
            {
                CargoOrder order = Ledger.Orders[i];
                if (!IsOf(order, department))
                {
                    continue;
                }

                int amount = 1;
                int price = order.Price;
                while (order.Batch > 1 && i > 0 && IsSame(Ledger.Orders[i - 1], order))
                {
                    i--;
                    amount++;
                    price += Ledger.Orders[i].Price;
                }

                DepartmentOrdersReport.Line line = new(Ledger.Orders[i].Id, order.PackName, amount, order.OrderedBy, order.DecidedBy ?? string.Empty,
                    order.Department != Department.None ? DepartmentOrdersReport.Line.Free : price, order.State,
                    order.State == CargoOrderState.Shipped ? Math.Max(0, order.DueAtSeconds - now) : 0);
                (line.IsUnderWay ? into : past).Add(line);
            }

            if (into.Count > MostUnderWay)
            {
                into.RemoveRange(MostUnderWay, into.Count - MostUnderWay);
            }

            into.AddRange(past.GetRange(0, Math.Min(past.Count, MostPast)));
        }

        private static bool IsSame(CargoOrder a, CargoOrder b) =>
            a.Batch == b.Batch && a.PackId == b.PackId && a.State == b.State && a.OrderedAtSeconds == b.OrderedAtSeconds
            && a.OrderedByRecord == b.OrderedByRecord && a.Department == b.Department && a.ChargedTo == b.ChargedTo && a.DecidedBy == b.DecidedBy;

        private static void Say(string channel, string text)
        {
            if (SubSystems.TryGet(out CommsSubSystem comms))
            {
                comms.SendDeviceRadio(channel, Sender, text);
            }
        }

        private CargoRefusal Place(string packId)
        {
            if (Ledger.Rules == null)
            {
                return CargoRefusal.NoSuchPack;
            }

            Department department = Department;
            SupplyPack pack = Ledger.Rules.At(Ledger.Rules.IndexOf(packId));
            CargoRefusal refusal = Ledger.TryOrderForDepartment(pack, department, Device.Card.OwnerName, Device.Card.BoundRecordId.Value,
                RoundSeconds, out CargoOrder order);
            if (refusal == CargoRefusal.None)
            {
                Say(department.ToString(), $"A department order has been placed by {order.OrderedBy} for {order.PackName}.");
                Say(SupplyChannel, $"New {DepartmentDisplay.GetName(department)} departmental order has been placed.");
            }

            return refusal;
        }
    }
}

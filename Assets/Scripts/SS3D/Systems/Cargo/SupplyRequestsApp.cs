using System;
using System.IO;
using SS3D.Core;
using SS3D.Systems.Comms;
using SS3D.Systems.Computers;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Rounds;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// Asks Cargo for something from anywhere (cargo.md §3; /tg/ <c>budgetordering.dm</c>). Whatever it costs, it waits for
    /// approval at the ordering console, unless the card's own account pays (economy.md §6).
    /// </summary>
    public sealed class SupplyRequestsApp : ComputerApp
    {
        public const string AppId = "orders";

        /// <summary>Asks for a pack, for Cargo to pay. <see cref="ComputerInput.Text"/> is its id and the reason (<see cref="Words"/>).</summary>
        public const byte Request = 1;

        /// <summary>The same, for the department that pays the card's holder to pay.</summary>
        public const byte RequestForDepartment = 2;

        /// <summary>Buys the pack whose id is <see cref="ComputerInput.Text"/> with the card's own account.</summary>
        public const byte Buy = 3;

        /// <summary>One card's requests that may wait for approval at a time.</summary>
        public const int MostWaiting = 5;

        private const string RadioChannel = "Supply";

        private string _refusal = string.Empty;
        private int _shownOrders;

        public override string Id => AppId;

        public override int MaxTextLength => 64 + 1 + CargoLedger.MaxWords;

        private static CargoLedger Ledger => CargoLedger.Shared;

        private static int RoundSeconds => SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.CurrentTimerSeconds : 0;

        private uint Owner => Device.Card != null ? Device.Card.BoundRecordId.Value : CrewRecordId.None;

        private CargoCustomer Customer => CargoCustomer.Of(new CrewRecordId(Owner));

        /// <summary>A request as its one line of text: the pack's id, and the reason on the line after it.</summary>
        public static string Words(string packId, string reason) => packId + "\n" + reason;

        public override void Write(BinaryWriter data)
        {
            CargoCustomer customer = Customer;
            SupplyRequestsReport report = new()
            {
                HasCard = Owner != CrewRecordId.None,
                Refusal = _refusal,
                Department = customer.Department,
                Funds = customer.Account?.Balance ?? -1,
            };
            if (Ledger.Rules != null)
            {
                foreach (SupplyPack pack in Ledger.Rules.Packs)
                {
                    report.Packs.Add((pack.Id, pack.Category, pack.Name, pack.Cost, pack.Description ?? string.Empty));
                }
            }

            int now = RoundSeconds;
            for (int i = Ledger.Orders.Count - 1; i >= 0; i--)
            {
                CargoOrder order = Ledger.Orders[i];
                if (report.HasCard && order.OrderedByRecord == Owner)
                {
                    int seconds = order.State == CargoOrderState.Approved ? Math.Max(0, order.DueAtSeconds - now) : 0;
                    report.Orders.Add((order.Id, order.PackName, order.Price, order.State, seconds));
                }
            }

            report.Write(data);
        }

        public override void Input(in ComputerInput input)
        {
            if (input.Action is not (Request or RequestForDepartment or Buy) || Owner == CrewRecordId.None || Ledger.Rules == null)
            {
                return;
            }

            string[] words = input.Text.Split('\n', 2);
            SupplyPack pack = Ledger.Rules.At(Ledger.Rules.IndexOf(words[0]));
            _refusal = input.Action == Buy ? Purchase(pack) : Ask(pack, words.Length > 1 ? words[1] : string.Empty, input.Action == RequestForDepartment);
            Changed();
        }

        public override void OnClosed() => _refusal = string.Empty;

        /// <summary>While it is open, it follows what Cargo does with the orders.</summary>
        public override void Run(float seconds)
        {
            if (!IsOpen)
            {
                return;
            }

            HashCode hash = default;
            bool coming = false;
            foreach (CargoOrder order in Ledger.Orders)
            {
                if (order.OrderedByRecord == Owner)
                {
                    hash.Add(order.Id);
                    hash.Add(order.State);
                    coming |= order.State == CargoOrderState.Approved;
                }
            }

            int now = hash.ToHashCode();
            if (now != _shownOrders || coming)
            {
                _shownOrders = now;
                Changed();
            }
        }

        private static void Announce(string text)
        {
            if (SubSystems.TryGet(out CommsSubSystem comms))
            {
                comms.SendDeviceRadio(RadioChannel, "Supply requests", text);
            }
        }

        private string Purchase(SupplyPack pack)
        {
            CargoRefusal refusal = Customer.Buy(Ledger, pack, RoundSeconds, out CargoOrder order);
            if (refusal == CargoRefusal.None)
            {
                Announce(CargoLedger.Announcement(order));
            }

            return CargoLedger.Explain(refusal);
        }

        private string Ask(SupplyPack pack, string reason, bool forDepartment)
        {
            int waiting = 0;
            foreach (CargoOrder placed in Ledger.Orders)
            {
                waiting += placed.OrderedByRecord == Owner && placed.State == CargoOrderState.Pending ? 1 : 0;
            }

            if (waiting >= MostWaiting)
            {
                return $"{MostWaiting} of your requests are waiting already";
            }

            CargoCustomer customer = Customer;
            CargoRefusal refusal = Ledger.TryRequest(pack, Device.Card.OwnerName, Owner, RoundSeconds, out CargoOrder order, reason,
                forDepartment ? customer.Department : Department.None, customer.Access);
            if (refusal != CargoRefusal.None)
            {
                return CargoLedger.Explain(refusal);
            }

            Announce(CargoLedger.Announcement(order));
            return string.Empty;
        }
    }
}

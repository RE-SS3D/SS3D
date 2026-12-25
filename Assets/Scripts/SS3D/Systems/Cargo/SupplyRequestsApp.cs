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
    /// Asks Cargo for something from anywhere (cargo.md §2; /tg/ <c>budgetordering.dm</c>). Whatever it costs, it waits for
    /// approval at the ordering console, and the crate is locked to the card that asked.
    /// </summary>
    public sealed class SupplyRequestsApp : ComputerApp
    {
        public const string AppId = "orders";

        /// <summary>Asks for the pack whose id is <see cref="ComputerInput.Text"/>.</summary>
        public const byte Request = 1;

        /// <summary>One card's requests that may wait for approval at a time.</summary>
        public const int MostWaiting = 5;

        private const string RadioChannel = "Supply";

        private string _refusal = string.Empty;
        private int _shownOrders;

        public override string Id => AppId;

        public override int MaxTextLength => 64;

        private static CargoLedger Ledger => CargoLedger.Shared;

        private static int RoundSeconds => SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.CurrentTimerSeconds : 0;

        private uint Owner => Device.Card != null ? Device.Card.BoundRecordId.Value : CrewRecordId.None;

        public override void Write(BinaryWriter data)
        {
            SupplyRequestsReport report = new() { HasCard = Owner != CrewRecordId.None, Refusal = _refusal };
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
                    report.Orders.Add((order.Id, order.PackName, order.Cost, order.State, seconds));
                }
            }

            report.Write(data);
        }

        public override void Input(in ComputerInput input)
        {
            if (input.Action != Request || Owner == CrewRecordId.None || Ledger.Rules == null)
            {
                return;
            }

            _refusal = Ask(input.Text);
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

        private string Ask(string packId)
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

            SupplyPack pack = Ledger.Rules.At(Ledger.Rules.IndexOf(packId));
            CargoRefusal refusal = Ledger.TryRequest(pack, Device.Card.OwnerName, Owner, RoundSeconds, out CargoOrder order);
            if (refusal != CargoRefusal.None)
            {
                return CargoLedger.Explain(refusal);
            }

            if (SubSystems.TryGet(out CommsSubSystem comms))
            {
                comms.SendDeviceRadio(RadioChannel, "Supply requests", $"{order.OrderedBy} asks for {order.PackName} ({order.Cost} cr). Order #{order.Id} needs approval.");
            }

            return string.Empty;
        }
    }
}

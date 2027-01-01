using System;
using System.IO;
using SS3D.Core;
using SS3D.Systems.Computers;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Rounds;
using UnityEngine;

namespace SS3D.Systems.Cargo.Market
{
    /// <summary>
    /// The galactic materials market's screen (cargo.md §7b, /tg/ <c>MatMarket.tsx</c>), on a <see cref="MarketTerminal"/>: what
    /// sheets cost, and the order they are added to. A card with Cargo access may have Cargo pay; any other pays itself.
    /// </summary>
    public sealed class MaterialsMarketApp : ComputerApp
    {
        public const string AppId = "materials-market";

        /// <summary>Adds <see cref="ComputerInput.Value"/> sheets of the material whose id is <see cref="ComputerInput.Text"/> to the order.</summary>
        public const byte Buy = 1;

        /// <summary>Takes the order back.</summary>
        public const byte Clear = 2;

        /// <summary>Cargo pays from now on for a <see cref="ComputerInput.Value"/> of 1, the card's own account for 0.</summary>
        public const byte PayWith = 3;

        private bool _wantsBudget = true;
        private string _refusal = string.Empty;
        private int _shown;

        public override string Id => AppId;

        public override int MaxTextLength => 32;

        private static MaterialsMarket Market => ExportMarket.Shared.Materials;

        private static CargoLedger Ledger => CargoLedger.Shared;

        private static int RoundSeconds => SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.CurrentTimerSeconds : 0;

        private CrewRecordId Owner => new(Device.Card != null ? Device.Card.BoundRecordId.Value : CrewRecordId.None);

        private string OwnerName => Device.Card != null ? Device.Card.OwnerName : null;

        private bool MayUseBudget => !Owner.IsNone && Device.Access.HasAll(new AccessMask(AccessLevel.Cargo));

        private bool ForCargo => _wantsBudget && MayUseBudget;

        public override void Write(BinaryWriter data)
        {
            CargoOrder order = Ledger.FindSheetOrder(Owner, ForCargo);
            MaterialsMarketReport report = new()
            {
                Card = Owner.IsNone ? string.Empty : CargoLedger.NameOf(OwnerName),
                MayUseBudget = MayUseBudget,
                ForCargo = ForCargo,
                Funds = Funds(),
                OrderPrice = order?.Price ?? 0,
                OrderId = order?.Id ?? 0,
                Refusal = _refusal,
                SecondsToUpdate = Market.SecondsToUpdate(RoundSeconds),
            };
            foreach (MarketGood good in Market.Goods)
            {
                report.Goods.Add(new MaterialsMarketReport.Good(good.Row.Id, good.Row.Name, good.Price, good.Row.Lowest, good.Row.Highest, good.Stock,
                    good.Trend, (byte)Mathf.RoundToInt(100f * ExportMarket.Shared.ShareOf(good.Row)),
                    order?.Sheets.Find(line => line.Material.Id == good.Row.Id)?.Amount ?? 0));
            }

            report.News.AddRange(Market.News);
            report.Write(data);
        }

        public override void Input(in ComputerInput input)
        {
            CargoRefusal refusal = CargoRefusal.None;
            switch (input.Action)
            {
                case Buy:
                    refusal = Ledger.TryOrderSheets(Market.Find(input.Text), input.Value, OwnerName, Owner, ForCargo, RoundSeconds, out _);
                    break;
                case Clear:
                    refusal = Ledger.TryClearSheets(OwnerName, Owner, ForCargo, RoundSeconds);
                    break;
                case PayWith:
                    _wantsBudget = input.Value != 0;
                    break;
                default:
                    return;
            }

            _refusal = CargoLedger.Explain(refusal);
            Changed();
        }

        public override void OnClosed() => _refusal = string.Empty;

        /// <summary>While it is open it follows the market, the order and the money.</summary>
        public override void Run(float seconds)
        {
            if (!IsOpen)
            {
                return;
            }

            CargoOrder order = Ledger.FindSheetOrder(Owner, ForCargo);
            int now = HashCode.Combine(Market.Revision, Funds(), order?.Id, order?.Price, MayUseBudget);
            if (now != _shown)
            {
                _shown = now;
                Changed();
            }
        }

        private int Funds() => ForCargo ? Ledger.Balance : CargoCustomer.Of(Owner).Account?.Balance ?? -1;
    }
}

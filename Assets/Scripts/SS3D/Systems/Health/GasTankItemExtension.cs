using SS3D.Attributes;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Systems.Examine;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// A finite gas supply for internals and oxygen treatment (Documents/design/armor.md §3).
    /// The server owns the moles; clients see only how full the tank is. A ledger holder (2026-12_matter-model.md,
    /// Decision 73): a draw goes through the exchange ledger to the account that uses it. Its gas has one temperature
    /// (<see cref="GasTankMix.Temperature"/>); nothing fills a tank yet, so it only gives.
    /// </summary>
    [MatterReservoir]
    public class GasTankItemExtension : NetworkBehaviour, IExamineContentProvider, IMatterHolder
    {
        [SerializeField] private GasTankMix _contents;

        private readonly SyncVar<float> _fill = new(1f);

        private float _capacity;

        public float Fill => _fill.Value;

        public bool IsEmpty => _fill.Value <= 0f;

        /// <summary>Current mix. Server only: clients keep the prefab's starting values.</summary>
        public GasTankMix Contents => _contents;

        public override void OnStartServer()
        {
            base.OnStartServer();
            _capacity = _contents.TotalMoles;
        }

        public int LedgerSlot { get; set; } = -1;

        private MatterLedger _ledger;

        /// <summary>
        /// Server: draws <paramref name="moles"/> evenly across the tank's gases to <paramref name="to"/> (a breath and oxygen
        /// treatment to metabolism) through the ledger.
        /// </summary>
        [Server]
        public void ServerDraw(float moles, MatterAccount to = MatterAccount.Metabolism)
        {
            float total = _contents.TotalMoles;
            if (moles <= 0f || total <= 0f || !SubSystems.TryGet(out SubstancesSubSystem substances) || substances.Ledger == null)
            {
                return;
            }

            MatterSite tank = ServerSite;
            float share = Mathf.Min(moles, total) / total;
            float oxygen = _contents.OxygenMoles * share;
            float plasma = _contents.PlasmaMoles * share;
            _ledger.TransferNow(tank, MatterSite.External(to), CoreReagents.Oxygen, oxygen);
            _ledger.TransferNow(tank, MatterSite.External(to), CoreReagents.Plasma, plasma);
            _fill.Value = _capacity > 0f ? _contents.TotalMoles / _capacity : 0f;
        }

        /// <summary>Server: the tank's site on the ledger, registered on first use; none without a ledger.</summary>
        public MatterSite ServerSite
        {
            get
            {
                MatterLedger ledger = SubSystems.TryGet(out SubstancesSubSystem substances) ? substances.Ledger : null;
                if (!ReferenceEquals(_ledger, ledger))
                {
                    _ledger?.Holders(MatterSiteKind.Tank).Unregister(this);
                    _ledger = ledger;
                }

                return _ledger != null ? MatterSite.Tank(_ledger.Holders(MatterSiteKind.Tank).Register(this)) : default;
            }
        }

        public override void OnStopServer()
        {
            _ledger?.Holders(MatterSiteKind.Tank).Unregister(this);
            _ledger = null;
            base.OnStopServer();
        }

        public float Available(ushort reagent) =>
            reagent == ReagentRegistry.None ? 0f
            : reagent == CoreReagents.Oxygen ? _contents.OxygenMoles
            : reagent == CoreReagents.Plasma ? _contents.PlasmaMoles
            : 0f;

        public bool Accepts(ushort reagent) => false;

        public float Take(ushort reagent, float moles)
        {
            float taken = Mathf.Min(Mathf.Max(0f, moles), Available(reagent));
            if (taken <= 0f)
            {
                return 0f;
            }

            if (reagent == CoreReagents.Oxygen)
            {
                _contents.OxygenMoles -= taken;
            }
            else
            {
                _contents.PlasmaMoles -= taken;
            }

            return HeatOf(reagent, taken, _contents.Temperature);
        }

        public void Put(ushort reagent, float moles, float joules)
        {
            // Nothing fills a tank: Accepts refuses every reagent, so the ledger never calls this.
        }

        public float HeatOf(ushort reagent, float moles, float kelvin)
        {
            ReagentDefinition definition = SubstancesSubSystem.CurrentRegistry?.Get(reagent);
            return definition != null ? moles * definition.GasHeatCapacity * kelvin : 0f;
        }

        public bool TryGetHeat(out float kelvin, out float capacity)
        {
            kelvin = _contents.Temperature;
            capacity = HeatOf(CoreReagents.Oxygen, _contents.OxygenMoles, 1f) + HeatOf(CoreReagents.Plasma, _contents.PlasmaMoles, 1f);
            return capacity > 0f;
        }

        public void AddHeat(float joules)
        {
            if (TryGetHeat(out float kelvin, out float capacity))
            {
                _contents.Kelvin = kelvin + joules / capacity;
            }
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            // Level is fine print (examine.md §2/§7); below a quarter it reads as low.
            bool low = _fill.Value < ExamineTankKeys.LowFraction;
            int percent = Mathf.CeilToInt(_fill.Value * 100f);
            sections.Add(new ExamineSection(
                ExamineText.Get(
                    low ? ExamineTankKeys.FillLow : ExamineTankKeys.Fill,
                    low ? ExamineTankKeys.FillLowFallback : ExamineTankKeys.FillFallback,
                    percent),
                ExamineBand.Close));
        }
    }
}

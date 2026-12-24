using SS3D.Logging;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Chemistry
{
    /// <summary>
    /// A reagent dispenser (/tg/ <c>/obj/machinery/chem_dispenser</c>; chemistry §3, §10): one slot for an open vessel and a
    /// list of taps. A tap pours the vessel's own pour amount, or what room it has left, from the station's supply through
    /// the ledger at the dispenser's temperature (the room's, or its own: the drinks one pours chilled). Each mL costs energy
    /// from its own store, which its area's power refills slowly while it is powered (/tg/'s cell: 100 J a unit, 100 kJ,
    /// 300 W), so heavy use runs it dry for a while. The chem and drinks dispensers are this machine with other taps.
    /// </summary>
    public sealed class ReagentDispenser : VesselMachine
    {
        [SerializeField]
        [Tooltip("The reagent ids its taps pour, in the order they are offered.")]
        private string[] _tapIds = { };

        [SerializeField]
        [Tooltip("Kelvin it pours at. 0: the air's around it (the chem dispenser); the drinks one pours at 274.5.")]
        private float _dispenseKelvin;

        [SerializeField]
        [Tooltip("Joules its store holds (/tg/'s high cell: 100 kJ).")]
        private float _storeJoules = 100_000f;

        [SerializeField]
        [Tooltip("Joules a mL costs (/tg/'s power_cost: 100 J a unit).")]
        private float _joulesPerMl = 100f;

        [SerializeField]
        [Tooltip("Watts its store refills at while powered (/tg/'s recharge_amount: 300 W).")]
        private float _rechargeWatts = 300f;

        // Server: the energy it has to dispense with; full when it spawns.
        private float _chargeJoules = float.NaN;

        // Not serialized, or an editor reload would carry the taps the prefab had before its list changed.
        [System.NonSerialized]
        private ReagentRegistry _resolvedFor;

        [System.NonSerialized]
        private ushort[] _taps = { };

        /// <summary>How many taps it has.</summary>
        public int TapCount => Taps.Length;

        /// <summary>Server: joules in its store.</summary>
        public float ChargeJoules => float.IsNaN(_chargeJoules) ? _chargeJoules = _storeJoules : _chargeJoules;

        public float StoreJoules => _storeJoules;

        /// <summary>Server: the mL its store still pays for.</summary>
        public float ChargeMl => DispenserRules.AffordableMl(ChargeJoules, _joulesPerMl);

        /// <summary>The registry index tap <paramref name="tap"/> pours, or <see cref="ReagentRegistry.None"/>.</summary>
        public ushort TapReagent(int tap) => tap >= 0 && tap < Taps.Length ? Taps[tap] : ReagentRegistry.None;

        /// <summary>Tap <paramref name="tap"/>'s name, the reagent's own.</summary>
        public string TapName(int tap)
        {
            ReagentDefinition definition = SubstancesSubSystem.CurrentRegistry?.Get(TapReagent(tap));
            return definition != null ? definition.DisplayName : "Tap";
        }

        /// <summary>Tap <paramref name="tap"/>'s colour, the reagent's own, opaque.</summary>
        public Color TapColor(int tap)
        {
            ReagentDefinition definition = SubstancesSubSystem.CurrentRegistry?.Get(TapReagent(tap));
            Color color = definition != null ? definition.Color : Color.gray;
            color.a = 1f;
            return color;
        }

        /// <summary>Kelvin it pours at; 0 is the air's around it.</summary>
        public float DispenseKelvin => _dispenseKelvin;

        /// <summary>mL a full store pays for.</summary>
        public float StoreMl => DispenserRules.AffordableMl(_storeJoules, _joulesPerMl);

        /// <summary>mL a second its store refills while powered.</summary>
        public float RechargeMlPerSecond => _joulesPerMl > 0f ? _rechargeWatts / _joulesPerMl : 0f;

        /// <summary>
        /// Server: tap <paramref name="tap"/> pours into the vessel: its pour amount, or the room it has left, from the
        /// station's supply. Returns the mL that went in; 0 unpowered, with no vessel, or a full one.
        /// </summary>
        public float ServerDispense(int tap)
        {
            SubstanceContainer vessel = Vessel;
            ushort reagent = TapReagent(tap);
            if (!CanWriteState || !IsPowered || vessel == null || !Accepts(vessel) || reagent == ReagentRegistry.None)
            {
                return 0f;
            }

            float amount = DispenserRules.PourMl(vessel.TransferAmountMl, vessel.RemainingVolumeMl);
            // /tg/ refuses a press its cell can't pay for in full, rather than pouring part of it.
            if (amount <= 0f || amount > ChargeMl)
            {
                return 0f;
            }

            float added = vessel.Add(MatterAccount.Supply, reagent, amount, _dispenseKelvin > 0f ? _dispenseKelvin : float.NaN);
            _chargeJoules = Mathf.Max(0f, ChargeJoules - added * _joulesPerMl);
            Power.isIdle = !DispenserRules.NeedsCharge(ChargeJoules, _storeJoules);
            return added;
        }

        /// <summary>Server: refills its store from a powered tick of <paramref name="seconds"/>; full, it draws only its idle load.</summary>
        public void ServerRecharge(float seconds)
        {
            if (!CanWriteState)
            {
                return;
            }

            if (IsPowered)
            {
                _chargeJoules = DispenserRules.Recharged(ChargeJoules, _storeJoules, _rechargeWatts, seconds);
            }

            Power.isIdle = !DispenserRules.NeedsCharge(ChargeJoules, _storeJoules);
        }

        protected override void ServerPowerTick(float seconds) => ServerRecharge(seconds);

        private ushort[] Taps
        {
            get
            {
                ReagentRegistry registry = SubstancesSubSystem.CurrentRegistry;
                if (!ReferenceEquals(registry, _resolvedFor))
                {
                    _taps = ResolveTaps(registry);
                    _resolvedFor = registry;
                }

                return _taps;
            }
        }

        [ReagentIdBoundary("the dispenser's authored taps, resolved once per registry")]
        private ushort[] ResolveTaps(ReagentRegistry registry)
        {
            if (registry == null || _tapIds == null)
            {
                return new ushort[0];
            }

            var taps = new ushort[_tapIds.Length];
            for (int i = 0; i < _tapIds.Length; i++)
            {
                taps[i] = registry.IndexOf(_tapIds[i]);
                if (taps[i] == ReagentRegistry.None)
                {
                    Log.Error(this, $"{name}'s tap '{_tapIds[i]}' isn't in the reagent registry: it pours nothing.");
                }
            }

            return taps;
        }
    }
}

using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Chemistry
{
    /// <summary>
    /// The chemical heater (/tg/ <c>chem_heater.dm</c> without its pH buffers; chemistry §10): brings its vessel to a set
    /// temperature, up or down, and holds it until switched off. The chamber is insulated while it runs, since a small beaker
    /// would otherwise lose heat to the room as fast as it gets it. The heat comes from the structure account and the area's APC
    /// pays. It stays on with no vessel in it, and rests without power.
    /// </summary>
    public sealed class ChemicalHeater : VesselMachine
    {
        private readonly SyncVar<bool> _switchedOn = new();

        // Server: what it is set to, in whole degrees.
        private int _targetCelsius = 20;

        // Server: what the vessel last made while it was in here, for the panel; None once it changes.
        private ushort _made = ReagentRegistry.None;

        public bool SwitchedOn => _switchedOn.Value;

        /// <summary>Switched on and powered: it holds the vessel at its target.</summary>
        public bool Running => SwitchedOn && IsPowered;

        public int TargetCelsius => _targetCelsius;

        public float TargetKelvin => _targetCelsius + HeaterRules.ZeroCelsius;

        /// <summary>Server: what its last reaction made, or <see cref="ReagentRegistry.None"/>.</summary>
        public ushort Made => _made;

        /// <summary>Server: the recipe in its vessel that waits for heat, or null.</summary>
        public RecipeRow Waiting =>
            Vessel != null && SubSystems.TryGet(out SubstancesSubSystem substances) && substances.Resolver != null
                ? substances.Resolver.WaitingForHeat(Vessel.Entries, Vessel.TemperatureKelvin)
                : null;

        /// <summary>Server: the lowest temperature in kelvin at which something in its vessel catches fire; infinite for nothing.</summary>
        public float CatchesFireAtKelvin
        {
            get
            {
                ReagentRegistry registry = SubstancesSubSystem.CurrentRegistry;
                return Vessel != null && registry != null
                    ? MixtureOperations.LowestFlashPointKelvin(Vessel.Entries, registry)
                    : float.PositiveInfinity;
            }
        }

        public void ServerSwitch(bool on)
        {
            if (!CanWriteState)
            {
                return;
            }

            _switchedOn.Value = on;
            Refresh();
        }

        public void ServerStepTarget(int celsius)
        {
            if (CanWriteState)
            {
                _targetCelsius = HeaterRules.ClampTarget(_targetCelsius + Mathf.Clamp(celsius, -10, 10));
            }
        }

        /// <summary>Server: heats or cools the vessel for <paramref name="seconds"/>.</summary>
        public void ServerHeat(float seconds)
        {
            if (!CanWriteState)
            {
                return;
            }

            Refresh();
            SubstanceContainer vessel = Vessel;
            MatterLedger ledger = SubstanceContainer.Ledger;
            if (!Running || vessel == null || ledger == null || vessel.LedgerSlot < 0)
            {
                return;
            }

            RecipeRow waiting = Waiting;
            float joules = (HeaterRules.Step(vessel.TemperatureKelvin, TargetKelvin, seconds) - vessel.TemperatureKelvin) * vessel.HeatCapacity;
            MatterSite structure = MatterSite.External(MatterAccount.Structure);
            if (joules > 0f)
            {
                ledger.HeatNow(structure, vessel.Site, joules);
            }
            else if (joules < 0f)
            {
                ledger.HeatNow(vessel.Site, structure, -joules);
            }

            if (waiting != null && waiting != Waiting && waiting.Results.Count > 0)
            {
                _made = waiting.Results[0].Reagent;
            }
        }

        public override void OnStopServer()
        {
            SetInsulated(Vessel, false);
            base.OnStopServer();
        }

        protected override void ServerPowerTick(float seconds) => ServerHeat(seconds);

        protected override void OnVesselChanged(SubstanceContainer old, SubstanceContainer now)
        {
            SetInsulated(old, false);
            _made = ReagentRegistry.None;
            Refresh();
        }

        // Its draw and its chamber follow whether it is working on a vessel.
        private void Refresh()
        {
            Power.isIdle = !SwitchedOn || Vessel == null;
            SetInsulated(Vessel, Running);
        }

        private static void SetInsulated(SubstanceContainer vessel, bool insulated)
        {
            if (vessel != null)
            {
                vessel.Insulated = insulated;
            }
        }
    }
}

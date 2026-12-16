using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Substances;
using System;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Freezer or heater at the end of a Surface run (atmospherics.md §6, /tg/ <c>thermomachine.dm</c>):
    /// pulls its line's gas toward a set temperature while powered and on. Its power comes from the
    /// room's APC on the Environment channel, set on the prefab's power consumer. Anyone can set it.
    /// </summary>
    public sealed class AtmosThermomachineController : AtmosUnaryDeviceBase, IUseTarget
    {
        [SerializeField]
        private float _defaultTargetTemperature = AtmosThermomachine.MinTargetTemperature;

        private readonly SyncVar<float> _targetTemperature = new(AtmosThermomachine.MinTargetTemperature);

        // Moving its line by less than this in a tick reads as holding the target.
        private const float WorkingKelvin = 0.01f;

        // The model's emissive palette slot: on the heater, its coil.
        private const string CoilGlowMaterial = "PaletteEmission";

        // The body's materials as built, so the coil slot can go back to glowing.
        private Material[] _glowMaterials;

        public float TargetTemperature => _targetTemperature.Value;

        /// <summary>Heating when its target is above the gas it last worked on; a freezer otherwise.</summary>
        public bool IsHeating => _targetTemperature.Value > LastNetworkTemperature;

        public float LastNetworkTemperature { get; private set; } = AtmosConstants.StandardTemperature;

        public override void OnStartServer()
        {
            base.OnStartServer();
            ServerSetEnabled(false);
            ServerSetTargetTemperature(_defaultTargetTemperature);
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            return new IInteraction[]
            {
                new ToggleInteraction
                {
                    OnName = "Turn off",
                    OffName = "Turn on",
                    // A machine's power switch, as the other machines' (not the injector's valve wheel).
                    Icon = InteractionIconLookup.Power,
                    // The panel is a second target on this object; name the petal from this machine, not from it.
                    Device = this,
                },
            };
        }

        [Server]
        public void ServerSetTargetTemperature(float kelvin) =>
            _targetTemperature.Value = AtmosThermomachine.ClampTarget(kelvin);

        [Serializable]
        private sealed class ThermomachineSetup : PortSetup
        {
            public float targetTemperature = AtmosThermomachine.MinTargetTemperature;
        }

        protected override PortSetup DefaultSetup() =>
            new ThermomachineSetup { enabled = false, targetTemperature = _defaultTargetTemperature };

        protected override PortSetup CurrentSetup() => new ThermomachineSetup
        {
            enabled = IsEnabled,
            targetTemperature = _targetTemperature.Value,
        };

        protected override void ApplySetup(PortSetup setup)
        {
            base.ApplySetup(setup);
            if (setup is ThermomachineSetup thermomachine)
                ServerSetTargetTemperature(thermomachine.targetTemperature);
        }

        protected override bool ShouldAnimateWhileIdle() => false;

        /// <summary>
        /// The heater's coil: the model's emissive slots (PaletteEmission) glow while the machine is on and powered, and
        /// fall back to the body's plain palette otherwise. The freezer has none.
        /// </summary>
        protected override void ApplyRunningVisual(bool running)
        {
            if (!TryGetComponent(out MeshRenderer body))
                return;

            Material[] slots = body.sharedMaterials;
            _glowMaterials ??= (Material[])slots.Clone();
            bool changed = false;
            for (int i = 0; i < slots.Length; i++)
            {
                Material lit = _glowMaterials[i];
                if (lit == null || !lit.name.StartsWith(CoilGlowMaterial, StringComparison.Ordinal))
                    continue;

                Material wanted = running ? lit : _glowMaterials[0];
                changed |= slots[i] != wanted;
                slots[i] = wanted;
            }

            if (changed)
                body.sharedMaterials = slots;
        }

        /// <summary>The freezer's and heater's status strip: dark off, amber on at its target, green while it moves heat.</summary>
        protected override bool HasRunningGlow => true;

        protected override bool RunUnaryTick(AtmosPipeSimulation pipeSimulation, GasPipeNetworkRecord network, float deltaTime)
        {
            float capacity = GasSlotMixHeat.Capacity(network.Moles, pipeSimulation.Cells);
            LastNetworkTemperature = network.Temperature;
            float heat = AtmosThermomachine.HeatFlow(network.Temperature, capacity, _targetTemperature.Value, deltaTime);
            pipeSimulation.AddHeat(network, heat, MatterAccount.Structure);
            return Mathf.Abs(heat) > WorkingKelvin * capacity;
        }
    }
}

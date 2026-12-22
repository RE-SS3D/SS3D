using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Generic bridge connecting a <see cref="BreakableDevice"/> casing to a <see cref="LeakableLiquidContainer"/>
    /// and its <see cref="SubstanceContainer"/> (welding fuel tanks, water tanks, and future chemical storage tanks).
    /// Behavior is driven purely by the container's actual reagents (<see cref="ReagentDefinition.FlashPointKelvin"/>),
    /// never hardcoded by prefab name:
    /// - Non-flammable liquid tanks (water, etc.) puncture on hits, leak progressively, and splash on destruction.
    /// - Flammable liquid tanks (welding fuel, etc.) detonate on damaging projectiles (/tg/ <c>reagent_dispenser.dm</c>),
    ///   fire/sparks (<see cref="AtmosIgnition.Exposed"/>), container flash hazards (<see cref="SubstanceContainer.HazardOccurred"/>),
    ///   and blasts, with explosion strength scaled by remaining fuel quantity; cold melee hits puncture and leak
    ///   flammable liquid onto the floor without self-igniting.
    /// Strict idempotency prevents duplicate explosions, recursive blast damage, and liquid duplication.
    /// </summary>
    [RequireComponent(typeof(BreakableDevice))]
    public sealed class LiquidContainerDamageLink : MonoBehaviour
    {
        private const float BlastIgnitionForceThreshold = 12f;

        private BreakableDevice _device;
        private LeakableLiquidContainer _leak;
        private SubstanceContainer _container;
        private bool _bound;
        private bool _detonated;
        private StructuralDamageSource _lastDamageSource;

        /// <summary>Subscribes to casing damage and atmos ignition events. Safe to call twice; EditMode tests call it directly.</summary>
        public void Bind()
        {
            if (_bound)
                return;

            _device = GetComponent<BreakableDevice>();
            _leak = GetComponent<LeakableLiquidContainer>();
            if (_leak == null)
                _leak = GetComponentInChildren<LeakableLiquidContainer>(true);
            _container = GetComponent<SubstanceContainer>();
            if (_container == null)
                _container = GetComponentInChildren<SubstanceContainer>(true);
            if (_device == null || _leak == null)
                return;

            _device.OnServerHitLanded += HandleHitLanded;
            _device.OnBrokenChanged += HandleBrokenChanged;
            _device.OnServerFlameTouched += HandleFlameTouched;
            AtmosIgnition.Exposed += HandleHeatExposed;
            SubstanceContainer.HazardOccurred += HandleSubstanceHazard;
            _bound = true;
        }

        private void Awake() => Bind();

        private void OnEnable() => Bind();

        private void OnDestroy()
        {
            if (!_bound)
                return;

            if (_device != null)
            {
                _device.OnServerHitLanded -= HandleHitLanded;
                _device.OnBrokenChanged -= HandleBrokenChanged;
                _device.OnServerFlameTouched -= HandleFlameTouched;
            }

            AtmosIgnition.Exposed -= HandleHeatExposed;
            SubstanceContainer.HazardOccurred -= HandleSubstanceHazard;
            _bound = false;
        }

        /// <summary>
        /// Server / EditMode: invoked when <see cref="SubstanceContainer.HazardOccurred"/> signals
        /// <see cref="HazardKind.Ignition"/> for this vessel's container.
        /// </summary>
        public bool ServerOnIgnitionHazard(ReagentRegistry registryOverride = null)
        {
            if (!CanServerAct())
                return false;

            return TryTriggerFlammableDetonation(registryOverride);
        }

        /// <summary>
        /// Server / EditMode: attempts to ignite the tank at <paramref name="sourceTemperatureK"/> (fire, spark,
        /// flamethrower, or blast heat). Detonates only when the tank currently holds flammable liquid whose
        /// flash point is at or below <paramref name="sourceTemperatureK"/>.
        /// </summary>
        public bool ServerExposeHeat(float sourceTemperatureK, ReagentRegistry registryOverride = null)
        {
            if (!CanServerAct())
                return false;

            ReagentRegistry registry = ResolveRegistry(registryOverride);
            float flammableMl = LiquidLeakRules.ComputeFlammableVolumeMl(
                _container.Entries, registry, out float totalMl, out float lowestFlashK);

            if (sourceTemperatureK < lowestFlashK)
                return false;

            if (LiquidLeakRules.CanExplodeOnIgnition(flammableMl, totalMl))
                return TriggerFlammableDetonation(flammableMl);

            return false;
        }

        private void HandleHitLanded(BreakableDeviceHit hit)
        {
            if (_leak == null || _detonated)
                return;

            _lastDamageSource = hit.Source;
            PushIntegrity();

            // /tg/ reagent_dispenser.dm: damaging projectiles (bullets/lasers) and blasts detonate fuel tanks
            // holding explosive flammable liquid. Cold melee hits puncture and leak fuel onto the floor instead.
            bool canIgniteFromHit = hit.LandedForce > 0f && (
                hit.Source == StructuralDamageSource.Ranged
                || (hit.Source == StructuralDamageSource.Blast && hit.LandedForce >= BlastIgnitionForceThreshold)
                || hit.Source == StructuralDamageSource.Thermal);

            if (canIgniteFromHit && TryTriggerFlammableDetonation(null))
                return;

            if (hit.HasPoint && (hit.Kind != StructuralDamageKind.Blunt || hit.Source == StructuralDamageSource.Ranged))
                _leak.ServerPuncture(hit.Point, hit.Normal);
        }

        private void HandleBrokenChanged(bool broken)
        {
            if (_leak == null)
                return;

            PushIntegrity();
            if (!broken)
            {
                _detonated = false;
                _leak.ServerRepair();
                return;
            }

            if (_detonated || _leak.IsRuptured)
                return;

            // If broken by a thermal/blast/ranged source while still holding flammable liquid, detonate;
            // if smashed open by cold melee, rupture and splash the flammable liquid onto the floor without self-igniting.
            bool hotBreak = _lastDamageSource is StructuralDamageSource.Ranged
                or StructuralDamageSource.Blast
                or StructuralDamageSource.Thermal;
            if (hotBreak && TryTriggerFlammableDetonation(null))
                return;

            _leak.ServerRupture(splashShare: 1f);
        }

        // /tg/ reagent_dispenser.dm welder_act: a lit welder put to a fuel tank sets it off, however soft the blow.
        private void HandleFlameTouched(float temperature) => ServerExposeHeat(temperature);

        private void HandleHeatExposed(AtmosSimulation air, TileCoord coord, float temperature, float? flameHeight)
        {
            if (flameHeight.HasValue || !CanServerAct())
                return;

            if (!SubSystems.TryGet(out AtmosSubSystem atmos) || air != atmos.Simulation)
                return;

            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.QueryService == null || tiles.CurrentMap == null)
                return;

            TileCoord myTile = tiles.QueryService.WorldToTile(transform.position, tiles.CurrentMap.MapId);
            if (myTile != coord)
                return;

            ServerExposeHeat(temperature);
        }

        private void HandleSubstanceHazard(SubstanceContainer container, HazardKind hazard, Vector3 _)
        {
            if (container == _container && hazard == HazardKind.Ignition)
                ServerOnIgnitionHazard();
        }

        private bool TryTriggerFlammableDetonation(ReagentRegistry registryOverride)
        {
            if (_detonated || _leak == null || _leak.IsRuptured || _container == null || _container.IsEmpty)
                return false;

            ReagentRegistry registry = ResolveRegistry(registryOverride);
            float flammableMl = LiquidLeakRules.ComputeFlammableVolumeMl(
                _container.Entries, registry, out float totalMl, out _);
            if (!LiquidLeakRules.CanExplodeOnIgnition(flammableMl, totalMl))
                return false;

            return TriggerFlammableDetonation(flammableMl);
        }

        private bool TriggerFlammableDetonation(float flammableMl)
        {
            if (_detonated || _leak == null || _leak.IsRuptured)
                return false;

            // Mark detonated BEFORE breaking or queueing blast so recursive/re-entrant hits can never double-detonate.
            _detonated = true;

            // Drain contents once (zero duplication): splash a small conserved fraction onto the floor around the
            // blast while consuming the rest in the explosion.
            _leak.ServerRupture(splashShare: LiquidLeakRules.BlastSplashFuelShare, rest: MatterAccount.Fire);

            if (_device != null && !_device.IsBroken)
                _device.ServerForceBreak();

            LiquidLeakRules.ComputeFuelBlast(flammableMl, out float yield, out float falloff, out bool smallSound);
            if (yield <= 0f)
                return true;

            if (SubSystems.TryGet(out StructuralDamageSubSystem structural)
                && SubSystems.TryGet(out TileSubSystem tiles)
                && tiles.QueryService != null
                && tiles.CurrentMap != null)
            {
                TileCoord coord = tiles.QueryService.WorldToTile(transform.position, tiles.CurrentMap.MapId);
                structural.QueueBlast(coord, yield, falloff, smallSound);
            }

            return true;
        }

        private void PushIntegrity()
        {
            float fraction = _device.MaxIntegrity > 0f ? _device.Integrity / _device.MaxIntegrity : 1f;
            _leak.ServerSetCasingIntegrity(fraction, fraction < BreakableDevice.DentedFraction);
        }

        private bool CanServerAct()
        {
            if (_detonated || _leak == null || _leak.IsRuptured || _container == null || _container.IsEmpty)
                return false;

            if (_device != null && _device.NetworkObject != null && _device.NetworkObject.IsSpawned && !_device.IsServerInitialized)
                return false;

            return true;
        }

        private static ReagentRegistry ResolveRegistry(ReagentRegistry overrideRegistry)
        {
            if (overrideRegistry != null)
                return overrideRegistry;

            return SubstancesSubSystem.CurrentRegistry;
        }
    }
}

using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Health;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Connects a handheld gas tank's <see cref="BreakableDevice"/> casing to its <see cref="GasTankItemExtension"/>
    /// (/tg/ <c>tanks.dm</c>). Lives in <c>StructuralDamage</c> so <c>Health</c> and <c>Atmospherics</c> never
    /// depend on <c>StructuralDamage</c> (<c>SystemsFolderCycleTests</c>).
    /// </summary>
    [RequireComponent(typeof(BreakableDevice))]
    [RequireComponent(typeof(GasTankItemExtension))]
    public sealed class GasTankDamageLink : MonoBehaviour
    {
        private const float HeatExposureDamageScale = 0.004f;

        private BreakableDevice _device;
        private GasTankItemExtension _tank;
        private bool _bound;
        private bool _ruptureHandled;

        /// <summary>Subscribes to casing and tank stress events. Safe to call twice; EditMode tests call it directly.</summary>
        public void Bind()
        {
            if (_bound)
                return;

            _device = GetComponent<BreakableDevice>();
            _tank = GetComponent<GasTankItemExtension>();
            _device.OnServerHitLanded += HandleHitLanded;
            _device.OnBrokenChanged += HandleBrokenChanged;
            _device.OnServerFlameTouched += HandleFlameTouched;
            _tank.OnServerStressDamage += HandleStressDamage;
            _tank.OnServerOverpressureRupture += HandleOverpressureRupture;
            AtmosIgnition.Exposed += HandleHeatExposed;
            _bound = true;
        }

        private void Awake() => Bind();

        private void OnEnable() => Bind();

        private void OnDestroy()
        {
            if (!_bound)
                return;

            _device.OnServerHitLanded -= HandleHitLanded;
            _device.OnBrokenChanged -= HandleBrokenChanged;
            _device.OnServerFlameTouched -= HandleFlameTouched;
            _tank.OnServerStressDamage -= HandleStressDamage;
            _tank.OnServerOverpressureRupture -= HandleOverpressureRupture;
            AtmosIgnition.Exposed -= HandleHeatExposed;
            _bound = false;
        }

        private void HandleHitLanded(BreakableDeviceHit hit)
        {
            PushIntegrity();

            if (hit.HasPoint && (hit.Kind != StructuralDamageKind.Blunt || hit.Source == StructuralDamageSource.Ranged))
                _tank.ServerPuncture(hit.Point, hit.Normal);
        }

        private void HandleStressDamage(float force)
        {
            if (_device == null || _device.IsBroken || force <= 0f)
                return;

            _device.ServerApplyDamage(force, StructuralDamageSource.Thermal);
        }

        private void HandleOverpressureRupture(float pressureKpa, float totalMoles)
        {
            if (_ruptureHandled)
                return;

            _ruptureHandled = true;
            _tank.ServerBurst(out float releasedMoles, out float burstPressure);
            _device.ServerForceBreak();
            TriggerExplosiveBlast(Mathf.Max(pressureKpa, burstPressure), Mathf.Max(totalMoles, releasedMoles));
        }

        private void HandleBrokenChanged(bool broken)
        {
            PushIntegrity();
            if (!broken)
            {
                _ruptureHandled = false;
                return;
            }

            if (_ruptureHandled)
                return;

            _ruptureHandled = true;
            if (!_tank.ServerBurst(out float releasedMoles, out float burstPressure))
                return;

            if (HandheldTankRules.ShouldExplodeOnDestroy(burstPressure, releasedMoles))
                TriggerExplosiveBlast(burstPressure, releasedMoles);
        }

        private bool CanTakeHeat() =>
            _tank != null && _device != null && !_device.IsBroken && !_tank.IsBurst
            && (_device.NetworkObject == null || !_device.NetworkObject.IsSpawned || _device.IsServerInitialized);

        private void HandleFlameTouched(float temperature)
        {
            if (CanTakeHeat())
                TakeHeat(temperature);
        }

        private void HandleHeatExposed(AtmosSimulation air, TileCoord coord, float temperature, float? flameHeight)
        {
            if (flameHeight.HasValue || !CanTakeHeat())
                return;

            if (!SubSystems.TryGet(out AtmosSubSystem atmos) || air != atmos.Simulation)
                return;

            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.QueryService == null || tiles.CurrentMap == null)
                return;

            TileCoord myTile = tiles.QueryService.WorldToTile(_tank.ResolveWorldPosition(), tiles.CurrentMap.MapId);
            if (myTile != coord)
                return;

            TakeHeat(temperature);
        }

        private void TakeHeat(float temperature)
        {
            _tank.ServerExposeHeat(temperature);
            if (temperature >= HandheldTankRules.ThermalDamageStartK)
            {
                float thermalForce = (temperature - HandheldTankRules.ThermalDamageStartK) * HeatExposureDamageScale;
                if (thermalForce > 0f)
                    _device.ServerApplyDamage(thermalForce, StructuralDamageSource.Thermal);
            }
        }

        private void TriggerExplosiveBlast(float pressureKpa, float totalMoles)
        {
            HandheldTankRules.ComputeExplosiveRuptureBlast(pressureKpa, totalMoles,
                out float yield, out float falloff, out bool smallSound);
            if (yield <= 0f)
                return;

            if (!SubSystems.TryGet(out StructuralDamageSubSystem structural)
                || !SubSystems.TryGet(out TileSubSystem tiles)
                || tiles.QueryService == null
                || tiles.CurrentMap == null)
            {
                return;
            }

            TileCoord coord = tiles.QueryService.WorldToTile(_tank.ResolveWorldPosition(), tiles.CurrentMap.MapId);
            structural.QueueBlast(coord, yield, falloff, smallSound);
        }

        private void PushIntegrity()
        {
            float fraction = _device.MaxIntegrity > 0f ? _device.Integrity / _device.MaxIntegrity : 1f;
            _tank.ServerSetCasingIntegrity(fraction, fraction < HandheldTankRules.LeakIntegrityThreshold);
        }
    }
}

#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using Coimbra;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Combat;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// What the station does to the liquid on its floor besides running it, on the server: heat from atmos and from flames,
    /// sparks and blasts (<see cref="FloorLiquidHeat"/>), and floor drains (<see cref="FloorDrain"/>) taking it away. While
    /// anything burns it says so every half second (<see cref="FloorLiquidFlames"/>), and Health sets the bodies standing in
    /// the fire alight. And light loose items float on deep liquid (<see cref="FloorLiquidFloating"/>), on an object of its own.
    /// </summary>
    internal sealed class FloorLiquidHazards : IDisposable
    {
        // Seconds between calls for bodies in burning pools, and how far over the pool's floor feet may be and still be in it.
        private const float BodySeconds = 0.5f;
        private const float InFire = 0.5f;
        // Seconds between feels of the air over the floor (half a second, like the tiles' recheck).
        private const float FeelSeconds = 0.5f;
        // Seconds alight that char the floor under a fire fully, in atmos's shared scorch (a thin film burns out first).
        private const float SecondsToChar = 8f;

        private readonly FloorLiquidTiles _tiles;
        private readonly FloorLiquidHeat _heat;
        private readonly List<TileCoord> _burning = new();
        private readonly FloorLiquidFloating _floating;
        private float _sinceBodies;
        private float _sinceFeel;

        public FloorLiquidHazards(FloorLiquidTiles tiles, FloorLiquidKinds kinds)
        {
            _tiles = tiles;
            _heat = new FloorLiquidHeat(tiles, kinds.Traits, kinds.Points, new AtmosFloorLiquidAir());
            MatterTick.Reactions.Subscribe(OnReactions);
            AtmosIgnition.Exposed += OnHeatExposed;
            RangedShotResolver.ServerSurfaceProjectileImpact += OnSurfaceProjectileImpact;
            _floating = new GameObject(nameof(FloorLiquidFloating)).AddComponent<FloorLiquidFloating>();
            Server = this;
        }

        /// <summary>The server's, or null where none runs.</summary>
        public static FloorLiquidHazards Server { get; private set; }

        /// <summary>The share of the liquid on the tile under <paramref name="point"/> that is frozen: ice, 0 to 1.</summary>
        public float FrozenShareAt(Vector3 point) =>
            SubSystems.TryGet(out TileSubSystem tiles) && tiles.QueryService != null ? _heat.FrozenShare(tiles.QueryService.WorldToTile(point)) : 0f;

        /// <summary>Metres the liquid on the tile under <paramref name="point"/> stands over its film, as the server holds it.</summary>
        public float LevelAt(Vector3 point, FloorLiquidCatalog catalog) =>
            SubSystems.TryGet(out TileSubSystem tiles) && tiles.QueryService != null
            && _tiles.TryGetPool(tiles.QueryService.WorldToTile(point), out FloorLiquidPool pool)
                ? FloorLiquidMound.Level(catalog, pool.Litres, pool.Thickness)
                : 0f;

        /// <summary>Every half second: the air's heat over every wet tile, and every fire heats its air and chars its floor.</summary>
        private void Feel(float seconds)
        {
            _heat.Feel(seconds);
            if (_heat.Burning == 0 || !SubSystems.TryGet(out AtmosSubSystem atmos))
            {
                return;
            }

            // An open flame on its tile: plasma in the air there catches from it (atmos's own rule), and the floor chars in
            // atmos's scorch, which every client draws, a late joiner too.
            _heat.CopyBurning(_burning);
            foreach (TileCoord coord in _burning)
            {
                atmos.ServerExposeHeat(coord, FloorLiquidHeat.FlameKelvin);
                atmos.ServerChar(coord, seconds / SecondsToChar);
            }
        }

        /// <summary>One reactions stage: fires burn and spread, under the audit.</summary>
        public void Burn()
        {
            bool audited = MatterAudit.Begin("SS3D.Liquids.Fire", SubSystems.TryGet(out SubstancesSubSystem matter) ? matter.Ledger : null);
            _heat.Burn(MatterTick.Seconds);
            if (audited)
            {
                MatterAudit.End();
            }
        }

        /// <summary>Every step: the air's heat is felt, drains drain, bodies in a burning pool catch, and items float.</summary>
        public void Step(float seconds)
        {
            _floating.Find(_tiles, _heat);
            _sinceFeel += seconds;
            if (_sinceFeel >= FeelSeconds)
            {
                Feel(_sinceFeel);
                _sinceFeel = 0f;
            }

            foreach (TileCoord drain in FloorDrain.ServerTiles)
            {
                Drain(drain, FloorDrain.LitresPerSecond * seconds);
            }

            _sinceBodies += seconds;
            if (_sinceBodies >= BodySeconds)
            {
                _sinceBodies = 0f;
                if (_heat.Burning > 0)
                {
                    FloorLiquidFlames.RaiseBurning();
                }
            }
        }

        public void Dispose()
        {
            MatterTick.Reactions.Unsubscribe(OnReactions);
            AtmosIgnition.Exposed -= OnHeatExposed;
            RangedShotResolver.ServerSurfaceProjectileImpact -= OnSurfaceProjectileImpact;
            if (_floating != null)
            {
                _floating.gameObject.Dispose(true);
            }

            if (Server == this)
            {
                Server = null;
            }
        }

        // The floor's fires are held while its liquid is.
        private void OnReactions()
        {
            if (!MatterTick.Liquids.Paused)
            {
                Burn();
            }
        }

        // A spark, flame or blast on a tile of the server's air (atmos's heat entry point, AtmosSubSystem.ServerExposeHeat).
        private void OnHeatExposed(AtmosSimulation air, TileCoord coord, float temperature, float? flameHeight)
        {
            if (SubSystems.TryGet(out AtmosSubSystem atmos) && air != null && air == atmos.Simulation
                && (!flameHeight.HasValue || FlameReachesPool(coord, flameHeight.Value)))
            {
                _heat.Expose(coord, temperature);
            }
        }

        private bool FlameReachesPool(TileCoord coord, float flameHeight)
        {
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            return catalog != null && _tiles.TryGetPool(coord, out FloorLiquidPool pool)
                && FloorLiquidHeat.FlameReaches(flameHeight, pool.FloorY + FloorLiquidMound.Level(catalog, pool.Litres, pool.Thickness));
        }

        // A damaging projectile hitting a surface (/tg/ fuel_pool/bullet_act): lights spilled fuel or oil
        // directly in FloorLiquidHeat without calling AtmosSubSystem.ServerExposeHeat (plasma-ignition.plan.md).
        private void OnSurfaceProjectileImpact(Vector3 impactPoint, Vector3 impactNormal)
        {
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.QueryService == null)
            {
                return;
            }

            Vector3 sample = impactNormal.sqrMagnitude > 0.0001f
                ? impactPoint + impactNormal.normalized * 0.02f
                : impactPoint;
            TileCoord coord = tiles.QueryService.WorldToTile(sample);
            _heat.ExposeProjectileImpact(coord, impactPoint.y);
        }

        /// <summary>True when the tile under <paramref name="point"/> currently has a floor liquid fire burning.</summary>
        public bool IsBurningAt(Vector3 point) =>
            _heat.Burning > 0 && SubSystems.TryGet(out TileSubSystem tiles) && tiles.QueryService != null
            && _heat.IsBurning(tiles.QueryService.WorldToTile(point));

        /// <summary>True when the tile under <paramref name="feet"/> burns and they stand in its flames, not over them.</summary>
        /// <param name="surfaceY">Height of the burning liquid's surface.</param>
        public bool IsInFire(Vector3 feet, out float surfaceY)
        {
            surfaceY = feet.y;
            if (_heat.Burning == 0 || !SubSystems.TryGet(out TileSubSystem tiles) || tiles.QueryService == null)
            {
                return false;
            }

            TileCoord tile = tiles.QueryService.WorldToTile(feet);
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            if (catalog == null || !_heat.IsBurning(tile) || !_tiles.TryGetPool(tile, out FloorLiquidPool pool))
            {
                return false;
            }

            surfaceY = pool.FloorY + FloorLiquidMound.Level(catalog, pool.Litres, pool.Thickness);
            return feet.y - surfaceY <= InFire;
        }

        // A floor drain takes what lies wet on its tile: through the ledger to the supply where one is bound.
        private void Drain(TileCoord drain, float litres)
        {
            if (_tiles.Losses == null || !_tiles.TryCellOf(drain, out int cell))
            {
                _tiles.Scoop(drain, litres);
                return;
            }

            FloorLiquidMix share = _tiles.LooseShare(drain, litres);
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                if (share.Kinds[slot] != 0 && share.Litres[slot] > 0f)
                {
                    _tiles.Losses.Lose(cell, (byte)share.Kinds[slot], share.Litres[slot], FloorLiquidLoss.Drains);
                }
            }
        }
    }

    /// <summary>Atmos's air over the floor (<see cref="IFloorLiquidAir"/>); with no atmos, station air.</summary>
    internal sealed class AtmosFloorLiquidAir : IFloorLiquidAir
    {
        public float TemperatureAt(TileCoord tile)
        {
            AtmosSimulation air = Air();
            if (air == null)
            {
                return AtmosConstants.StandardTemperature;
            }

            return air.TryGetCellTemperature(tile, out float temperature) ? temperature : AtmosConstants.SpaceTemperature;
        }

        public float OxygenAt(TileCoord tile)
        {
            AtmosSimulation air = Air();
            return air == null ? AtmosConstants.StationOxygenMoles : air.GetMoles(tile, AtmosConstants.Oxygen);
        }

        public float PressureAt(TileCoord tile)
        {
            AtmosSimulation air = Air();
            return air == null ? AtmosConstants.StandardPressure : air.GetCellPressure(tile);
        }

        public Vector2 WindAt(TileCoord tile)
        {
            AtmosSimulation air = Air();
            Vector3 wind = air == null ? Vector3.zero : AtmosWind.Sample(air, tile);
            return new Vector2(wind.x, wind.z);
        }

        private static AtmosSimulation Air() => SubSystems.TryGet(out AtmosSubSystem atmos) ? atmos.Simulation : null;
    }
}

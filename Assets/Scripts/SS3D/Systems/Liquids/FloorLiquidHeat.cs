using System.Collections.Generic;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>A reagent's temperatures, in kelvin, as they matter to it lying on a floor (<see cref="FloorLiquidHeat"/>).</summary>
    public readonly struct FloorLiquidPoints
    {
        /// <summary>Water's, for a kind with no reagent.</summary>
        public static readonly FloorLiquidPoints Water = new(273.15f, 373.15f, float.PositiveInfinity);

        public FloorLiquidPoints(float freezes, float boils, float catches)
        {
            Freezes = freezes;
            Boils = boils;
            Catches = catches;
        }

        /// <summary>In air colder than this it freezes.</summary>
        public float Freezes { get; }

        /// <summary>In air this hot it boils away.</summary>
        public float Boils { get; }

        /// <summary>Its flash point: a flame this hot sets it alight. Infinite for one that doesn't burn.</summary>
        public float Catches { get; }

        public bool Burns => !float.IsPositiveInfinity(Catches);
    }

    /// <summary>What heat has made of the liquid on the tiles, as <see cref="FloorLiquidTiles"/> needs it.</summary>
    public interface IFloorLiquidHeat
    {
        /// <summary>Litres of a tile's liquid that are frozen: they stay where they lie.</summary>
        float FrozenLitres(TileCoord tile);

        /// <summary>How strongly a tile burns, in 255ths; 0 when it doesn't.</summary>
        byte FireAt(TileCoord tile);

        /// <summary>Forgets every tile's frost and fire: the floor was cleared.</summary>
        void Clear();
    }

    /// <summary>The air over the tiles, as frost and fire on the floor need it: kept apart from atmos for tests.</summary>
    public interface IFloorLiquidAir
    {
        /// <summary>Kelvin, over a tile.</summary>
        float TemperatureAt(TileCoord tile);

        /// <summary>Moles of oxygen over a tile.</summary>
        float OxygenAt(TileCoord tile);

        /// <summary>Kilopascals over a tile: thin air carries little cold to the liquid.</summary>
        float PressureAt(TileCoord tile);

        /// <summary>Metres per second the air blows over a tile, x along +X and y along +Z: liquid in a wind runs on, unfrozen.</summary>
        Vector2 WindAt(TileCoord tile);

        /// <summary>A fire on the tile burnt this many litres: it takes their oxygen and gives back hot smoke.</summary>
        void Burnt(TileCoord tile, float litres);
    }

    /// <summary>
    /// Heat and the liquid on the floor, on the server, after /tg/'s wet floors and fuel pools (liquids.md). It freezes in air
    /// colder than its freezing point, less in a wind and in thin air, and thaws again, boils away in air at its boiling point, and what dries up dries faster
    /// in warm air. What burns catches from a flame or spark at its flash point, or from air hot enough to be alight, burns
    /// while there is oxygen over it, and after half a second sets the burnable liquid beside it alight. Where water or
    /// anything else that doesn't burn is half the liquid or more, it goes out.
    /// </summary>
    public sealed class FloorLiquidHeat : IFloorLiquidHeat
    {
        /// <summary>Kelvin a burning tile sets the tiles beside it alight at: as hot as a spark (/tg/'s <c>hotspot_expose(1000)</c>).</summary>
        public const float FlameKelvin = 1000f;

        /// <summary>
        /// Kelvin a damaging projectile impact exposes a floor liquid pool to (/tg/ <c>fuel_pool/bullet_act</c>; cleaning.md §2).
        /// Ignites both welding fuel (330 K) and oil (480 K) in the floor liquid simulation without calling
        /// <c>AtmosSubSystem.ServerExposeHeat</c>, keeping airborne plasma ignition separate (plasma-ignition.plan.md).
        /// </summary>
        public const float ProjectileIgniteKelvin = FlameKelvin;

        /// <summary>Maximum vertical distance (m) from a pool's floor for a surface bullet impact to ignite it.</summary>
        public const float ProjectileFloorHeightMargin = 0.35f;

        // Share of a tile's liquid that freezes, or thaws, a second for each FreezeKelvin the air is past its freezing point,
        // from LeastFreeze to MostFreeze times that: a puddle freezes in about 10 s in still air 20 K under, and in 3 s in deep
        // cold.
        private const float FreezeShare = 0.1f;
        private const float FreezeKelvin = 20f;
        private const float LeastFreeze = 0.2f;
        private const float MostFreeze = 3f;

        // Liquid in a wind runs on rather than freezing (owner, 2026-12-12: a breach pulls it out, it doesn't freeze it): it
        // freezes at full pace in wind up to CalmWind, in metres per second, and not at all from RunningWind. Air thinner than
        // ChillKpa carries less of its cold to it, and a vacuum none.
        private const float CalmWind = 0.4f;
        private const float RunningWind = 2.5f;
        private const float ChillKpa = 50f;

        // What boils loses this share of itself a second and these litres besides. What dries up loses up to WarmShare of
        // itself a second more, the warmer the air from WarmFrom to its boiling point. /tg/: a wet floor dries faster from 0
        // to 100 °C, and at once past it.
        private const float BoilShare = 0.4f;
        private const float BoilLitres = 0.1f;
        private const float WarmFrom = 303.15f;
        private const float WarmShare = 0.1f;

        // A fire needs this much oxygen over it (/tg/'s 0.5 mol for a burn), and what burns as at least this share of the
        // liquid; air this hot sets it alight on its own.
        private const float LeastOxygen = 0.5f;
        private const float LeastFuelShare = 0.5f;
        private const float CatchingAir = 573.15f;

        // Litres a burning tile burns a second, and this share of its fuel besides: a film burns for some seconds, a deep
        // pool for half a minute.
        private const float BurnLitres = 0.04f;
        private const float BurnShare = 0.06f;

        // Seconds alight before it sets the tiles beside it alight (/tg/'s ignite_others), and the litres of fuel it burns
        // at its strongest over.
        private const float SpreadAfter = 0.5f;
        private const float FullFire = 1.5f;

        private readonly FloorLiquidTiles _tiles;
        private readonly IReadOnlyList<FloorLiquidTraits> _kinds;
        private readonly IReadOnlyList<FloorLiquidPoints> _points;
        private readonly IFloorLiquidAir _air;
        private readonly Dictionary<TileCoord, float> _frozen = new();
        private readonly Dictionary<TileCoord, Fire> _fires = new();
        private readonly List<TileCoord> _order = new();
        private readonly List<TileCoord> _catching = new();

        private struct Fire
        {
            public float Alight;
            public byte Strength;
        }

        /// <param name="kinds">Each kind's traits, by its byte (<see cref="FloorLiquidKinds.Traits"/>).</param>
        /// <param name="points">Each kind's temperatures, by its byte (<see cref="FloorLiquidKinds.Points"/>).</param>
        public FloorLiquidHeat(FloorLiquidTiles tiles, IReadOnlyList<FloorLiquidTraits> kinds, IReadOnlyList<FloorLiquidPoints> points,
            IFloorLiquidAir air)
        {
            _tiles = tiles;
            _kinds = kinds;
            _points = points;
            _air = air;
            tiles.Heat = this;
        }

        /// <summary>How many tiles burn.</summary>
        public int Burning => _fires.Count;

        public bool IsBurning(TileCoord tile) => _fires.ContainsKey(tile);

        /// <summary>Every burning tile, into <paramref name="tiles"/>.</summary>
        public void CopyBurning(List<TileCoord> tiles)
        {
            tiles.Clear();
            tiles.AddRange(_fires.Keys);
        }

        public float FrozenLitres(TileCoord tile) => _frozen.TryGetValue(tile, out float litres) ? litres : 0f;

        public byte FireAt(TileCoord tile) => _fires.TryGetValue(tile, out Fire fire) ? fire.Strength : (byte)0;

        /// <summary>The share of a tile's liquid that is frozen, 0 to 1.</summary>
        public float FrozenShare(TileCoord tile)
        {
            float litres = _tiles.LitresAt(tile);
            return litres > 0f ? Mathf.Min(FrozenLitres(tile) / litres, 1f) : 0f;
        }

        public void Clear()
        {
            _frozen.Clear();
            _fires.Clear();
        }

        /// <summary>Lets <paramref name="seconds"/> of the air's heat pass over every wet tile: it freezes, thaws, boils or catches.</summary>
        public void Feel(float seconds)
        {
            _tiles.CopyCoords(_order);
            foreach (TileCoord coord in _order)
            {
                if (!_tiles.TryGetPool(coord, out FloorLiquidPool pool))
                {
                    continue;
                }

                float temperature = _air.TemperatureAt(coord);
                Freeze(coord, pool, temperature, seconds);
                Boil(coord, pool, temperature, seconds);
                if (temperature >= CatchingAir)
                {
                    Expose(coord, temperature);
                }
            }

            Forget();
        }

        /// <summary>
        /// A flame or spark this hot at a tile (atmos's <c>ServerExposeHeat</c>): what burns there catches if the flame is at
        /// its flash point and there is air to burn in. True if it caught.
        /// </summary>
        public bool Expose(TileCoord coord, float temperature)
        {
            if (_fires.ContainsKey(coord) || !_tiles.TryGetPool(coord, out FloorLiquidPool pool)
                || FuelIn(coord, pool, temperature, out float _) <= 0f || _air.OxygenAt(coord) < LeastOxygen)
            {
                return false;
            }

            _fires[coord] = new Fire { Strength = 1 };
            _frozen.Remove(coord);
            _tiles.Touch(coord);
            return true;
        }

        /// <summary>
        /// A damaging projectile striking a surface at <paramref name="impactY"/> over <paramref name="coord"/>:
        /// ignites flammable floor liquid near floor height without touching atmospheric gas ignition.
        /// </summary>
        public bool ExposeProjectileImpact(TileCoord coord, float impactY,
            float maxHeightAboveFloor = ProjectileFloorHeightMargin)
        {
            if (!_tiles.TryGetPool(coord, out FloorLiquidPool pool)
                || Mathf.Abs(impactY - pool.FloorY) > maxHeightAboveFloor)
            {
                return false;
            }

            return Expose(coord, ProjectileIgniteKelvin);
        }

        /// <summary>
        /// <paramref name="seconds"/> of every fire: it burns its fuel and the air's oxygen, and sets what burns on the floor
        /// beside it alight; or, with no fuel or air left, it goes out.
        /// </summary>
        public void Burn(float seconds)
        {
            if (_fires.Count == 0)
            {
                return;
            }

            _order.Clear();
            _order.AddRange(_fires.Keys);
            _catching.Clear();
            foreach (TileCoord coord in _order)
            {
                Fire fire = _fires[coord];
                float burnable = 0f;
                float fuel = _tiles.TryGetPool(coord, out FloorLiquidPool pool) ? FuelIn(coord, pool, float.PositiveInfinity, out burnable) : 0f;
                if (fuel <= 0f || _air.OxygenAt(coord) < LeastOxygen)
                {
                    _fires.Remove(coord);
                    _tiles.Touch(coord);
                    continue;
                }

                float burnt = Mathf.Min(fuel, (BurnLitres + BurnShare * fuel) * seconds);
                FloorLiquidMix left = pool.Mix;
                for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
                {
                    int kind = left.Kinds[slot];
                    if (kind != 0 && _points[kind].Burns)
                    {
                        left.Litres[slot] = Mathf.Max(left.Litres[slot] - left.Litres[slot] * burnt / burnable, 0f);
                    }
                }

                _tiles.Spend(coord, left);
                _air.Burnt(coord, burnt);
                fire.Alight += seconds;
                byte strength = (byte)Mathf.Clamp(Mathf.CeilToInt(fuel / FullFire * 255f), 1, 255);
                if (strength != fire.Strength)
                {
                    fire.Strength = strength;
                    _tiles.Touch(coord);
                }

                _fires[coord] = fire;
                if (fire.Alight >= SpreadAfter)
                {
                    for (int side = 0; side < 4; side++)
                    {
                        if ((pool.Open & (1 << side)) != 0)
                        {
                            _catching.Add(FloorLiquidTiles.Beside(coord, side));
                        }
                    }
                }
            }

            foreach (TileCoord next in _catching)
            {
                Expose(next, FlameKelvin);
            }
        }

        // Moves what is frozen on a tile toward what is colder than its freezing point, the faster the further the air is
        // past it, and freezing slower in a wind or thin air. A stain that has dried doesn't freeze.
        private void Freeze(TileCoord coord, in FloorLiquidPool pool, float temperature, float seconds)
        {
            float point = 0f;
            float below = 0f;
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                int kind = pool.Mix.Kinds[slot];
                float held = pool.Mix.Litres[slot];
                if (kind == 0 || held <= 0f)
                {
                    continue;
                }

                float freezes = _points[kind].Freezes;
                point += freezes * held;
                below += temperature < freezes ? held : 0f;
            }

            float wet = 1f - pool.Dryness;
            float stored = FrozenLitres(coord);
            float frozen = Mathf.Min(stored, pool.Litres * wet);
            float pace = Mathf.Clamp(Mathf.Abs(temperature - point / Mathf.Max(pool.Litres, 1e-6f)) / FreezeKelvin, LeastFreeze, MostFreeze);
            if (below * wet > frozen)
            {
                pace *= (1f - Mathf.InverseLerp(CalmWind, RunningWind, _air.WindAt(coord).magnitude))
                        * Mathf.Clamp01(_air.PressureAt(coord) / ChillKpa);
            }

            float now = Mathf.MoveTowards(frozen, below * wet, FreezeShare * pace * pool.Litres * seconds);
            if (now == stored)
            {
                return;
            }

            if (now <= 0f || _fires.ContainsKey(coord))
            {
                _frozen.Remove(coord);
            }
            else
            {
                _frozen[coord] = now;
            }

            _tiles.Touch(coord);
        }

        // Boils away what is at its boiling point, and dries what dries up faster in warm air. Ice doesn't boil.
        private void Boil(TileCoord coord, in FloorLiquidPool pool, float temperature, float seconds)
        {
            FloorLiquidMix left = pool.Mix;
            float liquid = 1f - FrozenShare(coord);
            bool isLost = false;
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                int kind = left.Kinds[slot];
                float held = left.Litres[slot];
                if (kind == 0 || held <= 0f)
                {
                    continue;
                }

                FloorLiquidPoints points = _points[kind];
                float share = temperature >= points.Boils ? BoilShare + BoilLitres / held
                    : _kinds[kind].Drying == FloorLiquidDrying.DriesUp && temperature > WarmFrom
                        ? WarmShare * Mathf.Clamp01((temperature - WarmFrom) / Mathf.Max(points.Boils - WarmFrom, 1f))
                        : 0f;
                if (share > 0f)
                {
                    left.Litres[slot] = Mathf.Max(held - held * share * liquid * seconds, 0f);
                    isLost = true;
                }
            }

            if (isLost && liquid > 0f)
            {
                _tiles.Spend(coord, left);
            }
        }

        // Litres of what catches at this heat that can burn on a tile: what is wet and not frozen of all that burns there, if
        // that is LeastFuelShare of the liquid; else none. What burns there in all is in burnable.
        private float FuelIn(TileCoord coord, in FloorLiquidPool pool, float heat, out float burnable)
        {
            burnable = 0f;
            bool catches = false;
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                int kind = pool.Mix.Kinds[slot];
                FloorLiquidPoints points = _points[kind];
                if (kind != 0 && points.Burns)
                {
                    burnable += pool.Mix.Litres[slot];
                    catches |= points.Catches <= heat;
                }
            }

            float fuel = burnable * (1f - pool.Dryness) * (1f - FrozenShare(coord));
            return catches && burnable >= pool.Litres * LeastFuelShare && fuel >= FloorLiquidTiles.DryLitres ? fuel : 0f;
        }

        // Drops what was kept of tiles that have dried or been mopped.
        private void Forget()
        {
            _order.Clear();
            foreach (TileCoord coord in _frozen.Keys)
            {
                if (_tiles.LitresAt(coord) <= 0f)
                {
                    _order.Add(coord);
                }
            }

            foreach (TileCoord coord in _order)
            {
                _frozen.Remove(coord);
            }
        }
    }
}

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

        /// <summary>Water's latent heat of vaporisation a litre: 40,650 J/mol × 55.6 mol.</summary>
        public const float WaterLatentPerLitre = 40650f * 1000f / 18f;

        public FloorLiquidPoints(float freezes, float boils, float catches, float latentPerLitre = WaterLatentPerLitre)
        {
            Freezes = freezes;
            Boils = boils;
            Catches = catches;
            LatentPerLitre = latentPerLitre;
        }

        /// <summary>In air colder than this it freezes.</summary>
        public float Freezes { get; }

        /// <summary>In air this hot it boils away.</summary>
        public float Boils { get; }

        /// <summary>Its flash point: a flame this hot sets it alight. Infinite for one that doesn't burn.</summary>
        public float Catches { get; }

        public bool Burns => !float.IsPositiveInfinity(Catches);

        /// <summary>Joules a litre takes to boil (Decision 69); 0 boils at the rate alone.</summary>
        public float LatentPerLitre { get; }
    }

    /// <summary>What heat has made of the liquid on the tiles, as <see cref="FloorLiquidTiles"/> needs it.</summary>
    public interface IFloorLiquidHeat
    {
        /// <summary>How strongly a tile burns, in 255ths; 0 when it doesn't.</summary>
        byte FireAt(TileCoord tile);

        /// <summary>Forgets every tile's fire: the floor was cleared.</summary>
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
    }

    /// <summary>
    /// Heat and the liquid on the floor, on the server, after /tg/'s wet floors and fuel pools (liquids.md). It takes the
    /// air's temperature over time (<see cref="FloorLiquidTileHeat"/>), freezes below its freezing point, less in a wind and
    /// in thin air, and thaws again, boils away at its boiling point, and what dries up dries faster warm. What burns catches from a flame or spark at its flash point, or from air hot enough to be alight, burns
    /// at its surface, low where oxygen is short, and after half a second sets the burnable liquid beside it alight. It goes out
    /// some seconds after the oxygen has, at once in thin air, and where water or anything else that doesn't burn is half the
    /// liquid or more.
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

        /// <summary>
        /// Metres a small open flame (a welder's) may be over a pool's surface and still light it: one lying on the floor or
        /// swung at it does, one held upright lights only liquid standing nearly that high.
        /// </summary>
        public const float FlameReach = 0.35f;

        public static bool FlameReaches(float flameHeight, float surfaceHeight) => flameHeight - surfaceHeight <= FlameReach;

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

        // What boils loses this share of itself a second and these litres besides, at most what the heat above its boiling
        // point turns to vapour (Decision 69). What dries up loses up to WarmShare of itself a second more, the warmer the air
        // from WarmFrom to its boiling point. /tg/: a wet floor dries faster from 0 to 100 °C, and at once past it.
        private const float BoilShare = MatterPhase.BoilShare;
        private const float BoilLitres = MatterPhase.BoilLitres;
        private const float WarmFrom = 303.15f;
        private const float WarmShare = 0.1f;

        // To catch it needs this much oxygen over it (/tg/'s 0.5 mol for a burn), and what burns as at least this share of the
        // liquid; air this hot sets it alight on its own. With less than AmpleOxygen it burns lower and slower, on what air
        // comes in, and under LeastOxygen it lasts SmoulderSeconds; in air thinner than SmoulderKpa it goes out at once.
        private const float LeastOxygen = 0.5f;
        private const float AmpleOxygen = 5f;
        private const float SmoulderSeconds = 10f;
        private const float SmoulderKpa = 10f;
        private const float LeastFuelShare = 0.5f;
        private const float CatchingAir = 573.15f;

        // Seconds alight before it sets the tiles beside it alight (/tg/'s ignite_others), and the litres of fuel under which
        // its flames sink: only at the end of a pool.
        private const float SpreadAfter = 0.5f;
        private const float FullFire = 0.3f;

        private readonly FloorLiquidTiles _tiles;
        private readonly IReadOnlyList<FloorLiquidTraits> _kinds;
        private readonly IReadOnlyList<FloorLiquidPoints> _points;
        private readonly IFloorLiquidAir _air;
        private readonly Dictionary<TileCoord, Fire> _fires = new();
        private readonly List<TileCoord> _order = new();
        private readonly List<TileCoord> _catching = new();

        private struct Fire
        {
            public float Alight;
            public float Starved;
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

        public byte FireAt(TileCoord tile) => _fires.TryGetValue(tile, out Fire fire) ? fire.Strength : (byte)0;

        /// <summary>The share of a tile's liquid that is frozen, 0 to 1.</summary>
        public float FrozenShare(TileCoord tile)
        {
            float litres = _tiles.LitresAt(tile);
            return litres > 0f ? Mathf.Min(_tiles.FrozenAt(tile) / litres, 1f) : 0f;
        }

        public void Clear()
        {
            _fires.Clear();
        }

        /// <summary>
        /// Lets <paramref name="seconds"/> of the air's heat pass over every wet tile: its liquid warms or cools toward the air
        /// (none passes over vacuum), then freezes, thaws or boils at its own temperature, and catches in air hot enough.
        /// </summary>
        public void Feel(float seconds)
        {
            _tiles.CopyCoords(_order);
            foreach (TileCoord coord in _order)
            {
                if (!_tiles.TryGetPool(coord, out FloorLiquidPool pool))
                {
                    continue;
                }

                float air = _air.TemperatureAt(coord);
                // With a ledger the tile trades heat with its air on the exchange stage instead (FloorLiquidAirLink).
                if (_tiles.Losses == null && _air.PressureAt(coord) > 0f)
                {
                    _tiles.FeelAir(coord, air, seconds);
                }

                float temperature = _tiles.KelvinAt(coord);
                Freeze(coord, pool, temperature, seconds);
                Boil(coord, pool, temperature, seconds);
                if (air >= CatchingAir)
                {
                    Expose(coord, air);
                }
            }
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
            _tiles.Freeze(coord, 0f);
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
        /// beside it alight; or, with no fuel left or too long without air, it goes out.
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
                float oxygen = _air.OxygenAt(coord);
                bool isStarved = oxygen < LeastOxygen;
                fire.Starved = isStarved ? fire.Starved + seconds : 0f;
                float air = Mathf.Clamp01(oxygen / AmpleOxygen);
                if (fuel <= 0f || fire.Starved >= SmoulderSeconds || (isStarved && _air.PressureAt(coord) < SmoulderKpa)
                    || (BurnFuel(coord, pool, burnable, fuel, seconds * air) <= 0f && !isStarved))
                {
                    _fires.Remove(coord);
                    _tiles.Touch(coord);
                    continue;
                }

                fire.Alight += seconds;
                byte strength = (byte)Mathf.Clamp(Mathf.CeilToInt(Mathf.Min(fuel / FullFire, 1f) * air * 255f), 1, 255);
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

        // Burns a tile's fuel by the recipe, with its air, through the ledger; without one, by the same rate, straight off the
        // tile. Returns the litres burnt.
        private float BurnFuel(TileCoord coord, in FloorLiquidPool pool, float burnable, float fuel, float seconds)
        {
            if (_tiles.Losses != null && _tiles.TryCellOf(coord, out int cell))
            {
                return _tiles.Losses.Burn(cell, pool.Mix, burnable, fuel, seconds);
            }

            float burnt = FuelFire.Rate.Batches(Mathf.Min(fuel, FuelFire.SurfaceLitres), 0f, seconds);
            FloorLiquidMix left = pool.Mix;
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                if (left.Kinds[slot] != 0 && _points[left.Kinds[slot]].Burns)
                {
                    left.Litres[slot] = Mathf.Max(left.Litres[slot] * (1f - burnt / burnable), 0f);
                }
            }

            _tiles.Spend(coord, left);
            return burnt;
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
            float stored = _tiles.FrozenAt(coord);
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

            _tiles.Freeze(coord, now <= 0f || _fires.ContainsKey(coord) ? 0f : now);

            _tiles.Touch(coord);
        }

        // Boils away what is above its boiling point, as far as its heat there goes, and dries what dries up faster in warm air.
        // Ice doesn't boil. With a ledger the vapour goes to the air (Decisions 68, 69); without one it is simply gone.
        private void Boil(TileCoord coord, in FloorLiquidPool pool, float temperature, float seconds)
        {
            FloorLiquidMix left = pool.Mix;
            float liquid = 1f - FrozenShare(coord);
            if (liquid <= 0f || !_tiles.TryCellOf(coord, out int cell))
            {
                return;
            }

            bool booked = _tiles.Losses != null;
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
                FloorLiquidLoss how = FloorLiquidLoss.Dries;
                float lost = 0f;
                if (temperature >= points.Boils)
                {
                    _tiles.TryGetHeat(cell, out float kelvin, out float capacity);
                    lost = Mathf.Min(held, MatterPhase.BoilMoles((BoilShare * held + BoilLitres) * liquid * seconds, kelvin, points.Boils,
                        capacity, points.LatentPerLitre));
                    how = FloorLiquidLoss.Boils;
                }
                else if (_kinds[kind].Drying == FloorLiquidDrying.DriesUp && temperature > WarmFrom)
                {
                    lost = held * WarmShare * Mathf.Clamp01((temperature - WarmFrom) / Mathf.Max(points.Boils - WarmFrom, 1f)) * liquid * seconds;
                }

                if (lost <= 0f)
                {
                    continue;
                }

                if (booked)
                {
                    _tiles.Losses.Lose(cell, (byte)kind, lost, how);
                    continue;
                }

                if (how == FloorLiquidLoss.Boils)
                {
                    _tiles.AddHeat(cell, -lost * points.LatentPerLitre);
                }

                left.Litres[slot] = Mathf.Max(held - lost, 0f);
                isLost = true;
            }

            if (isLost)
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
    }
}

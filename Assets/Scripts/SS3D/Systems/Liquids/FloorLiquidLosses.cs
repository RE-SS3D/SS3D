using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>How liquid leaves the floor other than by a move to another place (2026-12_matter-model.md Decisions 68, 69).</summary>
    public enum FloorLiquidLoss
    {
        /// <summary>It dries: its vapour to the air at its temperature, if it has a gas form; else to the structure.</summary>
        Dries,

        /// <summary>It boils: its latent heat to the structure, its vapour to the air at its boiling point.</summary>
        Boils,

        /// <summary>A floor drain takes it: to the supply account.</summary>
        Drains,

        /// <summary>It runs off the floor's edge, or the floor under it goes: to the space account.</summary>
        Spills,

        /// <summary>A wall is built over it, or it makes way for another kind (Decision 85): to the structure account.</summary>
        Buried,
    }

    /// <summary>
    /// Books what leaves the floor on the ledger. <see cref="FloorLiquidTiles"/> takes it straight off where none is set:
    /// the floor's own tests, with no ledger to book on.
    /// </summary>
    public interface IFloorLiquidLosses
    {
        /// <summary>Takes up to <paramref name="litres"/> of <paramref name="kind"/> off the tile of <paramref name="cell"/>; returns the litres that left.</summary>
        float Lose(int cell, byte kind, float litres, FloorLiquidLoss how);

        /// <summary>
        /// Burns a lit tile's fuel with its air by the fuel fire's recipe for <paramref name="seconds"/>; returns the litres burnt.
        /// </summary>
        /// <param name="mix">What lies on the tile.</param>
        /// <param name="burnable">Litres of it that burn at all: each fuel burns its share of that.</param>
        /// <param name="fuel">Litres of those wet and unfrozen, which the rate goes by.</param>
        float Burn(int cell, in FloorLiquidMix mix, float burnable, float fuel, float seconds);
    }

    /// <summary>The floor's losses through the ledger, from its tile sites (<see cref="FloorReservoirs"/>).</summary>
    public sealed class FloorLiquidLedgerLosses : IFloorLiquidLosses
    {
        private readonly MatterLedger _ledger;
        private readonly FloorReservoirs _floor;
        private readonly FloorLiquidKinds _kinds;
        private readonly System.Func<ICellAir> _air;
        private readonly System.Func<RecipeTable> _recipes;

        /// <param name="air">The air over the floor now, or null where there is none (vapour then goes to the structure).</param>
        /// <param name="recipes">The recipes now; with none nothing burns.</param>
        public FloorLiquidLedgerLosses(MatterLedger ledger, FloorReservoirs floor, FloorLiquidKinds kinds, System.Func<ICellAir> air,
            System.Func<RecipeTable> recipes = null)
        {
            _ledger = ledger;
            _floor = floor;
            _kinds = kinds;
            _air = air;
            _recipes = recipes;
        }

        public MatterLedger Ledger => _ledger;

        public float Lose(int cell, byte kind, float litres, FloorLiquidLoss how)
        {
            ReagentDefinition definition = _kinds.Reagent(kind);
            ushort reagent = FloorLiquidKinds.ReagentOf(kind);
            if (definition == null || litres <= 0f || reagent == ReagentRegistry.None)
            {
                return 0f;
            }

            float moles = definition.VolumeMlToMoles(litres * 1000f);
            var from = MatterSite.Floor(cell);
            MatterSite to = Destination(cell, definition, how);
            float moved = how switch
            {
                FloorLiquidLoss.Boils => MatterPhase.Boil(_ledger, from, to, reagent, moles, definition.BoilingPointKelvin,
                    definition.LatentHeatOfVaporisation),
                FloorLiquidLoss.Dries => MatterPhase.Dry(_ledger, from, to, reagent, moles,
                    _floor.Tiles.TryGetHeat(cell, out float kelvin, out _) ? kelvin : 0f),
                _ => _ledger.TransferNow(from, to, reagent, moles),
            };
            return moles > 0f ? litres * moved / moles : 0f;
        }

        public float Burn(int cell, in FloorLiquidMix mix, float burnable, float fuel, float seconds)
        {
            RecipeTable recipes = _recipes?.Invoke();
            if (recipes == null || burnable <= 0f || !TryGetAir(cell, out MatterSite air))
            {
                return 0f;
            }

            // The rate once for the whole pool, then split: worked out a fuel at a time, its flat part would count twice.
            float share = float.NaN;
            float burnt = 0f;
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                if (mix.Kinds[slot] == 0 || !recipes.TryGetFloorFire(FloorLiquidKinds.ReagentOf((byte)mix.Kinds[slot]), out RecipeRow fire))
                {
                    continue;
                }

                float batchLitres = fire.Ingredients[0].Millilitres * 0.001f;
                if (float.IsNaN(share))
                {
                    share = fire.Rate.Batches(Mathf.Min(fuel, FuelFire.SurfaceLitres) / batchLitres, 0f, seconds) * batchLitres / burnable;
                }

                burnt += _ledger.React(MatterSite.Floor(cell), air, fire, mix.Litres[slot] * share / batchLitres) * batchLitres;
            }

            return burnt;
        }

        private bool TryGetAir(int cell, out MatterSite site)
        {
            site = default;
            TileCoord tile = _floor.Tiles.CoordOf(cell);
            return _air?.Invoke() is ICellAir air && air.TryGetSite(new Vector3(tile.Grid.x, 0.5f, tile.Grid.y), out site);
        }

        private MatterSite Destination(int cell, ReagentDefinition definition, FloorLiquidLoss how)
        {
            if (how == FloorLiquidLoss.Drains)
            {
                return MatterSite.External(MatterAccount.Supply);
            }

            if (how == FloorLiquidLoss.Spills)
            {
                return MatterSite.External(MatterAccount.Space);
            }

            if (how == FloorLiquidLoss.Buried)
            {
                return MatterSite.External(MatterAccount.Structure);
            }

            return definition.HasGasForm && TryGetAir(cell, out MatterSite site) ? site : MatterSite.External(MatterAccount.Structure);
        }
    }
}

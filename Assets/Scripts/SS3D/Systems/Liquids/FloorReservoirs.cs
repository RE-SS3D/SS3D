using System.Collections.Generic;
using SS3D.Systems.Tile;
using SS3D.Attributes;
using SS3D.Systems.Substances;
using Unity.Mathematics;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// The floor's liquid as the exchange ledger sees it (2026-12_matter-model.md, Decisions 63 and 65): a site per tile, by
    /// atmos's cell index, in moles of a reagent at the ledger and litres of its kind inside. Marks (drips, a mop's film) and
    /// floating balls are the liquids system's own stock: moves between them and the pools are its own solver's.
    /// <para>
    /// A pour opens an inbox on its tile (<see cref="OpenInbox"/>): what the ledger puts there waits in it, so a container's
    /// whole mix lands as one pool or one mark, where it fell and at the temperature its joules give. Put with no inbox open
    /// lands at the tile's middle. A tile refuses a fifth kind (Decision 85), so it stays with whoever poured it.
    /// </para>
    /// </summary>
    [MatterReservoir]
    public sealed class FloorReservoirs : IMatterReservoirs
    {
        private readonly FloorLiquidTiles _tiles;
        private readonly FloorLiquidKinds _kinds;
        private static readonly List<TileCoord> Wet = new();
        private int _inboxCell = -1;
        private FloorLiquidMix _inbox;
        private float _inboxJoules;

        public FloorReservoirs(FloorLiquidTiles tiles, FloorLiquidKinds kinds)
        {
            _tiles = tiles;
            _kinds = kinds;
        }

        public FloorLiquidTiles Tiles => _tiles;

        /// <summary>From here until <see cref="CloseInbox"/>, what the ledger puts on <paramref name="cell"/> waits in the inbox.</summary>
        [SingleWriter("SS3D.Systems.Liquids.FloorLiquidMoves")]
        public void OpenInbox(int cell)
        {
            _inboxCell = cell;
            _inbox = default;
            _inboxJoules = 0f;
        }

        /// <summary>Closes the inbox: what came, and the kelvin its joules give it (NaN for nothing).</summary>
        [SingleWriter("SS3D.Systems.Liquids.FloorLiquidMoves")]
        public FloorLiquidMix CloseInbox(out float kelvin)
        {
            float capacity = CapacityOf(_inbox);
            kelvin = capacity > 0f ? _inboxJoules / capacity : float.NaN;
            FloorLiquidMix mix = _inbox;
            _inboxCell = -1;
            _inbox = default;
            _inboxJoules = 0f;
            return mix;
        }

        /// <inheritdoc/>
        public double Total(ushort reagent)
        {
            double total = 0d;
            _tiles.CopyCoords(Wet);
            foreach (TileCoord coord in Wet)
            {
                if (_tiles.TryCellOf(coord, out int cell) && cell != _inboxCell)
                {
                    total += Available(cell, reagent);
                }
            }

            return _inboxCell >= 0 ? total + Available(_inboxCell, reagent) : total;
        }

        public float Available(int site, ushort reagent)
        {
            if (!TryKind(reagent, out byte kind, out ReagentDefinition definition))
            {
                return 0f;
            }

            float litres = site == _inboxCell ? _inbox.LitresOf(kind) : _tiles.LitresAt(site, kind);
            return definition.VolumeMlToMoles(litres * 1000f);
        }

        public bool Accepts(int site, ushort reagent) =>
            TryKind(reagent, out byte kind, out _) && (site == _inboxCell || _tiles.HasFloorAt(site))
            && HasPlace(site, kind);

        public float Take(int site, ushort reagent, float moles)
        {
            if (!TryKind(reagent, out byte kind, out ReagentDefinition definition))
            {
                return 0f;
            }

            float litres = definition.MolesToVolumeMl(moles) * 0.001f;
            if (site != _inboxCell)
            {
                return _tiles.TakeAt(site, kind, litres);
            }

            float held = _inbox.LitresOf(kind);
            float taken = Mathf.Min(litres, held);
            float joules = held > 0f ? _inboxJoules * (taken * HeatPerLitre(kind)) / Mathf.Max(CapacityOf(_inbox), 1e-6f) : 0f;
            FloorLiquidMix left = default;
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                byte other = (byte)_inbox.Kinds[slot];
                left.TryAdd(other, other == kind ? _inbox.Litres[slot] - taken : _inbox.Litres[slot]);
            }

            _inbox = left;
            _inboxJoules -= joules;
            return joules;
        }

        public void Put(int site, ushort reagent, float moles, float joules)
        {
            if (!TryKind(reagent, out byte kind, out ReagentDefinition definition) || moles <= 0f)
            {
                return;
            }

            float litres = definition.MolesToVolumeMl(moles) * 0.001f;
            if (site == _inboxCell)
            {
                _inbox.TryAdd(kind, litres);
                _inboxJoules += joules;
                return;
            }

            float capacity = litres * HeatPerLitre(kind);
            _tiles.PourAt(site, new FloorLiquidMix(kind, litres), capacity > 0f ? joules / capacity : float.NaN);
        }

        public float HeatOf(int site, ushort reagent, float moles, float kelvin) =>
            TryKind(reagent, out byte kind, out ReagentDefinition definition)
                ? definition.MolesToVolumeMl(moles) * 0.001f * HeatPerLitre(kind) * kelvin
                : 0f;

        public bool TryGetHeat(int site, out float kelvin, out float capacity) => _tiles.TryGetHeat(site, out kelvin, out capacity);

        public void AddHeat(int site, float joules) => _tiles.AddHeat(site, joules);

        private float HeatPerLitre(byte kind) => kind < _kinds.HeatPerLitre.Count ? _kinds.HeatPerLitre[kind] : FloorLiquidTileHeat.WaterHeatPerLitre;

        private float CapacityOf(in FloorLiquidMix mix)
        {
            float capacity = 0f;
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                capacity += mix.Litres[slot] * HeatPerLitre((byte)mix.Kinds[slot]);
            }

            return capacity;
        }

        // Whether a kind has a place on a tile beside what waits in its inbox; a trace there gives its up.
        private bool HasPlace(int site, byte kind)
        {
            FloorLiquidMix waiting = site == _inboxCell ? _inbox : default;
            FloorLiquidMix there = _tiles.MixAt(_tiles.CoordOf(site));
            there.Kinds = math.select(there.Kinds, int4.zero, there.Litres < FloorLiquidMix.Trace);
            return there.Holds(kind) || waiting.Holds(kind) || there.KindsWith(waiting) < FloorLiquidMix.Slots;
        }

        private bool TryKind(ushort reagent, out byte kind, out ReagentDefinition definition)
        {
            definition = null;
            return _kinds.TryGetKind(reagent, out kind) && (definition = _kinds.Reagent(kind)) != null;
        }
    }
}

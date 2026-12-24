#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// The liquids that can lie on a floor: every reagent, each by the byte that stands for it in a tile's mix, which is its
    /// <see cref="ReagentRegistry"/> index plus 1 (0 is no kind). A tile keeps four kinds packed in one uint, so this stays a
    /// byte while the registry holds fewer than 255 reagents (2026-12_matter-model.md Decision 23). Server and clients carry
    /// the same registry, checked by its hash when they connect.
    /// </summary>
    public sealed class FloorLiquidKinds
    {
        private static readonly FloorLiquidTraits Untuned = new();

        private static FloorLiquidKinds Built;
        private static ReagentRegistry BuiltFrom;

        private readonly List<ReagentDefinition> _reagents = new() { null };
        private readonly List<FloorLiquidTraits> _traits = new() { Untuned };
        private readonly List<FloorLiquidPoints> _points = new() { FloorLiquidPoints.Water };
        private readonly List<float> _heatPerLitre = new() { FloorLiquidTileHeat.WaterHeatPerLitre };
        private readonly List<bool> _liquid = new() { false };
        private readonly Dictionary<string, byte> _byId = new(StringComparer.Ordinal);

        public FloorLiquidKinds(IReadOnlyList<ReagentDefinition> reagents)
        {
            if (reagents.Count >= byte.MaxValue)
            {
                Debug.LogError($"The registry holds {reagents.Count} reagents; a floor kind byte reaches the first {byte.MaxValue - 1}.");
            }

            for (int i = 0; i < reagents.Count && i < byte.MaxValue - 1; i++)
            {
                ReagentDefinition reagent = reagents[i];
                _reagents.Add(reagent);
                _traits.Add(reagent != null ? reagent.Floor : Untuned);
                _points.Add(reagent != null
                    ? new FloorLiquidPoints(reagent.FreezingPointKelvin, reagent.BoilingPointKelvin, reagent.FlashPointKelvin,
                        reagent.LatentHeatOfVaporisation * reagent.VolumeMlToMoles(1000f))
                    : FloorLiquidPoints.Water);
                float heat = reagent != null ? reagent.VolumeMlToMoles(1000f) * reagent.LiquidHeatCapacity : 0f;
                _heatPerLitre.Add(heat > 0f ? heat : FloorLiquidTileHeat.WaterHeatPerLitre);
                bool liquid = reagent != null && reagent.IsLiquidAtRoomTemperature;
                _liquid.Add(liquid);
                if (liquid)
                {
                    _byId[reagent.Id] = (byte)(i + 1);
                }
            }
        }

        /// <summary>The station's, or null before its systems are up.</summary>
        public static FloorLiquidKinds Current
        {
            get
            {
                if (!SubSystems.TryGet(out SubstancesSubSystem substances) || substances.Registry == null)
                {
                    return null;
                }

                if (Built == null || BuiltFrom != substances.Registry)
                {
                    BuiltFrom = substances.Registry;
                    Built = new FloorLiquidKinds(BuiltFrom.Definitions);
                }

                return Built;
            }
        }

        /// <summary>Each kind's traits, by its byte; 0 is no kind.</summary>
        public IReadOnlyList<FloorLiquidTraits> Traits => _traits;

        /// <summary>Each kind's freezing, boiling and flash points, by its byte (<see cref="FloorLiquidHeat"/>).</summary>
        public IReadOnlyList<FloorLiquidPoints> Points => _points;

        /// <summary>J/K a litre of each kind holds as liquid, by its byte (<see cref="FloorLiquidTileHeat"/>).</summary>
        public IReadOnlyList<float> HeatPerLitre => _heatPerLitre;

        public IReadOnlyCollection<string> Ids => _byId.Keys;

        public ReagentDefinition Reagent(int kind) => kind > 0 && kind < _reagents.Count ? _reagents[kind] : null;

        public FloorLiquidTraits TraitsOf(int kind) => kind > 0 && kind < _traits.Count ? _traits[kind] : Untuned;

        /// <summary>The kind a reagent is. False for one that isn't known, or that is a gas in a room's air.</summary>
        public bool TryGetKind(string reagentId, out byte kind)
        {
            kind = 0;
            return !string.IsNullOrEmpty(reagentId) && _byId.TryGetValue(reagentId, out kind);
        }

        /// <summary>The kind a reagent index is. False for one past the registry, or that is a gas in a room's air.</summary>
        public bool TryGetKind(ushort reagent, out byte kind)
        {
            int at = reagent + 1;
            kind = at < _liquid.Count && _liquid[at] ? (byte)at : (byte)0;
            return kind != 0;
        }

        /// <summary>The registry index of a kind, or <see cref="ReagentRegistry.None"/> for no kind.</summary>
        public static ushort ReagentOf(byte kind) => kind == 0 ? ReagentRegistry.None : (ushort)(kind - 1);

        /// <summary>What a container's contents look like on a floor: their litres, without the gases. A picture, not matter.</summary>
        public FloorLiquidMix MixOf(IReadOnlyList<MixtureEntry> contents)
        {
            FloorLiquidMix mix = default;
            foreach (MixtureEntry entry in contents)
            {
                if (TryGetKind(entry.Reagent, out byte kind))
                {
                    mix.Blend(kind, entry.VolumeMl * 0.001f);
                }
            }

            return mix;
        }

        /// <summary>The kind there is most of in a container, 0 for none.</summary>
        public static int MainOf(SubstanceContainer container) => container != null && Current != null ? Current.MixOf(container.Entries).Main : 0;

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            Built = null;
            BuiltFrom = null;
            return 0;
        }
    }
}

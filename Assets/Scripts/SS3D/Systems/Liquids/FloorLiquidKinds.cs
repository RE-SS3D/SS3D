using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// The liquids that can lie on a floor: every reagent, each by the byte that stands for it in a tile's mix, which is its
    /// place in the <see cref="ReagentRegistry"/> counted from 1. Server and clients carry the same registry.
    /// </summary>
    public sealed class FloorLiquidKinds
    {
        private static readonly FloorLiquidTraits Untuned = new();

        private static FloorLiquidKinds Built;
        private static ReagentRegistry BuiltFrom;

        private readonly List<ReagentDefinition> _reagents = new() { null };
        private readonly List<FloorLiquidTraits> _traits = new() { Untuned };
        private readonly List<FloorLiquidPoints> _points = new() { FloorLiquidPoints.Water };
        private readonly Dictionary<string, byte> _byId = new(StringComparer.Ordinal);

        public FloorLiquidKinds(IReadOnlyList<ReagentDefinition> reagents)
        {
            for (int i = 0; i < reagents.Count && i < byte.MaxValue; i++)
            {
                ReagentDefinition reagent = reagents[i];
                _reagents.Add(reagent);
                _traits.Add(reagent != null ? reagent.Floor : Untuned);
                _points.Add(reagent != null
                    ? new FloorLiquidPoints(reagent.FreezingPointKelvin, reagent.BoilingPointKelvin, reagent.FlashPointKelvin)
                    : FloorLiquidPoints.Water);
                if (reagent != null && reagent.IsLiquidAtRoomTemperature)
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

        public IReadOnlyCollection<string> Ids => _byId.Keys;

        public ReagentDefinition Reagent(int kind) => kind > 0 && kind < _reagents.Count ? _reagents[kind] : null;

        public FloorLiquidTraits TraitsOf(int kind) => kind > 0 && kind < _traits.Count ? _traits[kind] : Untuned;

        /// <summary>The kind a reagent is. False for one that isn't known, or that is a gas in a room's air.</summary>
        public bool TryGetKind(string reagentId, out byte kind)
        {
            kind = 0;
            return !string.IsNullOrEmpty(reagentId) && _byId.TryGetValue(reagentId, out kind);
        }

        /// <summary>What a container's contents make on a floor: their litres, without the gases.</summary>
        public FloorLiquidMix MixOf(IReadOnlyList<MixtureEntry> contents)
        {
            FloorLiquidMix mix = default;
            foreach (MixtureEntry entry in contents)
            {
                if (TryGetKind(entry.ReagentId, out byte kind))
                {
                    mix.Add(kind, entry.VolumeMl * 0.001f);
                }
            }

            return mix;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Built = null;
            BuiltFrom = null;
        }
    }
}

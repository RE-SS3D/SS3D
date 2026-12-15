using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// Every substance in the game (2026-12_matter-model.md). At runtime and on the network a reagent is its
    /// <c>ushort</c> index here, its place in <see cref="Definitions"/>; string ids are for authoring and saves. The reagents
    /// with a gas form also get a gas index, their place among <see cref="Gases"/>, which atmos's arrays use. Server and
    /// clients check <see cref="ContentHash"/> when they connect, so both read an index the same way.
    /// </summary>
    [CreateAssetMenu(menuName = "SS3D/Substances/Reagent Registry")]
    public sealed class ReagentRegistry : ScriptableObject
    {
        /// <summary>The index of no reagent.</summary>
        public const ushort None = ushort.MaxValue;

        /// <summary>The most gases atmos carries (<see cref="Atmospherics.AtmosConstants.MaxGasTypes"/>).</summary>
        public const int MaxGases = 64;

        [SerializeField] private ReagentDefinition[] _definitions = Array.Empty<ReagentDefinition>();
        [SerializeField] private RecipeDefinition[] _recipes = Array.Empty<RecipeDefinition>();
        [SerializeField] private IncompatiblePair[] _incompatiblePairs = Array.Empty<IncompatiblePair>();

        private Built _built;

        [Serializable]
        public struct IncompatiblePair
        {
            public string ReagentIdA;
            public string ReagentIdB;
            public HazardKind Hazard;
        }

        /// <summary>Everything worked out from the assets at once, so a half-built registry is never seen.</summary>
        private sealed class Built
        {
            public readonly Dictionary<string, ushort> ByIdIndex = new(StringComparer.Ordinal);
            public readonly Dictionary<ReagentDefinition, int> GasIndexOf = new();
            public readonly List<ReagentDefinition> Gases = new();
            public readonly List<ushort> GasReagents = new();
            public uint Hash;
        }

        /// <summary>Every reagent, by its index. An entry may be null where an asset is missing.</summary>
        public IReadOnlyList<ReagentDefinition> Definitions
        {
            get
            {
                Initialize();
                return _definitions;
            }
        }

        public int Count => _definitions?.Length ?? 0;

        public IReadOnlyList<RecipeDefinition> Recipes
        {
            get
            {
                Initialize();
                return _recipes;
            }
        }

        public IReadOnlyList<IncompatiblePair> IncompatiblePairs
        {
            get
            {
                Initialize();
                return _incompatiblePairs;
            }
        }

        /// <summary>The reagents with a gas form, by gas index.</summary>
        public IReadOnlyList<ReagentDefinition> Gases
        {
            get
            {
                Initialize();
                return _built.Gases;
            }
        }

        /// <summary>
        /// A hash of every reagent's id and place, and which are gases: two registries with the same hash read every reagent
        /// and gas index alike. Stable across platforms and runs.
        /// </summary>
        public uint ContentHash
        {
            get
            {
                Initialize();
                return _built.Hash;
            }
        }

        public void Initialize()
        {
            if (_built != null)
            {
                return;
            }

            var built = new Built();
            uint hash = FnvOffset;
            int count = _definitions?.Length ?? 0;
            if (count >= None)
            {
                Debug.LogError($"{name} holds {count} reagents; a ushort index allows {None - 1}.");
                count = None - 1;
            }

            for (int i = 0; i < count; i++)
            {
                ReagentDefinition definition = _definitions[i];
                hash = Mix(hash, definition != null ? definition.Id : string.Empty);
                if (definition == null || string.IsNullOrEmpty(definition.Id))
                {
                    continue;
                }

                if (!built.ByIdIndex.TryAdd(definition.Id, (ushort)i))
                {
                    Debug.LogError($"{name}: reagent id '{definition.Id}' is listed twice; index {i} is never used.");
                    continue;
                }

                if (!definition.HasGasForm)
                {
                    continue;
                }

                if (built.Gases.Count >= MaxGases)
                {
                    Debug.LogError($"{name}: {definition.Id} would be gas {built.Gases.Count}; atmos carries {MaxGases}.");
                    continue;
                }

                hash = Mix(hash, built.Gases.Count);
                built.GasIndexOf[definition] = built.Gases.Count;
                built.Gases.Add(definition);
                built.GasReagents.Add((ushort)i);
            }

            built.Hash = hash;
            _built = built;
        }

        public bool TryGet(string reagentId, out ReagentDefinition definition)
        {
            if (TryGetIndex(reagentId, out ushort index))
            {
                definition = _definitions[index];
                return true;
            }

            definition = null;
            return false;
        }

        public ReagentDefinition Get(string reagentId)
        {
            return TryGet(reagentId, out ReagentDefinition definition) ? definition : null;
        }

        public bool TryGet(ushort index, out ReagentDefinition definition)
        {
            definition = index < Count ? _definitions[index] : null;
            return definition != null;
        }

        public ReagentDefinition Get(ushort index) => index < Count ? _definitions[index] : null;

        public bool TryGetIndex(string reagentId, out ushort index)
        {
            Initialize();
            index = None;
            return !string.IsNullOrEmpty(reagentId) && _built.ByIdIndex.TryGetValue(reagentId, out index);
        }

        /// <summary>The reagent's index, or <see cref="None"/> for an id that isn't here.</summary>
        public ushort IndexOf(string reagentId) => TryGetIndex(reagentId, out ushort index) ? index : None;

        /// <summary>The id a save keeps for an index; null for none.</summary>
        public string IdOf(ushort index) => Get(index)?.Id;

        /// <summary>The reagent's place among <see cref="Gases"/>; false for one without a gas form, or not here.</summary>
        public bool TryGetGasIndex(ReagentDefinition definition, out int gasIndex)
        {
            Initialize();
            gasIndex = -1;
            return definition != null && _built.GasIndexOf.TryGetValue(definition, out gasIndex);
        }

        /// <summary>The gas index of the reagent with that id, or -1.</summary>
        public int GasIndexOf(string reagentId) => TryGetGasIndex(Get(reagentId), out int gasIndex) ? gasIndex : -1;

        /// <summary>The reagent index of a gas index, or <see cref="None"/>.</summary>
        public ushort ReagentOfGas(int gasIndex)
        {
            Initialize();
            return gasIndex >= 0 && gasIndex < _built.GasReagents.Count ? _built.GasReagents[gasIndex] : None;
        }

        /// <summary>The gas at a gas index, or null.</summary>
        public ReagentDefinition GetGas(int gasIndex)
        {
            Initialize();
            return gasIndex >= 0 && gasIndex < _built.Gases.Count ? _built.Gases[gasIndex] : null;
        }

        private void OnValidate() => _built = null;

        private void OnEnable() => _built = null;

        private const uint FnvOffset = 2166136261;
        private const uint FnvPrime = 16777619;

        private static uint Mix(uint hash, string text)
        {
            foreach (char c in text)
            {
                hash = (hash ^ c) * FnvPrime;
            }

            // A separator, so "ab"+"c" and "a"+"bc" differ.
            return (hash ^ 0xFFFF) * FnvPrime;
        }

        private static uint Mix(uint hash, int value)
        {
            for (int shift = 0; shift < 32; shift += 8)
            {
                hash = (hash ^ (uint)((value >> shift) & 0xFF)) * FnvPrime;
            }

            return hash;
        }
    }
}

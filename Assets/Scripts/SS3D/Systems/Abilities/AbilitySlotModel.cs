using System;
using System.Collections.Generic;

namespace SS3D.Systems.Abilities
{
    /// <summary>
    /// The ability bar's slots (<c>main-hud.md</c> §8a), no UI: one slot per granted ability in the order granted
    /// (fixed; no dragging), at most <see cref="MaxSlots"/>, slot <c>n</c> on key <i>Ability n+1</i>. The bar is
    /// hidden while it has no slot. A slot is available, active (its panel open or its switch on) or locked.
    /// </summary>
    public sealed class AbilitySlotModel
    {
        /// <summary>Keys Ability 1–9.</summary>
        public const int MaxSlots = 9;

        private readonly List<IAbilitySource> _sources = new();

        /// <summary>Raised when a slot is added or removed, or one turns active or locked.</summary>
        public event Action Changed;

        public int Count => _sources.Count;

        /// <summary>The bar shows only while something grants an ability (§1 rule 3).</summary>
        public bool IsVisible => _sources.Count > 0;

        public IReadOnlyList<IAbilitySource> Sources => _sources;

        /// <summary>
        /// The Abilities map's default keys, as printed: digits, but J for slot 1 and none for slots 2 and 3, since 1 and 3
        /// turn the camera (alternative camera controls; owner, 2026-12-09) and 2 changes the intent (owner, 2026-12-12).
        /// </summary>
        private static readonly string[] DefaultKeyLabels = { "J", "", "", "4", "5", "6", "7", "8", "9" };

        /// <summary>The key printed on a slot before the player rebinds it: "J" for slot 0.</summary>
        public static string DefaultKeyLabel(int slot) => slot is >= 0 and < MaxSlots ? DefaultKeyLabels[slot] : string.Empty;

        /// <summary>Adds <paramref name="source"/> after the others. False when it is null, already there or the bar is full.</summary>
        public bool Add(IAbilitySource source)
        {
            if (source == null || _sources.Contains(source) || _sources.Count >= MaxSlots)
                return false;

            _sources.Add(source);
            source.StateChanged += RaiseChanged;
            RaiseChanged();
            return true;
        }

        /// <summary>Removes <paramref name="source"/>; the slots after it move up one.</summary>
        public bool Remove(IAbilitySource source)
        {
            if (source == null || !_sources.Remove(source))
                return false;

            source.StateChanged -= RaiseChanged;
            RaiseChanged();
            return true;
        }

        public void Clear()
        {
            if (_sources.Count == 0)
                return;

            foreach (IAbilitySource source in _sources)
                source.StateChanged -= RaiseChanged;

            _sources.Clear();
            RaiseChanged();
        }

        /// <summary>The source in <paramref name="slot"/> (0-based), or null when the slot is empty.</summary>
        public IAbilitySource SourceAt(int slot) => slot >= 0 && slot < _sources.Count ? _sources[slot] : null;

        public bool IsActive(int slot) => SourceAt(slot) is { IsActive: true };

        /// <summary>Uses the ability in <paramref name="slot"/>; false when the slot is empty.</summary>
        public bool TryActivate(int slot)
        {
            IAbilitySource source = SourceAt(slot);
            if (source == null)
                return false;

            source.Activate();
            return true;
        }

        private void RaiseChanged() => Changed?.Invoke();
    }
}

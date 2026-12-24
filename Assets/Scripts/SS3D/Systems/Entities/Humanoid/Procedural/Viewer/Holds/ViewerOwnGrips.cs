using System;
using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The grips of its own an item has besides the carry grip, one per hold in <see cref="Holds"/>, as they are edited and as the
    /// poses asset has them saved. Each is the right hand's; null is none, and the item is held by the grip it falls back to
    /// (<see cref="FallbackOf"/>). A new hold with a grip of its own is added here and in <see cref="HeldItemPoseLibrary"/>.
    /// </summary>
    internal sealed class ViewerOwnGrips
    {
        private static readonly ViewerHoldContext[] OwnHolds = { ViewerHoldContext.Throw, ViewerHoldContext.ThrowUnder, ViewerHoldContext.Point };

        private readonly ItemGrip?[] _grips = new ItemGrip?[OwnHolds.Length];
        private readonly ItemGrip?[] _saved = new ItemGrip?[OwnHolds.Length];

        /// <summary>The holds an item can have a grip of its own in.</summary>
        internal static IReadOnlyList<ViewerHoldContext> Holds => OwnHolds;

        /// <summary>Some grip was set, changed or cleared since the poses asset was read.</summary>
        internal bool AnyDirty => !Same(_grips, _saved);

        /// <summary>The grip set for a hold; null when it has none, or is not a hold with one.</summary>
        internal ItemGrip? this[ViewerHoldContext hold]
        {
            get => Has(hold) ? _grips[SlotOf(hold)] : null;
            set => _grips[SlotOf(hold)] = value;
        }

        /// <summary>The hold can have a grip of its own (the carry grip is the prefab's, a combat stance's are its pose's).</summary>
        internal static bool Has(ViewerHoldContext hold) => Array.IndexOf(OwnHolds, hold) >= 0;

        /// <summary>The hold whose grip is used where <paramref name="hold"/> has none: a throw from below takes the one from above.</summary>
        internal static ViewerHoldContext FallbackOf(ViewerHoldContext hold) =>
            hold == ViewerHoldContext.ThrowUnder ? ViewerHoldContext.Throw : ViewerHoldContext.Carry;

        /// <summary>The key <see cref="HeldItemPoseLibrary"/> keeps a hold's grip under.</summary>
        internal static HeldItemSituation SituationOf(ViewerHoldContext hold) =>
            ViewerHoldModes.SituationOf(hold) ?? throw new ArgumentOutOfRangeException(nameof(hold), hold, "This hold has no situation.");

        /// <summary>The grip as the poses asset has it saved, or null when it has none.</summary>
        internal ItemGrip? SavedOf(ViewerHoldContext hold) => _saved[SlotOf(hold)];

        /// <summary>The grip was set, changed or cleared since the poses asset was read.</summary>
        internal bool Dirty(ViewerHoldContext hold) => !Same(_grips[SlotOf(hold)], _saved[SlotOf(hold)]);

        /// <summary>Reads the item's grips from the poses asset: what is edited and what is saved.</summary>
        internal void Load(HeldItemPoseLibrary library, GameObject item)
        {
            for (int slot = 0; slot < OwnHolds.Length; slot++)
            {
                _saved[slot] = library != null && library.TryGetGrip(item, SituationOf(OwnHolds[slot]), out HandGrip grip)
                    ? new ItemGrip(grip.Position, grip.RotationQuaternion)
                    : null;
                _grips[slot] = _saved[slot];
            }
        }

        /// <summary>Writes the grips that changed into the poses asset; one that was cleared goes from it.</summary>
        internal void WriteChanged(HeldItemPoseLibrary library, GameObject item)
        {
            foreach (ViewerHoldContext hold in OwnHolds)
            {
                if (!Dirty(hold))
                {
                    continue;
                }

                if (this[hold] is { } grip)
                {
                    library.SetGrip(item, SituationOf(hold), new HandGrip { Position = grip.Position, Rotation = grip.Rotation.eulerAngles });
                }
                else
                {
                    library.RemoveGrip(item, SituationOf(hold));
                }
            }
        }

        /// <summary>A copy of the grips as edited, for <see cref="Restore"/> and <see cref="Take"/>.</summary>
        internal ItemGrip?[] Copy() => (ItemGrip?[])_grips.Clone();

        /// <summary>Puts a copy back.</summary>
        internal void Restore(ItemGrip?[] copy) => Array.Copy(copy, _grips, _grips.Length);

        /// <summary>Takes one hold's grip (or that it has none) from a copy.</summary>
        internal void Take(ViewerHoldContext hold, ItemGrip?[] copy) => _grips[SlotOf(hold)] = copy[SlotOf(hold)];

        /// <summary>The two copies have the same grips.</summary>
        internal static bool Same(ItemGrip?[] a, ItemGrip?[] b)
        {
            for (int slot = 0; slot < OwnHolds.Length; slot++)
            {
                if (!Same(a[slot], b[slot]))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool Same(ItemGrip? a, ItemGrip? b) => a.HasValue == b.HasValue && (!a.HasValue || a.Value.Same(b.Value));

        private static int SlotOf(ViewerHoldContext hold)
        {
            int slot = Array.IndexOf(OwnHolds, hold);
            return slot >= 0 ? slot : throw new ArgumentOutOfRangeException(nameof(hold), hold, "This hold has no grip of its own.");
        }
    }
}

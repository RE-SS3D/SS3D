using System.Runtime.CompilerServices;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// On each peer, which items have just come out of hidden storage, so the hand showing one can grow it in (an item that
    /// was visible, off the floor or from the other hand, does not). Hidden containers note their items; a move can reach a
    /// client as the new container's add first or the old one's remove first, and both leave the note in place.
    /// </summary>
    public static class ItemStorageHistory
    {
        /// <summary>A move's two callbacks arrive within this, seconds.</summary>
        private const float SameMoveSeconds = 0.5f;

        private sealed class Note
        {
            public bool Stored;
            public Pose Before;
            public float StoredAt = float.NegativeInfinity;
            public float LeftAt = float.NegativeInfinity;
            public float ShrinkSeconds;
            public float ShrinkAskedAt = float.NegativeInfinity;
        }

        /// <summary>A shrink waiting longer than this for its item is stale, seconds.</summary>
        private const float ShrinkWaitSeconds = 2f;

        private static readonly ConditionalWeakTable<Item, Note> Notes = new();

        /// <summary>A hidden container took the item in.</summary>
        public static void Stored(Item item)
        {
            Note note = Notes.GetOrCreateValue(item);
            note.Stored = true;
            note.StoredAt = Time.time;
            note.Before = new Pose(item.transform.position, item.transform.rotation);
        }

        /// <summary>Where the item was when a hidden container took it in just now, before it was moved inside.</summary>
        public static bool TryGetPlaceBefore(Item item, out Pose before)
        {
            bool known = Notes.TryGetValue(item, out Note note) && Time.time - note.StoredAt < SameMoveSeconds;
            before = known ? note.Before : Pose.identity;
            return known;
        }

        /// <summary>The item is in plain view where it is stored, so taking it is no different from picking it up.</summary>
        public static void Forget(Item item)
        {
            if (Notes.TryGetValue(item, out Note note))
            {
                note.Stored = false;
                note.LeftAt = float.NegativeInfinity;
            }
        }

        /// <summary>A hidden container let the item go, to wherever it goes next.</summary>
        public static void LeftStorage(Item item)
        {
            Note note = Notes.GetOrCreateValue(item);
            note.Stored = false;
            note.LeftAt = Time.time;
        }

        /// <summary>
        /// The item is being put away before this peer shows it in a hand: once it arrives, it goes
        /// <paramref name="contactSeconds"/> later.
        /// </summary>
        public static void ShrinkOnArrival(Item item, float contactSeconds)
        {
            if (item == null)
            {
                return;
            }

            Note note = Notes.GetOrCreateValue(item);
            note.ShrinkSeconds = contactSeconds;
            note.ShrinkAskedAt = Time.time;
        }

        public static void ForgetShrink(Item item)
        {
            if (item != null && Notes.TryGetValue(item, out Note note))
            {
                note.ShrinkAskedAt = float.NegativeInfinity;
            }
        }

        /// <summary>The shrink waiting for the item arriving in a hand now, if any; it counts once.</summary>
        public static bool TakeShrink(Item item, out float contactSeconds)
        {
            contactSeconds = 0f;
            if (!Notes.TryGetValue(item, out Note note) || Time.time - note.ShrinkAskedAt > ShrinkWaitSeconds)
            {
                return false;
            }

            contactSeconds = note.ShrinkSeconds;
            note.ShrinkAskedAt = float.NegativeInfinity;
            return true;
        }

        /// <summary>Whether the item arriving in a hand now came out of storage; it counts once.</summary>
        public static bool TakeCameFromStorage(Item item)
        {
            if (!Notes.TryGetValue(item, out Note note))
            {
                return false;
            }

            bool came = note.Stored || Time.time - note.LeftAt < SameMoveSeconds;
            note.Stored = false;
            note.LeftAt = float.NegativeInfinity;
            return came;
        }
    }
}

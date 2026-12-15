using System.Collections.Generic;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Items that fell out of a locker where they lay shrunk (<see cref="LockerPile"/>): each stays that small until it is
    /// through the opening, then grows back. One that a container takes meanwhile is its own size at once
    /// (<see cref="Item.Freeze"/>).
    /// </summary>
    public sealed class LockerRegrowth
    {
        private const float HoldSeconds = 0.3f;
        private const float GrowSeconds = 0.2f;

        private struct Entry
        {
            public Item Item;
            public Vector3 Rest;
            public float Scale;
            public float Since;
        }

        private readonly List<Entry> _entries = new();

        public bool IsBusy => _entries.Count > 0;

        /// <summary>The item is leaving the heap at <paramref name="scale"/> of its size.</summary>
        public void Add(Item item, float scale)
        {
            if (scale < 0.99f)
            {
                _entries.Add(new Entry { Item = item, Scale = scale, Since = Time.time });
            }
        }

        public void Advance()
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                Entry entry = _entries[i];
                // A hand or a container has it: those place it at its own size. Its parent doesn't say so, for the server
                // hangs a loose item from the map.
                if (entry.Item == null || entry.Item.AppliedHolder != null)
                {
                    _entries.RemoveAt(i);
                    continue;
                }

                if (entry.Rest == Vector3.zero)
                {
                    entry.Rest = entry.Item.transform.localScale;
                    _entries[i] = entry;
                }

                float grown = Mathf.Clamp01((Time.time - entry.Since - HoldSeconds) / GrowSeconds);
                entry.Item.transform.localScale = entry.Rest * Mathf.Lerp(entry.Scale, 1f, grown);
                if (grown >= 1f)
                {
                    _entries.RemoveAt(i);
                }
            }
        }

        /// <summary>The locker is going: everything is its own size at once.</summary>
        public void Finish()
        {
            foreach (Entry entry in _entries)
            {
                if (entry.Item != null && entry.Item.AppliedHolder == null)
                {
                    entry.Item.ApplyRestScale();
                }
            }

            _entries.Clear();
        }
    }
}

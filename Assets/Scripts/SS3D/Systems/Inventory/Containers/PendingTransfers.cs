using System.Collections.Generic;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Owner: inventory transfers asked for whose hand has not got there yet. The HUD marks their slots at once, and the next
    /// click counts them as done (the item is leaving the hand, or arriving in it), which the server makes true by finishing
    /// the waiting one first. An entry ends when the item reaches its target or after a while without it.
    /// </summary>
    public sealed class PendingTransfers
    {
        /// <summary>How long past contact a transfer may take to arrive before it counts as refused, seconds.</summary>
        private const float GraceSeconds = 0.5f;

        private sealed class Entry
        {
            /// <summary>The item has been seen away from the target, so being there again means it arrived.</summary>
            private bool _left;

            public Entry(Item item, AttachedContainer from, AttachedContainer to, float until)
            {
                Item = item;
                From = from;
                To = to;
                Until = until;
                _left = item.AppliedHolder != to;
            }

            public Item Item { get; }
            public AttachedContainer From { get; }
            public AttachedContainer To { get; }
            private float Until { get; }

            /// <summary>
            /// Still waiting: on this peer the item has not arrived at its target, and there is still time. A move back to
            /// where the item still is (put back before it got to the hand) waits for it to leave first.
            /// </summary>
            public bool Open(float now)
            {
                if (Item == null || now >= Until)
                {
                    return false;
                }

                if (Item.AppliedHolder != To)
                {
                    _left = true;
                    return true;
                }

                return !_left;
            }
        }

        private readonly List<Entry> _entries = new();

        /// <summary>Whether any move is still on its way.</summary>
        public bool Any
        {
            get
            {
                Prune();
                return _entries.Count > 0;
            }
        }

        public void Add(Item item, AttachedContainer from, AttachedContainer to, float contactSeconds)
        {
            Prune();
            _entries.Add(new Entry(item, from, to, Time.time + contactSeconds + GraceSeconds));
        }

        /// <summary>Where the item is headed, or null when nothing waits for it.</summary>
        public AttachedContainer Destination(Item item)
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                if (_entries[i].Item == item && _entries[i].Open(Time.time))
                {
                    return _entries[i].To;
                }
            }

            return null;
        }

        /// <summary>The item's move is on its way: its slot shows it, and it takes no second move to the same place.</summary>
        public bool IsPending(Item item)
        {
            foreach (Entry entry in _entries)
            {
                if (entry.Item == item && entry.Open(Time.time))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>What <paramref name="container"/> will hold once the waiting moves land, given what it holds now.</summary>
        public Item After(AttachedContainer container, Item now)
        {
            foreach (Entry entry in _entries)
            {
                if (!entry.Open(Time.time))
                {
                    continue;
                }

                if (entry.To == container)
                {
                    now = entry.Item;
                }
                else if (entry.From == container && entry.Item == now)
                {
                    now = null;
                }
            }

            return now;
        }

        /// <summary>The server refused or cancelled the item's moves.</summary>
        public void Cancel(Item item) => _entries.RemoveAll(entry => entry.Item == item);

        private void Prune() => _entries.RemoveAll(entry => !entry.Open(Time.time));
    }
}

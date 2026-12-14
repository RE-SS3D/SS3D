using System;
using System.Collections.Generic;

namespace SS3D.UI.StoragePanel
{
    /// <summary>
    /// Open panels in the order they were opened, so Escape closes the last one first (<see cref="StoragePanelEscapeCloser"/>).
    /// Opening one again moves it to the end. Pure, for tests.
    /// </summary>
    public sealed class LastOpenedFirst<T>
        where T : class
    {
        private readonly List<T> _order = new();

        /// <summary>How many are listed; some may have closed since the last <see cref="Prune"/>.</summary>
        public int Count => _order.Count;

        /// <summary><paramref name="item"/> was opened: it goes last.</summary>
        public void Opened(T item)
        {
            _order.Remove(item);
            _order.Add(item);
        }

        /// <summary>Drops every item that <paramref name="isOpen"/> says has closed.</summary>
        public void Prune(Predicate<T> isOpen) => _order.RemoveAll(item => !isOpen(item));

        /// <summary>Takes the last-opened item still open off the list, dropping closed ones on the way; false when none is.</summary>
        public bool TryTakeLast(Predicate<T> isOpen, out T item)
        {
            for (int i = _order.Count - 1; i >= 0; i--)
            {
                item = _order[i];
                _order.RemoveAt(i);
                if (isOpen(item))
                {
                    return true;
                }
            }

            item = null;
            return false;
        }

        /// <summary>Forgets every item.</summary>
        public void Clear() => _order.Clear();
    }
}

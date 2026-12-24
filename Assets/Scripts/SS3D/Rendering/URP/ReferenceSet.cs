using System.Collections.Generic;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// Objects by identity, each once, that can be walked by index: adding, removing and asking cost the same however many there
    /// are, where a <see cref="List{T}"/> of thousands compares its way through all of them, with a call into the engine for each
    /// Unity object. Removing one moves the last into its place, so the order is not kept.
    /// </summary>
    public sealed class ReferenceSet<T>
        where T : class
    {
        private readonly List<T> _items = new();
        private readonly Dictionary<T, int> _places = new(ReferenceComparer<T>.Instance);

        public int Count => _items.Count;

        public T this[int index] => _items[index];

        /// <summary>False when it is already in.</summary>
        public bool Add(T item)
        {
            if (!_places.TryAdd(item, _items.Count))
                return false;

            _items.Add(item);
            return true;
        }

        /// <summary>False when it wasn't in.</summary>
        public bool Remove(T item)
        {
            if (!_places.Remove(item, out int place))
                return false;

            int last = _items.Count - 1;
            if (place != last)
            {
                _items[place] = _items[last];
                _places[_items[place]] = place;
            }

            _items.RemoveAt(last);
            return true;
        }

        public void Clear()
        {
            _items.Clear();
            _places.Clear();
        }
    }
}

using System.Collections;
using System.Collections.Generic;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Something kept for each tile of a map (TECH_DEBT §1.39): what a static registry of tiles is made of. A key is a
    /// <see cref="TileCoord"/>, so the same cell of two maps is two entries. Code that has only a world position finds the
    /// tile with <see cref="TileCoord.At"/>; something kept for each block of tiles goes by the block's first tile
    /// (<see cref="TileCoord.BlockOf"/>). A static one declares its lifetime (<c>[RoundScoped]</c>) and its type resets it.
    /// Analyzer rule SS3D0017 keeps static dictionaries keyed by a bare cell out.
    /// </summary>
    public sealed class CellMap<T> : IEnumerable<KeyValuePair<TileCoord, T>>
    {
        private readonly Dictionary<TileCoord, T> _entries = new();

        public int Count => _entries.Count;

        public Dictionary<TileCoord, T>.KeyCollection Keys => _entries.Keys;

        public Dictionary<TileCoord, T>.ValueCollection Values => _entries.Values;

        public T this[TileCoord tile]
        {
            get => _entries[tile];
            set => _entries[tile] = value;
        }

        public bool TryGetValue(TileCoord tile, out T value) => _entries.TryGetValue(tile, out value);

        public bool ContainsKey(TileCoord tile) => _entries.ContainsKey(tile);

        public bool Remove(TileCoord tile) => _entries.Remove(tile);

        public bool Remove(TileCoord tile, out T value) => _entries.Remove(tile, out value);

        /// <summary>Empties every map's tiles and returns how many entries there were, as a <c>[SessionReset]</c> reports.</summary>
        public int Clear()
        {
            int count = _entries.Count;
            _entries.Clear();
            return count;
        }

        public Dictionary<TileCoord, T>.Enumerator GetEnumerator() => _entries.GetEnumerator();

        IEnumerator<KeyValuePair<TileCoord, T>> IEnumerable<KeyValuePair<TileCoord, T>>.GetEnumerator() => _entries.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => _entries.GetEnumerator();
    }
}

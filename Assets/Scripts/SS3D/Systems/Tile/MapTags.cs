using System;
using System.Collections.Generic;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Free-form tags on a map (<see cref="TileMap.Tags"/>), such as <see cref="ExperimentalWallRules.MapTag"/>. Saved in
    /// the station template's <c>map-info</c> chunk. They belong to the map's content: <see cref="TileMap.Clear"/> drops
    /// them, so every template load starts untagged and the chunk (restored after the tiles) sets them again. A new map
    /// gets the dual-grid walls' tag at once (<see cref="ExperimentalWallRules.UseDualGrid"/>).
    /// The server's map holds them; <see cref="TileSubSystem"/> syncs them into each client's map so the build preview
    /// agrees. Kept lower case, trimmed and without repeats.
    /// </summary>
    public sealed class MapTags
    {
        private const char Separator = ',';

        private readonly List<string> _tags = new();

        /// <summary>After the tags change.</summary>
        public event Action Changed;

        public IReadOnlyList<string> All => _tags;

        /// <summary>The tags in one string, as <see cref="TileSubSystem"/> syncs them.</summary>
        public string Joined => string.Join(Separator, _tags);

        public bool Has(string tag) => _tags.Contains(tag);

        public void Set(IEnumerable<string> tags)
        {
            List<string> next = new();
            if (tags != null)
            {
                foreach (string tag in tags)
                {
                    string clean = tag?.Trim().ToLowerInvariant();
                    if (!string.IsNullOrEmpty(clean) && clean.IndexOf(Separator) < 0 && !next.Contains(clean))
                        next.Add(clean);
                }
            }

            if (next.Count == _tags.Count && next.TrueForAll(_tags.Contains))
                return;

            _tags.Clear();
            _tags.AddRange(next);
            Changed?.Invoke();
        }

        /// <summary>Sets the tags from <see cref="Joined"/>.</summary>
        public void SetJoined(string joined) =>
            Set(string.IsNullOrEmpty(joined) ? Array.Empty<string>() : joined.Split(Separator));

        public void Clear() => Set(Array.Empty<string>());
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>Which bot is heading for which tile, so two don't go for the same one (bots.md §3).</summary>
    public sealed class BotClaims
    {
        private readonly Dictionary<Vector2Int, int> _owners = new();

        public bool IsTaken(Vector2Int tile, int bot) => _owners.TryGetValue(tile, out int owner) && owner != bot;

        public void Take(Vector2Int tile, int bot) => _owners[tile] = bot;

        public void Release(Vector2Int tile, int bot)
        {
            if (_owners.TryGetValue(tile, out int owner) && owner == bot)
            {
                _owners.Remove(tile);
            }
        }
    }
}

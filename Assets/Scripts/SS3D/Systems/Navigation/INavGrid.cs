using UnityEngine;

namespace SS3D.Systems.Navigation
{
    /// <summary>The tiles a search may use. The live one reads the tile map; tests use a synthetic one.</summary>
    public interface INavGrid
    {
        /// <summary>Called once before each search, so a grid can drop what it remembered from the last one.</summary>
        void BeginSearch();

        bool IsPassable(Vector2Int cell);

        /// <summary>
        /// What crossing a passable tile costs on top of the step: 0 for an open one, more for one the mover must break
        /// first (a closed door or a window, when the grid lets it break through).
        /// </summary>
        float BreakCost(Vector2Int cell);

        /// <summary>
        /// Whether something stands between two passable tiles that share a side (a glass pane), whichever of the two it
        /// belongs to.
        /// </summary>
        bool IsSealedBetween(Vector2Int cell, Vector2Int beside) => false;
    }
}

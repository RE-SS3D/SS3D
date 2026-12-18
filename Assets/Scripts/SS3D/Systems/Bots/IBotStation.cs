using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>What a Cleanbot's brain asks of the station. <see cref="BotMind"/> answers from the map and its liquids.</summary>
    public interface IBotStation
    {
        /// <summary>Fills <paramref name="found"/> with the mess tiles the bot can see from <paramref name="from"/>, nearest first.</summary>
        void FindMess(Vector2Int from, List<Vector2Int> found);

        bool HasMess(Vector2Int tile);

        /// <summary>The bot stands on the middle of <paramref name="tile"/>, not just somewhere on it.</summary>
        bool IsCentred(Vector2Int tile);

        /// <summary>The bot's own tile or one of the eight around it, with no wall, window or shut door between.</summary>
        bool InReach(Vector2Int from, Vector2Int tile);

        /// <summary>Where to stand to clean <paramref name="mess"/>, and whether there is a short enough way there.</summary>
        BotRoute RouteTo(Vector2Int from, Vector2Int mess, out Vector2Int stand);

        /// <summary>A tile to patrol to from <paramref name="from"/>, with a way there.</summary>
        BotRoute PatrolPoint(Vector2Int from, out Vector2Int goal);

        /// <summary>The bot couldn't get to the last patrol point.</summary>
        void PatrolBlocked();

        void Clean(Vector2Int tile);
    }
}

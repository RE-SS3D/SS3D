#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using System.Linq;
using Coimbra;
using SS3D.Attributes;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Client: the balls of liquid placed in the map editor (<see cref="FloatingLiquids"/>), one object each. Everyone sees
    /// those that still float; those that have spilled are shown faint, and only to who has the Liquids tab open.
    /// </summary>
    internal static class FloatingLiquidView
    {
        private static readonly Dictionary<Vector2Int, FloatingLiquidSnapshot> Known = new();
        private static readonly Dictionary<Vector2Int, FloatingLiquidBall> Balls = new();

        private static bool ShowsSpilled;

        public static int Count => Balls.Count;

        /// <summary>What is in the ball over a tile, spilled or not. False if there is none.</summary>
        public static bool TryGetAt(Vector2Int tile, out FloorLiquidMix mix) => TryGetAt(tile, out mix, out _);

        /// <summary>As <see cref="TryGetAt(Vector2Int, out FloorLiquidMix)"/>, and whether it has fallen on the floor already.</summary>
        public static bool TryGetAt(Vector2Int tile, out FloorLiquidMix mix, out bool isSpilled)
        {
            bool isThere = Known.TryGetValue(tile, out FloatingLiquidSnapshot known);
            mix = known.Ball.GetMix();
            isSpilled = known.IsSpilled;
            return isThere;
        }

        public static void Sync(FloatingLiquidSnapshot[] changes)
        {
            if (changes == null)
            {
                return;
            }

            foreach (FloatingLiquidSnapshot change in changes)
            {
                if (change.Ball.Litres > 0f)
                {
                    Known[change.Ball.Tile] = change;
                }
                else
                {
                    Known.Remove(change.Ball.Tile);
                }

                Show(change.Ball.Tile);
            }
        }

        /// <summary>The round runs: what floats falls on the floor, and the server's pools take over.</summary>
        public static void Drop()
        {
            foreach (Vector2Int tile in Known.Keys.ToArray())
            {
                FloatingLiquidSnapshot known = Known[tile];
                if (known.IsSpilled)
                {
                    continue;
                }

                if (Balls.Remove(tile, out FloatingLiquidBall ball) && ball != null)
                {
                    ball.Fall();
                }

                known.IsSpilled = true;
                Known[tile] = known;
                Show(tile);
            }
        }

        /// <summary>Whether to show the ones that have spilled, which are still part of the map.</summary>
        public static void ShowSpilled(bool isShown)
        {
            if (ShowsSpilled == isShown)
            {
                return;
            }

            ShowsSpilled = isShown;
            foreach (Vector2Int tile in Known.Keys)
            {
                Show(tile);
            }
        }

        public static void Clear()
        {
            foreach (FloatingLiquidBall ball in Balls.Values)
            {
                if (ball != null)
                {
                    ball.gameObject.Dispose(true);
                }
            }

            ResetStatics();
        }

        /// <summary>A round's floors go with its station; the next station's sync draws them again.</summary>
        [SessionReset(StateScope.Round, ResetExpect.Clears, Reason = "client-local blobs of the station's floating liquid")]
        private static int ClearRound()
        {
            int found = Balls.Count;
            Clear();
            return found;
        }

        private static void Show(Vector2Int tile)
        {
            if (!FloorLiquidView.IsSupported || !UnityEngine.Application.isPlaying)
            {
                return;
            }

            Balls.TryGetValue(tile, out FloatingLiquidBall ball);
            if (!Known.TryGetValue(tile, out FloatingLiquidSnapshot known) || (known.IsSpilled && !ShowsSpilled))
            {
                Balls.Remove(tile);
                if (ball != null)
                {
                    ball.Vanish();
                }

                return;
            }

            if (ball == null)
            {
                ball = FloatingLiquidBall.Create(tile);
                if (ball == null)
                {
                    return;
                }

                Balls[tile] = ball;
            }

            ball.Fill(known.Ball.GetMix(), known.Ball.FloorY, known.IsSpilled);
        }

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            Known.Clear();
            Balls.Clear();
            ShowsSpilled = false;
            return 0;
        }
    }
}

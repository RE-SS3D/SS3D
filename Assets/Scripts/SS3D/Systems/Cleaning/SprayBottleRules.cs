using System;
using System.Collections.Generic;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>How a puff gets from one tile to the one beside it (<see cref="SprayBottleRules.Tiles"/>).</summary>
    public enum SprayStep
    {
        /// <summary>It goes over it, and on.</summary>
        Open = 0,

        /// <summary>It comes down on it and goes no further: a shut door.</summary>
        Last = 1,

        /// <summary>A wall or the like fills it.</summary>
        Shut = 2,
    }

    /// <summary>A spray bottle's numbers (cleaning.md §3), /tg/'s <c>spray.dm</c> where it has one.</summary>
    public static class SprayBottleRules
    {
        /// <summary>Tiles a spray of cleaner carries: /tg/'s <c>spray_range</c> for space cleaner.</summary>
        public const int SprayRange = 5;

        /// <summary>Tiles a stream carries: /tg/'s <c>stream_range</c>.</summary>
        public const int StreamRange = 1;

        /// <summary>Seconds between two squeezes.</summary>
        public const float Cooldown = 0.8f;

        /// <summary>Millilitres a click at a water or fuel tank fills it by, whatever it sprays at: /tg/'s <c>try_spray</c>.</summary>
        public const float TankFillMl = 50f;

        /// <summary>How long a squeeze lets drops out for, seconds.</summary>
        public const float JetSeconds = 0.12f;

        /// <summary>Millilitres of lube on a tile that make it slick, and of water that wet it: /tg/'s least <c>reac_volume</c> for each.</summary>
        public const float LubeFilmMl = 1f;
        public const float WaterFilmMl = 5f;

        /// <summary>At least this share of space cleaner in the bottle and what it sprays cleans.</summary>
        public const float CleanShare = 0.5f;

        /// <summary>
        /// The tiles a puff from <paramref name="from"/> (x and z) toward <paramref name="aim"/> crosses, in order, not counting
        /// the one it leaves: as many as <paramref name="range"/>, and none past the aimed one. Aimed at its own tile, that one.
        /// Where the straight way is shut (<paramref name="step"/>; none is, without it) it goes by the open tile beside it that
        /// is nearest the aim, so a wall it runs along, or one that is aimed at, doesn't cut it short. None if it can't leave.
        /// </summary>
        public static void Tiles(Vector2 from, Vector2 aim, int range, List<Vector2Int> into, Func<Vector2Int, Vector2Int, SprayStep> step = null)
        {
            into.Clear();
            Vector2Int start = TileOf(from);
            Vector2Int end = TileOf(aim);
            int away = Mathf.Max(Mathf.Abs(end.x - start.x), Mathf.Abs(end.y - start.y));
            if (away == 0)
            {
                into.Add(start);
                return;
            }

            Vector2Int here = start;
            for (int i = 1; here != end && into.Count < range; i++)
            {
                Vector2Int next = TileOf(Vector2.LerpUnclamped(start, end, (float)i / away));
                SprayStep how = step?.Invoke(here, next) ?? SprayStep.Open;
                if (how == SprayStep.Shut)
                {
                    if (!TryGoRound(here, next, end, aim, step, out next, out how))
                    {
                        return;
                    }

                    // On from there, straight at the aim again.
                    start = next;
                    away = Mathf.Max(Mathf.Abs(end.x - start.x), Mathf.Abs(end.y - start.y));
                    i = 0;
                }

                into.Add(next);
                here = next;
                if (how == SprayStep.Last)
                {
                    return;
                }
            }
        }

        // The open tile beside here that is nearest the aimed tile, and nearer than here is; of two as near, the nearer the aim.
        private static bool TryGoRound(Vector2Int here, Vector2Int shut, Vector2Int end, Vector2 aim, Func<Vector2Int, Vector2Int, SprayStep> step,
            out Vector2Int way, out SprayStep how)
        {
            way = here;
            how = SprayStep.Shut;
            float nearest = (end - here).sqrMagnitude;
            for (int x = -1; x <= 1; x++)
            {
                for (int y = -1; y <= 1; y++)
                {
                    Vector2Int tile = here + new Vector2Int(x, y);
                    float left = (end - tile).sqrMagnitude;
                    bool nearer = left < nearest || (way != here && Mathf.Approximately(left, nearest)
                        && (aim - tile).sqrMagnitude < (aim - way).sqrMagnitude);
                    if (tile == here || tile == shut || !nearer)
                    {
                        continue;
                    }

                    SprayStep to = step(here, tile);
                    if (to != SprayStep.Shut)
                    {
                        (way, how, nearest) = (tile, to, left);
                    }
                }
            }

            return how != SprayStep.Shut;
        }

        /// <summary>
        /// Seconds after the squeeze that its drops come down on <paramref name="tile"/>, and clean it: a little later the further
        /// it is, so the puff lands on all of them in one sweep, not one after another as /tg/'s travels.
        /// </summary>
        public static float LandsAfter(Vector2 nozzle, Vector2Int tile) => 0.36f + (0.05f * Vector2.Distance(nozzle, tile));

        /// <summary>
        /// Whether <paramref name="millilitres"/> of a liquid that slips as <paramref name="slip"/> cover a tile, as a mop's film
        /// does. Less of it, or a liquid that doesn't slip, lies as drops.
        /// </summary>
        public static bool Covers(FloorLiquidSlip slip, float millilitres) => slip switch
        {
            FloorLiquidSlip.None => false,
            FloorLiquidSlip.Water => millilitres >= WaterFilmMl,
            _ => millilitres >= LubeFilmMl,
        };

        internal static Vector2Int TileOf(Vector2 point) => new(Mathf.RoundToInt(point.x), Mathf.RoundToInt(point.y));
    }
}

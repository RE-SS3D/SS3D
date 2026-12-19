using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>What finishing a wrench on a pipe does (atmospherics.md §8).</summary>
    public enum PipeWrenchOutcome : byte
    {
        /// <summary>The pipe comes out quietly.</summary>
        Loose,

        /// <summary>The pipe comes out and the gas throws whoever held the wrench.</summary>
        Thrown,

        /// <summary>The line was past its rating: the pipe bursts where it is and throws whoever held the wrench.</summary>
        Burst,
    }

    /// <summary>Why a pipe item can't be fitted where it lies, or a pipe taken out where it is.</summary>
    public enum PipeFitProblem : byte
    {
        None,
        NoPlating,
        InWall,
        FloorInTheWay,
        LayerTaken,
    }

    /// <summary>
    /// The rules of wrenching pipes out and in (pipe-wrenching plan, atmospherics.md §8): /tg/'s <c>wrench_act</c> and
    /// <c>unsafe_pressure_release</c>, with a 2 s fit and a throw capped so a pump's pressure doesn't cross the station.
    /// </summary>
    public static class PipeWrenchRules
    {
        /// <summary>Both taking a pipe out and fitting one. /tg/ takes 2 s out and fits at once; decision 8.</summary>
        public const float Seconds = 2f;

        /// <summary>Above the room by more than this, the line throws you. /tg/ and SS14: 2 atm.</summary>
        public const float SafeKpa = 202.65f;

        /// <summary>The line pressure above the room at which the throw stops growing: a pump's outlet.</summary>
        public const float ThrowCapKpa = 4500f;

        /// <summary>Planar launch speed just past <see cref="SafeKpa"/>, in m/s.</summary>
        public const float SlowestThrow = 3f;

        /// <summary>Planar launch speed at <see cref="ThrowCapKpa"/> and above, in m/s.</summary>
        public const float FastestThrow = 9f;

        /// <summary>Whether starting on a line this far above the room warns the player.</summary>
        public static bool Warns(float lineKpa, float roomKpa) => lineKpa - roomKpa > SafeKpa;

        /// <summary>What finishing does. A torn pipe can't burst again, so past its rating it only throws.</summary>
        public static PipeWrenchOutcome Outcome(float lineKpa, float roomKpa, bool torn)
        {
            if (!torn && PipeStress.IsOver(lineKpa))
                return PipeWrenchOutcome.Burst;

            return Warns(lineKpa, roomKpa) ? PipeWrenchOutcome.Thrown : PipeWrenchOutcome.Loose;
        }

        /// <summary>How fast the gas throws you, from how far the line is above the room; 0 when it doesn't.</summary>
        public static float ThrowSpeed(float lineKpa, float roomKpa)
        {
            float over = lineKpa - roomKpa;
            if (over <= SafeKpa)
                return 0f;

            return Mathf.Lerp(SlowestThrow, FastestThrow, Mathf.InverseLerp(SafeKpa, ThrowCapKpa, over));
        }

        /// <summary>
        /// Whether a pipe on <paramref name="underfloor"/> line can go in, or come out, on a cell with this turf: never in a
        /// wall or a door (decision 9), and never with a floor tile over an underfloor line.
        /// </summary>
        /// <param name="turf">The turf's kind, or null for bare plating.</param>
        public static PipeFitProblem CellProblem(TileObjectGenericType? turf, bool underfloor)
        {
            if (turf is TileObjectGenericType.Wall or TileObjectGenericType.Door)
                return PipeFitProblem.InWall;

            return underfloor && turf == TileObjectGenericType.Floor ? PipeFitProblem.FloorInTheWay : PipeFitProblem.None;
        }

        /// <summary>Everything that stops a pipe item going in on a cell, most basic first.</summary>
        public static PipeFitProblem FitProblem(bool hasPlating, TileObjectGenericType? turf, bool underfloor, bool layerTaken)
        {
            if (!hasPlating)
                return PipeFitProblem.NoPlating;

            PipeFitProblem cell = CellProblem(turf, underfloor);
            if (cell != PipeFitProblem.None)
                return cell;

            return layerTaken ? PipeFitProblem.LayerTaken : PipeFitProblem.None;
        }
    }
}

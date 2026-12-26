#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Tile;
using Unity.Collections;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// Wind is what the simulation's edge flows do to whatever stands in them, in metres per second:
    /// their air speed times <see cref="AirSpeedGain"/>. The simulation owns the field per tile;
    /// everything here turns it into something continuous in space and time.
    /// </summary>
    public static class AtmosWind
    {
        /// <summary>
        /// Server-wide debug switch (the <c>wind</c> console command). When true, wind pushes and knocks
        /// down no humanoid and moves no loose item. The gas sim, streaks and audio are unchanged, and items
        /// in space still drift to rest.
        /// </summary>
        public static bool BodiesIgnoreWind { get; set; }

        /// <summary>Run speed. Below this, wind adds to movement and can be fought.</summary>
        public const float KnockdownSpeed = 5f;

        /// <summary>
        /// Wind must stay at <see cref="KnockdownSpeed"/> this long to floor a body, so a door's first
        /// gust staggers rather than floors (playtest 2026-12-06: no counterplay to a breach). Four 5 Hz samples.
        /// </summary>
        public const float KnockdownExposureSeconds = 0.6f;

        /// <summary>After a knockdown, a body that is back on its feet can't be floored again for this long.</summary>
        public const float GetUpGraceSeconds = 3f;

        /// <summary>
        /// A body already down stays down only in wind this strong. Below it, it gets up on its timer and can
        /// walk or crawl clear; the mid-room tug of a breach (about 1 m/s) used to hold it down until the room emptied.
        /// </summary>
        public const float HoldDownSpeed = 3f;

        /// <summary>
        /// Share of the tug that moves a standing body: feet grip the deck. It rises to the full wind between
        /// <see cref="HoldDownSpeed"/> and <see cref="KnockdownSpeed"/> (<see cref="UprightPush"/>), so walking into
        /// the mid-room tug makes headway, a run gets clear two tiles out, and beside a hole is irresistible (design §2).
        /// </summary>
        public const float UprightShare = 0.5f;

        /// <summary>
        /// Felt wind per metre per second of air. A room's drain time fixes how much air leaves, so
        /// true air speed is too low to feel past the hole: 0.3 m/s mid-room in a 10x10 breach. This
        /// is the one place that gap is bridged, and it scales distance from a breach, not drain time.
        /// </summary>
        public const float AirSpeedGain = 3f;

        /// <summary>Bodies ignore wind slower than this.</summary>
        public const float MinSpeed = 0.3f;

        public const float MaxAcceleration = 35f;

        /// <summary>
        /// <see cref="DragRate"/> and <see cref="MaxAcceleration"/> for a body lying or floating: a person
        /// is heavy and catches less air than a loose item, so it creeps instead of sliding at the wind's speed.
        /// </summary>
        public const float BodyDragRate = 2f;

        public const float BodyMaxAcceleration = 12f;
        public const float MaxSpeed = 7f;

        /// <summary>
        /// Thinner cells count as this dense, so speed fades with the gas instead of blowing up as
        /// moles approach zero. About <see cref="AtmosFluxConstants.MinSimulationPressure"/> at room heat.
        /// </summary>
        public const float MinDensityMoles = 5f;

        /// <summary>
        /// Moles in a tile of station air. Thin gas races out of a hole just as fast but barely pushes:
        /// force goes with density × speed², so felt speed scales with the root of density below this.
        /// </summary>
        private const float StationCellMoles = AtmosConstants.StationOxygenMoles + AtmosConstants.StationNitrogenMoles;

        /// <summary>How quickly a body's felt wind follows the 5 Hz field, per second.</summary>
        public const float ResponseRate = 8f;

        /// <summary>How hard wind drags a loose item toward wind speed, per second.</summary>
        public const float DragRate = 6f;

        /// <summary>A body stops feeling the last update after this long, covering a dropped tick.</summary>
        public const float HoldSeconds = AtmosConstants.TickInterval * 2.5f;

        /// <summary>The velocity felt wind adds to a standing body: <see cref="UprightShare"/> of a tug, all of a gale.</summary>
        public static Vector3 UprightPush(Vector3 wind) =>
            wind * Mathf.Lerp(UprightShare, 1f, Mathf.InverseLerp(HoldDownSpeed, KnockdownSpeed, wind.magnitude));

        /// <summary>
        /// Share of its walk a body walking into the wind keeps, however hard it blows. Explosive decompression still takes
        /// whoever stands, turns or goes with it; someone who sees it coming and leans in makes slow headway: a run about
        /// 1 m/s through a doorway's full blast from a vacuum (owner, 2026-12-14).
        /// </summary>
        public const float BracedHeadwayShare = 0.25f;

        /// <summary>How squarely into the wind a walk must point to brace: within 60°.</summary>
        public const float BraceCosine = 0.5f;

        /// <summary>Under this walk speed (m/s) a body isn't walking, so it isn't braced.</summary>
        public const float MinBraceSpeed = 0.2f;

        /// <summary>The body walks squarely into <paramref name="wind"/>: it leans in, and the wind doesn't floor it.</summary>
        public static bool IsBraced(Vector3 wind, Vector3 walk)
        {
            wind.y = 0f;
            walk.y = 0f;
            return walk.sqrMagnitude >= MinBraceSpeed * MinBraceSpeed && wind.sqrMagnitude > 1e-6f
                && Vector3.Dot(walk.normalized, -wind.normalized) >= BraceCosine;
        }

        /// <summary>
        /// <paramref name="push"/> on a body walking at <paramref name="walk"/>: the part of it against the walk is held to all
        /// but <see cref="BracedHeadwayShare"/> of the walk's speed, so a walk into any wind keeps a share of its headway. The
        /// rest of the push is unchanged. It has no cut-off angle: a wind turning past one would jerk the body back on one peer
        /// only (mppm:wind-door, 2026-12-14).
        /// </summary>
        public static Vector3 BracedPush(Vector3 push, Vector3 walk)
        {
            walk.y = 0f;
            float speed = walk.magnitude;
            if (speed < MinBraceSpeed)
            {
                return push;
            }

            Vector3 along = walk / speed;
            float against = -Vector3.Dot(push, along);
            float cap = speed * (1f - BracedHeadwayShare);
            return against <= cap ? push : push + along * (against - cap);
        }

        public static Vector3 Sample(AtmosSimulation simulation, TileCoord coord) =>
            simulation.TryGetCellIndex(coord, out int index) ? SampleCell(simulation, index) : Vector3.zero;

        /// <summary>
        /// Wind at a world position, blended across the nearest tile centres. Tiles only blend through
        /// open edges, so wind never leaks through a wall or round a sealed corner. Vacuum tiles count
        /// as still air, so wind fades out across the breach instead of stopping at a tile edge.
        /// </summary>
        public static Vector3 SampleAt(AtmosSimulation simulation, Vector3 world) => SampleAt(simulation, MapPoint.Under(world));

        /// <summary>The same for a place on a map: the wind there, in the world.</summary>
        public static Vector3 SampleAt(AtmosSimulation simulation, MapPoint at)
        {
            if (!simulation.TryGetCellIndex(at.Tile, out int index)) return Vector3.zero;
            if (simulation.CellMeta[index].State == AtmosCellState.Blocked) return Vector3.zero;

            float offsetX = at.Position.x - at.Tile.Grid.x;
            float offsetZ = at.Position.z - at.Tile.Grid.y;
            int directionX = offsetX >= 0f ? 1 : 3;
            int directionZ = offsetZ >= 0f ? 0 : 2;
            float weightX = Mathf.Abs(offsetX);
            float weightZ = Mathf.Abs(offsetZ);

            int neighbourX = OpenNeighbour(simulation, index, directionX);
            int neighbourZ = OpenNeighbour(simulation, index, directionZ);
            int diagonal = neighbourX >= 0 ? OpenNeighbour(simulation, neighbourX, directionZ) : -1;
            if (diagonal < 0 && neighbourZ >= 0) diagonal = OpenNeighbour(simulation, neighbourZ, directionX);

            Vector3 wind = Vector3.zero;
            float total = 0f;
            Blend(simulation, index, (1f - weightX) * (1f - weightZ), ref wind, ref total);
            Blend(simulation, neighbourX, weightX * (1f - weightZ), ref wind, ref total);
            Blend(simulation, neighbourZ, (1f - weightX) * weightZ, ref wind, ref total);
            Blend(simulation, diagonal, weightX * weightZ, ref wind, ref total);
            return total > 0f ? at.ToWorld(wind / total) : Vector3.zero;
        }

        public static Vector3 Direction(int index) => index switch
        {
            0 => Vector3.forward, 1 => Vector3.right,
            2 => Vector3.back, _ => Vector3.left,
        };

        /// <summary>Frame-rate independent step of a body's felt wind toward the field.</summary>
        public static Vector3 Follow(Vector3 current, Vector3 target, float seconds) =>
            Vector3.Lerp(current, target, 1f - Mathf.Exp(-ResponseRate * seconds));

        /// <summary>
        /// Planar drag on a loose body. Wind only ever pushes: a body already outrunning the air keeps
        /// its speed, so someone blown out of a breach coasts into vacuum instead of being braked.
        /// </summary>
        public static Vector3 DragAcceleration(Vector3 wind, Vector3 bodyVelocity) =>
            Drag(wind, bodyVelocity, DragRate, MaxAcceleration);

        /// <summary><see cref="DragAcceleration"/> on a person: ragdoll bones and a floating body's coast.</summary>
        public static Vector3 BodyDragAcceleration(Vector3 wind, Vector3 bodyVelocity) =>
            Drag(wind, bodyVelocity, BodyDragRate, BodyMaxAcceleration);

        /// <summary>
        /// <see cref="DragAcceleration"/> for a loose object: the same push moves a 1 kg item at full
        /// rate, and lighter or heavier ones in proportion.
        /// </summary>
        public static Vector3 LooseBodyAcceleration(Vector3 wind, Vector3 bodyVelocity, float mass) =>
            Vector3.ClampMagnitude(DragAcceleration(wind, bodyVelocity) / mass, MaxAcceleration);

        /// <summary>
        /// Wind at a tile centre: the mean flow through opposite edges, per mole held here, scaled by
        /// <see cref="AirSpeedGain"/>.
        /// </summary>
        public static Vector3 SampleCell(AtmosSimulation simulation, int index) =>
            SampleCell(simulation.CellMeta, simulation.EdgeFlow, simulation.Neighbours, simulation.MolesRead, simulation.GasTypeCount, index);

        /// <summary>As <see cref="SampleCell(AtmosSimulation, int)"/>, over the simulation's arrays, for a Burst job.</summary>
        public static Vector3 SampleCell(NativeArray<AtmosCellMeta>.ReadOnly cells, NativeArray<AtmosEdgeFlow>.ReadOnly flows,
            NativeArray<AtmosNeighbours>.ReadOnly links, NativeArray<float>.ReadOnly molesRead, int gasTypes, int index)
        {
            AtmosCellState state = cells[index].State;
            if (state == AtmosCellState.Blocked || state == AtmosCellState.Vacuum)
                return Vector3.zero;

            AtmosEdgeFlow own = flows[index];
            AtmosNeighbours neighbours = links[index];
            int south = neighbours.Get(2);
            int west = neighbours.Get(3);
            float north = own.North + (south >= 0 ? flows[south].North : 0f);
            float east = own.East + (west >= 0 ? flows[west].East : 0f);

            float moles = 0f;
            int first = index * AtmosConstants.MaxGasTypes;
            for (int gas = 0; gas < gasTypes; gas++)
                moles += molesRead[first + gas];

            float density = Mathf.Max(moles, MinDensityMoles);
            float push = Mathf.Sqrt(Mathf.Min(moles / StationCellMoles, 1f));
            return Vector3.ClampMagnitude(new Vector3(east, 0f, north) * (0.5f * AirSpeedGain * push / density), MaxSpeed);
        }

        private static Vector3 Drag(Vector3 wind, Vector3 bodyVelocity, float rate, float maxAcceleration)
        {
            float speed = wind.magnitude;
            if (speed <= 0f) return Vector3.zero;
            Vector3 direction = wind / speed;
            float shortfall = speed - Vector3.Dot(bodyVelocity, direction);
            return direction * Mathf.Min(Mathf.Max(0f, shortfall) * rate, maxAcceleration);
        }

        private static int OpenNeighbour(AtmosSimulation simulation, int index, int direction)
        {
            int neighbour = simulation.Neighbours[index].Get(direction);
            if (neighbour < 0) return -1;
            return simulation.CellMeta[neighbour].State == AtmosCellState.Blocked ? -1 : neighbour;
        }

        private static void Blend(AtmosSimulation simulation, int index, float weight, ref Vector3 wind, ref float total)
        {
            if (index < 0) return;
            wind += SampleCell(simulation, index) * weight;
            total += weight;
        }
    }
}

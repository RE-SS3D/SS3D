using SS3D.Rendering.URP;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Tile;
using System;
using Unity.Collections;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Visualization
{
    /// <summary>
    /// Encodes raw sim cell state into the byte/Color32 formats the GPU atlas (and its network
    /// patches) use. Shared by <see cref="AtmosGpuUploader"/> (host atlas) and
    /// <see cref="AtmosChunkPatchBuilder"/> (per-chunk network patches) so both agree on the mask
    /// and composition encoding.
    /// </summary>
    public static class AtmosCellVisualEncoding
    {
        /// <summary>What an atlas knows about a tile.</summary>
        public enum CellRead
        {
            /// <summary>No data. A pure client only holds chunks that changed since it joined.</summary>
            Unknown,

            /// <summary>A wall or closed door, which holds no gas of its own.</summary>
            Blocked,

            /// <summary>A real reading, which is 0 kPa in vacuum.</summary>
            Open,
        }

        public const int CompositionGasChannels = 4;

        /// <summary>Moles of water vapour a step of the vapour byte holds: 0.1 mol, so a byte reads up to 25.5 mol.</summary>
        public const float VapourMolesPerStep = 0.1f;

        /// <summary>
        /// Moles of vapour from which a cell shows haze (Decision 74), and the least byte that can: 0.25 mol rounds to 2 (0.2),
        /// so the fullscreen passes run from there.
        /// </summary>
        public const float VapourHazeMoles = 0.25f;

        public const byte VapourHazeByte = 2;

        /// <summary>Moles of tobacco smoke a step of the smoke byte holds: a tenth of vapour's, since a little of it shows.</summary>
        public const float SmokeMolesPerStep = 0.01f;

        /// <summary>The least smoke byte that can show (0.05 mol): the scatter pass runs from there.</summary>
        public const byte SmokeHazeByte = 5;

        // Smoke goes out to clients in steps of this many of its byte: a room fills over minutes, tile by tile.
        private const int SmokeStepsToTell = 2;

        public const byte MaskEmpty = 0;
        public const byte MaskSimulated = 1;
        public const byte MaskVacuum = 2;
        public const byte MaskBlocked = 3;

        /// <summary>
        /// Wind speed (m/s) at which encoded flow reaches full strength: the sim's top speed, so an owner predicting its
        /// push from the atlas (<see cref="AtmosAtlasWind"/>) reads the wind the server pushes with.
        /// </summary>
        public const float FlowFullScaleSpeed = AtmosWind.MaxSpeed;

        /// <summary>Wind speed at which streaks and gas visuals draw at full strength: a knockdown gale.</summary>
        public const float VisualFullScaleSpeed = AtmosWind.KnockdownSpeed;

        /// <summary>Encoded flow times this is visual strength (<see cref="VisualFlow"/>; the shader's <c>_AtmosFlowVisualGain</c>).</summary>
        public static readonly float VisualFlowGain = Mathf.Sqrt(FlowFullScaleSpeed / VisualFullScaleSpeed);

        /// <summary>Encoded flow as visuals use it: full strength at <see cref="VisualFullScaleSpeed"/> and above.</summary>
        public static Vector2 VisualFlow(Vector2 flow) => Vector2.ClampMagnitude(flow * VisualFlowGain, 1f);

        /// <summary>
        /// Wind in -1..1 from a tile's air speed: it keeps direction, and length grows with the
        /// square root of speed so a gentle draught still reads.
        /// </summary>
        public static Vector2 EncodeFlow(Vector3 wind)
        {
            var planar = new Vector2(wind.x, wind.z);
            float speed = planar.magnitude;
            if (speed <= 1e-4f)
                return Vector2.zero;

            return planar / speed * Mathf.Sqrt(Mathf.Min(speed / FlowFullScaleSpeed, 1f));
        }

        /// <summary>Stores encoded flow as 0..1 RG, where 0.5 is still air.</summary>
        public static void PackFlow(Vector2 flow, float[] target, int texel)
        {
            target[texel * 2] = flow.x * 0.5f + 0.5f;
            target[texel * 2 + 1] = flow.y * 0.5f + 0.5f;
        }

        /// <summary>Temperature of the air under a world position (0 K in vacuum); false for walls and unknown cells.</summary>
        public static bool TryReadTemperature(in AtmosRenderContext.Snapshot snapshot, Vector3 position, out float kelvin)
        {
            kelvin = 0f;
            float[] temperature = snapshot.TemperatureData;
            byte[] mask = snapshot.MaskData;
            Vector4 atlasBounds = snapshot.AtlasBounds;
            Vector3 chart = MapPoint.Under(position).Chart;
            int width = (int)atlasBounds.z;
            int x = Mathf.RoundToInt(chart.x - atlasBounds.x);
            int z = Mathf.RoundToInt(chart.z - atlasBounds.y);
            if (temperature == null || mask == null || x < 0 || z < 0 || x >= width || z >= (int)atlasBounds.w)
                return false;

            int texel = z * width + x;
            if (texel >= temperature.Length || texel >= mask.Length)
                return false;

            // Vacuum holds no heat to feel; walls and unknown cells have no reading.
            if (mask[texel] == MaskVacuum)
                return true;

            if (mask[texel] != MaskSimulated)
                return false;

            kelvin = temperature[texel];
            return true;
        }

        /// <summary>
        /// Bilinear CPU read of a packed flow atlas, matching what the shader sees. Tile centres sit on
        /// whole world coordinates. Returns still air outside the atlas.
        /// </summary>
        public static Vector2 SampleFlow(float[] packed, Vector4 atlasBounds, float worldX, float worldZ)
        {
            int width = (int)atlasBounds.z;
            int height = (int)atlasBounds.w;
            float localX = worldX - atlasBounds.x;
            float localZ = worldZ - atlasBounds.y;
            if (packed == null || localX < 0f || localZ < 0f || localX > width - 1 || localZ > height - 1)
                return Vector2.zero;

            int x = Mathf.Min((int)localX, width - 2);
            int z = Mathf.Min((int)localZ, height - 2);
            if (x < 0 || z < 0)
                return Vector2.zero;

            float fractionX = localX - x;
            float fractionZ = localZ - z;
            Vector2 near = Vector2.Lerp(ReadFlow(packed, x, z, width), ReadFlow(packed, x + 1, z, width), fractionX);
            Vector2 far = Vector2.Lerp(ReadFlow(packed, x, z + 1, width), ReadFlow(packed, x + 1, z + 1, width), fractionX);
            return Vector2.Lerp(near, far, fractionZ);
        }

        /// <summary>Wind speed in m/s from <see cref="SampleFlow"/>, the inverse of <see cref="EncodeFlow"/>.</summary>
        public static float DecodeWindSpeed(Vector2 flow) =>
            Mathf.Min(flow.sqrMagnitude, 1f) * FlowFullScaleSpeed;

        /// <summary>
        /// The one tile under a world position, not blended: blending would read a wall as low pressure
        /// and leak vacuum through the hull.
        /// </summary>
        public static CellRead ReadCell(float[] pressure, byte[] mask, Vector4 atlasBounds, float worldX, float worldZ,
            out float pressureKpa)
        {
            pressureKpa = 0f;
            int width = (int)atlasBounds.z;
            int x = Mathf.RoundToInt(worldX - atlasBounds.x);
            int z = Mathf.RoundToInt(worldZ - atlasBounds.y);
            if (pressure == null || mask == null || x < 0 || z < 0 || x >= width || z >= (int)atlasBounds.w)
                return CellRead.Unknown;

            int texel = z * width + x;
            switch (mask[texel])
            {
                case MaskBlocked:
                    return CellRead.Blocked;
                case MaskVacuum:
                    return CellRead.Open;
                case MaskSimulated:
                    pressureKpa = pressure[texel];
                    return CellRead.Open;
                default:
                    return CellRead.Unknown;
            }
        }

        private static Vector2 ReadFlow(float[] packed, int x, int z, int width)
        {
            int index = (z * width + x) * 2;
            return new Vector2(packed[index] * 2f - 1f, packed[index + 1] * 2f - 1f);
        }

        /// <summary>
        /// A cell's mask. A closed door, whose own edges cut all four links, reads as blocked, like the wall it
        /// stands in: the gas trapped in it would otherwise draw on both sides of the door and give away what lies
        /// behind it. A tile cut off by its neighbours (an airlock chamber between two shut doors, a walled-in
        /// closet) still shows its gas.
        /// </summary>
        public static byte EncodeMask(AtmosSimulation simulation, int cellIndex)
        {
            NativeArray<AtmosNeighbours>.ReadOnly links = simulation.Neighbours;
            AtmosCellState state = simulation.CellMeta[cellIndex].State;
            return links.IsCreated ? EncodeMask(state, links[cellIndex]) : EncodeMask(state);
        }

        /// <summary>As <see cref="EncodeMask(AtmosSimulation, int)"/>, from the cell's own state and links, for a Burst job.</summary>
        public static byte EncodeMask(AtmosCellState state, AtmosNeighbours links)
        {
            byte mask = EncodeMask(state);
            return mask == MaskSimulated && IsSealed(links) ? MaskBlocked : mask;
        }

        /// <summary>
        /// The composition texel: none for a blocked cell, so a closed door's trapped gas doesn't blend into the
        /// tiles either side of it.
        /// </summary>
        public static Color32 EncodeComposition(AtmosSimulation simulation, int cellIndex, byte mask)
        {
            return mask == MaskBlocked ? default : EncodeComposition(simulation.MolesRead, cellIndex);
        }

        internal static bool IsSealed(AtmosNeighbours links)
        {
            return links.North == AtmosNeighbours.SealedByCell && links.East == AtmosNeighbours.SealedByCell
                && links.South == AtmosNeighbours.SealedByCell && links.West == AtmosNeighbours.SealedByCell;
        }

        public static byte EncodeMask(AtmosCellState state)
        {
            return state switch
            {
                AtmosCellState.Vacuum => MaskVacuum,
                AtmosCellState.Blocked => MaskBlocked,
                AtmosCellState.Active or AtmosCellState.Semiactive or AtmosCellState.Inactive => MaskSimulated,
                _ => MaskEmpty,
            };
        }

        public static Color32 EncodeComposition(NativeArray<float>.ReadOnly molesRead, int cellIndex)
        {
            float totalMoles = 0f;
            Span<float> moles = stackalloc float[CompositionGasChannels];

            for (int gasId = 0; gasId < CompositionGasChannels; gasId++)
            {
                moles[gasId] = molesRead[GasMixture.GetMoleIndex(cellIndex, new GasId((ushort)gasId))];
                totalMoles += moles[gasId];
            }

            if (totalMoles <= 1e-6f)
                return new Color32(0, 0, 0, 0);

            return new Color32(
                ToByte(moles[0] / totalMoles),
                ToByte(moles[1] / totalMoles),
                ToByte(moles[2] / totalMoles),
                ToByte(moles[3] / totalMoles));
        }

        /// <summary>
        /// The haze texel: a cell's water vapour in the low byte (<see cref="EncodeVapour"/>) and its tobacco smoke in the high one
        /// (<see cref="EncodeSmoke"/>), none for a blocked cell (as <see cref="EncodeComposition(AtmosSimulation, int, byte)"/>). Both
        /// are outside the composition, which keeps the core four's shares.
        /// </summary>
        public static ushort EncodeHaze(AtmosSimulation simulation, int cellIndex, byte mask) =>
            mask == MaskBlocked ? (ushort)0 : EncodeHaze(simulation.MolesRead, cellIndex, simulation.GasTypeCount);

        public static ushort EncodeHaze(NativeArray<float>.ReadOnly moles, int cellIndex, int gasTypes)
        {
            byte vapour = gasTypes > AtmosConstants.WaterVapour.Value
                ? EncodeVapour(moles[GasMixture.GetMoleIndex(cellIndex, AtmosConstants.WaterVapour)])
                : (byte)0;
            byte smoke = gasTypes > AtmosConstants.TobaccoSmoke.Value
                ? EncodeSmoke(moles[GasMixture.GetMoleIndex(cellIndex, AtmosConstants.TobaccoSmoke)])
                : (byte)0;
            return (ushort)(vapour | (smoke << 8));
        }

        /// <summary>
        /// Whether a cell's haze moved enough to send: any step of vapour, which can cross its haze threshold under the pressure
        /// epsilon, and two of smoke, or the last of it.
        /// </summary>
        public static bool HazeMoved(ushort before, ushort now)
        {
            int smoke = now >> 8;
            int smokeBefore = before >> 8;
            return (byte)now != (byte)before || Mathf.Abs(smoke - smokeBefore) >= SmokeStepsToTell || (smoke == 0 && smokeBefore != 0);
        }

        public static byte EncodeVapour(float moles) =>
            (byte)Mathf.Clamp(Mathf.RoundToInt(moles / VapourMolesPerStep), 0, 255);

        public static byte EncodeSmoke(float moles) =>
            (byte)Mathf.Clamp(Mathf.RoundToInt(moles / SmokeMolesPerStep), 0, 255);

        public static byte ToByte(float normalized)
        {
            return (byte)Mathf.Clamp(Mathf.RoundToInt(normalized * 255f), 0, 255);
        }
    }
}

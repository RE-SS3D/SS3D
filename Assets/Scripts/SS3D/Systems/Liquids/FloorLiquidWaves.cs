#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Systems.Tile;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Client: the waves on deep floor liquid (liquids.md, Waves). A <see cref="FloorLiquidWaveField"/> of
    /// <see cref="Tiles"/> tiles a side runs round the wading body nearest the camera; the bodies wading in it push it
    /// (<see cref="FloorLiquidStir"/>) and spills landing in it dent it. Its heights go to the liquid shader as a texture
    /// (<c>_LiquidWaves</c>), which moves the liquid's vertices up and down by them and lights it by their slope. It runs
    /// only while something stirs it and a few seconds after. Nothing of it is sent: each client's water moves on its own.
    /// </summary>
    internal static class FloorLiquidWaves
    {
        /// <summary>Tiles a side the waves run over round the nearest wading body.</summary>
        public const int Tiles = 12;

        // Metres of level a tile stands at for the waves to run on it: the shader shows them only deeper.
        private const float WetLevel = 0.01f;

        // Metres the nearest wading body may get from the middle of the square before the square moves with it.
        private const float Recentre = 2.5f;

        // Seconds between reading which tiles are wet, and after the last push or splash till the waves are let go.
        private const float ReadEvery = 0.25f;
        private const float QuietAfter = 4f;

        // Steps the waves may take in one frame: past that a long frame drops the time it owes.
        private const int MostSteps = 4;

        // Metres a splash at full strength dents the surface, and how wide.
        private const float DropDepth = 0.05f;
        private const float DropWidth = 0.2f;

        // Metres a second a body moves through the water at which it pushes it hardest, and under which it pushes nothing.
        private const float FullSpeed = 1.6f;
        private const float LeastSpeed = 0.05f;

        /// <summary>The marker on a frame's waves, read by the performance run (Testing/performance/).</summary>
        internal const string MarkerName = "SS3D.Liquid.Waves";

        private static readonly ProfilerMarker Marker = new(ProfilerCategory.Scripts, MarkerName);
        private static readonly int WavesId = Shader.PropertyToID("_LiquidWaves");
        private static readonly int AreaId = Shader.PropertyToID("_LiquidWavesArea");

        private static readonly List<(Vector3 At, Vector2 Velocity)> Pushes = new();
        private static FloorLiquidWaveField Field;
        private static Texture2D Texture;
        private static TileCoord Corner;
        private static float Owed;
        private static float SinceRead;
        private static float SinceStirred = float.PositiveInfinity;
        private static bool IsRunning;

        /// <summary>
        /// A body at <paramref name="at"/> wades at <paramref name="velocity"/> (metres a second, along its map's X and Z)
        /// this frame.
        /// One standing still pushes nothing, so the waves settle round it and stop.
        /// </summary>
        public static void Push(Vector3 at, Vector2 velocity)
        {
            if (velocity.sqrMagnitude >= LeastSpeed * LeastSpeed)
            {
                Pushes.Add((at, velocity));
            }
        }

        /// <summary>Something fell into deep liquid at <paramref name="at"/>, harder the nearer <paramref name="strength"/> is to 1.</summary>
        public static void Drop(Vector3 at, float strength)
        {
            if (!Start(at))
            {
                return;
            }

            Field.Drop(Local(at), DropDepth * Mathf.Clamp01(strength), DropWidth);
            SinceStirred = 0f;
        }

        /// <param name="focus">The wading body nearest the camera, if any: the waves run round it.</param>
        internal static void Tick(float deltaTime, Vector3? focus)
        {
            using ProfilerMarker.AutoScope scope = Marker.Auto();
            if (Pushes.Count > 0)
            {
                SinceStirred = 0f;
            }
            else
            {
                SinceStirred += deltaTime;
            }

            if (SinceStirred > QuietAfter || (focus.HasValue && !Start(focus.Value)) || !IsRunning)
            {
                Stop();
                Pushes.Clear();
                return;
            }

            SinceRead += deltaTime;
            if (SinceRead >= ReadEvery)
            {
                ReadTiles();
            }

            Owed += deltaTime;
            int steps = Mathf.Min((int)(Owed / FloorLiquidWaveField.StepSeconds), MostSteps);
            Owed = steps < MostSteps ? Owed - steps * FloorLiquidWaveField.StepSeconds : 0f;
            for (int step = 0; step < steps; step++)
            {
                foreach ((Vector3 at, Vector2 velocity) in Pushes)
                {
                    Field.Push(Local(at), velocity, Mathf.Clamp01(velocity.magnitude / FullSpeed));
                }

                Field.Step();
            }

            Pushes.Clear();
            Upload();
        }

        internal static void Dispose()
        {
            Stop();
            Field?.Dispose();
            Field = null;
            if (Texture != null)
            {
                Object.Destroy(Texture);
                Texture = null;
            }
        }

        // Starts the waves round a point, or moves them with it if it has gone too far from their middle. False if they can't run.
        private static bool Start(Vector3 at)
        {
            if (Field == null)
            {
                if (FloorLiquidCatalog.Instance == null)
                {
                    return false;
                }

                Field = new FloorLiquidWaveField(Tiles);
                Texture = new Texture2D(Field.Side, Field.Side, TextureFormat.RHalf, false, true)
                {
                    name = "Floor Liquid Waves",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                };
            }

            MapPoint here = MapPoint.Under(at);
            TileCoord wanted = here.Tile.Offset(-Tiles / 2, -Tiles / 2);
            Vector2 middle = new(Corner.Grid.x - 0.5f + Tiles * 0.5f, Corner.Grid.y - 0.5f + Tiles * 0.5f);
            if (!IsRunning || wanted.MapId != Corner.MapId)
            {
                Corner = wanted;
                Field.Clear();
                ReadTiles();
                IsRunning = true;
            }
            else if (Vector2.Distance(middle, new Vector2(here.Position.x, here.Position.z)) > Recentre)
            {
                Field.Shift(wanted.Grid.x - Corner.Grid.x, wanted.Grid.y - Corner.Grid.y);
                Corner = wanted;
                ReadTiles();
            }

            return true;
        }

        private static void Stop()
        {
            if (!IsRunning)
            {
                return;
            }

            IsRunning = false;
            Owed = 0f;
            Shader.SetGlobalVector(AreaId, Vector4.zero);
        }

        // Which of the square's tiles stand deep enough for waves, and which of their sides are shut.
        private static void ReadTiles()
        {
            SinceRead = 0f;
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            for (int z = 0; z < Tiles; z++)
            {
                for (int x = 0; x < Tiles; x++)
                {
                    TileCoord tile = Corner.Offset(x, z);
                    bool isWet = catalog != null && FloorLiquidView.LevelAt(TileMaps.CentreOf(tile), catalog) >= WetLevel;
                    Field.SetTile(x, z, isWet, isWet ? FloorLiquidView.OpenAt(tile) : (byte)0);
                }
            }
        }

        private static Vector2 Local(Vector3 at)
        {
            at = TileMaps.FrameOf(Corner.MapId).ToMap(at);
            return new Vector2(at.x - (Corner.Grid.x - 0.5f), at.z - (Corner.Grid.y - 0.5f));
        }

        private static void Upload()
        {
            new ToHalfJob { From = Field.Heights, To = Texture.GetPixelData<half>(0) }.Run(Field.Heights.Length);
            Texture.Apply(false, false);
            Shader.SetGlobalTexture(WavesId, Texture);
            Vector3 chart = TileMaps.OnChart(Corner.MapId, Corner.Centre);
            Shader.SetGlobalVector(AreaId, new Vector4(chart.x - 0.5f, chart.z - 0.5f, 1f / Tiles, 1f));
        }

        [BurstCompile]
        private struct ToHalfJob : IJobFor
        {
            [ReadOnly] public NativeArray<float> From;
            [WriteOnly] public NativeArray<half> To;

            public void Execute(int index) => To[index] = (half)From[index];
        }

        [SS3D.Attributes.SessionReset(SS3D.Attributes.StateScope.Domain)]
        private static int ResetStatics()
        {
            Pushes.Clear();
            Field = null;
            Texture = null;
            Owed = 0f;
            SinceRead = 0f;
            SinceStirred = float.PositiveInfinity;
            IsRunning = false;
            return 0;
        }
    }
}

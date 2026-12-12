using System;
using System.Collections.Generic;

namespace SS3D.Systems.PlayerControl
{
    /// <summary>
    /// One window of client frames, summarised for the per-minute <c>ClientHealth</c> line: frame times, hitches,
    /// garbage collections, and what the slowest frame spent its time on. Pure, so EditMode tests can feed it frames;
    /// <see cref="ClientFrameProbe"/> feeds it in the game. 2026-12-05 playtest: every client had frames of 300–1000 ms
    /// in up to two-thirds of its minutes, and the report could not say why.
    /// </summary>
    public sealed class ClientFrameWindow
    {
        /// <summary>A frame at least this long is a hitch: counted, and logged on the client.</summary>
        public const float HitchMs = 100f;

        private readonly List<float> _frameMs = new();
        private double _totalMs;
        private int _hitches;
        private int _gcCollections;
        private float _worstMs = -1f;
        private string _worstPhase;
        private float _worstPhaseMs;
        private int _worstGcCollections;
        private string _worstBreakdown;

        public int Frames => _frameMs.Count;

        /// <param name="frameMs">The whole frame, wall clock.</param>
        /// <param name="gcCollections">Garbage collections that ran during the frame.</param>
        /// <param name="slowestPhase">The player-loop phase the frame spent longest in.</param>
        /// <param name="slowestPhaseMs">Time in that phase.</param>
        /// <param name="breakdown">For a hitch, the probe's fuller account of the frame (three slowest phases, GCs, tick time).</param>
        public void AddFrame(float frameMs, int gcCollections, string slowestPhase, float slowestPhaseMs, string breakdown = null)
        {
            _frameMs.Add(frameMs);
            _totalMs += frameMs;
            _gcCollections += gcCollections;
            if (frameMs >= HitchMs)
            {
                _hitches++;
            }

            if (frameMs > _worstMs)
            {
                _worstMs = frameMs;
                _worstPhase = slowestPhase;
                _worstPhaseMs = slowestPhaseMs;
                _worstGcCollections = gcCollections;
                _worstBreakdown = breakdown;
            }
        }

        public Summary Summarise()
        {
            if (_frameMs.Count == 0)
            {
                return default;
            }

            float[] sorted = _frameMs.ToArray();
            Array.Sort(sorted);
            return new Summary
            {
                Fps = (float)(_frameMs.Count / Math.Max(_totalMs / 1000d, 1e-6)),
                P95Ms = sorted[Math.Min(sorted.Length - 1, (int)Math.Ceiling(sorted.Length * 0.95) - 1)],
                MaxMs = sorted[sorted.Length - 1],
                Hitches = _hitches,
                GcCollections = _gcCollections,
                WorstPhase = _worstPhase ?? string.Empty,
                WorstPhaseMs = _worstPhaseMs,
                WorstGcCollections = _worstGcCollections,
                WorstBreakdown = _worstBreakdown ?? string.Empty,
            };
        }

        public void Clear()
        {
            _frameMs.Clear();
            _totalMs = 0d;
            _hitches = 0;
            _gcCollections = 0;
            _worstMs = -1f;
            _worstPhase = null;
            _worstPhaseMs = 0f;
            _worstGcCollections = 0;
            _worstBreakdown = null;
        }

        public struct Summary
        {
            public float Fps;
            public float P95Ms;
            public float MaxMs;
            public int Hitches;

            /// <summary>Garbage collections in the window (<c>GC.CollectionCount(0)</c>).</summary>
            public int GcCollections;

            /// <summary>The phase the slowest frame spent longest in, such as <c>PostLateUpdate.FinishFrameRendering</c>.</summary>
            public string WorstPhase;

            public float WorstPhaseMs;

            /// <summary>Garbage collections during the slowest frame: non-zero means the GC ran inside that phase.</summary>
            public int WorstGcCollections;

            /// <summary>The slowest frame's breakdown when it was a hitch, else empty.</summary>
            public string WorstBreakdown;
        }
    }
}

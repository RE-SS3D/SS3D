using System.Collections.Generic;
using System.Linq;

namespace SS3D.Systems.PlayerControl
{
    /// <summary>
    /// Decides, from the once-a-minute managed heap, that this client is leaking: the heap passed <see cref="AlertMb"/>,
    /// or its floor (the lowest of the last <see cref="FloorSamples"/> minutes) rose <see cref="FloorRiseMb"/> over the
    /// floor of the minutes before, which a heap the GC still gets back doesn't do. A healthy client saw-tooths between
    /// collections and stays under ~500 MB. 2026-12-16: Goat's client grew ~250 MB a minute to 6.7 GB without an error,
    /// found only the next day; this rule trips on that at its third minute and on nobody in the playtests before it.
    /// Trips once. Pure, so EditMode tests can feed it heaps. The server's watcher applies the same rule to ClientHealth.
    /// </summary>
    public sealed class HeapTripwire
    {
        public const float AlertMb = 1500f;
        public const float FloorRiseMb = 300f;
        public const int FloorSamples = 3;

        private readonly Queue<float> _samples = new();

        public bool Tripped { get; private set; }

        /// <summary>Adds a minute's heap; true the first time the rule holds, with <paramref name="reason"/> saying which part.</summary>
        public bool Feed(float heapMb, out string reason)
        {
            reason = null;
            _samples.Enqueue(heapMb);
            while (_samples.Count > 2 * FloorSamples)
            {
                _samples.Dequeue();
            }

            if (Tripped)
            {
                return false;
            }

            if (heapMb >= AlertMb)
            {
                reason = $"heap {heapMb:F0} MB, over {AlertMb:F0} MB";
            }
            else if (_samples.Count == 2 * FloorSamples)
            {
                float before = _samples.Take(FloorSamples).Min();
                float now = _samples.Skip(FloorSamples).Min();
                if (now - before >= FloorRiseMb)
                {
                    reason = $"heap floor rose {before:F0} -> {now:F0} MB in {FloorSamples} min";
                }
            }

            Tripped = reason != null;
            return Tripped;
        }

        public void Reset()
        {
            _samples.Clear();
            Tripped = false;
        }
    }
}

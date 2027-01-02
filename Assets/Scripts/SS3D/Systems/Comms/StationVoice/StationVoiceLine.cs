using System;
using System.Linq;
using System.Threading.Tasks;

namespace SS3D.Systems.Comms.StationVoice
{
    /// <summary>A line being spoken into sound, sentence by sentence. Filled in on another thread, played on the main one.</summary>
    public sealed class StationVoiceLine
    {
        private readonly TaskCompletionSource<(float[] Samples, int Rate)>[] _parts;
        private volatile bool _stopped;
        private int _next;

        public StationVoiceLine(int parts)
        {
            // Whoever waits for a part goes on later, not on the thread that makes the next one.
            _parts = Enumerable.Range(0, parts)
                .Select(_ => new TaskCompletionSource<(float[], int)>(TaskCreationOptions.RunContinuationsAsynchronously)).ToArray();
        }

        /// <summary>Nobody will listen: the sentences not yet begun needn't be made.</summary>
        public bool IsStopped => _stopped;

        public bool IsDone => _next >= _parts.Length;

        /// <summary>Why a sentence has no sound; the first time only.</summary>
        public Exception Error { get; private set; }

        public void Stop() => _stopped = true;

        /// <summary>The next sentence, if it is ready; empty when it has no sound.</summary>
        public bool TryTake(out float[] samples, out int rate)
        {
            (samples, rate) = (Array.Empty<float>(), 0);
            if (IsDone || !_parts[_next].Task.IsCompleted) return false;
            Task<(float[] Samples, int Rate)> part = _parts[_next++].Task;
            if (part.IsFaulted) Error ??= part.Exception?.InnerException;
            else (samples, rate) = part.Result;
            return true;
        }

        internal void Finish(int part, float[] samples, int rate) => _parts[part].TrySetResult((samples, rate));

        internal void Fail(int part, Exception exception) => _parts[part].TrySetException(exception);
    }
}

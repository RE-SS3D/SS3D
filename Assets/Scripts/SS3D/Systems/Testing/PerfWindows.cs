using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Profiling;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// What the player-build performance runs share (Testing/performance/README.md): a window of frames measured with some
    /// named Profiler markers, the mean of every marker, a short Profiler capture, and the errors logged meanwhile. The runs'
    /// Python scripts read the JSON these make, so their fields keep their names.
    /// </summary>
    internal static class PerfWindows
    {
        // The frames from the start of a window kept one by one.
        private const int SeriesFrames = 40;

        // How long every marker is recorded for, and a Profiler capture.
        private const float BreakdownSeconds = 4f;
        private const float CaptureSeconds = 1.5f;

        /// <summary>
        /// Puts the player's cursor in the middle of the view, for this player only (the desktop's stays where it is).
        /// Finding what is under the cursor costs up to 2 ms, and nothing with the cursor off the window, so two runs
        /// don't compare with it wherever the desktop's happened to be.
        /// </summary>
        public static void HoldCursor()
        {
            if (Mouse.current != null)
            {
                InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = new Vector2(Screen.width, Screen.height) * 0.5f });
            }
        }

        /// <summary>
        /// The frames of the next <paramref name="seconds"/>; <paramref name="first"/>, if any, runs at the start of the
        /// first of them, so its cost lands in the window.
        /// </summary>
        public static IEnumerator Measure(PerfRecorders recorders, float seconds, Action first, Action<PerfWindow> done)
        {
            List<float> frame = new();
            List<float> main = new();
            List<float> allocated = new();
            List<float>[] markers = recorders.Markers.Select(_ => new List<float>()).ToArray();
            int over33 = 0;
            int over50 = 0;

            // The recorders read the frame before: skip the one that began before this window.
            yield return null;
            int collections = GC.CollectionCount(0);
            float start = Time.realtimeSinceStartup;
            first?.Invoke();
            while (Time.realtimeSinceStartup - start < seconds)
            {
                HoldCursor();
                yield return null;
                float milliseconds = Time.unscaledDeltaTime * 1000f;
                frame.Add(milliseconds);
                over33 += milliseconds > 33.4f ? 1 : 0;
                over50 += milliseconds > 50f ? 1 : 0;
                main.Add(recorders.MainThread.LastValue / 1e6f);
                allocated.Add(recorders.Allocated.LastValue);
                for (int i = 0; i < markers.Length; i++)
                {
                    markers[i].Add(recorders.Markers[i].LastValue / 1e6f);
                }
            }

            done(new PerfWindow
            {
                frames = frame.Count,
                seconds = Time.realtimeSinceStartup - start,
                frameMs = PerfStat.Of(frame),
                mainThreadMs = PerfStat.Of(main),
                allocatedBytes = PerfStat.Of(allocated),
                allocatedTotalKb = allocated.Sum() / 1024f,
                collections = GC.CollectionCount(0) - collections,
                framesOver33 = over33,
                framesOver50 = over50,
                seriesMs = frame.Take(SeriesFrames).ToArray(),
                markers = markers.Select((values, i) => new PerfMarkerStat
                {
                    name = recorders.Names[i],
                    totalMs = values.Sum(),
                    ms = PerfStat.Of(values),
                }).ToArray(),
                totalMemoryMb = recorders.TotalMemory.LastValue / (1024f * 1024f),
            });
        }

        /// <summary>
        /// The mean a frame of every Profiler marker on the main thread, and of the render and physics counters, that isn't
        /// nothing: where a measurement's time goes. In a window of its own, as recording them all slows the frame.
        /// </summary>
        public static IEnumerator Breakdown(Action<PerfMarkerMean[]> done)
        {
            // Without the wrap-around a recorder keeps the first frame it sees, half of it here, and stops.
            const ProfilerRecorderOptions CounterOptions = ProfilerRecorderOptions.StartImmediately | ProfilerRecorderOptions.WrapAroundWhenCapacityReached;
            const ProfilerRecorderOptions Options = CounterOptions | ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.CollectOnlyOnCurrentThread;
            List<ProfilerRecorderHandle> handles = new();
            ProfilerRecorderHandle.GetAvailable(handles);
            List<(ProfilerRecorderDescription Description, ProfilerRecorder Recorder)> recorders = new();
            foreach (ProfilerRecorderHandle handle in handles)
            {
                ProfilerRecorderDescription description = ProfilerRecorderHandle.GetDescription(handle);
                bool time = description.UnitType == ProfilerMarkerDataUnit.TimeNanoseconds;
                if (time || description.Category == ProfilerCategory.Render || description.Category == ProfilerCategory.Physics)
                {
                    recorders.Add((description, new ProfilerRecorder(handle, 1, time ? Options : CounterOptions)));
                }
            }

            double[] sums = new double[recorders.Count];
            int frames = 0;
            yield return null;
            yield return null;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < BreakdownSeconds)
            {
                HoldCursor();
                yield return null;
                frames++;
                for (int i = 0; i < sums.Length; i++)
                {
                    sums[i] += recorders[i].Recorder.LastValue;
                }
            }

            List<PerfMarkerMean> means = new();
            for (int i = 0; i < sums.Length; i++)
            {
                ProfilerRecorderDescription description = recorders[i].Description;
                bool time = description.UnitType == ProfilerMarkerDataUnit.TimeNanoseconds;
                double mean = sums[i] / frames / (time ? 1e6 : 1);
                if (mean > 0.001)
                {
                    means.Add(new PerfMarkerMean { name = description.Name, category = description.Category.Name, time = time, mean = (float)mean });
                }

                recorders[i].Recorder.Dispose();
            }

            done(means.ToArray());
        }

        /// <summary>
        /// Writes a short Profiler capture beside the JSON at <paramref name="outputPath"/>, for the Editor's Profiler window
        /// (Load): it names what the breakdown can't, each script's own Update among them. Development players only.
        /// </summary>
        public static IEnumerator Capture(string outputPath, string fileName, Action first = null)
        {
            if (!BeginCapture(outputPath, fileName))
            {
                yield break;
            }

            yield return null;
            yield return null;
            first?.Invoke();
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < CaptureSeconds)
            {
                HoldCursor();
                yield return null;
            }

            EndCapture();
        }

        /// <summary>Starts writing a Profiler capture beside <paramref name="outputPath"/>; false, and nothing started, outside a development player.</summary>
        public static bool BeginCapture(string outputPath, string fileName)
        {
            if (!Debug.isDebugBuild || UnityEngine.Application.isEditor || string.IsNullOrEmpty(outputPath))
            {
                return false;
            }

            Profiler.logFile = Path.Combine(Path.GetDirectoryName(outputPath) ?? ".", fileName);
            Profiler.enableBinaryLog = true;
            Profiler.enabled = true;
            return true;
        }

        /// <summary>Stops the capture <see cref="BeginCapture"/> started.</summary>
        public static void EndCapture()
        {
            Profiler.enabled = false;
            Profiler.enableBinaryLog = false;
            Profiler.logFile = string.Empty;
        }

        /// <summary>Writes <paramref name="result"/> to <paramref name="outputPath"/>, if a run named one.</summary>
        public static void Save(string outputPath, object result)
        {
            if (!string.IsNullOrEmpty(outputPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outputPath) ?? ".");
                File.WriteAllText(outputPath, JsonUtility.ToJson(result, true));
            }
        }
    }

    /// <summary>The Profiler counters a window reads. Custom markers and the allocation counter need a development player.</summary>
    internal sealed class PerfRecorders : IDisposable
    {
        public readonly string[] Names;
        public readonly ProfilerRecorder[] Markers;
        public ProfilerRecorder MainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread");
        public ProfilerRecorder Allocated = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
        public ProfilerRecorder TotalMemory = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");

        public PerfRecorders(string[] names)
        {
            Names = names;
            Markers = names.Select(name => ProfilerRecorder.StartNew(ProfilerCategory.Scripts, name)).ToArray();
        }

        public void Dispose()
        {
            MainThread.Dispose();
            Allocated.Dispose();
            TotalMemory.Dispose();
            foreach (ProfilerRecorder marker in Markers)
            {
                marker.Dispose();
            }
        }
    }

    /// <summary>The errors, exceptions and failed asserts logged between <see cref="Begin"/> and <see cref="End"/>.</summary>
    internal sealed class PerfErrors
    {
        private readonly List<string> _samples = new();

        public int Count { get; private set; }

        /// <summary>The first few, each different, with their stack traces.</summary>
        public string[] Samples => _samples.ToArray();

        public void Begin()
        {
            Count = 0;
            _samples.Clear();
            UnityEngine.Application.logMessageReceived += Counted;
        }

        public void End() => UnityEngine.Application.logMessageReceived -= Counted;

        private void Counted(string condition, string stackTrace, LogType type)
        {
            if (type is not (LogType.Error or LogType.Exception or LogType.Assert))
            {
                return;
            }

            Count++;
            string first = $"{type}: {condition}\n{stackTrace}";
            if (_samples.Count < 8 && !_samples.Any(sample => sample.StartsWith($"{type}: {condition}", StringComparison.Ordinal)))
            {
                _samples.Add(first.Length > 1200 ? first[..1200] : first);
            }
        }
    }

    [Serializable]
    internal sealed class PerfWindow
    {
        public int frames;
        public float seconds;
        public PerfStat frameMs;
        public PerfStat mainThreadMs;
        public PerfStat allocatedBytes;
        public float allocatedTotalKb;
        public int collections;
        public int framesOver33;
        public int framesOver50;
        public float[] seriesMs;
        public PerfMarkerStat[] markers;
        public float totalMemoryMb;
    }

    [Serializable]
    internal struct PerfStat
    {
        public float mean;
        public float p50;
        public float p95;
        public float p99;
        public float max;

        public static PerfStat Of(List<float> values)
        {
            if (values.Count == 0)
            {
                return default;
            }

            float[] sorted = values.OrderBy(value => value).ToArray();
            float At(float share) => sorted[Mathf.Clamp(Mathf.CeilToInt(share * sorted.Length) - 1, 0, sorted.Length - 1)];
            return new PerfStat { mean = values.Average(), p50 = At(0.5f), p95 = At(0.95f), p99 = At(0.99f), max = sorted[^1] };
        }
    }

    [Serializable]
    internal struct PerfMarkerStat
    {
        public string name;
        public float totalMs;
        public PerfStat ms;
    }

    // time: milliseconds a frame on the main thread, else a counter's value.
    [Serializable]
    internal struct PerfMarkerMean
    {
        public string name;
        public string category;
        public bool time;
        public float mean;
    }
}

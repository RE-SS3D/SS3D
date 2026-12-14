using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Profiling;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// What the host-side performance runs (Testing/performance/: gib, delamination) measure with: a window of frames with
    /// their times, allocations and chosen Profiler markers, the errors logged meanwhile, and a Profiler capture.
    /// The types serialize into each run's JSON, so their field names are what the Python reports read.
    /// </summary>
    internal static class PerfWindows
    {
        // The frames after an event kept one by one in the JSON.
        public const int SeriesFrames = 40;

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
        /// first of them (the event), so its cost lands in the window. <paramref name="series"/> frames are kept one by one.
        /// </summary>
        public static IEnumerator Measure(Recorders recorders, float seconds, Action first, Action<Window> done, int series = SeriesFrames)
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

            done(new Window
            {
                frames = frame.Count,
                seconds = Time.realtimeSinceStartup - start,
                frameMs = Stat.Of(frame),
                mainThreadMs = Stat.Of(main),
                allocatedBytes = Stat.Of(allocated),
                allocatedTotalKb = allocated.Sum() / 1024f,
                collections = GC.CollectionCount(0) - collections,
                framesOver33 = over33,
                framesOver50 = over50,
                seriesMs = frame.Take(series).ToArray(),
                markers = markers.Select((values, i) => new MarkerStat
                {
                    name = recorders.MarkerNames[i],
                    totalMs = values.Sum(),
                    ms = Stat.Of(values),
                }).ToArray(),
                totalMemoryMb = recorders.TotalMemory.LastValue / (1024f * 1024f),
            });
        }

        /// <summary>
        /// Writes a short Profiler capture beside <paramref name="outputPath"/>, for the Editor's Profiler window (Load): it
        /// names what the markers can't, each script's own Update among them. Development players only.
        /// </summary>
        public static IEnumerator Capture(string outputPath, string fileName, float seconds, Action first = null)
        {
            if (!BeginCapture(outputPath, fileName))
            {
                yield break;
            }

            yield return null;
            yield return null;
            first?.Invoke();
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < seconds)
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

        public static void EndCapture()
        {
            Profiler.enabled = false;
            Profiler.enableBinaryLog = false;
            Profiler.logFile = string.Empty;
        }

        /// <summary>Frames as fast as they come, also with the window in the background, so frame times measure the work.</summary>
        public static void Unthrottle()
        {
            UnityEngine.Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            UnityEngine.Application.targetFrameRate = -1;
        }

        /// <summary>Writes a run's results, after every step, so a run that dies keeps what it measured.</summary>
        public static void Save(string outputPath, object result)
        {
            if (!string.IsNullOrEmpty(outputPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outputPath) ?? ".");
                File.WriteAllText(outputPath, JsonUtility.ToJson(result, true));
            }
        }

        /// <summary>Errors, exceptions and failed asserts logged between <see cref="Begin"/> and <see cref="End"/>, and the first few.</summary>
        internal sealed class ErrorLog
        {
            private readonly List<string> _samples = new();

            public int Count { get; private set; }

            public string[] Samples => _samples.ToArray();

            public void Begin()
            {
                Count = 0;
                _samples.Clear();
                UnityEngine.Application.logMessageReceived += Record;
            }

            public void End() => UnityEngine.Application.logMessageReceived -= Record;

            private void Record(string condition, string stackTrace, LogType type)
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

        /// <summary>The Profiler counters a window reads. Custom markers and the allocation counter need a development player.</summary>
        internal sealed class Recorders : IDisposable
        {
            public ProfilerRecorder MainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread");
            public ProfilerRecorder Allocated = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            public ProfilerRecorder TotalMemory = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            public readonly string[] MarkerNames;
            public readonly ProfilerRecorder[] Markers;

            public Recorders(string[] markerNames)
            {
                MarkerNames = markerNames;
                Markers = markerNames.Select(name => ProfilerRecorder.StartNew(ProfilerCategory.Scripts, name)).ToArray();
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

        [Serializable]
        internal sealed class Window
        {
            public int frames;
            public float seconds;
            public Stat frameMs;
            public Stat mainThreadMs;
            public Stat allocatedBytes;
            public float allocatedTotalKb;
            public int collections;
            public int framesOver33;
            public int framesOver50;
            public float[] seriesMs;
            public MarkerStat[] markers;
            public float totalMemoryMb;
        }

        [Serializable]
        internal struct Stat
        {
            public float mean;
            public float p50;
            public float p95;
            public float p99;
            public float max;

            public static Stat Of(List<float> values)
            {
                if (values.Count == 0)
                {
                    return default;
                }

                float[] sorted = values.OrderBy(value => value).ToArray();
                float At(float share) => sorted[Mathf.Clamp(Mathf.CeilToInt(share * sorted.Length) - 1, 0, sorted.Length - 1)];
                return new Stat { mean = values.Average(), p50 = At(0.5f), p95 = At(0.95f), p99 = At(0.99f), max = sorted[^1] };
            }
        }

        [Serializable]
        internal struct MarkerStat
        {
            public string name;
            public float totalMs;
            public Stat ms;
        }
    }
}

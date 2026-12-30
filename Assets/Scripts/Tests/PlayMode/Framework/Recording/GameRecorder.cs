using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Tests.Recording
{
    /// <summary>
    /// Films the game screen, sound included, as it plays in real time: each finished frame (world, HUD and cursor) is read
    /// back from the graphics card and piped to ffmpeg, beside a WAV of what the listener heard. It needs no window focus,
    /// and nothing else on the desktop gets into the picture.
    /// </summary>
    /// <remarks>ffmpeg comes from <c>SS3D_FFMPEG</c>, else the PATH.</remarks>
    public sealed class GameRecorder : MonoBehaviour
    {
        public const int Width = 1920;
        public const int Height = 1080;

        // Frames waiting for ffmpeg, 8 MB each. Past this the recorder skips frames and counts them.
        private const int MaxQueued = 40;

        private readonly Stopwatch _clock = new();
        private readonly ConcurrentBag<byte[]> _pool = new();
        private BlockingCollection<Frame> _queue;
        private Process _ffmpeg;
        private Thread _writer;
        private RenderTexture _screen;
        private ListenerTap _tap;
        private string _path;
        private int _fps;
        private int _asked;
        private int _shown;
        private int _written;
        private int _skipped;
        private int _gameFrames;
        private volatile string _writerError;

        /// <summary>Seconds since the first frame, on the clock both picture and sound use.</summary>
        public double Seconds => _clock.Elapsed.TotalSeconds;

        public bool IsRecording { get; private set; }

        /// <summary>Starts writing <paramref name="pathWithoutExtension"/><c>.mkv</c> and <c>.wav</c>.</summary>
        public void Begin(string pathWithoutExtension, ListenerTap tap, int fps)
        {
            if (Screen.width != Width || Screen.height != Height)
            {
                throw new InvalidOperationException($"The Game view renders at {Screen.width}x{Screen.height}, not {Width}x{Height}.");
            }

            _path = pathWithoutExtension;
            _tap = tap;
            _fps = fps;
            _asked = _shown = _written = _skipped = _gameFrames = 0;
            _writerError = null;
            _screen = new RenderTexture(Width, Height, 0, RenderTextureFormat.ARGB32);
            _queue = new BlockingCollection<Frame>();
            _ffmpeg = Process.Start(new ProcessStartInfo
            {
                FileName = Environment.GetEnvironmentVariable("SS3D_FFMPEG") is { Length: > 0 } chosen ? chosen : "ffmpeg",
                Arguments = $"-y -loglevel error -f rawvideo -pix_fmt rgba -s {Width}x{Height} -r {fps} -i - "
                    + $"-vf format=yuv420p -c:v libx264 -preset ultrafast -crf 14 \"{_path}.mkv\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
            });
            _writer = new Thread(Write) { IsBackground = true, Name = "GameRecorder" };
            _writer.Start();
            _clock.Restart();
            _tap.Begin(_clock);
            IsRecording = true;
            StartCoroutine(Film());
        }

        /// <summary>Finishes both files; <paramref name="done"/> gets what was filmed.</summary>
        public IEnumerator End(Action<Report> done)
        {
            IsRecording = false;
            double seconds = Seconds;
            AsyncGPUReadback.WaitAllRequests();
            int frames = Mathf.Max(1, (int)(seconds * _fps));
            float[] sound = _tap.End(frames / (double)_fps, AudioSettings.outputSampleRate, out int channels, out double missing);
            _queue.Add(new Frame(null, frames));
            _queue.CompleteAdding();
            while (_writer.IsAlive || !_ffmpeg.HasExited)
            {
                yield return null;
            }

            int exit = _ffmpeg.ExitCode;
            _ffmpeg.Dispose();
            _screen.Release();
            Destroy(_screen);
            if (exit != 0 || _writerError != null)
            {
                throw new IOException($"ffmpeg failed on {_path}.mkv (exit {exit}): {_writerError}");
            }

            WriteWav(_path + ".wav", sound, channels, AudioSettings.outputSampleRate);
            done(new Report { frames = frames, drawnFrames = _shown, skippedFrames = _skipped, gameFps = _gameFrames / (float)seconds, fps = _fps, seconds = frames / (float)_fps, missingAudioSeconds = (float)missing });
        }

        private IEnumerator Film()
        {
            WaitForEndOfFrame drawn = new();
            while (true)
            {
                yield return drawn;
                if (!IsRecording)
                {
                    yield break;
                }

                _gameFrames++;
                // The frame on screen now belongs to this slot; slots a slow frame ran past repeat the last picture.
                int slot = (int)(Seconds * _fps);
                if (slot < _asked)
                {
                    continue;
                }

                _asked = slot + 1;
                if (_queue.Count >= MaxQueued)
                {
                    _skipped++;
                    continue;
                }

                ScreenCapture.CaptureScreenshotIntoRenderTexture(_screen);
                AsyncGPUReadback.Request(_screen, 0, TextureFormat.RGBA32, request => Take(request, slot));
            }
        }

        private void Take(AsyncGPUReadbackRequest request, int slot)
        {
            if (request.hasError || _queue.IsAddingCompleted)
            {
                _skipped++;
                return;
            }

            NativeArray<byte> pixels = request.GetData<byte>();
            if (!_pool.TryTake(out byte[] copy))
            {
                copy = new byte[pixels.Length];
            }

            pixels.CopyTo(copy);
            _shown++;
            _queue.Add(new Frame(copy, slot));
        }

        // Its own thread: ffmpeg's pipe blocks while it encodes.
        private void Write()
        {
            byte[] last = null;
            try
            {
                Stream input = _ffmpeg.StandardInput.BaseStream;
                foreach (Frame frame in _queue.GetConsumingEnumerable())
                {
                    // Every slot before this frame shows the one before it (the first frame fills any before itself).
                    byte[] before = last ?? frame.Pixels;
                    while (_written < frame.Slot && before != null)
                    {
                        input.Write(before, 0, before.Length);
                        _written++;
                    }

                    if (frame.Pixels != null)
                    {
                        if (last != null)
                        {
                            _pool.Add(last);
                        }

                        last = frame.Pixels;
                    }
                }

                input.Close();
            }
            catch (Exception exception)
            {
                _writerError = exception.Message;
            }
        }

        private static void WriteWav(string path, float[] samples, int channels, int sampleRate)
        {
            using BinaryWriter wav = new(File.Create(path));
            wav.Write(new[] { 'R', 'I', 'F', 'F' });
            wav.Write(36 + (samples.Length * 2));
            wav.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
            wav.Write(16);
            wav.Write((short)1);
            wav.Write((short)channels);
            wav.Write(sampleRate);
            wav.Write(sampleRate * channels * 2);
            wav.Write((short)(channels * 2));
            wav.Write((short)16);
            wav.Write(new[] { 'd', 'a', 't', 'a' });
            wav.Write(samples.Length * 2);
            foreach (float sample in samples)
            {
                wav.Write((short)(Mathf.Clamp(sample, -1f, 1f) * short.MaxValue));
            }
        }

        /// <summary>What a take came out as. Field names are the sidecar's JSON keys.</summary>
        [Serializable]
        public struct Report
        {
            public int frames;
            /// <summary>Different pictures among <see cref="frames"/>; the rest repeat, as the game drew slower than the film.</summary>
            public int drawnFrames;
            public int skippedFrames;
            /// <summary>How fast the game itself ran meanwhile.</summary>
            public float gameFps;
            public int fps;
            public float seconds;
            public float missingAudioSeconds;
        }

        private readonly struct Frame
        {
            /// <summary>Null marks the end: the last picture holds up to <see cref="Slot"/>.</summary>
            public readonly byte[] Pixels;
            public readonly int Slot;

            public Frame(byte[] pixels, int slot)
            {
                Pixels = pixels;
                Slot = slot;
            }
        }
    }
}

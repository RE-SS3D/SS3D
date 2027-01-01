using SherpaOnnx;
using SS3D.Systems.Settings;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace SS3D.Systems.Comms.StationVoice
{
    /// <summary>Speaks text in the station's voice on this machine, off the main thread. One line at a time; the first one also loads the model.</summary>
    public sealed class StationVoiceSynthesizer : IDisposable
    {
        /// <summary>Voice 9 of Supertonic 3 (owner, 2026-12-31).</summary>
        private const int Speaker = 9;
        /// <summary>Its own pace (owner, 2027-01-01).</summary>
        private const float Speed = 1f;
        /// <summary>A sentence on its own comes out faster than inside a line; this gives it the same pace (measured).</summary>
        private const float SentenceSpeed = 0.93f;
        private const int Threads = 2;

        private static readonly string[] Files =
        {
            "duration_predictor.int8.onnx", "text_encoder.int8.onnx", "vector_estimator.int8.onnx", "vocoder.int8.onnx",
            "tts.json", "unicode_indexer.bin", "voice.bin",
        };

        private readonly string _modelFolder;
        private readonly int _steps;
        private readonly object _gate = new();
        private OfflineTts _tts;
        private bool _disposed;

        /// <param name="steps">How often the model refines a line: more sounds cleaner and takes longer. 4 and 5 left glitches, 6 sounds fine (owner, 2027-01-01).</param>
        public StationVoiceSynthesizer(string modelFolder, int steps = 6)
        {
            _modelFolder = modelFolder;
            _steps = steps;
        }

        public bool IsInstalled => Files.All(file => File.Exists(In(file)));

        /// <summary>Loads the model ahead of the first line, so that line doesn't wait for it.</summary>
        public Task LoadAsync() => Task.Run(() =>
        {
            lock (_gate) EnsureLoaded();
        });

        /// <summary>The spoken line, mono; empty when there is nothing to say.</summary>
        public Task<(float[] Samples, int Rate)> SpeakAsync(string text, StationVoiceStyle style) => Task.Run(() =>
        {
            lock (_gate) return Make(text, Speed, style);
        });

        /// <summary>The line sentence by sentence, in order, so that it can begin while the rest is still being made.</summary>
        public StationVoiceLine SpeakInParts(string text, StationVoiceStyle style)
        {
            List<string> sentences = StationVoiceShaper.Sentences(text);
            StationVoiceLine line = new(sentences.Count);
            Task.Run(() =>
            {
                for (int i = 0; i < sentences.Count; i++)
                {
                    try
                    {
                        // The gate is let go between sentences, so that an urgent line doesn't wait for a whole one.
                        lock (_gate)
                        {
                            (float[] samples, int rate) = line.IsStopped ? (Array.Empty<float>(), 0) : Make(sentences[i], SentenceSpeed, style);
                            bool isLast = i == sentences.Count - 1;
                            line.Finish(i, isLast || samples.Length == 0 ? samples : StationVoiceShaper.WithPause(samples, rate), rate);
                        }
                    }
                    catch (Exception exception)
                    {
                        line.Fail(i, exception);
                    }
                }
            });
            return line;
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _disposed = true;
                _tts?.Dispose();
                _tts = null;
            }
        }

        private (float[] Samples, int Rate) Make(string text, float speed, StationVoiceStyle style)
        {
            if (!EnsureLoaded()) return (Array.Empty<float>(), 0);

            OfflineTtsGenerationConfig config = new() { Sid = Speaker, Speed = speed, NumSteps = _steps };
            config.Extra["lang"] = "en";
            OfflineTtsGeneratedAudio audio = _tts.GenerateWithConfig(text, config, null);
            try
            {
                float[] samples = audio.Samples;
                return samples.Length == 0
                    ? (Array.Empty<float>(), 0)
                    : (StationVoiceShaper.Shape(samples, audio.SampleRate, text, style), audio.SampleRate);
            }
            finally
            {
                audio.Dispose();
            }
        }

        private string In(string file) => Path.Combine(_modelFolder, file);

        private bool EnsureLoaded()
        {
            if (_disposed) return false;
            if (_tts != null) return true;

            OfflineTtsConfig config = new();
            config.Model.Supertonic.DurationPredictor = In("duration_predictor.int8.onnx");
            config.Model.Supertonic.TextEncoder = In("text_encoder.int8.onnx");
            config.Model.Supertonic.VectorEstimator = In("vector_estimator.int8.onnx");
            config.Model.Supertonic.Vocoder = In("vocoder.int8.onnx");
            config.Model.Supertonic.TtsJson = In("tts.json");
            config.Model.Supertonic.UnicodeIndexer = In("unicode_indexer.bin");
            config.Model.Supertonic.VoiceStyle = In("voice.bin");
            config.Model.NumThreads = Threads;
            _tts = new OfflineTts(config);
            return true;
        }
    }
}

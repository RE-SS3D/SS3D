using SherpaOnnx;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SS3D.Systems.Comms.Voice
{
    /// <summary>Runs the speech model on this machine, off the main thread. One job at a time; the first one also loads the model.</summary>
    public sealed class VoiceTranscriber : IDisposable
    {
        private const float GameWordScore = 3f;
        private const int Threads = 2;

        /// <summary>Words the model is nudged toward, since it was never trained on this game.</summary>
        private static readonly string[] GameWords =
        {
            "syndie", "nukies", "medbay", "atmos", "plasteel", "emag", "greytider", "plasmaman", "changeling", "telecomms",
            "centcomm", "bicaridine", "kelotane", "plasma", "medkit", "toolbelt", "multitool", "holodeck", "supermatter",
            "roboticist", "AI", "Vesper",
        };

        private readonly string _modelFolder;
        private readonly object _gate = new();
        private OfflineRecognizer _recognizer;
        private bool _disposed;

        public VoiceTranscriber(string modelFolder)
        {
            _modelFolder = modelFolder;
        }

        public bool IsInstalled => File.Exists(In("encoder.int8.onnx")) && File.Exists(In("decoder.int8.onnx"))
            && File.Exists(In("joiner.int8.onnx")) && File.Exists(In("tokens.txt"));

        /// <summary>Loads the model ahead of the first line, so that line doesn't wait for it.</summary>
        public Task LoadAsync() => Task.Run(() =>
        {
            lock (_gate) EnsureLoaded();
        });

        public Task<string> TranscribeAsync(float[] samples, int sampleRate) => Task.Run(() =>
        {
            lock (_gate)
            {
                if (!EnsureLoaded()) return string.Empty;

                using OfflineStream stream = _recognizer.CreateStream();
                stream.AcceptWaveform(sampleRate, samples);
                _recognizer.Decode(stream);
                return stream.Result.Text ?? string.Empty;
            }
        });

        public void Dispose()
        {
            lock (_gate)
            {
                _disposed = true;
                _recognizer?.Dispose();
                _recognizer = null;
            }
        }

        private string In(string file) => Path.Combine(_modelFolder, file);

        private bool EnsureLoaded()
        {
            if (_disposed) return false;
            if (_recognizer != null) return true;

            WriteWordFiles();
            OfflineRecognizerConfig config = new();
            config.FeatConfig.SampleRate = 16000;
            config.FeatConfig.FeatureDim = 80;
            config.ModelConfig.Transducer.Encoder = In("encoder.int8.onnx");
            config.ModelConfig.Transducer.Decoder = In("decoder.int8.onnx");
            config.ModelConfig.Transducer.Joiner = In("joiner.int8.onnx");
            config.ModelConfig.Tokens = In("tokens.txt");
            config.ModelConfig.ModelType = "nemo_transducer";
            config.ModelConfig.NumThreads = Threads;
            config.ModelConfig.ModelingUnit = "bpe";
            config.ModelConfig.BpeVocab = In("bpe.vocab");
            config.DecodingMethod = "modified_beam_search";
            config.HotwordsFile = In("hotwords.txt");
            config.HotwordsScore = GameWordScore;
            _recognizer = new OfflineRecognizer(config);
            return true;
        }

        /// <summary>The runtime wants the game words in a file, and the model's word pieces with a score (their order in tokens.txt).</summary>
        private void WriteWordFiles()
        {
            UTF8Encoding utf8 = new(false);
            File.WriteAllLines(In("hotwords.txt"),
                GameWords.Concat(GameWords.Select(w => char.ToUpperInvariant(w[0]) + w.Substring(1))), utf8);
            File.WriteAllLines(In("bpe.vocab"), File.ReadAllLines(In("tokens.txt"), utf8)
                .Where(l => l.LastIndexOf(' ') > 0)
                .Select(l => $"{l.Substring(0, l.LastIndexOf(' '))}\t-{l.Substring(l.LastIndexOf(' ') + 1)}"), utf8);
        }
    }
}

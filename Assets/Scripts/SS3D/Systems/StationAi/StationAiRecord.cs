using System;
using System.IO;
using System.Linq;
using SS3D.Logging;

namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// Server: <c>Logs/StationAi.txt</c>, what the AI was told, heard, said and was refused, with its reasons, times and
    /// costs. Enough to see why it did something; it holds no key and no account names. Beside it,
    /// <c>Logs/StationAiCalls/</c> has a file a round with every call to the model (<see cref="StationAiCallRecord"/>).
    /// </summary>
    public sealed class StationAiRecord
    {
        /// <summary>Rounds whose calls are kept; a long one is a few megabytes.</summary>
        public const int RoundsKept = 20;

        private readonly string _path;
        private readonly string _callsPath;
        private readonly int _round;

        public StationAiRecord(int round) : this(round, $"{UnityEngine.Application.dataPath}/../Logs") { }

        /// <param name="folder">Where the logs go.</param>
        public StationAiRecord(int round, string folder)
        {
            _round = round;
            _path = Path.Combine(folder, "StationAi.txt");
            _callsPath = Path.Combine(folder, "StationAiCalls", $"{DateTime.UtcNow:yyyy-MM-ddTHHmmss}-R{round}.jsonl");
        }

        public void Write(string line) => Append(_path, $"{DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ} R{_round} {line}\n");

        public void Write(StationAiCallRecord call)
        {
            call.at = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
            call.round = _round;
            bool isFirst = !File.Exists(_callsPath);
            Append(_callsPath, UnityEngine.JsonUtility.ToJson(call) + "\n");
            if (isFirst) ForgetOldRounds();
        }

        private void ForgetOldRounds()
        {
            try
            {
                // The names begin with the time, so they sort by age.
                foreach (string old in Directory.GetFiles(Path.GetDirectoryName(_callsPath), "*-R*.jsonl").OrderByDescending(Path.GetFileName, StringComparer.Ordinal).Skip(RoundsKept))
                    File.Delete(old);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Log.Warning(this, "Can't clear out old station AI calls: {error}", Logs.ServerOnly, exception.Message);
            }
        }

        private void Append(string path, string text)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.AppendAllText(path, text);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Log.Warning(this, "Can't write {file}: {error}", Logs.ServerOnly, Path.GetFileName(path), exception.Message);
            }
        }
    }
}

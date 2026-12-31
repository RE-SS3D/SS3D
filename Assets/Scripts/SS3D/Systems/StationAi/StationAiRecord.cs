using System;
using System.IO;
using SS3D.Logging;

namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// Server: <c>Logs/StationAi.txt</c>, what the AI was told, heard, said and was refused, with its reasons, times and
    /// costs. Enough to see why it did something; it holds no key and no account names.
    /// </summary>
    public sealed class StationAiRecord
    {
        private readonly string _path = $"{UnityEngine.Application.dataPath}/../Logs/StationAi.txt";
        private readonly int _round;

        public StationAiRecord(int round) => _round = round;

        public void Write(string line)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                File.AppendAllText(_path, $"{DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ} R{_round} {line}\n");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Log.Warning(this, "Can't write {file}: {error}", Logs.ServerOnly, "StationAi.txt", exception.Message);
            }
        }
    }
}

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace SS3D.Editor
{
    /// <summary>
    /// Runs <c>Tools/maps/applymap.py</c>, which puts a mapper's exported zip into this checkout, and reads its answer
    /// (2026-12_map-lifecycle.md, Getting a map in). <see cref="MapZipWindow"/> is its front.
    /// </summary>
    public static class MapZipTool
    {
        private const string Script = "Tools/maps/applymap.py";

        // Under Library so a map for the mapper never lands beside files the developer keeps.
        private const string OutputFolder = "Library/MapZip";

        public enum Status { Updated, Spots, Choose, Failed }

        /// <summary>
        /// <paramref name="mapId"/> or <paramref name="newName"/> names the map when the file doesn't say which one it is;
        /// <paramref name="picks"/> holds "mapper" or "current" by spot id.
        /// </summary>
        public static Result Run(string source, string mapId, string newName, IReadOnlyDictionary<string, string> picks)
        {
            string python = FindPython();
            if (python == null)
                return Result.Failure("This needs Python 3.10 or newer. Install it from python.org and try again.");

            if (Directory.Exists(OutputFolder))
                Directory.Delete(OutputFolder, true);

            List<string> arguments = new() { "-I", "-B", Script, source, "--json", "--out", OutputFolder };
            if (!string.IsNullOrEmpty(newName))
                arguments.AddRange(new[] { "--new", newName });
            else if (!string.IsNullOrEmpty(mapId))
                arguments.AddRange(new[] { "--map", mapId });
            foreach (KeyValuePair<string, string> pick in picks)
                arguments.AddRange(new[] { "--take", $"{pick.Key}={pick.Value}" });

            (_, string output, string error) = Start(python, arguments);
            Result result = output.StartsWith("{", StringComparison.Ordinal) ? JsonUtility.FromJson<Result>(output) : null;
            return result ?? Result.Failure($"{Script} stopped: {error}");
        }

        // python3 on Windows is often the Store's stub, which runs nothing (Tools/platform.sh host_python).
        private static string FindPython()
        {
            const string Check = "import sys; sys.exit(sys.version_info < (3, 10))";
            return new[] { "python3", "python", "py" }.FirstOrDefault(candidate =>
            {
                try
                {
                    return Start(candidate, new[] { "-c", Check }).exitCode == 0;
                }
                catch (Win32Exception)
                {
                    return false;
                }
            });
        }

        private static (int exitCode, string output, string error) Start(string program, IEnumerable<string> arguments)
        {
            ProcessStartInfo info = new(program)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetFullPath("."),
            };
            foreach (string argument in arguments)
                info.ArgumentList.Add(argument);
            info.Environment["PYTHONUTF8"] = "1";

            using Process process = Process.Start(info);
            Task<string> error = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return (process.ExitCode, output, error.Result);
        }

        /// <summary>The tool's JSON answer (applymap.py, as_json).</summary>
        [Serializable]
        public sealed class Result
        {
            public string status;
            public string summary;
            public string[] notes = Array.Empty<string>();
            public string[] details = Array.Empty<string>();
            public string[] files = Array.Empty<string>();
            public string message;
            public string download;
            public Spot[] spots = Array.Empty<Spot>();

            public Status Status => status switch
            {
                "updated" => Status.Updated,
                "spots" => Status.Spots,
                "choose" => Status.Choose,
                _ => Status.Failed,
            };

            public static Result Failure(string summary) => new() { status = "failed", summary = summary };
        }

        /// <summary>A place the mapper and someone else both changed.</summary>
        [Serializable]
        public sealed class Spot
        {
            public string id;
            public string title;
            public string[] facts = Array.Empty<string>();
            public string[] picture = Array.Empty<string>();
            public bool canPick;
        }
    }
}
#endif

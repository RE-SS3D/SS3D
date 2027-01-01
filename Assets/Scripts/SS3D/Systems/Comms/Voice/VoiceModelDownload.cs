using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using UnityEngine.Networking;

namespace SS3D.Systems.Comms.Voice
{
    /// <summary>
    /// Fetches a model once, by default voice typing's from SS3D's own <c>speech-model-1</c> release, and puts it in its folder. The folder
    /// only appears when the whole file has arrived and matches its fingerprint, so a model is there complete or not at all.
    /// </summary>
    public sealed class VoiceModelDownload : IDisposable
    {
        public enum Stage
        {
            Idle,
            Downloading,
            Unpacking,
            Failed,
        }

        public const int Megabytes = 100;
        public const string DefaultUrl = "https://github.com/SpaceStation3D/SS3D/releases/download/speech-model-1/ss3d-speech-model-en-1.zip";
        public const string DefaultSha256 = "9c5963adf7062d35f7da74ac2ddb0bc1ce08c147bbbd17e6193bfc496e47af76";

        private readonly string _folder;
        private readonly string _url;
        private readonly string _sha256;
        private UnityWebRequest _request;
        private int _attempt;

        public VoiceModelDownload(string folder, string url = DefaultUrl, string sha256 = DefaultSha256)
        {
            _folder = folder;
            _url = url;
            _sha256 = sha256;
        }

        public Stage State { get; private set; }

        public bool IsRunning => State is Stage.Downloading or Stage.Unpacking;

        /// <summary>How much has arrived, 0 to 1.</summary>
        public float Progress => State == Stage.Unpacking ? 1f : _request != null ? Math.Max(0f, _request.downloadProgress) : 0f;

        /// <summary>What went wrong, for the player; null unless <see cref="Stage.Failed"/>.</summary>
        public string Problem { get; private set; }

        /// <summary>What went wrong, for the log.</summary>
        public Exception Error { get; private set; }

        public void Start()
        {
            if (IsRunning) return;

            // Its own file each time: a cancelled request can take a while to let go of the last one.
            string zip = $"{_folder}.{++_attempt}.zip";
            Problem = null;
            Error = null;
            State = Stage.Downloading;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_folder));
                UnityWebRequest request = new(_url, UnityWebRequest.kHttpVerbGET)
                {
                    downloadHandler = new DownloadHandlerFile(zip) { removeFileOnAbort = true },
                };
                _request = request;
                request.SendWebRequest().completed += _ => Finish(request, zip);
            }
            catch (Exception exception)
            {
                _request?.Dispose();
                _request = null;
                Fail("Couldn’t save the download. Is the disk full?", exception);
            }
        }

        /// <summary>Stops a download. Unpacking takes a second and runs to its end.</summary>
        public void Cancel()
        {
            if (State != Stage.Downloading) return;

            // Forgotten at once: an abort can hang while the server isn't answering.
            UnityWebRequest request = _request;
            _request = null;
            State = Stage.Idle;
            request?.Abort();
        }

        public void Dispose() => Cancel();

        private async void Finish(UnityWebRequest request, string zip)
        {
            bool arrived = request.result == UnityWebRequest.Result.Success;
            string error = request.error;
            request.Dispose();
            if (_request != request)
            {
                DeleteQuietly(zip);
                return;
            }

            _request = null;
            if (!arrived)
            {
                DeleteQuietly(zip);
                Fail("The download didn’t finish. Check your connection and try again.", new IOException(error));
                return;
            }

            State = Stage.Unpacking;
            try
            {
                await Task.Run(() => Unpack(zip));
                State = Stage.Idle;
            }
            catch (InvalidDataException exception)
            {
                Fail("The download was damaged. Try again.", exception);
            }
            catch (Exception exception)
            {
                Fail("Couldn’t save the download. Is the disk full?", exception);
            }
            finally
            {
                DeleteQuietly(zip);
            }
        }

        private void Unpack(string zip)
        {
            string actual = Sha256Of(zip);
            if (!actual.Equals(_sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"The model's fingerprint is {actual}, expected {_sha256}");

            string unpacked = _folder + ".new";
            if (Directory.Exists(unpacked)) Directory.Delete(unpacked, true);
            ZipFile.ExtractToDirectory(zip, unpacked);
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
            Directory.Move(unpacked, _folder);
        }

        private static string Sha256Of(string path)
        {
            using SHA256 sha = SHA256.Create();
            using FileStream file = File.OpenRead(path);
            return string.Concat(sha.ComputeHash(file).Select(b => b.ToString("x2")));
        }

        private void Fail(string problem, Exception error)
        {
            Problem = problem;
            Error = error;
            State = Stage.Failed;
        }

        private static void DeleteQuietly(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
                // Left behind, it is only overwritten by the next try.
            }
            catch (UnauthorizedAccessException)
            {
                // Same.
            }
        }
    }
}

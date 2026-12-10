using System;
using System.Collections;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using NUnit.Framework;
using SS3D.Systems.Comms.Voice;
using UnityEngine.TestTools;

namespace SS3D.Tests.EditMode
{
    /// <summary>The speech model's folder is there complete or not at all, and a failure can be tried again.</summary>
    public class VoiceModelDownloadTests
    {
        private string _root;
        private string _zip;

        private string Folder => Path.Combine(_root, "VoiceModel");

        private string Url => new Uri(_zip).AbsoluteUri;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "ss3d-voice-" + Guid.NewGuid().ToString("N"));
            string content = Path.Combine(_root, "content");
            Directory.CreateDirectory(content);
            File.WriteAllText(Path.Combine(content, "tokens.txt"), "hello");
            _zip = Path.Combine(_root, "served.zip");
            ZipFile.CreateFromDirectory(content, _zip);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_root, true);

        [UnityTest]
        public IEnumerator GoodDownload_PutsTheModelInItsFolder()
        {
            using VoiceModelDownload download = new(Folder, Url, Sha256(_zip));
            yield return Run(download);

            Assert.AreEqual(VoiceModelDownload.Stage.Idle, download.State, download.Error?.ToString());
            Assert.AreEqual("hello", File.ReadAllText(Path.Combine(Folder, "tokens.txt")));
            AssertNothingLeftBehind();
        }

        [UnityTest]
        public IEnumerator WrongFile_LeavesNoModel_AndCanBeTriedAgain()
        {
            string good = Sha256(_zip);
            byte[] bytes = File.ReadAllBytes(_zip);
            // A sound zip, so only its fingerprint gives it away.
            File.Delete(_zip);
            using (ZipArchive other = ZipFile.Open(_zip, ZipArchiveMode.Create))
            {
                using StreamWriter writer = new(other.CreateEntry("tokens.txt").Open());
                writer.Write("something else");
            }

            using VoiceModelDownload download = new(Folder, Url, good);
            yield return Run(download);

            Assert.AreEqual(VoiceModelDownload.Stage.Failed, download.State);
            StringAssert.Contains("damaged", download.Problem);
            Assert.IsFalse(Directory.Exists(Folder));
            AssertNothingLeftBehind();

            File.WriteAllBytes(_zip, bytes);
            yield return Run(download);

            Assert.AreEqual(VoiceModelDownload.Stage.Idle, download.State, download.Error?.ToString());
            Assert.IsTrue(Directory.Exists(Folder));
        }

        [UnityTest]
        public IEnumerator MissingFile_Fails()
        {
            using VoiceModelDownload download = new(Folder, Url + ".gone", Sha256(_zip));
            yield return Run(download);

            Assert.AreEqual(VoiceModelDownload.Stage.Failed, download.State);
            StringAssert.Contains("connection", download.Problem);
            Assert.IsFalse(Directory.Exists(Folder));
            AssertNothingLeftBehind();
        }

        [UnityTest]
        public IEnumerator CancelledDownload_StaysCancelled()
        {
            // Takes the connection and never answers, so there is something to cancel.
            TcpListener silent = new(IPAddress.Loopback, 0);
            silent.Start();
            try
            {
                using VoiceModelDownload download = new(Folder, $"https://127.0.0.1:{((IPEndPoint)silent.LocalEndpoint).Port}/model.zip", Sha256(_zip));
                download.Start();
                yield return null;
                Assert.AreEqual(VoiceModelDownload.Stage.Downloading, download.State, download.Error?.ToString());
                download.Cancel();

                Assert.AreEqual(VoiceModelDownload.Stage.Idle, download.State);

                // The connection breaking afterwards isn't a failure to show.
                silent.Stop();
                DateTime until = DateTime.UtcNow.AddSeconds(1);
                while (DateTime.UtcNow < until) yield return null;
                Assert.AreEqual(VoiceModelDownload.Stage.Idle, download.State);
                Assert.IsNull(download.Problem);
            }
            finally
            {
                silent.Stop();
            }
        }

        private static IEnumerator Run(VoiceModelDownload download)
        {
            download.Start();
            return Wait(download);
        }

        private static IEnumerator Wait(VoiceModelDownload download)
        {
            DateTime limit = DateTime.UtcNow.AddSeconds(10);
            while (download.IsRunning && DateTime.UtcNow < limit) yield return null;

            Assert.IsFalse(download.IsRunning, "The download never ended.");
        }

        private static string Sha256(string path)
        {
            using SHA256 sha = SHA256.Create();
            return string.Concat(sha.ComputeHash(File.ReadAllBytes(path)).Select(b => b.ToString("x2")));
        }

        private void AssertNothingLeftBehind()
        {
            Assert.IsEmpty(Directory.GetFiles(_root, "VoiceModel*.zip"), "The zip was left behind.");
            Assert.IsFalse(Directory.Exists(Folder + ".new"), "The half-unpacked folder was left behind.");
        }
    }
}

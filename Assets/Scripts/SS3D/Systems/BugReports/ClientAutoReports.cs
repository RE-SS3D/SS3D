#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using FishNet;
using FishNet.Broadcast;
using FishNet.Transporting;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Networking;
using SS3D.Systems.Rounds;
using SS3D.Systems.Settings;
using UnityEngine;

namespace SS3D.Systems.BugReports
{
    /// <summary>Client → server: a report the client sent by itself (<see cref="ClientAutoReports"/>).</summary>
    [Serializable]
    public struct ClientAutoReportMessage : IBroadcast
    {
        /// <summary>"exception", "disconnect" or "crash".</summary>
        public string Reason;
        public string Summary;
        /// <summary>Stack trace, or the end of the previous session's player log after a crash.</summary>
        public string Details;
        /// <summary>The player's warnings and errors before it happened (<see cref="BugReportLogTail"/>).</summary>
        public string[] LogTail;
        public string Version;
        public string Os;
        public string Gpu;
        public string OccurredAtUtc;
    }

    /// <summary>
    /// Player builds, clients only: sends a report without the player pressing F8 when this game hits an exception
    /// (first of each kind per session), loses its connection without having chosen to leave, or crashed last time
    /// (the session marker was still there at start). Reports wait on disk until the next accepted login, so a lost
    /// connection or a crash still arrives once the player rejoins. Two playtests on 2026-12-04/05 sent no F8 reports.
    /// The player turns it off with Settings → Display → Send error reports.
    /// </summary>
    public static class ClientAutoReports
    {
        /// <summary>At most this many exception reports per session; the server caps per player too.</summary>
        public const int MaxExceptionReportsPerSession = 5;

        public const string ForceFlag = "-client-reports";

        private const string PendingFile = "pending-client-reports.json";
        private const string SessionMarkerFile = "session-running";
        private const int CrashLogLines = 80;

        [Serializable]
        private sealed class PendingList
        {
            public List<ClientAutoReportMessage> Reports = new();
        }

        private static readonly HashSet<string> ReportedSignatures = new();
        private static readonly object Gate = new();
        private static PendingList Pending = new();
        private static bool Installed;
        private static float OnlineSince;

        private static string DataFolder => UnityEngine.Application.persistentDataPath;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            // The Editor and headless runs (servers, test clients) never report on their own; -client-reports forces it
            // on in a headless client so the harness can check the path.
            bool forced = Array.IndexOf(Environment.GetCommandLineArgs(), ForceFlag) >= 0;
            if (Installed || UnityEngine.Application.isEditor || (UnityEngine.Application.isBatchMode && !forced))
            {
                return;
            }

            Installed = true;
            LoadPending();
            CheckPreviousSessionCrashed();

            RuntimeLogHandler.InstalledExceptionWritten += OnException;
            ConnectionNotices.LoginAccepted += OnLoginAccepted;
            UnityEngine.Application.quitting += OnQuitting;
        }

        private static void CheckPreviousSessionCrashed()
        {
            string marker = Path.Combine(DataFolder, SessionMarkerFile);
            try
            {
                if (File.Exists(marker))
                {
                    string startedAt = File.ReadAllText(marker).Trim();
                    Queue(NewReport(BugReportText.CrashReason, $"Last session ended without quitting (started {startedAt})",
                        PreviousPlayerLogTail(), Array.Empty<string>()));
                }

                File.WriteAllText(marker, DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss'Z'"));
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        /// <summary>The end of Unity's previous player log (Player-prev.log beside the current one).</summary>
        private static string PreviousPlayerLogTail()
        {
            string current = UnityEngine.Application.consoleLogPath;
            if (string.IsNullOrEmpty(current))
            {
                return "";
            }

            string previous = Path.Combine(Path.GetDirectoryName(current) ?? "",
                Path.GetFileNameWithoutExtension(current) + "-prev" + Path.GetExtension(current));
            try
            {
                string[] lines = File.ReadAllLines(previous);
                return string.Join("\n", lines.Skip(Math.Max(0, lines.Length - CrashLogLines)));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return "";
            }
        }

        private static void OnQuitting()
        {
            ConnectionNotices.MarkLeavingByChoice();
            try
            {
                File.Delete(Path.Combine(DataFolder, SessionMarkerFile));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }

        /// <summary>Any thread: the handler wrote a new exception.</summary>
        private static void OnException(Exception exception)
        {
            string signature = RuntimeLogHandler.SignatureOf(exception);
            lock (Gate)
            {
                if (ReportedSignatures.Count >= MaxExceptionReportsPerSession || !ReportedSignatures.Add(signature))
                {
                    return;
                }
            }

            string summary = $"{exception.GetType().Name}: {exception.Message}";
            string details = exception.ToString();
            UniTask.Post(() =>
            {
                Queue(NewReport("exception", summary, details, BugReportLogTail.Snapshot()));
                TrySendPending();
            });
        }

        private static void OnLoginAccepted()
        {
            OnlineSince = Time.realtimeSinceStartup;
            if (InstanceFinder.ClientManager != null)
            {
                InstanceFinder.ClientManager.OnClientConnectionState -= OnClientConnectionState;
                InstanceFinder.ClientManager.OnClientConnectionState += OnClientConnectionState;
            }

            TrySendPending();
        }

        private static void OnClientConnectionState(ClientConnectionStateArgs args)
        {
            if (args.ConnectionState != LocalConnectionState.Stopped || !ConnectionNotices.LoginWasAccepted
                || ConnectionNotices.LeavingByChoice || ConnectionNotices.HasReason)
            {
                return;
            }

            int minutes = Mathf.RoundToInt((Time.realtimeSinceStartup - OnlineSince) / 60f);
            Queue(NewReport("disconnect", $"Connection lost after {minutes} min online", "", BugReportLogTail.Snapshot()));
        }

        private static ClientAutoReportMessage NewReport(string reason, string summary, string details, string[] logTail)
        {
            return new ClientAutoReportMessage
            {
                Reason = reason,
                Summary = BugReportText.Clamp(summary, BugReportText.MaxSummaryLength),
                Details = BugReportText.ClampAutoDetails(reason, details),
                LogTail = BugReportText.ClampLog(logTail),
                Version = BuildInfo.Label,
                Os = SystemInfo.operatingSystem,
                Gpu = SystemInfo.graphicsDeviceName,
                OccurredAtUtc = DateTime.UtcNow.ToString("o"),
            };
        }

        /// <summary>The player's Send error reports setting; true until settings load (the check repeats before sending).</summary>
        private static bool Allowed => !SubSystems.TryGet(out PlayerSettingsSubSystem settings) || settings.Settings.Display.SendErrorReports;

        private static void Queue(ClientAutoReportMessage report)
        {
            if (!Allowed)
            {
                return;
            }

            lock (Gate)
            {
                Pending.Reports.Add(report);
                // A client that never gets back online keeps only the latest few.
                while (Pending.Reports.Count > MaxExceptionReportsPerSession + 2)
                {
                    Pending.Reports.RemoveAt(0);
                }
            }

            SavePending();
        }

        /// <summary>Main thread: sends everything waiting once this client is logged in.</summary>
        private static void TrySendPending()
        {
            if (InstanceFinder.ClientManager == null || !InstanceFinder.ClientManager.Started || !ConnectionNotices.LoginWasAccepted)
            {
                return;
            }

            ClientAutoReportMessage[] reports;
            lock (Gate)
            {
                reports = Pending.Reports.ToArray();
                Pending.Reports.Clear();
            }

            // Turned off since these were queued: drop them unsent.
            if (reports.Length == 0 || !Allowed)
            {
                SavePending();
                return;
            }

            foreach (ClientAutoReportMessage report in reports)
            {
                InstanceFinder.ClientManager.Broadcast(report);
            }

            SavePending();
        }

        private static void LoadPending()
        {
            try
            {
                string path = Path.Combine(DataFolder, PendingFile);
                if (File.Exists(path))
                {
                    Pending = JsonUtility.FromJson<PendingList>(File.ReadAllText(path)) ?? new PendingList();
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Pending = new PendingList();
            }
        }

        private static void SavePending()
        {
            string json;
            lock (Gate)
            {
                json = JsonUtility.ToJson(Pending);
            }

            try
            {
                File.WriteAllText(Path.Combine(DataFolder, PendingFile), json);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Log.Warning(typeof(ClientAutoReports), "Could not save pending client reports: {error}", Logs.ClientOnly, exception.Message);
            }
        }
    }
}

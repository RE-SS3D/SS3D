#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Logging
{
    /// <summary>
    /// Player builds only: wraps Unity's log handler so the player log can be read after a playtest.
    /// Every line gets a UTC timestamp, an exception that repeats (the same type, message and throwing method) or an
    /// identical error line is written once a minute and otherwise counted, and each exception is mirrored into the
    /// structured log (whose own file sink keeps every line) so the server's
    /// LogServer.json and its watcher see it. A 2026-12-05 playtest wrote 24,000 identical NullReferenceExceptions,
    /// one a frame, into unity.log and none into LogServer.json.
    /// </summary>
    public sealed class RuntimeLogHandler : ILogHandler
    {
        /// <summary>How long one exception signature stays quiet after it is written.</summary>
        public const float RepeatWindowSeconds = 60f;

        private sealed class Signature
        {
            public double WindowStart;
            public int Suppressed;
        }

        /// <summary>Error lines that carry changing values are all distinct; expired ones are dropped past this.</summary>
        private const int MaxSignatures = 512;

        private static RuntimeLogHandler Installed;

        private readonly ILogHandler _inner;
        private readonly Func<double> _clock;
        private readonly Dictionary<string, Signature> _signatures = new();
        private readonly object _lock = new();

        public RuntimeLogHandler(ILogHandler inner, Func<double> clock)
        {
            _inner = inner;
            _clock = clock;
        }

        /// <summary>Raised for every exception that is written (not for suppressed repeats), with the repeats it summarises.</summary>
        public event Action<Exception, int> ExceptionWritten;

        /// <summary>Exceptions written plus suppressed since start, for the client health report.</summary>
        public int ExceptionCount { get; private set; }

        public static int TotalExceptions => Installed?.ExceptionCount ?? 0;

        /// <summary>
        /// Raised for each exception the installed handler writes (the first of its kind per minute). May run on any
        /// thread: a listener that touches Unity or the network must hop to the main thread.
        /// </summary>
        public static event Action<Exception> InstalledExceptionWritten;

        /// <summary>Installs the handler once, in player builds; the Editor keeps Unity's own so tests see every log.</summary>
        public static void Install()
        {
            if (Installed != null || Application.isEditor)
            {
                return;
            }

            Installed = new RuntimeLogHandler(Debug.unityLogger.logHandler, () => Time.realtimeSinceStartupAsDouble);
            Installed.ExceptionWritten += MirrorToStructuredLog;
            Debug.unityLogger.logHandler = Installed;
        }

        public void LogFormat(UnityEngine.LogType logType, Object context, string format, params object[] args)
        {
            format ??= string.Empty;
            if (logType is UnityEngine.LogType.Error or UnityEngine.LogType.Assert)
            {
                string text = format;
                if (args is { Length: > 0 })
                {
                    try { text = string.Format(format, args); }
                    catch (FormatException) { }
                }

                if (!ShouldWrite("line|" + text, countAsException: false, out int dropped))
                {
                    return;
                }

                if (dropped > 0)
                {
                    _inner.LogFormat(UnityEngine.LogType.Error, context, "{0}{1} more of the next line in the last {2:0} s were not written",
                        Stamp(), dropped, RepeatWindowSeconds);
                }
            }

            _inner.LogFormat(logType, context, Stamp() + format, args);
        }

        public void LogException(Exception exception, Object context)
        {
            if (!ShouldWrite(exception, out int suppressed))
            {
                return;
            }

            if (suppressed > 0)
            {
                _inner.LogFormat(UnityEngine.LogType.Error, context, "{0}{1} more of this exception in the last {2:0} s were not written",
                    Stamp(), suppressed, RepeatWindowSeconds);
            }

            _inner.LogException(exception, context);
            ExceptionWritten?.Invoke(exception, suppressed);
            if (ReferenceEquals(this, Installed))
            {
                InstalledExceptionWritten?.Invoke(exception);
            }
        }

        /// <summary>
        /// True when <paramref name="exception"/> should be written: the first of its signature, or the first after the
        /// window ran out, in which case <paramref name="suppressed"/> holds how many were dropped in between.
        /// </summary>
        public bool ShouldWrite(Exception exception, out int suppressed) =>
            ShouldWrite(SignatureOf(exception), countAsException: true, out suppressed);

        private bool ShouldWrite(string key, bool countAsException, out int suppressed)
        {
            double now = _clock();
            lock (_lock)
            {
                if (countAsException)
                {
                    ExceptionCount++;
                }

                if (_signatures.TryGetValue(key, out Signature signature) && now - signature.WindowStart < RepeatWindowSeconds)
                {
                    signature.Suppressed++;
                    suppressed = 0;
                    return false;
                }

                suppressed = signature?.Suppressed ?? 0;
                if (_signatures.Count >= MaxSignatures)
                {
                    PruneExpired(now);
                }

                _signatures[key] = new Signature { WindowStart = now };
                return true;
            }
        }

        private void PruneExpired(double now)
        {
            List<string> expired = new();
            foreach (KeyValuePair<string, Signature> pair in _signatures)
            {
                if (now - pair.Value.WindowStart >= RepeatWindowSeconds)
                {
                    expired.Add(pair.Key);
                }
            }

            foreach (string key in expired)
            {
                _signatures.Remove(key);
            }
        }

        /// <summary>Type, message and the method that threw: the same bug, whatever the object.</summary>
        public static string SignatureOf(Exception exception)
        {
            if (exception == null)
            {
                return "null";
            }

            string site = exception.TargetSite != null
                ? $"{exception.TargetSite.DeclaringType?.FullName}.{exception.TargetSite.Name}"
                : FirstStackLine(exception.StackTrace);
            return $"{exception.GetType().FullName}|{exception.Message}|{site}";
        }

        private static string FirstStackLine(string stackTrace)
        {
            if (string.IsNullOrEmpty(stackTrace))
            {
                return string.Empty;
            }

            int end = stackTrace.IndexOf('\n');
            return (end < 0 ? stackTrace : stackTrace.Substring(0, end)).Trim();
        }

        private static string Stamp() => DateTime.UtcNow.ToString("HH:mm:ss.fff ");

        private static void MirrorToStructuredLog(Exception exception, int suppressed)
        {
            string site = exception.TargetSite != null
                ? $"{exception.TargetSite.DeclaringType?.Name}.{exception.TargetSite.Name}"
                : FirstStackLine(exception.StackTrace);
            Log.Error(typeof(RuntimeLogHandler), exception, "Unhandled {exceptionType} in {site}: {message} ({suppressed} repeats before this one)",
                Logs.Important, exception.GetType().Name, site, exception.Message, suppressed);
        }
    }
}

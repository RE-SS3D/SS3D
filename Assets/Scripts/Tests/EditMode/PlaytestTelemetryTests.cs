using System;
using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Logging;
using SS3D.Systems.BugReports;
using SS3D.Systems.Rounds;
using UnityEngine;
using LogType = UnityEngine.LogType;
using Object = UnityEngine.Object;

namespace SS3D.Tests.EditMode
{
    /// <summary>The pure parts of the playtest telemetry: repeated-exception collapsing and the ServerPerf window.</summary>
    public sealed class PlaytestTelemetryTests
    {
        private sealed class RecordingHandler : ILogHandler
        {
            public readonly List<string> Lines = new();
            public int Exceptions;

            public void LogFormat(LogType logType, Object context, string format, params object[] args) =>
                Lines.Add(string.Format(format, args));

            public void LogException(Exception exception, Object context) => Exceptions++;
        }

        private static Exception Thrown()
        {
            try
            {
                object nothing = null;
                _ = nothing.ToString();
            }
            catch (Exception exception)
            {
                return exception;
            }

            return null;
        }

        [Test]
        public void RepeatedException_IsWrittenOncePerWindow_ThenSummarised()
        {
            double now = 0d;
            RecordingHandler inner = new();
            RuntimeLogHandler handler = new(inner, () => now);

            for (int i = 0; i < 100; i++)
            {
                handler.LogException(Thrown(), null);
            }

            Assert.AreEqual(1, inner.Exceptions);
            Assert.AreEqual(100, handler.ExceptionCount);

            now = RuntimeLogHandler.RepeatWindowSeconds + 1d;
            handler.LogException(Thrown(), null);
            Assert.AreEqual(2, inner.Exceptions);
            StringAssert.Contains("99 more of this exception", inner.Lines[inner.Lines.Count - 1]);
        }

        [Test]
        public void DifferentExceptions_AreEachWritten()
        {
            RecordingHandler inner = new();
            RuntimeLogHandler handler = new(inner, () => 0d);

            handler.LogException(Thrown(), null);
            handler.LogException(new InvalidOperationException("other"), null);

            Assert.AreEqual(2, inner.Exceptions);
        }

        [Test]
        public void RepeatedErrorLine_IsCollapsed_ButOtherLinesPass()
        {
            RecordingHandler inner = new();
            RuntimeLogHandler handler = new(inner, () => 0d);

            for (int i = 0; i < 10; i++)
            {
                handler.LogFormat(LogType.Error, null, "{0}", "An exception occurred while invoking X");
                handler.LogFormat(LogType.Log, null, "{0}", "info");
            }

            Assert.AreEqual(1, inner.Lines.FindAll(line => line.Contains("An exception occurred")).Count);
            Assert.AreEqual(10, inner.Lines.FindAll(line => line.EndsWith("info")).Count);
        }

        [Test]
        public void PerfWindow_ReportsSlowFramesAndMissedTicks()
        {
            ServerPerfWindow window = new();
            // One tick in each of the first 60 frames.
            for (int i = 0; i < 95; i++)
            {
                if (i < 60)
                {
                    window.AddTick();
                }

                window.AddFrame(1d / 60d);
            }

            for (int i = 0; i < 5; i++)
            {
                window.AddFrame(0.2d);
            }

            // The next frame ran three of them back to back (101 frames, 2.6 s: 78 ticks due, 63 ran).
            window.AddTick();
            window.AddTick();
            window.AddTick();
            window.AddFrame(1d / 60d);

            ServerPerfWindow.Summary summary = window.Summarise(30);

            Assert.AreEqual(5, summary.Hitches);
            Assert.AreEqual(200f, summary.MaxMs, 0.01f);
            Assert.AreEqual(1000f / 60f, summary.P95Ms, 0.01f);
            Assert.AreEqual(15, summary.TickDeficit);
            Assert.AreEqual(1, summary.MultiTickFrames);
            Assert.AreEqual(3, summary.MaxTicksInFrame);
            Assert.AreEqual(101 / summary.Seconds, summary.Fps, 1e-6);
        }

        [Test]
        public void ClientReports_AreCappedPerPlayerPerHour()
        {
            ClientReportLimiter limiter = new();
            for (int i = 0; i < ClientReportLimiter.MaxPerHour; i++)
            {
                Assert.IsTrue(limiter.TryTake("a", i));
            }

            Assert.IsFalse(limiter.TryTake("a", 100f));
            Assert.IsTrue(limiter.TryTake("b", 100f), "another player has their own allowance");
            Assert.IsTrue(limiter.TryTake("a", 3600f), "the oldest report leaves the hour window");
        }
    }
}

using System;
using System.Collections.Generic;
using FishNet.Managing.Statistic;
using FishNet.Transporting;
using NUnit.Framework;
using SS3D.Logging;
using SS3D.Systems.BugReports;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.PlayerControl.Messages;
using SS3D.Systems.Rounds;
using UnityEngine;
using UnityEngine.LowLevel;
using LogType = UnityEngine.LogType;
using Object = UnityEngine.Object;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The pure parts of the playtest telemetry: repeated-exception collapsing, the ServerPerf and ClientHealth windows,
    /// the client frame probe's player-loop instrumenting, and the server hitch line's tick stages.
    /// </summary>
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
        public void ClientFrameWindow_NamesTheSlowestFramesPhaseAndCountsGc()
        {
            ClientFrameWindow window = new();
            for (int i = 0; i < 95; i++)
            {
                window.AddFrame(10f, 0, "TimeUpdate.WaitForLastPresentationAndUpdateTime", 6f);
            }

            window.AddFrame(150f, 0, "EarlyUpdate.UpdatePreloading", 140f);
            window.AddFrame(640f, 1, "Update.ScriptRunBehaviourUpdate", 600f);
            window.AddFrame(120f, 1, "PostLateUpdate.FinishFrameRendering", 100f);
            window.AddFrame(10f, 0, "TimeUpdate.WaitForLastPresentationAndUpdateTime", 6f);
            window.AddFrame(10f, 0, "TimeUpdate.WaitForLastPresentationAndUpdateTime", 6f);

            ClientFrameWindow.Summary summary = window.Summarise();

            Assert.AreEqual(3, summary.Hitches);
            Assert.AreEqual(2, summary.GcCollections);
            Assert.AreEqual(640f, summary.MaxMs, 0.01f);
            Assert.AreEqual("Update.ScriptRunBehaviourUpdate", summary.WorstPhase);
            Assert.AreEqual(600f, summary.WorstPhaseMs, 0.01f);
            Assert.AreEqual(1, summary.WorstGcCollections);
            Assert.AreEqual(100 / 1.88f, summary.Fps, 0.01f);

            window.Clear();
            Assert.AreEqual(0, window.Frames);
            Assert.AreEqual(string.Empty, window.Summarise().WorstPhase ?? string.Empty);
        }

        [Test]
        public void HitchLogGate_WritesTheSlowestHitchOfEachInterval()
        {
            HitchLogGate gate = new(5f);

            gate.Add(10f, 120f, "map load");
            Assert.IsTrue(gate.TryTake(10f, out HitchLogGate.Line first), "the first hitch after a quiet spell is written at once");
            Assert.AreEqual(120f, first.FrameMs);
            Assert.AreEqual(0f, first.SecondsAgo, 1e-6f);
            Assert.AreEqual(1, first.Hitches);

            gate.Add(11f, 815f, "round start");
            gate.Add(12f, 260f, "embark");
            Assert.IsFalse(gate.TryTake(12f, out _), "held back inside the interval");

            Assert.IsTrue(gate.TryTake(15f, out HitchLogGate.Line second), "written once the interval is up, without a new hitch");
            Assert.AreEqual(815f, second.FrameMs, "the slowest, not the first");
            Assert.AreEqual("round start", second.Detail);
            Assert.AreEqual(4f, second.SecondsAgo, 1e-6f);
            Assert.AreEqual(2, second.Hitches);

            Assert.IsFalse(gate.TryTake(30f, out _), "nothing to write without a hitch");
        }

        [Test]
        public void ClientFrameWindow_KeepsTheSlowestFramesBreakdown()
        {
            ClientFrameWindow window = new();
            window.AddFrame(150f, 0, "EarlyUpdate.UpdatePreloading", 140f, "EarlyUpdate.UpdatePreloading 140 ms, gc 0; tick 1 ms");
            window.AddFrame(990f, 4, "Update.ScriptRunBehaviourUpdate", 805f, "Update.ScriptRunBehaviourUpdate 805 ms, gc 4; tick 790 ms");
            window.AddFrame(10f, 0, "TimeUpdate.WaitForLastPresentationAndUpdateTime", 6f);

            Assert.AreEqual("Update.ScriptRunBehaviourUpdate 805 ms, gc 4; tick 790 ms", window.Summarise().WorstBreakdown);

            window.Clear();
            window.AddFrame(20f, 0, "Update.ScriptRunBehaviourUpdate", 15f);
            Assert.AreEqual(string.Empty, window.Summarise().WorstBreakdown, "a minute without hitches has no breakdown");
        }

        [Test]
        public void ClientFrameTimings_AveragesFrames_AndLeavesOutUnmeasuredGpuTime()
        {
            ClientFrameTimings timings = new();
            timings.AddFrame(new FrameTiming { cpuMainThreadFrameTime = 10d, cpuMainThreadPresentWaitTime = 30d, cpuRenderThreadFrameTime = 4d, gpuFrameTime = 40d });
            timings.AddFrame(new FrameTiming { cpuMainThreadFrameTime = 20d, cpuMainThreadPresentWaitTime = 10d, cpuRenderThreadFrameTime = 6d, gpuFrameTime = 0d });

            ClientFrameTimings.Summary summary = timings.Summarise();
            Assert.AreEqual(15f, summary.MainThreadMs, 0.001f);
            Assert.AreEqual(20f, summary.PresentWaitMs, 0.001f);
            Assert.AreEqual(5f, summary.RenderThreadMs, 0.001f);
            Assert.AreEqual(40f, summary.GpuMs, 0.001f, "a frame the driver did not time is not a 0 ms frame");

            timings.Clear();
            Assert.AreEqual(0f, timings.Summarise().GpuMs, "nothing measured reads 0, not NaN");
        }

        private struct FakeTop
        {
        }

        private struct FakeChild
        {
        }

        [Test]
        public void ClientFrameProbe_MarksEverySecondLevelSystem_AndStripRestoresTheLoop()
        {
            PlayerLoopSystem child = new() { type = typeof(FakeChild) };
            PlayerLoopSystem root = new()
            {
                subSystemList = new[]
                {
                    new PlayerLoopSystem { type = typeof(FakeTop), subSystemList = new[] { child, child } },
                    new PlayerLoopSystem { type = typeof(FakeChild) },
                },
            };

            List<string> names = new();
            PlayerLoopSystem instrumented = ClientFrameProbe.Instrument(root, index => () => { }, names);

            CollectionAssert.AreEqual(new[] { "FakeTop.FakeChild", "FakeTop.FakeChild", ClientFrameProbe.OutsidePlayerLoop }, names);
            PlayerLoopSystem[] marked = instrumented.subSystemList[0].subSystemList;
            Assert.AreEqual(5, marked.Length);
            Assert.AreEqual(typeof(ClientFrameProbe.Marker), marked[0].type);
            Assert.AreEqual(typeof(FakeChild), marked[1].type);
            Assert.AreEqual(typeof(ClientFrameProbe.Marker), marked[4].type);
            Assert.AreEqual(2, root.subSystemList[0].subSystemList.Length, "the original loop is left alone");

            PlayerLoopSystem stripped = ClientFrameProbe.Strip(instrumented);
            Assert.AreEqual(2, stripped.subSystemList[0].subSystemList.Length);
            Assert.AreEqual(typeof(FakeChild), stripped.subSystemList[0].subSystemList[1].type);
        }

        [Test]
        public void ServerTickStages_NamesTheFramesTickTimeAndSlowestChannels()
        {
            ServerTickStages stages = new();
            stages.RecordChannel(0, "atmos", 10d);
            stages.RecordChannel(1, "electricity", 2d);
            stages.AddTickMs(5d);
            stages.CloseFrame();
            Assert.AreEqual("tick 5 ms (atmos 10 ms, electricity 2 ms)", stages.Describe(), "a channel's first record counts its whole total");

            stages.RecordChannel(0, "atmos", 410d);
            stages.RecordChannel(1, "electricity", 2.5d);
            stages.RecordChannel(2, "health", 30d);
            stages.AddTickMs(200d);
            stages.AddTickMs(250d);
            stages.CloseFrame();
            Assert.AreEqual("tick 450 ms (atmos 400 ms, health 30 ms, other 20 ms)", stages.Describe(),
                "ticks add up; a channel under 1 ms is left out; tick time outside every channel is other");

            stages.RecordChannel(0, "atmos", 410d);
            stages.RecordChannel(1, "electricity", 2.5d);
            stages.RecordChannel(2, "health", 30d);
            stages.AddTickMs(144d);
            stages.CloseFrame();
            Assert.AreEqual("tick 144 ms (other 144 ms)", stages.Describe(), "a slow tick no channel explains");

            stages.RecordChannel(0, "atmos", 410d);
            stages.RecordChannel(1, "electricity", 2.5d);
            stages.RecordChannel(2, "health", 30d);
            stages.CloseFrame();
            Assert.AreEqual("tick 0 ms", stages.Describe(), "a frame without ticks");
        }

        [Test]
        public void ClientSystemProbe_ReadsTheMachineAndDisplay()
        {
            ClientSystemReport report = ClientSystemProbe.Read();

            Assert.IsFalse(string.IsNullOrEmpty(report.Gpu), "GPU name");
            Assert.IsFalse(string.IsNullOrEmpty(report.Cpu), "CPU name");
            Assert.Greater(report.Cores, 0);
            Assert.Greater(report.RamMb, 0);
            Assert.IsFalse(string.IsNullOrEmpty(report.Quality), "quality tier name");
            Assert.Greater(report.RenderScale, 0f);
            Assert.AreEqual(report, ClientSystemProbe.Read(), "an unchanged machine reads equal, so the client does not resend it");
        }

        [Test]
        public void ClientSystemWatch_SendsTheFirstReportAndEachChangeOnceItSettles()
        {
            ClientSystemWatch watch = new();
            ClientSystemReport fsr = new() { Upscaler = "FSR", ScreenWidth = 1440 };
            Assert.IsFalse(watch.ShouldSend(fsr, 0f));
            Assert.IsTrue(watch.ShouldSend(fsr, ClientSystemWatch.SettleSeconds), "the first report");
            Assert.IsFalse(watch.ShouldSend(fsr, 60f), "nothing changed");

            ClientSystemReport stp = fsr;
            stp.Upscaler = "STP";
            for (int second = 0; second < 5; second++)
            {
                stp.ScreenWidth++;
                Assert.IsFalse(watch.ShouldSend(stp, 61f + second), "the window is still being dragged");
            }

            Assert.IsTrue(watch.ShouldSend(stp, 65f + ClientSystemWatch.SettleSeconds), "the change has settled");
            Assert.IsFalse(watch.ShouldSend(fsr, 70f));
            Assert.IsFalse(watch.ShouldSend(stp, 71f), "changed back before it settled");
            Assert.IsFalse(watch.ShouldSend(stp, 80f), "still what was last sent");
        }

        [Test]
        public void ClientSentStrings_AreClippedBeforeTheServerLogsThem()
        {
            Assert.AreEqual(string.Empty, PlayerSubSystem.Clip(null, 4));
            Assert.AreEqual("GeFo", PlayerSubSystem.Clip("GeForce RTX 4090", 4));
            Assert.AreEqual("RTX", PlayerSubSystem.Clip("RTX", 4));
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

        [Test]
        public void ServerNetRanking_ListsBusiestFirstAndSumsTheRest()
        {
            List<KeyValuePair<string, long>> counts = new()
            {
                new("SyncType", 600),
                new("ObserversRpc", 1200),
                new("Broadcast", 60),
                new("PingPong", 6),
            };

            Assert.AreEqual("ObserversRpc=20,SyncType=10,+2=1", ServerNetTraffic.Ranked(counts, 60f, 2));
            Assert.AreEqual("-", ServerNetTraffic.Ranked(new List<KeyValuePair<string, long>>(), 60f, 2));
        }

        [Test]
        public void TrafficTapSourceNames_NameTheSender()
        {
            Assert.AreEqual("ObserversRpc:PlaytestTelemetryTests#3",
                TrafficTap.SourceName(new TrafficTap.SourceKey(false, (ushort)PacketId.ObserversRpc, typeof(PlaytestTelemetryTests), 3)));
            Assert.AreEqual("SyncType:PlaytestTelemetryTests",
                TrafficTap.SourceName(new TrafficTap.SourceKey(false, (ushort)PacketId.SyncType, typeof(PlaytestTelemetryTests), 0)));
            Assert.AreEqual("Broadcast:Int32", TrafficTap.SourceName(new TrafficTap.SourceKey(true, (ushort)PacketId.Broadcast, typeof(List<int>), 7)),
                "an inbound broadcast is named by its handler's message type");
            Assert.AreEqual("ObjectDespawn", TrafficTap.SourceName(new TrafficTap.SourceKey(false, (ushort)PacketId.ObjectDespawn, null, 0)));
            Assert.AreEqual("LinkedRpc", TrafficTap.KindName(TrafficTap.LinkedRpcKind));
        }
    }
}

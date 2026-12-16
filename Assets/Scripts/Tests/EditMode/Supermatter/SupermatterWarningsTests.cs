using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Supermatter;

namespace EditorTests.Supermatter
{
    /// <summary>
    /// The warning schedule and the blast size against /tg/'s <c>_sm_delam.dm</c>, <c>count_down</c> and
    /// <c>calculate_explosion</c> (supermatter-engine.plan.md <c>warnings-delam</c>).
    /// </summary>
    public sealed class SupermatterWarningsTests
    {
        private readonly List<SupermatterRadioLine> _lines = new();

        [SetUp]
        public void SetUp() => _lines.Clear();

        [Test]
        public void NoWarning_AtOrBelowTheWarningPoint()
        {
            var warnings = new SupermatterWarnings();
            Assert.AreEqual(SupermatterAlarm.None,
                warnings.AfterStep(0f, 4f, 5f, SupermatterStatus.Warning, _lines));
            Assert.IsEmpty(_lines);
        }

        [Test]
        public void Faltering_GoesToEngineering_AtMostOnceAMinute()
        {
            var warnings = new SupermatterWarnings();
            Assert.AreEqual(SupermatterAlarm.Warning,
                warnings.AfterStep(0f, 10f, 10.5f, SupermatterStatus.Warning, _lines));
            Assert.AreEqual(1, _lines.Count);
            Assert.AreEqual(SupermatterWarnings.EngineeringChannelId, _lines[0].ChannelId);
            Assert.AreEqual("Danger! Crystal hyperstructure integrity faltering! Integrity: 89.5%", _lines[0].Text);

            Assert.AreEqual(SupermatterAlarm.None,
                warnings.AfterStep(59.5f, 20f, 21f, SupermatterStatus.Warning, _lines));
            Assert.AreEqual(1, _lines.Count);

            Assert.AreEqual(SupermatterAlarm.Warning,
                warnings.AfterStep(60f, 20f, 21f, SupermatterStatus.Warning, _lines));
            Assert.AreEqual(2, _lines.Count);
        }

        [Test]
        public void Healing_InWarning_GoesToEngineering()
        {
            var warnings = new SupermatterWarnings();
            warnings.AfterStep(0f, 40.01f, 40f, SupermatterStatus.Warning, _lines);
            Assert.AreEqual(SupermatterWarnings.EngineeringChannelId, _lines[0].ChannelId);
            StringAssert.StartsWith("Crystalline hyperstructure returning", _lines[0].Text);
        }

        [Test]
        public void Emergency_GoesToPublic_EveryThirtySeconds()
        {
            var warnings = new SupermatterWarnings();
            Assert.AreEqual(SupermatterAlarm.Emergency,
                warnings.AfterStep(0f, 80f, 80.5f, SupermatterStatus.Emergency, _lines));
            Assert.AreEqual(SupermatterWarnings.PublicChannelId, _lines[0].ChannelId);
            Assert.AreEqual("CRYSTAL DELAMINATION IMMINENT! Integrity: 19.5%", _lines[0].Text);

            warnings.AfterStep(29.5f, 81f, 82f, SupermatterStatus.Emergency, _lines);
            Assert.AreEqual(1, _lines.Count, "not before 30 s");
            warnings.AfterStep(30f, 81f, 82f, SupermatterStatus.Emergency, _lines);
            Assert.AreEqual(2, _lines.Count);
        }

        [Test]
        public void FastHealingFromEmergency_GoesToPublicOnce_ThenEngineeringForSixMinutes()
        {
            var warnings = new SupermatterWarnings();
            warnings.AfterStep(0f, 80f, 79.9f, SupermatterStatus.Emergency, _lines);
            Assert.AreEqual(SupermatterWarnings.PublicChannelId, _lines[0].ChannelId);
            StringAssert.StartsWith("Crystalline hyperstructure returning", _lines[0].Text);

            warnings.AfterStep(60f, 80f, 79.9f, SupermatterStatus.Emergency, _lines);
            Assert.AreEqual(SupermatterWarnings.EngineeringChannelId, _lines[1].ChannelId);

            warnings.AfterStep(360f, 80f, 79.9f, SupermatterStatus.Emergency, _lines);
            Assert.AreEqual(SupermatterWarnings.PublicChannelId, _lines[2].ChannelId);
        }

        [Test]
        public void Countdown_ReadsOutOnPublic_FifteenTenThenEverySecond()
        {
            var warnings = new SupermatterWarnings();
            var countdown = new SupermatterCountdown();
            var model = new SupermatterModel { Damage = 150f };

            bool first = true;
            while (!countdown.Expired)
            {
                bool wasRunning = countdown.Running;
                countdown.AfterStep(model);
                warnings.AfterCountdown(first && !wasRunning, false, countdown, _lines);
                first = false;
            }

            var texts = new List<string>();
            foreach (SupermatterRadioLine line in _lines)
            {
                Assert.AreEqual(SupermatterWarnings.PublicChannelId, line.ChannelId);
                texts.Add(line.Text);
            }

            CollectionAssert.AreEqual(new[]
            {
                SupermatterWarnings.CountdownStartText,
                "15 seconds remain before causality stabilization.",
                "10 seconds remain before causality stabilization.",
                "5...", "4...", "3...", "2...", "1...", "0...",
            }, texts);
        }

        [Test]
        public void Countdown_Abort_IsAnnounced()
        {
            var warnings = new SupermatterWarnings();
            var countdown = new SupermatterCountdown();
            var model = new SupermatterModel { Damage = 150f };
            countdown.AfterStep(model);
            warnings.AfterCountdown(true, false, countdown, _lines);
            _lines.Clear();

            model.Damage = 90f;
            countdown.AfterStep(model);
            warnings.AfterCountdown(false, true, countdown, _lines);
            Assert.AreEqual(1, _lines.Count);
            Assert.AreEqual(SupermatterWarnings.CountdownAbortText, _lines[0].Text);
        }

        [Test]
        public void BlastSize_FollowsTgsExplosionPower_UnderACap()
        {
            Assert.AreEqual(7.175f, SupermatterDelamination.TgExplosionSize(0f), 1e-4f, "N₂ floor 0.205");
            Assert.AreEqual(35f, SupermatterDelamination.TgExplosionSize(1f), 1e-4f, "pure plasma");

            float cool = SupermatterDelamination.BlastYield(0f);
            float hot = SupermatterDelamination.BlastYield(1f);
            Assert.AreEqual(SupermatterDelamination.MaxBlastYield, hot, 1e-3f);
            Assert.AreEqual(SupermatterDelamination.MaxBlastYield * 0.4528f, cool, 0.5f, "sublinear: √0.205");
            Assert.Less(SupermatterDelamination.BlastYield(0.5f), SupermatterDelamination.MaxBlastYield);
            Assert.AreEqual(hot, SupermatterDelamination.BlastYield(3f), 1e-3f, "capped");
        }
    }
}

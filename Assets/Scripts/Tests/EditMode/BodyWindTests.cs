using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// <see cref="BodyWind"/>: the wind one body feels. The held sample runs out, the felt wind settles back to still
    /// air, and the rush of air plays at most once per clip length (audio.md §2).
    /// </summary>
    public class BodyWindTests
    {
        private static readonly Vector3 Gust = Vector3.right * 10f;

        [Test]
        public void OwnersTarget_IsWhatTheServerHolds()
        {
            Assert.That(BodyWind.TargetFrom(Gust, false), Is.EqualTo(Gust), "a gust");
            Assert.That(BodyWind.TargetFrom(Vector3.right * (AtmosWind.MinSpeed * 0.9f), false), Is.EqualTo(Vector3.zero),
                "below what a body feels");
            Assert.That(BodyWind.TargetFrom(Gust, true), Is.EqualTo(Vector3.zero), "boots hold");
        }

        [Test]
        public void Rush_PlaysOncePerClip_WhileTheGustHolds()
        {
            BodyWind wind = new();

            Assert.IsTrue(wind.TakeRush(Gust, 0f), "the first push");
            Assert.IsFalse(wind.TakeRush(Gust, AtmosAudioTrackIds.SpaceWindSeconds * 0.5f), "mid-clip");
            Assert.IsTrue(wind.TakeRush(Gust, AtmosAudioTrackIds.SpaceWindSeconds), "the clip ran out");
        }

        [Test]
        public void Rush_StillAir_IsSilent_AndKeepsTheTurn()
        {
            BodyWind wind = new();

            Assert.IsFalse(wind.TakeRush(Vector3.right * (AtmosWind.MinSpeed * 0.5f), 0f));
            Assert.IsTrue(wind.TakeRush(Gust, 0.1f), "a gust right after still air");
        }

        [Test]
        public void Rush_IsPerBody()
        {
            BodyWind first = new();
            BodyWind second = new();

            Assert.IsTrue(first.TakeRush(Gust, 0f));
            Assert.IsTrue(second.TakeRush(Gust, 0f));
        }

        [Test]
        public void HeldSample_RunsOut_AndTheFeltWindSettles()
        {
            BodyWind wind = new();
            wind.Hold(Gust, 0f);

            Assert.AreEqual(Gust, wind.TargetAt(AtmosWind.HoldSeconds * 0.5f));
            Assert.IsTrue(wind.Ease(0.1f, 0.1f));
            Assert.Greater(wind.Felt.x, 0f, "eases toward the gust");

            float now = AtmosWind.HoldSeconds;
            Assert.AreEqual(Vector3.zero, wind.TargetAt(now), "held for one hold only");
            for (int frame = 0; frame < 600 && wind.Felt != Vector3.zero; frame++)
            {
                now += 0.02f;
                wind.Ease(0.02f, now);
            }

            Assert.AreEqual(Vector3.zero, wind.Felt, "settles to still air");
            Assert.IsFalse(wind.Ease(0.02f, now + 0.02f), "nothing to ease in still air");
        }
    }
}

using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Testing;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The arithmetic behind <c>mppm:body-timeline</c> (<see cref="BodyTimelineSkew"/>): a synthetic walk whose channels run a
    /// known time ahead of the root must measure as that skew, so a red run there is the network and not the measure.
    /// </summary>
    public class BodyTimelineSkewTests
    {
        private const float Fps = 60f;
        private const float WalkSpeed = 1.5f;
        private const float RunSpeed = 2.8f;
        /// <summary>The gait ramp's smooth time, as the owner eases speeding up.</summary>
        private const float RampSeconds = 0.18f;
        private const byte FirstOneShots = 7;

        /// <summary>
        /// A walk from rest that turns into a run at <see cref="BodyTimelineSkew.GaitDistance"/> and collapses at
        /// <see cref="BodyTimelineSkew.CollapseDistance"/>; each channel shows the root's state <paramref name="aheadSeconds"/>
        /// later than the root itself.
        /// </summary>
        private static List<BodyTimelineSkew.Frame> Walk(float aheadSeconds)
        {
            // The root's path, finely.
            List<(float time, float distance, float gait)> path = new();
            float distance = 0f;
            float speed = 0f;
            float target = WalkSpeed;
            float runAt = -1f;
            for (float t = 0f; t < 6f; t += 0.001f)
            {
                if (runAt < 0f && distance >= BodyTimelineSkew.GaitDistance)
                {
                    runAt = t;
                    target = RunSpeed;
                }

                speed += (target - speed) * (1f - Mathf.Exp(-0.001f / RampSeconds));
                distance += speed * 0.001f;
                path.Add((t, distance, speed / RunSpeed));
            }

            (float distance, float gait) At(float time)
            {
                int i = Mathf.Clamp(Mathf.RoundToInt(time / 0.001f), 0, path.Count - 1);
                return (path[i].distance, path[i].gait);
            }

            List<BodyTimelineSkew.Frame> frames = new();
            for (float t = 0.2f; t < 5.5f; t += 1f / Fps)
            {
                (float rootDistance, _) = At(t);
                (float channelDistance, float gait) = At(t + aheadSeconds);
                frames.Add(new BodyTimelineSkew.Frame
                {
                    Time = t,
                    Distance = rootDistance,
                    AimYaw = channelDistance * BodyTimelineSkew.AimDegreesPerMetre,
                    Gait = gait,
                    OneShotsApplied = channelDistance >= BodyTimelineSkew.ShotDistance ? (byte)(FirstOneShots + 1) : FirstOneShots,
                    Collapsed = channelDistance >= BodyTimelineSkew.CollapseDistance,
                });
                if (rootDistance > BodyTimelineSkew.CollapseDistance + 0.5f)
                {
                    break;
                }
            }

            return frames;
        }

        private static BodyTimelineSkew.Channel[] Measure(List<BodyTimelineSkew.Frame> frames)
        {
            float[] speeds = BodyTimelineSkew.Speeds(frames);
            return new[]
            {
                BodyTimelineSkew.Aim(frames, speeds),
                BodyTimelineSkew.OneShot(frames),
                BodyTimelineSkew.Gait(frames, speeds),
                BodyTimelineSkew.Presentation(frames),
            };
        }

        [Test]
        public void ChannelsOnTheRootsTick_MeasureNearZero()
        {
            foreach (BodyTimelineSkew.Channel channel in Measure(Walk(0f)))
            {
                Assert.IsTrue(channel.Measured, channel.ToString());
                // A discrete change is seen on the first frame past it: up to one frame late.
                Assert.That(Mathf.Abs(channel.WorstSeconds), Is.LessThan(1.2f / Fps), channel.ToString());
            }
        }

        [TestCase(0.1f)]
        [TestCase(-0.1f)]
        public void ChannelsOffTheRootsTick_MeasureTheirSkew(float aheadSeconds)
        {
            foreach (BodyTimelineSkew.Channel channel in Measure(Walk(aheadSeconds)))
            {
                Assert.IsTrue(channel.Measured, channel.ToString());
                Assert.That(channel.MeanSeconds, Is.EqualTo(aheadSeconds).Within(1.5f / Fps), channel.ToString());
                Assert.That(Mathf.Abs(channel.WorstSeconds), Is.GreaterThan(BodyTimelineAutomation.MaxSkewSeconds), channel.ToString());
            }
        }

        [Test]
        public void ACollapseThatStopsTheRoot_IsMeasuredAtTheSpeedBeforeIt()
        {
            List<BodyTimelineSkew.Frame> frames = Walk(0f);
            int stop = frames.FindIndex(frame => frame.Collapsed);
            for (int i = stop; i < frames.Count; i++)
            {
                BodyTimelineSkew.Frame frame = frames[i];
                // As measured: the server holds the body a few centimetres back from where it was.
                frame.Distance = BodyTimelineSkew.CollapseDistance - 0.06f;
                frames[i] = frame;
            }

            BodyTimelineSkew.Channel presentation = BodyTimelineSkew.Presentation(frames);
            Assert.IsTrue(presentation.Measured, presentation.ToString());
            Assert.That(presentation.WorstSeconds, Is.EqualTo(0.06f / RunSpeed).Within(0.005f), presentation.ToString());
        }

        [Test]
        public void AWalkThatNeverRuns_LeavesGaitUnmeasured()
        {
            List<BodyTimelineSkew.Frame> frames = Walk(0f);
            for (int i = 0; i < frames.Count; i++)
            {
                BodyTimelineSkew.Frame frame = frames[i];
                frame.Gait = WalkSpeed / RunSpeed;
                frames[i] = frame;
            }

            BodyTimelineSkew.Channel gait = BodyTimelineSkew.Gait(frames, BodyTimelineSkew.Speeds(frames));
            Assert.IsFalse(gait.Measured, gait.ToString());
        }
    }
}

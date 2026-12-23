using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// How far each of a walking body's channels runs ahead of or behind its root, as one peer showed them
    /// (<c>mppm:body-timeline</c>, Documents/architecture/systems/body-network.md Phase 2). The walker ties every
    /// channel to how far its root has walked: aim yaw is <see cref="AimDegreesPerMetre"/> times the distance, the one-shot
    /// fires at <see cref="ShotDistance"/>, the gait goes from walk to run at <see cref="GaitDistance"/>, and the server
    /// collapses the body at <see cref="CollapseDistance"/> of its own copy. A peer that shows every channel at the root's
    /// tick shows each change where the root is at that distance; the distance it is off, over the root's speed, is the
    /// skew in seconds (positive: the channel runs ahead of the root). Pure C#, so EditMode tests drive it.
    /// </summary>
    public static class BodyTimelineSkew
    {
        public const float AimDegreesPerMetre = 40f;
        public const float ShotDistance = 1f;
        public const float GaitDistance = 1.5f;
        public const float CollapseDistance = 3.5f;

        /// <summary>Frames slower than this are left out of the aim measure: a time skew there is a tiny distance over a tiny speed (m/s).</summary>
        public const float MinAimSpeed = 0.8f;

        /// <summary>Half the window, either side, that the root's shown speed is averaged over (seconds).</summary>
        public const float SpeedHalfWindow = 0.05f;

        public struct Frame
        {
            public float Time;
            /// <summary>The root's horizontal distance from where the body stood before it walked (metres).</summary>
            public float Distance;
            public float AimYaw;
            /// <summary>The gait's magnitude, in the body state machine's units.</summary>
            public float Gait;
            public byte OneShotsApplied;
            public bool Collapsed;
        }

        /// <summary>One channel's result: <see cref="Measured"/> false when the run never showed what it needs.</summary>
        public struct Channel
        {
            public string Name;
            public bool Measured;
            /// <summary>The skew with the largest size (seconds; positive: ahead of the root).</summary>
            public float WorstSeconds;
            public float MeanSeconds;
            public int Samples;
            public string Note;

            public override string ToString() => Measured
                ? $"{Name} {WorstSeconds * 1000f:+0;-0} ms worst, {MeanSeconds * 1000f:+0;-0} ms mean over {Samples}{(string.IsNullOrEmpty(Note) ? "" : " (" + Note + ")")}"
                : $"{Name} not measured ({Note})";
        }

        /// <summary>The root's shown speed at each frame, averaged over <see cref="SpeedHalfWindow"/> either side (m/s).</summary>
        public static float[] Speeds(IReadOnlyList<Frame> frames)
        {
            float[] speeds = new float[frames.Count];
            int from = 0;
            int to = 0;
            for (int i = 0; i < frames.Count; i++)
            {
                while (frames[i].Time - frames[from].Time > SpeedHalfWindow)
                {
                    from++;
                }

                to = Math.Max(to, i);
                while (to + 1 < frames.Count && frames[to + 1].Time - frames[i].Time <= SpeedHalfWindow)
                {
                    to++;
                }

                float span = frames[to].Time - frames[from].Time;
                speeds[i] = span > 0f ? (frames[to].Distance - frames[from].Distance) / span : 0f;
            }

            return speeds;
        }

        /// <summary>
        /// Aim: every frame faster than <see cref="MinAimSpeed"/> between the start and the collapse, the distance the shown
        /// aim stands for against the shown root's, over the root's speed.
        /// </summary>
        public static Channel Aim(IReadOnlyList<Frame> frames, float[] speeds)
        {
            Channel result = new() { Name = "aim" };
            double sum = 0;
            for (int i = 0; i < frames.Count; i++)
            {
                Frame frame = frames[i];
                if (frame.Collapsed || speeds[i] < MinAimSpeed || frame.Distance > CollapseDistance - 0.1f)
                {
                    continue;
                }

                float aheadMetres = Mathf.DeltaAngle(frame.Distance * AimDegreesPerMetre, frame.AimYaw) / AimDegreesPerMetre;
                Add(ref result, aheadMetres / speeds[i], ref sum);
            }

            return Finish(result, sum, "the root never walked fast enough");
        }

        /// <summary>One-shot: where the root was shown when the first one-shot was applied.</summary>
        public static Channel OneShot(IReadOnlyList<Frame> frames) =>
            AtFirst(frames, "oneshot", ShotDistance, i => frames[i].OneShotsApplied != frames[0].OneShotsApplied);

        /// <summary>Presentation: where the root was shown when the body first showed collapsed.</summary>
        public static Channel Presentation(IReadOnlyList<Frame> frames) =>
            AtFirst(frames, "presentation", CollapseDistance, i => frames[i].Collapsed);

        /// <summary>
        /// Gait: the walk-to-run change is a ramp in both the root's speed and the gait value. The time each crosses halfway
        /// from its walk level to its run level; the gait's minus the root's.
        /// </summary>
        public static Channel Gait(IReadOnlyList<Frame> frames, float[] speeds)
        {
            Channel result = new() { Name = "gait" };
            if (!Levels(frames, i => speeds[i], out float walkSpeed, out float runSpeed)
                || !Levels(frames, i => frames[i].Gait, out float walkGait, out float runGait))
            {
                result.Note = "the body never walked then ran in the window";
                return result;
            }

            if (runSpeed - walkSpeed < 0.3f || runGait - walkGait < 0.05f)
            {
                result.Note = $"no run: speed {walkSpeed:F2}→{runSpeed:F2} m/s, gait {walkGait:F2}→{runGait:F2}";
                return result;
            }

            float? rootHalf = Crossing(frames, i => speeds[i], (walkSpeed + runSpeed) * 0.5f);
            float? gaitHalf = Crossing(frames, i => frames[i].Gait, (walkGait + runGait) * 0.5f);
            if (rootHalf == null || gaitHalf == null)
            {
                result.Note = "no halfway crossing";
                return result;
            }

            double sum = 0;
            Add(ref result, rootHalf.Value - gaitHalf.Value, ref sum);
            result = Finish(result, sum, null);
            result.Note = $"speed {walkSpeed:F2}→{runSpeed:F2} m/s, gait {walkGait:F2}→{runGait:F2}";
            return result;
        }

        /// <summary>
        /// The root's speed over the window that ends just before frame <paramref name="i"/>: a collapse stops the root, and a
        /// speed averaged across the stop read 15 ms as 103 ms (mppm:body-timeline, 2026-12-23).
        /// </summary>
        private static float SpeedBefore(IReadOnlyList<Frame> frames, int i)
        {
            int last = i - 1;
            int from = last;
            while (from > 0 && frames[last].Time - frames[from - 1].Time <= 2f * SpeedHalfWindow)
            {
                from--;
            }

            float span = frames[last].Time - frames[from].Time;
            return span > 0f ? (frames[last].Distance - frames[from].Distance) / span : 0f;
        }

        private static Channel AtFirst(IReadOnlyList<Frame> frames, string name, float expected, Func<int, bool> changed)
        {
            Channel result = new() { Name = name };
            for (int i = 1; i < frames.Count; i++)
            {
                if (!changed(i))
                {
                    continue;
                }

                float speed = SpeedBefore(frames, i);
                if (speed < 0.3f)
                {
                    result.Note = $"shown at {frames[i].Distance:F2} m with the root nearly still";
                    return result;
                }

                double sum = 0;
                Add(ref result, (expected - frames[i].Distance) / speed, ref sum);
                result = Finish(result, sum, null);
                result.Note = $"shown at {frames[i].Distance:F2} m";
                return result;
            }

            result.Note = "never shown";
            return result;
        }

        /// <summary>
        /// The walk level (median over the stretch before <see cref="GaitDistance"/>, past the start) and the run level (median
        /// over the last stretch before the collapse) of a value.
        /// </summary>
        private static bool Levels(IReadOnlyList<Frame> frames, Func<int, float> value, out float walk, out float run)
        {
            List<float> walking = new();
            List<float> running = new();
            for (int i = 0; i < frames.Count; i++)
            {
                if (frames[i].Collapsed)
                {
                    break;
                }

                float d = frames[i].Distance;
                if (d > GaitDistance - 0.6f && d < GaitDistance - 0.05f)
                {
                    walking.Add(value(i));
                }
                else if (d > CollapseDistance - 0.6f && d < CollapseDistance - 0.1f)
                {
                    running.Add(value(i));
                }
            }

            walk = Median(walking);
            run = Median(running);
            return walking.Count >= 3 && running.Count >= 3;
        }

        /// <summary>The time a value first reaches <paramref name="level"/> after the gait change, interpolated between frames.</summary>
        private static float? Crossing(IReadOnlyList<Frame> frames, Func<int, float> value, float level)
        {
            for (int i = 1; i < frames.Count; i++)
            {
                if (frames[i].Collapsed)
                {
                    return null;
                }

                if (frames[i - 1].Distance < GaitDistance - 0.05f || value(i - 1) >= level || value(i) < level)
                {
                    continue;
                }

                float t = Mathf.InverseLerp(value(i - 1), value(i), level);
                return Mathf.Lerp(frames[i - 1].Time, frames[i].Time, t);
            }

            return null;
        }

        private static float Median(List<float> values)
        {
            if (values.Count == 0)
            {
                return 0f;
            }

            values.Sort();
            return values[values.Count / 2];
        }

        private static void Add(ref Channel channel, float seconds, ref double sum)
        {
            channel.Samples++;
            sum += seconds;
            if (Mathf.Abs(seconds) > Mathf.Abs(channel.WorstSeconds))
            {
                channel.WorstSeconds = seconds;
            }
        }

        private static Channel Finish(Channel channel, double sum, string emptyNote)
        {
            channel.Measured = channel.Samples > 0;
            channel.MeanSeconds = channel.Samples > 0 ? (float)(sum / channel.Samples) : 0f;
            if (!channel.Measured)
            {
                channel.Note = emptyNote;
            }

            return channel;
        }
    }
}

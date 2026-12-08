using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// How a lying body sets off crawling (the owner, 2026-12-08: "the transition is a bit rough, can we make it a bit more
    /// procedural?"). It used to cross-fade the whole still pose into the crawl's first frame in 0.1 s, the frame furthest from
    /// the still pose. Now the crawl starts at the frame of its cycle nearest the still pose (<see cref="NearestPhase"/>), and
    /// the body goes into it in a wave over <see cref="ProceduralBodySettings.CrawlStartSeconds"/>: the arms reach first, the
    /// spine and head follow, the legs come last, each easing in and out.
    /// </summary>
    internal sealed class CrawlStart
    {
        /// <summary>Where along the start each part sets off (0 to 1 of it), and how much of it each takes.</summary>
        private const float ArmsFrom = 0f;
        private const float TrunkFrom = 0.2f;
        private const float LegsFrom = 0.35f;
        private const float Span = 0.65f;

        private float[] _from;
        private bool _phaseKnown;
        private float _phase;

        /// <summary>How far into the crawl a part that sets off at <paramref name="from"/> is, <paramref name="weight"/> of the way through the start.</summary>
        public static float Share(float weight, float from) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((weight - from) / Span));

        /// <summary>The trunk's share: the spine, the head and the hips.</summary>
        public static float TrunkShare(float weight) => Share(weight, TrunkFrom);

        /// <summary>The share of <paramref name="bone"/> (an index into the whole-body bones).</summary>
        public float BoneShare(int bone, float weight) => Share(weight, _from != null && bone < _from.Length ? _from[bone] : TrunkFrom);

        /// <summary>Sorts the whole-body bones into arms, trunk and legs, once.</summary>
        public void EnsureParts(ProceduralRig rig, Transform[] whole)
        {
            if (_from != null && _from.Length == whole.Length)
            {
                return;
            }

            _from = new float[whole.Length];
            for (int b = 0; b < whole.Length; b++)
            {
                _from[b] = PartOf(rig, whole[b]);
            }
        }

        /// <summary>The crawl's time to start from, worked out once (<see cref="NearestPhase"/>).</summary>
        public float Phase(HumanoidAction still, HumanoidAction crawl)
        {
            if (!_phaseKnown)
            {
                _phaseKnown = true;
                _phase = NearestPhase(still, crawl);
            }

            return _phase;
        }

        /// <summary>
        /// The time of the crawl's key whose limbs are nearest the still pose's: the least turn summed over the bones both hold
        /// (the fingers left out). 0 when either has no keys.
        /// </summary>
        public static float NearestPhase(HumanoidAction still, HumanoidAction crawl)
        {
            if (still == null || crawl == null || still.Keys.Count == 0 || crawl.Keys.Count == 0)
            {
                return 0f;
            }

            IReadOnlyList<string> stillNames = still.BoneNames;
            Quaternion[] stillPose = still.Keys[0].Rotations;
            List<(int Still, int Crawl)> pairs = new();
            for (int c = 0; c < crawl.BoneNames.Count; c++)
            {
                string name = crawl.BoneNames[c];
                if (name.StartsWith("c_"))
                {
                    continue;
                }

                for (int s = 0; s < stillNames.Count; s++)
                {
                    if (stillNames[s] == name)
                    {
                        pairs.Add((s, c));
                        break;
                    }
                }
            }

            float best = float.PositiveInfinity;
            float time = 0f;
            foreach (ActionKey key in crawl.Keys)
            {
                float turn = 0f;
                foreach ((int s, int c) in pairs)
                {
                    turn += Quaternion.Angle(stillPose[s], key.Rotations[c]);
                }

                if (turn < best)
                {
                    best = turn;
                    time = key.Time;
                }
            }

            return time;
        }

        private static float PartOf(ProceduralRig rig, Transform bone)
        {
            for (Transform part = bone; part != null && part != rig.Hips; part = part.parent)
            {
                if (part == rig.ShoulderLeft || part == rig.ShoulderRight || part == rig.ArmLeft.Upper || part == rig.ArmRight.Upper)
                {
                    return ArmsFrom;
                }

                if (part == rig.LegLeft.Upper || part == rig.LegRight.Upper)
                {
                    return LegsFrom;
                }
            }

            return TrunkFrom;
        }
    }
}

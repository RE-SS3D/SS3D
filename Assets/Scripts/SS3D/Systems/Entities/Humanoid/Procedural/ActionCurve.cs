using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// A smooth curve through timed key poses that all hold the same bones: each bone's rotation, the hips' rotation and
    /// the hips' position follow a cubic (Hermite) curve through their keys, so the speed changes gradually instead of
    /// jumping at each key. A key's slope is that of the parabola through it and its two neighbours, which suits a take's
    /// closely sampled keys; after a run of close keys it throws a long stretch far past both of its ends. A clamped curve
    /// (an edited clip's, as Unity's clamped auto tangents) never leaves the range of the two keys it is between: the slope
    /// is that from one neighbour to the other, flat where a value turns back and held to three times either side's.
    /// Rotations are interpolated as aligned 4-vectors and normalised. A cyclic curve (a loop's cycle, its last key the same
    /// moment as its first) takes the end keys' slopes across the wrap, so the motion runs on smoothly from the last key into
    /// the first, and wraps its time into the cycle.
    /// </summary>
    public sealed class ActionCurve
    {
        private readonly float[] _times;
        private readonly string[] _boneNames;
        // [key][channel]: one channel per bone, then the hips' rotation; the hips' position is separate.
        private readonly Vector4[][] _values;
        private readonly Vector4[][] _slopes;
        private readonly Vector3[] _hips;
        private readonly Vector3[] _hipsSlopes;
        private readonly bool _cyclic;
        private readonly bool _clamped;

        public ActionCurve(IReadOnlyList<float> times, IReadOnlyList<HumanoidKeyPose> poses, bool cyclic = false, bool clamped = false)
        {
            _clamped = clamped;
            _cyclic = cyclic && poses != null && poses.Count > 2;
            if (times == null || poses == null || times.Count != poses.Count || poses.Count == 0)
            {
                throw new ArgumentException("A curve needs at least one key, with a time for each.");
            }

            int keys = poses.Count;
            int bones = poses[0].BoneCount;
            _times = new float[keys];
            _boneNames = new string[bones];
            for (int b = 0; b < bones; b++)
            {
                _boneNames[b] = poses[0].GetBoneName(b);
            }

            _values = new Vector4[keys][];
            _slopes = new Vector4[keys][];
            _hips = new Vector3[keys];
            _hipsSlopes = new Vector3[keys];
            for (int k = 0; k < keys; k++)
            {
                HumanoidKeyPose pose = poses[k];
                if (pose.BoneCount != bones)
                {
                    throw new ArgumentException("Every key must hold the same bones.");
                }

                if (k > 0 && times[k] <= times[k - 1])
                {
                    throw new ArgumentException("Key times must rise.");
                }

                _times[k] = times[k];
                _hips[k] = pose.HipsPosition;
                _values[k] = new Vector4[bones + 1];
                for (int b = 0; b <= bones; b++)
                {
                    Quaternion rotation = b < bones ? pose.GetLocalRotation(b) : pose.HipsRotation;
                    Vector4 value = new(rotation.x, rotation.y, rotation.z, rotation.w);
                    // q and -q are one rotation: keep each key on the same side as the one before.
                    if (k > 0 && Vector4.Dot(value, _values[k - 1][b]) < 0f)
                    {
                        value = -value;
                    }

                    _values[k][b] = value;
                }
            }

            for (int k = 0; k < keys; k++)
            {
                _slopes[k] = new Vector4[bones + 1];
                for (int b = 0; b <= bones; b++)
                {
                    _slopes[k][b] = Slope(k, i => _values[i][b], true);
                }

                _hipsSlopes[k] = Slope(k, i => (Vector4)_hips[i], false);
            }
        }

        public int KeyCount => _times.Length;

        public int BoneCount => _boneNames.Length;

        public IReadOnlyList<string> BoneNames => _boneNames;

        public float StartTime => _times[0];

        public float EndTime => _times[_times.Length - 1];

        /// <summary>The curve wraps (a loop's cycle).</summary>
        public bool Cyclic => _cyclic;

        /// <summary>
        /// The pose at <paramref name="time"/> (held at the first or last key outside them, or wrapped into the cycle for a
        /// cyclic curve): every bone's local rotation into <paramref name="rotations"/> (one per bone, in <see cref="BoneNames"/>
        /// order) and the hips' root-space pose.
        /// </summary>
        public void Evaluate(float time, Quaternion[] rotations, out Vector3 hipsPosition, out Quaternion hipsRotation)
        {
            int bones = _boneNames.Length;
            if (_cyclic)
            {
                float cycle = _times[_times.Length - 1] - _times[0];
                time = _times[0] + Mathf.Repeat(time - _times[0], cycle);
            }

            if (_times.Length == 1 || time <= _times[0])
            {
                Hold(0, rotations, out hipsPosition, out hipsRotation);
                return;
            }

            int last = _times.Length - 1;
            if (time >= _times[last])
            {
                Hold(last, rotations, out hipsPosition, out hipsRotation);
                return;
            }

            int k = Segment(time);
            float h = _times[k + 1] - _times[k];
            float s = (time - _times[k]) / h;
            float s2 = s * s;
            float s3 = s2 * s;
            float h00 = (2f * s3) - (3f * s2) + 1f;
            float h10 = (s3 - (2f * s2) + s) * h;
            float h01 = (-2f * s3) + (3f * s2);
            float h11 = (s3 - s2) * h;

            Vector4[] a = _values[k];
            Vector4[] b = _values[k + 1];
            Vector4[] ma = _slopes[k];
            Vector4[] mb = _slopes[k + 1];
            for (int c = 0; c < bones; c++)
            {
                rotations[c] = ToRotation((a[c] * h00) + (ma[c] * h10) + (b[c] * h01) + (mb[c] * h11));
            }

            hipsRotation = ToRotation((a[bones] * h00) + (ma[bones] * h10) + (b[bones] * h01) + (mb[bones] * h11));
            hipsPosition = (_hips[k] * h00) + (_hipsSlopes[k] * h10) + (_hips[k + 1] * h01) + (_hipsSlopes[k + 1] * h11);
        }

        /// <summary>The pose at <paramref name="time"/> as a key pose (allocates; for captures and tests).</summary>
        public HumanoidKeyPose PoseAt(float time, string name = "Curve")
        {
            Quaternion[] rotations = new Quaternion[_boneNames.Length];
            Evaluate(time, rotations, out Vector3 hipsPosition, out Quaternion hipsRotation);
            return new HumanoidKeyPose(name, hipsPosition, hipsRotation, (string[])_boneNames.Clone(), rotations);
        }

        private void Hold(int key, Quaternion[] rotations, out Vector3 hipsPosition, out Quaternion hipsRotation)
        {
            int bones = _boneNames.Length;
            for (int c = 0; c < bones; c++)
            {
                rotations[c] = ToRotation(_values[key][c]);
            }

            hipsRotation = ToRotation(_values[key][bones]);
            hipsPosition = _hips[key];
        }

        /// <summary>The key that starts the segment holding <paramref name="time"/> (inside the keys).</summary>
        private int Segment(float time)
        {
            int low = 0;
            int high = _times.Length - 1;
            while (high - low > 1)
            {
                int mid = (low + high) / 2;
                if (_times[mid] <= time)
                {
                    low = mid;
                }
                else
                {
                    high = mid;
                }
            }

            return low;
        }

        /// <summary>
        /// The slope at key <paramref name="k"/>: through it and its neighbours (<see cref="Through"/>; one-sided at the ends, across
        /// the wrap for a cyclic curve). <paramref name="rotation"/>: the values are rotations, aligned across the wrap.
        /// </summary>
        private Vector4 Slope(int k, Func<int, Vector4> value, bool rotation)
        {
            int last = _times.Length - 1;
            if (last == 0)
            {
                return Vector4.zero;
            }

            if (_cyclic && (k == 0 || k == last))
            {
                // Across the wrap: the key before the first is the one before the last (the last key is the first again).
                float wrapBefore = _times[last] - _times[last - 1];
                float wrapAfter = _times[1] - _times[0];
                Vector4 here = value(k);
                Vector4 incoming = (value(last) - value(last - 1)) / wrapBefore;
                Vector4 outgoing = (value(1) - value(0)) / wrapAfter;
                if (rotation)
                {
                    incoming = Aligned(incoming, value(last), here);
                    outgoing = Aligned(outgoing, value(0), here);
                }

                return Through(incoming, wrapBefore, outgoing, wrapAfter);
            }

            if (k == 0)
            {
                return (value(1) - value(0)) / (_times[1] - _times[0]);
            }

            if (k == last)
            {
                return (value(last) - value(last - 1)) / (_times[last] - _times[last - 1]);
            }

            float before = _times[k] - _times[k - 1];
            float after = _times[k + 1] - _times[k];
            Vector4 slopeBefore = (value(k) - value(k - 1)) / before;
            Vector4 slopeAfter = (value(k + 1) - value(k)) / after;
            return Through(slopeBefore, before, slopeAfter, after);
        }

        /// <summary>
        /// The slope at a key reached at <paramref name="slopeBefore"/> over <paramref name="before"/> seconds and left at
        /// <paramref name="slopeAfter"/> over <paramref name="after"/>.
        /// </summary>
        private Vector4 Through(Vector4 slopeBefore, float before, Vector4 slopeAfter, float after)
        {
            if (!_clamped)
            {
                return ((slopeBefore * after) + (slopeAfter * before)) / (before + after);
            }

            // Weighted by each side's own time, so a long stretch keeps its own pace, not that of the close keys before it.
            Vector4 slope = ((slopeBefore * before) + (slopeAfter * after)) / (before + after);
            for (int i = 0; i < 4; i++)
            {
                float limit = 3f * Mathf.Min(Mathf.Abs(slopeBefore[i]), Mathf.Abs(slopeAfter[i]));
                slope[i] = slopeBefore[i] * slopeAfter[i] <= 0f ? 0f : Mathf.Clamp(slope[i], -limit, limit);
            }

            return slope;
        }

        /// <summary>
        /// A difference taken on <paramref name="side"/>'s side of the 4-sphere, turned onto <paramref name="reference"/>'s
        /// (q and -q are one rotation: a loop's last key can sit on the other side from its first).
        /// </summary>
        private static Vector4 Aligned(Vector4 difference, Vector4 side, Vector4 reference)
        {
            return Vector4.Dot(side, reference) < 0f ? -difference : difference;
        }

        private static Quaternion ToRotation(Vector4 value)
        {
            Vector4 n = value.sqrMagnitude > 1e-12f ? value.normalized : new Vector4(0f, 0f, 0f, 1f);
            return new Quaternion(n.x, n.y, n.z, n.w);
        }
    }
}

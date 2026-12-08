using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// A baked walk or run under the Peaceful one: one stride of a hand-keyed cycle, a key per frame
    /// (<c>HumanoidKeyPoseBaker.BakeWalkCycle</c>, <c>BakeRunCycle</c>), played on the gait's stride clock so the middle of its
    /// left step falls on the middle of the gait's. <see cref="StanceMixer"/> mixes it into the stance's walking or running
    /// share by <see cref="ProceduralBodySettings.WalkCycleWeight"/> or <see cref="ProceduralBodySettings.RunCycleWeight"/>; the
    /// gait still places the feet, and the procedural arms, lean, bob and sway give way to it by
    /// <see cref="ProceduralBodySettings.CycleTakesOver"/>.
    /// </summary>
    internal sealed class LocomotionCycle
    {
        /// <summary>How fast the cycle catches up when the gait's clock jumps (a first step, a catch-up step), per second.</summary>
        private const float CatchUpRate = 10f;

        private HumanoidActionLibrary _library;
        private string _actionName;
        private HumanoidAction _action;
        private float[] _times;
        private float _leftSwingMiddle;
        private float _phase;
        private bool _following;

        /// <summary>A cycle is baked and read.</summary>
        public bool Ready => _action != null;

        /// <summary>How far through the cycle the body is, 0 to 1.</summary>
        public float Phase => _phase;

        /// <summary>Reads the cycle named <paramref name="actionName"/> from <paramref name="library"/> when either changed.</summary>
        public void Use(HumanoidActionLibrary library, string actionName)
        {
            if (library == _library && actionName == _actionName)
            {
                return;
            }

            _library = library;
            _actionName = actionName;
            _action = null;
            _following = false;
            if (library == null || string.IsNullOrEmpty(actionName) || !library.TryGet(actionName, out HumanoidAction action)
                || action.Keys.Count < 2 || action.Length <= 0f
                || !action.TryGetMark(HumanoidAction.LeftLiftMark, out float lift) || !action.TryGetMark(HumanoidAction.LeftLandMark, out float land))
            {
                return;
            }

            _action = action;
            _times = action.KeyTimes();
            float liftPhase = lift / action.Length;
            float landPhase = land / action.Length;
            if (landPhase < liftPhase)
            {
                landPhase += 1f;
            }

            _leftSwingMiddle = Mathf.Repeat((liftPhase + landPhase) * 0.5f, 1f);
        }

        /// <summary>The cycle is to be read again (after a bake).</summary>
        public void Invalidate()
        {
            _library = null;
            _action = null;
        }

        /// <summary>
        /// Moves the cycle on at the gait's stride rate, pulled toward the phase that puts the middle of its left step on the
        /// middle of the gait's. <paramref name="snap"/> goes there at once (while none of the cycle shows).
        /// </summary>
        public void Follow(GaitGenerator gait, bool snap, float dt)
        {
            if (_action == null || gait == null)
            {
                return;
            }

            // The gait's left foot lifts at phase 0 and lands as its swing window closes.
            float gaitSwingMiddle = (1f - gait.DutyFactor) * 0.5f;
            float target = Mathf.Repeat(gait.Phase - gaitSwingMiddle + _leftSwingMiddle, 1f);
            if (snap || !_following)
            {
                _phase = target;
                _following = true;
                return;
            }

            _phase += gait.StrideFrequency * dt;
            float behind = Mathf.DeltaAngle(_phase * 360f, target * 360f) / 360f;
            _phase = Mathf.Repeat(_phase + (behind * (1f - Mathf.Exp(-CatchUpRate * dt))), 1f);
        }

        /// <summary>Adds the two keys either side of the phase to a pose mix, sharing <paramref name="weight"/> between them.</summary>
        public void AddTo(List<HumanoidKeyPose> poses, List<float> weights, float weight)
        {
            IReadOnlyList<HumanoidKeyPose> keys = _action.KeyPoses;
            int count = keys.Count;
            float length = _action.Length;
            float time = _phase * length;
            int next = 0;
            while (next < count && _times[next] <= time)
            {
                next++;
            }

            // Past the last key the cycle wraps round to the first; before the first it comes from the last.
            int previous = next == 0 ? count - 1 : next - 1;
            float from = next == 0 ? _times[previous] - length : _times[previous];
            float to = next == count ? _times[0] + length : _times[next];
            next %= count;
            float t = to > from ? Mathf.Clamp01((time - from) / (to - from)) : 0f;
            poses.Add(keys[previous]);
            weights.Add(weight * (1f - t));
            poses.Add(keys[next]);
            weights.Add(weight * t);
        }
    }
}

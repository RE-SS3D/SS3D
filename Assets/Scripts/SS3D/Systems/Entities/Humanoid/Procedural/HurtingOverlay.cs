using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The hurting overlay (the game's Additive layer): lays the hurting idle's offsets over the upper body, by the worse
    /// arm's injury.
    /// </summary>
    public sealed class HurtingOverlay
    {
        /// <summary>The hurting overlay's name in the action library (captured from the Additive layer's "Empty Additive" state).</summary>
        public const string ActionName = "Injured Hurting Overlay";

        private ActionCurve _overlayCurve;
        private Transform[] _overlayBones;
        private Quaternion[] _overlayScratch;
        private HumanoidAction _overlaySource;
        private float _overlayTime;
        private float _overlayWeight;

        /// <summary>The hurting overlay's weight now.</summary>
        internal float Weight => _overlayWeight;

        /// <summary>
        /// The hurting overlay's target weight, and the Additive layer's on the Animator body: a quarter of the worse arm's injury when
        /// a leg is past 0.65 and worse (the stumble idle already reads on the base), else 0.15 to 0.55 by the worse arm, else none.
        /// </summary>
        public static float TargetWeight(float injuredLeg, float injuredArm)
        {
            if (injuredLeg >= 0.65f && injuredLeg >= injuredArm)
            {
                return injuredArm * 0.25f;
            }

            return injuredArm > 0.01f ? Mathf.Lerp(0.15f, 0.55f, injuredArm) : 0f;
        }

        /// <summary>The overlay is to be read from the action library again.</summary>
        internal void Forget() => _overlaySource = null;

        /// <summary>After the action: lays the hurting idle's offsets over the upper body, by the game's weight.</summary>
        internal void Apply(ProceduralFrame frame, float dt)
        {
            float target = frame.Standing ? TargetWeight(frame.State.InjuredLeg, frame.State.InjuredArm) : 0f;
            _overlayWeight = Mathf.MoveTowards(_overlayWeight, target, dt * frame.Body.HurtingOverlayRate);
            if (_overlayWeight <= 0.001f || !EnsureOverlay(frame))
            {
                return;
            }

            _overlayTime = Mathf.Repeat(_overlayTime + dt, Mathf.Max(0.001f, _overlaySource.Length));
            _overlayCurve.Evaluate(_overlayTime, _overlayScratch, out _, out _);
            for (int c = 0; c < _overlayBones.Length; c++)
            {
                Transform bone = _overlayBones[c];
                if (bone != null)
                {
                    bone.localRotation *= Quaternion.Slerp(Quaternion.identity, _overlayScratch[c], _overlayWeight);
                }
            }
        }

        /// <summary>The hurting overlay's curve and bones, made once from the action library (false when it has none).</summary>
        private bool EnsureOverlay(ProceduralFrame frame)
        {
            if (frame.ActionLibrary == null || !frame.ActionLibrary.TryGet(ActionName, out HumanoidAction overlay) || overlay.Keys.Count < 2)
            {
                _overlaySource = null;
                return false;
            }

            if (overlay == _overlaySource)
            {
                return true;
            }

            _overlaySource = overlay;
            _overlayCurve = new ActionCurve(overlay.KeyTimes(), overlay.KeyPoses, true);
            _overlayScratch = new Quaternion[_overlayCurve.BoneCount];
            _overlayBones = new Transform[_overlayCurve.BoneCount];
            for (int c = 0; c < _overlayBones.Length; c++)
            {
                _overlayBones[c] = frame.Rig.FindBone(_overlayCurve.BoneNames[c]);
            }

            return true;
        }
    }
}

using Coimbra;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace SS3D.Systems.Furniture.Medical
{
    /// <summary>
    /// The patient on a stasis bed, lying on their back: the procedural body's standing pose tipped over onto the mattress,
    /// as SS13 turns the standing sprite. Every peer writes it over whatever else posed the bones that frame, so a body looks
    /// the same awake, unconscious or dead. It eases in as they lie down, and out as a body that can stand gets up.
    /// A body without the procedural body, or whose rig lost a bone (it went back to its Animator), keeps its own pose.
    /// </summary>
    internal sealed class LyingPose
    {
        private const float LieSeconds = 0.6f;
        private const float RiseSeconds = 0.5f;

        private ProceduralHumanoidAnimator _animator;
        private Transform[] _bones;
        private Quaternion[] _from;
        private Vector3 _fromHips;
        private Quaternion _fromHipsRotation;
        private HumanoidKeyPose _standing;
        private bool _lying;
        private bool _rising;
        private float _progress;

        /// <summary>This body lies down from the pose it shows now.</summary>
        public void Take(GameObject body)
        {
            _lying = false;
            _rising = false;
            if (!body.TryGetComponent(out _animator) || _animator.Rig == null || _animator.Rig.FirstDestroyedBone() != null
                || !TryGetStanding(out HumanoidKeyPose standing))
            {
                _animator = null;
                return;
            }

            _bones = _animator.Rig.WholeBodyBones();
            _from = new Quaternion[_bones.Length];
            Capture();
            // After the capture: this poses the rig's bones, which LateUpdate writes over this frame.
            _standing = Even(_animator.Rig, standing);
            _lying = true;
            _progress = 0f;
        }

        /// <summary>Lets go: eased, from the lying pose into what the body poses; else at once.</summary>
        public void Release(bool ease)
        {
            if (!_lying || !ease || _animator == null)
            {
                _lying = false;
                _rising = false;
                return;
            }

            Capture();
            _lying = false;
            _rising = true;
            _progress = 0f;
        }

        /// <summary>After the body has posed this frame: lies it on <paramref name="anchor"/>, or eases it up off it.</summary>
        public void Apply(Transform anchor, float deltaTime)
        {
            if ((!_lying && !_rising) || _animator == null || _animator.Rig == null)
            {
                return;
            }

            ProceduralRig rig = _animator.Rig;
            _progress = Mathf.Min(1f, _progress + (deltaTime / (_lying ? LieSeconds : RiseSeconds)));
            float eased = Mathf.SmoothStep(0f, 1f, _progress);
            if (_lying)
            {
                rig.ApplyPose(_standing);
                rig.Hips.SetPositionAndRotation(anchor.position + (anchor.rotation * (_standing.HipsPosition * rig.BodyScale)),
                    anchor.rotation * _standing.HipsRotation);
                if (_progress < 1f)
                {
                    Blend(rig, 1f - eased);
                }
            }
            else
            {
                Blend(rig, 1f - eased);
                _rising = _progress < 1f;
            }
        }

        private static bool TryGetStanding(out HumanoidKeyPose pose)
        {
            ProceduralAnimationSettings settings = ScriptableSettings.GetOrFind<ProceduralAnimationSettings>();
            pose = null;
            return settings != null && settings.KeyPoses != null
                && settings.KeyPoses.TryGet(HumanoidKeyPoseLibrary.IdlePose, out pose);
        }

        /// <summary>
        /// The pose halfway to its own mirror. The idle stance rests its weight on one side, which lying down shows as a
        /// roll: one foot and shoulder off the mattress.
        /// </summary>
        private static HumanoidKeyPose Even(ProceduralRig rig, HumanoidKeyPose pose)
        {
            HumanoidKeyPose mirrored = rig.Mirror(pose, pose.Name);
            // Mirrored twice is the pose itself, over the same bones in the same order, as blending needs.
            return HumanoidKeyPose.Blend(pose.Name, rig.Mirror(mirrored, pose.Name), mirrored, 0.5f);
        }

        private void Capture()
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                _from[i] = _bones[i].localRotation;
            }

            _fromHips = _animator.Rig.Hips.position;
            _fromHipsRotation = _animator.Rig.Hips.rotation;
        }

        /// <summary>The captured pose, <paramref name="weight"/> of the way over what the bones hold now.</summary>
        private void Blend(ProceduralRig rig, float weight)
        {
            rig.Hips.SetPositionAndRotation(Vector3.Lerp(rig.Hips.position, _fromHips, weight),
                Quaternion.Slerp(rig.Hips.rotation, _fromHipsRotation, weight));
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i] != rig.Hips)
                {
                    _bones[i].localRotation = Quaternion.Slerp(_bones[i].localRotation, _from[i], weight);
                }
            }
        }
    }
}

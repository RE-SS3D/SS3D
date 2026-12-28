using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The cartoon float of a body with no gravity (design gravity.md §2): /tg/ bobs a floating mob's sprite up and down,
    /// 2 pixels up over a second and back over the next (<c>DO_FLOATING_ANIM</c> in <c>movetype_handler</c>), standing as it
    /// is, arms down. Here the body stands in its idle, its legs hanging (<see cref="Procedural.FloatPose"/>), and this lifts and lowers the hips over the
    /// same two seconds, with a lazy side-to-side wobble, and the arms sway a little out of step with the bob and with each
    /// other, the forearms trailing the upper arms, so the whole body bobs like a ghost. It eases in and out as floating
    /// starts and ends. Presentation only, from the synced <see cref="BodyAnimationSnapshot.IsFloating"/>, so every peer sees it;
    /// a body knocked down lets go at once, and one in a seat doesn't bob, adrift with it or not (/tg/'s buckling stops the bob too).
    /// </summary>
    /// <remarks>Added at runtime by <see cref="HumanoidLivingController"/>, so no prefab carries it.</remarks>
    [DefaultExecutionOrder(100)]
    public sealed class FloatBob : MonoBehaviour
    {
        /// <summary>Seconds for one bob up and down: /tg/'s one second up, one down.</summary>
        private const float Period = 2f;

        /// <summary>Metres the hips rise and fall either side of the middle: /tg/'s 2 pixels of a 32-pixel sprite, a little more.</summary>
        private const float Height = 0.07f;

        /// <summary>
        /// Metres the middle of the bob sits above the standing pose: /tg/'s bob only ever rises from rest, and the feet must
        /// clear the deck at the bottom of it.
        /// </summary>
        private const float Lift = Height + 0.03f;

        /// <summary>Degrees the body rolls either way, at half the bob's pace.</summary>
        private const float Roll = 4f;

        /// <summary>Degrees it rocks forward and back with the bob.</summary>
        private const float Rock = 2.5f;

        /// <summary>Degrees the upper arms hang out from the sides while floating, and sway out and in either side of that.</summary>
        private const float ArmSpread = 9f;
        private const float ArmSway = 6f;

        /// <summary>Degrees the upper arms and the forearms swing forward and back.</summary>
        private const float ArmSwing = 5f;
        private const float ForearmSwing = 9f;

        /// <summary>Radians the forearm's swing trails the upper arm's, and the right arm trails the left.</summary>
        private const float ForearmLag = 0.9f;
        private const float RightArmLag = 1.7f;

        private const float FadeSeconds = 0.6f;

        private BoneSet _bones;
        private Transform _hips;
        private Transform _leftUpperArm;
        private Transform _leftForearm;
        private Transform _rightUpperArm;
        private Transform _rightForearm;

        private HumanoidBodyStateMachine _body;
        private Ragdoll _ragdoll;
        private bool _headless;
        private float _phase;
        private float _weight;

        /// <summary>Gives <paramref name="body"/> its bob, once. A presentation, so no prefab needs to carry it.</summary>
        public static void AddTo(GameObject body)
        {
            if (!body.TryGetComponent(out FloatBob _))
            {
                body.AddComponent<FloatBob>();
            }
        }

        private void Awake()
        {
            _headless = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
            _phase = Mathf.Repeat(GetInstanceID() * 0.6180339f, 1f) * Period;
            _body = GetComponent<HumanoidBodyStateMachine>();
            _ragdoll = GetComponent<Ragdoll>();
        }

        private void LateUpdate()
        {
            if (_headless || !FindBones())
            {
                return;
            }

            // Not eased out of a knockdown: physics has the bones, and keeps whatever is added to them after each step.
            bool knockedDown = _ragdoll != null && _ragdoll.IsKnockedDown;
            // Aboard a vehicle a body floats with it, but stands on it as before.
            bool floating = _body != null && _body.Snapshot.IsFloating && !SeatRegistry.TryGetSeatOf(gameObject, out _);
            _weight = knockedDown ? 0f : Mathf.MoveTowards(_weight, floating ? 1f : 0f, Time.deltaTime / FadeSeconds);
            if (_weight <= 0f)
            {
                _bones.Release();
                return;
            }

            _bones.Begin();
            float w = Mathf.SmoothStep(0f, 1f, _weight);
            float turn = 2f * Mathf.PI * (Time.time + _phase) / Period;
            _hips.position += transform.up * ((Lift + (Height * Mathf.Sin(turn))) * w);
            _hips.rotation = Quaternion.AngleAxis(Roll * Mathf.Sin(turn * 0.5f) * w, transform.forward)
                * Quaternion.AngleAxis(Rock * Mathf.Cos(turn) * w, transform.right)
                * _hips.rotation;

            SwayArm(_leftUpperArm, _leftForearm, -1f, turn, w);
            SwayArm(_rightUpperArm, _rightForearm, 1f, turn - RightArmLag, w);
            _bones.End();
        }

        /// <summary>
        /// One arm: the upper arm drifts out from the side and back and swings a little, the forearm swings after it.
        /// <paramref name="side"/> is -1 for the left arm, 1 for the right, so both drift outward.
        /// </summary>
        private void SwayArm(Transform upperArm, Transform forearm, float side, float turn, float weight)
        {
            float spread = (ArmSpread + (ArmSway * Mathf.Sin(turn + 0.6f))) * weight;
            float swing = ArmSwing * Mathf.Sin((turn * 0.5f) + 0.4f) * weight;
            upperArm.rotation = Quaternion.AngleAxis(spread * side, transform.forward)
                * Quaternion.AngleAxis(swing, transform.right)
                * upperArm.rotation;

            float trail = ForearmSwing * Mathf.Sin(turn - ForearmLag) * weight;
            forearm.rotation = Quaternion.AngleAxis(trail, transform.right) * forearm.rotation;
        }

        private bool FindBones()
        {
            if (_bones != null)
            {
                return true;
            }

            Animator animator = GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman || animator.GetBoneTransform(HumanBodyBones.Hips) == null)
            {
                return false;
            }

            _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            _leftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            _leftForearm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            _rightUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            _rightForearm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            _bones = new BoneSet(new List<Transform> { _hips, _leftUpperArm, _leftForearm, _rightUpperArm, _rightForearm });
            return true;
        }
    }
}

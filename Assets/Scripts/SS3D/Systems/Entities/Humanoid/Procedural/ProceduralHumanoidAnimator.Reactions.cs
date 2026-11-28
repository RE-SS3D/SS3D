using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Hit reactions (decision 20), in place of the game's flinch clips. Each hit (<see cref="ProceduralCombatState.FlinchSequence"/>)
    /// kicks the torso's spring away from the hit, by its strength: the spine and chest tip, and the head and upper arms trail
    /// behind through a slower spring, then swing past and settle. A flinch never stops what the body is doing. A stagger
    /// (<see cref="ProceduralCombatState.Staggered"/> with the hit) kicks harder, makes one foot stumble a step along the hit
    /// (<see cref="GaitGenerator.Stumble"/>), and cuts the action off; nothing starts until it ends. The body's position never
    /// moves. The springs run last, after the head's look, so nothing corrects the jolt away; the support hand stays on a
    /// two-handed item.
    /// </summary>
    public sealed partial class ProceduralHumanoidAnimator
    {
        // The torso's tip, degrees, toward the root's right and forward.
        private SpringKick _flinchRight;
        private SpringKick _flinchForward;
        private SecondOrderVector _flinchTrail;
        private int _flinchSequence;
        private bool _flinchSequenceSeen;
        private bool _wasStaggered;
        private Vector3 _flinchTip;
        private Vector3 _flinchLag;
        private int _stumbles;

        /// <summary>The torso's tip this frame, degrees, in root space (x toward the right, z forward): where the hit pushed it.</summary>
        public Vector3 FlinchTip => _flinchTip;

        /// <summary>How far the head and arms lag behind the torso's tip this frame, degrees, in root space.</summary>
        public Vector3 FlinchLag => _flinchLag;

        /// <summary>How many stumble steps the body has started (each stagger starts one).</summary>
        public int StumbleCount => _stumbles;

        /// <summary>How far a flinch of <paramref name="strength"/> (0 to 3) tips the torso at its peak, degrees.</summary>
        public static float FlinchDegrees(int strength, ProceduralBodySettings body)
        {
            return Mathf.Lerp(body.FlinchMinDegrees, body.FlinchMaxDegrees, Mathf.Clamp(strength, 0, 3) / 3f);
        }

        /// <summary>Which way a hit pushes the body, flat: along the hit, or backward when it has no direction (the game sends none yet).</summary>
        public static Vector3 PushDirection(bool hasDirection, Vector3 direction, Vector3 bodyForward)
        {
            direction.y = 0f;
            if (hasDirection && direction.sqrMagnitude > 1e-6f)
            {
                return direction.normalized;
            }

            bodyForward.y = 0f;
            return bodyForward.sqrMagnitude > 1e-6f ? -bodyForward.normalized : Vector3.back;
        }

        /// <summary>Before the action and the gait: a new hit kicks the torso, and a stagger starts its stumble and cuts the action off.</summary>
        private void UpdateReactions()
        {
            bool hit = false;
            if (!_flinchSequenceSeen)
            {
                // Hits from before the body existed are over.
                _flinchSequence = _combat.FlinchSequence;
                _wasStaggered = _combat.Staggered;
                _flinchSequenceSeen = true;
            }
            else if (_combat.FlinchSequence != _flinchSequence)
            {
                _flinchSequence = _combat.FlinchSequence;
                hit = true;
            }

            // The game sends a stagger's flinch with it; a stagger without one still stumbles.
            bool stagger = _combat.Staggered && (hit || !_wasStaggered);
            _wasStaggered = _combat.Staggered;
            if (!hit && !stagger)
            {
                return;
            }

            Vector3 push = PushDirection(_combat.HasHitDirection, _combat.HitDirection, transform.forward);
            float degrees = stagger ? _body.StaggerDegrees : FlinchDegrees(_combat.FlinchStrength, _body);
            Vector3 local = Quaternion.Inverse(transform.rotation) * push;
            float speed = degrees * KickSpeed(_body.FlinchSpring);
            _flinchRight.Kick(local.x * speed);
            _flinchForward.Kick(local.z * speed);
            if (!stagger)
            {
                return;
            }

            if (_gaitGenerator.Stumble(push * _body.StumbleDistance, transform.position, transform.eulerAngles.y, _probe) != null)
            {
                _stumbles++;
            }

            _actionCutOff = _action != null;
        }

        /// <summary>Last in the frame: the torso tips by its spring, and the head and upper arms trail behind it.</summary>
        private void ApplyReactions(float dt)
        {
            Vector3 tip = new(_flinchRight.Step(dt, _body.FlinchSpring), 0f, _flinchForward.Step(dt, _body.FlinchSpring));
            Vector3 trail = _flinchTrail.Update(tip, dt, _body.FlinchTrailSpring);
            _flinchTip = tip;
            _flinchLag = trail - tip;
            if (tip.sqrMagnitude < 1e-6f && _flinchLag.sqrMagnitude < 1e-6f)
            {
                return;
            }

            TipBone(_rig.Spine, tip * _body.FlinchSpineShare);
            TipBone(_rig.Chest, tip * (1f - _body.FlinchSpineShare));
            bool supporting = TryHoldSupportGrip(out SupportGrip grip);
            TipBone(_rig.Head, _flinchLag * _body.FlinchHeadTrail);
            TipBone(_rig.ArmLeft.Upper, _flinchLag * _body.FlinchArmTrail);
            TipBone(_rig.ArmRight.Upper, _flinchLag * _body.FlinchArmTrail);
            if (supporting)
            {
                RestoreSupportGrip(grip);
            }
        }

        /// <summary>Tips <paramref name="bone"/> over toward <paramref name="tip"/> (root space, its length the angle in degrees).</summary>
        private void TipBone(Transform bone, Vector3 tip)
        {
            float angle = tip.magnitude;
            if (bone == null || angle < 0.0001f)
            {
                return;
            }

            Vector3 toward = transform.rotation * (tip / angle);
            bone.rotation = Quaternion.AngleAxis(angle, Vector3.Cross(Vector3.up, toward)) * bone.rotation;
        }
    }
}

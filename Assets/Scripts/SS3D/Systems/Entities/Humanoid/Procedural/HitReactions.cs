using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Hit reactions (decision 20), in place of the game's flinch clips. Each hit (<see cref="ProceduralCombatState.FlinchSequence"/>)
    /// throws the body away from it, by its strength: the hips are shoved along the hit and sink, so the knees buckle; the
    /// spine and chest tip and the shoulders spin away; the head and upper arms trail behind through a slower spring, then
    /// swing past and settle, and the arms fly out (the owner, 2026-11-30: a hit has to move the whole body). A flinch never
    /// stops what the body is doing; a strong one also stumbles a step. A stagger (<see cref="ProceduralCombatState.Staggered"/>
    /// with the hit) kicks harder, stumbles further (<see cref="GaitGenerator.Stumble"/>) and cuts the action off; nothing
    /// starts until it ends. The root never moves. The torso's springs are laid on last, after the head's look, so nothing
    /// corrects the jolt away; the support hand stays on a two-handed item.
    /// </summary>
    public sealed class HitReactions
    {
        // The torso's tip, degrees, toward the root's right and forward.
        private SpringKick _flinchRight;
        private SpringKick _flinchForward;
        private SecondOrderVector _flinchTrail;
        // The hips' shove (right, forward) and dip, metres, and the shoulders' spin, degrees.
        private SpringKick _shoveRight;
        private SpringKick _shoveForward;
        private SpringKick _dipKick;
        private SpringKick _spinKick;
        private Vector3 _shove;
        private float _spin;
        private int _flinchSequence;
        private bool _flinchSequenceSeen;
        private bool _wasStaggered;
        private Vector3 _flinchTip;
        private Vector3 _flinchLag;
        private int _stumbles;
        // A melee blow's hold: how long until the reaction stops, and how long it then stays put.
        private float _untilHold;
        private float _holdLeft;
        private float _step;

        /// <summary>The torso's tip this frame, degrees, in root space (x toward the right, z forward): where the hit pushed it.</summary>
        internal Vector3 Tip => _flinchTip;

        /// <summary>How far the head and arms lag behind the torso's tip this frame, degrees, in root space.</summary>
        internal Vector3 Lag => _flinchLag;

        /// <summary>What the body shows of a hug, a pat or a shake.</summary>
        internal TouchReaction Touch { get; } = new();

        /// <summary>How many stumble steps the body has started (staggers and strong flinches).</summary>
        internal int StumbleCount => _stumbles;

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

        /// <summary>
        /// Before the action and the gait: the hips' springs move on, a new hit kicks the body, and a stagger or a strong
        /// flinch starts a stumble. Returns true when a stagger started, which cuts the action off.
        /// </summary>
        internal bool Update(ProceduralFrame frame, GroundProbe probe, float dt)
        {
            Touch.Update(frame, dt);
            dt = _step = PassHold(dt);
            ProceduralCombatState combat = frame.Combat;
            SpringShape shoving = frame.Body.ShoveSpring;
            // The hips never rise above where they stand: the rebound only brings them back.
            if (dt > 0f)
            {
                _shove = new Vector3(_shoveRight.Step(dt, shoving), Mathf.Min(0f, -_dipKick.Step(dt, shoving)), _shoveForward.Step(dt, shoving));
                _spin = _spinKick.Step(dt, frame.Body.FlinchSpring);
            }

            bool hit = false;
            if (!_flinchSequenceSeen)
            {
                // Hits from before the body existed are over.
                _flinchSequence = combat.FlinchSequence;
                _wasStaggered = combat.Staggered;
                _flinchSequenceSeen = true;
            }
            else if (combat.FlinchSequence != _flinchSequence)
            {
                _flinchSequence = combat.FlinchSequence;
                hit = true;
            }

            // The game sends a stagger's flinch with it; a stagger without one still stumbles.
            bool stagger = combat.Staggered && (hit || !_wasStaggered);
            _wasStaggered = combat.Staggered;
            if (!hit && !stagger)
            {
                return false;
            }

            ProceduralBodySettings body = frame.Body;
            _untilHold = combat.FlinchHolds ? body.HitPauseLeadSeconds : 0f;
            _holdLeft = combat.FlinchHolds ? body.HitPauseSeconds : 0f;
            Transform root = frame.Root;
            Vector3 push = PushDirection(combat.HasHitDirection, combat.HitDirection, root.forward);
            float degrees = stagger ? body.StaggerDegrees : FlinchDegrees(combat.FlinchStrength, body);
            Vector3 local = Quaternion.Inverse(root.rotation) * push;
            float speed = degrees * Recoil.KickSpeed(body.FlinchSpring);
            _flinchRight.Kick(local.x * speed);
            _flinchForward.Kick(local.z * speed);
            float shove = stagger ? body.StaggerShove : Mathf.Lerp(body.FlinchMinShove, body.FlinchMaxShove, combat.FlinchStrength / 3f);
            float shoveSpeed = shove * Recoil.KickSpeed(body.ShoveSpring);
            _shoveRight.Kick(local.x * shoveSpeed);
            _shoveForward.Kick(local.z * shoveSpeed);
            _dipKick.Kick(shoveSpeed * body.HitDip);
            // The struck shoulder goes back: the one on the side the hit came from, or either for a hit from straight ahead.
            float side = Mathf.Abs(local.x) > 0.25f ? -Mathf.Sign(local.x) : (_flinchSequence % 2 == 0 ? 1f : -1f);
            _spinKick.Kick(side * degrees * body.HitSpinShare * Recoil.KickSpeed(body.FlinchSpring));

            bool strong = !stagger && combat.FlinchStrength >= 2;
            float stumble = stagger ? body.StumbleDistance : body.StumbleDistance * 0.55f;
            if ((stagger || strong) && frame.Gait.Stumble(push * stumble, root.position, root.eulerAngles.y, probe) != null)
            {
                _stumbles++;
            }

            return stagger;
        }

        /// <summary>Before the legs: the hips are shoved along the hit and sink, tilting with it; the legs then bend to the feet.</summary>
        internal void ShiftPelvis(ProceduralFrame frame)
        {
            Touch.ShiftPelvis(frame);
            if (_shove.sqrMagnitude < 1e-7f)
            {
                return;
            }

            Transform hips = frame.Rig.Hips;
            Vector3 world = frame.Root.rotation * (_shove * frame.Rig.BodyScale);
            hips.position += world;
            Vector3 along = new(world.x, 0f, world.z);
            if (along.sqrMagnitude > 1e-8f)
            {
                hips.rotation = Quaternion.AngleAxis(along.magnitude * frame.Body.HitHipTilt, Vector3.Cross(Vector3.up, along.normalized))
                    * hips.rotation;
            }
        }

        /// <summary>Last in the frame: the torso tips by its spring, and the head and upper arms trail behind it.</summary>
        internal void Apply(ProceduralFrame frame)
        {
            ProceduralBodySettings body = frame.Body;
            if (_step > 0f)
            {
                _flinchTip = new Vector3(_flinchRight.Step(_step, body.FlinchSpring), 0f, _flinchForward.Step(_step, body.FlinchSpring));
                _flinchLag = _flinchTrail.Update(_flinchTip, _step, body.FlinchTrailSpring) - _flinchTip;
            }

            Vector3 tip = _flinchTip;
            if (tip.sqrMagnitude < 1e-6f && _flinchLag.sqrMagnitude < 1e-6f && Mathf.Abs(_spin) < 0.01f)
            {
                return;
            }

            ProceduralRig rig = frame.Rig;
            Transform root = frame.Root;
            TipBone(root, rig.Spine, tip * body.FlinchSpineShare);
            TipBone(root, rig.Chest, tip * (1f - body.FlinchSpineShare));
            bool supporting = SupportGrip.TryHold(frame, out SupportGrip grip);
            TipBone(root, rig.Head, _flinchLag * body.FlinchHeadTrail);
            TipBone(root, rig.ArmLeft.Upper, _flinchLag * body.FlinchArmTrail);
            TipBone(root, rig.ArmRight.Upper, _flinchLag * body.FlinchArmTrail);
            Spin(rig.Spine, _spin * 0.5f);
            Spin(rig.Chest, _spin * 0.5f);
            // The arms fly out from the sides as far as the torso is thrown.
            float fling = tip.magnitude * body.HitArmFling;
            Fling(rig.ArmRight.Upper, root.forward, fling);
            Fling(rig.ArmLeft.Upper, root.forward, -fling);
            if (supporting)
            {
                grip.Restore();
            }
        }

        /// <summary>What of <paramref name="dt"/> the reaction moves on by: all of it but a melee blow's hold.</summary>
        private float PassHold(float dt)
        {
            float lead = Mathf.Min(dt, _untilHold);
            _untilHold -= lead;
            float held = Mathf.Min(dt - lead, _holdLeft);
            _holdLeft -= held;
            return dt - held;
        }

        /// <summary>Turns <paramref name="bone"/> about the vertical: positive throws the right shoulder back.</summary>
        internal static void Spin(Transform bone, float degrees)
        {
            if (bone != null)
            {
                bone.rotation = Quaternion.AngleAxis(degrees, Vector3.up) * bone.rotation;
            }
        }

        private static void Fling(Transform bone, Vector3 forward, float degrees)
        {
            if (bone != null)
            {
                bone.rotation = Quaternion.AngleAxis(degrees, forward) * bone.rotation;
            }
        }

        /// <summary>Tips <paramref name="bone"/> over toward <paramref name="tip"/> (root space, its length the angle in degrees).</summary>
        internal static void TipBone(Transform root, Transform bone, Vector3 tip)
        {
            float angle = tip.magnitude;
            if (bone == null || angle < 0.0001f)
            {
                return;
            }

            Vector3 toward = root.rotation * (tip / angle);
            bone.rotation = Quaternion.AngleAxis(angle, Vector3.Cross(Vector3.up, toward)) * bone.rotation;
        }
    }
}

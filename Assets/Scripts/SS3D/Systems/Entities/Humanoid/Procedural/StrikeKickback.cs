using SS3D.Systems.Combat;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// What a blow does to the body that swings it. Once a swing that struck something lets go of its contact
    /// (<see cref="ActionPlayback.Landings"/>), the hand is thrown back along the blow, the torso rocks back with the striking
    /// shoulder, the hips give and sink a little, and the head and arms flop behind on a spring of their own; all of it jiggles
    /// back and forth a few times before it is still. A wall throws it all back, a body takes
    /// most of it (<see cref="StruckKind"/>), and a heavy weapon kicks more than a light one (<see cref="HeftOf"/>), a punch nearly as a crowbar does. Springs over
    /// the finished pose, as a shot's kick (<see cref="Recoil"/>) and a hit's reaction (<see cref="HitReactions"/>) are: the swing
    /// itself, its timing and the root are untouched.
    /// </summary>
    internal sealed class StrikeKickback
    {
        /// <summary>The stamina a swing costs that kicks as much as the settings say.</summary>
        private const float PlainStaminaCost = 10f;

        /// <summary>How far up a chop bounces for each metre back: it came down onto what it struck.</summary>
        private const float ChopLift = 0.6f;

        /// <summary>How much of the wrist's tip a bare fist takes: there is no weapon in it to be thrown back.</summary>
        private const float FistWristShare = 0.4f;

        // Along the blow's way back, root space, each 1 long at a plain blow's peak. An arm has its own, so blows that change hands
        // don't hand one arm's kick to the other.
        private VectorKick _armLeft;
        private VectorKick _armRight;
        private VectorKick _body;
        /// <summary>The striking shoulder thrown back: positive for the right one.</summary>
        private SpringKick _spin;
        private SecondOrderVector _trail;
        private Vector3 _lag;
        private int _landings;
        private bool _punched;

        /// <summary>How far the kick moved the hips this frame, world; the camera does not follow it.</summary>
        public Vector3 HipShift { get; private set; }

        /// <summary>How far the torso is thrown now, as a share of a plain blow's peak on something solid.</summary>
        internal float Value => _body.Value.magnitude;

        /// <summary>
        /// How hard a weapon kicks, 1 for a plain one: by the effort of swinging it (its stamina cost), squared so that a crowbar
        /// and a knife read apart. Item masses can't say it, being 1 kg for nearly every weapon.
        /// </summary>
        public static float HeftOf(in MeleeWeaponProfile weapon)
        {
            float effort = weapon.StaminaCost / PlainStaminaCost;
            return effort * effort;
        }

        /// <summary>The share of the blow that comes back from what it struck.</summary>
        public static float ShareOf(StruckKind struck, ProceduralBodySettings body) => struck switch
        {
            StruckKind.Solid => 1f,
            StruckKind.Body => body.StrikeOnBodyShare,
            StruckKind.Item => body.StrikeOnItemShare,
            _ => 0f,
        };

        /// <summary>
        /// After the actions: the springs move on, and a blow that has just let go kicks them, unless the arm is not carried onto its
        /// target (<paramref name="pullOff"/>, the viewer's clip editing).
        /// </summary>
        public void Update(ProceduralFrame frame, ActionPlayer actions, bool pullOff, float dt)
        {
            ProceduralBodySettings body = frame.Body;
            bool landed = actions.Landings != _landings;
            _landings = actions.Landings;
            if (landed && !pullOff)
            {
                Kick(frame, actions);
            }

            _armLeft.Step(dt, body.StrikeArmSpring);
            _armRight.Step(dt, body.StrikeArmSpring);
            _body.Step(dt, body.StrikeBodySpring);
            _spin.Step(dt, body.StrikeBodySpring);
            if (dt > 0f)
            {
                _lag = _trail.Update(_body.Value, dt, body.StrikeTrailSpring) - _body.Value;
            }
        }

        /// <summary>Before the legs, which then bend to the feet: the hips give along the kick and sink with it.</summary>
        public void ShiftPelvis(ProceduralFrame frame)
        {
            HipShift = Vector3.zero;
            // Seated, the hips are the seat's.
            if (frame.State.Seated || AtRest)
            {
                return;
            }

            Vector3 back = _body.Value;
            float sink = new Vector2(back.x, back.z).magnitude * frame.Body.StrikeHipDip;
            Vector3 shift = new(back.x * frame.Body.StrikeHipShove, -sink, back.z * frame.Body.StrikeHipShove);
            HipShift = frame.Root.rotation * (shift * frame.Rig.BodyScale);
            frame.Rig.Hips.position += HipShift;
        }

        /// <summary>
        /// Over the posed body, after the head's look, so nothing corrects the kick away: the torso, the head and arms behind it,
        /// then the hand.
        /// </summary>
        public void Apply(ProceduralFrame frame)
        {
            if (AtRest)
            {
                return;
            }

            ProceduralBodySettings body = frame.Body;
            ProceduralRig rig = frame.Rig;
            Transform root = frame.Root;
            bool supporting = SupportGrip.TryHold(frame, out SupportGrip grip);
            Vector3 tip = Flat(_body.Value) * body.StrikeTorsoDegrees;
            float spin = _spin.Value * body.StrikeSpinDegrees;
            HitReactions.TipBone(root, rig.Spine, tip * body.FlinchSpineShare);
            HitReactions.TipBone(root, rig.Chest, tip * (1f - body.FlinchSpineShare));
            HitReactions.Spin(rig.Spine, spin * body.FlinchSpineShare);
            HitReactions.Spin(rig.Chest, spin * (1f - body.FlinchSpineShare));

            Vector3 lag = Flat(_lag) * (body.StrikeTorsoDegrees * body.StrikeTrail);
            HitReactions.TipBone(root, rig.Head, lag);
            HitReactions.TipBone(root, rig.ArmLeft.Upper, lag);
            HitReactions.TipBone(root, rig.ArmRight.Upper, lag);

            float wrist = body.StrikeWristDegrees * (_punched ? FistWristShare : 1f);
            ThrowBack(frame, rig.ArmLeft, _armLeft.Value, wrist);
            ThrowBack(frame, rig.ArmRight, _armRight.Value, wrist);
            if (supporting)
            {
                grip.Restore();
            }
        }

        /// <summary>Still at once; blows that already landed stay counted, or the last one would kick again.</summary>
        public void Forget()
        {
            _armLeft = default;
            _armRight = default;
            _body = default;
            _spin = default;
            _trail = default;
            _lag = Vector3.zero;
            HipShift = Vector3.zero;
        }

        private bool AtRest => _armLeft.AtRest && _armRight.AtRest && _body.AtRest && Mathf.Abs(_spin.Value) < 0.0001f && _lag.sqrMagnitude < 1e-8f;

        private void Kick(ProceduralFrame frame, ActionPlayer actions)
        {
            ProceduralBodySettings body = frame.Body;
            ProceduralCombatState combat = frame.Combat;
            float heft = Recoil.KickScale(combat.StrikeHeft);
            heft = actions.IsPunch ? Mathf.Max(heft, body.StrikePunchHeft) : heft;
            float strength = body.StrikeKickback * ShareOf(combat.ActionStruck, body) * heft * actions.Amplitude;
            if (strength <= 0f || !combat.HasActionTarget || actions.Current == null)
            {
                return;
            }

            _punched = actions.IsPunch;
            bool left = actions.Current.Mirrored;
            TwoBoneChain arm = left ? frame.Rig.ArmLeft : frame.Rig.ArmRight;
            Vector3 back = Quaternion.Inverse(frame.Root.rotation) * (arm.Upper.position - combat.ActionTarget);
            back = back.sqrMagnitude > 1e-6f ? back.normalized : Vector3.back;
            Vector3 bounce = actions.IsPunch ? back : (back + (Vector3.up * ChopLift)).normalized;

            Vector3 thrown = bounce * (strength * Recoil.KickSpeed(body.StrikeArmSpring));
            if (left)
            {
                _armLeft.Kick(thrown);
            }
            else
            {
                _armRight.Kick(thrown);
            }

            float bodySpeed = strength * Recoil.KickSpeed(body.StrikeBodySpring);
            _body.Kick(back * bodySpeed);
            _spin.Kick(left ? -bodySpeed : bodySpeed);
        }

        /// <summary>The hand goes back along the kick, the elbow folding for it, and tips back at the wrist, a held weapon with it.</summary>
        private static void ThrowBack(ProceduralFrame frame, TwoBoneChain arm, Vector3 kick, float wristDegrees)
        {
            if (kick.sqrMagnitude < 1e-8f)
            {
                return;
            }

            Transform hand = arm.End;
            Quaternion turn = hand.rotation;
            // From the pose the swing left: solving the arm afresh would throw the elbow to its pole.
            arm.Shift(hand.position + (frame.Root.rotation * (kick * (frame.Body.StrikeArmBack * frame.Rig.BodyScale))));
            hand.rotation = turn;
            HitReactions.TipBone(frame.Root, hand, Flat(kick) * wristDegrees);
        }

        private static Vector3 Flat(Vector3 vector) => new(vector.x, 0f, vector.z);

        /// <summary>A <see cref="SpringKick"/> along each axis: a kick one way over what is left of another adds up.</summary>
        private struct VectorKick
        {
            private SpringKick _x;
            private SpringKick _y;
            private SpringKick _z;

            public readonly Vector3 Value => new(_x.Value, _y.Value, _z.Value);

            public readonly bool AtRest => Value.sqrMagnitude < 1e-8f;

            public void Kick(Vector3 speed)
            {
                _x.Kick(speed.x);
                _y.Kick(speed.y);
                _z.Kick(speed.z);
            }

            public void Step(float dt, SpringShape shape)
            {
                _x.Step(dt, shape);
                _y.Step(dt, shape);
                _z.Step(dt, shape);
            }
        }
    }
}

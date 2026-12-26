using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// What a body shows when someone helps it with a bare hand (health.md §4, <see cref="HelpTouch"/>), from the moment the
    /// touch lands: hugged, it leans in to them, its head past theirs, and its free hands hold them back; patted, its head nods
    /// under each pat; shaken on the floor, it rocks. Nothing it does is cut off, and its root never moves. A ragdoll is shaken by
    /// the server instead (<see cref="RagdollJostle"/>).
    /// </summary>
    internal sealed class TouchReaction
    {
        /// <summary>A hug's lean comes in, holds and goes over these, seconds, as the hugger's arms do.</summary>
        private const float HugIn = 0.2f;
        private const float HugHold = 0.65f;
        private const float HugOut = 0.4f;

        /// <summary>The pats and the seconds between them, as the clip has them.</summary>
        private const int Pats = 3;
        private const float PatGap = 6f / 30f;

        private const float RockSeconds = 0.9f;
        private const float RocksPerSecond = 3.2f;

        /// <summary>Where a hugged body's hands go, off its chest: to its sides, down and in front, metres.</summary>
        private static readonly Vector3 HoldBack = new(0.17f, -0.14f, 0.34f);

        /// <summary>
        /// Where the chest and head were last shown, off the root: whoever hugs or pats this body steps in to that, not to the
        /// bones, which the Animator writes again before the next pose.
        /// </summary>
        internal Vector3 ShownChest { get; private set; }

        internal Vector3 ShownHead { get; private set; }

        private int _sequence;
        private bool _sequenceSeen;
        private HelpTouch _touch;
        private float _time = float.PositiveInfinity;
        // World space, flat: toward whoever touches, and the side their head goes past.
        private Vector3 _toward;
        private Vector3 _aside;
        private bool _facesThem;
        private bool _leftFree;
        private bool _rightFree;
        private int _patsLeft;
        private SpringKick _nod;

        /// <summary>How much of a hug's lean shows <paramref name="time"/> seconds after it closed, 0 to 1.</summary>
        public static float HugAmount(float time)
        {
            return ProceduralMath.SmoothStep(0f, HugIn, time) * (1f - ProceduralMath.SmoothStep(HugHold, HugHold + HugOut, time));
        }

        /// <summary>How far a shaken body is rocked to one side <paramref name="time"/> seconds after it started, -1 to 1.</summary>
        public static float RockAmount(float time)
        {
            return time < 0f || time >= RockSeconds ? 0f : Mathf.Sin(time * RocksPerSecond * 2f * Mathf.PI) * (1f - (time / RockSeconds));
        }

        /// <summary>Starts what a new touch shows and moves it on.</summary>
        internal void Update(ProceduralFrame frame, float dt)
        {
            ProceduralCombatState combat = frame.Combat;
            _time += dt;
            if (!_sequenceSeen)
            {
                // Touches from before the body existed are over.
                _sequence = combat.TouchSequence;
                _sequenceSeen = true;
            }
            else if (combat.TouchSequence != _sequence)
            {
                _sequence = combat.TouchSequence;
                _touch = combat.Touch;
                _time = 0f;
                Vector3 push = HitReactions.PushDirection(combat.HasHitDirection, combat.HitDirection, frame.Root.forward);
                _toward = -push;
                // A right-handed hugger's head goes to their left, so this one goes to their right.
                _aside = Vector3.Cross(Vector3.up, push) * (combat.TouchLeftHanded ? -1f : 1f);
                _facesThem = Vector3.Dot(_toward, frame.Root.forward) > 0.3f;
                _leftFree = combat.TouchLeftFree;
                _rightFree = combat.TouchRightFree;
                _patsLeft = _touch == HelpTouch.PatHead ? Pats : 0;
            }

            if (_patsLeft > 0 && _time >= (Pats - _patsLeft) * PatGap)
            {
                _patsLeft--;
                _nod.Kick(Recoil.KickSpeed(frame.Body.PatNodSpring));
            }

            _nod.Step(dt, frame.Body.PatNodSpring);
        }

        /// <summary>Before the legs: the hips give a little under a pat, or a hug's squeeze.</summary>
        internal void ShiftPelvis(ProceduralFrame frame)
        {
            float give = Mathf.Max(0f, _nod.Value) + (_touch == HelpTouch.Hug ? HugAmount(_time) : 0f);
            if (give > 0.001f)
            {
                frame.Rig.Hips.position += Vector3.down * (give * frame.Body.TouchDip * frame.Rig.BodyScale);
            }
        }

        /// <summary>Last in the frame, over whatever pose the body has. A body busy with <paramref name="ownership"/> keeps its arms.</summary>
        internal void Apply(ProceduralFrame frame, float ownership)
        {
            ProceduralRig rig = frame.Rig;
            ProceduralBodySettings body = frame.Body;
            if (Mathf.Abs(_nod.Value) > 0.001f)
            {
                float nod = _nod.Value * body.PatNodDegrees;
                Turn(rig.Neck, frame.Root.right, nod * 0.5f);
                Turn(rig.Head, frame.Root.right, nod * 0.5f);
            }

            if (_touch == HelpTouch.Shake && _time < RockSeconds)
            {
                Vector3 along = (rig.Head.position - rig.Hips.position).normalized;
                float rock = RockAmount(_time) * body.ShakeRockDegrees;
                Turn(rig.Spine, along, rock);
                Turn(rig.Head, along, -rock * 0.4f);
            }

            Hugged(frame, ownership);
            ShownChest = rig.ToRootSpace(rig.Chest.position);
            ShownHead = rig.ToRootSpace(rig.Head.position);
        }

        private void Hugged(ProceduralFrame frame, float ownership)
        {
            float hug = _touch == HelpTouch.Hug ? HugAmount(_time) : 0f;
            if (hug <= 0f)
            {
                return;
            }

            ProceduralRig rig = frame.Rig;
            ProceduralBodySettings body = frame.Body;
            float lean = hug * body.HuggedLeanDegrees;
            Vector3 leanAxis = Vector3.Cross(Vector3.up, _toward);
            Vector3 asideAxis = Vector3.Cross(Vector3.up, _aside);
            Turn(rig.Spine, leanAxis, lean * 0.5f);
            Turn(rig.Chest, leanAxis, lean * 0.5f);
            Turn(rig.Spine, asideAxis, lean * 0.6f);
            float tilt = hug * body.HuggedHeadDegrees;
            Turn(rig.Neck, asideAxis, tilt * 0.5f);
            Turn(rig.Head, asideAxis, tilt * 0.5f);
            float arms = _facesThem ? hug * (1f - ownership) : 0f;
            Hold(frame, rig.ArmLeft, -1f, _leftFree ? arms : 0f);
            Hold(frame, rig.ArmRight, 1f, _rightFree ? arms : 0f);
        }

        private static void Hold(ProceduralFrame frame, TwoBoneChain arm, float side, float weight)
        {
            if (weight <= 0f)
            {
                return;
            }

            Vector3 off = new(HoldBack.x * side, HoldBack.y, HoldBack.z);
            Vector3 wrist = frame.Rig.Chest.position + (frame.Root.rotation * (off * frame.Rig.BodyScale));
            arm.Solve(Vector3.Lerp(arm.End.position, wrist, weight), frame.ElbowPole(side));
        }

        private static void Turn(Transform bone, Vector3 axis, float degrees)
        {
            if (bone != null)
            {
                bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
            }
        }
    }
}

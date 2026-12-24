using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Downed with a one-handed gun and an aim (decision 37): the gun arm reaches from the lying pose toward the aim by IK, the
    /// gun turned onto it, kept off the floor, and the head looks. A held item's hand keeps its grip, crawling or not.
    /// </summary>
    internal sealed class ProneAimLayer
    {
        /// <summary>The aim's blend, running evenly; <see cref="_proneAim"/> is it eased.</summary>
        private float _proneRaise;
        private float _proneAim;
        private float _proneAimError = -1f;

        /// <summary>How far the prone aim has come in (0 to 1).</summary>
        public float Amount => _proneAim;

        /// <summary>How far off the aim the muzzle points, degrees (-1: not aiming).</summary>
        public float Error => _proneAimError;

        /// <summary>A one-handed gun with an aim: lying, the body aims from the floor instead of crawling.</summary>
        public static bool IsWanted(in ProceduralCombatState combat)
        {
            return combat.Mode == HumanoidCombatMode.Ranged && combat.PistolHold && combat.HasAimPoint;
        }

        /// <summary>No floor pose holds the body: the aim is gone.</summary>
        public void Drop() => _proneRaise = _proneAim = 0f;

        /// <summary>A ragdoll holds the body: nothing is aimed.</summary>
        public void Clear()
        {
            _proneRaise = _proneAim = 0f;
            _proneAimError = -1f;
        }

        /// <summary>Over the floor pose (which holds <paramref name="floorWeight"/> of the body): the grip, then the aim.</summary>
        public void Apply(ProceduralFrame frame, bool lying, float floorWeight, float dt)
        {
            ProceduralBodySettings body = frame.Body;
            _proneRaise = Mathf.MoveTowards(_proneRaise, lying && IsWanted(frame.Combat) ? 1f : 0f, dt * body.AimBlendRate);
            _proneAim = ProceduralMath.SmoothStep(0f, 1f, _proneRaise);
            _proneAimError = -1f;
            bool weaponLeft = frame.Combat.WeaponInLeftHand;
            if (frame.Combat.PrimaryFingers != null && floorWeight > 0f)
            {
                HandShaper.Shape(frame, weaponLeft, frame.Combat.PrimaryFingers, floorWeight);
            }

            if (_proneAim <= 0.001f)
            {
                return;
            }

            ProceduralRig rig = frame.Rig;
            Transform root = frame.Root;
            Transform muzzle = frame.Combat.Muzzle;
            TwoBoneChain arm = weaponLeft ? rig.ArmLeft : rig.ArmRight;
            Transform display = weaponLeft ? rig.HoldLeft : rig.HoldRight;
            Vector3 aimPoint = frame.Combat.AimPoint;
            Vector3 shoulder = arm.Upper.position;
            Vector3 aim = frame.AimDirection(shoulder, aimPoint);
            Vector3 hand = shoulder + (aim * (arm.Length * body.ProneAimReach));
            float floor = FloorPoser.ProbeFloor(frame, hand, root.position.y, out Vector3 under, out _) ? under.y : root.position.y;
            hand.y = Mathf.Max(hand.y, floor + body.ProneAimClearance);
            Vector3 outward = shoulder - rig.Neck.position;
            outward.y = 0f;
            Vector3 pole = ((-Vector3.up * 0.6f) + (outward.sqrMagnitude > 1e-6f ? outward.normalized : -root.right)).normalized;
            Quaternion upper = arm.Upper.localRotation;
            Quaternion lower = arm.Lower.localRotation;
            for (int i = 0; i < 2; i++)
            {
                Vector3 displayOffset = display != null ? display.position - arm.End.position : Vector3.zero;
                // Each pass starts from the crawl's arm again, so the passes do not add up to more than the blend.
                arm.Upper.localRotation = upper;
                arm.Lower.localRotation = lower;
                arm.Solve(hand - displayOffset, pole, _proneAim);
                if (muzzle == null)
                {
                    break;
                }

                Quaternion turn = Quaternion.FromToRotation(muzzle.forward, frame.AimDirection(muzzle.position, aimPoint));
                arm.End.rotation = Quaternion.Slerp(Quaternion.identity, turn, _proneAim) * arm.End.rotation;
            }

            if (muzzle != null)
            {
                _proneAimError = Vector3.Angle(muzzle.forward, frame.AimDirection(muzzle.position, aimPoint));
            }

            Vector3 look = rig.Head.rotation * (Quaternion.Inverse(frame.Measure.HeadRootRotation) * Vector3.forward);
            Vector3 toAim = frame.AimDirection(rig.Head.position, aimPoint);
            Quaternion lookTurn = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(look, toAim), body.ProneHeadMaxTurn);
            rig.Head.rotation = Quaternion.Slerp(Quaternion.identity, lookTurn, body.ProneHeadLookWeight * _proneAim) * rig.Head.rotation;
        }
    }
}

using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// What one get-up does, decided once as it starts from how the body lies: which way round it lies, which foot leads and
    /// which hand pushes, and the spots on the floor the hands and knees go to. Everything is in root space; the root already
    /// stands where the body will.
    /// </summary>
    internal sealed class GetUpPlan
    {
        /// <summary>How far ahead of the lying hips a body stands up, metres: from the belly under its chest, from the back at its feet.</summary>
        public const float BellyStandsAhead = 0.3f;
        public const float BackStandsAhead = 0.38f;

        /// <summary>The control-back time the keys and moves are timed for, seconds.</summary>
        public const float AuthoredControlSeconds = 2.1f;

        /// <summary>Lying on its belly (or that side of its flank).</summary>
        public bool FromBelly { get; private set; }

        /// <summary>The left foot steps up first (from the belly) or plants first (from the back).</summary>
        public bool LeftLeads { get; private set; }

        /// <summary>The hips over the floor where the body lay, at the floor's height.</summary>
        public Vector3 Lay { get; private set; }

        public Vector3 KneelLeft { get; private set; }

        public Vector3 KneelRight { get; private set; }

        public Vector3 PalmLeft { get; private set; }

        public Vector3 PalmRight { get; private set; }

        /// <summary>Real seconds to the seconds the keys are authored in.</summary>
        public float Rate { get; private set; } = 1f;

        /// <summary>When the body stands, authored seconds.</summary>
        public float End { get; private set; }

        /// <summary>Where a body with its hips at <paramref name="hips"/> stands up, facing <paramref name="forward"/>; the height is the root's own.</summary>
        public static Vector3 StandingSpot(Vector3 hips, Vector3 forward, float floorHeight, bool facingDown)
        {
            forward.y = 0f;
            Vector3 spot = hips + (forward.normalized * (facingDown ? BellyStandsAhead : BackStandsAhead));
            spot.y = floorHeight;
            return spot;
        }

        /// <summary>Decides the get-up from the pose the bones hold now.</summary>
        public void Decide(ProceduralFrame frame, bool facingDown, bool leftHolds, bool rightHolds)
        {
            ProceduralRig rig = frame.Rig;
            GetUpAnimation.Clip clip = GetUpAnimation.For(facingDown);
            FromBelly = facingDown;
            Rate = AuthoredControlSeconds / clip.ControlBackSeconds;
            End = clip.TotalSeconds * Rate;
            Lay = OnFloor(frame, rig.ToRootSpace(rig.Hips.position));
            LeftLeads = PicksLeft(frame, leftHolds, rightHolds);

            float scale = rig.BodyScale;
            if (facingDown)
            {
                PalmLeft = Palm(frame, rig.ArmLeft, -1f, new Vector2(0.18f, 0.3f), new Vector2(0.24f, 0.4f), scale);
                PalmRight = Palm(frame, rig.ArmRight, 1f, new Vector2(0.18f, 0.3f), new Vector2(0.24f, 0.4f), scale);
                KneelLeft = OnFloor(frame, Lay + (new Vector3(-0.12f, 0f, -0.36f) * scale));
                KneelRight = OnFloor(frame, Lay + (new Vector3(0.12f, 0f, -0.36f) * scale));
            }
            else
            {
                PalmLeft = Palm(frame, rig.ArmLeft, -1f, new Vector2(0.22f, 0.32f), new Vector2(-0.2f, -0.06f), scale);
                PalmRight = Palm(frame, rig.ArmRight, 1f, new Vector2(0.22f, 0.32f), new Vector2(-0.2f, -0.06f), scale);
            }
        }

        /// <summary>
        /// A bad leg never leads, and the hand on the far side of the leading foot does the pushing off the back, so a bad arm
        /// decides next, then a full hand; otherwise the foot that already lies nearer to where it goes.
        /// </summary>
        private bool PicksLeft(ProceduralFrame frame, bool leftHolds, bool rightHolds)
        {
            if (frame.LimpSign != 0f)
            {
                return frame.LimpSign > 0f;
            }

            float arms = frame.State.InjuredArmLeft - frame.State.InjuredArmRight;
            if (!FromBelly && Mathf.Abs(arms) > 0.2f)
            {
                return arms > 0f;
            }

            if (!FromBelly && leftHolds != rightHolds)
            {
                return leftHolds;
            }

            Vector3 root = frame.Root.position;
            return (frame.Rig.LegLeft.End.position - root).sqrMagnitude <= (frame.Rig.LegRight.End.position - root).sqrMagnitude;
        }

        /// <summary>Where a hand pushes on the floor: as near to where it lies as an arm that pushes there can be.</summary>
        private Vector3 Palm(ProceduralFrame frame, TwoBoneChain arm, float side, Vector2 outward, Vector2 ahead, float scale)
        {
            Vector3 hand = (frame.Rig.ToRootSpace(arm.End.position) - Lay) / scale;
            Vector3 spot = new(side * Mathf.Clamp(hand.x * side, outward.x, outward.y), 0f, Mathf.Clamp(hand.z, ahead.x, ahead.y));
            return OnFloor(frame, Lay + (spot * scale));
        }

        /// <summary>The spot on the floor under or over a root-space spot, probed from the root's height.</summary>
        public static Vector3 OnFloor(ProceduralFrame frame, Vector3 rootSpot)
        {
            Vector3 root = frame.Root.position;
            Vector3 world = root + (frame.Root.rotation * rootSpot);
            world.y = root.y;
            FloorPoser.ProbeFloor(frame, world, root.y, out Vector3 floor, out _);
            // A table over the body, or a hole beside it, is not what it pushes on.
            rootSpot.y = Mathf.Clamp(floor.y - root.y, -0.25f, 0.25f);
            return rootSpot;
        }
    }
}

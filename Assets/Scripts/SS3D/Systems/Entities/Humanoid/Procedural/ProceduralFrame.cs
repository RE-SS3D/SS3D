using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// What the layers of one procedural body share: the body itself, its tunables, this frame's inputs and the values
    /// several layers read as the frame goes, with the directions measured against the body. The animator owns it, fills it
    /// and hands it to each layer; a layer's own state stays in the layer.
    /// </summary>
    internal sealed class ProceduralFrame
    {
        /// <summary>The character root: whatever moves it drives the body.</summary>
        public Transform Root;
        /// <summary>The bones; null when the model has no humanoid rig.</summary>
        public ProceduralRig Rig;
        public ProceduralBodySettings Body;
        public HumanoidActionLibrary ActionLibrary;
        public ProceduralCombatState Combat;
        public ProceduralBodyState State;
        /// <summary>Whether the fingers are posed; far and unseen bodies skip them.</summary>
        public bool Fingers = true;
        /// <summary>
        /// The Animator keeps evaluating under the body, and the game moves the root
        /// (<see cref="ProceduralHumanoidAnimator.RunOverAnimator"/>).
        /// </summary>
        public bool OverAnimator;
        /// <summary>What the foot and floor probes stand on.</summary>
        public LayerMask GroundMask;
        /// <summary>The foot planner; null until the body has a rig and a stance.</summary>
        public GaitGenerator Gait;
        /// <summary>The stance's feet, hips, head and arm hang this frame (blended while the stance changes).</summary>
        public StanceMeasure Measure;

        public readonly RootMotionTracker Motion = new();
        public readonly LocomotionBlends Blends = new();
        public readonly BodyBones Bones = new();
        public readonly PreparedActions Prepared = new();

        public bool Standing => State.Presentation == ProceduralPresentation.Standing;

        /// <summary>-1 for a left limp, +1 for a right one, 0 without one.</summary>
        public float LimpSign => State.LimpSide == LimpSide.Left ? -1f : State.LimpSide == LimpSide.Right ? 1f : 0f;

        /// <summary>A gun is held at the ready: a ranged stance with a muzzle.</summary>
        public bool HoldsGun => Combat.Mode == HumanoidCombatMode.Ranged && Combat.Muzzle != null;

        /// <summary>Elbows bend down and out (<paramref name="side"/> +1 for the right arm).</summary>
        public Vector3 ElbowPole(float side)
        {
            return (-Vector3.up + (Root.right * (side * 0.7f)) - (Root.forward * 0.2f)).normalized;
        }

        /// <summary>Turns <paramref name="bone"/> by its share of an aim's yaw (about up) and pitch (about the body's right).</summary>
        public void TurnForAim(Transform bone, float share, float yaw, float pitch)
        {
            // Unity turns +Z toward -Y for a positive angle about +X, so pitching up is negative.
            bone.rotation = Quaternion.AngleAxis(yaw * share, Vector3.up)
                * Quaternion.AngleAxis(-pitch * share, Root.right)
                * bone.rotation;
        }

        /// <summary>
        /// The way to point from <paramref name="from"/> at <paramref name="aimPoint"/>. A point right at it, beside it or
        /// behind it would swing the aim wildly, so a point nearer than <see cref="ProceduralBodySettings.MinAimDistance"/>
        /// is read from further back along the body's forward: it eases into the exact direction with no jump, and a point
        /// just behind reads as straight ahead.
        /// </summary>
        public Vector3 AimDirection(Vector3 from, Vector3 aimPoint)
        {
            float reach = Body.MinAimDistance;
            Vector3 toTarget = aimPoint - from;
            float near = 1f - ProceduralMath.SmoothStep(reach, reach * 1.5f, toTarget.magnitude);
            toTarget += Root.forward * (near * Mathf.Max(0f, reach - Vector3.Dot(toTarget, Root.forward)));
            return toTarget.sqrMagnitude > 1e-4f ? toTarget.normalized : Root.forward;
        }
    }
}

using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Item holds mode's edits worked out from numbers: what a hold stores and what the body laid under it, never the bones
    /// as they show now (a frame behind an edit, still while the viewer is paused, blended while a hold comes in). Scene-free,
    /// so EditMode tests check it.
    /// </summary>
    internal static class ViewerHoldMath
    {
        /// <summary>At or over this much of a hold, a turn is stored as it is: under it, it is scaled up by how far the body is in.</summary>
        private const float FullWeight = 0.999f;

        /// <summary>
        /// An arm bone's local rotation as a hold lays it: the body's pose under it (<paramref name="before"/>) turned by the
        /// stored <paramref name="turn"/>, as far as the body is into the hold (<c>HoldGuide.ApplySituation</c>).
        /// </summary>
        internal static Quaternion LaidLocal(Quaternion before, Quaternion turn, float weight)
        {
            return before * Quaternion.Slerp(Quaternion.identity, turn, Mathf.Clamp01(weight));
        }

        /// <summary>The body's pose under a hold's turn, from the bone as the hold left it (<paramref name="laid"/>): the turn undone.</summary>
        internal static Quaternion BeforeTurn(Quaternion laid, Quaternion turn, float weight)
        {
            return laid * Quaternion.Inverse(Quaternion.Slerp(Quaternion.identity, turn, Mathf.Clamp01(weight)));
        }

        /// <summary>
        /// The turn to store so an arm bone shows <paramref name="wanted"/> (its local rotation) over the body's pose
        /// <paramref name="before"/>, the hold <paramref name="weight"/> of the way in: the turn is laid scaled by the weight, so
        /// it is stored scaled up by its inverse, and shows whole once the body is fully in the hold.
        /// </summary>
        internal static Quaternion ArmTurnFor(Quaternion before, Quaternion wanted, float weight)
        {
            Quaternion applied = Quaternion.Inverse(before) * wanted;
            return weight >= FullWeight ? applied : ScaleAngle(applied, 1f / Mathf.Max(weight, 1e-4f));
        }

        /// <summary>
        /// <paramref name="turn"/> about the same axis by <paramref name="scale"/> times its angle (the short way round). Not
        /// <c>Quaternion.SlerpUnclamped</c>: past 1 it does not scale the angle exactly (an 11.36 deg turn times 4 came out
        /// 43.98 deg), so a turn laid back with <c>Slerp</c> fell short.
        /// </summary>
        internal static Quaternion ScaleAngle(Quaternion turn, float scale)
        {
            Vector3 axis = new(turn.x, turn.y, turn.z);
            float sin = axis.magnitude;
            if (sin < 1e-9f)
            {
                return Quaternion.identity;
            }

            float half = Mathf.Atan2(sin, Mathf.Abs(turn.w)) * scale;
            axis *= (turn.w < 0f ? -1f : 1f) * Mathf.Sin(half) / sin;
            return new Quaternion(axis.x, axis.y, axis.z, Mathf.Cos(half));
        }

        /// <summary>
        /// A bone's local rotation turned by <paramref name="worldTurn"/> about its joint: the turn taken into the parent's frame
        /// (<paramref name="parentWorld"/>) and put before the bone's own.
        /// </summary>
        internal static Quaternion TurnInParent(Quaternion parentWorld, Quaternion worldTurn, Quaternion local)
        {
            return Quaternion.Inverse(parentWorld) * worldTurn * parentWorld * local;
        }

        /// <summary>A pose turned by <paramref name="turn"/> about <paramref name="pivot"/>, then moved by <paramref name="move"/> (world terms, what a gizmo gives).</summary>
        internal static void TurnAbout(ref Vector3 position, ref Quaternion rotation, Vector3 pivot, Vector3 move, Quaternion turn)
        {
            position = pivot + (turn * (position - pivot)) + move;
            rotation = turn * rotation;
        }

        /// <summary>A pose carried by a frame: <paramref name="localPosition"/> in metres along the frame's axes, <paramref name="localRotation"/> after its rotation.</summary>
        internal static void Carry(Vector3 framePosition, Quaternion frameRotation, Vector3 localPosition, Quaternion localRotation,
            out Vector3 position, out Quaternion rotation)
        {
            position = framePosition + (frameRotation * localPosition);
            rotation = frameRotation * localRotation;
        }
    }

    /// <summary>
    /// An arm's three bones (upper arm, forearm, hand) as numbers: where the shoulder is and how the upper arm's parent is
    /// turned (read from the scene: no hold edit moves them), where each joint is in the bone before it, and each bone's local
    /// rotation. The Item holds mode lays a stored hold on it to know where an edit starts from without waiting for the body to
    /// pose (<see cref="ViewerHoldArm"/>), and solves it (<see cref="ViewerArmIk"/>).
    /// </summary>
    internal struct ViewerArmChain
    {
        /// <summary>The upper arm's joint, world.</summary>
        public Vector3 Shoulder;

        /// <summary>The upper arm's parent's world rotation.</summary>
        public Quaternion Parent;

        /// <summary>The forearm's joint in the upper arm's frame, in world units.</summary>
        public Vector3 ElbowOffset;

        /// <summary>The hand's joint in the forearm's frame, in world units.</summary>
        public Vector3 WristOffset;

        public Quaternion Upper;
        public Quaternion Fore;
        public Quaternion Hand;

        public readonly Quaternion UpperWorld => Parent * Upper;

        public readonly Quaternion ForeWorld => UpperWorld * Fore;

        public readonly Quaternion HandWorld => ForeWorld * Hand;

        public readonly Vector3 Elbow => Shoulder + (UpperWorld * ElbowOffset);

        public readonly Vector3 Wrist => Elbow + (ForeWorld * WristOffset);

        /// <summary>The arm as the bones are now.</summary>
        internal static ViewerArmChain Of(Transform upper, Transform fore, Transform hand)
        {
            return new ViewerArmChain
            {
                Shoulder = upper.position,
                Parent = upper.parent != null ? upper.parent.rotation : Quaternion.identity,
                ElbowOffset = Quaternion.Inverse(upper.rotation) * (fore.position - upper.position),
                WristOffset = Quaternion.Inverse(fore.rotation) * (hand.position - fore.position),
                Upper = upper.localRotation,
                Fore = fore.localRotation,
                Hand = hand.localRotation,
            };
        }

        /// <summary>The local rotation of the bone at <paramref name="index"/> (0 the upper arm, 1 the forearm, 2 the hand).</summary>
        internal readonly Quaternion Local(int index) => index == 0 ? Upper : index == 1 ? Fore : Hand;

        internal void SetLocal(int index, Quaternion local)
        {
            switch (index)
            {
                case 0:
                    Upper = local;
                    break;
                case 1:
                    Fore = local;
                    break;
                default:
                    Hand = local;
                    break;
            }
        }

        /// <summary>The world rotation of the bone above the one at <paramref name="index"/>.</summary>
        internal readonly Quaternion ParentWorldOf(int index) => index == 0 ? Parent : index == 1 ? UpperWorld : ForeWorld;

        /// <summary>Takes the bones' world rotations (a solve's) as their local rotations.</summary>
        internal void SetWorld(Quaternion upperWorld, Quaternion foreWorld, Quaternion handWorld)
        {
            Upper = Quaternion.Inverse(Parent) * upperWorld;
            Fore = Quaternion.Inverse(upperWorld) * foreWorld;
            Hand = Quaternion.Inverse(foreWorld) * handWorld;
        }
    }
}

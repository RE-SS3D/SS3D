using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Server: what a body knows of the hit landing on it this frame (<see cref="HumanHealthController"/>): where it came from,
    /// if its attacker said, and the zone it landed on. The body's reaction and its ragdoll push away from it, and knock the
    /// struck limb.
    /// </summary>
    internal sealed class NotedHit
    {
        private Vector3 _from;
        private int _fromFrame = -1;
        private Vector3? _point;
        private bool _thrown;
        private BodyZone _zone;
        private int _zoneFrame = -1;

        /// <summary>Where the hit landing this frame came from, if its attacker said.</summary>
        public Vector3? From => _fromFrame == Time.frameCount ? _from : null;

        /// <summary>The hit landing this frame is a melee blow, whose spot on the body its attacker gave.</summary>
        public bool Struck => From.HasValue && _point.HasValue;

        /// <summary>
        /// The hit landing this frame is a thrown item's: it hurts, but it neither trips nor staggers anyone (combat.md §3), and
        /// <c>ThrownHit</c> shows its jolt.
        /// </summary>
        public bool Thrown => From.HasValue && _thrown;

        /// <summary>Where on the body a blow lands this frame, from <paramref name="body"/>'s own position; zero when not known.</summary>
        public Vector3 OffsetFrom(Vector3 body) => Struck ? _point.Value - body : Vector3.zero;

        /// <summary>The ragdoll bone of the zone a hit landed on this frame, if one did.</summary>
        public HumanBodyBones? Bone => _zoneFrame == Time.frameCount ? BoneOf(_zone) : null;

        public void NoteFrom(Vector3 origin, Vector3? point, bool thrown)
        {
            _from = origin;
            _point = point;
            _thrown = thrown;
            _fromFrame = Time.frameCount;
        }

        public void NoteZone(BodyZone zone)
        {
            _zone = zone;
            _zoneFrame = Time.frameCount;
        }

        /// <summary>
        /// A killing hit this frame throws the body away from where it came from (the body's own death ragdoll, which runs
        /// next, keeps that push).
        /// </summary>
        public void ThrowCorpse(Ragdoll ragdoll)
        {
            if (ragdoll != null && From.HasValue)
            {
                ragdoll.ServerDeathRagdoll(From, Bone);
            }
        }

        internal static HumanBodyBones BoneOf(BodyZone zone) => zone switch
        {
            BodyZone.Head => HumanBodyBones.Head,
            BodyZone.LeftArm => HumanBodyBones.LeftLowerArm,
            BodyZone.RightArm => HumanBodyBones.RightLowerArm,
            BodyZone.LeftLeg => HumanBodyBones.LeftLowerLeg,
            BodyZone.RightLeg => HumanBodyBones.RightLowerLeg,
            BodyZone.Groin => HumanBodyBones.Hips,
            _ => HumanBodyBones.Chest,
        };
    }
}

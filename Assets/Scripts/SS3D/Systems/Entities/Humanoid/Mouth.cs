using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>Where a body's mouth is, from its head bone: where the drinking gesture brings the item (<c>ViewerDrinkClip</c>).</summary>
    public static class Mouth
    {
        /// <summary>From the head bone, whose Z is the way the face looks.</summary>
        private static readonly Vector3 FromHead = new(0f, 0.05f, 0.13f);

        public static Vector3 Of(HumanoidRigReferences rig) => At(rig.Head.position, rig.Head.rotation);

        /// <summary>
        /// The mouth of a head at <paramref name="head"/>, turned <paramref name="facing"/>: in front of the face whether they stand,
        /// crawl on their belly or lie any way at all.
        /// </summary>
        public static Vector3 At(Vector3 head, Quaternion facing) => head + (facing * FromHead);
    }
}

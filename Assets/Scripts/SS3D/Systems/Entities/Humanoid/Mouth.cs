using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>Where a body's mouth is, from its head bone: where the drinking gesture brings the item (<c>ViewerDrinkClip</c>).</summary>
    public static class Mouth
    {
        private const float Up = 0.05f;
        private const float Ahead = 0.13f;

        /// <summary>A body whose chest-to-head line is less upright than this lies down, and its root doesn't say which way it faces.</summary>
        private const float Upright = 0.6f;

        public static Vector3 Of(HumanoidRigReferences rig) => At(rig.Head.position, rig.Chest.position, rig.transform);

        /// <summary>The mouth of the body <paramref name="root"/> with its head and chest there. Lying down it is on the side that is up.</summary>
        public static Vector3 At(Vector3 head, Vector3 chest, Transform root)
        {
            Vector3 up = (head - chest).normalized;
            if (up.y > Upright)
            {
                return head + (root.up * Up) + (root.forward * Ahead);
            }

            return head + (up * Up) + (Vector3.ProjectOnPlane(Vector3.up, up).normalized * Ahead);
        }
    }
}

using System;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// One crate style's meshes for one crate size, as <c>SupplyCrateSetup</c> baked them from <c>Crates.fbx</c>.
    /// The lid meshes have their base centre at the origin, so the lid stretches and squashes from where it sits
    /// on the body.
    /// </summary>
    [Serializable]
    public sealed class SupplyCrateLook
    {
        public SupplyCrateStyle Style;

        public Mesh Body;

        public Mesh Lid;

        [Tooltip("The lid with the ID lock topper. Empty for a style that is never locked, or whose lid always carries the lock.")]
        public Mesh SecureLid;

        [Tooltip("Where the lid's base centre sits on the body, in the crate's space.")]
        public Vector3 LidBase;

        [Tooltip("The lid's green and red lock-light material slots (x green, y red); -1 without lights.")]
        public Vector2Int LidLights = new(-1, -1);

        [Tooltip("The secure lid's green and red lock-light material slots (x green, y red).")]
        public Vector2Int SecureLidLights = new(-1, -1);
    }
}

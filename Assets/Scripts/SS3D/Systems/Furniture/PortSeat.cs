using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// How high a canister stands on a connector port, from where its middle is over it: on the plate, up its sloped side as it
    /// is dragged on, or on the floor beside it. The numbers are the artist's meshes' (<c>ConnectorPort</c> in
    /// PipeMachinery.fbx, a canister in Canisters.fbx).
    /// </summary>
    public static class PortSeat
    {
        /// <summary>The plate's top above the floor, m.</summary>
        public const float PlateHeight = 0.172f;

        /// <summary>Half the width of the flat top, m.</summary>
        private const float TopHalf = 0.283f;

        /// <summary>A canister's middle this far off the flat top touches the port's foot, m.</summary>
        private const float FootReach = 0.41f;

        /// <summary>This far off it, its base has reached the flat top (its radius), m.</summary>
        private const float TopReach = 0.3f;

        /// <summary>The height, m, of a canister whose middle is at <paramref name="local"/> relative to the port.</summary>
        public static float Lift(Vector3 local)
        {
            float off = new Vector2(Mathf.Max(0f, Mathf.Abs(local.x) - TopHalf), Mathf.Max(0f, Mathf.Abs(local.z) - TopHalf)).magnitude;
            return PlateHeight * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(FootReach, TopReach, off));
        }
    }
}

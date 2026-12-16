using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// Where approved orders arrive in the first pass (cargo.md §2): a pad in the cargo bay. The ordering console
    /// stands each crate on the nearest free pad (<see cref="SupplyCrateSpawner"/>). No pad on the map: crates
    /// appear in front of the console instead.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CargoPad : MonoBehaviour
    {
        private void OnEnable() => SceneRegistry<CargoPad>.Register(this);

        private void OnDisable() => SceneRegistry<CargoPad>.Unregister(this);

        /// <summary>The pad nearest <paramref name="from"/>, or null when the map has none.</summary>
        public static CargoPad Nearest(Vector3 from)
        {
            CargoPad best = null;
            float bestDistance = float.MaxValue;
            foreach (CargoPad pad in SceneRegistry<CargoPad>.All)
            {
                if (pad == null)
                {
                    continue;
                }

                float distance = (pad.transform.position - from).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = pad;
                }
            }

            return best;
        }
    }
}

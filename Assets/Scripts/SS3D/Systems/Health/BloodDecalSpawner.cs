#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Data;
using SS3D.Data.Generated;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// The blood decal's material, for the wounds on a body (<see cref="WoundVfx"/>), and how a decal is turned onto a
    /// surface. Blood on the floor is the floor liquid's (<see cref="Liquids.FloorLiquidSubSystem.ServerDrip"/>).
    /// </summary>
    public static class BloodDecalSpawner
    {
        private static GameObject FloorDecalPrefab;
        private static Material BloodDecalMaterialTemplate;

        public static Material BloodDecalMaterial
        {
            get
            {
                EnsureAssetsLoaded();
                return BloodDecalMaterialTemplate;
            }
        }

        /// <summary>False without a graphics device (dedicated server): its build strips shaders.</summary>
        public static bool IsSupported
        {
            get
            {
                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                {
                    return false;
                }

                EnsureAssetsLoaded();
                return BloodDecalMaterialTemplate != null;
            }
        }

        /// <summary>
        /// Align projector local +Z into the surface, then spin the splat in the surface plane.
        /// </summary>
        /// <remarks>
        /// URP DecalProjector projects along local +Z (after its internal -90°X remap).
        /// <see cref="Quaternion.LookRotation(Vector3, Vector3)"/>'s second argument is
        /// <b>upwards</b>, not a surface tangent — passing <c>Cross(into, up)</c> rolled wall
        /// projectors 90° so the volume grazed the face and stamped nothing. Floors need a
        /// non-up hint because into-surface is parallel to world up.
        /// </remarks>
        public static Quaternion RotationOntoSurface(Vector3 surfaceNormal, float spinDegrees)
        {
            Vector3 intoSurface = -surfaceNormal.normalized;
            // Projecting vertically: world up is parallel to into-surface — use forward as the up hint.
            // Projecting onto walls: world up keeps the stamp upright on the face.
            Vector3 upwards = Mathf.Abs(Vector3.Dot(intoSurface, Vector3.up)) > 0.99f
                ? Vector3.forward
                : Vector3.up;
            Quaternion align = Quaternion.LookRotation(intoSurface, upwards);
            return align * Quaternion.Euler(0f, 0f, spinDegrees);
        }

        private static Material CreateRandomDecalMaterial()
        {
            BleedingVfxCatalog catalog = BleedingVfxCatalog.Instance;
            if (catalog != null)
            {
                Material instance = catalog.CreateDecalMaterial();
                if (instance != null)
                {
                    return instance;
                }
            }

            return BloodDecalMaterialTemplate != null ? new Material(BloodDecalMaterialTemplate) : null;
        }

        public static Material CreateBodyDecalMaterial()
        {
            EnsureAssetsLoaded();
            return CreateRandomDecalMaterial();
        }

        private static void EnsureAssetsLoaded()
        {
            if (BloodDecalMaterialTemplate != null)
            {
                return;
            }

            BleedingVfxCatalog catalog = BleedingVfxCatalog.Instance;
            if (catalog != null)
            {
                BloodDecalMaterialTemplate = catalog.BloodDecalMaterial;
                FloorDecalPrefab = catalog.FloorDecalPrefab;
            }

            if (FloorDecalPrefab == null)
            {
                FloorDecalPrefab = Assets.Get<GameObject>(AssetDatabases.ParticlesEffects, ParticlesEffects.BloodFloorDecal);
            }

            if (BloodDecalMaterialTemplate == null
                && FloorDecalPrefab != null
                && FloorDecalPrefab.TryGetComponent(out DecalProjector projector))
            {
                BloodDecalMaterialTemplate = projector.material;
            }
        }
    }
}

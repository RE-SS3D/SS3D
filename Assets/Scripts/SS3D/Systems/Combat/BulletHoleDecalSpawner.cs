#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using Coimbra;
using SS3D.Rendering.URP;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Furniture;
using SS3D.Systems.Health;
using SS3D.Systems.Shuttles;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Spawns capped URP bullet-hole decals on non-living ranged impacts (walls/floors/props), with the dent and the hot
    /// glow the firing gun's <see cref="ShotEffects"/> asks for. A hole on something that moves rides it. A hole on an airlock leaf rides the leaf and ends at the
    /// doorway with it (<see cref="DoorwayClip.Attach(DecalProjector)"/>).
    /// </summary>
    public static class BulletHoleDecalSpawner
    {
        private const int MaxActiveDecals = 96;
        private const float MinSize = 0.12f;
        private const float MaxSize = 0.22f;
        private const float FloorVolumeDepth = 0.15f;
        // Walls are thin face skins on a full-cell box collider — keep enough depth that the
        // projector volume still overlaps the mesh if the hit lands slightly off the visual.
        private const float WallVolumeDepth = 0.45f;
        private const float SurfaceOutwardOffset = 0.02f;
        // How far either side of the impact to look for the airlock leaf it landed on.
        private const float LeafProbeDistance = 0.05f;

        private static GameObject FloorDecalPrefab;
        private static Material DecalMaterialTemplate;
        // Each hole with its own material, freed even when the hole went first with what it rode.
        private static readonly List<(GameObject Decal, Material Material)> ActiveDecals = new();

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
                return DecalMaterialTemplate != null;
            }
        }

        /// <summary>The hole of a shot from <paramref name="weapon"/> (null when it is not known here).</summary>
        public static void Spawn(BulletHoleMark mark, RangedWeaponItemExtension weapon)
        {
            if (EnergyWeaponVfx.PreviewStyle is not (null or RangedVisualStyle.Ballistic)
                || !mark.TryPlace(out Vector3 point, out Vector3 normal, out Transform rides))
            {
                return;
            }

            ShotEffects effects = null;
            Vector3 shot = Vector3.zero;
            if (weapon != null)
            {
                effects = weapon.GetComponent<ShotEffects>();
                // The way the tracer is drawn here: from this client's muzzle.
                weapon.GetMuzzleWorldPose(out Vector3 muzzle, out _);
                shot = point - muzzle;
            }

            Spawn(point, normal, effects, shot, rides);
        }

        /// <summary>
        /// <paramref name="effects"/> is the gun's, or null: then the hole is cold and flat. <paramref name="shot"/> is the way
        /// the bullet flew, or zero when not known: then it counts as square on.
        /// <paramref name="rides"/> is the moving object it is on, or null.
        /// </summary>
        public static void Spawn(Vector3 point, Vector3 normal, ShotEffects effects = null, Vector3 shot = default,
            Transform rides = null)
        {
            if (!IsSupported)
            {
                return;
            }

            if (normal.sqrMagnitude < 0.0001f)
            {
                normal = Vector3.up;
            }
            else
            {
                normal.Normalize();
            }

            GameObject instance = CreateDecalInstance();
            if (instance == null)
            {
                return;
            }

            bool vertical = Mathf.Abs(Vector3.Dot(normal, Vector3.up)) < 0.5f;
            // A deep box on a loose tank would paint the floor and walls it passes.
            float depth = vertical && rides == null ? WallVolumeDepth : FloorVolumeDepth;

            // Sit just outside the face; pivot at depth/2 so the box straddles the surface
            // (same convention as floor blood — avoids half-clipped stamps).
            instance.transform.SetPositionAndRotation(
                point + normal * SurfaceOutwardOffset,
                BloodDecalSpawner.RotationOntoSurface(normal, Random.Range(0f, 360f)));

            Transform leaf = rides;
            DoorwayClip door = rides == null ? LeafDoorAt(point, normal, out leaf) : null;
            if (leaf != null)
            {
                instance.transform.SetParent(leaf, true);
            }
            else if (ShuttleGrid.TryGet(GridPoint.At(point).Grid, out ShuttleGrid grid))
            {
                instance.transform.SetParent(grid.transform, true);
            }

            Material material = null;
            bool hasProjector = instance.TryGetComponent(out DecalProjector projector);
            if (hasProjector)
            {
                // Mask first, then a property that calls OnValidate — renderingLayerMask's
                // setter does not refresh DecalEntityManager by itself.
                projector.renderingLayerMask = door != null
                    ? DecalRenderingLayers.DoorwayLeaf
                    : DecalRenderingLayers.WorldFloorProjectorMask;
                material = CreateRandomDecalMaterial();
                projector.material = material;
                float size = Random.Range(MinSize, MaxSize);
                projector.size = new Vector3(size, size, depth);
                projector.pivot = new Vector3(0f, 0f, depth * 0.5f);
                projector.startAngleFade = 180f;
                projector.endAngleFade = 180f;
                projector.fadeFactor = 1f;
                projector.uvScale = new Vector2(Random.Range(0.95f, 1.05f), Random.Range(0.95f, 1.05f));
                projector.drawDistance = 50f;
                if (effects != null)
                {
                    Texture mask = projector.material != null && projector.material.HasProperty("Base_Map")
                        ? projector.material.GetTexture("Base_Map") : null;
                    if (effects.Dent > 0f)
                    {
                        Vector3 way = Vector3.Dot(shot.normalized, -normal) > 0.1f ? shot.normalized : -normal;
                        BulletHoleDent.Attach(projector, mask, size, depth, point, normal, way, effects, rides);
                    }
                    else if (effects.HotHoles)
                    {
                        BulletHoleGlow.Attach(instance.transform, mask, size, depth, effects);
                    }
                }
            }

            if (door != null && hasProjector)
            {
                door.Attach(projector);
            }

            ActiveDecals.Add((instance, material));
            TrimOldDecals();
        }

        /// <summary>
        /// The airlock whose leaf the impact landed on, with the leaf's collider to ride; null off a leaf. With the
        /// shot's own cover layers (<see cref="RangedHitscanResolver"/>) an airlock's only solid colliders are its leaves,
        /// or the bones they hang on: the rest are triggers or stand on other layers.
        /// </summary>
        private static DoorwayClip LeafDoorAt(Vector3 point, Vector3 normal, out Transform leaf)
        {
            leaf = null;
            if (!Physics.Raycast(point + normal * LeafProbeDistance, -normal, out RaycastHit hit, 2f * LeafProbeDistance,
                    LayerMask.GetMask("Default", "Walls"), QueryTriggerInteraction.Ignore))
            {
                return null;
            }

            DoorwayClip door = hit.collider.GetComponentInParent<DoorwayClip>();
            if (door == null || hit.collider.transform == door.transform)
            {
                return null;
            }

            leaf = hit.collider.transform;
            return door;
        }

        private static GameObject CreateDecalInstance()
        {
            EnsureAssetsLoaded();
            if (FloorDecalPrefab != null)
            {
                // Prefab is authored for floors (X=90). Spawn overwrites pose; strip that so
                // wall hits don't briefly register a floor-oriented entity.
                GameObject instance = Object.Instantiate(FloorDecalPrefab);
                instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                return instance;
            }

            var go = new GameObject("BulletHoleDecal");
            DecalProjector projector = go.AddComponent<DecalProjector>();
            projector.material = DecalMaterialTemplate;
            projector.scaleMode = DecalScaleMode.ScaleInvariant;
            projector.size = new Vector3(0.18f, 0.18f, FloorVolumeDepth);
            projector.pivot = new Vector3(0f, 0f, FloorVolumeDepth * 0.5f);
            projector.drawDistance = 50f;
            projector.startAngleFade = 180f;
            projector.endAngleFade = 180f;
            projector.renderingLayerMask = DecalRenderingLayers.WorldFloorProjectorMask;
            return go;
        }

        private static Material CreateRandomDecalMaterial()
        {
            BulletHoleVfxCatalog catalog = BulletHoleVfxCatalog.Instance;
            if (catalog != null)
            {
                Material instance = catalog.CreateDecalMaterial();
                if (instance != null)
                {
                    return instance;
                }
            }

            return DecalMaterialTemplate != null ? new Material(DecalMaterialTemplate) : null;
        }

        private static void EnsureAssetsLoaded()
        {
            if (DecalMaterialTemplate != null)
            {
                return;
            }

            BulletHoleVfxCatalog catalog = BulletHoleVfxCatalog.Instance;
            if (catalog != null)
            {
                DecalMaterialTemplate = catalog.DecalMaterial;
                FloorDecalPrefab = catalog.FloorDecalPrefab;
            }
        }

        /// <summary>Releases this client's surface marks at the round boundary.</summary>
        /// <summary>Removes every hole and returns how many there were.</summary>
        public static int Clear()
        {
            int count = ActiveDecals.Count;
            foreach ((GameObject decal, Material material) in ActiveDecals)
            {
                DestroyDecal(decal, material);
            }

            ActiveDecals.Clear();
            return count;
        }

        private static void TrimOldDecals()
        {
            while (ActiveDecals.Count > MaxActiveDecals)
            {
                (GameObject decal, Material material) = ActiveDecals[0];
                ActiveDecals.RemoveAt(0);
                DestroyDecal(decal, material);
            }
        }

        private static void DestroyDecal(GameObject decal, Material material)
        {
            if (material != null && material != DecalMaterialTemplate)
            {
                Object.Destroy(material);
            }

            if (decal != null)
            {
                decal.Dispose(true);
            }
        }
    }
}

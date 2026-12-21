#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// The solid stand-in an item has in a <see cref="LockerPile"/>: copies of its own colliders where they match what it
    /// looks like, else a box around each mesh it shows, so the item never pokes through a wall or hovers on a collider
    /// nobody sees.
    /// </summary>
    public static class LockerPileShape
    {
        /// <summary>How far the colliders' edges may be from the visible ones, metres.</summary>
        private const float Tolerance = 0.012f;

        private const float Thinnest = 0.01f;

        private static readonly List<Renderer> Renderers = new();

        [RoundScoped]
        private static readonly List<Collider> Solids = new();

        /// <summary>Adds the item's shape under <paramref name="body"/> and returns its bounds, both in the item's own axes at its own size.</summary>
        public static Bounds Build(Item item, Transform body, PhysicsMaterial material)
        {
            Matrix4x4 toItem = Matrix4x4.TRS(item.transform.position, item.transform.rotation, Vector3.one).inverse;
            bool hasLook = TryGetLook(item, toItem, out Bounds look);
            bool hasSolid = TryGetSolid(item, toItem, out Bounds solid);

            if (hasSolid && (!hasLook || Matches(look, solid)))
            {
                foreach (Collider source in Solids)
                {
                    Copy(source, item.transform, body, material);
                }

                if (hasLook)
                {
                    solid.Encapsulate(look);
                }

                return solid;
            }

            if (!hasLook)
            {
                look = new Bounds(Vector3.zero, Vector3.one * 0.1f);
                AddBox(body.gameObject, look, Vector3.one, material);
                return look;
            }

            item.GetComponentsInChildren(false, Renderers);
            foreach (Renderer renderer in Renderers)
            {
                if (Shows(item, renderer, out Bounds mesh))
                {
                    // Along the mesh's own axes: a box along the item's would stand well off a mesh turned inside it.
                    AddBox(AddPart(renderer.transform, item.transform, body), mesh, renderer.transform.lossyScale, material);
                }
            }

            Renderers.Clear();
            return look;
        }

        private static void AddBox(GameObject part, Bounds box, Vector3 scale, PhysicsMaterial material)
        {
            BoxCollider stand = part.AddComponent<BoxCollider>();
            stand.center = box.center;
            stand.size = Vector3.Max(box.size, new Vector3(Thickness(scale.x), Thickness(scale.y), Thickness(scale.z)));
            stand.sharedMaterial = material;
        }

        private static float Thickness(float scale) => Thinnest / Mathf.Max(0.0001f, Mathf.Abs(scale));

        private static GameObject AddPart(Transform source, Transform item, Transform body)
        {
            GameObject part = new("Part");
            Quaternion unturned = Quaternion.Inverse(item.rotation);
            part.transform.SetParent(body, false);
            part.transform.SetLocalPositionAndRotation(unturned * (source.position - item.position), unturned * source.rotation);
            part.transform.localScale = source.lossyScale;
            return part;
        }

        private static bool Matches(Bounds look, Bounds solid) =>
            IsSmall(look.min - solid.min) && IsSmall(look.max - solid.max);

        private static bool IsSmall(Vector3 gap) =>
            Mathf.Abs(gap.x) <= Tolerance && Mathf.Abs(gap.y) <= Tolerance && Mathf.Abs(gap.z) <= Tolerance;

        /// <summary>The bounds of everything the item draws by itself: not its outline, nor what is stored inside it.</summary>
        public static bool TryGetLook(Item item, Matrix4x4 toItem, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            item.GetComponentsInChildren(false, Renderers);
            foreach (Renderer renderer in Renderers)
            {
                if (Shows(item, renderer, out Bounds mesh))
                {
                    Grow(ref bounds, ref any, mesh, toItem * renderer.transform.localToWorldMatrix);
                }
            }

            Renderers.Clear();
            return any;
        }

        /// <summary>Whether the renderer draws a mesh of the item's own, and that mesh's bounds in the renderer's axes.</summary>
        private static bool Shows(Item item, Renderer renderer, out Bounds mesh)
        {
            mesh = default;
            return renderer is not ParticleSystemRenderer && !InteractionOutlineView.IsOutlineRenderer(renderer)
                && renderer.GetComponentInParent<Item>() == item && TryGetMeshBounds(renderer, out mesh);
        }

        private static bool TryGetMeshBounds(Renderer renderer, out Bounds bounds)
        {
            if (renderer is SkinnedMeshRenderer skinned)
            {
                bounds = skinned.localBounds;
                return skinned.sharedMesh != null;
            }

            bounds = default;
            if (!renderer.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
            {
                return false;
            }

            bounds = filter.sharedMesh.bounds;
            return true;
        }

        private static bool TryGetSolid(Item item, Matrix4x4 toItem, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            Solids.Clear();
            foreach (Collider solid in item.NativeColliders)
            {
                // Stored, the item's colliders are all switched off; a folded-away shape is an inactive object.
                if (solid == null || solid.isTrigger || !solid.gameObject.activeInHierarchy)
                {
                    continue;
                }

                if (!TryGetLocalBounds(solid, out Bounds local))
                {
                    Solids.Clear();
                    return false;
                }

                Grow(ref bounds, ref any, local, toItem * solid.transform.localToWorldMatrix);
                Solids.Add(solid);
            }

            return any;
        }

        private static bool TryGetLocalBounds(Collider solid, out Bounds bounds)
        {
            switch (solid)
            {
                case BoxCollider box:
                    bounds = new Bounds(box.center, box.size);
                    return true;
                case SphereCollider sphere:
                    bounds = new Bounds(sphere.center, Vector3.one * (sphere.radius * 2f));
                    return true;
                case CapsuleCollider capsule:
                    Vector3 size = Vector3.one * (capsule.radius * 2f);
                    size[capsule.direction] = Mathf.Max(capsule.height, capsule.radius * 2f);
                    bounds = new Bounds(capsule.center, size);
                    return true;
                case MeshCollider mesh when mesh.convex && mesh.sharedMesh != null:
                    bounds = mesh.sharedMesh.bounds;
                    return true;
                default:
                    bounds = default;
                    return false;
            }
        }

        private static void Grow(ref Bounds bounds, ref bool any, Bounds local, Matrix4x4 matrix)
        {
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = local.center + Vector3.Scale(local.extents,
                    new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                corner = matrix.MultiplyPoint3x4(corner);
                if (any)
                {
                    bounds.Encapsulate(corner);
                }
                else
                {
                    bounds = new Bounds(corner, Vector3.zero);
                    any = true;
                }
            }
        }

        private static void Copy(Collider source, Transform item, Transform body, PhysicsMaterial material)
        {
            GameObject part = AddPart(source.transform, item, body);
            Collider copy;
            switch (source)
            {
                case BoxCollider box:
                    BoxCollider newBox = part.AddComponent<BoxCollider>();
                    newBox.center = box.center;
                    newBox.size = box.size;
                    copy = newBox;
                    break;
                case SphereCollider sphere:
                    SphereCollider newSphere = part.AddComponent<SphereCollider>();
                    newSphere.center = sphere.center;
                    newSphere.radius = sphere.radius;
                    copy = newSphere;
                    break;
                case CapsuleCollider capsule:
                    CapsuleCollider newCapsule = part.AddComponent<CapsuleCollider>();
                    newCapsule.center = capsule.center;
                    newCapsule.radius = capsule.radius;
                    newCapsule.height = capsule.height;
                    newCapsule.direction = capsule.direction;
                    copy = newCapsule;
                    break;
                default:
                    // The same mesh, baked the same way: a build has no readable mesh to bake again.
                    MeshCollider mesh = (MeshCollider)source;
                    MeshCollider newMesh = part.AddComponent<MeshCollider>();
                    newMesh.cookingOptions = mesh.cookingOptions;
                    newMesh.convex = true;
                    newMesh.sharedMesh = mesh.sharedMesh;
                    copy = newMesh;
                    break;
            }

            copy.sharedMaterial = material;
        }

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            Solids.Clear();
            return 0;
        }
    }
}

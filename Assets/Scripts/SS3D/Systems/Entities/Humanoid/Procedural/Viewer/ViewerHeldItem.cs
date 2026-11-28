using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>How a held item is carried: the stance the game puts the body in for it.</summary>
    public enum ViewerItemKind
    {
        Melee,
        Rifle,
        Pistol,
    }

    /// <summary>
    /// An item held in the viewer: the visible part of a real item prefab (transforms, meshes and materials only, so no
    /// networked or gameplay component ever exists), gripped at a hand's item display exactly as the game grips it
    /// (<see cref="ContainerItemDisplay.PlaceAtDisplay"/>: the item's <c>AttachmentPoint</c> on the display, turned by
    /// the display's calibrated <see cref="GripSocket"/> reference).
    /// </summary>
    public static class ViewerHeldItem
    {
        /// <summary>The stance the game uses for <paramref name="prefab"/>: guns by their profile's hold style, anything else melee.</summary>
        public static ViewerItemKind KindOf(GameObject prefab)
        {
            RangedWeaponItemExtension weapon = prefab != null ? prefab.GetComponent<RangedWeaponItemExtension>() : null;
            if (weapon == null)
            {
                return ViewerItemKind.Melee;
            }

            return weapon.Profile.HoldStyle == WeaponHoldStyle.Pistol ? ViewerItemKind.Pistol : ViewerItemKind.Rifle;
        }

        /// <summary>
        /// Builds the copy under <paramref name="display"/> and returns its grip pivot (destroy it to let go).
        /// <paramref name="muzzle"/> is the copy's muzzle for a gun, null otherwise.
        /// </summary>
        public static GameObject Attach(GameObject prefab, Transform display, bool leftHand, out Transform muzzle)
        {
            return Attach(prefab, display, leftHand, out muzzle, out _);
        }

        /// <summary>As <see cref="Attach(GameObject, Transform, bool, out Transform)"/>; <paramref name="itemRoot"/> is the copy of the prefab's root.</summary>
        public static GameObject Attach(GameObject prefab, Transform display, bool leftHand, out Transform muzzle, out Transform itemRoot)
        {
            muzzle = null;
            Item item = prefab.GetComponent<Item>();
            Transform attachment = null;
            if (item != null)
            {
                attachment = leftHand && item.AttachmentPointAlt != null ? item.AttachmentPointAlt : item.AttachmentPoint;
            }

            GameObject pivot = new($"Held {prefab.name}");
            pivot.transform.SetParent(display, false);
            Quaternion reference = display.TryGetComponent(out GripSocket socket) && socket.IsCalibrated
                ? socket.ReferenceRotation
                : Quaternion.identity;
            pivot.transform.localRotation = attachment != null
                ? HeldItemGrip.PivotLocalRotation(reference, attachment.localRotation)
                : Quaternion.identity;

            Transform copy = CopyVisual(prefab.transform, pivot.transform);
            itemRoot = copy;
            copy.localRotation = Quaternion.identity;
            copy.localPosition = attachment != null ? -attachment.localPosition : Vector3.zero;

            RangedWeaponItemExtension weapon = prefab.GetComponent<RangedWeaponItemExtension>();
            if (weapon != null)
            {
                Transform source = weapon.Muzzle;
                muzzle = source != null && source != prefab.transform ? copy.Find(PathFrom(prefab.transform, source)) : null;
                if (muzzle == null)
                {
                    // As RangedWeaponItemExtension.GetMuzzleWorldPose: no muzzle transform means 35 cm along the item's forward.
                    muzzle = new GameObject("Muzzle").transform;
                    muzzle.SetParent(copy, false);
                    muzzle.localPosition = Vector3.forward * 0.35f;
                }
            }

            return pivot;
        }

        /// <summary>
        /// The copy of <paramref name="source"/> (a transform inside <paramref name="prefab"/>, such as a gun's magazine) under
        /// <paramref name="itemRoot"/>, the prefab root's copy that <see cref="Attach(GameObject, Transform, bool, out Transform, out Transform)"/>
        /// returned; null when there is none.
        /// </summary>
        public static Transform FindInCopy(GameObject prefab, Transform source, Transform itemRoot)
        {
            if (prefab == null || source == null || itemRoot == null || source == prefab.transform)
            {
                return null;
            }

            return itemRoot.Find(PathFrom(prefab.transform, source));
        }

        private static Transform CopyVisual(Transform source, Transform parent)
        {
            GameObject copy = new(source.name);
            copy.SetActive(source.gameObject.activeSelf);
            Transform copyTransform = copy.transform;
            copyTransform.SetParent(parent, false);
            copyTransform.localPosition = source.localPosition;
            copyTransform.localRotation = source.localRotation;
            copyTransform.localScale = source.localScale;

            if (source.TryGetComponent(out MeshFilter filter) && source.TryGetComponent(out MeshRenderer renderer))
            {
                copy.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                MeshRenderer copyRenderer = copy.AddComponent<MeshRenderer>();
                copyRenderer.sharedMaterials = renderer.sharedMaterials;
                copyRenderer.enabled = renderer.enabled;
            }

            for (int i = 0; i < source.childCount; i++)
            {
                CopyVisual(source.GetChild(i), copyTransform);
            }

            return copyTransform;
        }

        private static string PathFrom(Transform root, Transform target)
        {
            string path = target.name;
            for (Transform parent = target.parent; parent != null && parent != root; parent = parent.parent)
            {
                path = $"{parent.name}/{path}";
            }

            return path;
        }
    }
}

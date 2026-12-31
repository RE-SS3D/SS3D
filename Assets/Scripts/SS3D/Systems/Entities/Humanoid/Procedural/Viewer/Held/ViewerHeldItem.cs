using System.Collections.Generic;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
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
    /// (<see cref="ContainerItemDisplay.PlaceAtDisplay"/>: the item's <c>AttachmentPoint</c> lands on the display,
    /// position and axes).
    /// </summary>
    public static class ViewerHeldItem
    {
        /// <summary>
        /// The stance the game uses for <paramref name="prefab"/>: anything held as a gun (a gun, or a tool aimed like one) by its
        /// hold style, anything else melee.
        /// </summary>
        public static ViewerItemKind KindOf(GameObject prefab)
        {
            RangedItemExtension weapon = prefab != null ? prefab.GetComponent<RangedItemExtension>() : null;
            if (weapon == null)
            {
                return ViewerItemKind.Melee;
            }

            return weapon.HoldStyle == WeaponHoldStyle.Pistol ? ViewerItemKind.Pistol : ViewerItemKind.Rifle;
        }

        /// <summary>
        /// An item aimed as a gun without being one (the rapid pipe dispenser): the game carries it as any item and holds it as a gun only
        /// while it is aimed, so the viewer shows it carried, and aimed only when asked.
        /// </summary>
        public static bool IsAimedTool(GameObject prefab)
        {
            RangedItemExtension item = prefab != null ? prefab.GetComponent<RangedItemExtension>() : null;
            return item != null && item is not RangedWeaponItemExtension;
        }

        /// <summary>The kind the stances' loadout files the item under: an aimed tool is carried as any item, so with the melee items.</summary>
        public static ViewerItemKind LoadoutKindOf(GameObject prefab) => IsAimedTool(prefab) ? ViewerItemKind.Melee : KindOf(prefab);

        /// <summary>
        /// Where <paramref name="prefab"/> is gripped, as the game measures it (<see cref="ContainerItemDisplay.GripInItem"/>): its
        /// <c>AttachmentPoint</c> in the item root's frame (the left hand's own <c>AttachmentPointAlt</c> when there is one, else the
        /// <c>AttachmentPoint</c> mirrored). An item with no grip point is held by its origin and axes.
        /// </summary>
        public static void GripFor(GameObject prefab, bool leftHand, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            Item item = prefab.GetComponent<Item>();
            Transform attachment = null;
            if (item != null)
            {
                attachment = leftHand && item.AttachmentPointAlt != null ? item.AttachmentPointAlt : item.AttachmentPoint;
            }

            if (attachment != null)
            {
                ContainerItemDisplay.GripInItem(prefab.transform, attachment, leftHand && attachment == item.AttachmentPoint,
                    out position, out rotation);
            }
        }

        /// <summary>
        /// Hangs <paramref name="copy"/> from <paramref name="pivot"/> (a child of the hand's socket) so the grip lands on the
        /// socket, position and axes. Safe to call every frame, so a grip edited live moves the item in the hand.
        /// </summary>
        public static void PlaceByGrip(Transform pivot, Transform copy, Vector3 gripPosition, Quaternion gripRotation)
        {
            pivot.localRotation = Quaternion.Inverse(gripRotation);
            copy.localRotation = Quaternion.identity;
            copy.localPosition = -Vector3.Scale(gripPosition, copy.localScale);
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
            return Attach(prefab, display, leftHand, null, out muzzle, out itemRoot);
        }

        /// <summary>As above, gripped by <paramref name="grip"/> instead of the prefab's own (the throw grip, for an item about to be thrown).</summary>
        public static GameObject Attach(GameObject prefab, Transform display, bool leftHand, ItemGrip? grip, out Transform muzzle, out Transform itemRoot)
        {
            muzzle = null;
            GripFor(prefab, leftHand, out Vector3 gripPosition, out Quaternion gripRotation);
            if (grip.HasValue)
            {
                gripPosition = grip.Value.Position;
                gripRotation = grip.Value.Rotation;
            }

            GameObject pivot = new($"Held {prefab.name}");
            pivot.transform.SetParent(display, false);

            Transform copy = CopyVisual(prefab.transform, pivot.transform);
            itemRoot = copy;
            PlaceByGrip(pivot.transform, copy, gripPosition, gripRotation);

            RangedItemExtension weapon = prefab.GetComponent<RangedItemExtension>();
            if (weapon != null)
            {
                Transform source = weapon.Muzzle;
                muzzle = source != null && source != prefab.transform ? copy.Find(PathFrom(prefab.transform, source)) : null;
                if (muzzle == null)
                {
                    // As RangedItemExtension.GetMuzzleWorldPose: no muzzle transform means 35 cm along the item's forward.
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

        /// <summary>
        /// The copy of an item as it lies about: shown as the game shows one (<see cref="ItemPlacementApplier.ShowCopy"/>: a garment
        /// folded, every part drawn), so it is the shape the check that items lie flat measures. That is done on the prefab's loaded
        /// contents, where no component of the item wakes up.
        /// </summary>
        internal static Transform CopyLying(GameObject prefab, Transform parent)
        {
            GameObject contents = PrefabUtility.LoadPrefabContents(AssetDatabase.GetAssetPath(prefab));
            try
            {
                ItemPlacementApplier.ShowCopy(contents.GetComponent<Item>());
                return CopyVisual(contents.transform, parent);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        internal static Transform CopyVisual(Transform source, Transform parent)
        {
            Dictionary<Transform, Transform> copies = new();
            Transform copy = CopyTree(source, parent, copies);
            foreach (SkinnedMeshRenderer skinned in source.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                CopySkinned(skinned, copies);
            }

            return copy;
        }

        /// <summary>A skinned part (an arm lying about): the same mesh on the copies of its bones. A bone outside what was copied is left out.</summary>
        private static void CopySkinned(SkinnedMeshRenderer source, Dictionary<Transform, Transform> copies)
        {
            Transform[] bones = source.bones;
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i] = CopyOf(bones[i], copies);
            }

            SkinnedMeshRenderer copy = copies[source.transform].gameObject.AddComponent<SkinnedMeshRenderer>();
            copy.sharedMesh = source.sharedMesh;
            copy.sharedMaterials = source.sharedMaterials;
            copy.bones = bones;
            copy.rootBone = CopyOf(source.rootBone, copies);
            copy.localBounds = source.localBounds;
            copy.updateWhenOffscreen = source.updateWhenOffscreen;
            copy.enabled = source.enabled;
            for (int i = 0; source.sharedMesh != null && i < source.sharedMesh.blendShapeCount; i++)
            {
                copy.SetBlendShapeWeight(i, source.GetBlendShapeWeight(i));
            }
        }

        private static Transform CopyOf(Transform source, Dictionary<Transform, Transform> copies) =>
            source != null && copies.TryGetValue(source, out Transform copy) ? copy : null;

        private static Transform CopyTree(Transform source, Transform parent, Dictionary<Transform, Transform> copies)
        {
            GameObject copy = new(source.name);
            copy.SetActive(source.gameObject.activeSelf);
            Transform copyTransform = copy.transform;
            copies[source] = copyTransform;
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
                CopyTree(source.GetChild(i), copyTransform, copies);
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

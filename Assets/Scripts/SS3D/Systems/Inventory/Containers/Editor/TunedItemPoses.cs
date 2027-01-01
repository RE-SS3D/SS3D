#if UNITY_EDITOR
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// The poses tuned by eye on an item prefab (in the animation viewer and the Icon Baker): the right-hand grip, the left-hand grip when it has its
    /// own, the rest pose and the icon rotation. A recipe that rebuilds an existing prefab from its template reads them
    /// first and puts them back on the rebuilt prefab, so a rebuild keeps them; a first build takes the template's.
    /// </summary>
    internal sealed class TunedItemPoses
    {
        private const string RestField = "_restRotation";
        private const string RestsUprightField = "_restsUpright";
        private const string IconField = "_iconRotation";
        private const string OverrideIconField = "_overrideIconRotation";

        private Pose _grip;
        private Pose? _leftGrip;
        private Quaternion _rootRotation;
        private Vector3 _rest;
        private bool _restsUpright;
        private Vector3 _icon;
        private bool _overrideIcon;

        /// <summary>The prefab's poses, or null when there is no prefab at the path yet or it has no grip.</summary>
        public static TunedItemPoses Read(string prefabPath)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Item item = prefab != null ? prefab.GetComponent<Item>() : null;
            if (item == null || item.AttachmentPoint == null)
            {
                return null;
            }

            Transform left = item.AttachmentPointAlt;
            SerializedObject saved = new(item);
            return new TunedItemPoses
            {
                _grip = new Pose(item.AttachmentPoint.localPosition, item.AttachmentPoint.localRotation),
                _leftGrip = left != null && left != item.AttachmentPoint ? new Pose(left.localPosition, left.localRotation) : null,
                _rootRotation = prefab.transform.localRotation,
                _rest = saved.FindProperty(RestField).vector3Value,
                _restsUpright = saved.FindProperty(RestsUprightField).boolValue,
                _icon = saved.FindProperty(IconField).vector3Value,
                _overrideIcon = saved.FindProperty(OverrideIconField).boolValue,
            };
        }

        /// <summary>
        /// Puts the poses back on a rebuilt prefab whose grip is <paramref name="grip"/>. A left-hand grip of its own is
        /// reused if the rebuild kept it, else made again beside the grip where the animation viewer puts one.
        /// </summary>
        public void Apply(GameObject root, Transform grip)
        {
            Item item = root.GetComponent<Item>();
            grip.SetLocalPositionAndRotation(_grip.position, _grip.rotation);
            Transform left = grip;
            if (_leftGrip is Pose leftGrip)
            {
                left = item.AttachmentPointAlt != null && item.AttachmentPointAlt != grip ? item.AttachmentPointAlt : NewLeftGrip(grip);
                left.SetLocalPositionAndRotation(leftGrip.position, leftGrip.rotation);
            }

            root.transform.localRotation = _rootRotation;
            SerializedObject saved = new(item);
            saved.FindProperty("AttachmentPoint").objectReferenceValue = grip;
            saved.FindProperty("AttachmentPointAlt").objectReferenceValue = left;
            saved.FindProperty(RestField).vector3Value = _rest;
            saved.FindProperty(RestsUprightField).boolValue = _restsUpright;
            saved.FindProperty(IconField).vector3Value = _icon;
            saved.FindProperty(OverrideIconField).boolValue = _overrideIcon;
            saved.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Transform NewLeftGrip(Transform grip)
        {
            Transform left = new GameObject("AttachmentPointAlt").transform;
            left.SetParent(grip.parent, false);
            left.SetSiblingIndex(grip.GetSiblingIndex() + 1);
            return left;
        }
    }
}
#endif

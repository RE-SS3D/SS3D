#if UNITY_EDITOR
using System;
using SS3D.Systems.Inventory.Items;
using SS3D.Utils;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// The Item Icon Baker's working copy of the focused item: camera edits (turns, lens, zoom, move, paste) land on an
    /// inactive, hidden clone of the prefab, and the prefab is written once, <see cref="SaveDelay"/> seconds after the
    /// last edit, or at once when the window switches item, bakes or closes. Saving on every click stacked an import,
    /// thumbnail renders and a full-size preview into each one and tripped Unity's busy dialog.
    /// </summary>
    internal sealed class ItemIconDraft : IDisposable
    {
        public const double SaveDelay = 1.0;

        private double _saveAt;

        private ItemIconDraft(string path, Item item)
        {
            Path = path;
            Item = item;
        }

        public string Path { get; }

        /// <summary>The working copy: read its icon state, render it, edit it.</summary>
        public Item Item { get; }

        public bool Dirty { get; private set; }

        public bool SaveDue => Dirty && EditorApplication.timeSinceStartup >= _saveAt;

        /// <summary>A working copy of the Item prefab at <paramref name="path"/>, or null if there is none.</summary>
        public static ItemIconDraft Open(string path)
        {
            Item prefab = path != null ? AssetDatabase.LoadAssetAtPath<Item>(path) : null;
            if (prefab == null)
            {
                return null;
            }

            Item copy = Object.Instantiate(prefab);
            copy.name = prefab.name;
            copy.gameObject.SetActive(false);
            copy.gameObject.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSave;
            return new ItemIconDraft(path, copy);
        }

        /// <summary>The copy changed: save after the next pause.</summary>
        public void Touch()
        {
            Dirty = true;
            _saveAt = EditorApplication.timeSinceStartup + SaveDelay;
        }

        /// <summary>Writes the copy's icon state into the prefab if it changed. False (with the reason) if saving failed.</summary>
        public bool Save(out string error)
        {
            error = null;
            if (!Dirty)
            {
                return true;
            }

            ItemIconPose pose = ItemIconPose.Of(Item);
            if (!ItemPoseEdit.EditPrefab(Path, pose.ApplyTo, out error))
            {
                return false;
            }

            Dirty = false;
            return true;
        }

        public void Dispose()
        {
            if (Item != null)
            {
                Object.DestroyImmediate(Item.gameObject);
            }
        }
    }

    /// <summary>
    /// An item's whole icon camera: its Icon rotation (and whether it overrides the rest pose) and its
    /// <see cref="IconFrame"/>. What COPY takes and PASTE puts on another item; also text, for the system clipboard.
    /// </summary>
    [Serializable]
    public struct ItemIconPose
    {
        private const string ClipboardPrefix = "SS3D.ItemIconPose:";

        public Vector3 IconRotation;
        public bool OverridesRotation;
        public float Zoom;
        public Vector2 Offset;
        public float FieldOfView;
        public string Source;

        public IconFrame Frame => new(Zoom, Offset, FieldOfView);

        public static ItemIconPose Of(Item item)
        {
            IconFrame frame = ItemIconCamera.Framing(item);
            return new ItemIconPose
            {
                IconRotation = new SerializedObject(item).FindProperty("_iconRotation").vector3Value,
                OverridesRotation = item.OverridesIconRotation,
                Zoom = frame.Zoom,
                Offset = frame.Offset,
                FieldOfView = frame.FieldOfView,
                Source = item.name,
            };
        }

        /// <summary>Sets <paramref name="item"/>'s icon rotation, override and framing to this pose's.</summary>
        public void ApplyTo(Item item)
        {
            ItemPoseEdit.Restore(item, new ItemPoseEdit.Snapshot(ItemPose.Icon, IconRotation, OverridesRotation));
            ItemIconCamera.SetFraming(item, Frame);
        }

        public string ToClipboard() => ClipboardPrefix + JsonUtility.ToJson(this);

        /// <summary>A pose from text COPY wrote (this session or an earlier one), or false for any other text.</summary>
        public static bool TryParse(string text, out ItemIconPose pose)
        {
            pose = default;
            if (string.IsNullOrEmpty(text) || !text.StartsWith(ClipboardPrefix, StringComparison.Ordinal))
            {
                return false;
            }

            try
            {
                pose = JsonUtility.FromJson<ItemIconPose>(text.Substring(ClipboardPrefix.Length));
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }
    }
}
#endif

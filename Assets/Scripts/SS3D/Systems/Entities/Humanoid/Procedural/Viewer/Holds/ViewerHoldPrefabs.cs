#if UNITY_EDITOR
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Writes an edited hold into the item prefab, which is where the game reads it from: the right hand's grip into the
    /// item's <c>AttachmentPoint</c>, the left hand's own into its <c>AttachmentPointAlt</c> (or takes the Alt away so the left
    /// hand mirrors the right again), and the hold style into the item's <see cref="ItemHoldStyle"/>. Only what changed is
    /// written, so a save leaves the rest of the prefab alone.
    /// </summary>
    internal static class ViewerHoldPrefabs
    {
        private const string AttachmentPointName = "AttachmentPoint";
        private const string AttachmentPointAltName = "AttachmentPointAlt";

        /// <summary>Saves <paramref name="edit"/> into the prefab at <paramref name="path"/>. Refuses while it is open in Prefab Mode.</summary>
        internal static bool Save(string path, ViewerHoldEdit edit, out string error)
        {
            if (string.IsNullOrEmpty(path))
            {
                error = "This item has no prefab file to save to.";
                return false;
            }

            if (PrefabStageUtility.GetCurrentPrefabStage() is { } stage && stage.assetPath == path)
            {
                error = "The prefab is open in Prefab Mode. Close it first.";
                return false;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            if (root == null)
            {
                error = $"Could not load {path}.";
                return false;
            }

            try
            {
                Item item = root.GetComponent<Item>();
                if (item == null)
                {
                    error = $"{path} has no Item on its root.";
                    return false;
                }

                if (edit.RightDirty)
                {
                    WriteRight(root.transform, item, edit.Right);
                }

                if (edit.LeftDirty)
                {
                    WriteLeft(root.transform, item, edit);
                }

                if (edit.StyleDirty)
                {
                    WriteStyle(root, edit.OwnStyle);
                }

                PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
                error = saved ? null : $"Saving {path} failed.";
                return saved;
            }
            catch (System.Exception exception)
            {
                // Unity refuses to remove a child that comes from a base prefab, and some other edits of a variant.
                error = $"{path}: {exception.Message}";
                return false;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void WriteRight(Transform root, Item item, ItemGrip grip)
        {
            if (item.AttachmentPoint == null)
            {
                item.AttachmentPoint = NewPoint(root, AttachmentPointName);
            }

            SetPose(root, item.AttachmentPoint, grip);
        }

        private static void WriteLeft(Transform root, Item item, ViewerHoldEdit edit)
        {
            Transform alt = item.AttachmentPointAlt;
            bool own = alt != null && alt != item.AttachmentPoint;
            if (!edit.LeftOwn)
            {
                if (own)
                {
                    Object.DestroyImmediate(alt.gameObject);
                }

                item.AttachmentPointAlt = null;
                return;
            }

            if (!own)
            {
                Transform right = item.AttachmentPoint;
                alt = NewPoint(right != null ? right.parent : root, AttachmentPointAltName);
                if (right != null)
                {
                    alt.SetSiblingIndex(right.GetSiblingIndex() + 1);
                }

                item.AttachmentPointAlt = alt;
            }

            SetPose(root, alt, edit.Left);
        }

        private static void WriteStyle(GameObject root, HoldStyle style)
        {
            ItemHoldStyle component = root.GetComponent<ItemHoldStyle>();
            if (component == null)
            {
                if (style == HoldStyle.Auto)
                {
                    return;
                }

                component = root.AddComponent<ItemHoldStyle>();
            }

            component.SetStyle(style);
        }

        private static Transform NewPoint(Transform parent, string name)
        {
            Transform point = new GameObject(name).transform;
            point.SetParent(parent, false);
            return point;
        }

        /// <summary>Puts <paramref name="point"/> at <paramref name="grip"/> in the item root's frame, rounded so the prefab does not fill with float noise.</summary>
        private static void SetPose(Transform root, Transform point, ItemGrip grip)
        {
            point.SetPositionAndRotation(root.TransformPoint(grip.Position), root.rotation * grip.Rotation);
            Vector3 position = point.localPosition;
            point.localPosition = new Vector3(Round(position.x, 100000f), Round(position.y, 100000f), Round(position.z, 100000f));
            Vector3 euler = point.localRotation.eulerAngles;
            point.localRotation = Quaternion.Euler(Round(euler.x, 100f), Round(euler.y, 100f), Round(euler.z, 100f));
        }

        /// <summary>Rounds to 1 / <paramref name="steps"/>, with no negative zero (it would flip in the YAML).</summary>
        private static float Round(float value, float steps)
        {
            float rounded = Mathf.Round(value * steps) / steps;
            return rounded == 0f ? 0f : rounded;
        }
    }
}
#endif

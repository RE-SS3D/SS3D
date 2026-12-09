#if UNITY_EDITOR
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// The hold gizmo an <see cref="Item"/> draws in Prefab mode: the hand as it will meet the item (F out the knuckles, U
    /// toward the thumb, D away). A held item's grip point (<see cref="Item.AttachmentPoint"/>, the left hand's own
    /// <see cref="Item.AttachmentPointAlt"/> when set) lands exactly on the hand's hold bone
    /// (<c>ContainerItemDisplay.PlaceAtDisplay</c>), so moving or turning it moves the item in the hand.
    /// </summary>
    internal static class ItemHoldGizmo
    {
        public static void Draw(Item item)
        {
            if (UnityEditor.EditorApplication.isPlaying || UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage() == null)
            {
                return;
            }

            GameObject marker = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Models/Other/HoldGizmo.fbx");
            Mesh mesh = marker != null ? marker.GetComponent<MeshFilter>().sharedMesh : null;
            if (mesh == null)
            {
                return;
            }

            // F out the knuckles, U toward the thumb, D away: the hold bone has the knuckles along -X (the left's +X)
            // and the thumb along +Z. The marker's own import turn keeps its labels readable.
            Gizmos.color = new Color32(255, 120, 20, 170);
            if (item.AttachmentPoint != null)
            {
                Gizmos.DrawWireMesh(mesh, item.AttachmentPoint.position,
                    item.AttachmentPoint.rotation * Quaternion.AngleAxis(90f, Vector3.forward) * marker.transform.localRotation);
            }

            if (item.AttachmentPointAlt != null && item.AttachmentPointAlt != item.AttachmentPoint)
            {
                Gizmos.DrawWireMesh(mesh, item.AttachmentPointAlt.position,
                    item.AttachmentPointAlt.rotation * Quaternion.AngleAxis(-90f, Vector3.forward) * marker.transform.localRotation);
            }
        }
    }
}
#endif

using SS3D.Core;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Screens;
using SS3D.Systems.Selection;
using SS3D.Systems.Vision;
using UnityEngine;

namespace SS3D.UI.Examine
{
    /// <summary>
    /// What the examine hover is over, for <see cref="ExamineOverlaySubSystem"/>: a character, whose inventory the quick
    /// look and the window read, and whether the field of view hides the point under the cursor.
    /// </summary>
    internal static class ExamineHoverTarget
    {
        /// <summary>The inventory of a character examinable (<see cref="ExamineType.CHARACTER"/>), else null.</summary>
        public static HumanInventory ResolveCharacterInventory(IExaminable examinable)
        {
            if (examinable is not Component component)
            {
                return null;
            }

            ExamineData data = examinable.GetData();
            if (data == null || data.Type != ExamineType.CHARACTER)
            {
                return null;
            }

            return component.TryGetComponent(out HumanInventory inventory) ? inventory : null;
        }

        /// <summary>
        /// Examine sees what the player sees (examine.md §2). Tests the point under the cursor, not
        /// the object's center, so a long wall stays examinable where it shows. The pick pass does
        /// not know about the FOV mask, so it still reports targets under the black.
        /// </summary>
        public static bool IsPointHiddenByVision()
        {
            if (!SubSystems.TryGet(out VisionSubSystem vision)
                || !SubSystems.TryGet(out SelectionSubSystem selection)
                || !selection.TryGetCurrentSelectable(out Selectable selectable))
            {
                return false;
            }

            Camera camera = null;
            if (SubSystems.TryGet(out CameraSubSystem cameras) && cameras.PlayerCamera != null)
            {
                camera = cameras.PlayerCamera.GetComponent<Camera>();
            }

            if (!SelectionTargetUtility.TryResolveInteractionPoint(camera, selectable, out Vector3 point, out _))
            {
                point = selectable.PickWorldCenter;
            }

            return !vision.IsVisible(point);
        }
    }
}

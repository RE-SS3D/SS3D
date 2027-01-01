using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>How an item lies when it is put down: its rotation in the world, and whether it stands up on purpose.</summary>
    internal readonly struct ViewerFloorPose
    {
        internal ViewerFloorPose(Quaternion rotation, bool upright)
        {
            Rotation = rotation;
            Upright = upright;
        }

        /// <summary>The item root's world rotation when it is put down facing yaw 0.</summary>
        internal Quaternion Rotation { get; }

        /// <summary>The item stands on purpose, so the check that items lie flat (<see cref="ItemRestPoseAudit"/>) leaves it alone.</summary>
        internal bool Upright { get; }

        /// <summary>The pose the prefab has.</summary>
        internal static ViewerFloorPose Of(Item item) => new(item.WorldRestRotation, item.RestsUpright);

        internal ViewerFloorPose WithRotation(Quaternion rotation) => new(rotation, Upright);

        internal ViewerFloorPose WithUpright(bool upright) => new(Rotation, upright);

        /// <summary>The same once saved: the prefab keeps the angles to a hundredth of a degree.</summary>
        internal bool Same(ViewerFloorPose other) =>
            Upright == other.Upright && ViewerEulerReadout.Degrees(Rotation, other.Rotation) < ViewerEulerReadout.SameDegrees;

        /// <summary>Writes the pose into an item (a prefab's loaded contents). The root turns with it, so a plain instantiate lies the same way.</summary>
        internal void WriteTo(Item item)
        {
            ItemPoseEdit.SetRest(item, Rotation);
            ItemPoseEdit.SetRestsUpright(item, Upright);
        }
    }

    /// <summary>One item's floor pose at one moment: two of them around an edit are an undo step.</summary>
    internal sealed class ViewerFloorSnapshot : IViewerUndoState<ViewerFloorSnapshot>
    {
        internal ViewerFloorSnapshot(GameObject prefab, ViewerFloorPose pose)
        {
            Prefab = prefab;
            Pose = pose;
        }

        internal GameObject Prefab { get; }

        internal ViewerFloorPose Pose { get; }

        public bool Same(ViewerFloorSnapshot other) => SameSubject(other) && Pose.Same(other.Pose);

        public bool SameSubject(ViewerFloorSnapshot other) => Prefab == other.Prefab;
    }
}

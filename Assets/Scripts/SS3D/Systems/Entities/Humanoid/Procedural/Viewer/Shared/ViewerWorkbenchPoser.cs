using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Runs the workbench mode's pose after the procedural body (order 10) and before the gestures that work on top of
    /// a hold (the point gesture, 26), at the order the game's <c>HumanoidHoldPoses</c> runs (15). Without it the arms
    /// would be posed last and a gesture would never show.
    /// </summary>
    [DefaultExecutionOrder(15)]
    internal sealed class ViewerWorkbenchPoser : MonoBehaviour
    {
        private ViewerWorkbench _bench;

        internal void Bind(ViewerWorkbench bench)
        {
            _bench = bench;
        }

        private void LateUpdate()
        {
            _bench?.Pose();
        }
    }
}

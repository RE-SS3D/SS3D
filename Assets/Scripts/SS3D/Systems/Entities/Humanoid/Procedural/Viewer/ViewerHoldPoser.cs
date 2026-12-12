using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Poses the Item holds mode's arms after the procedural body (order 10) and before the gestures that work on top of
    /// a hold (the point gesture, 26), at the order the game's <c>HumanoidHoldPoses</c> runs (15). Without it the arms
    /// would be posed last and a gesture would never show.
    /// </summary>
    [DefaultExecutionOrder(15)]
    internal sealed class ViewerHoldPoser : MonoBehaviour
    {
        private ViewerHoldSetup _setup;

        internal void Bind(ViewerHoldSetup setup)
        {
            _setup = setup;
        }

        private void LateUpdate()
        {
            _setup?.PoseHolds();
        }
    }
}

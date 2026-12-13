using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Client: a fan on a gas device's body (the freezer's) that turns about its own up axis while the device works, as
    /// SS3D-Art's <c>AtmosFreezerFanSpin</c> does: one turn a second, clockwise seen from above.
    /// <see cref="AtmosPortControllerBase"/> switches it with the device's animator state.
    /// </summary>
    public sealed class AtmosFanSpin : MonoBehaviour
    {
        private const float DegreesPerSecond = 360f;

        public bool Spinning { get; set; }

        private void Update()
        {
            if (Spinning)
                transform.Rotate(0f, DegreesPerSecond * Time.deltaTime, 0f, Space.Self);
        }
    }
}

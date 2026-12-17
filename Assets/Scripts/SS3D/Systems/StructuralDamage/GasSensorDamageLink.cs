using SS3D.Systems.Atmospherics.Pipes;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>A smashed gas sensor reads nothing: tells the <see cref="GasSensorController"/> when its casing breaks or is mended.</summary>
    [RequireComponent(typeof(GasSensorController))]
    [RequireComponent(typeof(BreakableDevice))]
    public sealed class GasSensorDamageLink : MonoBehaviour
    {
        private BreakableDevice _casing;
        private GasSensorController _sensor;

        private void Awake()
        {
            _casing = GetComponent<BreakableDevice>();
            _sensor = GetComponent<GasSensorController>();
            _casing.OnBrokenChanged += HandleBrokenChanged;
        }

        private void OnDestroy()
        {
            if (_casing != null)
                _casing.OnBrokenChanged -= HandleBrokenChanged;
        }

        private void HandleBrokenChanged(bool broken) => _sensor.IsBroken = broken;
    }
}

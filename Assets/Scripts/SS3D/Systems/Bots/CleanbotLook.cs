using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>What everyone sees of a Cleanbot's state: its light while on, its brush turning while it cleans.</summary>
    public sealed class CleanbotLook : MonoBehaviour
    {
        [SerializeField]
        private BotControls _controls;

        [SerializeField]
        private GameObject _onLight;

        [SerializeField]
        private Transform _brush;

        [SerializeField]
        private Vector3 _brushAxis = Vector3.up;

        [SerializeField]
        private float _brushDegreesPerSecond = 720f;

        private void Update()
        {
            if (_controls == null || !_controls.IsSpawned)
            {
                return;
            }

            if (_onLight != null && _onLight.activeSelf != _controls.IsOn)
            {
                _onLight.SetActive(_controls.IsOn);
            }

            if (_brush != null && _controls.IsCleaning)
            {
                _brush.Rotate(_brushAxis, _brushDegreesPerSecond * Time.deltaTime, Space.Self);
            }
        }
    }
}

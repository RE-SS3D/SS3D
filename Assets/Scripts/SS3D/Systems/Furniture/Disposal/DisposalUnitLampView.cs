using SS3D.Systems.Atmospherics.Pipes;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// Client: the three lamps on a disposal unit, for whoever walks past (/tg/'s <c>dispover</c> overlays). The wide one in
    /// the middle blinks amber while the unit pressurizes and shows steady green when it is ready; one beside it lights
    /// while something is inside, the other while the handle is pulled. From a pull on a ready unit until the flush is
    /// done, the middle and handle lamps flash amber together: get in now, or lift the handle. With its panel open or no
    /// power, only the handle lamp shows (/tg/).
    /// </summary>
    [RequireComponent(typeof(DisposalUnit))]
    public sealed class DisposalUnitLampView : MonoBehaviour
    {
        private const float BlinkSeconds = 0.5f;
        private const float FlashSeconds = 0.15f;

        [Tooltip("Where the middle lamp sits, in the unit's space."), SerializeField]
        private Vector3 _lampPosition = new(0f, 1f, 0.3f);

        [Tooltip("From the middle lamp to the ones beside it, m."), SerializeField]
        private float _spacing = 0.13f;

        private DisposalUnit _unit;
        private AtmosRunningGlow _status;
        private AtmosRunningGlow _contents;
        private AtmosRunningGlow _handle;
        private bool _blinking;
        private bool _flashing;

        private void Awake()
        {
            _unit = GetComponent<DisposalUnit>();
            _unit.StateChanged += Refresh;
        }

        private void Start()
        {
            Vector3 size = new(0.11f, 0.025f, 0.07f);
            Vector3 small = new(0.06f, 0.025f, 0.06f);
            _status = AtmosRunningGlow.Create(gameObject, _lampPosition, size);
            _contents = AtmosRunningGlow.Create(gameObject, _lampPosition + (Vector3.left * _spacing), small);
            _handle = AtmosRunningGlow.Create(gameObject, _lampPosition + (Vector3.right * _spacing), small);
            Refresh();
        }

        private void OnDestroy()
        {
            if (_unit != null)
            {
                _unit.StateChanged -= Refresh;
            }
        }

        private void Update()
        {
            if (_flashing)
            {
                bool lit = Mathf.Repeat(Time.time, FlashSeconds * 2f) < FlashSeconds;
                _status?.Show(lit, false);
                _handle?.Show(lit, false);
            }
            else if (_blinking)
            {
                _status?.Show(Mathf.Repeat(Time.time, BlinkSeconds * 2f) < BlinkSeconds, false);
            }
        }

        private void Refresh()
        {
            if (_status == null)
            {
                return;
            }

            if (_unit.PanelOpen || _unit.Unpowered)
            {
                _blinking = false;
                _flashing = false;
                enabled = false;
                _status.Show(false, false);
                _contents.Show(false, false);
                _handle.Show(_unit.HandleDown, false);
                return;
            }

            _blinking = _unit.Charging && !_unit.Full;
            _flashing = _unit.HandleDown && _unit.Full;
            enabled = _blinking || _flashing;
            _contents.Show(_unit.Loaded, true);
            if (_flashing)
            {
                return;
            }

            if (!_blinking)
            {
                _status.Show(_unit.Full, true);
            }

            _handle.Show(_unit.HandleDown, false);
        }
    }
}

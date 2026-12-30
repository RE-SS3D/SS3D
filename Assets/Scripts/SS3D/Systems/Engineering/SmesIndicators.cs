using System.Collections.Generic;
using SS3D.Core.Behaviours;
using SS3D.Systems.Electricity;
using UnityEngine;

namespace SS3D.Systems.Engineering
{
    /// <summary>
    /// The lamps on an SMES (/tg/ <c>smes-op</c>, <c>-oc</c> and <c>-og</c> overlays): output green while it has
    /// power to give and red while it is switched off or empty, input blinking yellow while it charges, and a three-lamp
    /// charge meter on the maintenance panel. With the panel off the lamps are dark and the board behind it shows. A lamp
    /// is one material slot, swapped between shared materials.
    /// </summary>
    [RequireComponent(typeof(SmesBattery), typeof(MaintenancePanel))]
    public sealed class SmesIndicators : MonoBehaviour
    {
        private const float BlinkSeconds = 0.5f;

        private readonly List<Material> _materials = new();

        [SerializeField]
        private MeshRenderer _body;

        [SerializeField]
        private int _outputSlot = 1;

        [SerializeField]
        private int _inputSlot = 2;

        [SerializeField]
        private MeshRenderer _panelRenderer;

        [SerializeField]
        private int _meterGreenSlot = 1;

        [SerializeField]
        private int _meterRedSlot = 2;

        [SerializeField]
        private int _meterYellowSlot = 3;

        [SerializeField]
        [Tooltip("The circuit board behind the panel. Hidden while the panel is on.")]
        private GameObject _board;

        [SerializeField]
        private Material _off;

        [SerializeField]
        private Material _red;

        [SerializeField]
        private Material _yellow;

        [SerializeField]
        private Material _green;

        [SerializeField]
        [Range(0f, 1f)]
        [Tooltip("The red meter lamp blinks below this charge.")]
        private float _lowFraction = 0.2f;

        [SerializeField]
        [Range(0f, 1f)]
        private float _yellowFrom = 0.4f;

        [SerializeField]
        [Range(0f, 1f)]
        private float _greenFrom = 0.8f;

        private SmesBattery _battery;
        private MaintenancePanel _panel;

        private void Awake()
        {
            _battery = GetComponent<SmesBattery>();
            _panel = GetComponent<MaintenancePanel>();
            DedicatedServer.TurnOff(this);
        }

        private void Update()
        {
            bool open = _panel.IsOpen;
            if (_board.activeSelf != open)
            {
                _board.SetActive(open);
            }

            bool blink = Mathf.Repeat(Time.time, BlinkSeconds * 2f) < BlinkSeconds;
            float charge = _battery.MaxCapacityKwh > 0f ? _battery.StoredEnergyKwh / _battery.MaxCapacityKwh : 0f;

            Show(_body, _outputSlot, open ? _off : _battery.IsOutputReady ? _green : _red);
            Show(_body, _inputSlot, !open && _battery.IsCharging && blink ? _yellow : _off);

            Show(_panelRenderer, _meterRedSlot, charge > 0f && (charge >= _lowFraction || blink) ? _red : _off);
            Show(_panelRenderer, _meterYellowSlot, charge >= _yellowFrom ? _yellow : _off);
            Show(_panelRenderer, _meterGreenSlot, charge >= _greenFrom ? _green : _off);
        }

        private void Show(Renderer target, int slot, Material material)
        {
            // GetSharedMaterials into a kept list: no array allocated each frame.
            target.GetSharedMaterials(_materials);
            if (_materials[slot] == material)
            {
                return;
            }

            _materials[slot] = material;
            target.SetSharedMaterials(_materials);
        }
    }
}

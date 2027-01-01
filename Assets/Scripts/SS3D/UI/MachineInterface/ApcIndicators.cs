using System.Collections.Generic;
using SS3D.Systems.Electricity;
using SS3D.Systems.Tile.TileMapCreator;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// What an APC shows on the wall (/tg/ <c>apco3</c>, <c>apco0</c> to <c>apco2</c> and <c>apcox</c> overlays). The screen
    /// plays a green loop with a full cell, blue while it charges and red while it doesn't. Under it, one light a channel,
    /// for equipment, lighting and environment: blue fed on Auto, green switched on, red switched off, yellow cut by a low
    /// cell; dark with the main breaker off or the wiring shorted. Beside it the lock, red locked and green open. A dead APC is dark. Each is one
    /// material slot, swapped between shared materials when the APC says something changed: a station has dozens of them.
    /// </summary>
    [RequireComponent(typeof(ApcController))]
    public sealed class ApcIndicators : MonoBehaviour
    {
        private readonly List<Material> _materials = new();

        [SerializeField]
        private MeshRenderer _body;

        [SerializeField]
        private int _screenSlot = 1;

        [SerializeField]
        private int _lockSlot = 2;

        [SerializeField]
        private int _equipmentSlot = 3;

        [SerializeField]
        private int _lightingSlot = 5;

        [SerializeField]
        private int _environmentSlot = 4;

        [SerializeField]
        private Material _screenCharged;

        [SerializeField]
        private Material _screenCharging;

        [SerializeField]
        private Material _screenNotCharging;

        [SerializeField]
        private Material _off;

        [SerializeField]
        private Material _red;

        [SerializeField]
        private Material _yellow;

        [SerializeField]
        private Material _green;

        [SerializeField]
        private Material _blue;

        private ApcController _apc;

        private void Awake()
        {
            _apc = GetComponent<ApcController>();
            _apc.OnPanelChanged += Draw;
        }

        private void Start() => Draw();

        private void OnDestroy()
        {
            if (_apc != null)
            {
                _apc.OnPanelChanged -= Draw;
            }
        }

        private void Draw()
        {
            // A synced value can still change while its object is being destroyed.
            if (_body == null)
            {
                return;
            }

            // The map editor may have it dimmed: then this changes what it puts back.
            TileLayerVisibilityService.GetMaterials(_body, _materials);
            bool lit = _apc.PanelLit;
            bool changed = Show(_screenSlot, lit ? Screen(_apc.CellState) : _off);
            changed |= Show(_lockSlot, !lit ? _off : _apc.IsUnlocked ? _green : _red);
            changed |= Show(_equipmentSlot, Channel(lit, ApcControlFlags.Equipment));
            changed |= Show(_lightingSlot, Channel(lit, ApcControlFlags.Lighting));
            changed |= Show(_environmentSlot, Channel(lit, ApcControlFlags.Environment));
            if (changed)
            {
                TileLayerVisibilityService.SetMaterials(_body, _materials);
            }
        }

        private Material Screen(ApcBatteryState cell) => cell switch
        {
            ApcBatteryState.Charged => _screenCharged,
            ApcBatteryState.Charging => _screenCharging,
            _ => _screenNotCharging,
        };

        private Material Channel(bool lit, ApcControlFlags channel)
        {
            if (!lit || !_apc.FeedsChannels)
            {
                return _off;
            }

            ApcChannelSetting setting = _apc.SettingOf(channel);
            if (setting == ApcChannelSetting.Off)
            {
                return _red;
            }

            if (_apc.IsCut(channel))
            {
                return _yellow;
            }

            return setting == ApcChannelSetting.Auto ? _blue : _green;
        }

        private bool Show(int slot, Material material)
        {
            if (_materials[slot] == material)
            {
                return false;
            }

            _materials[slot] = material;
            return true;
        }
    }
}

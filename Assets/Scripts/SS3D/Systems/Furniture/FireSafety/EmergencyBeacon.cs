using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Electricity;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture.FireSafety
{
    /// <summary>
    /// The rotating red warning light on the wall (owner, 2026-12-10). It turns while its area's fire alarm rings, or while
    /// dangerous air holds one of the area's firelocks shut. It runs on its own battery, so a blackout doesn't stop it;
    /// a broken one stays dark. While it turns, the area's lights drop to their emergency glow (<see cref="AreaCrisis"/>).
    /// SS14 has this fixture (its <c>EmergencyLight</c>, on blackout or alert level); /tg/ only reddens the room's lights.
    /// </summary>
    public sealed class EmergencyBeacon : NetworkBehaviour
    {
        /// <summary>Atmos ticks between checks (1 s).</summary>
        private const int PollTicks = 5;

        private const float DegreesPerSecond = 220f;

        private static readonly Color LitEmission = new(6f, 0.35f, 0.15f, 1f);

        /// <summary>Turned while it runs, around the axis out of the wall: the dome and the spot lights in it.</summary>
        [SerializeField]
        private Transform _rotor;

        [SerializeField]
        private Light[] _lights;

        [SerializeField]
        private Renderer[] _emissiveRenderers;

        private readonly SyncVar<bool> _running = new();

        private PlacedTileObject _tileObject;
        private IBreakable _casing;
        private EmissiveMaterialSlots _emissiveSlots;
        private int _ticks;

        public bool IsRunning => _running.Value;

        private void Awake()
        {
            TryGetComponent(out _tileObject);
            TryGetComponent(out _casing);
            _running.OnChange += HandleRunningChanged;
            enabled = false;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _ticks = (int)((uint)ObjectId % PollTicks);
            AtmosSubSystem.Channel.Subscribe(ServerTick);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            Show();
        }

        public override void OnStopServer()
        {
            AreaCrisis.Clear(this);
            AtmosSubSystem.Channel.Unsubscribe(ServerTick);
            base.OnStopServer();
        }

        private void OnDestroy()
        {
            AreaCrisis.Clear(this);
            AtmosSubSystem.Channel.Unsubscribe(ServerTick);
        }

        // On only while it runs: a station's beacons hardly ever do.
        private void Update()
        {
            if (_rotor != null)
                _rotor.localRotation = Quaternion.Euler(0f, 0f, Mathf.Repeat(Time.time * DegreesPerSecond, 360f));
        }

        private void ServerTick()
        {
            if (!IsServerInitialized || ++_ticks < PollTicks)
                return;

            _ticks = 0;
            AreaRecord record = null;
            bool running = (_casing == null || !_casing.IsBroken) && ServerAreaInDanger(out record);
            _running.Value = running;
            if (running)
                AreaCrisis.Raise(this, record.Id);
            else
                AreaCrisis.Clear(this);
        }

        private bool ServerAreaInDanger(out AreaRecord record)
        {
            record = null;
            if (_tileObject == null || !SubSystems.TryGet(out AreaSubSystem areas) || !areas.TryGetAreaForDevice(_tileObject, out record))
                return false;

            IReadOnlyList<FireAlarmController> alarms = SceneRegistry<FireAlarmController>.All;
            for (int i = 0; i < alarms.Count; i++)
            {
                if (alarms[i].IsRinging && alarms[i].ServerTryGetArea(out AreaId area) && area == record.Id)
                    return true;
            }

            IReadOnlyList<Firelock> firelocks = SceneRegistry<Firelock>.All;
            for (int i = 0; i < firelocks.Count; i++)
            {
                if (firelocks[i].WantsShut && firelocks[i].Borders(record.Id))
                    return true;
            }

            return false;
        }

        private void HandleRunningChanged(bool previous, bool next, bool asServer)
        {
            enabled = _running.Value;
            Show();
        }

        private void Show()
        {
            if (_lights != null)
            {
                foreach (Light beam in _lights)
                {
                    if (beam != null)
                        beam.enabled = _running.Value;
                }
            }

            _emissiveSlots ??= new EmissiveMaterialSlots();
            if (_emissiveSlots.Count == 0)
                _emissiveSlots.Cache(_emissiveRenderers, AirAlarmController.GlowsWhenPowered);

            _emissiveSlots.ApplyEmissionOverride(_running.Value ? 1f : 0f, _running.Value ? LitEmission : Color.black);
        }
    }
}

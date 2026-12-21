using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// A geiger built into a suit (armor.md §3, /tg/ <c>component/geiger_sound</c>, on the Engineering and Atmospherics
    /// hardsuits): while a body wears or holds the suit, the pulses that reach it click as the handheld
    /// <see cref="GeigerCounter"/>'s do, for everyone in earshot, and stop 5 s after the last. No switch and no readout.
    /// </summary>
    public sealed class SuitGeiger : NetworkBehaviour, IRadiationSensor
    {
        private readonly SyncVar<RadiationDanger> _reading = new();
        private readonly GeigerCounterModel _model = new();

        [SerializeField]
        private AudioSource _clicks;

        [SerializeField]
        [Tooltip("/tg/'s geiger samples, four per reading: low, med, high, ext.")]
        private AudioClip[] _samples = new AudioClip[4 * GeigerCounterModel.SamplesPerLevel];

        private float _nextSample;
        private Item _item;

        /// <summary>The danger the suit is clicking at, or none.</summary>
        public RadiationDanger Reading => _reading.Value;

        public Vector3 SensorPosition => transform.position;

        private Item Item => _item != null ? _item : _item = GetComponent<Item>();

        private bool Carried => Item.Container is { Type: ContainerType.ExoSuit or ContainerType.Hand };

        public override void OnStartServer()
        {
            base.OnStartServer();
            SceneRegistry<IRadiationSensor>.Register(this);
        }

        public override void OnStopServer()
        {
            SceneRegistry<IRadiationSensor>.Unregister(this);
            base.OnStopServer();
        }

        public void ServerSense(RadiationDanger danger)
        {
            if (!Carried)
                return;

            _model.Sense(danger, Time.time);
            Publish();
        }

        private void Update()
        {
            if (IsServerInitialized)
                Publish();

            GeigerCounter.Click(_clicks, _samples, _reading.Value, ref _nextSample);
        }

        private void Publish()
        {
            RadiationDanger reading = Carried ? _model.Reading(Time.time) : RadiationDanger.None;
            if (_reading.Value != reading)
                _reading.Value = reading;
        }
    }
}

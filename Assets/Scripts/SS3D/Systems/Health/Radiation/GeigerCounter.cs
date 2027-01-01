using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Audio;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// The geiger counter (armor.md §8, /tg/ <c>geiger_counter.dm</c>): an item that reads every radiation pulse that
    /// reaches the tile it is on, held or not, as danger 1–4, and clears after 5 s without one. Every peer sees the
    /// reading in its examine text and hears /tg/'s click samples for it, busier as it climbs. It starts off and is
    /// switched like a flashlight (Use in hand, or the radial menu), as /tg/'s <c>attack_self</c> toggles scanning;
    /// switched off it reads nothing and stays silent.
    /// </summary>
    public sealed class GeigerCounter : InteractionTargetNetworkBehaviour, IRadiationSensor, IExamineContentProvider, IToggleable
    {
        /// <summary>Below pickup, as the flashlight's: a click on one lying about picks it up; in hand, Use switches it.</summary>
        private const int TogglePriority = 20;

        private readonly SyncVar<RadiationDanger> _reading = new();
        private readonly SyncVar<bool> _isOn = new();
        private readonly GeigerCounterModel _model = new();

        [SerializeField]
        private AudioSource _clicks;

        [SerializeField]
        [Tooltip("/tg/'s geiger samples, four per reading: low, med, high, ext.")]
        private AudioClip[] _samples = new AudioClip[4 * GeigerCounterModel.SamplesPerLevel];

        private float _nextSample;
        private IInteraction[] _interactions;
        private Item _item;

        public RadiationDanger Reading => _reading.Value;

        public bool IsOn => _isOn.Value;

        public bool GetState() => _isOn.Value;

        public void Toggle()
        {
            if (this.RefuseOnClient()) return;
            _isOn.Value = !_isOn.Value;
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[]
            {
                // The reach check refuses a held item (its colliders are off), so holding it is enough.
                new ToggleInteraction { Priority = TogglePriority, RangeCheck = false, CanInteractCallback = CanSwitch },
            };

        public Vector3 SensorPosition => transform.position;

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
            if (!_isOn.Value)
                return;

            _model.Sense(danger, Time.time);
            Publish();
        }

        private void Update()
        {
            if (IsServerInitialized)
                Publish();

            Click(_clicks, _samples, _reading.Value, ref _nextSample);
        }

        private void Publish()
        {
            RadiationDanger reading = _isOn.Value ? _model.Reading(Time.time) : RadiationDanger.None;
            if (_reading.Value != reading)
                _reading.Value = reading;
        }

        /// <summary>
        /// Plays the reading's clicks through <paramref name="clicks"/>, one random sample of its set once the last has
        /// finished (<paramref name="nextSample"/>); silent without a reading. A suit's geiger clicks the same way.
        /// </summary>
        internal static void Click(AudioSource clicks, AudioClip[] samples, RadiationDanger reading, ref float nextSample)
        {
            int first = GeigerCounterModel.FirstSample(reading);
            if (first < 0 || clicks == null || first + GeigerCounterModel.SamplesPerLevel > samples.Length || Time.time < nextSample)
                return;

            AudioClip sample = samples[first + Random.Range(0, GeigerCounterModel.SamplesPerLevel)];
            if (sample == null)
                return;

            clicks.PlayOneShot(sample, LocalHearing.Factor); // The prefab's own source: nothing else puts the ears on it.
            nextSample = Time.time + sample.length;
        }

        private bool CanSwitch(InteractionEvent interactionEvent) =>
            HeldBy.BodyOf(interactionEvent.Source, Item) || InteractionExtensions.RangeCheck(interactionEvent);

        private Item Item => _item != null ? _item : _item = GetComponent<Item>();

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (!_isOn.Value)
                return;

            sections.Add(new ExamineSection(ReadingLine(_reading.Value)));
        }

        /// <summary>/tg/'s examine lines for each reading.</summary>
        public static string ReadingLine(RadiationDanger danger) => danger switch
        {
            RadiationDanger.Low => ExamineText.Get(ExamineSupermatterKeys.GeigerLow, ExamineSupermatterKeys.GeigerLowFallback),
            RadiationDanger.Medium => ExamineText.Get(ExamineSupermatterKeys.GeigerMedium, ExamineSupermatterKeys.GeigerMediumFallback),
            RadiationDanger.High => ExamineText.Get(ExamineSupermatterKeys.GeigerHigh, ExamineSupermatterKeys.GeigerHighFallback),
            RadiationDanger.Extreme => ExamineText.Get(ExamineSupermatterKeys.GeigerExtreme, ExamineSupermatterKeys.GeigerExtremeFallback),
            _ => ExamineText.Get(ExamineSupermatterKeys.GeigerClear, ExamineSupermatterKeys.GeigerClearFallback),
        };
    }
}

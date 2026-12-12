using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Examine;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// The geiger counter (armor.md §8, /tg/ <c>geiger_counter.dm</c>): an item that reads every radiation pulse that
    /// reaches the tile it is on, held or not, as danger 1–4, and clears after 5 s without one. Every peer sees the
    /// reading in its examine text and hears /tg/'s click samples for it, busier as it climbs.
    /// </summary>
    public sealed class GeigerCounter : NetworkActor, IRadiationSensor, IExamineContentProvider
    {
        private readonly SyncVar<RadiationDanger> _reading = new();
        private readonly GeigerCounterModel _model = new();

        [SerializeField]
        private AudioSource _clicks;

        [SerializeField]
        [Tooltip("/tg/'s geiger samples, four per reading: low, med, high, ext.")]
        private AudioClip[] _samples = new AudioClip[4 * GeigerCounterModel.SamplesPerLevel];

        private float _nextSample;

        public RadiationDanger Reading => _reading.Value;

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
            _model.Sense(danger, Time.time);
            Publish();
        }

        private void Update()
        {
            if (IsServerInitialized)
                Publish();

            Click();
        }

        private void Publish()
        {
            RadiationDanger reading = _model.Reading(Time.time);
            if (_reading.Value != reading)
                _reading.Value = reading;
        }

        private void Click()
        {
            int first = GeigerCounterModel.FirstSample(_reading.Value);
            if (first < 0 || _clicks == null || first + GeigerCounterModel.SamplesPerLevel > _samples.Length || Time.time < _nextSample)
                return;

            AudioClip sample = _samples[first + Random.Range(0, GeigerCounterModel.SamplesPerLevel)];
            if (sample == null)
                return;

            _clicks.PlayOneShot(sample);
            _nextSample = Time.time + sample.length;
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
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

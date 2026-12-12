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
    /// reading in its examine text and hears it click faster as it climbs; the click clip comes with the art step.
    /// </summary>
    public sealed class GeigerCounter : NetworkActor, IRadiationSensor, IExamineContentProvider
    {
        private readonly SyncVar<RadiationDanger> _reading = new();
        private readonly GeigerCounterModel _model = new();

        [SerializeField]
        private AudioSource _clicks;

        [SerializeField]
        private AudioClip _click;

        private float _nextClick;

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
            float rate = GeigerCounterModel.ClicksPerSecond(_reading.Value);
            if (rate <= 0f || _clicks == null || _click == null || Time.time < _nextClick)
                return;

            _clicks.PlayOneShot(_click);
            _nextClick = Time.time + Random.Range(0.5f, 1.5f) / rate;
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

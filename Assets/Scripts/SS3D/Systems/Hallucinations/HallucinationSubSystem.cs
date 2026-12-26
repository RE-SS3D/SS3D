using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities.Events;
using SS3D.Systems.Health;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Hallucinations
{
    /// <summary>
    /// Plays a tripping player what isn't there (chemistry.md §8b): now and then a sound nearby or a line only they read. All of it
    /// happens on their own client, from <see cref="HealthSnapshot.Trip"/>; the server and everyone else know nothing of it.
    /// Bootstrapped by <c>SystemsBootstrap</c>, as the other personal effects are.
    /// </summary>
    public sealed class HallucinationSubSystem : SubSystem, ISessionScoped
    {
        private const float PollSeconds = 0.5f;

        private HumanHealthController _body;
        private float _nextPoll;
        private float _nextAt = float.NaN;

        protected override void OnAwake()
        {
            base.OnAwake();
            SessionScope.Register(this);
            AddHandle(UpdateEvent.AddListener(HandleUpdate));
            AddHandle(LocalPlayerObjectChanged.AddListener(HandlePlayerObjectChanged));
        }

        protected override void OnDestroyed()
        {
            SessionScope.Unregister(this);
            base.OnDestroyed();
        }

        StateScope ISessionScoped.Scope => StateScope.Session;

        ResetExpect ISessionScoped.Expect => ResetExpect.Empty;

        /// <summary>The session ended, and the body with it: a destroyed one reads as null, so one still here is a leak.</summary>
        int ISessionScoped.ResetScopedState()
        {
            int held = _body != null ? 1 : 0;
            _body = null;
            _nextAt = float.NaN;
            _nextPoll = 0f;
            return held;
        }

        /// <summary>One sound that isn't there, from a random side.</summary>
        public static AudioSource PlaySound(FalseSound sound, Vector3 around)
        {
            Vector3 aside = Quaternion.Euler(0f, Random.value * 360f, 0f) * Vector3.forward * sound.Metres;
            return SubSystems.TryGet(out AudioSubSystem audio)
                ? audio.PlayAudioSourceLocal(AudioType.Sfx, sound.Clip, around + aside + Vector3.up, null, false, sound.Volume,
                    sound.Varies ? SoundPitch.Vary() : 1f, maxRange: HallucinationRules.HeardWithin)
                : null;
        }

        private void HandlePlayerObjectChanged(ref EventContext context, in LocalPlayerObjectChanged e)
        {
            _body = e.PlayerHasObject && e.PlayerObject != null ? e.PlayerObject.GetComponent<HumanHealthController>() : null;
            _nextAt = float.NaN;
        }

        private void HandleUpdate(ref EventContext context, in UpdateEvent e)
        {
            float now = Time.time;
            if (_body == null || now < _nextPoll)
            {
                return;
            }

            _nextPoll = now + PollSeconds;
            HealthSnapshot snapshot = _body.Snapshot;
            if (!HallucinationRules.Hallucinates(snapshot))
            {
                _nextAt = float.NaN;
                return;
            }

            if (now >= _nextAt)
            {
                Hallucinate();
            }

            if (float.IsNaN(_nextAt) || now >= _nextAt)
            {
                _nextAt = now + HallucinationRules.Wait(snapshot.Trip, Random.value);
            }
        }

        private void Hallucinate()
        {
            if (Random.value < 0.5f)
            {
                PlaySound(HallucinationRules.Sounds[Random.Range(0, HallucinationRules.Sounds.Length)], _body.transform.position);
            }
            else if (SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.ShowFeeling(HallucinationRules.Lines[Random.Range(0, HallucinationRules.Lines.Length)], _body.NetworkObject);
            }
        }
    }
}

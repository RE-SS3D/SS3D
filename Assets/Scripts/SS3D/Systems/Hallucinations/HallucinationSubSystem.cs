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
    [ProcessScoped("a personal effect built once per process; it lets go of the body when the session ends")]
    public sealed class HallucinationSubSystem : SubSystem
    {
        private const float PollSeconds = 0.5f;

        // Gone with the session or the body: a destroyed one reads as null, and the next body starts the wait afresh.
        private HumanHealthController _body;
        private float _nextPoll;
        private float _nextAt = float.NaN;

        protected override void OnAwake()
        {
            base.OnAwake();
            AddHandle(UpdateEvent.AddListener(HandleUpdate));
            AddHandle(LocalPlayerObjectChanged.AddListener(HandlePlayerObjectChanged));
        }

        /// <summary>One sound that isn't there, from a random side.</summary>
        public static AudioSource PlaySound(FalseSound sound, Vector3 around)
        {
            Vector3 aside = Quaternion.Euler(0f, Random.value * 360f, 0f) * Vector3.forward * sound.Metres;
            return SubSystems.TryGet(out AudioSubSystem audio)
                ? audio.PlayAudioSourceLocal(AudioType.Sfx, sound.Clip, around + aside + Vector3.up, null, false, sound.Volume,
                    maxRange: HallucinationRules.HeardWithin)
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

using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Systems.Entities.Events;
using UnityEngine;

namespace SS3D.Systems.Audio
{
    /// <summary>
    /// Personal, internal audio cues (audio.md §4) — heartbeat, breathing, and future systemic cues
    /// (virology's symptom sound is the same category, per §4). Non-positional, no occlusion, heard
    /// only by whichever local owner is driving it — the diegetic-but-personal exception §1 carves
    /// out from ordinary positional SFX (§3). Self-bootstrapped by <c>SystemsBootstrap</c>
    /// (process-wide DDOL), same pattern as <c>ScreenEffectsSubSystem</c> / <c>AmbienceSubSystem</c>.
    /// Domain mappers (<c>HealthPersonalAudioMapper</c>, <c>StaminaPersonalAudioMapper</c>) push
    /// intensities in; this subsystem only owns playback. Breathing takes the max of stamina and
    /// health contributors so neither overwrites the other.
    /// </summary>
    public sealed class PersonalAudioSubSystem : SubSystem, ISessionScoped
    {
        private const float IntensityLerpPerSecond = 4f;
        private const float AlertCueVolumeScale = 0.8f;
        private const float CalmBreathingVolume = 0.25f;

        /// <summary>Heavy breathing at full intensity. The loop sat on top of every other sound in the 2026-12-06 playtest.</summary>
        private const float HeavyBreathingVolume = 0.6f;

        /// <summary>The ringing at its worst. It is a bare high tone, which carries far more than its level says.</summary>
        private const float RingingVolume = 0.12f;

        private const int RingingSampleRate = 44100;

        /// <summary>Minimum gap between alert cues — a burst of chips appearing together (or in
        /// quick succession) still reads as one restrained "ding," not a machine-gun (audio.md §6).</summary>
        private const float AlertCueCooldownSeconds = 1f;

        private AudioSource _heartbeatSource;
        private AudioSource _breathingSource;
        private AudioSource _calmBreathingSource;
        private AudioSource _alertCueSource;
        private AudioSource _ringingSource;
        private AudioClip _ringingClip;

        private float _heartbeatTarget;
        private string _heartbeatTrack;
        private float _staminaBreathingTarget;
        private float _healthBreathingTarget;
        private float _breathingTarget;
        private bool _onInternals;
        private float _calmBreathingTarget;
        private float _ringingTarget;
        private float _nextAlertCueTime;
        private GameObject _localPlayerObject;
        private BreathingHabituation _heavyBreathingHabituation;
        private BreathingHabituation _calmBreathingHabituation;

        protected override void OnAwake()
        {
            base.OnAwake();

            _heartbeatSource = BuildPersonalSource("HeartbeatSource");
            _breathingSource = BuildPersonalSource("BreathingSource");
            _calmBreathingSource = BuildPersonalSource("CalmBreathingSource");
            _alertCueSource = BuildPersonalSource("AlertCueSource", loop: false);
            _ringingSource = BuildPersonalSource("RingingSource");

            AddHandle(UpdateEvent.AddListener(HandleUpdate));
            AddHandle(LocalPlayerObjectChanged.AddListener(HandleLocalPlayerObjectChanged));
            SessionScope.Register(this);
        }

        protected override void OnDestroyed()
        {
            SessionScope.Unregister(this);
            Destroy(_ringingClip);
            base.OnDestroyed();
        }

        /// <summary>
        /// The domain mappers only push on change, so a body that goes away (despawn, ghosting,
        /// leaving the round) never pushes its last zero. Whoever drives the next body re-pushes
        /// its own intensities, so dropping the old ones here is safe.
        /// </summary>
        private void HandleLocalPlayerObjectChanged(ref EventContext context, in LocalPlayerObjectChanged e)
        {
            GameObject next = e.PlayerHasObject ? e.PlayerObject : null;
            if (next == _localPlayerObject)
            {
                return;
            }

            _localPlayerObject = next;
            ClearTargets();
        }

        StateScope ISessionScoped.Scope => StateScope.Session;

        ResetExpect ISessionScoped.Expect => ResetExpect.Clears;

        /// <summary>
        /// The session ended (<see cref="SessionScope"/>). This subsystem lives across scenes, so cut every
        /// loop dead there rather than letting it fade (or never fade) under the launcher.
        /// </summary>
        int ISessionScoped.ResetScopedState()
        {
            int found = _localPlayerObject != null ? 1 : 0;
            _localPlayerObject = null;
            SilenceAll();

            return found;
        }

        /// <summary>Zeroes every loop target; the sources fade out and stop on their own.</summary>
        public void ClearTargets()
        {
            _heartbeatTarget = 0f;
            _staminaBreathingTarget = 0f;
            _healthBreathingTarget = 0f;
            _breathingTarget = 0f;
            _onInternals = false;
            _calmBreathingTarget = 0f;
            _ringingTarget = 0f;
        }

        /// <summary>Zeroes every loop target and stops every source immediately.</summary>
        public void SilenceAll()
        {
            ClearTargets();
            AudioSource[] sources = { _heartbeatSource, _breathingSource, _calmBreathingSource, _alertCueSource, _ringingSource };
            foreach (AudioSource source in sources)
            {
                if (source == null)
                {
                    continue;
                }

                source.Stop();
                if (source.loop)
                {
                    source.volume = 0f;
                }
            }
        }

        private AudioSource BuildPersonalSource(string name, bool loop = true)
        {
            GameObject host = new(name);
            host.transform.SetParent(Transform, false);

            AudioSource source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f; // Non-positional, no occlusion — audio.md §4.
            source.volume = loop ? 0f : 1f; // One-shot cue source keeps a fixed base volume.
            source.outputAudioMixerGroup = MainAudioMixer.FindGroup(MainAudioMixer.PersonalGroup);
            return source;
        }

        /// <summary>
        /// Sets the target heartbeat intensity (0 silent .. 1 full volume) and its tempo: /tg/'s slow beat, or its fast
        /// one when <paramref name="fast"/>. Each clip loops; intensity only scales volume.
        /// </summary>
        public void SetHeartbeatIntensity(float intensity, bool fast = false)
        {
            _heartbeatTarget = Mathf.Clamp01(intensity);
            string track = fast ? AudioTrackIds.HeartbeatFast : AudioTrackIds.HeartbeatSlow;
            if (_heartbeatTrack != track && _heartbeatSource.isPlaying)
            {
                _heartbeatSource.Stop();
            }

            _heartbeatTrack = track;
            EnsurePlayingIfAudible(_heartbeatSource, track, _heartbeatTarget);
        }

        /// <summary>
        /// Stamina-driven breathing contribution (0 silent/resting .. 1 fully exhausted).
        /// Combined with health via max — see <see cref="SetHealthBreathingIntensity"/>.
        /// </summary>
        public void SetStaminaBreathingIntensity(float intensity)
        {
            _staminaBreathingTarget = Mathf.Clamp01(intensity);
            RefreshBreathingTarget();
        }

        /// <summary>
        /// Health-driven labored breathing (oxy debt / critical). Combined with stamina via max.
        /// </summary>
        public void SetHealthBreathingIntensity(float intensity)
        {
            _healthBreathingTarget = Mathf.Clamp01(intensity);
            RefreshBreathingTarget();
        }

        /// <summary>
        /// Clears health breathing on ownership loss without touching stamina contribution.
        /// </summary>
        public void ClearHealthBreathing()
        {
            SetHealthBreathingIntensity(0f);
        }

        /// <summary>
        /// Internals have no loop of their own: the valve sound plays once when they open
        /// (<c>EvaGearController</c>). Breathing from a tank silences the calm vacuum breathing,
        /// while labored breathing still plays.
        /// </summary>
        public void SetOnInternals(bool onInternals)
        {
            _onInternals = onInternals;
        }

        /// <summary>
        /// Calm breathing where no air carries anything else (audio.md §2, "Outside the station").
        /// Heavy breathing takes over from it as stamina or health drive that one up. Internals silence it.
        /// </summary>
        public void SetCalmBreathingIntensity(float intensity)
        {
            _calmBreathingTarget = Mathf.Clamp01(intensity);
            EnsurePlayingIfAudible(_calmBreathingSource, AudioTrackIds.Breathing, _calmBreathingTarget);
        }

        /// <summary>Ringing ears after a bang (audio.md §4), 0 for none to 1.</summary>
        public void SetRinging(float level)
        {
            _ringingTarget = Mathf.Clamp01(level);
            if (_ringingTarget <= 0f || _ringingSource.isPlaying)
            {
                return;
            }

            if (_ringingClip == null)
            {
                _ringingClip = BuildRingingClip();
            }

            _ringingSource.clip = _ringingClip;
            _ringingSource.Play();
        }

        /// <summary>
        /// No sound in the repo rings, so this is made here: three high tones close together, which beat slowly against each
        /// other. A second holds a whole number of each, so the loop has no seam.
        /// </summary>
        private static AudioClip BuildRingingClip()
        {
            float[] samples = new float[RingingSampleRate];
            for (int i = 0; i < samples.Length; i++)
            {
                float turn = 2f * Mathf.PI * i / RingingSampleRate;
                samples[i] = (0.5f * Mathf.Sin(3200f * turn)) + (0.3f * Mathf.Sin(3203f * turn)) + (0.15f * Mathf.Sin(4100f * turn));
            }

            AudioClip clip = AudioClip.Create("Ringing", samples.Length, 1, RingingSampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void RefreshBreathingTarget()
        {
            _breathingTarget = Mathf.Max(_staminaBreathingTarget, _healthBreathingTarget);
            EnsurePlayingIfAudible(_breathingSource, AudioTrackIds.HeavyBreathing, _breathingTarget);
        }

        /// <summary>
        /// One-shot cue for a newly-appearing alert-stack chip or PDA notification (audio.md §6) —
        /// not a loop, cooldown-debounced so a burst of chips reads as one restrained "ding."
        /// </summary>
        public void PlayAlertCue()
        {
            if (Time.time < _nextAlertCueTime)
            {
                return;
            }

            if (!Assets.TryGet(AssetDatabases.Sounds, AudioTrackIds.AlertCue, out AudioClip clip))
            {
                return;
            }

            _nextAlertCueTime = Time.time + AlertCueCooldownSeconds;
            _alertCueSource.PlayOneShot(clip, AlertCueVolumeScale);
        }

        /// <summary>
        /// The "bwoink" for an admin's message to you (comms.md §7): never debounced with the alert cue, since it
        /// must not be missed.
        /// </summary>
        public void PlayAdminMessageCue()
        {
            if (Assets.TryGet(AssetDatabases.Sounds, AudioTrackIds.AdminMessageCue, out AudioClip clip))
            {
                _alertCueSource.PlayOneShot(clip);
            }
        }

        /// <summary>A one-shot that only this player hears, such as the click of a computer's mouse.</summary>
        public void PlayCue(string trackId, float volume)
        {
            if (Assets.TryGet(AssetDatabases.Sounds, trackId, out AudioClip clip))
            {
                _alertCueSource.PlayOneShot(clip, volume);
            }
        }

        private static void EnsurePlayingIfAudible(AudioSource source, string trackId, float targetIntensity)
        {
            if (targetIntensity <= 0f || source.isPlaying)
            {
                return;
            }

            if (Assets.TryGet(AssetDatabases.Sounds, trackId, out AudioClip clip))
            {
                source.clip = clip;
                source.time = 0f;
                source.Play();
            }
        }

        private void HandleUpdate(ref EventContext context, in UpdateEvent updateEvent)
        {
            float step = IntensityLerpPerSecond * Time.deltaTime;

            _heartbeatSource.volume = Mathf.MoveTowards(_heartbeatSource.volume, _heartbeatTarget, step);
            float heavyTarget = HeavyBreathingVolume * _breathingTarget
                * _heavyBreathingHabituation.Step(_breathingTarget, Time.deltaTime);
            _breathingSource.volume = Mathf.MoveTowards(_breathingSource.volume, heavyTarget, step);

            float calmIntensity = _onInternals ? 0f : Mathf.Max(_calmBreathingTarget - _breathingTarget, 0f);
            float calmTarget = CalmBreathingVolume * calmIntensity * _calmBreathingHabituation.Step(calmIntensity, Time.deltaTime);
            _calmBreathingSource.volume = Mathf.MoveTowards(_calmBreathingSource.volume, calmTarget, step);
            _ringingSource.volume = Mathf.MoveTowards(_ringingSource.volume, RingingVolume * _ringingTarget, step);

            StopIfSilent(_heartbeatSource, _heartbeatTarget);
            StopIfSilent(_breathingSource, _breathingTarget);
            StopIfSilent(_calmBreathingSource, _calmBreathingTarget);
            StopIfSilent(_ringingSource, _ringingTarget);
        }

        private static void StopIfSilent(AudioSource source, float target)
        {
            if (target <= 0f && source.volume <= 0f && source.isPlaying)
            {
                source.Stop();
            }
        }
    }
}

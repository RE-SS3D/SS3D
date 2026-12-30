#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Core;
using SS3D.Systems.Audio;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Server-side positional body sounds for one <see cref="HumanHealthController"/> (audio.md §3): flesh hits, the pain
    /// scream, the gasp/choke on entering Critical or vacuum, and the slow groans while Downed and gasps while Critical
    /// (health.md §7). Played through <see cref="AudioSubSystem"/>, which fans out to observers.
    /// </summary>
    public sealed class HealthVocalAudio
    {
        /// <summary>Downed groans and Critical gasps repeat at a random interval in this range.</summary>
        public const float AmbientVocalMinSeconds = 6f;
        public const float AmbientVocalMaxSeconds = 12f;

        /// <summary>Someone being choked gasps this often.</summary>
        private const float ChokedMinSeconds = 2.5f;
        private const float ChokedMaxSeconds = 4.5f;

        /// <summary>Stand-in groan: the gasp clip pitched down until real groan clips are sourced.</summary>
        public const float GroanPitch = 0.72f;

        /// <summary>A Critical body's repeated gasps sit a little lower than the first one.</summary>
        private const float WeakGaspPitch = 0.95f;

        private const float BodyFallVolume = 0.6f;
        private const float HelpUpVolume = 0.5f;

        private static HumanHealthController HitSoundBody;
        private static int HitSoundFrame = -1;

        private HealthState _previousState = HealthState.Healthy;
        private bool _previousVacuum;
        private bool _previousChoked;
        private float _nextScreamTime;
        private float _nextAmbientVocalTime;

        /// <summary>Which ambient vocal a body in this state makes, if any.</summary>
        public static AmbientVocal AmbientVocalFor(HealthSnapshot snapshot)
        {
            if (!snapshot.IsConscious || snapshot.IsCardiacArrest)
            {
                return AmbientVocal.None;
            }

            return snapshot.State switch
            {
                HealthState.Downed => AmbientVocal.Groan,
                HealthState.Critical => AmbientVocal.Gasp,
                _ => AmbientVocal.None,
            };
        }

        /// <summary>
        /// Server: the attacker has already played this hit's own sound (a punch, a blade, a baton), so the body's next
        /// hit this frame plays only its blood, not the generic flesh hit too.
        /// </summary>
        public static void NoteHitSoundPlayed(HumanHealthController body)
        {
            HitSoundBody = body;
            HitSoundFrame = Time.frameCount;
        }

        public void PlayHitImpact(HumanHealthController body, float intensity)
        {
            AudioSubSystem audio = SubSystems.GetOrNull<AudioSubSystem>();
            if (audio == null)
            {
                return;
            }

            Vector3 position = body.transform.position;
            float pitch = SoundPitch.Vary();
            if (HitSoundBody != body || HitSoundFrame != Time.frameCount)
            {
                string[] flesh = Combat.CombatAudioTrackIds.FleshHit;
                string clip = flesh[Random.Range(0, flesh.Length)];
                audio.PlayAudioSource(AudioType.Sfx, clip, position, null, false, 0.75f, pitch);
            }

            HitSoundBody = null;

            string bloodId = intensity >= 0.65f ? HealthAudioTrackIds.Splat : HealthAudioTrackIds.Blood1;
            audio.PlayAudioSource(AudioType.Sfx, bloodId, position, null, false, 0.55f + (0.35f * intensity), pitch);
        }

        /// <summary>A hard hit makes a conscious, animated body scream; the cooldown keeps it from repeating.</summary>
        public void TryPainScream(Vector3 position, float brute, bool mayVocalize)
        {
            if (!mayVocalize || brute < HealthConstants.ScreamMinBrute || Time.time < _nextScreamTime)
            {
                return;
            }

            _nextScreamTime = Time.time + HealthConstants.ScreamCooldownSeconds;
            // A scream also resets the ambient timer, so a groan doesn't follow straight after.
            _nextAmbientVocalTime = Time.time + AmbientVocalMinSeconds;
            string[] screams = HealthAudioTrackIds.MaleScreams;
            Play(position, screams[Random.Range(0, screams.Length)], 0.85f, SoundPitch.VaryVoice());
        }

        /// <summary>Server: a body hitting the floor, as /tg/'s <c>bodyfall</c> plays when one falls over.</summary>
        public void PlayBodyFall(Vector3 position)
        {
            string[] falls = HealthAudioTrackIds.BodyFall;
            Play(position, falls[Random.Range(0, falls.Length)], BodyFallVolume, SoundPitch.Vary());
        }

        /// <summary>Server: someone pulling a body to its feet, /tg/'s <c>thudswoosh</c> from <c>help_shake_act</c>.</summary>
        public static void PlayHelpUp(Vector3 position) => Play(position, HealthAudioTrackIds.HelpUp, HelpUpVolume, 1f);

        /// <summary>Called on every published snapshot: the gasp/choke edges into Critical and vacuum.</summary>
        public void OnSnapshot(Vector3 position, HealthSnapshot snapshot)
        {
            bool vacuum = snapshot.Environment.IsVacuum && !snapshot.Environment.OnInternals;
            bool enteredCritical = snapshot.State == HealthState.Critical
                && _previousState != HealthState.Critical
                && snapshot.IsConscious
                && !snapshot.IsCardiacArrest;
            bool enteredVacuum = vacuum && !_previousVacuum;

            if (enteredVacuum)
            {
                string[] choke = HealthAudioTrackIds.Choke;
                Play(position, choke[Random.Range(0, choke.Length)], 0.8f, SoundPitch.VaryVoice());
            }
            else if (enteredCritical)
            {
                Play(position, HealthAudioTrackIds.MaleGasp, 0.8f, SoundPitch.VaryVoice());
            }

            if (snapshot.State != _previousState)
            {
                _nextAmbientVocalTime = Time.time + Random.Range(AmbientVocalMinSeconds * 0.5f, AmbientVocalMinSeconds);
            }

            _previousState = snapshot.State;
            _previousVacuum = vacuum;
        }

        /// <summary>1 Hz: a Downed body groans and a Critical one gasps on a slow random timer, and a choked one at once and often.</summary>
        public void Tick(Vector3 position, HealthSnapshot snapshot, bool choked = false)
        {
            if (choked && !_previousChoked)
            {
                _nextAmbientVocalTime = Time.time;
            }

            _previousChoked = choked;
            AmbientVocal vocal = choked ? AmbientVocal.Gasp : AmbientVocalFor(snapshot);
            if (vocal == AmbientVocal.None || Time.time < _nextAmbientVocalTime)
            {
                return;
            }

            _nextAmbientVocalTime = Time.time + (choked
                ? Random.Range(ChokedMinSeconds, ChokedMaxSeconds)
                : Random.Range(AmbientVocalMinSeconds, AmbientVocalMaxSeconds));
            if (vocal == AmbientVocal.Groan)
            {
                Play(position, HealthAudioTrackIds.MaleGasp, 0.55f, GroanPitch * SoundPitch.VaryVoice());
            }
            else
            {
                string[] choke = HealthAudioTrackIds.Choke;
                Play(position, choke[Random.Range(0, choke.Length)], 0.6f, WeakGaspPitch * SoundPitch.VaryVoice());
            }
        }

        private static void Play(Vector3 position, string clipId, float volume, float pitch)
        {
            SubSystems.GetOrNull<AudioSubSystem>()?.PlayAudioSource(AudioType.Sfx, clipId, position, null, false, volume, pitch);
        }

        public enum AmbientVocal
        {
            None,
            Groan,
            Gasp,
        }
    }
}

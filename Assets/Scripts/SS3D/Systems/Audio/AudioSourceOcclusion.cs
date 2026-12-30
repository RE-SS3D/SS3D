#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Attributes;
using SS3D.Utils;
using UnityEngine;

namespace SS3D.Systems.Audio
{
    /// <summary>
    /// Client-local occlusion for a pooled positional <see cref="AudioSource"/> — audio.md §3,
    /// the seventh consumer of the shared <see cref="LineOfSight"/> raycast (a wall blocks a
    /// sound exactly the same way it already blocks a shot, a subtitle bubble, or a wireless
    /// scan). Runs entirely client-side: occlusion depends on the local listener's position, so
    /// it cannot be baked into the server's play RPC. Sound needs air (audio.md §3), so the same
    /// component also thins every source by the air where the listener stands, and by how well their ears work
    /// (<see cref="LocalHearing"/>).
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class AudioSourceOcclusion : MonoBehaviour
    {
        // Must not call LayerMask.GetMask from a field initializer / static ctor — Unity forbids
        // NameToLayer during MonoBehaviour construction (same pitfall as VisionSubSystem).
        private static LayerMask _occlusionMask;
        private static bool OcclusionMaskReady;

        private const float SampleInterval = 0.15f;
        private const float LerpSpeed = 6f;

        /// <summary>
        /// Occlusion rays are sampled at this height above the listener/source, not at the feet.
        /// <c>ListenerPosition</c> parks the <see cref="AudioListener"/> on the body root (y≈0), and
        /// plenums/airlock tiles put Default-layer box colliders whose tops sit on that same plane —
        /// a feet-height ray therefore false-positives on the floor for almost every non-zero-length
        /// cast and leaves every pooled SFX permanently muffled (0.5× + 800Hz).
        /// </summary>
        private const float OcclusionSampleHeight = 1.2f;

        private static Transform Listener;

        /// <summary>With no listener in the scene (a dedicated server, a menu), search again only this often.</summary>
        private const float ListenerSearchIntervalSeconds = 0.5f;

        private static float NextListenerSearch;

        [SessionReset(StateScope.Session, ResetExpect.Clears, Reason = "the cached listener is on the session's camera; it is found again on next use")]
        private static int ResetListenerCache()
        {
            int found = Listener != null ? 1 : 0;
            Listener = null;
            NextListenerSearch = 0f;
            return found;
        }

        /// <summary>How well the listener's air carries sound, 0..1. Driven by <see cref="AmbienceSubSystem"/>.</summary>
        public static float ListenerAir { get; set; } = 1f;

        /// <summary>
        /// Takes the air's muffle but not a wall's. A jukebox reads as permanently muddled under the
        /// occlusion lowpass, because furniture counts as a hit.
        /// </summary>
        public bool IgnoresWalls { get; set; }

        private AudioSource _source;
        private AudioLowPassFilter _lowPass;
        private float _baseVolume = 1f;
        private float _heldAir;
        private bool _throughWallsThisClip;
        private float _cutoffCurrent = AudioOcclusionState.ClearCutoffHz;
        private float _volumeScaleCurrent = 1f;
        private float _nextSampleTime;
        private bool _isOccluded;

        private static LayerMask OcclusionMask
        {
            get
            {
                if (!OcclusionMaskReady)
                {
                    _occlusionMask = LayerMask.GetMask("Default");
                    OcclusionMaskReady = true;
                }

                return _occlusionMask;
            }
        }

        /// <summary>Where this client hears from, which is not always where its camera is.</summary>
        [System.Diagnostics.CodeAnalysis.SuppressMessage("SS3D", "SS3D0003:Don't search the scene for objects", Justification = "AudioListener is a Unity type no SS3D code can register (TECH_DEBT 1.12).")]
        public static bool TryGetListenerPosition(out Vector3 position)
        {
            if (Listener == null)
            {
                // A scene scan per sound per frame is what this cache is for; a missing listener is cached too.
                float now = Time.unscaledTime;
                if (now < NextListenerSearch)
                {
                    position = default;
                    return false;
                }

                AudioListener listener = FindAnyObjectByType<AudioListener>();
                if (listener == null)
                {
                    NextListenerSearch = now + ListenerSearchIntervalSeconds;
                    position = default;
                    return false;
                }

                Listener = listener.transform;
            }

            position = Listener.position;
            return true;
        }

        private void Awake()
        {
            CacheComponents();
        }

        /// <summary>Also called from play, because a presenter can start a sound where Awake never ran.</summary>
        private void CacheComponents()
        {
            if (_source != null)
            {
                return;
            }

            _source = GetComponent<AudioSource>();
            _lowPass = GetComponent<AudioLowPassFilter>();
            if (_lowPass == null)
            {
                _lowPass = gameObject.AddComponent<AudioLowPassFilter>();
            }

            _lowPass.cutoffFrequency = AudioOcclusionState.ClearCutoffHz;
            _ = OcclusionMask; // Resolve once Awake is legal, not during AddComponent type init.
        }

        /// <summary>
        /// Called by <see cref="AudioSubSystem"/> right before <see cref="AudioSource.Play"/> so a
        /// reused pooled source doesn't inherit the previous clip's muffle state.
        /// </summary>
        public void PrepareForPlayback(float volume)
        {
            CacheComponents();
            _baseVolume = volume;
            _heldAir = 0f;
            _throughWallsThisClip = false;
            _isOccluded = false;
            _cutoffCurrent = AudioOcclusionState.ClearCutoffHz;
            _volumeScaleCurrent = 1f;
            _nextSampleTime = 0f;
            _lowPass.cutoffFrequency = AudioOcclusionState.ClearCutoffHz;
            _source.volume = volume * HearingNow();
            _lowPass.enabled = false;
        }

        /// <summary>
        /// <see cref="PrepareForPlayback"/> for a short clip such as a footstep: takes a wall's muffle at once instead of
        /// easing into it, or the clip would be heard clear through the wall for most of its length.
        /// </summary>
        public void PrepareSettled(float volume)
        {
            PrepareForPlayback(volume);
            if (!TryGetListenerPosition(out Vector3 listenerPosition))
            {
                return;
            }

            float distance = Vector3.Distance(listenerPosition, transform.position);
            _isOccluded = SampleOccluded(listenerPosition, distance);
            _nextSampleTime = Time.time + SampleInterval;
            _cutoffCurrent = _isOccluded ? AudioOcclusionState.OccludedCutoffHz : AudioOcclusionState.ClearCutoffHz;
            _volumeScaleCurrent = _isOccluded ? AudioOcclusionState.OccludedVolumeScale : 1f;
            ApplyHearing(distance);
        }

        /// <summary>
        /// Keeps the listener's air as it is now for the rest of this clip, so the air leaving later doesn't muffle it.
        /// For a blast: its boom reaches the listener before the breach it made empties the room. Cleared on the next play.
        /// </summary>
        public void HoldStartAir()
        {
            _heldAir = ListenerAir;
        }

        /// <summary>
        /// Lets this clip through walls, for the rest of it: a distant blast is felt through the hull, and /tg/ plays its
        /// far and echo sounds unmuffled. It still needs air. Cleared on the next play.
        /// </summary>
        public void HearThroughWalls()
        {
            _throughWallsThisClip = true;
            _isOccluded = false;
            _cutoffCurrent = AudioOcclusionState.ClearCutoffHz;
            _volumeScaleCurrent = 1f;
        }

        /// <summary>Changes the unoccluded volume of a source that is already playing, as in a fade.</summary>
        public void SetBaseVolume(float volume)
        {
            _baseVolume = volume;
        }

        /// <summary>The air this clip is heard through: the listener's, or what <see cref="HoldStartAir"/> kept if more.</summary>
        public float Air => Mathf.Max(ListenerAir, _heldAir);

        private float HearingNow()
        {
            return LocalHearing.Factor * (TryGetListenerPosition(out Vector3 listenerPosition)
                ? AudioAirState.Hearing(Air, Vector3.Distance(listenerPosition, transform.position))
                : Air);
        }

        private void Update()
        {
            if (!_source.isPlaying)
            {
                return;
            }

            if (!TryGetListenerPosition(out Vector3 listenerPosition))
            {
                return;
            }

            // Unity's own rolloff already silences sources past maxDistance — skip the raycast
            // and filter update entirely rather than sampling occlusion for inaudible sources.
            float distance = Vector3.Distance(listenerPosition, transform.position);
            if (distance > _source.maxDistance)
            {
                return;
            }

            if (Time.time >= _nextSampleTime)
            {
                _nextSampleTime = Time.time + SampleInterval;
                _isOccluded = SampleOccluded(listenerPosition, distance);
            }

            float lerpFactor = Time.deltaTime * LerpSpeed;
            _cutoffCurrent = AudioOcclusionState.LerpCutoffHz(_cutoffCurrent, _isOccluded, lerpFactor);
            _volumeScaleCurrent = AudioOcclusionState.LerpVolumeScale(_volumeScaleCurrent, _isOccluded, lerpFactor);
            ApplyHearing(distance);
        }

        private bool SampleOccluded(Vector3 listenerPosition, float distance)
        {
            // Own footsteps / point-blank sources: never occlude (ray length ~0 also false-hits
            // nearby Default colliders on the body/tile).
            if (IgnoresWalls || _throughWallsThisClip || distance < 1.5f)
            {
                return false;
            }

            // Planar sample at chest height — walls still intersect; floors/plenums do not.
            Vector3 origin = listenerPosition;
            origin.y += OcclusionSampleHeight;
            Vector3 end = transform.position;
            end.y = origin.y;

            // Into what sounds: an airlock's own leaves and its trigger volume muffled it from beyond point-blank.
            return !LineOfSight.HasLineOfSightInto(origin, end, OcclusionMask);
        }

        /// <summary>Sets the filter and volume from the eased wall muffle, the air between listener and source, and the listener's ears.</summary>
        private void ApplyHearing(float distance)
        {
            float hearing = AudioAirState.Hearing(Air, distance) * LocalHearing.Factor;
            float cutoff = Mathf.Min(_cutoffCurrent, AudioAirState.CutoffHz(hearing));

            // Disable the filter when fully clear — a 22kHz lowpass still colors some clips.
            bool filterNeeded = _isOccluded || cutoff < AudioOcclusionState.ClearCutoffHz - 500f;
            _lowPass.enabled = filterNeeded;
            if (filterNeeded)
            {
                _lowPass.cutoffFrequency = cutoff;
            }

            _source.volume = _baseVolume * _volumeScaleCurrent * hearing;
        }
    }
}

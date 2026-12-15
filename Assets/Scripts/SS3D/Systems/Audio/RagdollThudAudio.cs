using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Audio
{
    /// <summary>
    /// Client-local soft thuds while a body lies ragdolled: a bone that was dropping fast and stops on the floor plays a quiet
    /// /tg/ <c>bodyfall</c>, louder and lower the harder it landed. Only the server simulates the ragdoll, so no peer gets
    /// collisions for it; every peer that renders reads the bones' motion instead (the server its physics, clients the pose
    /// stream) and sends nothing. The knockdown's own fall sound is the server's (<see cref="HealthVocalAudio.PlayBodyFall"/>);
    /// this is the limbs settling after it, capped to a few per fall. <see cref="FootstepAudio"/> adds it; does nothing on a
    /// dedicated server.
    /// </summary>
    public sealed class RagdollThudAudio : MonoBehaviour
    {
        /// <summary>A bone must have been dropping at least this fast (m/s) for its stop to thud.</summary>
        private const float MinImpactSpeed = 1.5f;
        /// <summary>At this landing speed (m/s) and above, the thud is at its loudest and lowest.</summary>
        private const float HardImpactSpeed = 5f;
        /// <summary>It stopped when its downward speed fell below this share of the speed it was dropping at.</summary>
        private const float StopFraction = 0.35f;
        /// <summary>How fast (m/s per second) a bone's remembered drop speed fades, so only a sudden stop counts.</summary>
        private const float PeakDecay = 12f;
        /// <summary>A bone moving further than this in one frame was teleported, not dropped.</summary>
        private const float MaxFrameStep = 0.75f;

        /// <summary>A stop counts only with the floor this close below the bone's centre (m).</summary>
        private const float FloorProbeDistance = 0.4f;
        private const float FloorProbeLift = 0.05f;

        private const float MinVolume = 0.12f;
        private const float MaxVolume = 0.4f;
        private const float SoftPitch = 1.05f;
        private const float HardPitch = 0.88f;
        private const float MinDistance = 1f;
        private const float MaxDistance = 10f;
        private const float CullDistance = MaxDistance + 3f;

        /// <summary>One thud per body this often at most (s).</summary>
        private const float ThudInterval = 0.15f;
        /// <summary>Thuds per fall; the count refills once the body has been quiet this long (s).</summary>
        private const int MaxThudsPerFall = 4;
        private const float QuietRefillSeconds = 1.5f;

        private readonly RaycastHit[] _floorHits = new RaycastHit[4];

        private Ragdoll _ragdoll;
        private Transform[] _parts;
        private float[] _lastY;
        private float[] _peakDrop;
        private bool _tracking;

        private AudioSource _source;
        private AudioSourceOcclusion _occlusion;
        private string _lastClip;
        private float _nextThudTime;
        private float _lastThudTime = float.NegativeInfinity;
        private int _thudsLeft;

        private void Awake()
        {
#if UNITY_SERVER
            enabled = false;
#endif
        }

        private void LateUpdate()
        {
            if (_ragdoll == null && !TryGetComponent(out _ragdoll))
            {
                return;
            }

            if (!_ragdoll.IsRagdollPhase && !_ragdoll.IsKnockedDown)
            {
                _tracking = false;
                return;
            }

            if (_parts == null)
            {
                CacheParts();
            }

            if (!_tracking)
            {
                BeginTracking();
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            if (Time.time - _lastThudTime > QuietRefillSeconds)
            {
                _thudsLeft = MaxThudsPerFall;
            }

            int landed = -1;
            float landedSpeed = 0f;
            for (int i = 0; i < _parts.Length; i++)
            {
                Transform part = _parts[i];
                if (part == null)
                {
                    continue;
                }

                float y = part.position.y;
                float step = y - _lastY[i];
                _lastY[i] = y;
                if (Mathf.Abs(step) > MaxFrameStep)
                {
                    _peakDrop[i] = 0f;
                    continue;
                }

                float drop = -step / dt;
                float peak = _peakDrop[i];
                if (peak >= MinImpactSpeed && drop < peak * StopFraction)
                {
                    _peakDrop[i] = 0f;
                    if (peak > landedSpeed)
                    {
                        landed = i;
                        landedSpeed = peak;
                    }

                    continue;
                }

                _peakDrop[i] = Mathf.Max(drop, peak - (PeakDecay * dt));
            }

            if (landed >= 0 && _thudsLeft > 0 && Time.time >= _nextThudTime && IsOnFloor(_parts[landed].position))
            {
                Thud(_parts[landed].position, landedSpeed);
            }
        }

        private void CacheParts()
        {
            RagdollPart[] parts = GetComponentsInChildren<RagdollPart>(true);
            _parts = new Transform[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                _parts[i] = parts[i].transform;
            }

            _lastY = new float[parts.Length];
            _peakDrop = new float[parts.Length];
        }

        /// <summary>A new fall: remember where every bone starts and give it its full count of thuds.</summary>
        private void BeginTracking()
        {
            for (int i = 0; i < _parts.Length; i++)
            {
                _lastY[i] = _parts[i] != null ? _parts[i].position.y : 0f;
                _peakDrop[i] = 0f;
            }

            _thudsLeft = MaxThudsPerFall;
            _tracking = true;
        }

        /// <summary>Whether something other than this body lies just under <paramref name="point"/>: a bone stopped in the air made no thud.</summary>
        private bool IsOnFloor(Vector3 point)
        {
            int count = Physics.RaycastNonAlloc(point + (Vector3.up * FloorProbeLift), Vector3.down, _floorHits,
                FloorProbeDistance + FloorProbeLift, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider hit = _floorHits[i].collider;
                if (hit != null && !hit.transform.IsChildOf(transform))
                {
                    return true;
                }
            }

            return false;
        }

        private void Thud(Vector3 point, float speed)
        {
            _nextThudTime = Time.time + ThudInterval;
            _lastThudTime = Time.time;
            _thudsLeft--;

            if (AudioSourceOcclusion.TryGetListenerPosition(out Vector3 listener) && Vector3.Distance(listener, point) > CullDistance)
            {
                return;
            }

            if (!TryPickClip(out AudioClip clip))
            {
                return;
            }

            if (_source == null)
            {
                CreateVoice();
            }

            float hardness = Mathf.InverseLerp(MinImpactSpeed, HardImpactSpeed, speed);
            _source.transform.position = point;
            _source.clip = clip;
            _source.pitch = Mathf.Lerp(SoftPitch, HardPitch, hardness) * Random.Range(0.96f, 1.04f);
            _occlusion.PrepareSettled(Mathf.Lerp(MinVolume, MaxVolume, hardness));
            _source.Play();
        }

        /// <summary>A random body-fall clip, never the one just played.</summary>
        private bool TryPickClip(out AudioClip clip)
        {
            string[] clips = HealthAudioTrackIds.BodyFall;
            int pick = Random.Range(0, clips.Length);
            if (clips.Length > 1 && clips[pick] == _lastClip)
            {
                pick = (pick + 1 + Random.Range(0, clips.Length - 1)) % clips.Length;
            }

            _lastClip = clips[pick];
            return Assets.TryGet(AssetDatabases.Sounds, _lastClip, out clip) && clip != null;
        }

        private void CreateVoice()
        {
            GameObject host = new("RagdollThud");
            host.transform.SetParent(transform, false);
            _source = host.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = false;
            _source.spatialBlend = 1f;
            _source.minDistance = MinDistance;
            _source.maxDistance = MaxDistance;
            _source.rolloffMode = AudioRolloffMode.Logarithmic;
            _source.dopplerLevel = 0f;
            _source.outputAudioMixerGroup = MainAudioMixer.FindGroup(MainAudioMixer.SfxGroup);
            _occlusion = host.AddComponent<AudioSourceOcclusion>();
        }
    }
}

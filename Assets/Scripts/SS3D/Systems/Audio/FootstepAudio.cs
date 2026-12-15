using System.Linq;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Logging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Audio
{
    /// <summary>
    /// Client-local footfalls (audio.md §3): one sound each time a foot lands, chosen by the floor under it and what the feet
    /// wear (<see cref="FootstepSounds"/>), played where it landed and occluded like any positional sound. The procedural
    /// body's gait says when a foot lands (<see cref="ProceduralHumanoidAnimator.FootLanded"/>) on every peer, so this sends
    /// nothing. A foot landing on a gib squishes as well (<see cref="GibAudio"/>), and in liquid splashes
    /// (<see cref="Underfoot"/>). A body with no procedural animator steps on
    /// a timer from its speed. On <c>Human.prefab</c> through
    /// <c>FootstepContentSetup.WireHuman</c>; does nothing on a dedicated server.
    /// </summary>
    public sealed class FootstepAudio : MonoBehaviour
    {
        /// <summary>A /tg/ step at full volume (plating, wood); quieter floors scale it down.</summary>
        private const float BaseVolume = 0.5f;
        private const float MinDistance = 1f;
        private const float MaxDistance = 12f;
        /// <summary>Past this far from the listener (beyond any step's reach) a step is not resolved at all.</summary>
        private const float CullDistance = MaxDistance + 3f;

        // No gait: a step every so often while the body moves faster than this (m/s, from its motion).
        private const float FallbackMoveThreshold = 0.35f;
        private const float FallbackWalkSpeed = 1.5f;
        private const float FallbackRunSpeed = 4f;
        private const float FallbackWalkCadence = 1.7f;
        private const float FallbackRunCadence = 2.8f;

        private Ragdoll _ragdoll;
        private HumanoidBodyStateMachine _bodyState;
        private HumanInventory _inventory;
        private EvaGearController _evaGear;
        private ProceduralGameBody _gameBody;
        private ProceduralHumanoidAnimator _procedural;
        private Voice _left;
        private Voice _right;
        /// <summary>The squish of a step on a gib, over the footfall; made the first time this body takes one.</summary>
        private Voice _squish;
        /// <summary>The splash of a step in liquid (<see cref="Underfoot"/>), over the footfall.</summary>
        private Voice _splash;
        private string _lastClip;
        private bool _loggedMissingClip;

        private Vector3 _lastPosition;
        private bool _hasLastPosition;
        private float _fallbackStepIn;
        private float _fallbackSide = 1f;

        /// <summary>
        /// The sound a foot makes in what lies where it landed, over its footfall, for systems Audio doesn't know of: floor
        /// liquid sets it (FloorLiquidAudio). Asked each step a listener is near enough to hear.
        /// </summary>
        public static System.Func<Vector3, UnderfootSound> Underfoot { get; set; }

        /// <summary>What <see cref="Underfoot"/> plays: none when <see cref="Id"/> is null. One that is deep plays over a gib's squish too.</summary>
        public readonly struct UnderfootSound
        {
            public readonly string Id;
            public readonly float Volume;
            public readonly float Pitch;
            public readonly bool IsDeep;

            public UnderfootSound(string id, float volume, float pitch, bool isDeep)
            {
                Id = id;
                Volume = volume;
                Pitch = pitch;
                IsDeep = isDeep;
            }
        }

        /// <summary>One foot's source, so a step never cuts off the other foot's.</summary>
        private sealed class Voice
        {
            public AudioSource Source;
            public AudioSourceOcclusion Occlusion;
        }

        private void Awake()
        {
#if UNITY_SERVER
            enabled = false;
            return;
#else
            _ragdoll = GetComponent<Ragdoll>();
            _bodyState = GetComponent<HumanoidBodyStateMachine>();
            _inventory = GetComponent<HumanInventory>();
            _evaGear = GetComponent<EvaGearController>();
            _gameBody = GetComponent<ProceduralGameBody>();
            _left = CreateVoice("FootstepLeft");
            _right = CreateVoice("FootstepRight");
            if (!TryGetComponent(out RagdollThudAudio _))
            {
                gameObject.AddComponent<RagdollThudAudio>();
            }
#endif
        }

        private Voice CreateVoice(string voiceName)
        {
            GameObject host = new(voiceName);
            host.transform.SetParent(transform, false);
            AudioSource source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 1f;
            source.minDistance = MinDistance;
            source.maxDistance = MaxDistance;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.dopplerLevel = 0f;
            source.outputAudioMixerGroup = MainAudioMixer.FindGroup(MainAudioMixer.SfxGroup);
            return new Voice { Source = source, Occlusion = host.AddComponent<AudioSourceOcclusion>() };
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void Update()
        {
            FollowGait();
            if (_procedural == null)
            {
                StepWithoutGait();
            }
        }

        /// <summary>Listens to the procedural body's footfalls while it runs; it can come, go or be turned off at any time.</summary>
        private void FollowGait()
        {
            if (_gameBody == null)
            {
                _gameBody = GetComponent<ProceduralGameBody>();
            }

            ProceduralHumanoidAnimator current = _gameBody != null && _gameBody.isActiveAndEnabled ? _gameBody.Procedural : null;
            if (current != null && !current.isActiveAndEnabled)
            {
                current = null;
            }

            if (current == _procedural)
            {
                return;
            }

            Unsubscribe();
            _procedural = current;
            if (_procedural != null)
            {
                _procedural.FootLanded += HandleFootLanded;
            }
        }

        private void Unsubscribe()
        {
            if (_procedural != null)
            {
                _procedural.FootLanded -= HandleFootLanded;
                _procedural = null;
            }
        }

        /// <summary>
        /// A stride or a stumble sounds; a step on the spot (turning, settling the feet) does not, as turning in SS13 is
        /// silent and only moving makes a footstep.
        /// </summary>
        private void HandleFootLanded(FootState foot)
        {
            if ((foot.IsGaitStep || foot.LandedStumble) && CanStep())
            {
                PlayStep(foot.PlantPoint, foot.Side);
            }
        }

        private bool CanStep()
        {
            bool down = _ragdoll != null && (_ragdoll.IsKnockedDown || _ragdoll.IsDowned);
            return _bodyState == null ? !down : IsOnItsFeet(down, _bodyState.Snapshot);
        }

        /// <summary>Whether the body walks on its own feet: not on the floor, seated, crawling, dragged or floating.</summary>
        public static bool IsOnItsFeet(bool down, BodyAnimationSnapshot body)
        {
            return !down && !body.IsFloating && !body.IsSeated && !body.IsCrawling && !body.IsBeingDragged;
        }

        private void PlayStep(Vector3 point, float side)
        {
            if (AudioSourceOcclusion.TryGetListenerPosition(out Vector3 listener) && Vector3.Distance(listener, point) > CullDistance)
            {
                return;
            }

            FootstepSound sound = FootstepSounds.For(SurfaceUnder(point), Footwear());
            if (!TryPickClip(sound.Clips, out AudioClip clip))
            {
                return;
            }

            Play(side < 0f ? _left : _right, clip, point, BaseVolume * sound.Volume, MaxDistance + sound.ExtraRange);

            bool squished = false;
            if (GibAudio.IsUnderfoot(point) && Assets.TryGet(AssetDatabases.Sounds, GibAudio.Step, out AudioClip squish) && squish != null)
            {
                _squish ??= CreateVoice("FootstepSquish");
                _squish.Source.pitch = Random.Range(0.9f, 1.1f);
                Play(_squish, squish, point, GibAudio.StepVolume, MaxDistance);
                squished = true;
            }

            UnderfootSound under = Underfoot != null ? Underfoot(point) : default;
            if (under.Id != null && (!squished || under.IsDeep) && Assets.TryGet(AssetDatabases.Sounds, under.Id, out AudioClip wet) && wet != null)
            {
                _splash ??= CreateVoice("FootstepSplash");
                _splash.Source.pitch = under.Pitch;
                Play(_splash, wet, point, under.Volume, MaxDistance);
            }
        }

        private static void Play(Voice voice, AudioClip clip, Vector3 point, float volume, float range)
        {
            voice.Source.transform.position = point;
            voice.Source.clip = clip;
            voice.Source.maxDistance = range;
            voice.Occlusion.PrepareSettled(volume);
            voice.Source.Play();
        }

        /// <summary>A random clip from the set, never the one just played.</summary>
        private bool TryPickClip(string[] clips, out AudioClip clip)
        {
            clip = null;
            if (clips == null || clips.Length == 0)
            {
                return false;
            }

            int pick = Random.Range(0, clips.Length);
            if (clips.Length > 1 && clips[pick] == _lastClip)
            {
                pick = (pick + 1 + Random.Range(0, clips.Length - 1)) % clips.Length;
            }

            string id = clips[pick];
            if (!Assets.TryGet(AssetDatabases.Sounds, id, out clip) || clip == null)
            {
                if (!_loggedMissingClip)
                {
                    _loggedMissingClip = true;
                    Log.Warning(this, "Footstep clip '{id}' missing from the Sounds database: run SS3D → Entities → Run All Human Prefab Recipes.",
                        Logs.Generic, id);
                }

                return false;
            }

            _lastClip = id;
            return true;
        }

        /// <summary>The floor under <paramref name="point"/>: the turf, else the plenum (bare plating), else a plain floor.</summary>
        private static FootstepSurface SurfaceUnder(Vector3 point)
        {
            TileSubSystem tiles = SubSystems.GetOrNull<TileSubSystem>();
            if (tiles == null || tiles.CurrentMap == null || tiles.QueryService == null)
            {
                return FootstepSurface.Floor;
            }

            ITileQueryService query = tiles.QueryService;
            TileCoord coord = query.WorldToTile(point, tiles.CurrentMap.MapId);
            if (TrySurface(query, coord, TileLayer.Turf, out FootstepSurface surface)
                || TrySurface(query, coord, TileLayer.Plenum, out surface))
            {
                return surface;
            }

            return FootstepSurface.Floor;
        }

        private static bool TrySurface(ITileQueryService query, TileCoord coord, TileLayer layer, out FootstepSurface surface)
        {
            surface = FootstepSurface.Floor;
            if (!query.TryGetOccupant(coord, layer, Direction.North, out ITileOccupant occupant)
                || occupant is not PlacedTileObject placed || placed.tileObjectSO == null)
            {
                return false;
            }

            surface = placed.tileObjectSO.footstepSurface;
            return true;
        }

        /// <summary>/tg/'s rule: feet covered by shoes or a sealed suit step shod; magboots that hold step heavy.</summary>
        private FootwearKind Footwear()
        {
            if (_evaGear != null && _evaGear.MagbootsAnchored)
            {
                return FootwearKind.Magboots;
            }

            bool covered = Wears(ContainerType.ShoeLeft) || Wears(ContainerType.ShoeRight)
                || (_evaGear != null && _evaGear.WearsSealedSuit);
            return covered ? FootwearKind.Shod : FootwearKind.Barefoot;
        }

        private bool Wears(ContainerType type)
        {
            return _inventory != null
                && _inventory.TryGetTypeContainer(type, 0, out AttachedContainer container)
                && container != null
                && container.Items.Any();
        }

        /// <summary>A body with no procedural gait: a step at a walking or running cadence while it moves.</summary>
        private void StepWithoutGait()
        {
            Vector3 position = transform.position;
            float dt = Time.deltaTime;
            float speed = _hasLastPosition && dt > 0f ? (position - _lastPosition).magnitude / dt : 0f;
            _lastPosition = position;
            _hasLastPosition = true;
            if (speed < FallbackMoveThreshold)
            {
                _fallbackStepIn = 0f;
                return;
            }

            _fallbackStepIn -= dt;
            if (_fallbackStepIn > 0f)
            {
                return;
            }

            float cadence = Mathf.Lerp(FallbackWalkCadence, FallbackRunCadence, Mathf.InverseLerp(FallbackWalkSpeed, FallbackRunSpeed, speed));
            _fallbackStepIn = 1f / cadence;
            _fallbackSide = -_fallbackSide;
            if (CanStep())
            {
                PlayStep(position, _fallbackSide);
            }
        }
    }
}

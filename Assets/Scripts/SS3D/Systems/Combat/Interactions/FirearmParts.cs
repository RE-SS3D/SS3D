using SS3D.Rendering.URP;
using UnityEngine;

namespace SS3D.Systems.Combat.Interactions
{
    /// <summary>
    /// The moving parts of a pistol's mesh: the slide kicks back with each shot and stays back when the magazine runs dry, and a
    /// reload takes the magazine out of the grip, drops it (<see cref="MagazineDrop"/>), brings a new one and racks the slide.
    /// Presentation only, on every peer: it reads the rounds this peer sees (<see cref="RangedWeaponItemExtension.DisplayedRounds"/>,
    /// replicated for guns someone else holds) and whether the gun is reloading. A peer that does not track the reload (the gun is in
    /// another player's hands) is told it started (<see cref="PlayReload"/>), and one that missed that sees the short version when the
    /// count refills. The body's free hand takes the magazine out and pulls the slide back to this timeline (<c>PistolReloadHand</c>),
    /// and holds the parts at the points given here. Rifles keep their magazine for the reload clip (<c>ReloadMagazineHandoff</c>),
    /// which a left hand carries. The prefab names the parts: <c>mesh_slider</c> and the weapon's
    /// <see cref="RangedWeaponItemExtension.Magazine"/> (<c>root_magazine</c>, a pivot with the magazine mesh under it).
    /// </summary>
    [RequireComponent(typeof(RangedWeaponItemExtension))]
    public sealed class FirearmParts : MonoBehaviour
    {
        [Header("Slide")]
        [Tooltip("The slide's transform, a child of the weapon. At rest it sits where the model puts it; null leaves the slide alone.")]
        [SerializeField] private Transform _slide;
        [Tooltip("Where the slide is fully back, from where it rests (weapon space). Locked open when the last round is fired.")]
        [SerializeField] private Vector3 _slideTravel = new(0f, 0f, -0.094f);
        [Tooltip("How far back a shot kicks the slide, as a share of the travel.")]
        [Range(0.1f, 1f)] [SerializeField] private float _kickShare = 0.6f;

        [Tooltip("Where the free hand's wrist is to pull the slide back, in the slide's space, for a hand on the gun's +X side (it is mirrored for the other).")]
        [SerializeField] private Vector3 _slideGrip = new(0.05f, 0f, -0.24f);

        [Header("Magazine")]
        [Tooltip("Where a reload takes the magazine out to, from where it sits seated (weapon space). Pistols only: a rifle's magazine goes to the left hand.")]
        [SerializeField] private Vector3 _magazineEject = new(0f, -0.18f, 0f);
        [Tooltip("Where the free hand's wrist is to hold the magazine, in the magazine's space, for a hand on the gun's +X side (it is mirrored for the other).")]
        [SerializeField] private Vector3 _magazineGrip = new(0.03f, -0.07f, 0f);

        /// <summary>A count that refills this soon after a reload played here is that reload's, arriving late.</summary>
        private const float LateRefillSeconds = 1f;

        private RangedWeaponItemExtension _weapon;
        private SlideMotion _slideMotion;
        private Vector3 _slideRest;
        private Transform _magazine;
        private Vector3 _magazineRest;
        private Renderer[] _magazineRenderers;
        private bool _magazineShown = true;
        private int _lastRounds = int.MinValue;
        private bool _wasReloading;
        private bool _reloadPlaying;
        private float _reloadStart;
        private float _reloadSeconds;
        private bool _rackDone;
        private bool _dropPending;
        private float _reloadFinishedAt = float.NegativeInfinity;

        /// <summary>How far into the reload this peer plays it, 0 to 1; negative when none is playing.</summary>
        public float ReloadProgress => _reloadPlaying ? (Time.time - _reloadStart) / _reloadSeconds : -1f;

        /// <summary>How long the reload being played has been going, in seconds.</summary>
        public float ReloadElapsedSeconds => _reloadPlaying ? Time.time - _reloadStart : 0f;

        /// <summary>The slide, or null when the gun has none.</summary>
        public Transform Slide => _slide;

        /// <summary>The magazine that comes out (null for a rifle, whose goes to the hand), or null.</summary>
        public Transform Magazine => _magazine;

        /// <summary>Where a free hand's wrist is to pull the slide back (slide space, for a hand on the gun's +X side).</summary>
        public Vector3 SlideGrip => _slideGrip;

        /// <summary>Where a free hand's wrist is to hold the magazine (magazine space, for a hand on the gun's +X side).</summary>
        public Vector3 MagazineGrip => _magazineGrip;

        /// <summary>Plays the whole reload on a peer that does not see the gun reloading by itself; nothing when it already plays.</summary>
        public void PlayReload(float seconds)
        {
            if (!_reloadPlaying && !_wasReloading)
            {
                StartReload(Mathf.Max(0.1f, seconds), 0f);
            }
        }

        private void Awake()
        {
            _weapon = GetComponent<RangedWeaponItemExtension>();
            if (_slide != null)
            {
                _slideRest = _slide.localPosition;
            }

            if (_weapon.Magazine != null && !_weapon.MagazineGoesToHand)
            {
                _magazine = _weapon.Magazine;
                _magazineRest = _magazine.localPosition;
                _magazineRenderers = _magazine.GetComponentsInChildren<Renderer>(true);
            }
        }

        private void OnDisable()
        {
            _reloadPlaying = false;
            _wasReloading = false;
            _dropPending = false;
            _lastRounds = int.MinValue;
            _slideMotion = default;
            Pose(0f);
        }

        private void Update()
        {
            if (_slide == null && _magazine == null)
            {
                return;
            }

            TrackRounds();
            TrackReload();
            _slideMotion.Advance(Time.deltaTime);
            Pose(_reloadPlaying ? ReloadMotion.MagazineOut((Time.time - _reloadStart) / _reloadSeconds) : 0f);
            if (_dropPending && ReloadProgress >= ReloadMotion.OutShare)
            {
                _dropPending = false;
                MagazineDrop.Release(_magazine);
            }
        }

        /// <summary>A round gone is a shot; a count that rises is a reload done (which this peer may not have seen start).</summary>
        private void TrackRounds()
        {
            int rounds = _weapon.DisplayedRounds;
            if (_lastRounds == int.MinValue)
            {
                _lastRounds = rounds;
                if (rounds <= 0)
                {
                    _slideMotion.Lock();
                }

                return;
            }

            if (rounds == _lastRounds)
            {
                return;
            }

            bool fired = rounds < _lastRounds;
            _lastRounds = rounds;
            if (fired)
            {
                _slideMotion.Kick(rounds <= 0, _kickShare);
            }
            else if (!_reloadPlaying && !_wasReloading && Time.time - _reloadFinishedAt > LateRefillSeconds)
            {
                // The count refilled and this peer never saw the reload (the one that did has it just finished, in _wasReloading).
                StartReload(ReloadMotion.SeatSeconds, ReloadMotion.InStartShare);
            }
        }

        private void TrackReload()
        {
            bool reloading = _weapon.IsReloading;
            if (reloading && !_wasReloading && !_reloadPlaying)
            {
                StartReload(Mathf.Max(0.1f, _weapon.Profile.ReloadSeconds), 0f);
            }

            _wasReloading = reloading;
            if (!_reloadPlaying)
            {
                return;
            }

            float progress = (Time.time - _reloadStart) / _reloadSeconds;
            if (progress >= ReloadMotion.PullStartShare && progress < ReloadMotion.RackShare)
            {
                _slideMotion.Pull(ReloadMotion.SlidePull(progress));
            }
            else if (!_rackDone && progress >= ReloadMotion.RackShare)
            {
                _rackDone = true;
                _slideMotion.Release();
            }

            if (progress >= 1f)
            {
                _reloadPlaying = false;
                _reloadFinishedAt = Time.time;
                if (_slideMotion.Locked && _lastRounds > 0)
                {
                    _slideMotion.Release();
                }
            }
        }

        /// <summary>Plays the reload from <paramref name="fromShare"/> of the way through <paramref name="seconds"/>.</summary>
        private void StartReload(float seconds, float fromShare)
        {
            _reloadPlaying = true;
            _reloadSeconds = seconds;
            _reloadStart = Time.time - (seconds * fromShare);
            _rackDone = fromShare >= ReloadMotion.RackShare;
            // The short version starts with the old magazine already gone.
            _dropPending = fromShare < ReloadMotion.OutShare;
        }

        /// <summary>Puts the slide and the magazine where they are now (<paramref name="magazineOut"/>: 0 seated, 1 clear of the grip).</summary>
        private void Pose(float magazineOut)
        {
            if (_slide != null)
            {
                _slide.localPosition = _slideRest + (_slideTravel * _slideMotion.Share);
            }

            if (_magazine == null)
            {
                return;
            }

            _magazine.localPosition = _magazineRest + (_magazineEject * magazineOut);
            bool shown = !(_reloadPlaying && ReloadMotion.MagazineAway((Time.time - _reloadStart) / _reloadSeconds));
            if (shown == _magazineShown)
            {
                return;
            }

            // Through RendererHiding, not Renderer.enabled: storing the gun hides and shows the same renderers (Item.SetVisibility).
            _magazineShown = shown;
            foreach (Renderer renderer in _magazineRenderers)
            {
                RendererHiding.Set(renderer, RendererHiding.Reason.PartAway, !shown);
            }
        }
    }
}

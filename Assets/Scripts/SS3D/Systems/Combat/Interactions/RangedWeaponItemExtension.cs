using FishNet.Object;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Audio;
using System.Collections.Generic;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Combat.Interactions
{
    /// <summary>
    /// Dedicated hitscan firearm on a held item. Mag/recoil/cooldown/reload are authoritative on
    /// the server instance of this component; owner clients mirror via InteractionController TargetRpcs.
    /// A gun with an <see cref="IManualFeed"/> (the debug double-barrel) takes its rounds from that instead: it never starts a
    /// timed reload, and each round it fires is the feed's.
    /// </summary>
    public class RangedWeaponItemExtension : MonoBehaviour, IInteractionSourceExtension, ICombatReadout
    {
        [SerializeField] private RangedWeaponProfile _profile = RangedWeaponProfile.M4;
        [Tooltip("Barrel tip — muzzle flash and future aim alignment. Wired by RangedPrefabSetup.")]
        [SerializeField] private Transform _muzzle;

        [Header("Reload magazine handoff")]
        [Tooltip("Detachable magazine mesh (child of the weapon). The wielder's left hand carries it during the reload clip. Null keeps it on the gun.")]
        [SerializeField] private Transform _magazine;
        [Tooltip("Magazine position in the left hand bone's space while carried. M4 value is the pose where the reload clip's hand seats the mag.")]
        [SerializeField] private Vector3 _magazineHandPosition = new Vector3(-0.0262f, 0.0370f, -0.0604f);
        [Tooltip("Magazine rotation (Euler) in the left hand bone's space while carried.")]
        [SerializeField] private Vector3 _magazineHandEuler = new Vector3(356.06f, 298.24f, 93.93f);

        /// <summary>Share of a pistol's reload at which the new magazine seats (no clip to time it against).</summary>
        public const float PistolMagazineInShare = 0.6f;
        /// <summary>Share of a pistol's reload at which the slide is released.</summary>
        public const float PistolCockShare = 0.85f;

        /// <summary>
        /// How early a shot may reach the server before its cooldown ends. The holder paces fire on its own clock, so a shot sent
        /// the moment the holder's cooldown ends can arrive a network tick before the server's does, and held fire sends every shot
        /// at that moment. An early shot's cooldown runs from when it was due, not from its arrival, so the fire rate never rises.
        /// </summary>
        public const float ServerFireGraceSeconds = 0.05f;

        private int _rounds;
        /// <summary>Recoil at <see cref="_recoilSince"/>; read it through <see cref="RecoilStacks"/>.</summary>
        private float _recoilStacks;
        private float _cooldownUntil;
        private float _reloadUntil;
        private float _reloadStartedAt;
        /// <summary>Reload sound cues already played this reload: 0 none, 1 mag in, 2 bolt release.</summary>
        private int _reloadCuesPlayed;
        private float _recoilSince;
        private bool _initialized;
        private NetworkObject _networkObject;
        private RangedWeaponRoundsReadout _readout;
        /// <summary>The gun's hand-loaded action, when it has one (set in Awake; null in edit-mode tests).</summary>
        private IManualFeed _feed;

        public RangedWeaponProfile Profile => _profile;

        /// <summary>Barrel tip transform when the prefab recipe has wired one; otherwise null.</summary>
        public Transform Muzzle => _muzzle != null ? _muzzle : transform.Find("Muzzle");

        /// <summary>Detachable magazine mesh, or null when the weapon has none.</summary>
        public Transform Magazine => _magazine;

        /// <summary>
        /// The reload clip takes the magazine to the left hand: a rifle's does. A pistol has no clip, so its magazine stays on the gun
        /// (<see cref="FirearmParts"/> moves it) and <c>ReloadMagazineHandoff</c> leaves it alone.
        /// </summary>
        public bool MagazineGoesToHand => _magazine != null && _profile.HoldStyle == WeaponHoldStyle.Rifle;

        /// <summary>Carried magazine position in the left hand bone's local space.</summary>
        public Vector3 MagazineHandPosition => _magazineHandPosition;

        /// <summary>Carried magazine rotation in the left hand bone's local space.</summary>
        public Quaternion MagazineHandRotation => Quaternion.Euler(_magazineHandEuler);

        public int RoundsRemaining => _feed != null ? _feed.ReadyRounds : _rounds;

        /// <summary>Loaded by hand (<see cref="IManualFeed"/>): no timed reload, no reload verb.</summary>
        public bool IsManuallyFed => _feed != null;

        /// <summary>
        /// The rounds as this peer can see them: the server's own count, and on a client the one <see cref="RangedWeaponRoundsReadout"/>
        /// replicates to everyone, the holder included (a holder's own count goes stale while someone else has the gun). Presentation
        /// reads this; the holder's HUD reads <see cref="RoundsRemaining"/>.
        /// </summary>
        public int DisplayedRounds
        {
            get
            {
                EnsureInitialized();
                if (_feed != null)
                {
                    return _feed.ReadyRounds;
                }

                if (!IsServerAuthority() && (_readout != null || TryGetComponent(out _readout)) && _readout.PublishedRounds >= 0)
                {
                    return _readout.PublishedRounds;
                }

                return _rounds;
            }
        }

        public int MagazineSize => Mathf.Max(1, _profile.MagazineSize);

        public bool IsReloading => _reloadUntil > 0f && Time.time < _reloadUntil;

        public bool IsOnCooldown => Time.time < _cooldownUntil;

        public float RecoilStacks => RecoilAt(_recoilStacks, _recoilSince, _cooldownUntil, _profile.RecoilDecayPerSecond, Time.time);

        /// <summary>
        /// Recoil as a pure function of time: it holds while the fire cooldown runs, then decays from the moment it was
        /// set. This matches what the server always did when nothing polled between shots, so a polling HUD on a host no
        /// longer changes the spread (tech-debt P2.1).
        /// </summary>
        public static float RecoilAt(float stacks, float since, float cooldownUntil, float decayPerSecond, float now)
        {
            if (stacks <= 0f || now < cooldownUntil)
            {
                return Mathf.Max(0f, stacks);
            }

            return Mathf.Max(0f, stacks - (Mathf.Max(0f, now - since) * Mathf.Max(0f, decayPerSecond)));
        }

        public float ReadyProgress01
        {
            get
            {
                float now = Time.time;
                float busyUntil = Mathf.Max(_cooldownUntil, _reloadUntil);
                if (busyUntil <= now)
                {
                    return 1f;
                }

                float duration = IsReloading
                    ? Mathf.Max(0.01f, _profile.ReloadSeconds)
                    : Mathf.Max(0.01f, _profile.FireCooldownSeconds);
                float remaining = busyUntil - now;
                float elapsed = duration - remaining;
                return Mathf.Clamp01(elapsed / duration);
            }
        }

        public bool IsBusy => IsReloading || IsOnCooldown;

        /// <summary>The fire selector is on automatic (<see cref="RangedWeaponProfile.HasAutoFire"/>), as the server last set it.</summary>
        public bool IsAutomatic => _profile.HasAutoFire && (_readout != null || TryGetComponent(out _readout)) && _readout.Automatic;

        /// <summary>Holding the trigger keeps firing: a flamethrower's jet, or a gun set to automatic.</summary>
        public bool FiresWhileHeld => _profile.VisualStyle == RangedVisualStyle.Flame || IsAutomatic;

        /// <summary>Server: switch the fire selector and click it. A gun without auto fire stays on semi.</summary>
        public void ServerSetAutomatic(bool automatic)
        {
            automatic &= _profile.HasAutoFire;
            if (automatic == IsAutomatic || (_readout == null && !TryGetComponent(out _readout)) || !_readout.ServerSetAutomatic(automatic))
            {
                return;
            }

            AudioSubSystem audio = SubSystems.Get<AudioSubSystem>();
            if (audio != null)
            {
                audio.PlayAudioSource(AudioType.Sfx, automatic ? CombatAudioTrackIds.FireSelectorAuto : CombatAudioTrackIds.FireSelectorSemi,
                    transform.position, null, false, 0.8f, 1f, 1f, 12f);
            }
        }

        private void Awake()
        {
            _networkObject = GetComponent<NetworkObject>();
            TryGetComponent(out _feed);
            EnsureInitialized();
        }

        private void Update()
        {
            // Reload sound cues and completion fire even if nothing else polls this frame.
            PlayDueReloadCues();
            TryCompleteReloadIfDue();
        }

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            // Fire is Harm-primary on InteractionController — not a discovered Hit.
            // Any gun takes both hands, as any gun is held with one.
            interactions.Add(InteractionEntry.SourceOnly(new TwoHandGripInteraction(this)));
            if (_profile.HasAutoFire)
            {
                interactions.Add(InteractionEntry.SourceOnly(new FireModeInteraction(this)));
            }

            if (!CanStartReload())
            {
                return;
            }

            interactions.Add(InteractionEntry.SourceOnly(new ReloadRangedInteraction(this)));
        }

        public bool CanStartFire()
        {
            EnsureInitialized();
            TryCompleteReloadIfDue();
            return !IsBusy && RoundsRemaining > 0;
        }

        public bool CanStartReload()
        {
            EnsureInitialized();
            TryCompleteReloadIfDue();
            return _feed == null && !IsReloading && _rounds < MagazineSize;
        }

        public void BeginLocalFireCooldown()
        {
            float cooldown = Mathf.Max(0.01f, _profile.FireCooldownSeconds);
            _cooldownUntil = Time.time + cooldown;
        }

        public void BeginLocalReload(float reloadSeconds)
        {
            _reloadUntil = Time.time + Mathf.Max(0.01f, reloadSeconds);
        }

        public void ClientSetRounds(int rounds)
        {
            EnsureInitialized();
            _rounds = Mathf.Clamp(rounds, 0, MagazineSize);
        }

        public void ClientSetRecoil(float recoilStacks)
        {
            _recoilStacks = Mathf.Max(0f, recoilStacks);
            _recoilSince = Time.time;
        }

        /// <summary>
        /// Server: fire one round if the gun is loaded, not reloading and its cooldown has ended, allowing a shot up to
        /// <see cref="ServerFireGraceSeconds"/> early. Callers need not check <see cref="CanStartFire"/> first, which allows none.
        /// </summary>
        public bool ServerTryConsumeRound()
        {
            EnsureInitialized();
            TryCompleteReloadIfDue();
            float now = Time.time;
            if (IsReloading || RoundsRemaining <= 0 || now < _cooldownUntil - ServerFireGraceSeconds)
            {
                return false;
            }

            if (_feed != null)
            {
                if (!_feed.ServerTryFireRound())
                {
                    return false;
                }
            }
            else
            {
                _rounds--;
                PublishRounds();
            }

            _recoilStacks = RecoilStacks + Mathf.Max(0f, _profile.RecoilPerShot);
            _recoilSince = now;
            float cooldown = Mathf.Max(0.01f, _profile.FireCooldownSeconds);
            _cooldownUntil = Mathf.Max(now, _cooldownUntil) + cooldown;
            return true;
        }

        public bool ServerTryBeginReload()
        {
            EnsureInitialized();
            TryCompleteReloadIfDue();
            if (!CanStartReload())
            {
                return false;
            }

            _reloadStartedAt = Time.time;
            _reloadCuesPlayed = 0;
            _reloadUntil = _reloadStartedAt + Mathf.Max(0.01f, _profile.ReloadSeconds);
            if (_readout != null || TryGetComponent(out _readout))
            {
                _readout.ServerAnnounceReload();
            }

            return true;
        }

        /// <summary>Completes a due reload. On server, first plays any reload sound cue still pending.</summary>
        public bool TryCompleteReloadIfDue()
        {
            if (_reloadUntil <= 0f)
            {
                return false;
            }

            if (Time.time < _reloadUntil)
            {
                return false;
            }

            PlayDueReloadCues();
            _rounds = MagazineSize;
            PublishRounds();
            _reloadUntil = 0f;
            return true;
        }

        /// <summary>Legacy name — prefer <see cref="TryCompleteReloadIfDue"/> when the return value matters.</summary>
        public void ServerCompleteReloadIfDue() => TryCompleteReloadIfDue();

        public float CurrentSpreadDegrees(float horizontalSpeed, float aimDistanceMeters, float exertionPenalty = 0f)
        {
            return AccuracyCone.ComputeSpreadDegrees(_profile, RecoilStacks, horizontalSpeed, aimDistanceMeters, exertionPenalty);
        }

        /// <summary>
        /// World pose for muzzle flash / presentation. Uses the wired socket when present;
        /// otherwise a short offset along the item forward so flash still reads without a recipe re-run.
        /// </summary>
        public void GetMuzzleWorldPose(out Vector3 position, out Vector3 forward)
        {
            Transform muzzle = Muzzle;
            if (muzzle != null && muzzle != transform)
            {
                position = muzzle.position;
                forward = muzzle.forward.sqrMagnitude > 0.0001f ? muzzle.forward.normalized : transform.forward;
                return;
            }

            forward = transform.forward.sqrMagnitude > 0.0001f ? transform.forward.normalized : Vector3.forward;
            position = transform.position + (forward * 0.35f);
        }

        private bool IsServerAuthority()
        {
            return _networkObject != null && _networkObject.IsServerInitialized;
        }

        /// <summary>
        /// Server: mag-in and bolt-release sounds. A rifle plays them at the moments its reload clip shows them
        /// (<see cref="RifleReloadClipTiming"/>), clamped so a shorter reload still plays both; a pistol has no
        /// reload clip, so its cues sit at fixed shares of the reload time.
        /// </summary>
        private void PlayDueReloadCues()
        {
            if (_reloadUntil <= 0f || _reloadCuesPlayed >= 2 || !IsServerAuthority())
            {
                return;
            }

            float elapsed = Time.time - _reloadStartedAt;
            float duration = Mathf.Max(0.01f, _profile.ReloadSeconds);
            bool rifle = _profile.HoldStyle == WeaponHoldStyle.Rifle;
            float magazineIn = rifle ? RifleReloadClipTiming.MagazineInSeconds : duration * PistolMagazineInShare;
            float cock = rifle ? RifleReloadClipTiming.BoltReleaseSeconds : duration * PistolCockShare;
            FirearmSounds sounds = CombatAudioTrackIds.SoundsFor(_profile.SoundSet);
            if (_reloadCuesPlayed < 1 && elapsed >= Mathf.Min(magazineIn, duration))
            {
                _reloadCuesPlayed = 1;
                PlayReloadCue(_profile.VisualStyle == RangedVisualStyle.Ballistic
                    ? sounds.MagazineIn : CombatAudioTrackIds.EnergyReady, 1f);
            }

            if (_reloadCuesPlayed < 2 && elapsed >= Mathf.Min(cock, duration))
            {
                _reloadCuesPlayed = 2;
                if (_profile.VisualStyle == RangedVisualStyle.Ballistic)
                {
                    PlayReloadCue(sounds.Cock, 0.95f);
                }
            }
        }

        private void PlayReloadCue(string trackId, float volume)
        {
            AudioSubSystem audio = SubSystems.Get<AudioSubSystem>();
            if (audio == null)
            {
                return;
            }

            audio.PlayAudioSource(AudioType.Sfx, trackId, transform.position, null, false, volume, 1f, 8f, 40f);
        }

        /// <summary>Mirrors the count to observers for examine (server only; the readout ignores clients).</summary>
        private void PublishRounds()
        {
            if (_readout != null || TryGetComponent(out _readout))
            {
                _readout.ServerPublish(_rounds);
            }
        }

        private void EnsureInitialized()
        {
            if (_initialized)
            {
                return;
            }

            _rounds = MagazineSize;
            _recoilSince = Time.time;
            _initialized = true;
        }
    }
}

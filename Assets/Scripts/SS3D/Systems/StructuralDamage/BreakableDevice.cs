#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Localization;
using SS3D.Systems.Audio;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using UnityEngine;
using UnityEngine.Rendering;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// A machine that rounds, swings and blasts wear down until it breaks and stays broken on its mount
    /// (explosives-destruction.md §3, "a dead APC"). It holds no air, so there are no staged warnings beyond a
    /// dented casing. The owning machine reads <see cref="IsBroken"/> and stops working; repair is a later pass.
    /// </summary>
    public sealed class BreakableDevice : NetworkActor, IExamineContentProvider, IBreakable
    {
        private const float HitVolume = 0.8f;
        private const float BreakVolume = 1f;
        private const float MinRange = 2f;
        private const float MaxRange = 30f;

        /// <summary>Below this share of integrity the casing reads as dented on examine.</summary>
        public const float DentedFraction = 0.5f;

        /// <summary>SS14 <c>BaseAPC</c> (50) in SS3D force; the casing resists as SS14 <c>SteelMod</c>.</summary>
        [SerializeField]
        private float _maxIntegrity = 20f;
        [SerializeField]
        private Renderer[] _emissiveRenderers;
        [SerializeField]
        [Tooltip("Off for a device that swaps the materials of its own lamps and darkens them itself (the APC): the glow kept here belongs to the material a lamp started with.")]
        private bool _darkensGlow = true;
        [SerializeField]
        [Tooltip("Wired: breaking it throws sparks that can light plasma (Sparks).")]
        private bool _sparksOnBreak = true;
        [SerializeField]
        [Tooltip("Has a mechanism: hits shed bolts and gears, and breaking it throws its debris. Off for a plain steel casing, which sheds sheet scraps.")]
        private bool _throwsHardware = true;
        [SerializeField]
        [Tooltip("Another component on the device writes its dented and broken examine lines (a gas canister bursts, it doesn't spark).")]
        private bool _ownerDescribesDamage;
        [SerializeField]
        [Tooltip("Debris sprites thrown when this casing breaks (electronics for machines, metal for tanks and canisters).")]
        private DebrisKind _debrisKind = DebrisKind.Electronics;

        private static readonly List<BreakableDevice> LooseDevices = new();

        private readonly SyncVar<float> _damage = new();

        private readonly SyncVar<bool> _broken = new();

        private EmissiveMaterialSlots _emissiveSlots;
        private StructuralIntegrityPresenter _integrityPresenter;
        private bool _registeredLoose;

        /// <summary>Server: spawned devices not backed by a <see cref="SS3D.Systems.Tile.PlacedTileObject"/> (loose/held items).</summary>
        internal static IReadOnlyList<BreakableDevice> ServerLooseDevices => LooseDevices;

        protected override void OnAwake()
        {
            base.OnAwake();
            _broken.OnChange += SyncBroken;
            _damage.OnChange += SyncDamage;
            _integrityPresenter = GetComponent<StructuralIntegrityPresenter>();
        }

        /// <summary>Server and clients: raised when the device breaks (or is put back).</summary>
        public event Action<bool> OnBrokenChanged;

        /// <summary>
        /// Server: raised for every hit that wore the casing down, before <see cref="OnBrokenChanged"/> when it broke it.
        /// A gas canister punches a hole where the hit landed (gas-canisters.plan.md).
        /// </summary>
        public event Action<BreakableDeviceHit> OnServerHitLanded;

        /// <summary>
        /// Server: a flame was put straight to the casing (a lit welder's strike), at this many kelvin, whether or not the blow
        /// wore it. What can burst or catch listens.
        /// </summary>
        public event Action<float> OnServerFlameTouched;

        public bool IsBroken => _broken.Value;

        public float MaxIntegrity => _maxIntegrity;

        public float Integrity => Mathf.Max(0f, _maxIntegrity - _damage.Value);

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (GetComponent<SS3D.Systems.Tile.PlacedTileObject>() == null && !_registeredLoose)
            {
                LooseDevices.Add(this);
                _registeredLoose = true;
            }
        }

        public override void OnStopServer()
        {
            UnregisterLoose();
            base.OnStopServer();
        }

        protected override void OnDestroyed()
        {
            UnregisterLoose();
            base.OnDestroyed();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ApplyBrokenVisual();
            ApplyDamageVisual();
        }

        /// <summary>
        /// Server / EditMode: wear the casing down by <paramref name="force"/>. Returns true when the hit landed
        /// on a working device (a broken one just takes the round), even when the casing shrugged it off.
        /// </summary>
        public bool ServerApplyDamage(float force, StructuralDamageSource source, Vector3 point = default, Vector3 normal = default,
            StructuralDamageKind kind = StructuralDamageKind.Blunt)
        {
            if (_broken.Value || force <= 0f || !CanWrite())
            {
                return false;
            }

            force = StructuralIntegrityRules.ResolveLandedForce(StructuralIntegrityRules.Steel, force, source, kind);

            _damage.Value = Mathf.Min(_maxIntegrity, _damage.Value + force);
            ApplyDamageVisual();
            bool broke = _damage.Value >= _maxIntegrity;
            if (force > 0f)
            {
                OnServerHitLanded?.Invoke(new BreakableDeviceHit(force, source, kind, point, normal));
            }

            if (broke && !_broken.Value)
            {
                _broken.Value = true;
                ApplyBrokenVisual();
                ApplyDamageVisual();
                OnBrokenChanged?.Invoke(true);
            }

            // Heat and overpressure wear it every tick: that is no hit to hear or see until it gives way.
            bool isSilentWear = source == StructuralDamageSource.Thermal && !broke;
            if (!isSilentWear && NetworkObject != null && NetworkObject.IsSpawned)
            {
                Vector3 at = normal.sqrMagnitude > 0.0001f ? point : transform.position + (Vector3.up * 0.5f);
                Vector3 facing = normal.sqrMagnitude > 0.0001f ? normal : transform.forward;
                PlaySound(broke ? StructuralAudioTrackIds.MetalBreak : StructuralAudioTrackIds.MetalHit, at,
                    broke ? BreakVolume : HitVolume);
                RpcImpact(at, facing, broke);
                if (broke && _sparksOnBreak)
                {
                    Sparks.ServerEmit(at, this);
                }
            }

            return true;
        }

        /// <summary>Server / EditMode: <see cref="OnServerFlameTouched"/>.</summary>
        public void ServerTouchFlame(float kelvin)
        {
            if (!_broken.Value && CanWrite())
            {
                OnServerFlameTouched?.Invoke(kelvin);
            }
        }

        /// <summary>Server / EditMode: put the device back in working order.</summary>
        public void ServerRepair()
        {
            if (!CanWrite())
            {
                return;
            }

            bool wasBroken = _broken.Value;
            _damage.Value = 0f;
            _broken.Value = false;
            ApplyBrokenVisual();
            ApplyDamageVisual();
            if (wasBroken)
            {
                OnBrokenChanged?.Invoke(false);
            }
        }

        /// <summary>Server / EditMode: force the casing to break immediately (e.g. explosive ignition or overpressure rupture).</summary>
        public bool ServerForceBreak(Vector3 point = default, Vector3 normal = default)
        {
            if (_broken.Value || !CanWrite())
            {
                return false;
            }

            _damage.Value = _maxIntegrity;
            _broken.Value = true;
            ApplyBrokenVisual();
            ApplyDamageVisual();
            OnBrokenChanged?.Invoke(true);
            if (NetworkObject != null && NetworkObject.IsSpawned)
            {
                Vector3 at = normal.sqrMagnitude > 0.0001f ? point : transform.position + (Vector3.up * 0.5f);
                Vector3 facing = normal.sqrMagnitude > 0.0001f ? normal : transform.forward;
                PlaySound(StructuralAudioTrackIds.MetalBreak, at, BreakVolume);
                RpcImpact(at, facing, true);
            }

            return true;
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (_ownerDescribesDamage)
            {
                return;
            }

            if (_broken.Value)
            {
                sections.Add(new ExamineSection(LocalizedTextService.GetFormattedString(ExamineCanonicalKeyGenerator.ExamineTableName,
                    ExamineStructuralIntegrityKeys.BrokenDevice, null, ExamineStructuralIntegrityKeys.BrokenDeviceFallback)));
            }
            else if (Integrity < _maxIntegrity * DentedFraction)
            {
                sections.Add(new ExamineSection(LocalizedTextService.GetFormattedString(ExamineCanonicalKeyGenerator.ExamineTableName,
                    ExamineStructuralIntegrityKeys.DentedDevice, null, ExamineStructuralIntegrityKeys.DentedDeviceFallback)));
            }
        }

        // Same guard as PowerStatus: never write SyncVars on a pure client, but allow EditMode / unspawned.
        private bool CanWrite() => NetworkObject == null || !NetworkObject.IsSpawned || IsServerInitialized;

        private void SyncBroken(bool previous, bool next, bool asServer)
        {
            if (asServer)
            {
                return;
            }

            ApplyBrokenVisual();
            ApplyDamageVisual();
            OnBrokenChanged?.Invoke(next);
        }

        private void SyncDamage(float previous, float next, bool asServer)
        {
            if (asServer)
            {
                return;
            }

            ApplyDamageVisual();
        }

        private void ApplyDamageVisual()
        {
            if (_integrityPresenter == null && !TryGetComponent(out _integrityPresenter))
            {
                return;
            }

            SS3D.Systems.Tile.StructuralIntegrityStage stage = _broken.Value
                ? SS3D.Systems.Tile.StructuralIntegrityStage.Destroyed
                : StructuralIntegrityRules.StageFromRemaining(Integrity, _maxIntegrity);
            _integrityPresenter.Apply(stage);
        }

        private void UnregisterLoose()
        {
            if (!_registeredLoose)
            {
                return;
            }

            LooseDevices.Remove(this);
            _registeredLoose = false;
        }

        [SessionReset(StateScope.Round)]
        private static int ResetLooseDevices()
        {
            int found = LooseDevices.Count;
            LooseDevices.Clear();
            return found;
        }

        private void ApplyBrokenVisual()
        {
            if (!_darkensGlow)
            {
                return;
            }

            if (_emissiveSlots == null)
            {
                _emissiveSlots = new EmissiveMaterialSlots();
                _emissiveSlots.Cache(_emissiveRenderers != null && _emissiveRenderers.Length > 0
                    ? _emissiveRenderers
                    : GetComponentsInChildren<Renderer>(true));
            }

            _emissiveSlots.ApplyPowered(!_broken.Value);
        }

        // RunLocally so the host sees it; a dedicated server has no graphics device to build particles with.
        [ObserversRpc(RunLocally = true)]
        private void RpcImpact(Vector3 point, Vector3 normal, bool broke)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                return;
            }

            SteelWallDamageVfx.PlayImpact(point, normal, mechanism: _throwsHardware);
            if (broke)
            {
                if (_sparksOnBreak)
                {
                    SteelWallDamageVfx.PlaySparks(point, normal);
                }

                Vector3 origin = point + normal * 0.03f;
                DebrisKind? kind = BreakDebris(_throwsHardware, _debrisKind);
                if (kind.HasValue)
                {
                    DebrisSpriteVfx.Burst(origin, normal, kind.Value, 9, 2.6f, 0.11f, 60f);
                }
                else
                {
                    DebrisSpriteVfx.BurstSteel(origin, normal, _throwsHardware, 9, 2.6f, 0.11f, 60f);
                }
            }
        }

        /// <summary>The debris kind a broken casing throws, or null when it breaks as steel (<see cref="DebrisSpriteVfx.BurstSteel"/>).</summary>
        public static DebrisKind? BreakDebris(bool throwsHardware, DebrisKind kind) =>
            throwsHardware && kind != DebrisKind.Metal ? kind : null;

        private static void PlaySound(string[] clips, Vector3 position, float volume)
        {
            if (!SubSystems.TryGet(out AudioSubSystem audio))
            {
                return;
            }

            audio.PlayAudioSource(AudioType.Sfx, clips[UnityEngine.Random.Range(0, clips.Length)], position, null, false,
                volume, UnityEngine.Random.Range(0.92f, 1.08f), MinRange, MaxRange);
        }
    }
}

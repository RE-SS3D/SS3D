using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Audio;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Generic, reusable leakage, wrench-operated tap, movement trail, and rupture splash controller for any
    /// <see cref="SubstanceContainer"/> (welding fuel tanks, water tanks, and future chemical storage vessels).
    /// What leaves goes through the exchange ledger (2026-12_matter-model.md, Decision 87): onto the floor with
    /// <see cref="FloorLiquidMoves.PourOut"/>, to space where there is no floor, and to the fire account when it detonates.
    /// What the floor refuses stays in the vessel.
    /// Intact or empty vessels unregister from <see cref="LiquidLeakRunner"/> and cost zero per-frame work.
    /// </summary>
    public sealed class LeakableLiquidContainer : InteractionTargetNetworkBehaviour, IExamineContentProvider
    {
        private const string WrenchRatchetSoundId = "10541495d24059f8889b16a9de27424a";
        private const float TapWrenchDelaySeconds = 0.35f;
        private const float MaxMoveStepMeters = 1f;
        private const int RuptureLobes = 5;

        private static readonly Vector3[] RuptureDirections =
        {
            Vector3.zero,
            new(1f, 0.35f, 0f),
            new(-1f, 0.35f, 0f),
            new(0f, 0.35f, 1f),
            new(0f, 0.35f, -1f),
        };

        [SerializeField]
        [Tooltip("Whether this vessel has a manual tap operated with a wrench (/tg/ reagent_dispenser.dm).")]
        private bool _hasTap = true;

        [SerializeField]
        [Tooltip("Tap nozzle position in this component's local space.")]
        private Vector3 _tapLocalPoint = new(0f, 0.30f, 0.30f);

        [SerializeField]
        [Tooltip("Tap outflow direction in this component's local space.")]
        private Vector3 _tapLocalDirection = new(0f, -0.35f, 1f);

        [SerializeField]
        [Tooltip("Outward spray speed (m/s) when the vessel ruptures completely.")]
        private float _ruptureSplashSpeed = 2.1f;

        private readonly SyncVar<bool> _tapOpen = new();
        private readonly SyncVar<bool> _ruptured = new();
        private readonly SyncVar<bool> _dented = new();
        private readonly SyncVar<byte> _leakLevel = new();
        private readonly SyncVar<Color32> _liquidColor = new(new Color32(150, 195, 240, 220));
        private readonly SyncList<LiquidLeakHole> _holes = new();

        private SubstanceContainer _container;
        private float _casingIntegrity = 1f;
        private Vector3 _lastPosition;
        private float _travelled;
        private float _elapsedSincePour;
        private bool _registeredActive;

        public SubstanceContainer Container => _container != null ? _container : ResolveContainer();

        public bool HasTap => _hasTap;

        public bool IsTapOpen => _tapOpen.Value;

        public bool IsRuptured => _ruptured.Value;

        public bool IsDented => _dented.Value;

        /// <summary>0–1 visual/audio flow level across all active leaks and tap.</summary>
        public float LeakLevel => _leakLevel.Value / 255f;

        public Color LiquidColor => _liquidColor.Value;

        public IReadOnlyList<LiquidLeakHole> Holes => _holes;

        public Vector3 TapLocalPoint => _tapLocalPoint;

        public Vector3 TapLocalDirection => _tapLocalDirection;

        public float FillFraction
        {
            get
            {
                SubstanceContainer container = Container;
                if (container == null || container.CapacityMl <= 0f)
                    return 0f;

                return Mathf.Clamp01(container.CurrentVolumeMl / container.CapacityMl);
            }
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            ResolveContainer();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            SubstanceContainer container = ResolveContainer();
            if (container != null)
                container.ContentsChanged += HandleContentsChanged;

            _lastPosition = transform.position;
            RefreshLiquidColor();
            RefreshActiveRegistration();
        }

        public override void OnStopServer()
        {
            if (_container != null)
                _container.ContentsChanged -= HandleContentsChanged;

            UnregisterActive();
            base.OnStopServer();
        }

        protected override void OnDestroyed()
        {
            if (_container != null)
                _container.ContentsChanged -= HandleContentsChanged;

            UnregisterActive();
            base.OnDestroyed();
        }

        /// <summary>
        /// The tap, and the tank vessel's own verbs (a held mug's Fill from): its vessel sits on a child, so the server, which
        /// looks for a click's interaction on the root, finds them here.
        /// </summary>
        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            IInteraction[] tap = TapInteractions();
            SubstanceContainer vessel = Container;
            if (vessel == null || vessel.gameObject == gameObject)
                return tap;

            IInteraction[] hand = vessel.CreateTargetInteractions(interactionEvent);
            if (tap.Length == 0)
                return hand;

            var all = new IInteraction[tap.Length + hand.Length];
            tap.CopyTo(all, 0);
            hand.CopyTo(all, tap.Length);
            return all;
        }

        /// <summary>The wrench tap alone: what <see cref="LiquidTapTargetForwarder"/> adds on the child, which has the vessel's verbs already.</summary>
        public IInteraction[] TapInteractions()
        {
            if (!_hasTap || _ruptured.Value)
                return Array.Empty<IInteraction>();

            return new IInteraction[] { new ToggleTapInteraction(this) };
        }

        /// <summary>Server / EditMode: opens or closes the manual tap.</summary>
        public bool ServerSetTapOpen(bool open)
        {
            if (!CanWrite() || !_hasTap || (_ruptured.Value && open))
                return false;

            if (_tapOpen.Value == open)
                return false;

            _tapOpen.Value = open;
            _lastPosition = transform.position;
            _travelled = 0f;
            _elapsedSincePour = open ? LiquidLeakRules.StationaryPourIntervalSeconds : 0f;
            RefreshLiquidColor();
            RefreshActiveRegistration();
            return true;
        }

        /// <summary>Server / EditMode: updates structural integrity fraction (0–1) pushed by the damage bridge.</summary>
        public void ServerSetCasingIntegrity(float fraction, bool dented)
        {
            _casingIntegrity = Mathf.Clamp01(fraction);
            if (CanWrite() && _dented.Value != dented)
                _dented.Value = dented;

            RefreshActiveRegistration();
        }

        /// <summary>
        /// Server / EditMode: punches a leak hole at the exact world impact point and normal, immediately emitting
        /// an impact splash if liquid remains and activating continuous leakage.
        /// </summary>
        public bool ServerPuncture(Vector3 worldPoint, Vector3 worldNormal)
        {
            if (!CanWrite() || _ruptured.Value)
                return false;

            bool added = false;
            if (_holes.Count < LiquidLeakRules.MaxHoles)
            {
                Vector3 localNormal = transform.InverseTransformDirection(worldNormal);
                if (localNormal.sqrMagnitude < 0.0001f)
                    localNormal = Vector3.forward;

                _holes.Add(new LiquidLeakHole
                {
                    LocalPoint = transform.InverseTransformPoint(worldPoint),
                    LocalNormal = localNormal.normalized,
                });
                added = true;
            }

            SubstanceContainer container = ResolveContainer();
            if (container != null && !container.IsEmpty)
            {
                RefreshLiquidColor();
                // Immediate small splash burst from the puncture impact so the hit reads visibly right away.
                Vector3 velocity = LiquidLeakRules.ComputePunctureVelocity(worldNormal, FillFraction) * 1.25f;
                PourAndSplash(worldPoint, velocity, Mathf.Min(container.CurrentVolumeMl, 60f), 0.65f);
            }

            _lastPosition = transform.position;
            _elapsedSincePour = 0f;
            RefreshActiveRegistration();
            return added;
        }

        /// <summary>
        /// Server / EditMode: ruptures the vessel once and empties it. <paramref name="splashShare"/> of it sprays onto the
        /// floor round it; the rest, and what finds no floor, goes to <paramref name="rest"/> (a detonation's to fire).
        /// Returns the mL that left.
        /// </summary>
        public float ServerRupture(float splashShare = 1f, MatterAccount rest = MatterAccount.Space)
        {
            if (!CanWrite() || _ruptured.Value)
                return 0f;

            _ruptured.Value = true;
            _tapOpen.Value = false;
            _leakLevel.Value = 0;
            UnregisterActive();

            SubstanceContainer container = ResolveContainer();
            if (container == null || container.IsEmpty)
                return 0f;

            float totalMl = container.CurrentVolumeMl;
            DistributeRuptureSplash(container, totalMl * Mathf.Clamp01(splashShare), ResolveDropColour(container.Entries));
            container.Empty(rest);
            return totalMl - container.CurrentVolumeMl;
        }

        /// <summary>Server / EditMode: repairs puncture holes and structural wear.</summary>
        public void ServerRepair()
        {
            if (!CanWrite())
                return;

            _holes.Clear();
            _casingIntegrity = 1f;
            _dented.Value = false;
            _ruptured.Value = false;
            RefreshActiveRegistration();
        }

        /// <summary>
        /// Server / EditMode: advances leakage and open-tap pouring by <paramref name="deltaTime"/>.
        /// Returns false once the vessel is no longer actively leaking so <see cref="LiquidLeakRunner"/> unregisters it.
        /// </summary>
        public bool ServerStepLeak(float deltaTime)
        {
            if (!CanWrite() || deltaTime <= 0f)
                return false;

            SubstanceContainer container = ResolveContainer();
            float totalRate = LiquidLeakRules.ComputeTotalRateMlPerSecond(
                _casingIntegrity, _holes.Count, _tapOpen.Value, _ruptured.Value);

            if (container == null || container.IsEmpty || totalRate <= 0f)
            {
                _leakLevel.Value = 0;
                _registeredActive = false;
                return false;
            }

            Vector3 now = transform.position;
            Vector3 step = now - _lastPosition;
            _lastPosition = now;
            step.y = 0f;
            float moved = step.sqrMagnitude <= MaxMoveStepMeters * MaxMoveStepMeters ? step.magnitude : 0f;
            _travelled += moved;
            _elapsedSincePour += deltaTime;

            UpdateLeakVisualState(totalRate, container.Entries);

            bool shouldPour = _elapsedSincePour >= LiquidLeakRules.StationaryPourIntervalSeconds
                || _travelled >= LiquidLeakRules.MoveTrailDistanceMeters;
            if (!shouldPour)
                return true;

            float effectiveSeconds = Mathf.Max(_elapsedSincePour, 0.08f);
            float totalMlToRelease = Mathf.Min(container.CurrentVolumeMl, totalRate * effectiveSeconds);
            _elapsedSincePour = 0f;
            _travelled = 0f;

            if (totalMlToRelease <= SubstanceConstants.VolumeEpsilonMl)
                return true;

            PourAcrossOutlets(container, SubSystems.GetOrNull<FloorLiquidSubSystem>(), totalMlToRelease, totalRate);

            if (container.IsEmpty)
            {
                _leakLevel.Value = 0;
                _registeredActive = false;
                return false;
            }

            RefreshLiquidColor();
            return true;
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (_ruptured.Value)
            {
                sections.Add(new ExamineSection(ExamineText.Get(
                    ExamineLiquidTankKeys.Ruptured, ExamineLiquidTankKeys.RupturedFallback)));
                return;
            }

            if (_tapOpen.Value)
            {
                sections.Add(new ExamineSection(ExamineText.Get(
                    ExamineLiquidTankKeys.TapOpen, ExamineLiquidTankKeys.TapOpenFallback)));
            }

            if (_holes.Count > 0 || (_leakLevel.Value > 0 && !_tapOpen.Value))
            {
                sections.Add(new ExamineSection(ExamineText.Get(
                    ExamineLiquidTankKeys.Leaking, ExamineLiquidTankKeys.LeakingFallback)));
            }
            else if (_dented.Value)
            {
                sections.Add(new ExamineSection(ExamineText.Get(
                    ExamineLiquidTankKeys.Dented, ExamineLiquidTankKeys.DentedFallback)));
            }
        }

        private void PourAcrossOutlets(SubstanceContainer container, FloorLiquidSubSystem liquids,
            float totalMl, float totalRate)
        {
            float fill = FillFraction;
            float tapRate = _tapOpen.Value ? LiquidLeakRules.OpenTapRateMlPerSecond : 0f;
            float damageRate = Mathf.Max(0f, totalRate - tapRate);

            if (tapRate > 0f && !container.IsEmpty)
            {
                Vector3 from = transform.TransformPoint(_tapLocalPoint);
                Vector3 dir = transform.TransformDirection(_tapLocalDirection);
                PourAtLanding(liquids, from, LiquidLeakRules.ComputeTapVelocity(dir, fill), container, totalMl * (tapRate / totalRate));
            }

            if (damageRate <= 0f || container.IsEmpty)
                return;

            float damageMl = Mathf.Min(container.CurrentVolumeMl, totalMl * (damageRate / totalRate));
            if (_holes.Count == 0)
            {
                // Structural seam leak without a specific bullet hole drips out underneath the casing.
                PourAtLanding(liquids, transform.position + Vector3.up * 0.2f, Vector3.down * 0.4f, container, damageMl);
                return;
            }

            float perHoleMl = damageMl / _holes.Count;
            for (int i = 0; i < _holes.Count && !container.IsEmpty; i++)
            {
                LiquidLeakHole hole = _holes[i];
                Vector3 normal = transform.TransformDirection(hole.LocalNormal);
                PourAtLanding(liquids, transform.TransformPoint(hole.LocalPoint),
                    LiquidLeakRules.ComputePunctureVelocity(normal, fill), container, perHoleMl);
            }
        }

        // Pours some of the vessel where a jet comes down; one that comes down nowhere falls into space.
        private void PourAtLanding(FloorLiquidSubSystem liquids, Vector3 from, Vector3 velocity, SubstanceContainer container, float volumeMl)
        {
            if (liquids != null && LiquidDrops.Land(from, velocity, out Vector3 landing, out _))
                liquids.Moves.PourOut(landing, container, volumeMl);
            else
                container.RemoveVolume(MatterAccount.Space, volumeMl);
        }

        private void DistributeRuptureSplash(SubstanceContainer container, float splashMl, Color colour)
        {
            if (splashMl <= SubstanceConstants.VolumeEpsilonMl)
                return;

            FloorLiquidSubSystem liquids = SubSystems.GetOrNull<FloorLiquidSubSystem>();
            Vector3 origin = transform.position + Vector3.up * 0.45f;
            float[] weights = LiquidLeakRules.ComputeRuptureWeights(RuptureLobes);
            for (int i = 0; i < RuptureLobes && liquids != null; i++)
            {
                Vector3 landing = i > 0 && LiquidDrops.Land(origin, RuptureDirections[i] * _ruptureSplashSpeed, out Vector3 hit, out _)
                    ? hit
                    : transform.position;
                liquids.Moves.PourOut(landing, container, splashMl * weights[i]);
            }

            if (NetworkObject != null && NetworkObject.IsSpawned)
            {
                ObserversRuptureSplash(origin, colour, splashMl * 0.001f, _ruptureSplashSpeed);
            }
        }

        private void PourAndSplash(Vector3 from, Vector3 velocity, float volumeMl, float spread)
        {
            SubstanceContainer container = ResolveContainer();
            Color colour = ResolveDropColour(container.Entries);
            PourAtLanding(SubSystems.GetOrNull<FloorLiquidSubSystem>(), from, velocity, container, volumeMl);
            if (NetworkObject != null && NetworkObject.IsSpawned)
            {
                ObserversPunctureSplash(from, velocity, colour, volumeMl * 0.001f, spread);
            }
        }

        [ObserversRpc(RunLocally = true)]
        private void ObserversPunctureSplash(Vector3 from, Vector3 velocity, Color colour, float litres, float spread)
        {
            LiquidDrops.Splash(from, velocity, spread, colour, litres);
            FloorLiquidAudio.SplashWhereItLands(from, velocity, litres);
        }

        [ObserversRpc(RunLocally = true)]
        private void ObserversRuptureSplash(Vector3 origin, Color colour, float totalLitres, float speed)
        {
            float shareLitres = Mathf.Max(0.15f, totalLitres / RuptureLobes);
            for (int i = 0; i < RuptureLobes; i++)
            {
                Vector3 velocity = i == 0
                    ? Vector3.up * (speed * 0.7f)
                    : RuptureDirections[i] * speed;
                LiquidDrops.Splash(origin, velocity, 1.05f, colour, shareLitres);
            }

            FloorLiquidAudio.SplashWhereItLands(origin, Vector3.up * 0.6f, totalLitres);
        }

        private void HandleContentsChanged(SubstanceContainer _)
        {
            if (!CanWrite())
                return;

            RefreshLiquidColor();
            RefreshActiveRegistration();
        }

        private void RefreshActiveRegistration()
        {
            if (!CanWrite())
                return;

            SubstanceContainer container = ResolveContainer();
            float rate = LiquidLeakRules.ComputeTotalRateMlPerSecond(
                _casingIntegrity, _holes.Count, _tapOpen.Value, _ruptured.Value);
            bool active = container != null && !container.IsEmpty && rate > 0f;

            if (active)
            {
                UpdateLeakVisualState(rate, container.Entries);
                if (!_registeredActive)
                {
                    _lastPosition = transform.position;
                    _registeredActive = true;
                    LiquidLeakRunner.Register(this);
                }
            }
            else
            {
                if (_leakLevel.Value != 0)
                    _leakLevel.Value = 0;

                UnregisterActive();
            }
        }

        private void UnregisterActive()
        {
            if (!_registeredActive)
                return;

            LiquidLeakRunner.Unregister(this);
            _registeredActive = false;
        }

        private void UpdateLeakVisualState(float rateMlPerSec, IReadOnlyList<MixtureEntry> entries)
        {
            byte level = rateMlPerSec <= 0.1f
                ? (byte)0
                : (byte)Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(rateMlPerSec / 350f) * 255f), 1, 255);
            if (_leakLevel.Value != level)
                _leakLevel.Value = level;

            RefreshLiquidColor(entries);
        }

        private void RefreshLiquidColor(IReadOnlyList<MixtureEntry> entries = null)
        {
            if (!CanWrite())
                return;

            SubstanceContainer container = ResolveContainer();
            IReadOnlyList<MixtureEntry> source = entries ?? (container != null ? container.Entries : null);
            if (source == null || source.Count == 0)
                return;

            Color32 colour = ResolveDropColour(source);
            if (!_liquidColor.Value.Equals(colour))
                _liquidColor.Value = colour;
        }

        private Color ResolveDropColour(IReadOnlyList<MixtureEntry> entries)
        {
            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            if (kinds != null)
                return LiquidDrops.ColourOf(kinds, entries);

            SubstanceContainer container = ResolveContainer();
            return container != null ? container.GetBlendColor() : new Color(0.55f, 0.78f, 0.95f, 0.85f);
        }

        private SubstanceContainer ResolveContainer()
        {
            if (_container != null)
                return _container;

            _container = GetComponent<SubstanceContainer>();
            if (_container == null)
                _container = GetComponentInChildren<SubstanceContainer>(true);
            return _container;
        }

        private bool CanWrite() => NetworkObject == null || !NetworkObject.IsSpawned || IsServerInitialized;

        private sealed class ToggleTapInteraction : DelayedInteraction, IInteraction, IToolInteraction
        {
            private readonly LeakableLiquidContainer _tank;
            private bool _targetOpen;

            public ToggleTapInteraction(LeakableLiquidContainer tank)
            {
                _tank = tank;
                Delay = TapWrenchDelaySeconds;
                CheckInterval = 0.1f;
            }

            public int Priority => 45;

            public override string GetName(InteractionEvent interactionEvent) =>
                _tank != null && _tank.IsTapOpen ? "Close tap" : "Open tap";

            public override string GetGenericName() => "ToggleTap";

            public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Wrench;

            public override bool CanInteract(InteractionEvent interactionEvent)
            {
                if (_tank == null || !_tank.HasTap || _tank.IsRuptured)
                    return false;

                if (interactionEvent?.Source is not Item tool || tool.Asset == null || tool.Asset.Id != Items.Wrench)
                    return false;

                if (!InteractionExtensions.RangeCheck(interactionEvent))
                    return false;

                if (HasStarted && _targetOpen == _tank.IsTapOpen)
                    return false;

                return true;
            }

            public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                _targetOpen = !_tank.IsTapOpen;
                if (_tank.IsServerInitialized && SubSystems.TryGet(out AudioSubSystem audio))
                {
                    audio.PlayAudioSource(AudioType.Sfx, WrenchRatchetSoundId, _tank.transform.position, null,
                        false, 0.7f, UnityEngine.Random.Range(0.95f, 1.05f), 1f, 12f);
                }

                return base.Start(interactionEvent, reference);
            }

            public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
            {
            }

            protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
            {
                _tank.ServerSetTapOpen(_targetOpen);
            }
        }
    }
}

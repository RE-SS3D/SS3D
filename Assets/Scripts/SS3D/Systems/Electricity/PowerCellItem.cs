using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Examine;
using UnityEngine;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// A power cell: an item that holds charge (/tg/ <c>/obj/item/stock_parts/power_store</c>), in /tg/'s two sizes: a small
    /// cell, which the cell charger takes, and a megacell, an APC's, a hundred times as big. An APC's slot takes either. It
    /// lives in one of those slots or in a hand. The server holds the charge as a float; clients read a percent that rounds up while any
    /// charge is left, so "0%" always means empty (electricity.md §4). The math is <see cref="PowerStorageMath"/>, as an SMES's.
    /// </summary>
    public sealed class PowerCellItem : NetworkActor, IChargeStore, IExamineContentProvider, IInteractionSourceExtension
    {
        private static readonly InsertPowerCellInteraction InsertInteraction = new();

        [SerializeField]
        [Tooltip("The big size, an APC's (/tg/ battery). The cell charger takes only small cells.")]
        private bool _isMegacell;

        [SerializeField]
        private float _maxCapacityKwh = 10f / 3600f;

        [SerializeField]
        private float _maxDischargeRateKw = 10f;

        [SerializeField]
        private float _maxChargeRateKw = 10f;

        [SerializeField]
        [Tooltip("Never runs down (the Admin cell). Capacity above is then its finite stand-in, so no reader sees infinity.")]
        private bool _infinite;

        /// <summary>How far short of a use's cost a charge may fall by float noise and still pay for it (0.36 mJ).</summary>
        public const float UseToleranceKwh = 1e-7f;

        private readonly SyncVar<byte> _percent = new(100);

        private float _storedEnergyKwh;
        private bool _initialized;
        private SkinnedMeshRenderer _chargeLight;
        private Mesh _chargeLightMesh;
        private SkinnedMeshRenderer _lastChargeLightRenderer;
        private int _lastAppliedChargeLightIndex = -1;

        public bool IsMegacell => _isMegacell;

        public float MaxCapacityKwh => _maxCapacityKwh;

        public float MaxDischargeRateKw => _maxDischargeRateKw;

        public float MaxChargeRateKw => _maxChargeRateKw;

        public bool IsInfinite => _infinite;

        public float RemainingCapacityKwh => Mathf.Max(0f, _maxCapacityKwh - StoredEnergyKwh);

        /// <summary>Whole percent, rounded up while any charge is left; what a client sees. The server reads its own float.</summary>
        public byte Percent => CanWriteState ? PercentFor(StoredEnergyKwh, _maxCapacityKwh) : _percent.Value;

        /// <summary>The server's (or an offline instance's) charge. A pure client has only the percent, so it reads that.</summary>
        public float StoredEnergyKwh
        {
            get
            {
                if (CanWriteState)
                {
                    EnsureInitialized();
                    return _storedEnergyKwh;
                }

                return _percent.Value / 100f * _maxCapacityKwh;
            }
        }

        public bool IsFull => StoredEnergyKwh >= _maxCapacityKwh - 0.00001f;

        // Same guard as BreakableDevice: never write on a pure client, but allow EditMode and an unspawned instance.
        private bool CanWriteState => NetworkObject == null || !NetworkObject.IsSpawned || IsServerInitialized;

        protected override void OnAwake()
        {
            base.OnAwake();
            _percent.OnChange += OnPercentChanged;
            _chargeLight = GetComponentInChildren<SkinnedMeshRenderer>(true);
            ApplyChargeLight(Percent);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ApplyChargeLight(_percent.Value);
        }

        protected override void OnDestroyed()
        {
            _percent.OnChange -= OnPercentChanged;
            base.OnDestroyed();
        }

        /// <summary>Whole percent for a charge, 0 only at empty and 100 only when full (within float noise).</summary>
        public static byte PercentFor(float storedKwh, float capacityKwh)
        {
            if (capacityKwh <= 0f || storedKwh <= 0f)
            {
                return 0;
            }

            float fraction = Mathf.Clamp01(storedKwh / capacityKwh);
            return (byte)Mathf.Clamp(Mathf.CeilToInt((fraction * 100f) - 0.0001f), 1, 100);
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            EnsureInitialized();
            Publish();
        }

        public float MaxDeliverableKw(float tickSeconds) =>
            PowerStorageMath.MaxDeliverableKw(StoredEnergyKwh, _maxDischargeRateKw, tickSeconds);

        public float AddPowerKw(float requestedKw, float tickSeconds)
        {
            if (!CanWriteState)
            {
                return 0f;
            }

            EnsureInitialized();
            float stored = _storedEnergyKwh;
            float added = PowerStorageMath.AddPowerKw(ref stored, _maxCapacityKwh, _maxChargeRateKw, requestedKw, tickSeconds);
            _storedEnergyKwh = stored;
            Publish();
            return added;
        }

        public float RemovePowerKw(float requestedKw, float tickSeconds)
        {
            if (!CanWriteState)
            {
                return 0f;
            }

            EnsureInitialized();
            float stored = _storedEnergyKwh;
            float removed = PowerStorageMath.RemovePowerKw(ref stored, _maxDischargeRateKw, requestedKw, tickSeconds);
            if (!_infinite)
            {
                _storedEnergyKwh = stored;
                Publish();
            }

            return removed;
        }

        /// <summary>
        /// Server / EditMode: spends <paramref name="kwh"/> at once, as a handheld device does per use (/tg/ <c>cell.use()</c>:
        /// the stun baton's hit). Refused, spending nothing, when the cell holds less; an infinite cell pays and keeps its
        /// charge. A charge short of it by float noise alone (<see cref="UseToleranceKwh"/>) still pays: a standard cell holds
        /// exactly one baton hit.
        /// </summary>
        public bool ServerTryUse(float kwh)
        {
            if (!CanWriteState || kwh < 0f)
            {
                return false;
            }

            EnsureInitialized();
            if (_infinite)
            {
                return true;
            }

            if (_storedEnergyKwh + UseToleranceKwh < kwh)
            {
                return false;
            }

            _storedEnergyKwh = Mathf.Max(0f, _storedEnergyKwh - kwh);
            Publish();
            return true;
        }

        /// <summary>Server / EditMode: set the charge (a test hook, and a dropped cell keeps what it had).</summary>
        public void ServerSetStoredEnergyKwh(float kwh)
        {
            if (!CanWriteState)
            {
                return;
            }

            _initialized = true;
            _storedEnergyKwh = Mathf.Clamp(kwh, 0f, _maxCapacityKwh);
            Publish();
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            sections.Add(new ExamineSection(ExamineText.GetAmount(ExamineDeviceKeys.PowerCellCharge, ExamineDeviceKeys.PowerCellChargeFallback,
                ExamineText.IsLow(Percent, 100f), Percent)));
        }

        /// <summary>Held, the cell offers Insert on an APC with its cover open and on a charger with a free slot.</summary>
        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            foreach (IInteractionTarget target in targets)
            {
                if (target is IPowerCellSocket && InsertInteraction.CanInteract(context.WithTarget(target)))
                {
                    interactions.Add(new InteractionEntry(target, InsertInteraction));
                }
            }
        }

        // A new cell comes off the shelf full, as an APC's did.
        private void EnsureInitialized()
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;
            _storedEnergyKwh = _maxCapacityKwh;
        }

        private void Publish()
        {
            byte percent = PercentFor(_storedEnergyKwh, _maxCapacityKwh);
            if (_percent.Value != percent)
            {
                _percent.Value = percent;
            }

            ApplyChargeLight(percent);
        }

        private void OnPercentChanged(byte previous, byte next, bool asServer) => ApplyChargeLight(next);

        private void ApplyChargeLight(byte percent)
        {
            if (_chargeLight == null)
            {
                _chargeLight = GetComponentInChildren<SkinnedMeshRenderer>(true);
            }

            if (_chargeLight == null || _chargeLight.sharedMesh == null)
            {
                return;
            }

            Mesh mesh = _chargeLight.sharedMesh;
            if (_chargeLight != _lastChargeLightRenderer || mesh != _chargeLightMesh)
            {
                _lastChargeLightRenderer = _chargeLight;
                _chargeLightMesh = mesh;
                _lastAppliedChargeLightIndex = -1;
            }

            string activeShape = percent switch
            {
                >= 80 => "Blue",
                >= 60 => "Green",
                >= 40 => "Yellow",
                >= 20 => "Orange",
                > 0 => "Red",
                _ => "Black"
            };

            int activeIndex = mesh.GetBlendShapeIndex(activeShape);
            if (activeIndex < 0 || activeIndex == _lastAppliedChargeLightIndex)
            {
                return;
            }

            for (int i = 0; i < mesh.blendShapeCount; i++)
            {
                _chargeLight.SetBlendShapeWeight(i, i == activeIndex ? 100f : 0f);
            }

            _lastAppliedChargeLightIndex = activeIndex;
        }
    }
}

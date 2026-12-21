#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Localization;
using SS3D.Systems.Examine;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Environmental seal on a worn piece (Documents/design/armor.md §3). A suit body and a helmet
    /// seal together. Hits on the zones the piece's <see cref="ArmorItemExtension"/> covers wear the
    /// seal until it punctures.
    /// </summary>
    public class SealedGearItemExtension : NetworkBehaviour, IExamineContentProvider, IBloodCover
    {
        [SerializeField, Range(0f, 1f)] private float _heatProtection = 0.7f;

        [Tooltip("While the seal holds, blood from the zones this piece covers does not show.")]
        [SerializeField] private bool _keepsBloodIn = true;

        [SerializeField, Range(0f, 1f)] private float _breachedColdProtection = 0.75f;

        [Tooltip("A hit wears the seal only by what the seal feels of it above this, counted before the piece absorbs.")]
        [SerializeField, Min(0f)] private float _breachThreshold = 10f;

        [Tooltip("Total wear that punctures the seal.")]
        [SerializeField, Min(1f)] private float _breachStrength = 42f;

        private readonly SyncVar<bool> _breached = new();

        // Server only: until it punctures, a worn seal reads as intact everywhere.
        private float _wear;

        public bool IsBreached => _breached.Value;

        /// <summary>Server-side accumulated seal wear (persisted across integrated helmet retract/deploy).</summary>
        public float ServerWear => _wear;

        public BodyZoneMask BloodKeptIn =>
            _keepsBloodIn && !IsBreached && TryGetComponent(out ArmorItemExtension armor)
                ? armor.Profile.CoveredZones
                : BodyZoneMask.None;

        /// <summary>Share of heat and fire exposure stopped while the seal holds.</summary>
        public float HeatProtection => _heatProtection;

        /// <summary>Share of cold exposure a worn suit and helmet still stop once one of them is punctured.</summary>
        public float BreachedColdProtection => _breachedColdProtection;

        public override void OnStartServer()
        {
            base.OnStartServer();
            _wear = 0f;
        }

        /// <summary>Wears the seal with one hit, as it arrives at this piece (armor.md §3).</summary>
        public void ServerTakeHit(float brute, float burn, BruteType bruteType)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            _wear += ArmorSimulation.SealWear(ArmorSimulation.SealDamage(brute, burn, bruteType), _breachThreshold);
            if (_wear >= _breachStrength)
            {
                _breached.Value = true;
            }
        }

        /// <summary>Restores saved breach/wear state onto a redeployed suit-bound piece (e.g. integrated helmet).</summary>
        [Server]
        public void ServerSetSealState(bool breached, float wear)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            _wear = Mathf.Max(0f, wear);
            _breached.Value = breached;
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            sections.Add(new ExamineSection(LocalizedTextService.GetFormattedString(
                ExamineCanonicalKeyGenerator.ExamineTableName,
                _breached.Value ? ExamineSealKeys.Breached : ExamineSealKeys.Intact,
                null,
                _breached.Value ? ExamineSealKeys.BreachedFallback : ExamineSealKeys.IntactFallback)));
        }
    }
}

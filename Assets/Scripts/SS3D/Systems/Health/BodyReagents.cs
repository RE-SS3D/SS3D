using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// A body's stomach and blood reagent mixes (2026-12_matter-model.md phase 3, Decisions 7, 8 and 15). Server-only:
    /// nothing here syncs; the health scanner reads it on the server. Drinking puts a reagent in the stomach, injecting puts it
    /// in the blood. On every health tick (<see cref="IHealthEffectModifier"/>) the stomach passes some on to the blood, the
    /// blood's reagents move the pools and are metabolised (<see cref="BodyChemistry"/>), and blood lost since the last tick
    /// takes its share of the blood's reagents, which <see cref="WoundVfx"/> drips on the floor with the blood.
    /// </summary>
    public sealed class BodyReagents : MonoBehaviour, IHealthEffectModifier
    {
        [SerializeField]
        private HumanHealthController _health;

        private readonly List<MixtureEntry> _stomach = new();
        private readonly List<MixtureEntry> _blood = new();
        private readonly List<MixtureEntry> _bled = new();
        private float _lastBloodRatio = 1f;

        /// <summary>Server: what the stomach holds, by registry index.</summary>
        public IReadOnlyList<MixtureEntry> Stomach => _stomach;

        /// <summary>Server: the reagents in the blood besides blood itself, by registry index.</summary>
        public IReadOnlyList<MixtureEntry> Blood => _blood;

        private static ReagentRegistry Registry =>
            SubSystems.TryGet(out SubstancesSubSystem substances) ? substances.Registry : null;

        private void Awake()
        {
            if (_health == null)
            {
                _health = GetComponent<HumanHealthController>();
            }
        }

        private void OnEnable() => _health?.RegisterModifier(this);

        private void OnDisable() => _health?.UnregisterModifier(this);

        /// <summary>Server: drinks or swallows <paramref name="volumeMl"/> of a reagent. Returns the mL the stomach took.</summary>
        public float ServerIngest(ushort reagent, float volumeMl)
        {
            float room = BodyChemistry.StomachCapacityMl - MixtureOperations.TotalVolumeMl(_stomach);
            return MixtureOperations.Add(_stomach, reagent, volumeMl, room);
        }

        /// <summary>
        /// Server: injects <paramref name="volumeMl"/> of a reagent into the blood. Blood itself refills the blood volume, as a
        /// transfusion does. Returns the mL the blood took.
        /// </summary>
        public float ServerInject(ushort reagent, float volumeMl)
        {
            ReagentRegistry registry = Registry;
            if (_health != null && registry != null && reagent == registry.IndexOf(ReagentIds.Blood))
            {
                float accepted = Mathf.Max(volumeMl, 0f);
                _health.ApplyBloodTransfusion(accepted / (HealthConstants.BodyBloodLitres * 1000f));
                _lastBloodRatio = _health.Snapshot.Pools.BloodVolumeRatio;
                return accepted;
            }

            float room = BodyChemistry.BloodReagentCapacityMl - MixtureOperations.TotalVolumeMl(_blood);
            return MixtureOperations.Add(_blood, reagent, volumeMl, room);
        }

        /// <summary>Server: empties the stomach and blood mixes (an admin full heal).</summary>
        public void ServerClear()
        {
            _stomach.Clear();
            _blood.Clear();
            _bled.Clear();
        }

        /// <summary>Server: moves the reagents that left with lost blood since the last call into <paramref name="into"/>.</summary>
        public void TakeBled(List<MixtureEntry> into)
        {
            for (int i = 0; i < _bled.Count; i++)
            {
                MixtureOperations.Add(into, _bled[i].Reagent, _bled[i].VolumeMl, float.PositiveInfinity);
            }

            _bled.Clear();
        }

        /// <inheritdoc/>
        public void ApplyTick(ref SystemicPools pools, OrganState[] organs)
        {
            if (_lastBloodRatio > 0f && pools.BloodVolumeRatio < _lastBloodRatio)
            {
                BodyChemistry.TakeShare(_blood, (_lastBloodRatio - pools.BloodVolumeRatio) / _lastBloodRatio, _bled);
            }

            float seconds = HealthConstants.TickIntervalSeconds;
            BodyChemistry.Absorb(_stomach, _blood, seconds);
            float liver = HealthSimulation.GetOrganFunction(organs, OrganType.Liver, pools.BloodVolumeRatio) / 100f;
            SystemicPools moved = BodyChemistry.Metabolise(_blood, Registry, liver, seconds, pools);

            // Invincibility stops the harm, not the metabolism.
            if (!EntityInvincibility.IsInvincible(this))
            {
                pools = moved;
            }

            _lastBloodRatio = pools.BloodVolumeRatio;
        }
    }
}

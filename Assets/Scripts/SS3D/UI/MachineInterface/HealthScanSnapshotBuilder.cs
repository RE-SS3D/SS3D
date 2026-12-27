using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Examine;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Substances;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// Reads a patient's health state into a <see cref="HealthScanSnapshot"/>. <see cref="Build"/> is pure, so the scan
    /// can be checked in EditMode without a networked body.
    /// </summary>
    public static class HealthScanSnapshotBuilder
    {
        public const int OrganCount = (int)OrganType.Liver + 1;

        /// <param name="organFunction">Function percent per <see cref="OrganType"/>; null reads the organs from <paramref name="detail"/>.</param>
        public static HealthScanSnapshot Build(
            in HealthSnapshot vitals,
            in HealthDebugDetail detail,
            float[] organFunction,
            string subjectName)
        {
            var snapshot = new HealthScanSnapshot
            {
                SubjectName = subjectName ?? string.Empty,
                State = vitals.State,
                IsConscious = vitals.IsConscious,
                IsCardiacArrest = vitals.IsCardiacArrest,
                CriticalFlags = vitals.CriticalFlags,
                BloodVolumeRatio = vitals.Pools.BloodVolumeRatio,
                OxyDebt = vitals.Pools.OxyDebt,
                Toxin = vitals.Pools.ToxinConcentration,
                Shock = vitals.Shock,
                IncomingPain = vitals.IncomingPain,
                TotalBleedingRate = vitals.TotalBleedingRate,
                ZoneSeverity = new WoundSeverity[HealthConstants.ZoneCount],
                ZoneBrute = new float[HealthConstants.ZoneCount],
                ZoneBurn = new float[HealthConstants.ZoneCount],
                ZoneFlags = new HealthScanZoneFlags[HealthConstants.ZoneCount],
                OrganFunction = new float[OrganCount],
            };

            for (int i = 0; i < HealthConstants.ZoneCount; i++)
            {
                BodyZone zone = (BodyZone)i;
                ZoneDamageState state = detail.GetZone(zone);
                snapshot.ZoneBrute[i] = state.Brute;
                snapshot.ZoneBurn[i] = state.Burn;
                snapshot.ZoneSeverity[i] = state.IsSevered || vitals.IsZoneSevered(zone)
                    ? WoundSeverity.Severed
                    : state.Severity;

                HealthScanZoneFlags flags = HealthScanZoneFlags.None;
                if (vitals.IsZoneBleeding(zone) || state.BleedingRate > 0f)
                {
                    flags |= HealthScanZoneFlags.Bleeding;
                }

                if (state.IsDisabled)
                {
                    flags |= HealthScanZoneFlags.Disabled;
                }

                if (state.IsSplinted)
                {
                    flags |= HealthScanZoneFlags.Splinted;
                }

                if (state.IsSevered || vitals.IsZoneSevered(zone))
                {
                    flags |= HealthScanZoneFlags.Severed;
                }

                snapshot.ZoneFlags[i] = flags;
            }

            for (int i = 0; i < OrganCount; i++)
            {
                snapshot.OrganFunction[i] = organFunction != null && i < organFunction.Length
                    ? organFunction[i]
                    : detail.GetOrgan((OrganType)i).FunctionPercent;
            }

            return snapshot;
        }

        /// <summary>
        /// What a device reads off a live <paramref name="patient"/> on the server: vitals, organs, the name they present, the
        /// radiation, stasis and the bloodstream. The device adds its own labels.
        /// </summary>
        public static HealthScanSnapshot Read(HumanHealthController patient)
        {
            float[] organs = new float[OrganCount];
            for (int i = 0; i < organs.Length; i++)
            {
                organs[i] = patient.GetStoredOrganFunction((OrganType)i);
            }

            HealthScanSnapshot snapshot = Build(patient.Snapshot, patient.DebugDetail, organs, ResolveSubjectName(patient));
            snapshot.Irradiated = patient.TryGetComponent(out BodyRadiation radiation) && radiation.IsIrradiated;
            snapshot.InStasis = StowRegistry.IsInStasis(patient.gameObject);
            if (patient.TryGetComponent(out BodyReagents body))
            {
                ReagentRegistry registry = SubSystems.TryGet(out SubstancesSubSystem substances) ? substances.Registry : null;
                SetBloodstream(ref snapshot, body.Blood, registry);
                snapshot.Addictions = body.Addictions.Names();
            }

            return snapshot;
        }

        /// <summary>The name the patient presents (their worn ID), as examine names them.</summary>
        private static string ResolveSubjectName(HumanHealthController patient)
        {
            Entity entity = patient.GetComponentInParent<Entity>();
            HumanInventory inventory = entity != null
                ? entity.GetComponentInChildren<HumanInventory>()
                : patient.GetComponent<HumanInventory>();
            return inventory != null ? PresentedIdentity.DisplayName(inventory) : string.Empty;
        }

        /// <summary>
        /// Fills the scan's bloodstream list from a body's blood mix (<see cref="BodyReagents.Blood"/>): every reagent by its
        /// display name, most first. Drinks with alcohol count together as alcohol: the blood holds that, not a
        /// cocktail. One past its overdose line says so.
        /// </summary>
        public static void SetBloodstream(ref HealthScanSnapshot snapshot, IReadOnlyList<MixtureEntry> blood, ReagentRegistry registry)
        {
            var entries = new List<MixtureEntry>(blood ?? (IReadOnlyList<MixtureEntry>)System.Array.Empty<MixtureEntry>());
            var lines = new List<(string Name, float Ml)>();
            float alcoholMl = 0f;
            foreach (MixtureEntry entry in entries)
            {
                ReagentDefinition reagent = registry != null ? registry.Get(entry.Reagent) : null;
                if (reagent != null && reagent.AlcoholStrength > 0f)
                {
                    alcoholMl += entry.VolumeMl;
                    continue;
                }

                string name = reagent != null ? reagent.DisplayName : "Unknown";
                lines.Add((reagent != null && entry.VolumeMl > reagent.OverdoseThresholdMl ? name + " (overdose)" : name, entry.VolumeMl));
            }

            if (alcoholMl > 0f)
            {
                lines.Add(("Alcohol", alcoholMl));
            }

            lines.Sort((a, b) => b.Ml.CompareTo(a.Ml));
            snapshot.BloodReagentNames = lines.ConvertAll(line => line.Name).ToArray();
            snapshot.BloodReagentMl = lines.ConvertAll(line => line.Ml).ToArray();
        }
    }
}

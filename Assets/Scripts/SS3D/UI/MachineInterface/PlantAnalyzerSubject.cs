using SS3D.Interactions.Interfaces;
using SS3D.Systems.Botany;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>What a plant analyzer was pointed at.</summary>
    public enum PlantAnalyzerSubjectKind : byte
    {
        Tray = 0,
        Seeds = 1,
        Produce = 2,
        Graft = 3,
    }

    /// <summary>What a plant analyzer reads (botany.md §7): a tray and what grows in it, or the genes in seeds, produce or a graft.</summary>
    public sealed class PlantAnalyzerSubject
    {
        private readonly PlantTray _tray;
        private readonly IGenomeCarrier _carrier;
        private readonly Component _at;

        private PlantAnalyzerSubject(PlantAnalyzerSubjectKind kind, Component at)
        {
            Kind = kind;
            _at = at;
            _tray = at as PlantTray;
            _carrier = at as IGenomeCarrier;
        }

        public PlantAnalyzerSubjectKind Kind { get; }

        public bool Exists => _at != null;

        public Vector3 Position => _at.transform.position;

        /// <summary>What <paramref name="target"/> is to the analyzer, or null for nothing it reads. Works on a client too.</summary>
        public static PlantAnalyzerSubject Of(IInteractionTarget target)
        {
            GameObject held = target is IGameObjectProvider provider ? provider.GameObject : (target as Component)?.gameObject;
            if (held == null)
            {
                return null;
            }

            return held.TryGetComponent(out PlantTray tray) ? new PlantAnalyzerSubject(PlantAnalyzerSubjectKind.Tray, tray)
                : held.TryGetComponent(out SeedPacket seeds) ? new PlantAnalyzerSubject(PlantAnalyzerSubjectKind.Seeds, seeds)
                : held.TryGetComponent(out Produce produce) ? new PlantAnalyzerSubject(PlantAnalyzerSubjectKind.Produce, produce)
                : held.TryGetComponent(out PlantGraft graft) ? new PlantAnalyzerSubject(PlantAnalyzerSubjectKind.Graft, graft)
                : null;
        }

        /// <summary>Server: fills in what the snapshot says about it.</summary>
        public void Read(ref PlantAnalyzerInterfaceSnapshot snapshot)
        {
            snapshot.Kind = Kind;
            snapshot.Genome = _carrier != null ? _carrier.Genome : _tray.State.Plant;
            snapshot.Reagents = ReagentsOf(snapshot.Genome);
            if (_tray == null)
            {
                return;
            }

            TrayState state = _tray.State;
            snapshot.Dead = state.Dead;
            snapshot.Ready = state.Harvestable;
            snapshot.Age = state.Age;
            snapshot.Health = state.Health;
            snapshot.Water = state.Water;
            snapshot.Nutriment = state.Nutriment;
            snapshot.Weeds = state.Weeds;
            snapshot.Pests = state.Pests;
            snapshot.Toxicity = state.Toxicity;
        }

        // The mL a piece of its produce holds, by its genes.
        private static DispenserReagentRow[] ReagentsOf(in SeedGenome genome)
        {
            if (genome.Reagents == null)
            {
                return System.Array.Empty<DispenserReagentRow>();
            }

            ReagentRegistry registry = SubstancesSubSystem.CurrentRegistry;
            var rows = new DispenserReagentRow[genome.Reagents.Length];
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = VesselSnapshot.Row(registry, genome.Reagents[i].Reagent);
                rows[i].Ml = GenomeRules.ReagentMl(genome, genome.Reagents[i]);
            }

            return rows;
        }
    }
}

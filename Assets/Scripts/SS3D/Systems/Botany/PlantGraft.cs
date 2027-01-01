using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Botany
{
    /// <summary>A cutting of a plant (botany.md §6), for joining to another or planting in an empty tray. It is named after its crop.</summary>
    [RequireComponent(typeof(Item))]
    public sealed class PlantGraft : NetworkActor, IGenomeCarrier
    {
        private readonly SyncVar<SeedGenome> _genome = new();

        public SeedGenome Genome => _genome.Value;

        /// <summary>The gene it passes on.</summary>
        public PlantTrait Gene => PlantCatalog.Instance != null ? PlantCatalog.Instance.GraftGeneOf(_genome.Value.Species) : PlantTrait.None;

        protected override void OnAwake()
        {
            base.OnAwake();
            _genome.OnChange += HandleGenomeChanged;
        }

        protected override void OnDestroyed()
        {
            _genome.OnChange -= HandleGenomeChanged;
            base.OnDestroyed();
        }

        /// <inheritdoc/>
        public void ServerSet(SeedGenome genome)
        {
            if (this.RefuseOnClient()) return;
            _genome.Value = genome;
        }

        private void HandleGenomeChanged(SeedGenome old, SeedGenome now, bool asServer)
        {
            PlantSpecies crop = PlantCatalog.Instance != null ? PlantCatalog.Instance.Get(now.Species) : null;
            if (crop != null)
            {
                GetComponent<Item>().Rename(crop.DisplayName + " graft");
            }
        }
    }
}

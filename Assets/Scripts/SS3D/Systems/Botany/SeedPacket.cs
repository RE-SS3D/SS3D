using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Botany
{
    /// <summary>A packet of one plant's seeds (botany.md §5). One that is bought or spawned has its crop's own numbers.</summary>
    [RequireComponent(typeof(Item))]
    public sealed class SeedPacket : NetworkActor, IGenomeCarrier
    {
        [SerializeField] private PlantSpecies _species;

        private readonly SyncVar<SeedGenome> _genome = new();

        public PlantSpecies Species => _species;

        public SeedGenome Genome => _genome.Value;

        public override void OnStartServer()
        {
            base.OnStartServer();
            PlantCatalog catalog = PlantCatalog.Instance;
            if (_genome.Value.IsNone && catalog != null)
            {
                _genome.Value = catalog.NewSeed(catalog.IdOf(_species));
            }
        }

        /// <inheritdoc/>
        public void ServerSet(SeedGenome genome)
        {
            if (this.RefuseOnClient()) return;
            _genome.Value = genome;
        }
    }
}

using System.Collections;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Hunger;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Botany
{
    /// <summary>
    /// What a plant bears (botany.md §5): its genes, for the seeds in it, and its reagents, which a bite takes in shares. The
    /// trait genes that show in produce act here: it glows, slips, bursts or pricks.
    /// </summary>
    [RequireComponent(typeof(Item), typeof(SubstanceContainer))]
    public sealed class Produce : NetworkActor, IGenomeCarrier, IBiteListener, IThrowReleaseHandler, IThrownHitHandler
    {
        /// <summary>mL a prick injects, at most.</summary>
        private const float PrickMl = 10f;

        /// <summary>How far off what it hit its liquid leaves it, metres: from inside a wall it would fly on through.</summary>
        private const float OffTheSurface = 0.05f;

        [SerializeField] private PlantSpecies _species;

        private readonly SyncVar<SeedGenome> _genome = new();

        private SubstanceContainer _contents;
        private Item _item;
        private bool _thrown;

        bool IThrowReleaseHandler.UsesGrenadeThrow => false;

        public PlantSpecies Species => _species;

        public SeedGenome Genome => _genome.Value;

        public SubstanceContainer Contents => _contents != null ? _contents : _contents = GetComponent<SubstanceContainer>();

        private Item Item => _item != null ? _item : _item = GetComponent<Item>();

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

        public override void OnStartServer()
        {
            base.OnStartServer();
            PlantCatalog catalog = PlantCatalog.Instance;
            if (_genome.Value.IsNone && catalog != null)
            {
                ServerSet(catalog.NewSeed(catalog.IdOf(_species)));
            }
        }

        /// <inheritdoc/>
        public void ServerSet(SeedGenome genome)
        {
            if (this.RefuseOnClient()) return;
            _genome.Value = genome;
            Fill(genome);
            if (TryGetComponent(out Slippery slippery))
            {
                slippery.enabled = genome.Has(PlantTrait.SlipperySkin);
            }
        }

        /// <inheritdoc/>
        public void ServerBitten(GameObject eater, int bitesLeft)
        {
            if (this.RefuseOnClient()) return;
            IIngestor stomach = eater.GetComponentInChildren<IIngestor>();
            if (stomach != null && bitesLeft > 0)
            {
                stomach.ServerIngestFrom(Contents, Contents.CurrentVolumeMl / bitesLeft, silent: true);
            }
        }

        void IThrowReleaseHandler.ServerOnThrown(string throwerCkey)
        {
            _thrown = true;
            StartCoroutine(Fly());
        }

        void IThrownHitHandler.ServerOnHitBody(GameObject body, float speed)
        {
            if (this.RefuseOnClient()) return;
            if (_thrown && _genome.Value.Has(PlantTrait.HypodermicPrickles) && body.TryGetComponent(out IInjectable blood))
            {
                blood.ServerInjectFrom(Contents, PrickMl);
            }

            Land(transform.position, Vector3.zero);
        }

        // Never a person: loose items and bodies don't collide, so that is ServerOnHitBody's.
        private void OnCollisionEnter(Collision collision)
        {
            if (!IsServerInitialized || !_thrown)
            {
                return;
            }

            // It has bounced by now, so its own velocity points away from what it hit.
            ContactPoint contact = collision.GetContact(0);
            Vector3 incoming = collision.relativeVelocity;
            if (Vector3.Dot(incoming, contact.normal) > 0f)
            {
                incoming = -incoming;
            }

            Land(contact.point + (contact.normal * OffTheSurface), incoming);
        }

        // The throw is over, on someone or on the floor or a wall. Its liquid leaves from there, going the way it came in.
        private void Land(Vector3 from, Vector3 velocity)
        {
            if (!_thrown || Item.Container != null)
            {
                return;
            }

            _thrown = false;
            if (_genome.Value.Has(PlantTrait.LiquidContents))
            {
                Burst(from, velocity);
            }
        }

        // Caught, it is no longer thrown: dropped later, it lies as any produce does.
        private IEnumerator Fly()
        {
            while (_thrown)
            {
                if (Item.Container != null)
                {
                    _thrown = false;
                }

                yield return null;
            }
        }

        // Spills what it holds where that comes down, at a wall's foot if it hit one, and is gone.
        private void Burst(Vector3 from, Vector3 velocity)
        {
            float ml = Contents.CurrentVolumeMl;
            if (!SubSystems.TryGet(out FloorLiquidSubSystem liquids) || !liquids.Moves.TryLand(from, velocity, out Vector3 landed)
                || !liquids.Moves.PourOut(landed, Contents, ml))
            {
                Contents.RemoveVolume(MatterAccount.Space, ml);
            }

            CleaningSounds.ServerPlay(CleaningSounds.Slosh, transform.position, null, 0.5f, 1.2f);
            ItemLifecycle.ServerDelete(Item);
        }

        private void Fill(in SeedGenome genome)
        {
            if (genome.Reagents == null || Contents.CapacityMl <= 0f)
            {
                return;
            }

            using (Contents.BatchPut())
            {
                Contents.Empty(MatterAccount.Supply);
                foreach (ReagentGene gene in genome.Reagents)
                {
                    Contents.Add(MatterAccount.Supply, gene.Reagent, GenomeRules.ReagentMl(genome, gene));
                }
            }
        }

        private void HandleGenomeChanged(SeedGenome old, SeedGenome now, bool asServer)
        {
            // Being picked up or put down returns an item to its own scale, so its size has to become that.
            Item.SetRestScale(Vector3.one * GenomeRules.ProduceScale(now.Potency));
            Item.ApplyRestScale();
            PlantGlow.Show(transform, now.Traits, now.Potency, Vector3.zero, Item);
        }
    }
}

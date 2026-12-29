using System.Collections;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;
using Random = System.Random;

namespace SS3D.Systems.Botany
{
    /// <summary>What everyone sees of a tray: enough to draw it, examine it and offer its verbs.</summary>
    public struct TrayView
    {
        public ushort Species;

        /// <summary>Which growing look it has.</summary>
        public byte Stage;
        public bool Dead;
        public bool Grafted;
        public TrayLights Lights;
        public PlantTrait Traits;
        public byte Potency;

        /// <summary>Whole mL.</summary>
        public byte Water;
        public byte Nutriment;
        public byte Weeds;
        public byte Pests;
        public bool SturdyEnoughToShear;

        public readonly bool HasPlant => Species != 0;

        public readonly bool Alive => HasPlant && !Dead;

        public readonly bool Ready => (Lights & TrayLights.Ready) != 0;
    }

    /// <summary>
    /// A hydroponics tray or a dirt mound (botany.md §2–§3). The server steps what grows in it every 20 seconds
    /// (<see cref="GrowthRules"/>); its liquids are its own vessel's, so what the plant drinks goes through the matter ledger.
    /// </summary>
    [RequireComponent(typeof(SubstanceContainer))]
    public sealed class PlantTray : InteractionTargetNetworkBehaviour, IExamineContentProvider
    {
        /// <summary>How near, in metres along each axis, a tray is a neighbour: the eight tiles around it.</summary>
        private const float NeighbourReach = 1.3f;

        /// <summary>Percent a step that a ripe invasive plant seeds an empty tray beside it.</summary>
        private const float SpreadPercent = 10f;

        [SessionScoped]
        private static readonly List<PlantTray> Trays = new();

        [Tooltip("A dirt mound: soil, with no lamp, no lights and no need for power.")]
        [SerializeField] private bool _soil;

        [Tooltip("Where the plant stands.")]
        [SerializeField] private MeshFilter _plant;

        [Tooltip("Where its weeds show.")]
        [SerializeField] private MeshFilter _weeds;

        [Tooltip("From a few weeds to a tray full, in even steps.")]
        [SerializeField] private Mesh[] _weedLooks = System.Array.Empty<Mesh>();

        [Header("Lights")]
        [SerializeField] private Renderer _thirstyLight;
        [SerializeField] private Renderer _hungryLight;
        [SerializeField] private Renderer _unhealthyLight;
        [SerializeField] private Renderer _alertLight;
        [SerializeField] private Renderer _readyLight;
        [SerializeField] private Material _lampLit;
        [SerializeField] private Material _lampOff;

        private readonly SyncVar<TrayView> _view = new();
        private readonly TrayState _state = new();
        private readonly Random _random = new();
        private readonly List<SeedGenome> _neighbours = new();

        private SubstanceContainer _vessel;
        private IPowerConsumer _consumer;
        private bool _stepping;

        public TrayView View => _view.Value;

        /// <summary>Server: its full record.</summary>
        public TrayState State => _state;

        public bool IsSoil => _soil;

        public SubstanceContainer Vessel => _vessel != null ? _vessel : _vessel = GetComponent<SubstanceContainer>();

        /// <summary>Its lamp is on, or it stands in the open.</summary>
        public bool Lit => _soil || PowerGate.IsPowered(_consumer, NullConsumerPolicy.Allow);

        protected override void OnAwake()
        {
            base.OnAwake();
            _consumer = GetComponent<IPowerConsumer>();
            _view.OnChange += HandleViewChanged;
            Show(default);
        }

        protected override void OnDestroyed()
        {
            _view.OnChange -= HandleViewChanged;
            base.OnDestroyed();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            Trays.Add(this);
            Vessel.ContentsChanged += HandleContentsChanged;
            Publish();
            StartCoroutine(Grow());
        }

        public override void OnStopServer()
        {
            Trays.Remove(this);
            Vessel.ContentsChanged -= HandleContentsChanged;
            StopAllCoroutines();
            base.OnStopServer();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => TrayVerbs.For(this, interactionEvent);

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            TrayView view = _view.Value;
            string crop = NameOf(view.Species);
            if (!view.HasPlant)
            {
                Say(sections, ExamineBotanyKeys.Empty, ExamineBotanyKeys.EmptyFallback);
            }
            else if (view.Dead)
            {
                Say(sections, ExamineBotanyKeys.Dead, ExamineBotanyKeys.DeadFallback, crop.ToLowerInvariant());
            }
            else
            {
                Say(sections, ExamineBotanyKeys.Grows, ExamineBotanyKeys.GrowsFallback, crop);
                if (view.Ready)
                {
                    Say(sections, ExamineBotanyKeys.Ready, ExamineBotanyKeys.ReadyFallback);
                }

                if ((view.Lights & TrayLights.Unhealthy) != 0)
                {
                    Say(sections, ExamineBotanyKeys.Unhealthy, ExamineBotanyKeys.UnhealthyFallback);
                }
            }

            Say(sections, ExamineBotanyKeys.Water, ExamineBotanyKeys.WaterFallback, view.Water, TrayState.MaxWater);
            Say(sections, ExamineBotanyKeys.Nutriment, ExamineBotanyKeys.NutrimentFallback, view.Nutriment, TrayState.MaxNutriment);
            if (view.Weeds >= 5)
            {
                Say(sections, ExamineBotanyKeys.Weeds, ExamineBotanyKeys.WeedsFallback);
            }

            if (view.Pests >= 5)
            {
                Say(sections, ExamineBotanyKeys.Pests, ExamineBotanyKeys.PestsFallback);
            }
        }

        /// <summary>Server: one 20-second step.</summary>
        public void ServerStep()
        {
            if (this.RefuseOnClient()) return;
            PlantCatalog catalog = PlantCatalog.Instance;
            TrayChemistry chemistry = catalog != null ? catalog.Chemistry : null;
            if (chemistry == null)
            {
                return;
            }

            _stepping = true;
            ReadVessel(chemistry);
            FindNeighbours();
            TrayUse use = GrowthRules.Step(_state, Lit, Vessel.Entries, chemistry, _neighbours, catalog, _random);
            Vessel.Remove(MatterAccount.Metabolism, chemistry.Water, use.WaterMl);
            UseNutriment(chemistry, use.NutrimentMl);
            Spread();
            _stepping = false;
            Publish();
        }

        /// <summary>Server: plants <paramref name="seed"/>. False when something stands in it.</summary>
        public bool ServerPlant(SeedGenome seed)
        {
            if (this.RefuseOnClient()) return false;
            if (_state.HasPlant || seed.IsNone)
            {
                return false;
            }

            _state.Sow(seed);
            Publish();
            return true;
        }

        /// <summary>Server: picks what it bears and puts it down at <paramref name="at"/>. Returns how many pieces.</summary>
        public int ServerHarvest(Vector3 at)
        {
            if (this.RefuseOnClient()) return 0;
            if (!_state.Harvestable || !SubSystems.TryGet(out ItemSubSystem items))
            {
                return 0;
            }

            PlantCatalog catalog = PlantCatalog.Instance;
            List<SeedGenome> picked = GenomeRules.Harvest(_state.Plant, _soil, catalog, _random);
            for (int i = 0; i < picked.Count; i++)
            {
                float angle = i * Mathf.PI * 2f / picked.Count;
                Vector3 beside = at + new Vector3(Mathf.Cos(angle) * 0.35f, 0.2f, Mathf.Sin(angle) * 0.35f);
                ServerSpawn(items, catalog.Get(picked[i].Species).Produce.Id, beside, picked[i]);
            }

            _state.Harvested();
            Publish();
            return picked.Count;
        }

        /// <summary>Server: spawns an item that carries <paramref name="genome"/>.</summary>
        public static Item ServerSpawn(ItemSubSystem items, string id, Vector3 at, SeedGenome genome)
        {
            Item item = items.SpawnItemAtRest(id, at, UnityEngine.Random.Range(0f, 360f), false);
            if (item != null && item.TryGetComponent(out IGenomeCarrier carrier))
            {
                carrier.ServerSet(genome);
            }

            return item;
        }

        /// <summary>Server: takes the plant out, whatever state it is in.</summary>
        public void ServerUproot()
        {
            if (this.RefuseOnClient()) return;
            _state.Uproot();
            Publish();
        }

        public void ServerWeed()
        {
            if (this.RefuseOnClient()) return;
            _state.Weeds = 0f;
            Publish();
        }

        /// <summary>Server: cuts <paramref name="gene"/> out. False when the plant can't take it.</summary>
        public bool ServerShear(PlantTrait gene)
        {
            if (this.RefuseOnClient()) return false;
            if (!_state.Alive || _state.Health <= GenomeRules.ShearHealth || !GenomeRules.TryShear(ref _state.Plant, gene))
            {
                return false;
            }

            _state.Hurt(GenomeRules.ShearHealth);
            Publish();
            return true;
        }

        /// <summary>Server: the genes of a graft cut from it, or none.</summary>
        public SeedGenome ServerCutGraft()
        {
            if (this.RefuseOnClient()) return default;
            if (!_state.Harvestable || _state.Grafted)
            {
                return default;
            }

            SeedGenome cut = _state.Plant;
            _state.Grafted = true;
            _state.Hurt(GenomeRules.GraftHealth);
            Publish();
            return cut;
        }

        public bool ServerJoinGraft(SeedGenome donor)
        {
            if (this.RefuseOnClient()) return false;
            if (!_state.Alive || donor.IsNone)
            {
                return false;
            }

            GenomeRules.ApplyGraft(ref _state.Plant, donor, PlantCatalog.Instance.GraftGeneOf(donor.Species));
            Publish();
            return true;
        }

        /// <summary>
        /// Server: pours up to <paramref name="volumeMl"/> of what pours in <paramref name="source"/> into the tray, its water up
        /// to 100 and the rest up to 20. Returns the mL that went.
        /// </summary>
        public float ServerPourFrom(SubstanceContainer source, float volumeMl)
        {
            if (this.RefuseOnClient()) return 0f;
            TrayChemistry chemistry = PlantCatalog.Instance != null ? PlantCatalog.Instance.Chemistry : null;
            MatterLedger ledger = SubstanceContainer.Ledger;
            float loose = source.LooseVolumeMl;
            if (chemistry == null || ledger == null || loose <= SubstanceConstants.VolumeEpsilonMl)
            {
                return 0f;
            }

            ReadVessel(chemistry);
            float share = Mathf.Min(1f, volumeMl / loose);
            float other = loose - (MixtureOperations.IsLoose(chemistry.Registry, chemistry.Water, source.TemperatureKelvin)
                ? source.GetVolume(chemistry.Water)
                : 0f);
            float room = Mathf.Max(0f, TrayState.MaxNutriment - _state.Nutriment);
            float otherShare = other > 0f ? Mathf.Min(share, room / other) : 0f;
            float moved = 0f;
            float water = 0f;
            using (Vessel.BatchPut())
            {
                foreach (MixtureEntry entry in new List<MixtureEntry>(source.Entries))
                {
                    ReagentDefinition definition = chemistry.Registry.Get(entry.Reagent);
                    if (definition == null || !MixtureOperations.IsLoose(chemistry.Registry, entry.Reagent, source.TemperatureKelvin))
                    {
                        continue;
                    }

                    bool isWater = entry.Reagent == chemistry.Water;
                    float ml = isWater
                        ? Mathf.Min(entry.VolumeMl * share, Mathf.Max(0f, TrayState.MaxWater - _state.Water))
                        : entry.VolumeMl * otherShare;
                    if (ml <= 0f)
                    {
                        continue;
                    }

                    float went = definition.MolesToVolumeMl(
                        ledger.TransferNow(source.Site, Vessel.Site, entry.Reagent, definition.VolumeMlToMoles(ml)));
                    moved += went;
                    water += isWater ? went : 0f;
                }
            }

            _state.Watered(water);
            Publish();
            return moved;
        }

        /// <summary>Whether it has room for some of what is in <paramref name="source"/>. Runs on clients too.</summary>
        public bool HasRoomFor(SubstanceContainer source)
        {
            TrayChemistry chemistry = PlantCatalog.Instance != null ? PlantCatalog.Instance.Chemistry : null;
            if (chemistry == null)
            {
                return false;
            }

            float water = source.GetVolume(chemistry.Water);
            return (water > SubstanceConstants.VolumeEpsilonMl && _view.Value.Water < TrayState.MaxWater)
                || (source.CurrentVolumeMl - water > SubstanceConstants.VolumeEpsilonMl && _view.Value.Nutriment < TrayState.MaxNutriment);
        }

        public static string NameOf(ushort species)
        {
            PlantSpecies crop = PlantCatalog.Instance != null ? PlantCatalog.Instance.Get(species) : null;
            return crop != null ? crop.DisplayName : string.Empty;
        }

        private static void Say(List<ExamineSection> sections, string key, string fallback, params object[] arguments) =>
            sections.Add(new ExamineSection(ExamineText.Get(key, fallback, arguments)));

        [SessionReset(StateScope.Session)]
        private static int ForgetSession()
        {
            int held = Trays.Count;
            Trays.Clear();
            return held;
        }

        // Each tray on its own beat, so a room of them doesn't step on one frame.
        private IEnumerator Grow()
        {
            yield return new WaitForSeconds(GrowthRules.StepSeconds * (0.5f + (0.5f * (float)_random.NextDouble())));
            var wait = new WaitForSeconds(GrowthRules.StepSeconds);
            while (true)
            {
                ServerStep();
                yield return wait;
            }
        }

        private void FindNeighbours()
        {
            _neighbours.Clear();
            foreach (PlantTray tray in Trays)
            {
                if (IsBeside(tray) && tray._state.Alive)
                {
                    _neighbours.Add(tray._state.Plant);
                }
            }
        }

        private bool IsBeside(PlantTray tray)
        {
            if (tray == this || tray == null)
            {
                return false;
            }

            Vector3 apart = tray.transform.position - transform.position;
            return Mathf.Abs(apart.x) < NeighbourReach && Mathf.Abs(apart.z) < NeighbourReach && Mathf.Abs(apart.y) < 1f;
        }

        private void Spread()
        {
            if (!_state.Harvestable || !_state.Plant.Has(PlantTrait.InvasiveSpreading) || !GenomeRules.Chance(_random, SpreadPercent))
            {
                return;
            }

            foreach (PlantTray tray in Trays)
            {
                if (IsBeside(tray) && tray.ServerPlant(_state.Plant))
                {
                    return;
                }
            }
        }

        private void ReadVessel(TrayChemistry chemistry)
        {
            _state.Water = Vessel.GetVolume(chemistry.Water);
            _state.Nutriment = Mathf.Max(0f, Vessel.CurrentVolumeMl - _state.Water);
        }

        // In the shares of what is there.
        private void UseNutriment(TrayChemistry chemistry, float ml)
        {
            float total = Vessel.CurrentVolumeMl - Vessel.GetVolume(chemistry.Water);
            if (ml <= 0f || total <= SubstanceConstants.VolumeEpsilonMl)
            {
                return;
            }

            float share = Mathf.Min(1f, ml / total);
            using (Vessel.BatchPut())
            {
                foreach (MixtureEntry entry in new List<MixtureEntry>(Vessel.Entries))
                {
                    if (entry.Reagent != chemistry.Water)
                    {
                        Vessel.Remove(MatterAccount.Metabolism, entry.Reagent, entry.VolumeMl * share);
                    }
                }
            }
        }

        private void HandleContentsChanged(SubstanceContainer vessel)
        {
            if (!_stepping)
            {
                Publish();
            }
        }

        private void Publish()
        {
            TrayChemistry chemistry = PlantCatalog.Instance != null ? PlantCatalog.Instance.Chemistry : null;
            if (chemistry != null)
            {
                ReadVessel(chemistry);
            }

            SeedGenome plant = _state.Plant;
            PlantSpecies crop = PlantCatalog.Instance != null ? PlantCatalog.Instance.Get(plant.Species) : null;
            _view.Value = new TrayView
            {
                Species = plant.Species,
                Stage = (byte)(crop != null && crop.Stages.Count > 0 ? _state.Stage(crop.Stages.Count) : 0),
                Dead = _state.Dead,
                Grafted = _state.Grafted,
                Lights = _state.Lights(),
                Traits = plant.Traits,
                Potency = (byte)plant.Potency,
                Water = (byte)Mathf.CeilToInt(_state.Water),
                Nutriment = (byte)Mathf.CeilToInt(_state.Nutriment),
                Weeds = (byte)_state.Weeds,
                Pests = (byte)_state.Pests,
                SturdyEnoughToShear = _state.Health > GenomeRules.ShearHealth,
            };
        }

        private void HandleViewChanged(TrayView old, TrayView now, bool asServer) => Show(now);

        private void Show(TrayView view)
        {
            Light(_thirstyLight, view.Lights, TrayLights.Thirsty);
            Light(_hungryLight, view.Lights, TrayLights.Hungry);
            Light(_unhealthyLight, view.Lights, TrayLights.Unhealthy);
            Light(_alertLight, view.Lights, TrayLights.Alert);
            Light(_readyLight, view.Lights, TrayLights.Ready);
            if (_weeds != null)
            {
                int step = Mathf.CeilToInt(view.Weeds * _weedLooks.Length / TrayState.MaxWeeds);
                _weeds.sharedMesh = step > 0 ? _weedLooks[step - 1] : null;
            }

            if (_plant == null)
            {
                return;
            }

            PlantSpecies crop = view.HasPlant && PlantCatalog.Instance != null ? PlantCatalog.Instance.Get(view.Species) : null;
            PlantSpecies.Look look = crop == null ? default
                : view.Dead ? crop.Dead
                : view.Ready ? crop.Ripe
                : view.Stage < crop.Stages.Count ? crop.Stages[view.Stage]
                : default;
            _plant.sharedMesh = look.Mesh;
            _plant.GetComponent<MeshRenderer>().sharedMaterials = look.Materials ?? System.Array.Empty<Material>();
            PlantGlow.Show(_plant.transform, view.Alive ? view.Traits : PlantTrait.None, view.Potency, Vector3.up * 0.7f);
        }

        // Each lamp's lens is a mesh of its own over an open socket, so it stays there when it's off.
        private void Light(Renderer lamp, TrayLights lights, TrayLights which)
        {
            if (lamp != null)
            {
                lamp.sharedMaterial = (lights & which) != 0 ? _lampLit : _lampOff;
            }
        }
    }
}

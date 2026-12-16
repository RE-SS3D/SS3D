using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Core.Behaviours;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// The registry, the reaction resolver, the exchange ledger and every server container's heat. Containers react when they
    /// change; the ledger (<see cref="Ledger"/>) grants what the reservoirs posted on <see cref="MatterTick.Exchange"/>, where
    /// each awake container posts its heat link with its air (Decision 67). Only containers off their air's temperature are
    /// awake; the rest are checked a few a tick.
    /// </summary>
    public sealed class SubstancesSubSystem : NetworkSubSystem
    {
        /// <summary>Ticks over which every sleeping container is checked once for air that has changed under it.</summary>
        private const int SleepCheckTicks = 5;

        [SerializeField]
        private ReagentRegistry _registry;

        private readonly GasReactionStage _gasReactions = new();
        private ReactionResolver _resolver;
        private readonly List<SubstanceContainer> _containers = new();
        private readonly List<SubstanceContainer> _awake = new();
        private readonly ContainerReservoirs _containerSites = new();
        private IMatterReservoirs _cells;
        private int _sleepCursor;

        public ReagentRegistry Registry => _registry;

        /// <summary>Server: the exchange ledger (2026-12_matter-model.md, Decision 63); null off the server.</summary>
        public MatterLedger Ledger { get; private set; }

        /// <summary>Server: raised on the exchange stage before the ledger grants, for the reservoirs' per-tick posts.</summary>
        public event Action<MatterLedger> ExchangePosting;

        /// <summary>Server: raised on the exchange stage after the ledger has granted (condensation and the vapour sink).</summary>
        public event Action<MatterLedger> ExchangeGranted;

        /// <summary>Server: the air containers trade heat, gas and flame with; null until atmos is up, when rooms are 20 °C.</summary>
        public ICellAir CellAir { get; set; }

        /// <summary>The floor under the air, for condensation (Decision 70); set by the liquids system on the server.</summary>
        public ICellFloor CellFloor { get; set; }
        public ReactionResolver Resolver => _resolver;

        /// <summary>Every recipe, compiled (Decision 89).</summary>
        public RecipeTable Table { get; private set; }

        public IReadOnlyList<RecipeDefinition> Recipes => _registry != null ? _registry.Recipes : Array.Empty<RecipeDefinition>();

        /// <summary>Server: containers trading heat now.</summary>
        public int AwakeContainerCount => _awake.Count;

        protected override void OnAwake()
        {
            base.OnAwake();
            RebuildResolver();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _registry?.Initialize();
            Ledger = new MatterLedger(_registry != null ? _registry.Count : 1);
            Ledger.Bind(MatterSiteKind.Container, _containerSites);
            Ledger.Bind(MatterSiteKind.Cell, _cells);
            MatterTick.Exchange.Subscribe(RunExchange);
            MatterTick.Reactions.Subscribe(RunReactions);
        }

        public override void OnStopServer()
        {
            MatterTick.Exchange.Unsubscribe(RunExchange);
            MatterTick.Reactions.Unsubscribe(RunReactions);
            Ledger = null;
            _containerSites.Clear();
            _containers.Clear();
            _awake.Clear();
            base.OnStopServer();
        }

        /// <summary>
        /// Server, on the exchange stage before the grant: awake containers post their heat links with their air and go to
        /// sleep once they are within a kelvin of it; a share of the sleeping ones are checked for air that has warmed or
        /// cooled under them since.
        /// </summary>
        private void PostContainerHeat(MatterLedger ledger)
        {
            ICellAir air = CellAir;
            if (air == null)
            {
                return;
            }

            for (int i = _awake.Count - 1; i >= 0; i--)
            {
                SubstanceContainer container = _awake[i];
                if (container != null && container.PostHeat(ledger, air, MatterTick.Seconds))
                {
                    continue;
                }

                if (container != null)
                {
                    container.HeatAwake = false;
                }

                _awake.RemoveAt(i);
            }

            int count = _containers.Count;
            int checks = (count + SleepCheckTicks - 1) / SleepCheckTicks;
            for (int n = 0; n < checks && count > 0; n++)
            {
                _sleepCursor = (_sleepCursor + 1) % count;
                SubstanceContainer container = _containers[_sleepCursor];
                if (container != null && !container.HeatAwake && container.IsOffAir(air))
                {
                    WakeContainer(container);
                }
            }
        }

        /// <summary>Server: the exchange stage: the reservoirs post, the ledger grants, then what runs after the grant.</summary>
        private void RunExchange()
        {
            MatterLedger ledger = Ledger;
            if (!IsServerInitialized || ledger == null)
            {
                return;
            }

            bool audited = MatterAudit.Begin("SS3D.Matter.Exchange", ledger);
            PostContainerHeat(ledger);
            ExchangePosting?.Invoke(ledger);
            ledger.Exchange();
            ExchangeGranted?.Invoke(ledger);
            if (audited)
            {
                MatterAudit.End();
            }
        }

        /// <summary>Server: the reactions stage: gas in pipes, canisters and tanks (Decision 101); the floor's fires run beside it.</summary>
        private void RunReactions()
        {
            MatterLedger ledger = Ledger;
            if (!IsServerInitialized || ledger == null || Table == null)
            {
                return;
            }

            bool audited = MatterAudit.Begin("SS3D.Matter.Reactions", ledger);
            _gasReactions.Run(ledger, Table, MatterTick.Seconds);
            if (audited)
            {
                MatterAudit.End();
            }
        }

        /// <summary>
        /// Server: the air containers read and the cells the ledger binds, from atmos once its simulation is up; null takes
        /// both back, unless another air has replaced <paramref name="previous"/> since.
        /// </summary>
        public void BindAir(ICellAir air, IMatterReservoirs cells, ICellAir previous)
        {
            if (air != null || ReferenceEquals(CellAir, previous))
            {
                CellAir = air;
                _cells = cells;
                Ledger?.Bind(MatterSiteKind.Cell, cells);
            }
        }

        public void RegisterContainer(SubstanceContainer container)
        {
            if (container == null || _containers.Contains(container))
            {
                return;
            }

            _containers.Add(container);
            _containerSites.Register(container);
            WakeContainer(container);
        }

        public void UnregisterContainer(SubstanceContainer container)
        {
            _containers.Remove(container);
            _containerSites.Unregister(container);
            _awake.Remove(container);
            container.HeatAwake = false;
        }

        /// <summary>Server: a registered <paramref name="container"/> trades heat from the next tick, until it settles.</summary>
        public void WakeContainer(SubstanceContainer container)
        {
            if (container == null || container.HeatAwake)
            {
                return;
            }

            container.HeatAwake = true;
            _awake.Add(container);
        }

        public bool TryGetReagent(string reagentId, out ReagentDefinition definition)
        {
            if (_registry == null)
            {
                definition = null;
                return false;
            }

            return _registry.TryGet(reagentId, out definition);
        }

        /// <summary>The station's registry index for a reagent id; <see cref="ReagentRegistry.None"/> before substances are up.</summary>
        public static ushort IndexOf(string reagentId) =>
            CurrentRegistry != null ? CurrentRegistry.IndexOf(reagentId) : ReagentRegistry.None;

        /// <summary>
        /// The registry: the spawned subsystem's, or before it is up the hub prefab's (the same asset), so a container that
        /// starts before the hub on a dedicated server still finds its contents.
        /// </summary>
        public static ReagentRegistry CurrentRegistry =>
            SubSystems.TryGet(out SubstancesSubSystem substances) && substances.Registry != null
                ? substances.Registry
                : ReagentContentHash.HubRegistry;

        public void RebuildResolver()
        {
            _registry?.Initialize();
            Table = new RecipeTable(_registry, Recipes);
            _resolver = new ReactionResolver(_registry, Table);
        }
    }
}

using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Entry point for structural integrity damage (walls, doors, windows) and blast BFS.
    /// Self-bootstraps — do not add to Boot.unity.
    /// </summary>
    public sealed class StructuralDamageSubSystem : SubSystem, ISessionScoped
    {
        /// <summary>
        /// Server time per frame for taking blast-destroyed pieces off the map (<see cref="StructuralDamageService.DefersBlastDemolition"/>).
        /// A C4 fits in its own frame; a Syndicate bomb's ~1 s of removals spreads over the next second or two.
        /// </summary>
        public const double DemolitionBudgetMs = 8d;

        private static readonly ProfilerMarker DemolitionMarker = new("SS3D.Blast.Demolition");

        /// <summary>/tg/ explosions expose each floor they reach to 1000 K.</summary>
        public const float BlastHeatTemperature = 1000f;

        /// <summary>Upper bound on chained secondary blasts drained from a single detonation.</summary>
        public const int MaxChainedBlasts = 16;

        private readonly struct PendingBlast
        {
            public readonly TileCoord Epicenter;
            public readonly float Yield;
            public readonly float Falloff;
            public readonly bool SmallSound;

            public PendingBlast(TileCoord epicenter, float yield, float falloff, bool smallSound)
            {
                Epicenter = epicenter;
                Yield = yield;
                Falloff = falloff;
                SmallSound = smallSound;
            }
        }

        /// <summary>Open while blast removals are queued, so electricity rebuilds its graph once they are all done.</summary>
        private TileMutationBatch.Scope _demolitionBatch;

        private readonly Queue<PendingBlast> _pendingBlasts = new();
        private bool _resolvingBlast;
        private bool _drainingBlasts;

        private StructuralDamageService _service;
        private BlastResolutionService _blast;
        private IReadOnlyDictionary<TileCoord, float> _lastBlastForces;
        private ITileQueryService _boundQuery;
        private IConstructionService _boundConstruction;

        // Bodies and creatures by the tile they stand on, gathered once per detonation (IndexCrew): a big blast reaches
        // thousands of tiles, and looking every body up again for each one cost ~20 ms.
        private readonly Dictionary<TileCoord, List<HumanHealthController>> _bodiesByTile = new();
        private readonly Dictionary<TileCoord, List<ICreatureHealth>> _creaturesByTile = new();
        private bool _crewIndexed;
        private readonly BlastLooseItems _looseItems = new();

        /// <summary>
        /// Resolves against the current <see cref="TileSubSystem"/> map services.
        /// Do not cache at Awake — tile map is created later in TileSubSystem.OnStart.
        /// </summary>
        public IStructuralDamageService Service
        {
            get
            {
                EnsureServiceBound();
                return _service;
            }
        }

        public IBlastResolutionService Blast
        {
            get
            {
                EnsureServiceBound();
                return _blast;
            }
        }

        /// <summary>
        /// A weapon or console hit on <paramref name="coord"/>. <paramref name="impactDirection"/> is the way the hit was
        /// travelling (the shot, or the camera ray a swing aims with); it picks the piece the hit lands on when the cell
        /// holds more than one (<see cref="StructuralHitResolver"/>). Without it, the reverse of
        /// <paramref name="impactNormal"/> stands in; without either, the first piece takes it.
        /// </summary>
        public bool TryApplyStructuralDamage(TileCoord coord, float force, StructuralDamageSource source,
            Vector3 impactPoint = default, Vector3 impactNormal = default,
            StructuralDamageKind kind = StructuralDamageKind.Blunt, Vector3 impactDirection = default)
        {
            IStructuralDamageService service = Service;
            if (service == null)
                return false;

            bool hasSurface = impactNormal.sqrMagnitude > 0.0001f;
            Vector3 along = impactDirection.sqrMagnitude > 0.0001f ? impactDirection
                : hasSurface ? -impactNormal : Vector3.zero;
            if (!StructuralHitResolver.TryResolve(_boundQuery, coord, impactPoint, along, out StructuralHitTarget target))
                return false;

            PlacedTileObject placed = target.Placed;
            WindowFrameIntegrity frame = target.Piece == StructuralPiece.Frame ? placed.GetComponent<WindowFrameIntegrity>() : null;
            bool showParticles = hasSurface && SteelWallDamageVfx.SupportsOverlay(placed);
            StructuralMaterial material = target.Piece switch
            {
                StructuralPiece.Frame => StructuralMaterial.Metal,
                StructuralPiece.Glass => StructuralMaterial.Glass,
                _ => StructuralMaterials.Resolve(placed.tileObjectSO),
            };
            // A window's frame is plain steel. Read before the hit, which can destroy the piece.
            bool mechanism = frame == null && StructuralMaterials.HasMechanism(placed.tileObjectSO);
            StructuralIntegrityStage before = frame != null ? frame.Stage : placed.IntegrityStage;
            Vector3 point = hasSurface ? impactPoint : placed.transform.position + Vector3.up;

            if (!service.TryApplyStructuralDamage(target, coord, force, source, kind))
                return false;

            StructuralIntegrityStage after = placed == null ? StructuralIntegrityStage.Destroyed
                : frame != null ? frame.Stage : placed.IntegrityStage;
            StructuralImpactCue cue = StructuralImpactCues.Resolve(before, after, material, source);
            if ((showParticles || cue != StructuralImpactCue.None)
                && SubSystems.TryGet(out TileSubSystem tiles) && tiles.IsServerInitialized)
            {
                tiles.ServerNotifyStructuralImpact(point, showParticles ? impactNormal : Vector3.zero, material, cue,
                    mechanism);
            }

            if (after != StructuralIntegrityStage.Destroyed)
                ShakeMachine(placed, before, after, along, force);

            return true;
        }

        /// <summary>What a machine that still stands shows of a hit besides its dents: it rocks, and its window breaks.</summary>
        private static void ShakeMachine(PlacedTileObject placed, StructuralIntegrityStage before,
            StructuralIntegrityStage after, Vector3 along, float force)
        {
            if (placed.TryGetComponent(out HitWobble wobble) && wobble.IsSpawned)
                wobble.ServerHit(along, force);

            if (!placed.TryGetComponent(out MachineGlass glass) || !glass.IsBrokenAt(after))
                return;

            glass.ServerNotifyHitOpen();
            if (!glass.IsBrokenAt(before) && SubSystems.TryGet(out TileSubSystem tiles) && tiles.IsServerInitialized)
            {
                tiles.ServerNotifyStructuralImpact(glass.BurstPoint, Vector3.zero, StructuralMaterial.Glass,
                    StructuralImpactCue.Break);
            }
        }

        public bool TryGetIntegrity(TileCoord coord, out StructuralIntegrityStage stage, out float remaining, out float max)
        {
            stage = StructuralIntegrityStage.Intact;
            remaining = 0f;
            max = 0f;

            IStructuralDamageService service = Service;
            return service != null && service.TryGetIntegrity(coord, out stage, out remaining, out max);
        }

        /// <summary>
        /// Queues a blast safely: if another blast is currently resolving (e.g. a fuel tank or overpressurized
        /// gas tank triggered inside an explosion), defers execution until the outer blast completes so shared
        /// blast state cannot be clobbered or recurse unboundedly.
        /// </summary>
        public void QueueBlast(TileCoord epicenter, float yield, float falloff, bool smallSound = false)
        {
            if (yield <= 0f || falloff <= 0f)
                return;

            if (_resolvingBlast || _drainingBlasts)
            {
                if (_pendingBlasts.Count < MaxChainedBlasts)
                    _pendingBlasts.Enqueue(new PendingBlast(epicenter, yield, falloff, smallSound));
                return;
            }

            ResolveBlast(epicenter, yield, falloff, smallSound);
        }

        /// <summary>
        /// Server blast BFS from <paramref name="epicenter"/>. No-op if tile services are unbound.
        /// Announces the blast via <see cref="TileSubSystem"/> before resolution (debris direction) and broadcasts the
        /// detonation VFX, with the tiles it reached, after.
        /// </summary>
        public void ResolveBlast(TileCoord epicenter, float yield, float falloff, bool smallSound = false)
        {
            if (_resolvingBlast)
            {
                if (_pendingBlasts.Count < MaxChainedBlasts)
                    _pendingBlasts.Enqueue(new PendingBlast(epicenter, yield, falloff, smallSound));
                return;
            }

            ResolveBlastCore(epicenter, yield, falloff, smallSound);
            DrainPendingBlasts();
        }

        private void ResolveBlastCore(TileCoord epicenter, float yield, float falloff, bool smallSound)
        {
            IBlastResolutionService blast = Blast;
            if (blast == null)
                return;

            _resolvingBlast = true;
            try
            {
                long start = Stopwatch.GetTimestamp();
                TileSubSystem tiles = Announce(epicenter, falloff > 0f ? yield / falloff : yield);
                _lastBlastForces = null;
                IndexCrew();
                _looseItems.Gather(yield);
                try
                {
                    blast.Resolve(epicenter, yield, falloff);
                }
                finally
                {
                    ForgetCrew();
                }

                ExposeBlastHeat();
                LogBlast(epicenter, yield, _looseItems.Destroy(_lastBlastForces));
                tiles?.ServerNotifyBlastDetonated(epicenter, yield, falloff > 0f ? yield / falloff : yield, smallSound,
                    BlastFlameTiles.Pack(epicenter, _lastBlastForces));
                DemolishWithin(start);
            }
            finally
            {
                _resolvingBlast = false;
            }
        }

        /// <summary>X4's stronger radial blast plus extra force beyond its attached target; one audiovisual event.</summary>
        public void ResolveShapedCharge(TileCoord target, Vector2 direction)
        {
            EnsureServiceBound();
            if (_blast == null) return;
            _resolvingBlast = true;
            try
            {
                long start = Stopwatch.GetTimestamp();
                TileSubSystem tiles = Announce(target, Mathf.Max(240f / 60f, 180f / 40f));
                _lastBlastForces = null;
                IndexCrew();
                _looseItems.Gather(240f + 180f);
                try
                {
                    _blast.ResolveShaped(target, 240f, 60f, 180f, 40f, direction);
                }
                finally
                {
                    ForgetCrew();
                }

                ExposeBlastHeat();
                LogBlast(target, 240f, _looseItems.Destroy(_lastBlastForces));
                tiles?.ServerNotifyBlastDetonated(target, 300f, Mathf.Max(240f / 60f, 180f / 40f), flameTiles: BlastFlameTiles.Pack(target, _lastBlastForces));
                DemolishWithin(start);
            }
            finally
            {
                _resolvingBlast = false;
            }

            DrainPendingBlasts();
        }

        private void DrainPendingBlasts()
        {
            if (_drainingBlasts || _pendingBlasts.Count == 0)
                return;

            _drainingBlasts = true;
            try
            {
                int drained = 0;
                while (_pendingBlasts.Count > 0 && drained < MaxChainedBlasts)
                {
                    PendingBlast next = _pendingBlasts.Dequeue();
                    drained++;
                    ResolveBlastCore(next.Epicenter, next.Yield, next.Falloff, next.SmallSound);
                }

                _pendingBlasts.Clear();
            }
            finally
            {
                _drainingBlasts = false;
            }
        }

        /// <summary>
        /// /tg/ floor <c>ex_act</c>: <c>hotspot_expose(1000, CELL_VOLUME)</c> on every tile the blast reached, so it
        /// sets any plasma there alight (plasma-ignition.plan.md).
        /// </summary>
        private void ExposeBlastHeat()
        {
            if (_lastBlastForces == null || !SubSystems.TryGet(out AtmosSubSystem atmos))
                return;

            foreach (KeyValuePair<TileCoord, float> tile in _lastBlastForces)
            {
                if (tile.Value >= BlastResolutionService.MinUsefulForce)
                    atmos.ServerExposeHeat(tile.Key, BlastHeatTemperature);
            }
        }

        /// <summary>Takes every blast-destroyed piece still standing off the map now.</summary>
        public void FlushBlastDemolition()
        {
            _service?.FlushDemolition();
            SyncDemolitionBatch();
        }

        /// <summary>Blast-destroyed pieces still waiting to come off the map.</summary>
        public int PendingBlastDemolitions => _service?.PendingDemolitions ?? 0;

        private void Update()
        {
            if (_service != null && _service.PendingDemolitions > 0)
                DemolishWithin(Stopwatch.GetTimestamp(), atLeastOne: true);
            else if (_demolitionBatch != null)
                SyncDemolitionBatch();
        }

        StateScope ISessionScoped.Scope => StateScope.Session;

        ResetExpect ISessionScoped.Expect => ResetExpect.Clears;

        /// <summary>
        /// The services bind to the session's tile system, and queued blasts and the crew index belong to its station; a
        /// new session binds again on its first blast.
        /// </summary>
        int ISessionScoped.ResetScopedState()
        {
            int found = _pendingBlasts.Count + (_service != null ? 1 : 0);
            _pendingBlasts.Clear();
            _demolitionBatch?.Dispose();
            _demolitionBatch = null;
            _service = null;
            _blast = null;
            _boundQuery = null;
            _boundConstruction = null;
            _lastBlastForces = null;
            _bodiesByTile.Clear();
            _creaturesByTile.Clear();
            _crewIndexed = false;
            return found;
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            SubstanceContainer.HazardOccurred += ContainerBlast.HandleHazard;
            PipeFaultSync.PipeRuptured += HandlePipeRuptured;
            SessionScope.Register(this);
        }

        protected override void OnDestroyed()
        {
            SessionScope.Unregister(this);
            SubstanceContainer.HazardOccurred -= ContainerBlast.HandleHazard;
            PipeFaultSync.PipeRuptured -= HandlePipeRuptured;
            base.OnDestroyed();

            _pendingBlasts.Clear();
            _demolitionBatch?.Dispose();
            _demolitionBatch = null;
        }

        // A pipe bursting under the floor blows the tile off it; one on top of the floor leaves it alone (atmospherics.md §8).
        private void HandlePipeRuptured(TileCoord coord, TileLayer layer)
        {
            if (!TileUnderfloorVisibility.IsUnderfloorLayer(layer))
                return;

            EnsureServiceBound();
            _service?.DestroyFloor(coord);
        }

        /// <summary>Removals until <see cref="DemolitionBudgetMs"/> after <paramref name="start"/>; a small blast finishes in its own frame.</summary>
        private void DemolishWithin(long start, bool atLeastOne = false)
        {
            using (DemolitionMarker.Auto())
                _service?.RunPendingDemolition(start + (long)(DemolitionBudgetMs * Stopwatch.Frequency / 1000d), atLeastOne);
            SyncDemolitionBatch();
        }

        /// <summary>Opens the tile batch while removals wait and closes it once none do, or once a new map dropped them.</summary>
        private void SyncDemolitionBatch()
        {
            if (PendingBlastDemolitions > 0)
            {
                _demolitionBatch ??= TileMutationBatch.Begin("blast demolition");
                return;
            }

            _demolitionBatch?.Dispose();
            _demolitionBatch = null;
        }

        private void LogBlast(TileCoord epicenter, float yield, int items)
        {
            int destroyed = _service?.TakeBlastDestroyedCount() ?? 0;
            Log.Information(this, "Blast at {epicenter} (yield {yield}) destroyed {destroyed} structures and {items} items, reached {tiles} tiles",
                Logs.Generic, epicenter, yield, destroyed, items, _lastBlastForces?.Count ?? 0);
        }

        /// <summary>Sends the blast-started notice; null when there is no server tile system to send through.</summary>
        private TileSubSystem Announce(TileCoord epicenter, float reach)
        {
            if (_boundQuery == null || !SubSystems.TryGet(out TileSubSystem tiles) || !tiles.IsServerInitialized)
                return null;

            tiles.ServerNotifyBlastStarted(_boundQuery.TileToWorld(epicenter), reach);
            return tiles;
        }

        private void EnsureServiceBound()
        {
            if (!SubSystems.TryGet(out TileSubSystem tiles)
                || tiles.QueryService == null
                || tiles.Construction == null)
            {
                _service = null;
                _blast = null;
                _boundQuery = null;
                _boundConstruction = null;
                return;
            }

            if (_service != null
                && _blast != null
                && ReferenceEquals(_boundQuery, tiles.QueryService)
                && ReferenceEquals(_boundConstruction, tiles.Construction))
            {
                return;
            }

            _boundQuery = tiles.QueryService;
            _boundConstruction = tiles.Construction;
            // A rebind means a new map: anything still queued went with the old one.
            _service = new StructuralDamageService(_boundQuery, _boundConstruction) { DefersBlastDemolition = true };
            _blast = new BlastResolutionService(_boundQuery, _service, ApplyCrewBlastBrute, _service.ApplyBlastFloorDamage,
                ApplyCrewBlastPush, BlastResolutionService.GameRoughness, tiles.Maps.Seams);
        }

        /// <summary>
        /// Called once per tile with the blast's final force there (<see cref="BlastResolutionService"/>), so a body takes
        /// one hit per detonation. Bodies come from <see cref="HumanHealthController.ServerInstances"/>, not a scene scan.
        /// </summary>
        private void ApplyCrewBlastBrute(TileCoord coord, float force)
        {
            if (force < BlastResolutionService.MinUsefulForce || _boundQuery == null)
            {
                return;
            }

            if (_crewIndexed)
            {
                ApplyIndexedCrewBrute(coord, force);
                return;
            }

            foreach (HumanHealthController health in HumanHealthController.ServerInstances)
            {
                if (health != null && !HumanGibbing.HasBurst(health.NetworkObject))
                {
                    TryDamageIfOnTile(health, coord, force);
                }
            }

            // Creatures take the same force as brute, or burst (npcs.md §6); they aren't pushed.
            IReadOnlyList<ICreatureHealth> creatures = SceneRegistry<ICreatureHealth>.All;
            for (int i = creatures.Count - 1; i >= 0; i--)
            {
                ICreatureHealth creature = creatures[i];
                if (MapPoint.Near(creature.Root.position).Tile == coord)
                {
                    creature.ServerApplyBlast(force, _boundQuery.TileToWorld(coord));
                }
            }
        }

        /// <summary>
        /// Sorts every body and creature, corpses included, by the tile it stands on, on whichever map: a blast goes through a
        /// docked hatch.
        /// </summary>
        private void IndexCrew()
        {
            ForgetCrew();
            if (_boundQuery == null)
                return;

            foreach (HumanHealthController health in HumanHealthController.ServerInstances)
            {
                if (health == null)
                    continue;

                TileCoord tile = MapPoint.Near(health.transform.position).Tile;
                if (!_bodiesByTile.TryGetValue(tile, out List<HumanHealthController> bodies))
                    _bodiesByTile[tile] = bodies = new List<HumanHealthController>(1);
                bodies.Add(health);
            }

            IReadOnlyList<ICreatureHealth> creatures = SceneRegistry<ICreatureHealth>.All;
            for (int i = 0; i < creatures.Count; i++)
            {
                ICreatureHealth creature = creatures[i];
                if (creature == null)
                    continue;

                TileCoord tile = MapPoint.Near(creature.Root.position).Tile;
                if (!_creaturesByTile.TryGetValue(tile, out List<ICreatureHealth> onTile))
                    _creaturesByTile[tile] = onTile = new List<ICreatureHealth>(1);
                onTile.Add(creature);
            }

            _crewIndexed = true;
        }

        private void ForgetCrew()
        {
            _bodiesByTile.Clear();
            _creaturesByTile.Clear();
            _crewIndexed = false;
        }

        private void ApplyIndexedCrewBrute(TileCoord coord, float force)
        {
            if (_bodiesByTile.TryGetValue(coord, out List<HumanHealthController> bodies))
            {
                foreach (HumanHealthController health in bodies)
                {
                    if (health != null && !HumanGibbing.HasBurst(health.NetworkObject))
                        health.ApplyDamage(BodyZone.Chest, force, 0f);
                }
            }

            if (_creaturesByTile.TryGetValue(coord, out List<ICreatureHealth> creatures))
            {
                foreach (ICreatureHealth creature in creatures)
                {
                    creature.ServerApplyBlast(force, _boundQuery.TileToWorld(coord));
                }
            }
        }

        /// <summary>Runs once all passes are done, so a body gets one push from one detonation.</summary>
        private void ApplyCrewBlastPush(TileCoord epicenter, IReadOnlyDictionary<TileCoord, float> forces)
        {
            // The detonation RPC sends these tiles as flames once the blast has finished resolving.
            _lastBlastForces = forces;
            if (_boundQuery == null)
            {
                return;
            }

            Vector3 origin = _boundQuery.TileToWorld(epicenter);
            foreach (Ragdoll body in Ragdoll.WindBodies)
            {
                // A gibbed body is gone: nothing of it flies, so the walls round it needn't come down at once.
                if (body == null || !body.IsServerInitialized || HumanGibbing.HasBurst(body.NetworkObject))
                {
                    continue;
                }

                Vector3 position = body.WindSamplePosition;
                TileCoord tile = MapPoint.Near(position).Tile;
                if (!forces.TryGetValue(tile, out float force))
                {
                    continue;
                }

                // Its walls may still be queued to go, colliders and all: clear the ones round the body before it flies.
                _service?.DemolishAround(tile, 1);
                body.ServerApplyBlast(BlastPush.Velocity(origin, position, -body.transform.forward, force), BlastPush.KnocksDown(force));
            }
        }

        private void TryDamageIfOnTile(HumanHealthController health, TileCoord coord, float force)
        {
            TileCoord standing = MapPoint.Near(health.transform.position).Tile;
            if (standing != coord)
            {
                return;
            }

            health.ApplyDamage(BodyZone.Chest, force, 0f);
        }
    }
}

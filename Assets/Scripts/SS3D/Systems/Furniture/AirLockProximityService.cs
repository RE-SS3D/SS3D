#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using FishNet;
using FishNet.Managing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Networking;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Server-only index of airlocks by HashGrid cell. Ticks proximity from players outward, and only a door someone is
    /// at does its full check, so cost follows the people at doors, not the station's doors or its crew.
    /// </summary>
    public sealed class AirLockProximityService : MonoBehaviour, ISessionScoped
    {
        private static readonly ProfilerMarker NearbyTickPerformanceMarker = new("SS3D.Airlock.NearbyTick");
        private static readonly ProfilerMarker EmptyPassPerformanceMarker = new("SS3D.Airlock.EmptyPassSweep");

        private static AirLockProximityService _instance;

        private readonly Dictionary<Vector2Int, List<AirLockOpener>> _byCell = new();
        private readonly Dictionary<AirLockOpener, Vector2Int> _openerCells = new();

        /// <summary>Doors aboard a shuttle: they change cells as it flies, so they aren't in <see cref="_byCell"/>.</summary>
        private readonly List<AirLockOpener> _aboard = new();
        private readonly HashSet<AirLockOpener> _pendingEmptyPass = new();
        private readonly HashSet<AirLockOpener> _visitedScratch = new();
        private readonly List<AirLockOpener> _nearbyScratch = new();
        private readonly List<AirLockApproach> _people = new();
        private readonly List<AirLockOpener> _emptyPassScratch = new();

        public static AirLockProximityService Instance
        {
            get
            {
                if (_instance == null)
                    EnsureExists();

                return _instance;
            }
        }

        /// <summary>Called by <c>SystemsBootstrap</c> at cold start; <see cref="Instance"/> also creates it on first use.</summary>
        public static void EnsureExists()
        {
            if (_instance != null)
                return;

            var go = new GameObject(nameof(AirLockProximityService));
            SessionScope.KeepAcrossScenes(go, typeof(AirLockProximityService));
            _instance = go.AddComponent<AirLockProximityService>();
        }

        StateScope ISessionScoped.Scope => StateScope.Round;

        ResetExpect ISessionScoped.Expect => ResetExpect.Empty;

        /// <summary>Openers unregister as their doors despawn, so a stopped round should leave none indexed.</summary>
        int ISessionScoped.ResetScopedState()
        {
            int found = _openerCells.Count;
            _byCell.Clear();
            _openerCells.Clear();
            _aboard.Clear();
            _pendingEmptyPass.Clear();
            _visitedScratch.Clear();
            _nearbyScratch.Clear();
            _people.Clear();
            _emptyPassScratch.Clear();
            return found;
        }

        private void Awake() => SessionScope.Register(this);

        private void OnDestroy() => SessionScope.Unregister(this);

        public void Register(AirLockOpener opener)
        {
            if (opener == null || _openerCells.ContainsKey(opener))
                return;

            Vector2Int cell = TileObserverConstants.GetHashGridCell(opener.transform.position);
            _openerCells[opener] = cell;
            if (opener.TryGetComponent(out PlacedTileObject placed) && placed.MapId != TileMapRegistry.StationId)
            {
                _aboard.Add(opener);
                RefreshEmptyPassMembership(opener);
                return;
            }

            if (!_byCell.TryGetValue(cell, out List<AirLockOpener> list))
            {
                list = new List<AirLockOpener>(4);
                _byCell[cell] = list;
            }

            list.Add(opener);
            RefreshEmptyPassMembership(opener);
        }

        public void Unregister(AirLockOpener opener)
        {
            if (opener == null || !_openerCells.TryGetValue(opener, out Vector2Int cell))
                return;

            _openerCells.Remove(opener);
            _pendingEmptyPass.Remove(opener);
            _aboard.Remove(opener);
            if (_byCell.TryGetValue(cell, out List<AirLockOpener> list))
            {
                list.Remove(opener);
                if (list.Count == 0)
                    _byCell.Remove(cell);
            }
        }

        /// <summary>EditMode / tests: doors currently indexed.</summary>
        public int RegisteredCount => _openerCells.Count;

        /// <summary>EditMode / tests: doors queued for an empty proximity pass.</summary>
        public int PendingEmptyPassCount => _pendingEmptyPass.Count;

        /// <summary>EditMode / tests: collect openers in the 3×3 HashGrid neighborhood of <paramref name="worldPosition"/>.</summary>
        public void CollectNearby(Vector3 worldPosition, List<AirLockOpener> results)
        {
            results.Clear();
            Vector2Int center = TileObserverConstants.GetHashGridCell(worldPosition);
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    Vector2Int cell = new Vector2Int(center.x + dx, center.y + dz);
                    if (!_byCell.TryGetValue(cell, out List<AirLockOpener> list))
                        continue;

                    for (int i = 0; i < list.Count; i++)
                    {
                        AirLockOpener opener = list[i];
                        if (opener != null)
                            results.Add(opener);
                    }
                }
            }

            foreach (AirLockOpener opener in _aboard)
            {
                if (opener == null)
                    continue;

                Vector2Int away = TileObserverConstants.GetHashGridCell(opener.transform.position) - center;
                if (Mathf.Abs(away.x) <= 1 && Mathf.Abs(away.y) <= 1)
                    results.Add(opener);
            }
        }

        private void FixedUpdate()
        {
            if (NetworkManager.Instances.Count == 0 || !InstanceFinder.IsServerStarted || _openerCells.Count == 0)
                return;

            if (SubSystems.TryGet(out MapEditorSubSystem editor) && editor.IsActive)
                return;

            if (!SubSystems.TryGet(out EntitySubSystem entities))
                return;

            _visitedScratch.Clear();
            _people.Clear();
            IReadOnlyList<Entity> players = entities.SpawnedPlayers;
            for (int p = 0; p < players.Count; p++)
            {
                if (players[p] != null)
                    _people.Add(new AirLockApproach(players[p]));
            }

            using (NearbyTickPerformanceMarker.Auto())
            {
                for (int p = 0; p < _people.Count; p++)
                    UpdateDoorsAt(_people[p]);

                // Bots open doors as they come to them, with anyone about or not (bots.md §2).
                IReadOnlyList<IAirLockPasser> passers = SceneRegistry<IAirLockPasser>.All;
                for (int p = 0; p < passers.Count; p++)
                {
                    if (passers[p].Passing)
                        UpdateDoorsAt(new AirLockApproach(null, passers[p].Position + (Vector3.up * AirLockApproach.SampleHeight), Vector3.zero));
                }
            }

            if (_pendingEmptyPass.Count == 0)
                return;

            // Copy before mutate: proximity updates clear occupants and drop membership.
            _emptyPassScratch.Clear();
            foreach (AirLockOpener opener in _pendingEmptyPass)
                _emptyPassScratch.Add(opener);

            using (EmptyPassPerformanceMarker.Auto())
            {
                for (int i = 0; i < _emptyPassScratch.Count; i++)
                {
                    AirLockOpener opener = _emptyPassScratch[i];
                    if (opener == null || _visitedScratch.Contains(opener))
                        continue;

                    opener.ServerUpdateProximityFromService(_people);
                    RefreshEmptyPassMembership(opener);
                }
            }
        }

        /// <summary>
        /// The doors one person or bot is at: a glance at each door in the cells around them, and the full check only for one
        /// they may be in reach of. A door they left is in the empty pass until it has noticed.
        /// </summary>
        private void UpdateDoorsAt(in AirLockApproach approach)
        {
            CollectNearby(approach.Here, _nearbyScratch);
            for (int i = 0; i < _nearbyScratch.Count; i++)
            {
                AirLockOpener opener = _nearbyScratch[i];
                if (!opener.TryGetProximity(out Bounds volume, out float reach) || !approach.MayReach(volume, reach) || !_visitedScratch.Add(opener))
                    continue;

                opener.ServerUpdateProximityFromService(_people);
                RefreshEmptyPassMembership(opener);
            }
        }

        private void RefreshEmptyPassMembership(AirLockOpener opener)
        {
            if (opener == null || !_openerCells.ContainsKey(opener))
            {
                if (opener != null)
                    _pendingEmptyPass.Remove(opener);
                return;
            }

            if (opener.NeedsEmptyProximityPass)
                _pendingEmptyPass.Add(opener);
            else
                _pendingEmptyPass.Remove(opener);
        }
    }
}

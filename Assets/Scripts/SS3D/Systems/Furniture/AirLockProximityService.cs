#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using FishNet;
using FishNet.Managing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Networking;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Server: opens airlocks for whoever comes to them. People and bots look their own tile up in the
    /// <see cref="AirLockDoorMap"/>, and only a door someone is at does its full check, so cost follows the people at doors,
    /// not the station's doors or its crew.
    /// </summary>
    public sealed class AirLockProximityService : MonoBehaviour, ISessionScoped
    {
        private static readonly ProfilerMarker NearbyTickPerformanceMarker = new("SS3D.Airlock.NearbyTick");
        private static readonly ProfilerMarker EmptyPassPerformanceMarker = new("SS3D.Airlock.EmptyPassSweep");

        private static AirLockProximityService _instance;

        private readonly AirLockDoorMap _doors = new();
        private readonly HashSet<AirLockOpener> _pendingEmptyPass = new();
        private readonly HashSet<AirLockOpener> _visitedScratch = new();
        private readonly List<AirLockOpener> _nearbyScratch = new();
        private readonly List<AirLockApproach> _people = new();
        private readonly List<AirLockPasserAt> _passers = new();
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
            int found = _doors.Count;
            _doors.Clear();
            _pendingEmptyPass.Clear();
            _visitedScratch.Clear();
            _nearbyScratch.Clear();
            _people.Clear();
            _passers.Clear();
            _emptyPassScratch.Clear();
            return found;
        }

        private void Awake() => SessionScope.Register(this);

        private void OnDestroy() => SessionScope.Unregister(this);

        public void Register(AirLockOpener opener)
        {
            if (opener == null || _doors.Contains(opener))
                return;

            _doors.Add(opener);
            RefreshEmptyPassMembership(opener);
        }

        public void Unregister(AirLockOpener opener)
        {
            if (opener == null)
                return;

            _doors.Remove(opener);
            _pendingEmptyPass.Remove(opener);
        }

        /// <summary>EditMode / tests: doors currently indexed.</summary>
        public int RegisteredCount => _doors.Count;

        /// <summary>EditMode / tests: doors queued for an empty proximity pass.</summary>
        public int PendingEmptyPassCount => _pendingEmptyPass.Count;

        private void FixedUpdate()
        {
            if (NetworkManager.Instances.Count == 0 || !InstanceFinder.IsServerStarted || _doors.Count == 0)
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
                // Nobody hidden in a locker or a disposal unit gives themself away by a door.
                if (players[p] != null && !StowRegistry.IsHidden(players[p].gameObject))
                    _people.Add(new AirLockApproach(players[p]));
            }

            // Bots open doors as they come to them, with anyone about or not (bots.md §2).
            _passers.Clear();
            IReadOnlyList<IAirLockPasser> passers = SceneRegistry<IAirLockPasser>.All;
            for (int p = 0; p < passers.Count; p++)
            {
                if (passers[p].Passing)
                    _passers.Add(new AirLockPasserAt(passers[p]));
            }

            using (NearbyTickPerformanceMarker.Auto())
            {
                _doors.Refresh();
                for (int p = 0; p < _people.Count; p++)
                    UpdateDoorsAt(_people[p]);

                for (int p = 0; p < _passers.Count; p++)
                    UpdateDoorsAt(new AirLockApproach(null, _passers[p].Here, Vector3.zero));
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

                    opener.ServerUpdateProximityFromService(_people, _passers);
                    RefreshEmptyPassMembership(opener);
                }
            }
        }

        /// <summary>
        /// The doors one person or bot is at: a glance at the few on the map for their tile, and the full check only for one
        /// they may be in reach of. A door they left is in the empty pass until it has noticed.
        /// </summary>
        private void UpdateDoorsAt(in AirLockApproach approach)
        {
            _nearbyScratch.Clear();
            _doors.Collect(approach.Here, approach.Extra, _nearbyScratch);
            if (approach.Ahead != approach.Here)
                _doors.Collect(approach.Ahead, approach.Extra, _nearbyScratch);

            for (int i = 0; i < _nearbyScratch.Count; i++)
            {
                AirLockOpener opener = _nearbyScratch[i];
                if (!opener.TryGetProximity(out Bounds volume, out float reach) || !approach.MayReach(volume, reach) || !_visitedScratch.Add(opener))
                    continue;

                opener.ServerUpdateProximityFromService(_people, _passers);
                RefreshEmptyPassMembership(opener);
            }
        }

        private void RefreshEmptyPassMembership(AirLockOpener opener)
        {
            if (opener == null || !_doors.Contains(opener))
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

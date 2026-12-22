using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Electricity;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Navigation;
using SS3D.Systems.Npc;
using SS3D.Systems.Tile;
using SS3D.Systems.Vision;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SS3D.Systems.Bots
{
    /// <summary>
    /// Server: runs a Cleanbot's <see cref="BotBrain"/> in an <see cref="NpcActor"/> body, answering it from the map and the
    /// floor's liquids, and drops its parts when it is destroyed (bots.md §3).
    /// </summary>
    [RequireComponent(typeof(NpcActor), typeof(BotControls))]
    public sealed class BotMind : Actor, INpcMind, IBotStation
    {
        public const int SightRange = 5;
        public const int MaxRouteTiles = 15;
        public const int PatrolRange = 10;
        public const float ArmChance = 0.5f;

        private const int PatrolTries = 8;
        private const float EyeHeight = 1.2f;
        private const float SparkHeight = 0.3f;

        /// <summary>This close to a tile's middle (m) counts as on it.</summary>
        private const float CentredDistance = 0.1f;

        [SerializeField]
        private ObjectAssetReference _bucket;

        [SerializeField]
        private ObjectAssetReference _sensor;

        [SerializeField]
        private ObjectAssetReference _arm;

        private readonly List<Vector2Int> _path = new();
        private readonly List<PatrolBeacon> _beacons = new();
        private readonly BotPatrolRoute _patrol = new();
        private NpcActor _actor;
        private BotControls _controls;
        private BotBrain _brain;
        private NpcNavigator _navigator;
        private Comparison<Vector2Int> _nearestFirst;
        private Vector2Int _sortFrom;
        private Vector3 _position;
        private bool _wanderNext;
        private bool _headingToBeacon;

        public bool StaysAwake => _controls != null && _controls.IsOn;

        public bool CanMove => _controls.IsOn;

        public Func<Vector2Int, bool> OpensDoor => BotAccess.OpensDoor;

        protected override void OnAwake()
        {
            base.OnAwake();
            _controls = GetComponent<BotControls>();
            _nearestFirst = (a, b) => (a - _sortFrom).sqrMagnitude.CompareTo((b - _sortFrom).sqrMagnitude);
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            _brain?.Stop();
        }

        public void ServerStart(NpcActor actor)
        {
            _actor = actor;
            _brain = new BotBrain(SubSystems.Get<NpcSubSystem>().Shared<BotClaims>(), actor.ObjectId);
        }

        public NpcIntent ServerThink(in NpcSenses senses, NpcNavigator navigator)
        {
            NpcIntent intent = new() { State = NpcBrainState.Idle, TargetId = -1 };
            if (!_controls.IsOn)
            {
                ServerPause();
                return intent;
            }

            _navigator = navigator;
            _position = senses.Position;
            BotOrder order = _brain.Think(senses.Now, navigator.ToCell(senses.Position), _controls.Patrols, senses.PathFailed, this);
            _controls.ServerSetCleaning(order.Cleaning);
            if (order.Moving)
            {
                intent.State = NpcBrainState.Wander;
                intent.HasGoal = true;
                intent.Goal = navigator.ToWorld(order.Goal);
            }

            return intent;
        }

        public void ServerPause()
        {
            _brain.Stop();
            _controls.ServerSetCleaning(false);
        }

        public void ServerHit(in CreatureHit hit)
        {
            _controls.ServerRefreshDamage();

            // /tg/ bots spark when something hurts them, not when a stun weapon hits (_bots.dm attack_effects).
            if (hit.Brute + hit.Burn > 0f && !_actor.IsDead)
            {
                Spark();
            }
        }

        public void ServerDestroyed()
        {
            _brain.Stop();
            Spark();
            if (!SubSystems.TryGet(out ItemSubSystem items))
            {
                return;
            }

            Drop(items, _bucket);
            Drop(items, _sensor);
            if (Random.value < ArmChance)
            {
                Drop(items, _arm);
            }
        }

        public void FindMess(Vector2Int from, List<Vector2Int> found)
        {
            found.Clear();
            Vector3 eye = _navigator.ToWorld(from) + (Vector3.up * EyeHeight);
            for (int dz = -SightRange; dz <= SightRange; dz++)
            {
                for (int dx = -SightRange; dx <= SightRange; dx++)
                {
                    Vector2Int tile = from + new Vector2Int(dx, dz);
                    if (HasMess(tile) && VisionLineOfSight.HasSight(eye, _navigator.ToWorld(tile) + (Vector3.up * EyeHeight)))
                    {
                        found.Add(tile);
                    }
                }
            }

            _sortFrom = from;
            found.Sort(_nearestFirst);
        }

        public bool HasMess(Vector2Int tile) =>
            SubSystems.TryGet(out FloorLiquidSubSystem liquids) && FloorMessSearch.ServerHasMess(liquids, _navigator.ToWorld(tile));

        public bool IsCentred(Vector2Int tile)
        {
            Vector3 off = _position - _navigator.ToWorld(tile);
            off.y = 0f;
            return off.sqrMagnitude <= CentredDistance * CentredDistance;
        }

        public bool InReach(Vector2Int from, Vector2Int tile)
        {
            Vector2Int step = tile - from;
            if (Mathf.Abs(step.x) > 1 || Mathf.Abs(step.y) > 1)
            {
                return false;
            }

            if (step == Vector2Int.zero)
            {
                return true;
            }

            // Diagonally it needs one of the two ways round the corner open.
            return !IsBarrier(tile)
                && (step.x == 0 || step.y == 0 || !IsBarrier(from + new Vector2Int(step.x, 0)) || !IsBarrier(from + new Vector2Int(0, step.y)));
        }

        public BotRoute RouteTo(Vector2Int from, Vector2Int mess, out Vector2Int stand)
        {
            stand = mess;
            if (!CanStand(mess) && !TryFindStandBeside(from, mess, out stand))
            {
                return BotRoute.None;
            }

            return Route(from, stand, MaxRouteTiles);
        }

        public BotRoute PatrolPoint(Vector2Int from, out Vector2Int goal)
        {
            PatrolBeacons.Collect(_beacons);
            _headingToBeacon = false;
            if (!_wanderNext && _patrol.TryGetTarget(_beacons, from, out PatrolBeacon beacon))
            {
                goal = beacon.Cell;
                // However far the next beacon is: the pathfinder's own limit is the only one.
                BotRoute way = Route(from, goal, int.MaxValue);
                _headingToBeacon = way == BotRoute.Open;
                if (way == BotRoute.None)
                {
                    SkipBeacon();
                }

                return way;
            }

            BotRoute wander = WanderPoint(from, out goal);
            _wanderNext &= wander == BotRoute.NotYet;
            return wander;
        }

        public void PatrolBlocked()
        {
            // Only a beacon is given up on: a stroll's end was picked at random anyway.
            if (_headingToBeacon)
            {
                SkipBeacon();
            }
        }

        // Somewhere it can't get to: on to the next one, after a stroll that may open another way.
        private void SkipBeacon()
        {
            _patrol.Skip();
            _wanderNext = true;
            _headingToBeacon = false;
        }

        // With no beacons on the map the bot strolls (bots.md §3).
        private BotRoute WanderPoint(Vector2Int from, out Vector2Int goal)
        {
            for (int i = 0; i < PatrolTries; i++)
            {
                goal = from + new Vector2Int(Random.Range(-PatrolRange, PatrolRange + 1), Random.Range(-PatrolRange, PatrolRange + 1));
                if (goal != from && CanStand(goal))
                {
                    // A way round may be longer than the straight line, but not a tour of the station.
                    return Route(from, goal, 2 * PatrolRange);
                }
            }

            goal = from;
            return BotRoute.None;
        }

        public void Clean(Vector2Int tile)
        {
            if (SubSystems.TryGet(out FloorLiquidSubSystem liquids))
            {
                // A mop with no water in it: the tile comes up, splatter and all, and no film is left.
                liquids.ServerMop(_navigator.ToWorld(tile), 0f, null, 0f);
            }
        }

        private BotRoute Route(Vector2Int from, Vector2Int to, int maxTiles)
        {
            if (!_navigator.TryFindPath(NavMode.Walker, from, to, _path, out NavResult result, opensDoor: BotAccess.OpensDoor))
            {
                return BotRoute.NotYet;
            }

            return result == NavResult.Found && _path.Count <= maxTiles ? BotRoute.Open : BotRoute.None;
        }

        private bool CanStand(Vector2Int tile) => _navigator.IsPassableNow(NavMode.Walker, tile, BotAccess.OpensDoor);

        // Mess under a counter or a locker is cleaned from beside it.
        private bool TryFindStandBeside(Vector2Int from, Vector2Int mess, out Vector2Int stand)
        {
            stand = mess;
            int nearest = int.MaxValue;
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    Vector2Int tile = mess + new Vector2Int(dx, dz);
                    int distance = (tile - from).sqrMagnitude;
                    if (tile != mess && distance < nearest && CanStand(tile) && InReach(tile, mess))
                    {
                        nearest = distance;
                        stand = tile;
                    }
                }
            }

            return nearest != int.MaxValue;
        }

        private bool IsBarrier(Vector2Int tile) =>
            _navigator.Query != null && _navigator.TryGetTile(tile, out TileCoord coord)
            && _navigator.Query.TryGetOccupancy(coord, out TileOccupancy occupancy)
            && occupancy.IsBarrier;

        private void Drop(ItemSubSystem items, ObjectAssetReference part)
        {
            if (part != null && !string.IsNullOrEmpty(part.Id))
            {
                items.SpawnItemAtRest(part.Id, transform.position, Random.Range(0f, 360f));
            }
        }

        private void Spark() => Sparks.ServerEmit(transform.position + (Vector3.up * SparkHeight), this);
    }
}
